Imports Newtonsoft.Json.Linq

''' <summary>Minecraft AccessToken 里有没有绑定玩家档案。</summary>
Public Enum MsTokenBinding
    ''' <summary>看不出是不是 JWT 或解析失败，按以前的方式只看到期时间。</summary>
    Unknown = 0
    ''' <summary>令牌有效，但没有绑定这个玩家档案；拿它加入正版验证服务器会被 Mojang 以「Profile not found」拒绝，游戏里就是「无效会话」。</summary>
    Missing = 1
    ''' <summary>令牌已经绑定了这个玩家档案。</summary>
    Bound = 2
End Enum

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

    ''' <summary>
    ''' 检查 Minecraft AccessToken 是否已经绑定了玩家档案。
    ''' <para/>Mojang 签发的 AccessToken 是 JWT，正常的令牌里带一个 <c>"profiles": {"mc": "玩家 UUID"}</c> 声明，
    ''' 服务器 join、Realms、好友列表都靠它认玩家。如果是刚创建 Java 档案后立刻登录，拿到的令牌可能还没有这个声明：
    ''' 调 <c>/minecraft/profile</c> 一样能拿到档案，但拿它进服务器会被 sessionserver 以「Profile not found」拒绝，
    ''' 客户端显示的就是「登录失败：无效会话」。而且这份令牌在过期前会被一直复用，不会自己变好，只能重新签发。
    ''' <para/>不是 JWT（或结构认不出来）时返回 <see cref="MsTokenBinding.Unknown"/>，仍按以前只看到期时间的方式处理。
    ''' </summary>
    Public Function GetTokenBinding(AccessToken As String, Uuid As String) As MsTokenBinding
        Try
            If String.IsNullOrWhiteSpace(AccessToken) Then Return MsTokenBinding.Missing
            Dim Parts As String() = AccessToken.Split("."c)
            If Parts.Length < 2 Then Return MsTokenBinding.Unknown
            Dim Payload As String = Base64UrlDecodeToText(Parts(1))
            If Payload = "" Then Return MsTokenBinding.Unknown
            Dim Node As JObject = Payload.DeserializeJson()
            If Node Is Nothing Then Return MsTokenBinding.Unknown
            Dim Profiles As JToken = Node("profiles")
            If Profiles Is Nothing OrElse (Profiles.Type <> JTokenType.Object AndAlso Profiles.Type <> JTokenType.Array) Then Return MsTokenBinding.Missing
            Dim Target As String = NormalizeUuid(Uuid)
            If Target = "" Then Return MsTokenBinding.Missing
            If ProfilesHasUuid(Profiles, Target) Then Return MsTokenBinding.Bound
            Return MsTokenBinding.Missing
        Catch ex As Exception
            Return MsTokenBinding.Unknown
        End Try
    End Function

    ''' <summary>在 profiles 声明里递归找有没有这个 UUID（忽略横线与大小写）。</summary>
    Private Function ProfilesHasUuid(Node As JToken, NormalizedUuid As String) As Boolean
        Select Case Node.Type
            Case JTokenType.String
                Return NormalizeUuid(Node.ToString()) = NormalizedUuid
            Case JTokenType.Property
                'JObject.Children() 给的是 JProperty，必须再往里取 Value，否则永远找不到值
                Return ProfilesHasUuid(DirectCast(Node, JProperty).Value, NormalizedUuid)
            Case JTokenType.Object, JTokenType.Array
                For Each Child As JToken In Node.Children()
                    If ProfilesHasUuid(Child, NormalizedUuid) Then Return True
                Next
        End Select
        Return False
    End Function

    Private Function NormalizeUuid(Uuid As String) As String
        Return If(Uuid, "").Trim().Replace("-", "").ToLowerInvariant()
    End Function

    '---- 重签冷却 ----
    '档案刚创建时，即使马上重新签发，拿到的令牌也可能还是没有绑定档案。
    '不记一下的话：重签 → 令牌仍未绑定 → 保存的新 RefreshToken 让登录输入变化 → 加载器重启 → 又判定未绑定 → 再重签……
    '会一路循环到被 Mojang 回 429（登录尝试太过频繁），游戏根本起不来。
    '所以同一个档案重签过一次后，冷却期内不再重签，先照旧用缓存令牌。

    Private Const RemintCooldownMs As Long = 10 * 60 * 1000
    Private RemintTick As Long = 0
    Private RemintUuid As String = ""

    ''' <summary>记录刚刚为哪个档案重新签发了令牌。</summary>
    Public Sub MarkRemint(Uuid As String)
        RemintUuid = NormalizeUuid(Uuid)
        RemintTick = GetTimeMs()
    End Sub

    ''' <summary>这个档案是不是刚重签过、还在冷却期里。</summary>
    Public Function IsInRemintCooldown(Uuid As String) As Boolean
        Dim Target As String = NormalizeUuid(Uuid)
        If Target = "" OrElse RemintUuid = "" OrElse Target <> RemintUuid Then Return False
        Return GetTimeMs() - RemintTick < RemintCooldownMs
    End Function

    ''' <summary>拿到绑定好档案的新令牌后清掉冷却，下次真过期了还能正常重签。</summary>
    Public Sub ClearRemintCooldown()
        RemintTick = 0
        RemintUuid = ""
    End Sub

    ''' <summary>这份令牌能不能直接复用：已绑定档案，或者刚重签过还在冷却期（再重签也是同样的结果）。</summary>
    Public Function CanReuseToken(AccessToken As String, Uuid As String) As Boolean
        If GetTokenBinding(AccessToken, Uuid) <> MsTokenBinding.Missing Then Return True
        Return IsInRemintCooldown(Uuid)
    End Function

    ''' <summary>把 JWT 的 base64url 段解成 UTF-8 文本；解不出来返回空串。</summary>
    Private Function Base64UrlDecodeToText(Segment As String) As String
        Try
            Dim S As String = If(Segment, "").Replace("-", "+").Replace("_", "/")
            Select Case S.Length Mod 4
                Case 2 : S &= "=="
                Case 3 : S &= "="
            End Select
            Return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(S))
        Catch
            Return ""
        End Try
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
