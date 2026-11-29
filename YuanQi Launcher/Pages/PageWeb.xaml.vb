Imports Microsoft.Web.WebView2.Core

''' <summary>
''' 启动器内嵌网页页：用 WebView2（Edge Chromium 内核）在启动器里单独打开网页。
''' </summary>
Public Class PageWeb

    Private PendingUrl As String
    Private IsCoreReady As Boolean
    Private IsInitializing As Boolean
    ''' <summary>网页是否已成功加载并显示（首次显示由 NavigationCompleted 驱动，规避原生白块与入场动画不匹配）。</summary>
    Private IsBrowserShown As Boolean = False

    '---- 微软登录：网页顶部的设备代码横幅 ----
    ''' <summary>本次由网页接管的微软登录会话；Nothing 表示当前网页没有在跑登录流程。</summary>
    Private LoginSession As MsLoginSession
    ''' <summary>还没挂上会话（页面还没建好内核）时先存着。</summary>
    Private PendingLoginSession As MsLoginSession
    ''' <summary>横幅状态：0 等待授权，1 已完成，2 出问题。</summary>
    Private LoginBannerState As Integer = 0
    Private LoginBannerMessage As String = ""
    ''' <summary>横幅第二行的阶段提示（代码提交后变成「请继续完成登录」）。</summary>
    Private LoginBannerNote As String = ""
    Private LoginBootstrapRegistered As Boolean = False
    ''' <summary>最近一次承载微软登录的网页实例：登录流程结束后用它把横幅改成「已完成」。</summary>
    Private Shared CurrentLoginPage As PageWeb = Nothing

    ''' <summary>当前是否有网页正在承载微软登录（有的话，结果由网页横幅展示，不需要再弹提示）。</summary>
    Public Shared ReadOnly Property HasLoginPage As Boolean
        Get
            Return CurrentLoginPage IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' 承载微软登录的网页是否已经显示出内容（内核就绪 + 首屏导航完成）。
    ''' 账户类型选择弹窗就是靠它判断「网页出来了没有」。
    ''' </summary>
    Public Shared ReadOnly Property LoginPageShown As Boolean
        Get
            Dim Page As PageWeb = CurrentLoginPage
            If Page Is Nothing Then Return False
            Try
                Return Page.IsCoreReady AndAlso Page.IsBrowserShown
            Catch
                Return False
            End Try
        End Get
    End Property

    ''' <summary>网页横幅上的按钮被点击了。参数：copy / cancel / back。</summary>
    Public Event LoginBannerAction As Action(Of String)

    ''' <summary>
    ''' 设置要打开的网址（页面未加载时延迟到 Loaded 后执行）。
    ''' </summary>
    Public Sub Navigate(Url As String)
        PendingUrl = Url
        If TxtAddress IsNot Nothing Then TxtAddress.Text = Url
        If IsLoaded Then
            If IsCoreReady Then
                DoNavigate()
            Else
                InitializeCore()
            End If
        End If
    End Sub

    Private Sub PageWeb_Loaded() Handles Me.Loaded
        AnimateEnter()
        If Not String.IsNullOrWhiteSpace(PendingUrl) Then
            If IsCoreReady Then
                DoNavigate()
            Else
                InitializeCore()
            End If
        End If
        '从页面栈返回时：网页已加载完成则直接显示
        If IsBrowserShown Then Browser.Visibility = Visibility.Visible
    End Sub

    ''' <summary>网页页组件入场：工具栏各组件与网页卡片依次淡入并上移归位。</summary>
    Private Sub AnimateEnter()
        Try
            Dim Elems As UIElement() = {BtnBack, BtnForward, BtnRefresh, TxtAddress, BtnExternal, PanWebCard}
            Dim Anims As New List(Of AniData)
            For i As Integer = 0 To Elems.Length - 1
                Dim Elem As UIElement = Elems(i)
                Dim Frame As FrameworkElement = CType(Elem, FrameworkElement)
                Dim Delay As Integer = i * 45
                Frame.Visibility = Visibility.Visible
                Elem.IsHitTestVisible = True
                Elem.Opacity = 0
                Elem.RenderTransform = New TranslateTransform(0, 14)
                Anims.Add(AaOpacity(Elem, 1, 220, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Elem, -14, 300, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
            Next
            AniStart(Anims.ToArray(), "PageWeb Enter")
        Catch ex As Exception
            Logger.Warn(ex, "网页页入场动画失败")
        End Try
    End Sub

    ''' <summary>
    ''' 网页页组件退场：依次淡出并上移，与入场动画对应。
    ''' 退出动画窗口约 110ms（随后页面即被替换），故节奏压缩；结束时必须推进页面状态机。
    ''' </summary>
    Public Overrides Sub TriggerExitAnimation(ParamArray Elements As FrameworkElement())
        Try
            Dim Elems As UIElement() = {BtnBack, BtnForward, BtnRefresh, TxtAddress, BtnExternal, PanWebCard}
            Dim Anims As New List(Of AniData)
            For i As Integer = 0 To Elems.Length - 1
                Dim Elem As UIElement = Elems(i)
                Dim Frame As FrameworkElement = CType(Elem, FrameworkElement)
                If Frame.Visibility = Visibility.Collapsed Then Continue For
                Dim Delay As Integer = i * 12
                Elem.IsHitTestVisible = False
                Anims.Add(AaOpacity(Elem, -Elem.Opacity, 70, Delay, New AniEaseInFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Elem, -8, 70, Delay, New AniEaseInFluent(AniEasePower.Weak)))
            Next
            Anims.Add(AaCode(
            Sub()
                For Each Elem In Elems
                    CType(Elem, FrameworkElement).Visibility = Visibility.Collapsed
                Next
                '快速切页时 PageOnForceExit 可能已把状态重置为 Empty 并取消本动画（同框架键），
                '此时不再推进状态机，避免重复触发异常
                If PageState = PageStates.PageExit Then PageOnExitAnimationFinished()
            End Sub,, True))
            AniStart(Anims.ToArray(), "PageRight PageChange " & PageUuid)
        Catch ex As Exception
            Logger.Warn(ex, "网页页退场动画失败")
            If PageState = PageStates.PageExit Then PageOnExitAnimationFinished() '动画失败时也要推进页面状态机
        End Try
    End Sub

    ''' <summary>
    ''' 异步初始化 WebView2 内核，完成后打开待加载地址。
    ''' </summary>
    Private Async Sub InitializeCore()
        If IsCoreReady OrElse IsInitializing Then Return
        IsInitializing = True
        Try
            ShowState("正在初始化浏览器内核…")
            Dim Env As CoreWebView2Environment = Await CoreWebView2Environment.CreateAsync(Nothing, Paths.Base & "YQL\WebView2")
            Await Browser.EnsureCoreWebView2Async(Env)
            IsCoreReady = True
            AddHandler Browser.CoreWebView2.NavigationStarting, AddressOf Core_NavigationStarting
            AddHandler Browser.CoreWebView2.NavigationCompleted, AddressOf Core_NavigationCompleted
            AddHandler Browser.CoreWebView2.SourceChanged, AddressOf Core_SourceChanged
            AddHandler Browser.CoreWebView2.HistoryChanged, AddressOf Core_HistoryChanged
            AddHandler Browser.CoreWebView2.NewWindowRequested, AddressOf Core_NewWindowRequested
            AddHandler Browser.CoreWebView2.WebMessageReceived, AddressOf Core_WebMessageReceived
            '微软登录：把横幅脚本注册成「每个新文档都执行」，这样页面在登录流程中来回跳转也不会丢；
            '注册之后再挂会话，避免第一次注入赶在脚本存在之前
            If PendingLoginSession IsNot Nothing Then
                If Not LoginBootstrapRegistered Then
                    Try
                        Await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(LoginBannerBootstrapJs)
                        LoginBootstrapRegistered = True
                    Catch ex As Exception
                        Logger.Warn(ex, "注册微软登录横幅脚本失败")
                    End Try
                End If
                AttachMsLogin(PendingLoginSession)
                PendingLoginSession = Nothing
            End If
            RegisterWebInstance(Me)
            RestoreCookiesTo(Me) '先恢复网页登录状态，再打开地址
            ShowState("")
            UpdateNavButtons()
            DoNavigate()
        Catch ex As Exception
            Logger.Error(ex, "初始化 WebView2 内核失败")
            ShowState("无法初始化浏览器内核（WebView2）" & vbCrLf &
                      "可能缺少 Microsoft Edge WebView2 运行时，请先在系统中安装。" & vbCrLf &
                      "也可以点右上角「在浏览器打开」。")
        Finally
            IsInitializing = False
        End Try
    End Sub

    Private Sub DoNavigate()
        Try
            If String.IsNullOrWhiteSpace(PendingUrl) Then Return
            If Not IsCoreReady Then Return
            '首次加载保留整页提示；后续导航只显示顶部进度条，不遮挡已显示的内容
            If Browser.Source Is Nothing Then ShowState("正在加载…")
            ShowProgress(True)
            Browser.Source = New Uri(PendingUrl)
        Catch ex As Exception
            ShowProgress(False)
            Logger.Warn(ex, $"在启动器内打开网页失败：{PendingUrl}")
            ShowState("无法打开该网页：" & ex.Message & vbCrLf & "可以点右上角「在浏览器打开」")
        End Try
    End Sub

    Private Sub ShowState(Text As String, Optional ShowActions As Boolean = False)
        Try
            LabState.Text = Text
            PanState.Opacity = If(String.IsNullOrWhiteSpace(Text), 0, 1)
            PanState.IsHitTestVisible = Not String.IsNullOrWhiteSpace(Text)
            If PanStateActions IsNot Nothing Then
                PanStateActions.Visibility = If(ShowActions AndAlso Not String.IsNullOrWhiteSpace(Text), Visibility.Visible, Visibility.Collapsed)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "更新网页状态失败")
        End Try
    End Sub

    ''' <summary>切换顶部加载进度条与「刷新 / 停止」按钮状态。</summary>
    Private Sub ShowProgress(IsLoading As Boolean)
        Try
            PanProgress.Visibility = If(IsLoading, Visibility.Visible, Visibility.Collapsed)
            BtnRefresh.Content = If(IsLoading, "停止", "刷新")
        Catch ex As Exception
            Logger.Warn(ex, "更新网页加载进度失败")
        End Try
    End Sub

    ''' <summary>根据浏览历史同步后退 / 前进按钮的可用状态。</summary>
    Private Sub UpdateNavButtons()
        Try
            If Not IsCoreReady Then Return
            BtnBack.IsEnabled = Browser.CoreWebView2.CanGoBack
            BtnForward.IsEnabled = Browser.CoreWebView2.CanGoForward
        Catch ex As Exception
            Logger.Warn(ex, "更新网页导航按钮状态失败")
        End Try
    End Sub

