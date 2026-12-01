Imports System.Net.Http
Imports System.Threading

''' <summary>微软登录（设备代码流程）的状态。</summary>
Public Enum MsLoginState
    ''' <summary>已给出代码，等用户在网页上授权。</summary>
    WaitingUser = 0
    ''' <summary>已拿到令牌。</summary>
    Authorized = 1
    ''' <summary>失败，原因见 Error。</summary>
    Failed = 2
    ''' <summary>被取消（用户点了取消，或登录加载器被中断）。</summary>
    Canceled = 3
End Enum

''' <summary>
''' 一次微软登录过程中的全部状态。
''' <para/>弹窗（MyMsgLogin）只是它的展示层：读 StatusText 显示进度、点了取消就调 <see cref="Cancel"/>，
''' 关掉弹窗不会再影响登录本身——轮询由 <see cref="MsLoginFlow"/> 独立跑完。
''' </summary>
Public Class MsLoginSession

    '---- 设备代码 ----
    Public ReadOnly DeviceCode As String
    Public ReadOnly UserCode As String
    Public ReadOnly VerificationUri As String
    Public ReadOnly IntervalSec As Integer
    ''' <summary>会话创建时间（GetTimeMs 口径）。</summary>
    Public ReadOnly CreatedTick As Long
    ''' <summary>设备代码有效期（秒）。</summary>
    Public ReadOnly ExpireSec As Integer

    '---- 结果 ----
    Public AccessToken As String = ""
    Public RefreshToken As String = ""
    Public [Error] As Exception
    Public State As MsLoginState = MsLoginState.WaitingUser
    ''' <summary>给网页横幅或回退弹窗显示的一句话状态。</summary>
    Public StatusText As String = "等待你在网页上完成授权……"

    Private UserSigningInFlag As Integer

    ''' <summary>
    ''' 用户是否已经离开设备代码输入页，进入账号登录、验证或授权页面。
    ''' 进入这一步后轮询会加速，授权完成时能更快反映到横幅。
    ''' </summary>
    Public ReadOnly Property IsUserSigningIn As Boolean
        Get
            Return Volatile.Read(UserSigningInFlag) <> 0
        End Get
    End Property

    ''' <summary>用户点了「取消」。</summary>
    Friend CancelRequested As Boolean = False

    ''' <summary>状态变化时的回调（可能在任意线程触发，回调方自行切 UI）。</summary>
    Public Observer As Action(Of MsLoginSession)

    Public Sub New(UserCode As String, DeviceCode As String, VerificationUri As String, IntervalSec As Integer, ExpireSec As Integer)
        Me.UserCode = If(UserCode, "").Trim()
        Me.DeviceCode = If(DeviceCode, "").Trim()
        Me.VerificationUri = If(VerificationUri, "").Trim()
        Me.IntervalSec = Math.Max(1, Math.Min(60, IntervalSec))
        Me.ExpireSec = Math.Max(60, ExpireSec)
        CreatedTick = GetTimeMs()
    End Sub

    ''' <summary>设备代码的过期时间（GetTimeMs 口径）。</summary>
    Public ReadOnly Property ExpireTick As Long
        Get
            Return CreatedTick + ExpireSec * 1000
        End Get
    End Property

    Public ReadOnly Property IsDone As Boolean
        Get
            Return State <> MsLoginState.WaitingUser
        End Get
    End Property

    Public Sub SetStatus(Text As String)
        StatusText = Text
        Notify()
    End Sub

    ''' <summary>网页已从输入设备代码进入账号登录流程。</summary>
    Public Sub MarkUserSigningIn()
        If Interlocked.Exchange(UserSigningInFlag, 1) <> 0 Then Return
        StatusText = "正在等待你在网页上完成登录和授权……"
        Notify()
    End Sub

    Public Sub MarkAuthorized()
        State = MsLoginState.Authorized
        StatusText = "授权完成，正在登录启动器……"
        Notify()
    End Sub

    Public Sub MarkFailed(Ex As Exception)
        [Error] = Ex
        State = MsLoginState.Failed
        StatusText = "登录失败：" & If(Ex Is Nothing, "未知错误", Ex.Message.TrimStart("$"))
        Notify()
    End Sub

    Public Sub MarkCanceled(Optional Text As String = "已取消登录")
        State = MsLoginState.Canceled
        StatusText = Text
        Notify()
    End Sub

    ''' <summary>用户点了取消：通知轮询线程尽快收工。</summary>
    Public Sub Cancel()
        CancelRequested = True
        SetStatus("正在取消……")
    End Sub

    Private Sub Notify()
        Try
            Observer?.Invoke(Me)
        Catch ex As Exception
        End Try
    End Sub

