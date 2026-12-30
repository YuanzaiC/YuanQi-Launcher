Imports Microsoft.Web.WebView2.Core

''' <summary>
''' 启动器内嵌网页页：用 WebView2（Edge Chromium 内核）在启动器里单独打开网页。
''' </summary>
Public Class PageWeb

    Private PendingUrl As String
    Private IsCoreReady As Boolean
    Private IsInitializing As Boolean
    ''' <summary>这个网页实例是否是为了打开翻译插件设置页而创建的：内核和扩展就绪后直接跳到设置页。</summary>
    Private OpenTranslationSettingsPending As Boolean = False
    ''' <summary>地址栏是否正在被用户编辑：编辑期间不让网页跳转把输入顶掉。</summary>
    Private AddressEditing As Boolean = False
    ''' <summary>程序自己在改地址栏文字（回填地址），这次的 TextChanged 不算用户输入。</summary>
    Private AddressSyncing As Boolean = False
    ''' <summary>网页是否已成功加载并显示（首次显示由 NavigationCompleted 驱动，规避原生白块与入场动画不匹配）。</summary>
    Private IsBrowserShown As Boolean = False
    ''' <summary>当前网页是否处于翻译状态（用于点亮工具栏的「译」按钮）。</summary>
    Private IsTranslationActive As Boolean = False
    ''' <summary>状态刷新版本号：点击切换或重新导航后，旧的状态查询结果不再覆盖新状态。</summary>
    Private TranslateStateVersion As Integer = 0

    '---- 微软登录：网页顶部的设备代码横幅 ----
    ''' <summary>本次由网页接管的微软登录会话；Nothing 表示当前网页没有在跑登录流程。</summary>
    Private LoginSession As MsLoginSession
    ''' <summary>还没挂上会话（页面还没建好内核）时先存着。</summary>
    Private PendingLoginSession As MsLoginSession
    ''' <summary>横幅状态：-1 不显示，0 等待输入代码，4 已提交代码等待授权，1 授权后正在完成启动器登录，2 成功，3 失败。</summary>
    Public Const LoginBannerHidden As Integer = -1
    Public Const LoginBannerWaitingCode As Integer = 0
    Public Const LoginBannerAwaitingAuthorization As Integer = 4
    Public Const LoginBannerWorking As Integer = 1
    Public Const LoginBannerSucceeded As Integer = 2
    Public Const LoginBannerFailed As Integer = 3
    Private LoginBannerState As Integer = LoginBannerWaitingCode
    Private LoginBannerMessage As String = ""
    Private LoginBannerNote As String = ""
    Private LoginBootstrapRegistered As Boolean = False
    Private LoginCodePageSeen As Boolean = False
    Private LoginUserSubmitted As Boolean = False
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
        If TxtAddress IsNot Nothing Then SetAddressText(Url)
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
        If OpenTranslationSettingsPending AndAlso String.IsNullOrWhiteSpace(PendingUrl) Then PendingUrl = "about:blank"
        If Not String.IsNullOrWhiteSpace(PendingUrl) Then
            If IsCoreReady Then
                DoNavigate()
            Else
                InitializeCore()
            End If
        End If
        '从页面栈返回时：网页已加载完成则直接显示
        If IsBrowserShown Then SetBrowserShown(True)
    End Sub

    ''' <summary>网页页组件入场：工具栏各组件与网页卡片依次淡入并上移归位。</summary>
    Private Sub AnimateEnter()
        Try
            '翻译开关开启时，「译」按键按工具栏中的位置一起入场，不再等内核和扩展加载完才单独出现
            Dim Elems As New List(Of UIElement) From {BtnBack, BtnForward, BtnRefresh, TxtAddress}
            Dim IsLogin As Boolean = PendingLoginSession IsNot Nothing OrElse LoginSession IsNot Nothing
            If Not IsLogin AndAlso Not OpenTranslationSettingsPending AndAlso Settings.Get(Of Boolean)("UiBrowserTranslate") Then
                Elems.Add(BtnTranslate)
            End If
            Elems.Add(BtnExternal)
            Elems.Add(PanWebCard)

            Dim Anims As New List(Of AniData)
            For i As Integer = 0 To Elems.Count - 1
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
            Dim Elems As UIElement() = {BtnBack, BtnForward, BtnRefresh, TxtAddress, BtnTranslate, BtnExternal, PanWebCard}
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
    ''' 复用 WebView2 环境，避免每次打开网页都重新拉起浏览器进程。
    ''' 普通网页使用开启扩展的配置目录并加载翻译扩展；微软登录使用独立且不加载扩展的配置目录，
    ''' 避免第三方扩展接触登录页面。
    ''' </summary>
    Private Shared _CoreEnv As CoreWebView2Environment = Nothing
    Private Shared _LoginCoreEnv As CoreWebView2Environment = Nothing
    Private Shared ReadOnly CoreEnvLock As New Object

    Private Shared Async Function GetCoreEnvAsync(UseExtensions As Boolean) As System.Threading.Tasks.Task(Of CoreWebView2Environment)
        Dim Existing As CoreWebView2Environment = Nothing
        SyncLock CoreEnvLock
            Existing = If(UseExtensions, _CoreEnv, _LoginCoreEnv)
        End SyncLock
        If Existing IsNot Nothing Then Return Existing
        Dim Options As New CoreWebView2EnvironmentOptions With {.AreBrowserExtensionsEnabled = UseExtensions}
        Dim DataDir As String = Paths.Base & If(UseExtensions, "YQL\WebView2", "YQL\WebView2Login")
        Dim Created As CoreWebView2Environment = Await CoreWebView2Environment.CreateAsync(Nothing, DataDir, Options)
        SyncLock CoreEnvLock
            If UseExtensions Then
                If _CoreEnv Is Nothing Then _CoreEnv = Created
                Return _CoreEnv
            Else
                If _LoginCoreEnv Is Nothing Then _LoginCoreEnv = Created
                Return _LoginCoreEnv
            End If
        End SyncLock
    End Function

    ''' <summary>
    ''' 异步初始化 WebView2 内核，完成后打开待加载地址。
    ''' </summary>
    Private Async Sub InitializeCore()
        If IsCoreReady OrElse IsInitializing Then Return
        IsInitializing = True
        Dim IsLoginFlow As Boolean = PendingLoginSession IsNot Nothing OrElse LoginSession IsNot Nothing
        Try
            ShowState("正在初始化浏览器内核…")
            '合成控件必须真的挂在视觉树上、参与渲染才能建出内核：
            'Visibility=Collapsed 的元素不参与合成，EnsureCoreWebView2Async 会一直等不到合成器，
            '表现就是永远停在「正在初始化浏览器内核…」。所以它常驻可见，靠透明度藏起来。
            SetBrowserShown(False)
            Dim Env As CoreWebView2Environment = Await GetCoreEnvAsync(Not IsLoginFlow)
            Dim InitTask As System.Threading.Tasks.Task = Browser.EnsureCoreWebView2Async(Env)
            Dim Guard As System.Threading.Tasks.Task = Await System.Threading.Tasks.Task.WhenAny(InitTask, System.Threading.Tasks.Task.Delay(15000))
            If Guard IsNot InitTask Then
                Logger.Warn("浏览器内核初始化超时")
                IsInitializing = False
                ShowState("浏览器内核初始化超时" & vbCrLf &
                          "可以点下面的「重试」，或改用系统浏览器打开。", True)
                Return
            End If
            Await InitTask '把初始化异常抛出来，交给下面的 Catch 显示
            IsCoreReady = True
            AddHandler Browser.CoreWebView2.NavigationStarting, AddressOf Core_NavigationStarting
            AddHandler Browser.CoreWebView2.DOMContentLoaded, AddressOf Core_DOMContentLoaded
            AddHandler Browser.CoreWebView2.NavigationCompleted, AddressOf Core_NavigationCompleted
            AddHandler Browser.CoreWebView2.SourceChanged, AddressOf Core_SourceChanged
            AddHandler Browser.CoreWebView2.HistoryChanged, AddressOf Core_HistoryChanged
            AddHandler Browser.CoreWebView2.NewWindowRequested, AddressOf Core_NewWindowRequested
            AddHandler Browser.CoreWebView2.WebMessageReceived, AddressOf Core_WebMessageReceived
            '外观补丁：每个新文档都注入一次，把 Chromium 那条又粗又方的滚动条换成细细的圆角款
            Try
                Await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebStyleBootstrapJs)
            Catch ex As Exception
                Logger.Warn(ex, "注入网页外观样式失败")
            End Try
            '普通网页加载随启动器附带的翻译扩展；微软登录流程使用不带扩展的独立环境，不在这里加载
            If Not IsLoginFlow Then
                Try
                    Await ModWebExtension.LoadBuiltInExtensionsAsync(Browser.CoreWebView2)
                Catch ex As Exception
                    Logger.Warn(ex, "加载内置网页扩展失败")
                End Try
                '扩展就绪后让工具栏的「译」按键淡入并归位，和其余工具栏按键的入场节奏一致
                UpdateTranslateButtonVisibility(Animate:=True)
            End If
            If OpenTranslationSettingsPending Then
                OpenTranslationSettingsPending = False
                Dim SettingsUrl As String = ModWebExtension.GetImmersiveSettingsUrl()
                If Not String.IsNullOrWhiteSpace(SettingsUrl) Then
                    PendingUrl = SettingsUrl
                Else
                    PendingUrl = ""
                    ShowState("翻译插件没有准备好，请稍后重试。" & vbCrLf & "可以返回后重新点一次「翻译设置」。", False)
                    Return
                End If
            End If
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
                      "也可以点右上角的浏览器图标。")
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
            ShowState("无法打开该网页：" & ex.Message & vbCrLf & "可以点右上角的浏览器图标用系统浏览器打开")
        End Try
    End Sub

    ''' <summary>
    ''' 显示 / 隐藏网页画面。
    ''' <para/>合成控件不能用 Visibility 隐藏（Collapsed 的元素不参与合成，内核根本初始化不出来），
    ''' 所以它永远保持 Visible，用透明度当开关，并顺手关掉命中测试，免得看不见的网页抢点击。
    ''' </summary>
    Private Sub SetBrowserShown(Show As Boolean)
        Try
            If PanBrowserHost Is Nothing Then Return
            PanBrowserHost.Opacity = If(Show, 1, 0)
            PanBrowserHost.IsHitTestVisible = Show
        Catch ex As Exception
            Logger.Warn(ex, "切换网页显示状态失败")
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

    ''' <summary>切换顶部加载进度条与「刷新 / 停止」图标键的状态。</summary>
    Private Sub ShowProgress(IsLoading As Boolean)
        Try
            PanProgress.Visibility = If(IsLoading, Visibility.Visible, Visibility.Collapsed)
            '图标键没有文字，只能靠图标本身表达状态：转圈的那支 = 刷新，方块 = 停止加载
            If IcoRefresh IsNot Nothing Then IcoRefresh.Visibility = If(IsLoading, Visibility.Collapsed, Visibility.Visible)
            If IcoStop IsNot Nothing Then IcoStop.Visibility = If(IsLoading, Visibility.Visible, Visibility.Collapsed)
            If BtnRefresh IsNot Nothing Then BtnRefresh.ToolTip = If(IsLoading, "停止加载当前网页", "重新加载当前网页")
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

    ''' <summary>
    ''' 注入到每个网页里的外观补丁：把 Chromium 默认那条又粗又方、还带箭头的滚动条，
    ''' 换成细细的圆角半透明款（轨道透明、拇指 6px、悬停加深）。
    ''' <para/>只动外观，不改页面结构与脚本，站点自己的滚动容器也一起变细。
    ''' <para/>优先用 Constructable Stylesheet（adoptedStyleSheets）挂样式：
    ''' 它不受站点 CSP 的 style-src 限制；老内核再退回 &lt;style&gt; 元素。
    ''' </summary>
    Private Const WebStyleBootstrapJs As String =
        "(function(){" &
        "if(window.__yqlScrollCss)return;window.__yqlScrollCss=true;" &
        "var css='html{scrollbar-width:thin;scrollbar-color:rgba(115,115,115,.34) transparent;}'+" &
        "'::-webkit-scrollbar{width:10px!important;height:10px!important;background:transparent!important;}'+" &
        "'::-webkit-scrollbar-track{background:transparent!important;}'+" &
        "'::-webkit-scrollbar-thumb{background-color:rgba(115,115,115,.34)!important;border:2px solid transparent!important;'+" &
        "'background-clip:content-box!important;border-radius:999px!important;min-height:40px!important;}'+" &
        "'::-webkit-scrollbar-thumb:hover{background-color:rgba(115,115,115,.55)!important;}'+" &
        "'::-webkit-scrollbar-thumb:active{background-color:rgba(115,115,115,.68)!important;}'+" &
        "'::-webkit-scrollbar-corner{background:transparent!important;}'+" &
        "'::-webkit-scrollbar-button{display:none!important;width:0!important;height:0!important;}'+" &
        "'::-webkit-resizer{display:none!important;}';" &
        "function done(){window.__yqlScrollDone=1;}" &
        "function apply(){try{" &
        "if(!document||window.__yqlScrollDone)return;" &
        "if(window.CSSStyleSheet&&('replaceSync' in CSSStyleSheet.prototype)){" &
        "try{var sh=new CSSStyleSheet();sh.replaceSync(css);" &
        "document.adoptedStyleSheets=(document.adoptedStyleSheets||[]).concat([sh]);done();return;}catch(e){}" &
        "}" &
        "if(document.getElementById('yql-scroll-css')){done();return;}" &
        "var root=document.head||document.documentElement;if(!root)return;" &
        "var s=document.createElement('style');s.id='yql-scroll-css';s.type='text/css';" &
        "s.appendChild(document.createTextNode(css));root.appendChild(s);done();" &
        "}catch(e){}}" &
        "apply();" &
        "try{document.addEventListener('DOMContentLoaded',apply,{once:true});}catch(e){document.addEventListener('DOMContentLoaded',apply,false);}" &
        "setTimeout(apply,400);setTimeout(apply,1500);" &
        "})();"

#Region "内核事件"

    ''' <summary>正在导航的地址（用于失败重试时回到同一个地址）。</summary>
    Private NavigatingUrl As String = ""
    ''' <summary>同一个地址已经自动重试过几次。</summary>
    Private NavRetryCount As Integer = 0
    ''' <summary>同一次导航最多自动重试几次（对付首次连接的偶发失败，比如正好赶上代理没热起来）。</summary>
    Private Const MaxNavRetry As Integer = 2
    ''' <summary>导航序号：每次顶层导航加一，用来区分 DOMContentLoaded 与 NavigationCompleted 是否属于同一次加载。</summary>
    Private _NavigationId As Integer = 0
    ''' <summary>已经处理过「页面可显示」回调的导航序号，避免 DOMContentLoaded 与 NavigationCompleted 重复执行收尾。</summary>
    Private _PageReadyHandledFor As Integer = -1
    ''' <summary>
    ''' 用户刚点了「停止」。置位后这一次 NavigationCompleted 一律当作"用户主动结束"，
    ''' 既不重试也不报错；新的导航开始时自动清掉，避免残留到下一次真正的失败上。
    ''' </summary>
    Private _UserStopped As Boolean = False

    Private Sub Core_NavigationStarting(sender As Object, e As CoreWebView2NavigationStartingEventArgs)
        _NavigationId += 1
        ShowProgress(True)
        '新的一次导航开始了：上一次的「停止」标记到此为止
        _UserStopped = False
        '新页面还没开始翻译，先取消旧页面的状态刷新并熄灭翻译按钮
        TranslateStateVersion += 1
        SetTranslateActive(False)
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

    ''' <summary>
    ''' 页面主体解析完成就立即显示并停止进度条，不再等所有图片、脚本和慢子资源全部加载完。
    ''' 有些站点（例如挂 Cloudflare 或统计脚本的 Wiki）主文档早已可读，但个别子资源会拖几十秒，
    ''' 只等 NavigationCompleted 会让用户一直对着「正在加载…」。
    ''' </summary>
    Private Sub Core_DOMContentLoaded(sender As Object, e As CoreWebView2DOMContentLoadedEventArgs)
        Try
            If _UserStopped Then Return
            HandlePageReady()
        Catch ex As Exception
            Logger.Warn(ex, "处理网页主体加载完成事件失败")
        End Try
    End Sub

    Private Sub HandlePageReady()
        If Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
        '首次加载完成：页面主体已可显示，原生网页块马上显示
        If Not IsBrowserShown Then
            IsBrowserShown = True
            SetBrowserShown(True)
        End If
        ShowState("")
        ShowProgress(False)
        If _PageReadyHandledFor = _NavigationId Then Return
        _PageReadyHandledFor = _NavigationId
        '微软登录：页面主体就绪就注入横幅，登录流程在多个页面之间跳转时每次都重新挂
        If LoginSession IsNot Nothing Then PushLoginBanner()
        '扩展的内容脚本可能稍晚才把翻译状态写进页面，隔几个时间点同步一次按钮状态
        RefreshTranslateStateAsync(350, 650, 1300)
        'CurseForge 这类站点首次访问可能撞上 Cloudflare 人机验证：主体一出来就盯一下，别等整页加载完
        CheckVerification(1)
    End Sub

    Private Async Sub Core_NavigationCompleted(sender As Object, e As CoreWebView2NavigationCompletedEventArgs)
        '用户自己按了停止：不重试、不弹失败提示，页面保持停止前的样子
        If _UserStopped Then
            ShowProgress(False)
            _UserStopped = False
            NavRetryCount = 0
            Logger.Info("用户停止了网页加载")
            Return
        End If
        If e.IsSuccess Then
            HandlePageReady()
            SaveCookiesFrom(Me) '导航完成即保存登录状态（登录跳转完成后会被捕获）
        Else
            If e.WebErrorStatus = CoreWebView2WebErrorStatus.OperationCanceled Then Return '用户自己按了停止或被新的导航取代
            ShowProgress(False)
            Dim Url As String = If(NavigatingUrl, If(Browser.Source?.ToString, ""))
            Logger.Warn($"在启动器内打开网页失败：{Url}（{e.WebErrorStatus}）")
            If IsTransientError(e.WebErrorStatus) AndAlso NavRetryCount < MaxNavRetry AndAlso Not String.IsNullOrWhiteSpace(Url) Then
                NavRetryCount += 1
                ShowState($"网页暂时打不开（{e.WebErrorStatus}），正在重试第 {NavRetryCount} 次…")
                '原生网页块会挡住提示文字，重试期间先藏起来
                Try
                    SetBrowserShown(False)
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
                SetBrowserShown(False)
                IsBrowserShown = False
            Catch ex As Exception
                Logger.Warn(ex, "隐藏加载失败的网页失败")
            End Try
        End If
    End Sub

    ''' <summary>
    ''' 检测当前页面是不是 Cloudflare 之类的人机验证页；是的话只记日志并稍后再看一次是否通过，
    ''' 页面本身始终保留显示和可点击状态，用户可以自己勾选或完成验证，不弹提示催着换浏览器。
    ''' Round：1 = 刚出现验证页，2 = 过一会儿复查是否已通过。
    ''' </summary>
    Private Async Sub CheckVerification(Round As Integer)
        Try
            If Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
            Dim IsChallenge As Boolean = Await IsChallengePage()
            If Not IsChallenge Then
                If Round > 1 Then Logger.Info("人机验证页面已通过，恢复正常显示")
                Return
            End If
            Dim Url As String = If(NavigatingUrl, "")
            If Round = 1 Then
                Logger.Info($"页面出现人机验证，保持页面可操作，等用户自行完成或自动通过：{Url}")
                '验证页可能需要用户自己点一下，绝不能盖住它或收起它
                ShowState("")
                Await System.Threading.Tasks.Task.Delay(6000)
                CheckVerification(2)
            Else
                Logger.Info($"人机验证仍在进行，页面继续保持可操作：{Url}")
            End If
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
            If Browser.Source Is Nothing Then Return
            PendingUrl = Browser.Source.ToString
            '切换网页/扩展设置页时同步翻译按键的显示状态
            UpdateTranslateButtonVisibility()
            '用户正在地址栏里打字时不回填：否则网页自己跳一次就能把输入清掉
            If AddressEditing Then Return
            SetAddressText(PendingUrl)
        Catch ex As Exception
            Logger.Warn(ex, "同步网页地址失败")
        End Try
    End Sub

    ''' <summary>把地址栏填成指定文字；这次改动不算用户编辑。</summary>
    Private Sub SetAddressText(Text As String)
        If TxtAddress Is Nothing Then Return
        Try
            AddressSyncing = True
            TxtAddress.Text = If(Text, "")
        Catch ex As Exception
        Finally
            AddressSyncing = False
        End Try
    End Sub

    ''' <summary>把地址栏还原成网页当前的真实地址（回车没生效、按 Esc、点到别处时用）。</summary>
    Private Sub SyncAddressFromBrowser()
        Try
            If Not IsCoreReady OrElse Browser.Source Is Nothing Then Return
            SetAddressText(Browser.Source.ToString)
        Catch ex As Exception
            Logger.Warn(ex, "回填网页地址失败")
        End Try
    End Sub

