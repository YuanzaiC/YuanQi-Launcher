Imports Newtonsoft.Json.Linq

''' <summary>
''' 按账户缓存微软登录拿到的 Minecraft AccessToken（账户名 → 令牌）。
''' <para/>没有这份缓存时，每次切换正版账户都要重新走一遍完整链路：
''' 刷新 OAuth → Xbox Live 认证 → XSTS 授权 → Minecraft 登录 → 拥有权校验 → 取玩家档案，
''' 六次串行请求，国内网络下就是好几秒的干等。
''' <para/>有了缓存，同一个账户再切回来时只要令牌还没过期就能直接复用，切换是瞬时的；
''' 快过期时再在后台悄悄续一次，用户完全感觉不到。
''' <para/>成员名都带 Token 前缀：模块里的成员在全局可用，叫 Save / Clear 会和页面里的
''' 同名局部变量（比如存档列表的 Save）撞车。
''' </summary>
Public Module MsTokenCache

    Private Const SettingKey As String = "MsTokenCache"
    ''' <summary>令牌剩余有效期少于这个秒数就不再当作可用（避免刚好在启动游戏时过期）。</summary>
    Public Const SafeMarginSeconds As Integer = 180

    ''' <summary>一个账户的令牌缓存。</summary>
    Public Class TokenEntry
        ''' <summary>Minecraft AccessToken。</summary>
        Public AccessToken As String = ""
        ''' <summary>过期时间（Unix 秒）。</summary>
        Public ExpiresAt As Long = 0
        ''' <summary>玩家 UUID（不带横线）。</summary>
        Public Uuid As String = ""
        ''' <summary>玩家档案 JSON（启动器要用它拼启动参数）。</summary>
        Public ProfileJson As String = ""
        ''' <summary>这份令牌是通过完整登录流程拿到的（拥有权校验也过了）。</summary>
        Public Verified As Boolean = False
    End Class

    ''' <summary>取某个账户的缓存；没有则返回 Nothing。账户名忽略大小写。</summary>
    Public Function TryGetToken(Name As String) As TokenEntry
        Try
            Name = If(Name, "").Trim()
            If Name = "" Then Return Nothing
            Dim Root As JObject = ReadRoot()
            Dim Node As JObject = FindNode(Root, Name)
            If Node Is Nothing Then Return Nothing
            Return New TokenEntry With {
                .AccessToken = If(Node("a") Is Nothing, "", Node("a").ToString),
                .ExpiresAt = If(Node("e") Is Nothing, 0L, Node("e").Value(Of Long)()),
                .Uuid = If(Node("u") Is Nothing, "", Node("u").ToString),
                .ProfileJson = If(Node("p") Is Nothing, "", Node("p").ToString),
                .Verified = (Node("v") IsNot Nothing AndAlso Node("v").Value(Of Integer)() <> 0)}
        Catch ex As Exception
            Logger.Warn(ex, "读取正版令牌缓存失败")
            Return Nothing
        End Try
    End Function

    ''' <summary>这份缓存现在还能不能用（没填 AccessToken 或快过期了都不算）。</summary>
    Public Function IsTokenUsable(E As TokenEntry, Optional MinSeconds As Integer = SafeMarginSeconds) As Boolean
        If E Is Nothing OrElse String.IsNullOrWhiteSpace(E.AccessToken) Then Return False
        Return E.ExpiresAt - GetUnixTimestampUtc() > MinSeconds
    End Function

    ''' <summary>写入/更新某个账户的令牌缓存。</summary>
    Public Sub SaveToken(Name As String, Access As String, ExpiresAt As Long, Uuid As String,
                         Profile As String, Optional Verified As Boolean = True)
        Try
            Name = If(Name, "").Trim()
            If Name = "" OrElse String.IsNullOrWhiteSpace(Access) Then Return
            Dim Root As JObject = ReadRoot()
            '同名不同大小写时沿用已有的键，避免同一个账户攒出两份缓存
            Dim ExistingKey As String = FindKey(Root, Name)
            If ExistingKey <> "" Then Name = ExistingKey
            Root(Name) = New JObject From {
                {"a", Access},
                {"e", ExpiresAt},
                {"u", If(Uuid, "")},
                {"p", If(Profile, "")},
                {"v", If(Verified, 1, 0)}}
            Settings.Set(SettingKey, Root.ToString(Newtonsoft.Json.Formatting.None))
        Catch ex As Exception
            Logger.Warn(ex, "写入正版令牌缓存失败")
        End Try
    End Sub

    ''' <summary>只更新拥有权校验标记（令牌本身不变）。</summary>
    Public Sub MarkTokenVerified(Name As String)
        Try
            Dim E = TryGetToken(Name)
            If E Is Nothing OrElse E.Verified Then Return
            SaveToken(Name, E.AccessToken, E.ExpiresAt, E.Uuid, E.ProfileJson, True)
        Catch ex As Exception
            Logger.Warn(ex, "更新正版令牌校验标记失败")
        End Try
    End Sub

    ''' <summary>删掉某个账户的缓存（账户被移除时调用）。</summary>
    Public Sub RemoveToken(Name As String)
        Try
            Name = If(Name, "").Trim()
            If Name = "" Then Return
            Dim Root As JObject = ReadRoot()
            Dim ExistingKey As String = FindKey(Root, Name)
            If ExistingKey = "" Then Return
            Root.Remove(ExistingKey)
            Settings.Set(SettingKey, Root.ToString(Newtonsoft.Json.Formatting.None))
        Catch ex As Exception
            Logger.Warn(ex, "清除正版令牌缓存失败")
        End Try
    End Sub

    ''' <summary>玩家改名后把缓存迁到新名字下。</summary>
    Public Sub RenameToken(OldName As String, NewName As String)
        Try
            OldName = If(OldName, "").Trim() : NewName = If(NewName, "").Trim()
            If OldName = "" OrElse NewName = "" Then Return
            If String.Equals(OldName, NewName, StringComparison.OrdinalIgnoreCase) Then Return
            Dim E = TryGetToken(OldName)
            If E Is Nothing Then Return
            RemoveToken(OldName)
            SaveToken(NewName, E.AccessToken, E.ExpiresAt, E.Uuid, E.ProfileJson, E.Verified)
        Catch ex As Exception
            Logger.Warn(ex, "迁移正版令牌缓存失败")
        End Try
    End Sub

    ''' <summary>清空全部缓存。</summary>
    Public Sub ClearAllTokens()
        Try
            Settings.Set(SettingKey, "")
        Catch ex As Exception
            Logger.Warn(ex, "清空正版令牌缓存失败")
        End Try
    End Sub

    Private Function ReadRoot() As JObject
        Try
            Dim Root As JObject = Settings.Get(Of String)(SettingKey).DeserializeJson()
            If Root Is Nothing Then Return New JObject
            Return Root
        Catch
            Return New JObject
        End Try
    End Function

    Private Function FindKey(Root As JObject, Name As String) As String
        If Root Is Nothing Then Return ""
        For Each P As JProperty In Root.Properties()
            If String.Equals(P.Name, Name, StringComparison.OrdinalIgnoreCase) Then Return P.Name
        Next
        Return ""
    End Function

    Private Function FindNode(Root As JObject, Name As String) As JObject
        Dim K As String = FindKey(Root, Name)
        If K = "" Then Return Nothing
        Return TryCast(Root(K), JObject)
    End Function

End Module
