Imports Newtonsoft.Json.Linq

''' <summary>账户池中的一个账户引用。</summary>
Public Class AccountRef
    Public Type As McLoginType
    Public Name As String

    Public Overrides Function ToString() As String
        Return If(Name, "")
    End Function
End Class

''' <summary>
''' 全版本通用的账户池：统一聚合各登录方式的已保存账号，支持按版本选定账户并解析登录数据。
''' <para/>这一版把「账户池」当成唯一的事实来源重写了一遍，主要解决三件事：
''' ① 账户名大小写不同就被当成两个账户（于是「切换后列表不刷新」「账户被吞掉」）；
''' ② 选中的账户被从列表里隐藏，看起来像账户丢了；
''' ③ 任何一次增删改都没有统一的变更通知，界面各刷各的。
''' 现在所有改动都经过这里，改完就 <see cref="BumpSerial"/>，界面按序号重建。
''' </summary>
Public Module AccountPool

    Public Const VersionAccountKey As String = "VersionAccount"
    Public Const DefaultAccountKey As String = "DefaultAccount"

    ''' <summary>账户池版本号：新增 / 删除 / 改名 / 切换账户都会 +1，界面据此判断要不要重建列表。</summary>
    Private _Serial As Integer = 0
    Public ReadOnly Property Serial As Integer
        Get
            Return _Serial
        End Get
    End Property

    ''' <summary>账户池发生了变化（内部用）。</summary>
    Public Sub BumpSerial()
        _Serial += 1
    End Sub

    ''' <summary>
    ''' LoginMsJson 的读改写锁。登录线程、切换线程、界面线程都会整份读出来改再写回去，
    ''' 不加锁时后写的那份会覆盖掉先写的那份，表现就是「账户被吞了」。
    ''' </summary>
    Public ReadOnly MsJsonSync As New Object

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

#Region "读取账户池"

    ''' <summary>
    ''' 列出账户池中的所有账号（正版 + 离线 + 统一通行证 + Authlib）。
    ''' <para/>同名（忽略大小写）只会出现一次，重复项按存储顺序保留第一个。
    ''' </summary>
    Public Function GetAllAccounts() As List(Of AccountRef)
        Dim Result As New List(Of AccountRef)
        Dim Seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim AddOne As Action(Of McLoginType, String) =
            Sub(T, N)
                N = If(N, "").Trim()
                If N = "" Then Return
                If Not Seen.Add(T.ToString() & "|" & N) Then Return
                Result.Add(New AccountRef With {.Type = T, .Name = N})
            End Sub
        '正版
        For Each N In GetMsNames()
            AddOne(McLoginType.Ms, N)
        Next
        '离线
        For Each N In GetListNames("LoginLegacyName")
            AddOne(McLoginType.Legacy, N)
        Next
        '第三方
        For Each N In GetListNames("LoginNideEmail")
            AddOne(McLoginType.Nide, N)
        Next
        For Each N In GetListNames("LoginAuthEmail")
            AddOne(McLoginType.Auth, N)
        Next
        '最近用过的账户排在最前面
        Return SortByLastUsed(Result)
    End Function

    ''' <summary>正版账户名列表（按存储顺序）。</summary>
    Public Function GetMsNames() As List(Of String)
        Dim Result As New List(Of String)
        Try
            Dim MsJson As JObject = ReadMsJson()
            If MsJson Is Nothing Then Return Result
            Dim Seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each P As JProperty In MsJson.Properties()
                If String.IsNullOrWhiteSpace(P.Name) Then Continue For
                If Seen.Add(P.Name) Then Result.Add(P.Name)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取微软账号列表失败")
        End Try
        Return Result
    End Function

    ''' <summary>¨ 分隔存储的账户名列表（离线 / 第三方共用）。</summary>
    Private Function GetListNames(SettingName As String) As List(Of String)
        Dim Result As New List(Of String)
        Try
            Dim Raw As String = Settings.Get(Of String)(SettingName)
            If String.IsNullOrWhiteSpace(Raw) Then Return Result
            For Each Item In Raw.Split("¨")
                Dim N As String = Item.Trim()
                If N <> "" Then Result.Add(N)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取账户名列表失败")
        End Try
        Return Result
    End Function

#End Region

#Region "最近使用排序"

    ''' <summary>记录账户刚被使用（切换账户、添加账户都算），用于账户池按最近使用排序。</summary>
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