End Class

''' <summary>
''' 微软登录的「设备代码」流程。
''' <para/>完整流程一共只有三件事，全部由这里负责，界面（MyMsgLogin）不参与：
''' ① 向微软申请一组设备代码；② 弹出窗口、打开授权页、等用户在网页上完成授权；
''' ③ 轮询令牌，拿到就结束。弹窗被关掉只会取消这次登录，不会让流程停留在半路，
''' 也不会因为界面出问题而丢掉已经拿到的令牌。
''' </summary>
Public Module MsLoginFlow

    Private Const DeviceCodeUrl As String = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode"
    Private Const TokenUrl As String = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token"
    ''' <summary>轮询连续出错多少次就判定失败。</summary>
    Private Const MaxUnknownFailures As Integer = 5

    ''' <summary>
    ''' 跑一次完整的设备代码登录，成功后返回带令牌的会话；失败/取消时抛异常。
    ''' 会阻塞调用线程（通常就是登录加载器线程）。
    ''' </summary>
    ''' <param name="IsCanceled">加载器是否已被中断。</param>
    Public Function Run(IsCanceled As Func(Of Boolean)) As MsLoginSession
        '开源版没有内置 Client ID 时先挡住，免得被微软回一个看不懂的 AADSTS900144
        If String.IsNullOrWhiteSpace(OAuthClientId) Then
            Throw New Exception("这个版本没有内置微软登录的 Client ID，无法使用正版登录。" & vbCrLf &
                                "要启用的话，需要自己注册一个 Azure 应用（支持个人 Microsoft 账户、允许公共客户端），" & vbCrLf &
                                "再把它的 client_id 设到环境变量 YQL_MS_CLIENT_ID，然后重启启动器。")
        End If

Retry:
        Dim Session As MsLoginSession = RequestDeviceCode()
        '优先在启动器的内置网页里完成：网页顶部显示设备代码 + 复制按钮，登录完成后变成「已完成登录」
        Dim Page As PageWeb = Nothing
        Try
            Dim Opened As PageWeb = Nothing
            RunInUiWait(
            Sub()
                Opened = PageWeb.OpenForLogin(Session)
            End Sub)
            Page = Opened
        Catch ex As Exception
            Logger.Warn(ex, "微软登录：打开内置授权页失败，改用弹窗")
        End Try

        Dim OnBanner As Action(Of String) = Nothing
        If Page IsNot Nothing Then
            Session.Observer = Sub(S) PushBanner(Page, S)
            OnBanner = Sub(ActionName) HandleBannerAction(Session, ActionName)
            AddHandler Page.LoginBannerAction, OnBanner
            McLaunchLog($"微软登录：已在启动器内打开授权页，代码 {Session.UserCode}")
        Else
            '内置网页打不开（没有 WebView2 等）时退回弹窗，至少还能登
            Session.Observer = Nothing
            OpenDialog(Session)
        End If

        Try
            PollUntilDone(Session, IsCanceled)
        Finally
            If Page IsNot Nothing AndAlso OnBanner IsNot Nothing Then RemoveHandler Page.LoginBannerAction, OnBanner
        End Try

        Select Case Session.State
            Case MsLoginState.Canceled
                Throw New OperationCanceledException()
            Case MsLoginState.Failed
                If TypeOf Session.[Error] Is RestartException Then
                    '微软要求改用密码登录：提示之后整轮重来
                    If MyMsgBox($"请在登录时选择 {vbLQ}其他登录方法{vbRQ}，然后选择 {vbLQ}使用我的密码{vbRQ}。{vbCrLf}如果没有该选项，请选择 {vbLQ}设置密码{vbRQ}，设置完毕后再登录。",
                        "需要使用密码登录", "重新登录", "设置密码", "取消",
                        Button2Action:=Sub() OpenWebsite("https://account.live.com/password/Change")) = 1 Then GoTo Retry
                    Throw New OperationCanceledException()
                End If
                Throw If(Session.[Error], New Exception("微软登录失败"))
        End Select
        McLaunchLog("微软登录：授权完成，已取得令牌")
        Return Session
    End Function

    ''' <summary>向微软申请一组设备代码。</summary>
    Private Function RequestDeviceCode() As MsLoginSession
        McLaunchLog("微软登录：正在向微软申请设备代码")
        Dim Json As JObject = NetRequestByClientRetry(DeviceCodeUrl, HttpMethod.Post,
            Content:=$"client_id={OAuthClientId}&tenant=/consumers&scope=XboxLive.signin%20offline_access",
            ContentType:="application/x-www-form-urlencoded", RequireJson:=True).DeserializeJson()
        Dim Interval As Integer = 5
        Try
            If Json("interval") IsNot Nothing Then Interval = Json("interval").ToObject(Of Integer)
        Catch ex As Exception
            Logger.Warn(ex, "微软登录：读取轮询间隔失败，按 5 秒处理")
        End Try
        Dim Expire As Integer = 900
        Try
            If Json("expires_in") IsNot Nothing Then Expire = Json("expires_in").ToObject(Of Integer)
        Catch ex As Exception
            Logger.Warn(ex, "微软登录：读取设备代码有效期失败，按 15 分钟处理")
        End Try
        Dim Uri1 As String = If(Json("verification_uri") Is Nothing, "https://www.microsoft.com/link", Json("verification_uri").ToString)
        Dim Session As New MsLoginSession(If(Json("user_code") Is Nothing, "", Json("user_code").ToString),
                                          If(Json("device_code") Is Nothing, "", Json("device_code").ToString),
                                          Uri1, Interval, Expire)
        If Session.DeviceCode = "" OrElse Session.UserCode = "" Then Throw New Exception("微软没有返回有效的设备代码，请稍后重试。")
        McLaunchLog($"微软登录：设备代码 {Session.UserCode}，授权页 {Uri1}，有效期 {Session.ExpireSec} 秒")
        Return Session
    End Function

    ''' <summary>把会话状态映射成网页横幅状态推过去。</summary>
    Private Sub PushBanner(Page As PageWeb, Session As MsLoginSession)
        Try
            '用户离开设备代码页后不再显示代码，但保留一条「继续完成授权」的状态横幅。
            Dim BannerState As Integer = If(Session.IsUserSigningIn, PageWeb.LoginBannerAwaitingAuthorization, PageWeb.LoginBannerWaitingCode)
            Dim Text As String = ""
            Select Case Session.State
                Case MsLoginState.Authorized
                    BannerState = PageWeb.LoginBannerWorking
                    Text = "正在完成 Xbox / Minecraft 登录，请稍候。"
                Case MsLoginState.Failed
                    BannerState = PageWeb.LoginBannerFailed
                    Text = Session.StatusText
                Case MsLoginState.Canceled
                    BannerState = PageWeb.LoginBannerFailed
                    Text = "已取消登录"
            End Select
            RunInUi(Sub() Page.UpdateMsLoginBanner(BannerState, Text))
        Catch ex As Exception
            Logger.Warn(ex, "更新登录横幅失败")
        End Try
    End Sub

    ''' <summary>处理网页横幅上的按钮。</summary>
    Private Sub HandleBannerAction(Session As MsLoginSession, ActionName As String)
        Try
            Select Case ActionName
                Case "copy"
                    Try
                        '静默复制：网页上的按钮自己会把文字变成「已复制」，不再弹提示气泡
                        ClipboardSet(Session.UserCode, ShowSuccessHint:=False)
                    Catch ex As Exception
                        Logger.Warn(ex, "复制登录代码失败")
                    End Try
                Case "cancel"
                    McLaunchLog("微软登录：网页上点了取消")
                    Session.Cancel()
                '「返回启动器 / 关闭」由 PageWeb 自己处理，不经过这里
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "处理登录横幅按钮失败")
        End Try
    End Sub

    ''' <summary>把会话排进弹窗队列，并在后台打开授权页、复制代码。</summary>
    Private Sub OpenDialog(Session As MsLoginSession)
        Try
            WaitingMyMsgBox.Enqueue(New MyMsgBoxConverter With {
                .Content = Session, .Title = "登录 Minecraft", .ForceWait = True, .Type = MyMsgBoxType.Login})
        Catch ex As Exception
            Logger.Warn(ex, "微软登录：排队登录弹窗失败")
        End Try
        '回退路径（没有内置网页可用时）：用系统浏览器打开授权页，复制由弹窗里的按钮负责
        RunInNewThread(
        Sub()
            Try
                Thread.Sleep(1200)
                If Session.IsDone Then Return
                OpenWebsiteExternal(Session.VerificationUri)
            Catch ex As Exception
                Logger.Warn(ex, "微软登录：打开授权页失败")
            End Try
        End Sub, "Ms Login Open")
    End Sub

    ''' <summary>轮询令牌，直到拿到、失败、过期或被取消。</summary>
    Private Sub PollUntilDone(Session As MsLoginSession, IsCanceled As Func(Of Boolean))
        Session.SetStatus("等待你在网页上完成授权……")
        Dim Interval As Integer = Session.IntervalSec
        Dim UnknownFailures As Integer = 0
        Dim FastPollingDisabled As Boolean = False
        '先等一轮，但用户一离开设备代码页就立即结束等待，进入更积极的检查节奏
        SleepChecked(Session, IsCanceled, GetPollDelayMs(Session, Interval, FastPollingDisabled), WakeOnSigningIn:=True)
        Do While True
            If IsCanceled() Then
                Session.MarkCanceled("登录加载已被中断")
                Return
            End If
            If Session.CancelRequested Then
                Session.MarkCanceled("已取消登录")
                Return
            End If
            If GetTimeMs() > Session.ExpireTick Then
                Session.MarkFailed(New Exception("$登录用时太长啦，重新试试吧！"))
                Return
            End If
            Try
                Dim Body As String = NetRequestByClient(TokenUrl, HttpMethod.Post,
                    Content:="grant_type=urn:ietf:params:oauth:grant-type:device_code" & "&" &
                            "client_id=" & OAuthClientId & "&" &
                            "device_code=" & Session.DeviceCode & "&" &
                            "scope=XboxLive.signin%20offline_access",
                    ContentType:="application/x-www-form-urlencoded",
                    Timeout:=5000 + UnknownFailures * 5000, MakeLog:=False, RequireJson:=True)
                Dim Json As JObject = Body.DeserializeJson()
                Session.AccessToken = If(Json("access_token") Is Nothing, "", Json("access_token").ToString)
                Session.RefreshToken = If(Json("refresh_token") Is Nothing, "", Json("refresh_token").ToString)
                If Session.RefreshToken = "" Then
                    Session.MarkFailed(New Exception("$微软没有返回 RefreshToken，请重新登录。"))
                    Return
                End If
                Session.MarkAuthorized()
                Return
            Catch ex As Exception
                Dim Handled As Boolean = False
                If TypeOf ex Is HttpRequestCodeException Then
                    Dim Response As String = If(CType(ex, HttpRequestCodeException).Response, "")
                    Select Case True
                        Case Response.Contains("authorization_pending")
                            Session.SetStatus("还没在网页上完成授权，继续等待……")
                            Handled = True
                        Case Response.Contains("slow_down")
                            Interval = Math.Min(60, Interval + 5)
                            FastPollingDisabled = True '微软明确要求降速后，本次登录不再加速
                            Session.SetStatus($"微软要求放慢查询，间隔 {Interval} 秒")
                            Handled = True
                        Case Response.Contains("authorization_declined")
                            Session.MarkFailed(New Exception("$你拒绝了 缘启 申请的权限……")) : Return
                        Case Response.Contains("expired_token")
                            Session.MarkFailed(New Exception("$登录用时太长啦，重新试试吧！")) : Return
                        Case Response.Contains("Account security interrupt")
                            Session.MarkFailed(New Exception("$该账号由于安全问题无法登陆，请前往微软账户页获取更多信息。")) : Return
                        Case Response.Contains("service abuse")
                            Session.MarkFailed(New Exception("$非常抱歉，该账号已被微软封禁，无法登录。")) : Return
                        Case Response.Contains("AADSTS70000") '可能需要改用密码登录，见 #269
                            Session.MarkFailed(New RestartException) : Return
                        Case Else
                            McLaunchLog("微软登录：轮询返回了未识别的错误：" & Response.BeforeFirst(vbLf))
                    End Select
                ElseIf TypeOf ex Is FormatException Then
                    '网关/防火墙把响应截成了半截 JSON：下一次再来
                    Session.SetStatus("网络返回不完整，正在重试……")
                    Handled = True
                End If
                If Not Handled Then
                    UnknownFailures += 1
                    Logger.Warn(ex, $"微软登录：轮询第 {UnknownFailures} 次出错")
                    If UnknownFailures > MaxUnknownFailures Then
                        Session.MarkFailed(New Exception("$登录时一直连不上微软，请检查网络后重试。", ex))
                        Return
                    End If
                End If
            End Try
            SleepChecked(Session, IsCanceled, GetPollDelayMs(Session, Interval, FastPollingDisabled))
        Loop
    End Sub

    ''' <summary>
    ''' 用户还停在设备代码页时遵守微软给出的间隔；进入账号登录后缩短到最多 2 秒检查一次。
    ''' 一旦微软返回 slow_down，就恢复服务端要求的间隔，避免被限流。
    ''' </summary>
    Private Function GetPollDelayMs(Session As MsLoginSession, IntervalSec As Integer, FastPollingDisabled As Boolean) As Integer
        Dim ServerDelay As Integer = Math.Max(1000, IntervalSec * 1000)
        If Session.IsUserSigningIn AndAlso Not FastPollingDisabled Then Return Math.Min(ServerDelay, 2000)
        Return ServerDelay
    End Function

    ''' <summary>可被打断的等待：每 200ms 检查一次是否已取消；可提前响应用户进入登录页。</summary>
    Private Sub SleepChecked(Session As MsLoginSession, IsCanceled As Func(Of Boolean), Milliseconds As Integer, Optional WakeOnSigningIn As Boolean = False)
        Dim AlreadySigningIn As Boolean = Session.IsUserSigningIn
        Dim EndTick As Long = GetTimeMs() + Milliseconds
        Do While GetTimeMs() < EndTick
            If IsCanceled() OrElse Session.CancelRequested Then Return
            If WakeOnSigningIn AndAlso Not AlreadySigningIn AndAlso Session.IsUserSigningIn Then Return
            Thread.Sleep(Math.Min(200, Math.Max(1, CInt(EndTick - GetTimeMs()))))
        Loop
    End Sub

End Module