#End Region

    ''' <summary>
    ''' 在启动器的内置网页里打开「沉浸式翻译」的设置页。
    ''' 新开一个网页实例，等内核与扩展加载好之后直接导航到扩展的新版设置页，避免旧入口跳转把导航打断。
    ''' </summary>
    Public Shared Sub OpenTranslationSettings()
        Try
            If Not Settings.Get(Of Boolean)("UiBrowserTranslate") Then
                Hint("请先在「设置 - 通用 - 启动器」里开启浏览器翻译", HintType.Blue, False)
                Return
            End If
            Dim Page As New PageWeb
            Page.OpenTranslationSettingsPending = True
            Page.PendingUrl = "about:blank"
            FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.Web, .Additional = {"翻译设置", Page}})
        Catch ex As Exception
            Logger.Warn(ex, "打开翻译插件设置页失败")
            Hint("打开翻译设置失败，请稍后再试", HintType.Red, False)
        End Try
    End Sub

    ''' <summary>浏览器翻译开关变化时，同步所有已打开网页的「译」按钮；关闭时顺手把正在翻译的页面恢复原文。</summary>
    Public Shared Sub NotifyBrowserTranslateSettingChanged(Enabled As Boolean)
        Try
            Dim Pages As PageWeb()
            SyncLock WebInstances
                Pages = WebInstances.ToArray()
            End SyncLock
            For Each P As PageWeb In Pages
                Dim Target As PageWeb = P
                RunInUi(Sub() Target.ApplyBrowserTranslateSetting(Enabled))
            Next
        Catch ex As Exception
            Logger.Warn(ex, "同步已打开网页的翻译按钮失败")
        End Try
    End Sub

    Private Sub ApplyBrowserTranslateSetting(Enabled As Boolean)
        Try
            If Not Enabled Then DisableTranslationOnCurrentPageAsync()
            UpdateTranslateButtonVisibility(Animate:=False)
        Catch ex As Exception
            Logger.Warn(ex, "应用浏览器翻译开关失败")
        End Try
    End Sub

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
        LoginBannerState = LoginBannerWaitingCode
        LoginBannerMessage = ""
        LoginBannerNote = ""
        LoginCodePageSeen = False
        LoginUserSubmitted = False
        PushLoginBanner()
    End Sub

    ''' <summary>更新横幅状态；具体状态值见 LoginBannerWaitingCode 等常量。</summary>
    Public Sub UpdateMsLoginBanner(State As Integer, Message As String)
        LoginBannerState = State
        LoginBannerMessage = If(Message, "")
        If State <> LoginBannerWaitingCode Then LoginBannerNote = ""
        PushLoginBanner()
    End Sub

    ''' <summary>启动器登录流程结束且账户已入池：横幅显示最终成功结果。</summary>
    Public Shared Sub NotifyLoginFinished(AccountName As String)
        Dim Page As PageWeb = CurrentLoginPage
        If Page Is Nothing Then Return
        Try
            RunInUi(Sub() Page.UpdateMsLoginBanner(LoginBannerSucceeded, If(AccountName = "", "账户已加入缘启", $"账户已加入缘启：{AccountName}")))
        Catch ex As Exception
            Logger.Warn(ex, "更新登录横幅失败")
        End Try
    End Sub

    ''' <summary>启动器登录流程结束但失败：横幅显示最终失败原因。</summary>
    Public Shared Sub NotifyLoginFailed(Message As String)
        Dim Page As PageWeb = CurrentLoginPage
        If Page Is Nothing Then Return
        Try
            RunInUi(Sub() Page.UpdateMsLoginBanner(LoginBannerFailed, If(String.IsNullOrWhiteSpace(Message), "登录失败", Message.TrimStart("$"))))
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
    ''' 网页报告自己处在哪一步：0 还在输设备代码，1 已经进入账号登录流程。
    ''' 代码输入页显示设备代码；离开后横幅改为提示用户继续完成微软授权。
    ''' </summary>
    Private Sub ApplyMsLoginStage(Stage As Integer)
        Try
            If LoginSession Is Nothing Then Return
            If Stage = 0 Then
                '只有用户确实提交过代码后才禁止退回代码页；普通页面跳转不能把代码横幅锁掉。
                If LoginUserSubmitted Then Return
                LoginCodePageSeen = True
                LoginBannerState = LoginBannerWaitingCode
                LoginBannerMessage = ""
                LoginBannerNote = ""
                PushLoginBanner()
                Return
            End If
            If Stage = 2 Then
                '网页点击“允许访问”、回车或提交表单时发送的明确提交信号。
                LoginUserSubmitted = True
                ShowMsLoginAwaitingAuthorization()
                Return
            End If
            If Stage <> 1 Then Return
            '没真正显示过代码页时的授权页文字只是跳转过程，不能据此提前撤掉代码横幅。
            If Not LoginCodePageSeen Then Return
            LoginUserSubmitted = True
            ShowMsLoginAwaitingAuthorization()
        Catch ex As Exception
            Logger.Warn(ex, "更新微软登录阶段提示失败")
        End Try
    End Sub

    ''' <summary>用户已提交设备代码：横幅切换为等待微软授权。</summary>
    Private Sub ShowMsLoginAwaitingAuthorization()
        LoginSession.MarkUserSigningIn()
        If LoginBannerState <> LoginBannerWaitingCode Then Return
        LoginBannerState = LoginBannerAwaitingAuthorization
        LoginBannerMessage = "已提交代码，请登录 Microsoft 账户完成授权。"
        LoginBannerNote = ""
        PushLoginBanner()
        Logger.Info("微软登录：代码已提交，横幅切换为等待授权提示")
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
        "function btn(id,text,primary,onclick){var b=mk('button','cursor:pointer;border:0;border-radius:7px;padding:7px 14px;font:13px/1 sans-serif;transition:transform .12s ease,background .12s ease;'+(primary?'background:#fff;color:#123c69;font-weight:700;':'background:rgba(255,255,255,.18);color:#fff;'),text);" &
        "b.id=id;b.type='button';b.onclick=onclick;b.onmousedown=function(){this.style.transform='scale(.94)';};b.onmouseup=function(){this.style.transform='scale(1)';};b.onmouseleave=function(){this.style.transform='scale(1)';};return b;}" &
        "function q(sel){try{return document.querySelector(sel);}catch(e){return null;}}" &
        "function vis(sel){var e=q(sel);try{return !!e&&(e.offsetWidth>0||e.offsetHeight>0||e.getClientRects().length>0);}catch(x){return false;}}" &
        "function bodyText(){try{return ((document.body&&(document.body.innerText||document.body.textContent))||'').toLowerCase();}catch(e){return '';}}" &
        "function hasAny(a){var t=bodyText();for(var i=0;i<a.length;i++){if(t.indexOf(a[i])>=0)return true;}return false;}" &
        "function shown(e){try{return !!e&&(e.offsetWidth>0||e.offsetHeight>0||e.getClientRects().length>0)&&getComputedStyle(e).visibility!=='hidden';}catch(x){return false;}}" &
        "function visibleTextHasAny(sel,a){try{var es=document.querySelectorAll(sel);for(var i=0;i<es.length;i++){if(!shown(es[i]))continue;var t=((es[i].innerText||es[i].textContent)||'').toLowerCase();for(var j=0;j<a.length;j++){if(t.indexOf(a[j])>=0)return true;}}}catch(x){}return false;}" &
        "function isDeviceCodePage(){" &
        "if(vis('#deviceCode')||vis('input[name=deviceCode]'))return true;" &
        "try{var ins=document.querySelectorAll('input');for(var i=0;i<ins.length;i++){if(!shown(ins[i]))continue;var t=((ins[i].getAttribute('placeholder')||'')+' '+(ins[i].getAttribute('aria-label')||'')+' '+(ins[i].name||'')+' '+(ins[i].id||'')).toLowerCase();if(t.indexOf('代码')>=0||t.indexOf('code')>=0)return true;}}catch(x){}" &
        "return hasAny(['输入代码以允许访问','输入应用或设备上显示的代码','enter code to allow access','enter the code displayed on your app or device']);}" &
        "function isAuthPage(){" &
        "if(vis('#idBtn_Accept')||vis('#idBtn_Back')||vis('#consentPage')||vis('#aadconsent')||vis('[data-testid=consent]'))return true;" &
        "return hasAny(['是否允许此应用访问你的信息','需要得到你的许可','permissions requested','stay signed in','保持登录状态','verify your email','验证你的电子邮件','正在检查你的代码','正在登录你的账户','checking your code','signing you in']);}" &
        "function detectStage(){" &
        "if(isDeviceCodePage())return 0;" &
        "if(vis('input[type=email]')||vis('input[type=password]')||vis('#i0116')||vis('#i0118')||vis('input[name=loginfmt]')||vis('input[name=passwd]')||vis('#otc')||vis('input[name=otc]')||vis('input[type=tel]'))return 1;" &
        "if(isAuthPage())return 1;" &
        "return -1;}" &
        "var lastStage=-1;var sawCodePage=false;" &
        "window.__yqlMsRender=function(cfg){" &
        "window.__yqlMsCfg=cfg;" &
        "if(!document.body)return;" &
        "var stage=detectStage();" &
        "if(cfg&&cfg.state===0&&window.__yqlMsSubmitted){cfg=Object.assign({},cfg,{state:4,note:''});}" &
        "var key=cfg?(cfg.state+'|'+cfg.code+'|'+cfg.msg+'|'+cfg.note):'';" &
        "var exists=!!document.getElementById('yql-mslogin-bar');" &
        "if(window.__yqlMsKey===key&&((!cfg||cfg.state===-1)?!exists:exists))return;" &
        "window.__yqlMsKey=key;" &
        "var old=document.getElementById('yql-mslogin-bar');if(old)old.remove();" &
        "if(!cfg||cfg.state===-1)return;" &
        "var bg=cfg.state===1?'#165a9c':(cfg.state===2?'#106c3a':(cfg.state===3?'#8c1d18':'#123c69'));" &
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
        "}else if(cfg.state===4){" &
        "row.appendChild(mk('span','font-weight:700;font-size:15px;','已提交代码，请登录 Microsoft 账户完成授权……'));" &
        "row.appendChild(mk('span','opacity:.88;','授权完成后会自动继续登录，请稍候。'));" &
        "bar.appendChild(row);" &
        "}else if(cfg.state===1){" &
        "row.appendChild(mk('span','font-weight:700;font-size:15px;','授权完成，正在登录启动器……'));" &
        "row.appendChild(mk('span','opacity:.88;',cfg.msg||'正在完成 Xbox / Minecraft 登录，请稍候。'));" &
        "bar.appendChild(row);" &
        "}else if(cfg.state===2){" &
        "row.appendChild(mk('span','font-weight:700;font-size:15px;','登录成功'));" &
        "row.appendChild(mk('span','opacity:.88;',cfg.msg||'账户已加入缘启'));" &
        "row.appendChild(btn('yql-ms-back','返回启动器',true,function(){send('back');}));" &
        "bar.appendChild(row);" &
        "}else{" &
        "row.appendChild(mk('span','font-weight:700;font-size:15px;','登录失败'));" &
        "row.appendChild(mk('span','opacity:.88;',cfg.msg||'请返回启动器后重试'));" &
        "row.appendChild(btn('yql-ms-back','返回启动器',true,function(){send('back');}));" &
        "bar.appendChild(row);" &
        "}" &
        "document.body.appendChild(bar);};" &
        "function markSubmitted(force){" &
        "if(window.__yqlMsSubmitted)return;if(!force&&!isDeviceCodePage()&&!sawCodePage)return;" &
        "window.__yqlMsSubmitted=true;window.__yqlMsLeftCode=true;" &
        "if(lastStage!==2){lastStage=2;sendStage(2);}" &
        "if(window.__yqlMsCfg&&window.__yqlMsRender)window.__yqlMsRender(window.__yqlMsCfg);}" &
        "document.addEventListener('click',function(e){" &
        "var t=e.target;var b=t&&t.closest?t.closest('button,input[type=submit],[role=button]'):null;if(!b)return;" &
        "var x=(((b.innerText||b.value||'')+'')+' '+(b.getAttribute('aria-label')||'')).toLowerCase();" &
        "if(/允许访问|allow access/.test(x))markSubmitted(true);" &
        "else if(/继续|continue|下一步|next/.test(x)&&(isDeviceCodePage()||sawCodePage))markSubmitted(false);},true);" &
        "document.addEventListener('submit',function(){markSubmitted(true);},true);" &
        "document.addEventListener('keydown',function(e){if(e.key==='Enter'&&isDeviceCodePage())markSubmitted(true);},true);" &
        "function tick(){" &
        "var s=detectStage();" &
        "if(s===0&&!window.__yqlMsSubmitted){sawCodePage=true;if(lastStage!==0){lastStage=0;sendStage(0);}}" &
        "var cfg=window.__yqlMsCfg;" &
        "var bar=document.getElementById('yql-mslogin-bar');" &
        "if(document.body&&cfg&&!bar)window.__yqlMsRender(cfg);" &
        "}" &
        "setTimeout(tick,200);setInterval(tick,750);" &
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
                '先立牌子再停：Stop() 之后 WebView2 报的错误码并不固定，
                '有时是 OperationCanceled，有时是 Unknown / ConnectionAborted。
                '只靠错误码判断的话，后两种会被当成网络故障自动重试，表现就是"点了停止又自己转起来"。
                _UserStopped = True
                Browser.CoreWebView2.Stop()
            Else
                Browser.CoreWebView2.Reload()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "网页刷新失败")
        End Try
    End Sub

    ''' <summary>地址栏打字：从这一刻起算"用户编辑中"，网页的跳转不再顶掉输入。</summary>
    Private Sub TxtAddress_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TxtAddress.TextChanged
        If AddressSyncing Then Return
        AddressEditing = True
    End Sub

    ''' <summary>离开地址栏却没回车：把没生效的输入还原成当前网页地址。</summary>
    ''' <para/>延后一拍再判断：点进框、拖动选字这类操作中间可能有瞬时的焦点跳变，
    ''' 立刻回填会把用户刚选好的内容冲掉。
    ''' </summary>
    Private Sub TxtAddress_LostFocus(sender As Object, e As RoutedEventArgs) Handles TxtAddress.LostFocus
        If Not AddressEditing Then Return
        Dispatcher.BeginInvoke(New Action(
            Sub()
                If TxtAddress Is Nothing OrElse TxtAddress.IsKeyboardFocusWithin Then Return
                AddressEditing = False
                SyncAddressFromBrowser()
            End Sub), System.Windows.Threading.DispatcherPriority.Input)
    End Sub

    Private Sub TxtAddress_KeyDown(sender As Object, e As KeyEventArgs) Handles TxtAddress.KeyDown
        'Esc：放弃这次输入，地址栏退回当前网页的地址
        If e.Key = Key.Escape Then
            e.Handled = True
            AddressEditing = False
            SyncAddressFromBrowser()
            Return
        End If
        If e.Key <> Key.Enter Then Return
        e.Handled = True
        AddressEditing = False
        Dim Url As String = If(TxtAddress.Text, "").Trim
        If Url = "" Then
            SyncAddressFromBrowser()
            Return
        End If
        If Not Url.Contains("://") Then
            If Url.Contains(".") Then
                Url = "https://" & Url
            Else
                Url = "https://www.bing.com/search?q=" & Uri.EscapeDataString(Url)
            End If
        End If
        '本来就是这一页：回车等于刷新，和浏览器一致
        If IsCoreReady AndAlso Browser.Source IsNot Nothing AndAlso
           String.Equals(Url, Browser.Source.ToString, StringComparison.OrdinalIgnoreCase) Then
            BtnRefresh_Click()
            Return
        End If
        PendingUrl = Url
        If IsCoreReady Then
            DoNavigate()
        Else
            InitializeCore()
        End If
    End Sub

    ''' <summary>
    ''' 点击「译」按钮：直接切换当前网页的翻译开关，再点一次关闭翻译。
    ''' 实际切换由扩展内容脚本执行，宿主侧只通过页面消息触发并同步按钮亮灭状态。
    ''' </summary>
    Private Const TranslateToggleScript As String =
        "(function(){try{window.postMessage({__yqlImmersive:true,action:""toggle""},'*');return 1;}catch(e){return 0;}})()"
    Private Const TranslateStatusScript As String =
        "(function(){try{return document.documentElement.getAttribute('data-yql-imt-status')||'Original';}catch(e){return 'Original';}})()"

    Private Sub BtnTranslate_Click() Handles BtnTranslate.Click
        ToggleTranslationAsync()
    End Sub

    Private Async Sub ToggleTranslationAsync()
        Try
            If Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
            Dim Raw As String = Await Browser.CoreWebView2.ExecuteScriptAsync(TranslateToggleScript)
            If UnquoteJsString(Raw) = "1" Then
                '翻译是异步进行的，稍后几次把按钮亮灭跟真实翻译状态对齐
                RefreshTranslateStateAsync(180, 450, 900)
            Else
                Hint("当前页面暂不支持翻译", HintType.Blue)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "切换网页翻译失败")
        End Try
    End Sub

    ''' <summary>延迟若干毫秒后查询扩展写回页面的翻译状态，并更新按钮外观。</summary>
    Private Async Sub RefreshTranslateStateAsync(ParamArray DelaysMs As Integer())
        Try
            TranslateStateVersion += 1
            Dim Version As Integer = TranslateStateVersion
            For Each Delay As Integer In DelaysMs
                If Delay > 0 Then Await System.Threading.Tasks.Task.Delay(Delay)
                If Version <> TranslateStateVersion OrElse Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
                Dim Raw As String = Await Browser.CoreWebView2.ExecuteScriptAsync(TranslateStatusScript)
                If Version <> TranslateStateVersion OrElse Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
                Dim Status As String = UnquoteJsString(Raw)
                Dim Active As Boolean = String.Equals(Status, "Translated", StringComparison.OrdinalIgnoreCase) OrElse
                                        String.Equals(Status, "Translating", StringComparison.OrdinalIgnoreCase)
                SetTranslateActive(Active)
            Next
        Catch ex As Exception
            '刷新状态期间可能刚好切页或内核正在关闭，这里不需要打扰用户
        End Try
    End Sub

    Private Sub SetTranslateActive(Active As Boolean)
        Dim ShownActive As Boolean = TranslateActiveLayer IsNot Nothing AndAlso TranslateActiveLayer.Opacity > 0.001
        If IsTranslationActive = Active AndAlso ShownActive = Active Then Return
        IsTranslationActive = Active
        Try
            If TranslateActiveLayer IsNot Nothing Then
                Dim Fade As New System.Windows.Media.Animation.DoubleAnimation(If(Active, 0.14, 0.0), New Duration(TimeSpan.FromMilliseconds(140)))
                TranslateActiveLayer.BeginAnimation(UIElement.OpacityProperty, Fade)
            End If
            If TxtTranslate IsNot Nothing Then
                TxtTranslate.SetResourceReference(TextBlock.ForegroundProperty, If(Active, "ColorBrush3", "BrushText2"))
            End If
            If BtnTranslate IsNot Nothing Then
                BtnTranslate.ToolTip = If(Active, "关闭翻译", "翻译当前网页")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "更新翻译按钮状态失败")
        End Try
    End Sub

    ''' <summary>
    ''' 按当前设置、扩展是否就绪和当前网址决定是否显示工具栏「译」按键；
    ''' 从隐藏变为显示时播放入场动画（淡入并上移归位），关闭开关或进入扩展设置页时收起。
    ''' </summary>
    Private Sub UpdateTranslateButtonVisibility(Optional Animate As Boolean = False)
        Try
            If BtnTranslate Is Nothing Then Return
            Dim IsLogin As Boolean = PendingLoginSession IsNot Nothing OrElse LoginSession IsNot Nothing
            Dim Enabled As Boolean = Settings.Get(Of Boolean)("UiBrowserTranslate")
            Dim HasExtension As Boolean = Not String.IsNullOrWhiteSpace(ModWebExtension.GetImmersiveExtensionId())
            Dim CurrentUrl As String = ""
            Try
                If IsCoreReady AndAlso Browser.Source IsNot Nothing Then CurrentUrl = Browser.Source.ToString()
            Catch
            End Try
            Dim IsExtensionPage As Boolean = CurrentUrl.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) OrElse
                                             CurrentUrl.StartsWith("edge-extension://", StringComparison.OrdinalIgnoreCase)
            Dim Show As Boolean = Not IsLogin AndAlso Enabled AndAlso HasExtension AndAlso Not IsExtensionPage AndAlso Not OpenTranslationSettingsPending
            If Show Then
                If BtnTranslate.Visibility = Visibility.Visible Then Return
                BtnTranslate.Visibility = Visibility.Visible
                BtnTranslate.IsHitTestVisible = True
                If Animate AndAlso IsLoaded Then
                    AniStop("PageWeb Translate Enter")
                    BtnTranslate.Opacity = 0
                    BtnTranslate.RenderTransform = New TranslateTransform(0, 14)
                    AniStart({
                        AaOpacity(BtnTranslate, 1, 220, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                        AaTranslateY(BtnTranslate, -14, 300, 0, New AniEaseOutFluent(AniEasePower.Weak))
                    }, "PageWeb Translate Enter")
                Else
                    BtnTranslate.Opacity = 1
                    BtnTranslate.RenderTransform = Transform.Identity
                End If
            Else
                If BtnTranslate.Visibility = Visibility.Visible Then AniStop("PageWeb Translate Enter")
                BtnTranslate.Visibility = Visibility.Collapsed
                BtnTranslate.Opacity = 1
                BtnTranslate.RenderTransform = Transform.Identity
                SetTranslateActive(False)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "更新翻译按钮显隐失败")
        End Try
    End Sub

    Private Async Sub DisableTranslationOnCurrentPageAsync()
        Try
            Dim WasActive As Boolean = IsTranslationActive
            TranslateStateVersion += 1
            SetTranslateActive(False)
            If Not WasActive OrElse Not IsCoreReady OrElse Browser.CoreWebView2 Is Nothing Then Return
            '关闭浏览器翻译时，把当前正在翻译的网页恢复成原文
            Await Browser.CoreWebView2.ExecuteScriptAsync(TranslateToggleScript)
        Catch ex As Exception
            Logger.Warn(ex, "关闭浏览器翻译时恢复原文失败")
        End Try
    End Sub

    Private Shared Function UnquoteJsString(Raw As String) As String
        If String.IsNullOrEmpty(Raw) Then Return ""
        Dim S As String = Raw.Trim()
        If S.Length >= 2 AndAlso S(0) = """"c AndAlso S(S.Length - 1) = """"c Then
            S = S.Substring(1, S.Length - 2)
        End If
        Return S
    End Function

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
                SetBrowserShown(False)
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