#End Region

#Region "当前账户"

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
        '账户名以存储里的写法为准（大小写），否则同一个账户会攒出两种写法
        Ref = Normalize(Ref)
        Settings.Set(VersionAccountKey, Ref.Type.ToString() & "|" & Ref.Name, Instance:=McInstanceSelected)
        Settings.Set("LoginType", Ref.Type) '同步全局登录方式，兼容旧逻辑
        TouchAccount(Ref) '选过就算最近使用
        BumpSerial()
    End Sub

    ''' <summary>清除当前版本的选中账户。</summary>
    Public Sub ClearVersionAccount()
        If McInstanceSelected Is Nothing Then Return
        Settings.Set(VersionAccountKey, "", Instance:=McInstanceSelected)
        BumpSerial()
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
            Ref = Normalize(Ref)
            Settings.Set(DefaultAccountKey, Ref.Type.ToString() & "|" & Ref.Name)
            Settings.Set("LoginType", Ref.Type)
            TouchAccount(Ref) '选过就算最近使用
        End If
        BumpSerial()
    End Sub

    ''' <summary>这个账户是不是当前正在用的那个（版本选中优先，其次全局默认）。</summary>
    Public Function IsCurrent(Ref As AccountRef) As Boolean
        If Ref Is Nothing Then Return False
        Dim Cur = GetVersionAccount()
        If Cur Is Nothing Then Return False
        Return Cur.Type = Ref.Type AndAlso String.Equals(Cur.Name, Ref.Name, StringComparison.OrdinalIgnoreCase)
    End Function

#End Region