#Region "内核事件"

    ''' <summary>正在导航的地址（用于失败重试时回到同一个地址）。</summary>
    Private NavigatingUrl As String = ""
    ''' <summary>同一个地址已经自动重试过几次。</summary>
    Private NavRetryCount As Integer = 0
    ''' <summary>同一个地址最多自动重试几次（对付首次连接的偶发失败，比如正好赶上代理没热起来）。</summary>
    Private Const MaxNavRetry As Integer = 2

    Private Sub Core_NavigationStarting(sender As Object, e As CoreWebView2NavigationStartingEventArgs)
        ShowProgress(True)
        Dim Url As String = If(e.Uri, "")
        If Not String.Equals(Url, NavigatingUrl, StringComparison.OrdinalIgnoreCase) Then
            NavigatingUrl = Url
            NavRetryCount = 0 '换了地址就重新计数
        End If
    End Sub

    ''' <summary>这些错误多半是"再试一次就好"，值得自动重试。</summary>
    Private Shared Function IsTransientError(Status As CoreWebView2WebErrorStatus) As Boolean
        Select Case Status
            Case CoreWebView2WebErrorStatus.ConnectionAborted,
                 CoreWebView2WebErrorStatus.ConnectionReset,
                 CoreWebView2WebErrorStatus.Timeout,
                 CoreWebView2WebErrorStatus.ServerUnreachable,
                 CoreWebView2WebErrorStatus.ErrorHttpInvalidServerResponse,
                 CoreWebView2WebErrorStatus.CannotConnect,
                 CoreWebView2WebErrorStatus.Disconnected,
                 CoreWebView2WebErrorStatus.HostNameNotResolved,
                 CoreWebView2WebErrorStatus.UnexpectedError,
                 CoreWebView2WebErrorStatus.Unknown 'WebView2 有时把首次连接失败报成 Unknown，重试一次通常就好了
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Async Sub Core_NavigationCompleted(sender As Object, e As CoreWebView2NavigationCompletedEventArgs)
        ShowProgress(False)
        If e.IsSuccess Then
            '首次加载完成：此时页面已静止，原生网页块才显示，避免在入场动画中凭空出现
            If Not IsBrowserShown Then
                IsBrowserShown = True
                Browser.Visibility = Visibility.Visible
            End If
            ShowState("")
            '微软登录：每次导航完成都重新注入横幅（登录流程会在多个页面之间跳转）
            If LoginSession IsNot Nothing Then PushLoginBanner()
            SaveCookiesFrom(Me) '导航完成即保存登录状态（登录跳转完成后会被捕获）
            'CurseForge 这类站点首次访问可能撞上 Cloudflare 人机验证：盯一下，别让用户对着空白页干等
            CheckVerification(1)
        Else
            If e.WebErrorStatus = CoreWebView2WebErrorStatus.OperationCanceled Then Return '用户自己按了停止
            Dim Url As String = If(NavigatingUrl, If(Browser.Source?.ToString, ""))
            Logger.Warn($"在启动器内打开网页失败：{Url}（{e.WebErrorStatus}）")
            If IsTransientError(e.WebErrorStatus) AndAlso NavRetryCount < MaxNavRetry AndAlso Not String.IsNullOrWhiteSpace(Url) Then
                NavRetryCount += 1
                ShowState($"网页暂时打不开（{e.WebErrorStatus}），正在重试第 {NavRetryCount} 次…")
                '原生网页块会挡住提示文字，重试期间先藏起来
                Try
                    Browser.Visibility = Visibility.Collapsed
                    IsBrowserShown = False
                Catch ex As Exception
                    Logger.Warn(ex, "隐藏网页失败")
                End Try
                Try
                    Await System.Threading.Tasks.Task.Delay(900)
                    If IsCoreReady AndAlso IsLoaded Then
                        ShowProgress(True)
                        Browser.Source = New Uri(Url)
                        Return
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "重试打开网页失败")
                End Try
            End If
            ShowState($"网页加载失败：{e.WebErrorStatus}{vbCrLf}可以点下面的「重试」，或改用系统浏览器打开。", True)
            'WebView2 是原生窗口，永远盖在 WPF 内容上面，必须把它藏起来提示才看得见、点得到
            Try
                Browser.Visibility = Visibility.Collapsed
                IsBrowserShown = False
            Catch ex As Exception
                Logger.Warn(ex, "隐藏加载失败的网页失败")
            End Try
        End If
    End Sub

    ''' <summary>
    ''' 检测当前页面是不是 Cloudflare 之类的人机验证页；是的话隔几秒再看一次，
    ''' 一直过不去就提示用户改用系统浏览器（系统浏览器通常已经带着代理与验证 Cookie）。
    ''' Round：1 = 刚加载完，2 = 等过一次，3 = 已经在提示了，只看验证有没有自己通过。
    ''' </summary>
    Private Async Sub CheckVerification(Round As Integer)
        Try
            If Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
            Dim IsChallenge As Boolean = Await IsChallengePage()
            If Not IsChallenge Then
                If Round > 1 Then
                    Logger.Info("人机验证页面已通过，恢复正常显示")
                    ShowState("")
                End If
                Return
            End If
            Dim Url As String = If(NavigatingUrl, "")
            Select Case Round
                Case 1
                    Logger.Warn($"页面疑似人机验证，先等它自动通过：{Url}")
                    ShowState("正在等待人机验证自动通过…")
                    Await System.Threading.Tasks.Task.Delay(7000)
                    CheckVerification(2)
                Case 2
                    '不遮挡页面：验证页有时需要用户自己点一下，盖住反而没法过
                    Logger.Warn($"人机验证没能在内置浏览器里通过，建议改用系统浏览器：{Url}")
                    ShowState("")
                    Hint("这个网站的人机验证在内置浏览器里过不去，点右上角「在浏览器打开」用系统浏览器访问", HintType.Blue)
                    Await System.Threading.Tasks.Task.Delay(12000)
                    CheckVerification(3)
                Case Else
                    '已经在提示了：等用户操作，重新导航会重新走一遍流程
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "人机验证检测流程失败")
        End Try
    End Sub

    ''' <summary>当前页面是否是人机验证页（脚本判断失败时按"不是"处理）。</summary>
    Private Async Function IsChallengePage() As System.Threading.Tasks.Task(Of Boolean)
        Try
            Dim Result As String = Await Browser.CoreWebView2.ExecuteScriptAsync(VerificationScript)
            Return Result?.Trim = "1"
        Catch ex As Exception
            Logger.Warn(ex, "检测人机验证页面失败")
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 判断"是否人机验证页"的脚本：标题命中关键词，或者页面上有 Cloudflare 的验证容器/框架。
    ''' </summary>
    Private Const VerificationScript As String =
        "(function(){try{" &
        "var t=(document.title||'').toLowerCase();" &
        "var f=!!document.querySelector('#challenge-form,#cf-challenge-running,#challenge-stage,iframe[src*=\""challenges.cloudflare.com\""]');" &
        "var k=['just a moment','attention required','checking your browser','verify you are human','请稍候','正在验证','人机验证','安全验证'];" &
        "var m=false;for(var i=0;i<k.length;i++){if(t.indexOf(k[i])>=0){m=true;break;}}" &
        "return (m||f)?1:0;" &
        "}catch(e){return 0;}})()"

    Private Sub Core_HistoryChanged(sender As Object, e As EventArgs)
        UpdateNavButtons()
    End Sub

    ''' <summary>网页请求打开新窗口（如 target=_blank 链接）时改为在当前视图中打开。</summary>
    Private Sub Core_NewWindowRequested(sender As Object, e As CoreWebView2NewWindowRequestedEventArgs)
        Try
            e.Handled = True
            If Not String.IsNullOrWhiteSpace(e.Uri) Then Browser.Source = New Uri(e.Uri)
        Catch ex As Exception
            Logger.Warn(ex, "在当前视图打开新窗口链接失败")
        End Try
    End Sub

    Private Sub Core_SourceChanged(sender As Object, e As CoreWebView2SourceChangedEventArgs)
        Try
            If Browser.Source IsNot Nothing Then
                TxtAddress.Text = Browser.Source.ToString
                PendingUrl = TxtAddress.Text
            End If
        Catch ex As Exception
            Logger.Warn(ex, "同步网页地址失败")
        End Try
    End Sub

