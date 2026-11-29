Imports Newtonsoft.Json.Linq

''' <summary>账户池中的一个账户引用。</summary>
Public Class AccountRef
    Public Type As McLoginType
    Public Name As String
End Class

''' <summary>
''' 全版本通用的账户池：统一聚合各登录方式的已保存账号，支持按版本选定账户并解析登录数据。
''' </summary>
Public Module AccountPool

    Public Const VersionAccountKey As String = "VersionAccount"
    Public Const DefaultAccountKey As String = "DefaultAccount"

    ''' <summary>账户类型显示名。</summary>
    Public Function TypeDisplay(T As McLoginType) As String
        Select Case T
            Case McLoginType.Ms : Return "正版"
            Case McLoginType.Legacy : Return "离线"
            Case McLoginType.Nide : Return "统一通行证"
            Case McLoginType.Auth : Return "第三方登录"
            Case Else : Return "未知"
        End Select
    End Function

    ''' <summary>列出账户池中的所有账号（正版 + 离线 + 统一通行证 + Authlib）。</summary>
    Public Function GetAllAccounts() As List(Of AccountRef)
        Dim Result As New List(Of AccountRef)
        '正版
        Try
            Dim MsJson As JObject = Settings.Get(Of String)("LoginMsJson").DeserializeJson()
            If MsJson IsNot Nothing Then
                For Each A In MsJson
                    Result.Add(New AccountRef With {.Type = McLoginType.Ms, .Name = A.Key})
                Next
            End If
        Catch
        End Try
        '离线
        If Settings.Get(Of String)("LoginLegacyName") <> "" Then
            For Each N In Settings.Get(Of String)("LoginLegacyName").Split("¨").Where(Function(x) x.Trim <> "")
                Result.Add(New AccountRef With {.Type = McLoginType.Legacy, .Name = N.Trim})
            Next
        End If
        '第三方
        For Each Token In {"Nide", "Auth"}
            If Settings.Get(Of String)("Login" & Token & "Email") <> "" Then
                For Each N In Settings.Get(Of String)("Login" & Token & "Email").Split("¨")
                    If N.Trim <> "" Then
                        Result.Add(New AccountRef With {.Type = If(Token = "Nide", McLoginType.Nide, McLoginType.Auth), .Name = N})
                    End If
                Next
            End If
        Next
        '最近用过的账户排在最前面
        Return SortByLastUsed(Result)
    End Function

    ''' <summary>
    ''' 记录账户刚被使用（切换账户、添加账户都算），用于账户池按最近使用排序。
    ''' </summary>
    Public Sub TouchAccount(Ref As AccountRef)
        Try
            If Ref Is Nothing OrElse String.IsNullOrWhiteSpace(Ref.Name) Then Return
            Dim Map As JObject = GetAccountUsedMap()
            Map(GetAccountUsedKey(Ref)) = GetTimeMs()
            Settings.Set("AccountLastUsed", Map.ToString(Newtonsoft.Json.Formatting.None))
        Catch ex As Exception
            Logger.Warn(ex, "记录账户最近使用时间失败")
        End Try
    End Sub

    ''' <summary>账户最近使用时间（毫秒时间戳）；从未使用过返回 0。</summary>
    Public Function GetAccountLastUsed(Ref As AccountRef) As Long
        Return GetAccountLastUsed(GetAccountUsedMap(), Ref)
    End Function

    Private Function GetAccountLastUsed(Map As JObject, Ref As AccountRef) As Long
        Try
            If Map Is Nothing OrElse Ref Is Nothing Then Return 0
            Dim Token As JToken = Map(GetAccountUsedKey(Ref))
            If Token Is Nothing Then Return 0
            Return Token.Value(Of Long)()
        Catch
            Return 0
        End Try
    End Function

    ''' <summary>按最近使用排序：最近用过的在最前，没用过的保持原有顺序排在后面。</summary>
    Public Function SortByLastUsed(Items As List(Of AccountRef)) As List(Of AccountRef)
        If Items Is Nothing OrElse Items.Count <= 1 Then Return Items
        Try
            Dim Map As JObject = GetAccountUsedMap()
            Dim Pairs = Items.Select(Function(R, I) New With {.Ref = R, .Seq = I, .Ticks = GetAccountLastUsed(Map, R)})
            Return Pairs.OrderByDescending(Function(P) P.Ticks).ThenBy(Function(P) P.Seq).Select(Function(P) P.Ref).ToList()
        Catch ex As Exception
            Logger.Warn(ex, "账户池排序失败")
            Return Items
        End Try
    End Function

    Private Function GetAccountUsedKey(Ref As AccountRef) As String
        Return Ref.Type.ToString() & "|" & Ref.Name
    End Function

    Private Function GetAccountUsedMap() As JObject
        Try
            Dim Map As JObject = Settings.Get(Of String)("AccountLastUsed").DeserializeJson()
            If Map Is Nothing Then Return New JObject
            Return Map
        Catch
            Return New JObject
        End Try
    End Function

    ''' <summary>当前版本的选中账户；未单独设置时回退到全局默认账户，都没有则返回 Nothing。</summary>
    Public Function GetVersionAccount() As AccountRef
        Try
            If McInstanceSelected IsNot Nothing Then
                Dim V = Settings.Get(Of String)(VersionAccountKey, Instance:=McInstanceSelected)
                If Not String.IsNullOrWhiteSpace(V) Then
                    Dim Ref = ParseRef(V)
                    If Ref IsNot Nothing AndAlso AccountExists(Ref) Then Return Ref
                End If
            End If
            Return GetDefaultAccount()
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>设置当前版本的选中账户。</summary>
    Public Sub SetVersionAccount(Ref As AccountRef)
        If Ref Is Nothing Then Return
        '还没有选中任何版本时不能写"版本账户"：退而设为全局默认账户，
        '否则首次注册的账户会被丢掉，界面只能显示兜底的「离线账户」。
        If McInstanceSelected Is Nothing Then
            SetDefaultAccount(Ref)
            Return
        End If
        Settings.Set(VersionAccountKey, Ref.Type.ToString() & "|" & Ref.Name, Instance:=McInstanceSelected)
        Settings.Set("LoginType", Ref.Type) '同步全局登录方式，兼容旧逻辑
        TouchAccount(Ref) '选过就算最近使用
    End Sub

    ''' <summary>
    ''' 登录成功后把账户补进账户池，并设为当前账户。
    ''' <para/>微软登录有几条路径不会写账户池：令牌还没过期时直接复用缓存、旧版本完全没写、
    ''' 或者在登录页里登录完后没有任何地方去登记它。表现就是「网页提示登录成功，
    ''' 账户池里却什么都没有」。这里统一兜一次，已经登记过的账户调用也安全（不会重复）。
    ''' </summary>
    ''' <param name="Type">登录方式。</param>
    ''' <param name="Name">账户名（微软账户用 Minecraft 角色名，离线用玩家名，第三方用邮箱）。</param>
    ''' <param name="Token">微软账户的 OAuth RefreshToken；留空时取刚保存的缓存。</param>
    ''' <returns>是否成功登记并选中（账户名为空、或拿不到令牌时返回 False）。</returns>
    Public Function EnsureLoginAccount(Type As McLoginType, Name As String, Optional Token As String = Nothing) As Boolean
        Try
            Name = If(Name, "").Trim()
            If Name = "" Then Return False
            If Type = McLoginType.Ms Then
                Dim MsJson As JObject = Settings.Get(Of String)("LoginMsJson").DeserializeJson()
                If MsJson Is Nothing Then MsJson = New JObject
                Dim Fresh As String = If(Token, "").Trim()
                If Fresh = "" Then Fresh = Settings.Get(Of String)("CacheMsV2OAuthRefresh").Trim()
                Dim Old As String = ""
                If MsJson(Name) IsNot Nothing Then Old = If(MsJson(Name).ToString(), "").Trim()
                If Fresh <> "" Then
                    If Fresh <> Old Then MsJson(Name) = Fresh
                ElseIf Old = "" Then
                    '一个令牌都没有：登记了也登不进游戏，不如不写，交给调用方提示
                    Return False
                End If
                Settings.Set("LoginMsJson", MsJson.ToString(Newtonsoft.Json.Formatting.None))
            End If
            Dim Ref As New AccountRef With {.Type = Type, .Name = Name}
            '写进去还得读得出来才算数（例如令牌为空时 AccountExists 也会跟着失败）
            If Not AccountExists(Ref) Then Return False
            SetVersionAccount(Ref)
            Return True
        Catch ex As Exception
            Logger.Warn(ex, $"登记登录后的账户失败（{Type}｜{Name}）")
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 账户池发生变化（新增/切换/删除）后刷新界面：主页账户卡片、账户列表。
    ''' <paramref name="HintText"/> 非空时顺带弹一句提示。可在任意线程调用。
    ''' </summary>
    Public Sub NotifyAccountsChanged(Optional HintText As String = "")
        Try
            RunInUi(
            Sub()
                Try
                    If HintText <> "" Then Hint(HintText, HintType.Green)
                    If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.RefreshHomeInfo()
                Catch ex As Exception
                    Logger.Warn(ex, "刷新账户界面失败")
                End Try
            End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "刷新账户界面失败")
        End Try
    End Sub

    ''' <summary>清除当前版本的选中账户。</summary>
    Public Sub ClearVersionAccount()
        If McInstanceSelected Is Nothing Then Return
        Settings.Set(VersionAccountKey, "", Instance:=McInstanceSelected)
    End Sub

    ''' <summary>全局默认账户：所有未单独指定账户的版本默认使用。</summary>
    Public Function GetDefaultAccount() As AccountRef
        Try
            Dim Raw = Settings.Get(Of String)(DefaultAccountKey)
            If String.IsNullOrWhiteSpace(Raw) Then Return Nothing
            Dim Ref = ParseRef(Raw)
            '账户被改名或删除后，旧名字就不该再当默认账户用
            If Ref Is Nothing OrElse Not AccountExists(Ref) Then Return Nothing
            Return Ref
        Catch
            Return Nothing
        End Try
    End Function

    Private DefaultAccountChecked As Boolean = False

    ''' <summary>
    ''' 还没设过全局账户时，用当前账户初始化一次。
    ''' 这样左下角的「全局账户」就有了独立的值，不会随启动页切换版本账户而变。
    ''' </summary>
    Public Sub EnsureDefaultAccount()
        If DefaultAccountChecked Then Return
        DefaultAccountChecked = True
        Try
            If GetDefaultAccount() IsNot Nothing Then Return
            Dim Ref = GetVersionAccount()
            If Ref IsNot Nothing AndAlso AccountExists(Ref) Then SetDefaultAccount(Ref)
        Catch ex As Exception
            Logger.Warn(ex, "初始化全局账户失败")
        End Try
    End Sub

    ''' <summary>设置全局默认账户（传 Nothing 清除）。</summary>
    Public Sub SetDefaultAccount(Ref As AccountRef)
        If Ref Is Nothing Then
            Settings.Set(DefaultAccountKey, "")
        Else
            Settings.Set(DefaultAccountKey, Ref.Type.ToString() & "|" & Ref.Name)
            Settings.Set("LoginType", Ref.Type)
            TouchAccount(Ref) '选过就算最近使用
        End If
    End Sub

    ''' <summary>账户名是否仍存在于已保存的账户里（防止改名、删号后一直用旧名字）。</summary>
    Public Function AccountExists(Ref As AccountRef) As Boolean
        If Ref Is Nothing OrElse String.IsNullOrWhiteSpace(Ref.Name) Then Return False
        Try
            Select Case Ref.Type
                Case McLoginType.Ms
                    Dim MsJson As JObject = Settings.Get(Of String)("LoginMsJson").DeserializeJson()
                    If MsJson Is Nothing Then Return False
                    Return MsJson(Ref.Name) IsNot Nothing
                Case McLoginType.Legacy
                    Return NameInList(Settings.Get(Of String)("LoginLegacyName"), Ref.Name)
                Case McLoginType.Nide
                    Return NameInList(Settings.Get(Of String)("LoginNideEmail"), Ref.Name)
                Case McLoginType.Auth
                    Return NameInList(Settings.Get(Of String)("LoginAuthEmail"), Ref.Name)
                Case Else
                    Return False
            End Select
        Catch
            Return False
        End Try
    End Function

    Private Function NameInList(Raw As String, Name As String) As Boolean
        If String.IsNullOrWhiteSpace(Raw) OrElse String.IsNullOrWhiteSpace(Name) Then Return False
        For Each Item In Raw.Split("¨")
            If String.Equals(Item.Trim(), Name.Trim(), StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Private Function ParseRef(Raw As String) As AccountRef
        If String.IsNullOrWhiteSpace(Raw) Then Return Nothing
        Dim Parts = Raw.Split("|"c)
        If Parts.Length < 2 Then Return Nothing
        Return New AccountRef With {
            .Type = CType([Enum].Parse(GetType(McLoginType), Parts(0)), McLoginType),
            .Name = Parts(1)}
    End Function

    ''' <summary>按账户解析登录数据（供启动时 McLoginInput 使用）。</summary>
    Public Function ResolveLoginData(Ref As AccountRef) As McLoginData
        If Ref Is Nothing Then Return Nothing
        Select Case Ref.Type
            Case McLoginType.Ms
                Dim Token As String = ""
                Try
                    Dim MsJson As JObject = Settings.Get(Of String)("LoginMsJson").DeserializeJson()
                    If MsJson IsNot Nothing AndAlso MsJson(Ref.Name) IsNot Nothing Then Token = MsJson(Ref.Name).ToString
                Catch
                End Try
                Return New McLoginMs With {.OAuthRefreshToken = Token, .UserName = Ref.Name}
            Case McLoginType.Legacy
                Return New McLoginLegacy With {.UserName = Ref.Name, .SkinType = Settings.Get(Of Integer)("LaunchSkinType"), .SkinName = Settings.Get(Of String)("LaunchSkinID")}
            Case McLoginType.Nide
                Dim Server = GetNideServerName()
                If Server = "" Then Throw New Exception("尚未配置统一通行证服务器，请先在登录页选择服务器并登录一次")
                Return New McLoginServer(McLoginType.Nide) With {.Token = "Nide", .UserName = GetThirdPartyStoredName("Nide", Ref.Name), .Password = GetThirdPartyPass("Nide", Ref.Name), .Description = "统一通行证", .Type = McLoginType.Nide, .BaseUrl = "https://auth.mc-user.com:233/" & Server & "/authserver", .ProfileUuid = AccountSkinStore.AccountSkinGetUuid(McLoginType.Nide, Ref.Name)}
            Case McLoginType.Auth
                Dim Server = GetAuthServerUrl()
                If Server = "" Then Throw New Exception("尚未配置 Authlib-Injector 服务器，请先在登录页填写服务器地址并登录一次")
                Return New McLoginServer(McLoginType.Auth) With {.Token = "Auth", .BaseUrl = Server & "/authserver", .UserName = GetThirdPartyStoredName("Auth", Ref.Name), .Password = GetThirdPartyPass("Auth", Ref.Name), .Description = "Authlib-Injector", .Type = McLoginType.Auth, .ProfileUuid = AccountSkinStore.AccountSkinGetUuid(McLoginType.Auth, Ref.Name)}
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>
    ''' 按账户名取第三方密码。账户名忽略大小写匹配：
    ''' 设置里可能同时存在 Yuanzai_c@outlook.com 与 Yuanzai_C@outlook.com 两种写法，
    ''' 严格比较会取不到密码，导致启动时报「密码不能为空」。
    ''' </summary>
    Public Function GetThirdPartyPass(Token As String, Name As String) As String
        Try
            Dim Names = If(Settings.Get(Of String)("Login" & Token & "Email"), "").Split("¨")
            Dim Passs = If(Settings.Get(Of String)("Login" & Token & "Pass"), "").Split("¨")
            Dim Target As String = If(Name, "").Trim()
            For i = 0 To Math.Min(Names.Length, Passs.Length) - 1
                If String.Equals(Names(i).Trim(), Target, StringComparison.OrdinalIgnoreCase) Then Return Passs(i).Trim
            Next
        Catch
        End Try
        Return ""
    End Function

    ''' <summary>取设置里实际保存的账户名（大小写以此为准），找不到则返回原值。</summary>
    Private Function GetThirdPartyStoredName(Token As String, Name As String) As String
        Try
            For Each RawName In If(Settings.Get(Of String)("Login" & Token & "Email"), "").Split("¨")
                If String.Equals(RawName.Trim(), If(Name, "").Trim(), StringComparison.OrdinalIgnoreCase) AndAlso RawName.Trim() <> "" Then
                    Return RawName.Trim()
                End If
            Next
        Catch
        End Try
        Return Name
    End Function

    ''' <summary>添加离线账户；成功返回空串，失败返回错误原因。</summary>
    Public Function AddOfflineAccount(Name As String) As String
        Name = Name.Trim
        If Name = "" Then Return "玩家名不能为空"
        If Not Name.RegexCheck("^[0-9A-Za-z_]+$") Then Return "玩家名只能包含英文、数字、下划线"
        If Name.Length > 16 Then Return "玩家名至多 16 个字符"
        Dim Names As New List(Of String)
        If Settings.Get(Of String)("LoginLegacyName") <> "" Then Names.AddRange(Settings.Get(Of String)("LoginLegacyName").Split("¨"))
        If Names.Contains(Name) Then Return "该用户名已存在"
        Names.Add(Name)
        Settings.Set("LoginLegacyName", String.Join("¨", Names))
        Return ""
    End Function

    ''' <summary>添加/更新第三方账户（Nide / Auth / LittleSkin 的 ¨ 分隔存储）。</summary>
    Public Sub AddThirdPartyAccount(Token As String, Email As String, Pass As String)
        Dim Names As New List(Of String), Passs As New List(Of String)
        If Settings.Get(Of String)("Login" & Token & "Email") <> "" Then
            Dim RawNames = Settings.Get(Of String)("Login" & Token & "Email").Split("¨")
            Dim RawPasss = Settings.Get(Of String)("Login" & Token & "Pass").Split("¨")
            For i = 0 To RawNames.Length - 1
                If RawNames(i).Trim = "" Then Continue For
                Names.Add(RawNames(i))
                Passs.Add(If(i < RawPasss.Length, RawPasss(i), ""))
            Next
        End If
        Dim Idx = Names.FindIndex(Function(N) String.Equals(N.Trim(), Email.Trim(), StringComparison.OrdinalIgnoreCase))
        If Idx >= 0 Then
            Passs(Idx) = Pass
        Else
            Names.Add(Email) : Passs.Add(Pass)
        End If
        Settings.Set("Login" & Token & "Email", String.Join("¨", Names))
        Settings.Set("Login" & Token & "Pass", String.Join("¨", Passs))
    End Sub

End Module