#Region "登记 / 删除"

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
                SyncLock MsJsonSync
                    Dim MsJson As JObject = ReadMsJson()
                    If MsJson Is Nothing Then MsJson = New JObject
                    Dim Fresh As String = If(Token, "").Trim()
                    If Fresh = "" Then Fresh = Settings.Get(Of String)("CacheMsV2OAuthRefresh").Trim()
                    '沿用已有的键（忽略大小写），避免同一个账户攒出两份
                    Dim OldKey As String = FindMsKey(MsJson, Name)
                    If OldKey <> "" Then Name = OldKey
                    Dim Old As String = ""
                    If OldKey <> "" AndAlso MsJson(OldKey) IsNot Nothing Then Old = If(MsJson(OldKey).ToString(), "").Trim()
                    If Fresh <> "" Then
                        If Fresh <> Old Then MsJson(Name) = Fresh
                    ElseIf Old = "" Then
                        '一个令牌都没有：登记了也登不进游戏，不如不写，交给调用方提示
                        Return False
                    End If
                    Settings.Set("LoginMsJson", MsJson.ToString(Newtonsoft.Json.Formatting.None))
                End SyncLock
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
    ''' 从账户池里彻底移除一个账户（忽略大小写，重复项一并清掉），
    ''' 并清掉指向它的「当前版本账户 / 全局默认账户 / 令牌缓存」。
    ''' </summary>
    Public Function Remove(Ref As AccountRef) As Boolean
        If Ref Is Nothing OrElse String.IsNullOrWhiteSpace(Ref.Name) Then Return False
        Try
            Select Case Ref.Type
                Case McLoginType.Ms
                    SyncLock MsJsonSync
                        Dim MsJson As JObject = ReadMsJson()
                        If MsJson IsNot Nothing Then
                            Dim Keys As New List(Of String)
                            For Each P As JProperty In MsJson.Properties()
                                If String.Equals(P.Name, Ref.Name, StringComparison.OrdinalIgnoreCase) Then Keys.Add(P.Name)
                            Next
                            For Each K In Keys
                                MsJson.Remove(K)
                            Next
                            Settings.Set("LoginMsJson", MsJson.ToString(Newtonsoft.Json.Formatting.None))
                        End If
                    End SyncLock
                    MsTokenCache.RemoveToken(Ref.Name)
                Case McLoginType.Legacy
                    RemoveFromList("LoginLegacyName", Ref.Name, Nothing)
                Case McLoginType.Nide
                    RemoveFromList("LoginNideEmail", Ref.Name, "LoginNidePass")
                Case McLoginType.Auth
                    RemoveFromList("LoginAuthEmail", Ref.Name, "LoginAuthPass")
            End Select
            '指向被删账户的引用一并清掉，否则界面上会留一个点不开的空账户
            If McInstanceSelected IsNot Nothing Then
                Dim V = ParseRef(Settings.Get(Of String)(VersionAccountKey, Instance:=McInstanceSelected))
                If V IsNot Nothing AndAlso V.Type = Ref.Type AndAlso
                   String.Equals(V.Name, Ref.Name, StringComparison.OrdinalIgnoreCase) Then
                    Settings.Set(VersionAccountKey, "", Instance:=McInstanceSelected)
                End If
            End If
            Dim D = ParseRef(Settings.Get(Of String)(DefaultAccountKey))
            If D IsNot Nothing AndAlso D.Type = Ref.Type AndAlso String.Equals(D.Name, Ref.Name, StringComparison.OrdinalIgnoreCase) Then
                Settings.Set(DefaultAccountKey, "")
            End If
            BumpSerial()
            Return True
        Catch ex As Exception
            Logger.Warn(ex, $"移除账户失败（{Ref.Type}｜{Ref.Name}）")
            Return False
        End Try
    End Function

    ''' <summary>从 ¨ 列表里按名字（忽略大小写）删掉一项，可同时删配套的密码列表。</summary>
    Private Sub RemoveFromList(SettingName As String, Name As String, PassSettingName As String)
        Try
            Dim RawNames As String() = If(Settings.Get(Of String)(SettingName), "").Split("¨")
            Dim RawPass As String() = Nothing
            If PassSettingName IsNot Nothing Then
                RawPass = If(Settings.Get(Of String)(PassSettingName), "").Split("¨")
            End If
            Dim KeptNames As New List(Of String), KeptPass As New List(Of String)
            For i = 0 To RawNames.Length - 1
                If String.Equals(RawNames(i).Trim(), If(Name, "").Trim(), StringComparison.OrdinalIgnoreCase) Then Continue For
                If RawNames(i).Trim() = "" Then Continue For
                KeptNames.Add(RawNames(i).Trim())
                If RawPass IsNot Nothing Then KeptPass.Add(If(i < RawPass.Length, RawPass(i), ""))
            Next
            Settings.Set(SettingName, String.Join("¨", KeptNames))
            If RawPass IsNot Nothing Then Settings.Set(PassSettingName, String.Join("¨", KeptPass))
        Catch ex As Exception
            Logger.Warn(ex, "从账户列表移除失败")
        End Try
    End Sub

    ''' <summary>添加离线账户；成功返回空串，失败返回错误原因。</summary>
    Public Function AddOfflineAccount(Name As String) As String
        Name = Name.Trim
        If Name = "" Then Return "玩家名不能为空"
        If Not Name.RegexCheck("^[0-9A-Za-z_]+$") Then Return "玩家名只能包含英文、数字、下划线"
        If Name.Length > 16 Then Return "玩家名至多 16 个字符"
        Dim Names = GetListNames("LoginLegacyName")
        If Names.Any(Function(N) String.Equals(N, Name, StringComparison.OrdinalIgnoreCase)) Then Return "该用户名已存在"
        Names.Add(Name)
        Settings.Set("LoginLegacyName", String.Join("¨", Names))
        BumpSerial()
        Return ""
    End Function

    ''' <summary>添加/更新第三方账户（Nide / Auth / LittleSkin 的 ¨ 分隔存储）。</summary>
    Public Sub AddThirdPartyAccount(Token As String, Email As String, Pass As String)
        Dim Names As New List(Of String), Passs As New List(Of String)
        Dim RawNames = If(Settings.Get(Of String)("Login" & Token & "Email"), "").Split("¨")
        Dim RawPasss = If(Settings.Get(Of String)("Login" & Token & "Pass"), "").Split("¨")
        For i = 0 To RawNames.Length - 1
            If RawNames(i).Trim = "" Then Continue For
            Names.Add(RawNames(i))
            Passs.Add(If(i < RawPasss.Length, RawPasss(i), ""))
        Next
        Dim Idx = Names.FindIndex(Function(N) String.Equals(N.Trim(), Email.Trim(), StringComparison.OrdinalIgnoreCase))
        If Idx >= 0 Then
            Passs(Idx) = Pass
        Else
            Names.Add(Email) : Passs.Add(Pass)
        End If
        Settings.Set("Login" & Token & "Email", String.Join("¨", Names))
        Settings.Set("Login" & Token & "Pass", String.Join("¨", Passs))
        BumpSerial()
    End Sub