#End Region

#Region "微软登录横幅"

    ''' <summary>
    ''' 在启动器内打开微软登录页，并让网页顶部显示设备代码横幅。
    ''' 只在 UI 线程调用（登录流程会自己切到 UI 线程）。
    ''' </summary>
    Public Shared Function OpenForLogin(Session As MsLoginSession) As PageWeb
        Dim Page As New PageWeb
        Page.PendingLoginSession = Session
        Dim Url As String = If(Session Is Nothing OrElse Session.VerificationUri = "", "https://www.microsoft.com/link", Session.VerificationUri)
        Page.Navigate(Url)
        FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.Web, .Additional = {Url, Page}})
        CurrentLoginPage = Page
        Return Page
    End Function

    ''' <summary>把登录会话挂到这个网页上：注入横幅。</summary>
    Public Sub AttachMsLogin(Session As MsLoginSession)
        LoginSession = Session
        LoginBannerState = 0
        LoginBannerMessage = ""
        LoginBannerNote = ""
        PushLoginBanner()
    End Sub

    ''' <summary>更新横幅状态（0 等待授权 / 1 已完成 / 2 出问题）。</summary>
    Public Sub UpdateMsLoginBanner(State As Integer, Message As String)
        LoginBannerState = State
        LoginBannerMessage = If(Message, "")
        If State <> 0 Then LoginBannerNote = "" '阶段提示只属于「等待授权」这一段
        PushLoginBanner()
    End Sub

    ''' <summary>登录流程结束且账户已入池：横幅转成「已完成」。</summary>
    Public Shared Sub NotifyLoginFinished(AccountName As String)
        Dim Page As PageWeb = CurrentLoginPage
        If Page Is Nothing Then Return
        Try
            RunInUi(Sub() Page.UpdateMsLoginBanner(1, If(AccountName = "", "", $"账户已加入缘启：{AccountName}")))
        Catch ex As Exception
            Logger.Warn(ex, "更新登录横幅失败")
        End Try
    End Sub

    ''' <summary>登录过程中出错：横幅转成错误态。</summary>
    Public Shared Sub NotifyLoginFailed(Message As String)
        Dim Page As PageWeb = CurrentLoginPage
        If Page Is Nothing Then Return
        Try
            RunInUi(Sub() Page.UpdateMsLoginBanner(2, If(Message, "登录失败")))
        Catch ex As Exception
            Logger.Warn(ex, "更新登录横幅失败")
        End Try
    End Sub

    ''' <summary>把当前状态推给网页里的横幅脚本。</summary>
    Private Sub PushLoginBanner()
        If Not IsCoreReady OrElse LoginSession Is Nothing Then Return
        Try
            Dim Json As String = "{""state"":" & LoginBannerState &
                                 ",""code"":""" & JSString(LoginSession.UserCode) &
                                 """,""msg"":""" & JSString(LoginBannerMessage) &
                                 """,""note"":""" & JSString(LoginBannerNote) & """}"
            Browser.CoreWebView2.ExecuteScriptAsync("window.__yqlMsRender&&window.__yqlMsRender(" & Json & ")")
        Catch ex As Exception
            Logger.Warn(ex, "推送微软登录横幅失败")
        End Try
    End Sub

    ''' <summary>
    ''' 网页报告自己处在哪一步：0 还在输设备代码，1 已经跳到输账号密码的登录页。
    ''' 带「代码已提交」的提示只在这一步显示，且不弹气泡，免得打扰。
    ''' </summary>
    Private Sub ApplyMsLoginStage(Stage As Integer)
        Try
            If LoginSession Is Nothing OrElse LoginBannerState <> 0 Then Return
            Dim Note As String = ""
            If Stage = 1 Then Note = "代码已提交，请在网页里继续完成登录：输入账号密码、完成验证并同意授权"
            If Note = LoginBannerNote Then Return
            LoginBannerNote = Note
            PushLoginBanner()
            If Note <> "" Then Logger.Info("微软登录：网页已进入登录步骤")
        Catch ex As Exception
            Logger.Warn(ex, "更新微软登录阶段提示失败")
        End Try
    End Sub

    ''' <summary>转义成能塞进 JS 字符串里的文本。</summary>
    Private Shared Function JSString(Text As String) As String
        Return If(Text, "").Replace("\", "\\").Replace("""", "\""").Replace(vbCr, "").Replace(vbLf, " ")
    End Function

    ''' <summary>网页 → 启动器的消息：横幅上的按钮。</summary>
    Private Sub Core_WebMessageReceived(sender As Object, e As CoreWebView2WebMessageReceivedEventArgs)
        Try
            Dim Raw As String = e.WebMessageAsJson
            If String.IsNullOrWhiteSpace(Raw) Then Return
            '脚本里优先 postMessage 对象；万一拿到的是字符串再解一层
            Dim Token As JToken = Raw.DeserializeJson()
            Dim Json As JObject = TryCast(Token, JObject)
            If Json Is Nothing Then
                Dim Inner As String = If(TryCast(Token, JValue)?.Value?.ToString, "")
                If Inner <> "" Then Json = TryCast(Inner.DeserializeJson(), JObject)
            End If
            If Json Is Nothing Then Return
            Select Case If(Json("yql")?.ToString, "")
                Case "msstage"
                    ApplyMsLoginStage(If(Json("stage") Is Nothing, -1, Json("stage").ToObject(Of Integer)))
                Case "mslogin"
                    Dim ActionName As String = If(Json("action")?.ToString, "")
                    Logger.Info($"微软登录：网页横幅点击了「{ActionName}」")
                    If ActionName = "back" Then
                        '「返回启动器 / 关闭」由网页自己处理：登录流程可能已经结束、事件没了，
                        '但关掉这个网页这件事永远该生效
                        RunInUi(
                        Sub()
                            Try
                                FrmMain.PageChange(FormMain.PageType.Launch)
                            Catch ex As Exception
                                Logger.Warn(ex, "关闭登录网页失败")
                            End Try
                        End Sub)
                        Return
                    End If
                    RaiseEvent LoginBannerAction(ActionName)
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "处理网页消息失败")
        End Try
    End Sub

    ''' <summary>
    ''' 注入到每个新文档里的横幅脚本：定义 window.__yqlMsRender(cfg)，
    ''' 由启动器随时调用它来改写横幅内容；不依赖页面自己的脚本，也不受页面路由影响。
    ''' </summary>
    Private Const LoginBannerBootstrapJs As String =
        "(function(){" &
        "if(window.__yqlMsReady)return;window.__yqlMsReady=true;" &
        "function send(a){try{window.chrome.webview.postMessage({yql:'mslogin',action:a});}catch(e){}}" &
        "function sendStage(s){try{window.chrome.webview.postMessage({yql:'msstage',stage:s});}catch(e){}}" &
        "function mk(tag,style,text){var e=document.createElement(tag);if(style)e.setAttribute('style',style);if(text!=null)e.textContent=text;return e;}" &
        "function btn(id,text,primary,onclick){var b=mk('button','cursor:pointer;border:0;border-radius:7px;padding:7px 14px;font:13px/1 sans-serif;'+(primary?'background:#fff;color:#123c69;font-weight:700;':'background:rgba(255,255,255,.18);color:#fff;')+'transition:transform .12s ease,background .12s ease;',text);" &
        "b.id=id;b.type='button';b.onclick=onclick;b.onmousedown=function(){this.style.transform='scale(.94)';};b.onmouseup=function(){this.style.transform='scale(1)';};b.onmouseleave=function(){this.style.transform='scale(1)';};return b;}" &
        "function q(sel){try{return document.querySelector(sel);}catch(e){return null;}}" &
        "function detectStage(){" &
        "if(q('input[type=email]')||q('#i0116')||q('#i0118')||q('input[type=password]'))return 1;" &
        "if(q('#otc')||q('input[name=otc]')||q('#deviceCode')||q('input[type=tel]'))return 0;" &
        "return -1;}" &
        "var lastStage=-1;" &
        "window.__yqlMsRender=function(cfg){" &
        "var key=cfg?(cfg.state+'|'+cfg.code+'|'+cfg.msg+'|'+cfg.note):'';" &
        "window.__yqlMsCfg=cfg;" &
        "if(window.__yqlMsKey===key&&document.getElementById('yql-mslogin-bar'))return;" &
        "window.__yqlMsKey=key;" &
        "if(!document.body)return;" &
        "var old=document.getElementById('yql-mslogin-bar');if(old)old.remove();if(!cfg)return;" &
        "var bg=cfg.state===1?'#106c3a':(cfg.state===2?'#8c1d18':'#123c69');" &
        "var bar=mk('div','position:fixed;left:0;right:0;top:0;z-index:2147483647;display:flex;flex-direction:column;align-items:center;gap:6px;padding:11px 16px;background:'+bg+';color:#fff;font:14px/1.5 sans-serif;box-shadow:0 2px 14px rgba(0,0,0,.35);text-align:center;');" &
        "bar.id='yql-mslogin-bar';" &
        "var row=mk('div','display:flex;align-items:center;justify-content:center;flex-wrap:wrap;gap:6px;');" &
        "if(cfg.state===0){" &
        "if(cfg.note)bar.appendChild(mk('div','font-size:13.5px;font-weight:700;',cfg.note));" &
        "row.appendChild(mk('span','',cfg.note?'代码：':'请把下面这串代码输入到网页里完成登录：'));" &
        "row.appendChild(mk('b','font:700 18px/1 Consolas,monospace;letter-spacing:3px;padding:0 6px;',cfg.code));" &
        "row.appendChild(btn('yql-ms-copy',cfg.note?'重新复制':'复制代码',true,function(){send('copy');this.textContent='已复制';}));" &
        "row.appendChild(btn('yql-ms-cancel','取消',false,function(){send('cancel');}));" &
        "bar.appendChild(row);" &
        "}else if(cfg.state===1){" &
        "row.appendChild(mk('span','font-weight:700;font-size:15px;','已完成登录'));" &
        "row.appendChild(mk('span','opacity:.88;',cfg.msg||'账户已加入缘启'));" &
        "row.appendChild(btn('yql-ms-back','返回启动器',true,function(){send('back');}));" &
        "bar.appendChild(row);" &
        "}else{" &
        "row.appendChild(mk('span','',cfg.msg||'登录失败'));" &
        "row.appendChild(btn('yql-ms-close','关闭',false,function(){send('back');}));" &
        "bar.appendChild(row);" &
        "}" &
        "document.body.appendChild(bar);};" &
        "setInterval(function(){" &
        "if(!window.__yqlMsCfg)return;" &
        "var s=detectStage();" &
        "if(s>=0&&s!==lastStage){lastStage=s;sendStage(s);}" &
        "if(document.body&&!document.getElementById('yql-mslogin-bar'))window.__yqlMsRender(window.__yqlMsCfg);" &
        "},1000);" &
        "})();"
#End Region

#Region "网页登录状态持久化"

    'WebView2 的会话 Cookie（无过期时间的登录态）只保存在内存中，启动器关闭即失效；
    '强杀进程还可能丢失刚写入的持久 Cookie。此处把全部 Cookie 定期落盘，并在内核初始化时恢复，
    '使通过启动器打开的网页登录（含微软登录网页、论坛、皮肤站等）不随启动器关闭而失效。

    Private Shared ReadOnly CookieFilePath As String = Paths.Base & "YQL\WebCookies.json"
    Private Shared ReadOnly WebInstances As New List(Of PageWeb)
    Private Shared CookieSaveTimer As System.Windows.Threading.DispatcherTimer

    Private Shared Sub RegisterWebInstance(P As PageWeb)
        Try
            SyncLock WebInstances
                If Not WebInstances.Contains(P) Then WebInstances.Add(P)
            End SyncLock
            If CookieSaveTimer Is Nothing Then
                CookieSaveTimer = New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromSeconds(20)}
                AddHandler CookieSaveTimer.Tick, Sub() SaveCookiesAny()
                CookieSaveTimer.Start()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "注册网页实例失败")
        End Try
    End Sub

    Private Sub PageWeb_Unloaded(sender As Object, e As RoutedEventArgs) Handles Me.Unloaded
        Try
            SyncLock WebInstances
                WebInstances.Remove(Me)
            End SyncLock
        Catch
        End Try
        If CurrentLoginPage Is Me Then CurrentLoginPage = Nothing
    End Sub

    ''' <summary>从任意已就绪的网页实例保存全部 Cookie（定时与退出时调用）。</summary>
    Public Shared Sub SaveCookiesAny()
        Try
            SyncLock WebInstances
                For Each P As PageWeb In WebInstances
                    If P.IsCoreReady Then
                        SaveCookiesFrom(P)
                        Return
                    End If
                Next
            End SyncLock
        Catch ex As Exception
            Logger.Warn(ex, "保存网页登录状态失败")
        End Try
    End Sub

    ''' <summary>把内核中的全部 Cookie 序列化到本地文件（会话 Cookie 一并保存）。</summary>
    Private Shared Async Sub SaveCookiesFrom(P As PageWeb)
        Try
            If P?.IsCoreReady <> True Then Return
            Dim Cookies = Await P.Browser.CoreWebView2.CookieManager.GetCookiesAsync("")
            Dim Arr As New JArray
            For Each C In Cookies
                Dim Obj As New JObject
                Obj("Name") = C.Name
                Obj("Value") = C.Value
                Obj("Domain") = C.Domain
                Obj("Path") = C.Path
                Obj("IsSession") = C.IsSession
                Obj("Expires") = C.Expires '会话 Cookie 为 null
                Obj("IsSecure") = C.IsSecure
                Obj("IsHttpOnly") = C.IsHttpOnly
                Obj("SameSite") = C.SameSite.ToString()
                Arr.Add(Obj)
            Next
            Dim TempPath = CookieFilePath & ".tmp"
            IO.File.WriteAllText(TempPath, Arr.ToString(Newtonsoft.Json.Formatting.None))
            If IO.File.Exists(CookieFilePath) Then IO.File.Delete(CookieFilePath)
            IO.File.Move(TempPath, CookieFilePath)
            Logger.Trace($"已保存网页登录状态（{Arr.Count} 条 Cookie）")
        Catch ex As Exception
            Logger.Warn(ex, "保存网页登录状态失败")
        End Try
    End Sub

    ''' <summary>从本地文件恢复全部 Cookie，在首次导航前调用。</summary>
    Private Shared Sub RestoreCookiesTo(P As PageWeb)
        Try
            If P?.IsCoreReady <> True Then Return
            If Not IO.File.Exists(CookieFilePath) Then Return
            Dim Arr As JArray = JArray.Parse(IO.File.ReadAllText(CookieFilePath))
            Dim Manager = P.Browser.CoreWebView2.CookieManager
            Dim Count As Integer = 0
            For Each Obj As JObject In Arr
                Try
                    Dim Cookie = Manager.CreateCookie(Obj("Name").ToString, Obj("Value").ToString, Obj("Domain").ToString, Obj("Path").ToString)
                    If Obj("IsSession") IsNot Nothing AndAlso Not Obj("IsSession").ToObject(Of Boolean) AndAlso
                       Obj("Expires") IsNot Nothing AndAlso Obj("Expires").Type <> JTokenType.Null Then
                        Cookie.Expires = Obj("Expires").ToObject(Of Date)
                    End If
                    If Obj("IsSecure") IsNot Nothing Then Cookie.IsSecure = Obj("IsSecure").ToObject(Of Boolean)
                    If Obj("IsHttpOnly") IsNot Nothing Then Cookie.IsHttpOnly = Obj("IsHttpOnly").ToObject(Of Boolean)
                    If Obj("SameSite") IsNot Nothing Then Cookie.SameSite = CType([Enum].Parse(GetType(CoreWebView2CookieSameSiteKind), Obj("SameSite").ToString), CoreWebView2CookieSameSiteKind)
                    Manager.AddOrUpdateCookie(Cookie)
                    Count += 1
                Catch inner As Exception
                    Logger.Warn(inner, "恢复单条网页 Cookie 失败")
                End Try
            Next
            If Count > 0 Then Logger.Info($"已恢复网页登录状态（{Count} 条 Cookie）")
        Catch ex As Exception
            Logger.Warn(ex, "恢复网页登录状态失败")
        End Try
    End Sub

#End Region

#Region "工具栏"

    Private Sub BtnBack_Click() Handles BtnBack.Click
        Try
            If IsCoreReady AndAlso Browser.CoreWebView2.CanGoBack Then Browser.CoreWebView2.GoBack()
        Catch ex As Exception
            Logger.Warn(ex, "网页后退失败")
        End Try
    End Sub

    Private Sub BtnForward_Click() Handles BtnForward.Click
        Try
            If IsCoreReady AndAlso Browser.CoreWebView2.CanGoForward Then Browser.CoreWebView2.GoForward()
        Catch ex As Exception
            Logger.Warn(ex, "网页前进失败")
        End Try
    End Sub

    ''' <summary>
    ''' 供主窗口鼠标侧键调用：后退一页浏览历史。
    ''' </summary>
    Public Function TryBack() As Boolean
        Try
            If IsCoreReady AndAlso Browser.CoreWebView2.CanGoBack Then
                Browser.CoreWebView2.GoBack()
                Return True
            End If
        Catch ex As Exception
            Logger.Warn(ex, "侧键网页后退失败")
        End Try
        Return False
    End Function

    ''' <summary>
    ''' 供主窗口鼠标侧键调用：前进一页浏览历史。
    ''' </summary>
    Public Function TryForward() As Boolean
        Try
            If IsCoreReady AndAlso Browser.CoreWebView2.CanGoForward Then
                Browser.CoreWebView2.GoForward()
                Return True
            End If
        Catch ex As Exception
            Logger.Warn(ex, "侧键网页前进失败")
        End Try
        Return False
    End Function

    Private Sub BtnRefresh_Click() Handles BtnRefresh.Click
        Try
            If Not IsCoreReady Then Return
            If PanProgress.Visibility = Visibility.Visible Then
                Browser.CoreWebView2.Stop()
            Else
                Browser.CoreWebView2.Reload()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "网页刷新失败")
        End Try
    End Sub

    Private Sub TxtAddress_KeyDown(sender As Object, e As KeyEventArgs) Handles TxtAddress.KeyDown
        If e.Key <> Key.Enter Then Return
        e.Handled = True
        Dim Url As String = If(TxtAddress.Text, "").Trim
        If Url = "" Then Return
        If Not Url.Contains("://") Then
            If Url.Contains(".") Then
                Url = "https://" & Url
            Else
                Url = "https://www.bing.com/search?q=" & Uri.EscapeDataString(Url)
            End If
        End If
        PendingUrl = Url
        If IsCoreReady Then
            DoNavigate()
        Else
            InitializeCore()
        End If
    End Sub

    Private Sub BtnExternal_Click() Handles BtnExternal.Click
        Try
            Dim Url As String = If(PendingUrl, "")
            If String.IsNullOrWhiteSpace(Url) Then Url = If(TxtAddress.Text, "").Trim
            If String.IsNullOrWhiteSpace(Url) Then Return
            OpenWebsiteExternal(Url)
        Catch ex As Exception
            Logger.Warn(ex, "用系统浏览器打开网页失败")
        End Try
    End Sub

    ''' <summary>状态面板上的「重试」：重新打开当前地址，并重置自动重试计数。</summary>
    Private Sub BtnStateRetry_Click() Handles BtnStateRetry.Click
        Try
            Dim Url As String = If(NavigatingUrl, If(PendingUrl, ""))
            If String.IsNullOrWhiteSpace(Url) Then Url = If(TxtAddress.Text, "").Trim
            If String.IsNullOrWhiteSpace(Url) Then Return
            NavRetryCount = 0
            NavigatingUrl = Url
            PendingUrl = Url
            ShowState("正在重新加载…")
            Try
                Browser.Visibility = Visibility.Collapsed
                IsBrowserShown = False
            Catch ex As Exception
                Logger.Warn(ex, "隐藏网页失败")
            End Try
            If IsCoreReady Then
                ShowProgress(True)
                Browser.Source = New Uri(Url)
            Else
                InitializeCore()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "重试打开网页失败")
        End Try
    End Sub

    ''' <summary>状态面板上的「在浏览器打开」：改用系统默认浏览器访问当前地址。</summary>
    Private Sub BtnStateExternal_Click() Handles BtnStateExternal.Click
        Try
            Dim Url As String = If(NavigatingUrl, If(PendingUrl, If(TxtAddress.Text, "").Trim))
            If String.IsNullOrWhiteSpace(Url) Then Return
            OpenWebsiteExternal(Url)
        Catch ex As Exception
            Logger.Warn(ex, "用系统浏览器打开网页失败")
        End Try
    End Sub

#End Region

End Class