#End Region

#Region "查询 / 解析"

    ''' <summary>账户名是否仍存在于已保存的账户里（防止改名、删号后一直用旧名字）。忽略大小写。</summary>
    Public Function AccountExists(Ref As AccountRef) As Boolean
        If Ref Is Nothing OrElse String.IsNullOrWhiteSpace(Ref.Name) Then Return False
        Try
            Select Case Ref.Type
                Case McLoginType.Ms
                    Dim MsJson As JObject = ReadMsJson()
                    If MsJson Is Nothing Then Return False
                    Return FindMsKey(MsJson, Ref.Name) <> ""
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

    Private Function ReadMsJson() As JObject
        Try
            Dim J As JObject = Settings.Get(Of String)("LoginMsJson").DeserializeJson()
            If J Is Nothing Then Return New JObject
            Return J
        Catch
            Return New JObject
        End Try
    End Function

    ''' <summary>某个第三方登录方式下已保存的账户名列表（按存储顺序）。</summary>
    Public Function GetThirdPartyNames(Type As McLoginType) As List(Of String)
        Select Case Type
            Case McLoginType.Nide : Return GetListNames("LoginNideEmail")
            Case McLoginType.Auth : Return GetListNames("LoginAuthEmail")
            Case Else : Return New List(Of String)
        End Select
    End Function

    ''' <summary>取微软账户保存的 OAuth RefreshToken（账户名忽略大小写）。</summary>
    Public Function GetMsRefreshToken(Name As String) As String
        Try
            Dim J As JObject = ReadMsJson()
            Dim K As String = FindMsKey(J, Name)
            If K = "" OrElse J(K) Is Nothing Then Return ""
            Return If(J(K).ToString(), "").Trim()
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>在 LoginMsJson 里按名字（忽略大小写）找实际存储的键。</summary>
    Private Function FindMsKey(MsJson As JObject, Name As String) As String
        If MsJson Is Nothing OrElse String.IsNullOrWhiteSpace(Name) Then Return ""
        If MsJson(Name) IsNot Nothing Then Return Name
        For Each P As JProperty In MsJson.Properties()
            If String.Equals(P.Name, Name.Trim(), StringComparison.OrdinalIgnoreCase) Then Return P.Name
        Next
        Return ""
    End Function

    ''' <summary>把引用里的账户名换成存储里的实际写法（大小写以此为准）。</summary>
    Public Function Normalize(Ref As AccountRef) As AccountRef
        If Ref Is Nothing Then Return Nothing
        Try
            If Ref.Type = McLoginType.Ms Then
                Dim K As String = FindMsKey(ReadMsJson(), Ref.Name)
                If K <> "" Then Return New AccountRef With {.Type = Ref.Type, .Name = K}
            End If
        Catch
        End Try
        Return Ref
    End Function

    Private Function ParseRef(Raw As String) As AccountRef
        If String.IsNullOrWhiteSpace(Raw) Then Return Nothing
        Dim Parts = Raw.Split("|"c)
        If Parts.Length < 2 Then Return Nothing
        Try
            Return New AccountRef With {
                .Type = CType([Enum].Parse(GetType(McLoginType), Parts(0)), McLoginType),
                .Name = String.Join("|", Parts.Skip(1))}
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>按账户解析登录数据（供启动时 McLoginInput 使用）。</summary>
    Public Function ResolveLoginData(Ref As AccountRef) As McLoginData
        If Ref Is Nothing Then Return Nothing
        Select Case Ref.Type
            Case McLoginType.Ms
                Dim Token As String = ""
                Try
                    Dim MsJson As JObject = ReadMsJson()
                    Dim K As String = FindMsKey(MsJson, Ref.Name)
                    If K <> "" AndAlso MsJson(K) IsNot Nothing Then Token = MsJson(K).ToString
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

#End Region

#Region "界面通知"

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
                    If FrmLaunchLeft IsNot Nothing Then
                        FrmLaunchLeft.RefreshAccountMenuNow()
                        FrmLaunchLeft.RefreshHomeInfo()
                    End If
                    If FrmMain IsNot Nothing Then FrmMain.RefreshAccountAvatar()
                Catch ex As Exception
                    Logger.Warn(ex, "刷新账户界面失败")
                End Try
            End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "刷新账户界面失败")
        End Try
    End Sub

#End Region

End Module
