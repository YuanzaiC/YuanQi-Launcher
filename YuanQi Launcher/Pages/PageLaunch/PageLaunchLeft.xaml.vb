Imports System.Windows.Threading
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media.Animation

Public Class PageLaunchLeft

    ''' <summary>
    ''' 切换账户提示的同类标识：连续切账户时新提示替换旧提示（只留一条气泡），
    ''' 而不是一条条往上叠。
    ''' </summary>
    Private Const AccountSwitchHintKey As String = "AccountSwitch"

    '加载当前版本
    Private IsLoad As Boolean = False
    Private IsLoadFinished As Boolean = False
    ''' <summary>
    ''' 页面在切换动画中途挂载（Loaded），此时同步执行整套主页刷新会卡住入场动画。
    ''' 把刷新推迟到动画结束后执行；重复触发自动合并，逻辑与原先一致。
    ''' </summary>
    Private _LoadedRefreshScheduled As Boolean = False
    Private Sub ScheduleLoadedRefresh()
        '实例信息（名称/版本徽标/图标/上次游玩）先立即刷新：从版本选择页回到主页时，
        '用户最关心的就是它变了没有，等 500ms 完整刷新会显得"内容切换慢"。
        '这里只刷实例区：账户区要重建账户下拉、逐行解码头像，账户没变时没必要跟着跑一遍。
        Try
            RefreshHomeInstanceArea()
        Catch ex As Exception
            Logger.Warn(ex, "立即刷新主页实例信息失败")
        End Try
        If _LoadedRefreshScheduled Then Return
        _LoadedRefreshScheduled = True
        AniStop("Launch Left Loaded Refresh")
        AniStart({AaCode(
            Sub()
                _LoadedRefreshScheduled = False
                RefreshPage(True, False)
            End Sub, 500)}, "Launch Left Loaded Refresh")
    End Sub

    ''' <summary>
    ''' 主页各模块出场：依次淡入并上移归位（Hero 仅位移，避免 3D 内容与透明度动画冲突）。
    ''' 开屏动画播放期间由 FormMain 以 IncludeHero:=False 调用：卡片要落位到 Hero 图标上，
    ''' Hero 一旦带位移，落点就会算在动画中间态上（图标会停偏）。
    ''' </summary>
    Friend Sub AnimateModulesEnter(Optional IncludeHero As Boolean = True)
        Try
            If AniControlEnabled <> 0 Then Return
            Dim Modules As New List(Of KeyValuePair(Of UIElement, Boolean)) From {
                New KeyValuePair(Of UIElement, Boolean)(PanSavesCard, True),
                New KeyValuePair(Of UIElement, Boolean)(PanRecentCard, True),
                New KeyValuePair(Of UIElement, Boolean)(PanAccountCard, True),
                New KeyValuePair(Of UIElement, Boolean)(PanCalendarCard, True),
                New KeyValuePair(Of UIElement, Boolean)(PanInsightCard, True),
                New KeyValuePair(Of UIElement, Boolean)(PanDiscoverCard, True)}
            If IncludeHero Then Modules.Insert(0, New KeyValuePair(Of UIElement, Boolean)(PanHero, False))
            Dim Anims As New List(Of AniData)
            For i As Integer = 0 To Modules.Count - 1
                Dim Elem As UIElement = Modules(i).Key
                Dim WithOpacity As Boolean = Modules(i).Value
                Dim Delay As Integer = 60 + i * 45
                If WithOpacity Then
                    Elem.Opacity = 0
                    Anims.Add(AaOpacity(Elem, 1, 260, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                End If
                Elem.RenderTransform = New TranslateTransform(0, 18)
                Anims.Add(AaTranslateY(Elem, -18, 340, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
            Next
            AniStart(Anims.ToArray(), "Home Modules Enter")
        Catch ex As Exception
            Logger.Warn(ex, "主页模块出场动画失败")
        End Try
    End Sub

    ''' <summary>
    ''' 开屏动画期间被推迟的处理（由 FormMain 在白色底层开始淡出时调用，只执行一次）。
    ''' 启动流程里主页模块直接就位、不播进入动画，所以这里只补一次头像刷新；
    ''' 程序内切换页面回主页时走 PageLaunchLeft_Loaded 的另一个分支，动画照常播放。
    ''' </summary>
    Private _ModulesEnterDeferred As Boolean = False
    Friend Sub PlayDeferredModulesEnter()
        If Not _ModulesEnterDeferred Then Return
        _ModulesEnterDeferred = False
        ApplyAvatar() '开屏期间被推迟的头像刷新在这里补一次
    End Sub

    ''' <summary>
    ''' 无开屏动画时：白色幕布淡出的同时补播一次模块入场动画（此时模块还是"未入场"状态），
    ''' 让页面不是硬切出现，而是内容依次浮现。
    ''' </summary>
    Friend Sub PlayDeferredModulesEnterAnimated()
        If Not _ModulesEnterDeferred Then Return
        _ModulesEnterDeferred = False
        AnimateModulesEnter(IncludeHero:=False)
        ApplyAvatar()
    End Sub

    Public Sub PageLaunchLeft_Loaded() Handles Me.Loaded
        SetupHeroHoverCaches()
        '刷新图标：XAML 里只放了一个空 Path，路径在这里用启动器自带的图标填上（省得内联一大串）
        Try
            If PathSavesRefreshIcon IsNot Nothing AndAlso PathSavesRefreshIcon.Data Is Nothing Then
                PathSavesRefreshIcon.Data = (New GeometryConverter).ConvertFromString(Logo.IconButtonRefresh)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "设置存档刷新图标失败")
        End Try
        '账户胶囊里的皮肤入口：图标同样在代码里填，XAML 只留空控件
        Try
            If BtnSkinEdit IsNot Nothing Then BtnSkinEdit.Logo = Logo.IconSkin
            '入口先摆出来：主页账户区那一轮刷新要等到页面就绪之后，别让图标晚半秒才出现
            RefreshSkinCapeButtons()
        Catch ex As Exception
            Logger.Warn(ex, "设置皮肤披风图标失败")
        End Try
        '往主页拖文件夹或压缩包：导入到当前版本
        RegisterDropTarget()
        '开屏动画正在播放时（启动流程）：主页模块直接就位，不播进入动画——
        '此时主页被纯白覆盖层挡着，动画看不见白跑一遍反而抢 CPU；页面本身是新建的，
        '所有模块本来就在最终位置。程序内切换页面回来时不走这个分支，入场动画照旧。
        If FrmMain IsNot Nothing AndAlso FrmMain.SplashPlaying Then
            _ModulesEnterDeferred = True
        Else
            AnimateModulesEnter()
        End If
        If IsLoad Then ScheduleLoadedRefresh()
        StartLaunchButtonTimer()
        EnsureGreetingPlayLogStarted()

        AprilPosTrans.X = 0
        AprilPosTrans.Y = 0

        If IsLoad Then Return
        IsLoad = True
        AniControlEnabled += 1

        '微软登录教程是个网页入口：右键要能按「网页打开手势」的相反方式打开
        If Not String.IsNullOrWhiteSpace(MsClientIdGuideUrl) Then CustomEventService.SetWebUrl(BtnMsGuide, MsClientIdGuideUrl)

        '开始按钮
        AddHandler McInstanceListLoader.LoadingStateChanged, AddressOf RefreshButtonsUI
        AddHandler McFolderListLoader.LoadingStateChanged, AddressOf RefreshButtonsUI
        '实例列表加载完成后强制重建一次日历/游玩洞察：日历可能在列表就绪前就构建好了，
        '那时按名字查不到实例图标，会一直停在启动器图标占位（RefreshPlayStats 有缓存，必须 Force）
        AddHandler McInstanceListLoader.LoadingStateChanged,
            Sub()
                If McInstanceListLoader.State = LoadState.Finished Then
                    RefreshInstanceLogos()   '先把已登记的图标换成真实图标（不需要整块重建）
                    RefreshRecentPlay()      '最近游玩是另一份列表，也要重绑
                    RefreshPlayStats(True)
                End If
            End Sub
        '兜底：列表可能在页面构建之前就已经加载完（回调不会再触发），这里补两次延迟强制刷新
        If McInstanceListLoader.State = LoadState.Finished Then
            RefreshInstanceLogos()
            RefreshPlayStats(True)
        End If
        '兜底刷新：实例列表可能比主页晚就绪，这里补刷图标。
        '不再强制重建日历与洞察——那是 42 格日历 + 统计全量重算，1.2s 那次正好落在开屏揭示上、
        '3.2s 那次落在起飞动画上；列表就绪的回调里已经强制刷过一次，这里吃缓存即可。
        AniStart({
            AaCode(Sub() RefreshInstanceLogos(), 900),
            AaCode(Sub() RefreshPlayStats(), 1200),
            AaCode(Sub() RefreshInstanceLogos(), 2000),
            AaCode(Sub() RefreshPlayStats(), 3200)
        }, "Home Stats Refresh")
        '皮肤加载完成后刷新头像
        For Each SkinLoader In SkinLoaders
            AddHandler SkinLoader.LoadingStateChanged, AddressOf OnSkinLoaderStateChanged
        Next
        RefreshButtonsUI()
        '启动后延迟再刷一次头像，确保皮肤资源就绪后头像正确显示
        '（开屏动画期间跳过：这两次刷新会分别落在揭示与起飞动画中间，造成可感知的卡顿；
        ' 改为 PlayDeferredModulesEnter 时补一次）
        AniStart({
            AaCode(
            Sub()
                If FrmMain Is Nothing OrElse Not FrmMain.SplashPlaying Then ApplyAvatar()
            End Sub, 600),
            AaCode(
            Sub()
                If FrmMain Is Nothing OrElse Not FrmMain.SplashPlaying Then ApplyAvatar()
            End Sub, 1600)
        })

        '加载版本
        RunInNewThread(
        Sub()
            '自动整合包安装：准备
            Dim PackInstallPath As String = Nothing
            If FileUtils.Exists(Paths.Base & "modpack.zip") Then PackInstallPath = Paths.Base & "modpack.zip"
            If FileUtils.Exists(Paths.Base & "modpack.mrpack") Then PackInstallPath = Paths.Base & "modpack.mrpack"
            If PackInstallPath IsNot Nothing Then
                Logger.Warn($"需自动安装整合包：{PackInstallPath}")
                PageSelectLeft.CreateMcFolderInCurrentPath()
                McFolderListLoader.WaitForExit()
            End If
            '确认 Minecraft 文件夹存在
            If McFolderSelected = "" OrElse Not DirectoryUtils.Exists(McFolderSelected) Then
                '无效的文件夹
                If McFolderSelected = "" Then
                    Logger.Info("没有已储存的 Minecraft 文件夹")
                Else
                    Logger.Warn($"Minecraft 文件夹无效，该文件夹已不存在：{McFolderSelected}")
                End If
                McFolderListLoader.WaitForExit(IsForceRestart:=True)
                McFolderSelected = McFolderList.First.Location
            End If
            If Settings.Get(Of Boolean)("SystemDebugDelay") Then Thread.Sleep(RandomInteger(500, 3000))
            '自动整合包安装
            If PackInstallPath IsNot Nothing Then
                Try
                    Dim InstallLoader = ModpackInstall(PackInstallPath)
                    Logger.Info($"自动安装整合包已开始：{PackInstallPath}")
                    InstallLoader.WaitForExit()
                    If InstallLoader.State = LoadState.Finished Then
                        Logger.Info($"自动安装整合包成功，清理安装包：{PackInstallPath}")
                        FileUtils.Delete(PackInstallPath)
                    End If
                Catch ex As Exception
                    If ex.IsCanceled Then
                        Logger.Info($"自动安装整合包已取消：{PackInstallPath}")
                    Else
                        Logger.Error(ex, $"自动安装整合包失败：{PackInstallPath}", LogBehavior.Alert)
                    End If
                End Try
            End If
            '确认 Minecraft 版本存在
            Dim Selection As String = ReadIni(McFolderSelected & "YQL.ini", "Version")
            Dim Instance As McInstance = If(Selection = "", Nothing, New McInstance(Selection))
            If Instance Is Nothing OrElse Not PathUtils.IsParentOf(McFolderSelected, Instance.PathVersion) OrElse Not Instance.Check() Then
                '无效的版本
                Logger.Info($"当前选择的 Minecraft 版本无效：{If(Instance Is Nothing, "null", Instance.PathVersion)}", If(IsNothing(Instance), LogBehavior.None, LogBehavior.ToastIfDebug))
                If Not McInstanceListLoader.State = LoadState.Finished Then LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun, MaxDepth:=1, ExtraPath:="versions\", WaitForExit:=True)
                If Not McInstanceList.Any() OrElse McInstanceList.First.Value(0).Logo.Contains("RedstoneBlock") Then
                    Instance = Nothing
                    Logger.Info("无可用 Minecraft 版本")
                Else
                    Instance = McInstanceList.First.Value(0)
                    Logger.Info($"自动选择 Minecraft 版本：{Instance.PathVersion}")
                End If
            End If
            RunInUi(
            Sub()
                McInstanceSelected = Instance '绕这一圈是为了避免 McVersionCheck 触发第二次版本改变
                IsLoadFinished = True
                RefreshButtonsUI()
                RefreshPage(False, False) '有可能选择的版本变化了，需要重新刷新
                If McLoginAble() = "" Then McLoginLoader.Start() '自动登录
                '用于自动化测试生成的程序是否可以正常运行
                If Environment.CommandLine.Contains("--test") Then
                    RunInThread(
                    Sub()
                        Thread.Sleep(500)
                        RunInUi(Sub() FrmMain.PageChange(FormMain.PageType.Download))
                        Thread.Sleep(500)
                        RunInUi(Sub() FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadMod))
                        Thread.Sleep(500)
                        RunInUi(Sub() FrmMain.PageChange(FormMain.PageType.Setup))
                        Thread.Sleep(500)
                        RunInUi(Sub() FrmMain.PageChange(FormMain.PageType.Other))
                        Thread.Sleep(500)
                        RunInUi(Sub() BtnVersion_Click())
                        Thread.Sleep(500)
                        RunInUi(Sub() BtnMore_Click())
                        Thread.Sleep(500)
                        FormMain.EndProgramForce(123)
                    End Sub)
                End If
            End Sub)
        End Sub, "Version Check", ThreadPriority.AboveNormal)

        '改变页面
        Dim LoginType = Settings.Get(Of McLoginType)("LoginType")
        If LoginType = McLoginType.Legacy OrElse LoginType = McLoginType.Ms Then CType(FindName("RadioLoginType" & LoginType), MyRadioButton).Checked = True
        RefreshPage(False, False)

        AniControlEnabled -= 1
    End Sub

#Region "切换大页面"

    ''' <summary>
    ''' 按当前版本账号的类型推断登录页面种类（3 = 统一通行证，4 = 第三方 Authlib）。
    ''' 实例设置里没写登录方式时用它兜底，无法判断时返回 0（正版或离线）。
    ''' </summary>
    Private Function LoginPageTypeFromAccount() As Integer
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref Is Nothing Then Return 0
            Select Case Ref.Type
                Case McLoginType.Auth
                    Return 4
                Case McLoginType.Nide
                    Return 3
                Case Else
                    Return 0
            End Select
        Catch ex As Exception
            Return 0
        End Try
    End Function

    ''' <summary>
    ''' 切换至启动中页面。
    ''' </summary>
    Public Sub PageChangeToLaunching()
        '修改登陆方式：优先按当前账号的真实类型显示（本次登录也是按账号类型走的），
        '避免「选了第三方账号、页面却停在正版或离线」时显示成「离线登录」
        Dim ShowType As McLoginType = Settings.Get(Of McLoginType)("LoginType")
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref IsNot Nothing Then ShowType = Ref.Type
        Catch ex As Exception
        End Try
        Select Case ShowType
            Case McLoginType.Legacy
                LabLaunchingMethod.Text = "离线登录"
            Case McLoginType.Ms
                LabLaunchingMethod.Text = "正版登录"
            Case McLoginType.Nide
                LabLaunchingMethod.Text = "统一通行证"
            Case McLoginType.Auth
                Dim ServerName As String = Settings.Get(Of String)("VersionServerAuthName", Instance:=McInstanceSelected)
                LabLaunchingMethod.Text = If(String.IsNullOrEmpty(ServerName), "第三方登录", ServerName)
        End Select
        '初始化页面
        LabLaunchingName.Text = McInstanceSelected.Name
        LabLaunchingStage.Text = "初始化"
        LabLaunchingTitle.Text = If(CurrentLaunchOptions?.SaveBatch Is Nothing, "正在启动游戏", "正在导出启动脚本")
        LabLaunchingProgress.Text = "0.00 %"
        LabLaunchingProgress.Opacity = 1
        LabLaunchingDownload.Visibility = Visibility.Visible
        LabLaunchingProgressLeft.Opacity = 0.6
        LabLaunchingDownload.Visibility = Visibility.Visible
        LabLaunchingDownload.Text = "0 B/s"
        LabLaunchingDownload.Opacity = 0
        LabLaunchingDownload.Visibility = Visibility.Collapsed
        LabLaunchingDownloadLeft.Opacity = 0
        LabLaunchingDownloadLeft.Visibility = Visibility.Collapsed
        ProgressLaunchingFinished.Width = New GridLength(0, GridUnitType.Star)
        ProgressLaunchingUnfinished.Width = New GridLength(1, GridUnitType.Star)
        PanLaunchingHint.Opacity = 0
        PanLaunchingHint.Visibility = Visibility.Collapsed
        PanLaunchingInfo.Width = Double.NaN '重置宽度改变动画
        McLaunchProcess = Nothing
        McLaunchWatcher = Nothing
        '获取 “你知道吗” 提示
        LabLaunchingHint.Text = PageOtherTest.GetRandomHint()
        '初始化其他页面
        PanInput.IsHitTestVisible = False
        PanLaunching.IsHitTestVisible = False
        LoadLaunching.State.LoadingState = MyLoading.MyLoadingState.Run
        PanLaunching.Visibility = Visibility.Visible
        AniStart({
                AaOpacity(PanInput, 0, 50), '略作延迟，这样如果预检测失败，不会出现奇怪的弹一下的动画
                AaOpacity(PanInput, -PanInput.Opacity, 110, , New AniEaseInFluent, True),
                AaScaleTransform(PanInput, 1.2 - CType(PanInput.RenderTransform, ScaleTransform).ScaleX, 160),
                AaOpacity(PanLaunching, 1 - PanLaunching.Opacity, 150, 100),
                AaScaleTransform(PanLaunching, 1 - CType(PanLaunching.RenderTransform, ScaleTransform).ScaleX, 500, 100, New AniEaseOutBack(AniEasePower.Weak)),
                AaCode(Sub() PanLaunching.IsHitTestVisible = True, 150)
            }, "Launch State Page")
    End Sub
    ''' <summary>
    ''' 切换至登录页面。
    ''' </summary>
    Public Sub PageChangeToLogin()
        PageGet(PageCurrent).Reload(KeepInput:=False)
        PanInput.IsHitTestVisible = False
        PanLaunching.IsHitTestVisible = False
        LoadLaunching.State.LoadingState = MyLoading.MyLoadingState.Stop
        PanInput.Visibility = Visibility.Visible
        AniStart({
            AaOpacity(PanLaunching, -PanLaunching.Opacity, 150),
            AaScaleTransform(PanLaunching, 0.8 - CType(PanLaunching.RenderTransform, ScaleTransform).ScaleX, 150,, New AniEaseOutFluent(AniEasePower.Weak)),
            AaOpacity(PanInput, 1 - PanInput.Opacity, 250, 50),
            AaScaleTransform(PanInput, 1 - CType(PanInput.RenderTransform, ScaleTransform).ScaleX, 300, 50, New AniEaseOutBack(AniEasePower.Weak)),
            AaCode(Sub() PanInput.IsHitTestVisible = True, 200)
        }, "Launch State Page", True)
    End Sub

#End Region

#Region "切换登录页面"

    Private Enum PageType
        None
        Legacy
        Nide
        NideSkin
        Auth
        AuthSkin
        Ms
        MsSkin
    End Enum
    ''' <summary>
    ''' 当前页面的种类。
    ''' </summary>
    Private PageCurrent As PageType = PageType.None

    Private Function PageGet(Type As PageType)
        Select Case Type
            Case PageType.Legacy
                If IsNothing(FrmLoginLegacy) Then FrmLoginLegacy = New PageLoginLegacy
                Return FrmLoginLegacy
            Case PageType.Nide
                If IsNothing(FrmLoginNide) Then FrmLoginNide = New PageLoginNide
                Return FrmLoginNide
            Case PageType.NideSkin
                If IsNothing(FrmLoginNideSkin) Then FrmLoginNideSkin = New PageLoginNideSkin
                Return FrmLoginNideSkin
            Case PageType.Auth
                If IsNothing(FrmLoginAuth) Then FrmLoginAuth = New PageLoginAuth
                Return FrmLoginAuth
            Case PageType.AuthSkin
                If IsNothing(FrmLoginAuthSkin) Then FrmLoginAuthSkin = New PageLoginAuthSkin
                Return FrmLoginAuthSkin
            Case PageType.Ms
                If IsNothing(FrmLoginMs) Then FrmLoginMs = New PageLoginMs
                Return FrmLoginMs
            Case PageType.MsSkin
                If IsNothing(FrmLoginMsSkin) Then FrmLoginMsSkin = New PageLoginMsSkin
                Return FrmLoginMsSkin
            Case Else
                Throw New ArgumentOutOfRangeException("Type", "即将切换的登录分页编号越界")
        End Select
    End Function
    ''' <summary>
    ''' 切换现有登录页面种类，返回新页面的实例。
    ''' </summary>
    ''' <param name="Type">新页面的种类。</param>
    ''' <param name="Anim">是否显示动画。</param>
    Private Function PageChange(Type As PageType, Anim As Boolean)
        Dim PageNew As Object = FrmLoginMs '初始化一个东西，避免在执行时出现异常导致雪崩
        Try

#Region "确定更改的页面实例并实例化"
            If PageCurrent = Type Then Return PageNew
            PageNew = PageGet(Type)
#End Region

#Region "切换页面"
            AniStop("FrmLogin PageChange")
            '清除页面关联性
            If Not IsNothing(PageNew) AndAlso Not IsNothing(PageNew.Parent) Then PageNew.SetValue(ContentPresenter.ContentProperty, Nothing)
            If Anim Then
                '动画
                Dispatcher.Invoke(
                Sub()
                    '执行动画
                    AniStart({
                        AaOpacity(PanLogin, -PanLogin.Opacity, 100,, New AniEaseOutFluent),
                        AaCode(
                        Sub()
                            AniControlEnabled += 1
                            PanLogin.Children.Clear()
                            PanLogin.Children.Add(PageNew)
                            AniControlEnabled -= 1
                        End Sub, 100),
                        AaOpacity(PanLogin, 1, 100, 120, New AniEaseInFluent)
                    }, "FrmLogin PageChange")
                End Sub, DispatcherPriority.Render)
            Else
                '无动画
                AniControlEnabled += 1
                PanLogin.Children.Clear()
                PanLogin.Children.Add(PageNew)
                AniControlEnabled -= 1
            End If
#End Region

            PageCurrent = Type
            Return PageNew
        Catch ex As Exception
            Logger.Error(ex, $"切换登录分页失败（{Type}）")
            Return PageNew
        End Try
    End Function

    ''' <summary>
    ''' 确认当前显示的子页面正确，并刷新该页面。
    ''' </summary>
    Public Sub RefreshPage(KeepInput As Boolean, Anim As Boolean)
        '获取页面的可用种类并回写缓存
        Dim Type As PageType
        Dim LoginPageType As Integer
        If McInstanceSelected IsNot Nothing Then
            LoginPageType = Settings.Get(Of Integer)("VersionServerLogin", Instance:=McInstanceSelected)
            '实例本身没设过登录方式（0）时，按当前账号的真实类型推断：
            '否则选了第三方账号、这里却回落到「正版或离线」，启动过程中就会显示成「离线登录」
            If LoginPageType = 0 Then LoginPageType = LoginPageTypeFromAccount()
            '缓存当前版本的页面种类，下一次打开 McInstanceSelected 为空时才能加载出正确的页面
            Settings.Set("LoginPageType", LoginPageType)
        Else
            LoginPageType = Settings.Get(Of Integer)("LoginPageType")
        End If
        Select Case LoginPageType
            Case 0 '正版或离线
UnknownType:
                If Not Settings.Get(Of Boolean)("UiLauncherOfficialLogin") Then
                    '未显示正版选项：隐藏登录方式选择（包括离线），默认离线
                    Type = PageType.Legacy
                    Settings.Set("LoginType", McLoginType.Legacy)
                    PanType.Visibility = Visibility.Collapsed
                    PanTypeOne.Visibility = Visibility.Collapsed
                ElseIf RadioLoginType5.Checked Then
                    If Settings.Get(Of String)("CacheMsV2Access") = "" Then
                        Type = PageType.Ms
                    Else
                        Type = PageType.MsSkin
                    End If
                    Settings.Set("LoginType", McLoginType.Ms)
                    PanType.Visibility = Visibility.Visible
                    PanTypeOne.Visibility = Visibility.Collapsed
                    RadioLoginType5.Visibility = Visibility.Visible
                    RadioLoginType0.Visibility = Visibility.Visible
                Else
                    Type = PageType.Legacy
                    Settings.Set("LoginType", McLoginType.Legacy)
                    PanType.Visibility = Visibility.Visible
                    PanTypeOne.Visibility = Visibility.Collapsed
                    RadioLoginType5.Visibility = Visibility.Visible
                    RadioLoginType0.Visibility = Visibility.Visible
                End If
            Case 1 '仅正版
                If Settings.Get(Of String)("CacheMsV2Access") = "" Then
                    Type = PageType.Ms
                Else
                    Type = PageType.MsSkin
                End If
                Settings.Set("LoginType", McLoginType.Ms)
                PanType.Visibility = Visibility.Collapsed
                PanTypeOne.Visibility = Visibility.Visible
                PathTypeOne.Data = (New GeometryConverter).ConvertFromString(Logo.IconButtonShield)
                LabTypeOne.Text = "正版登录"
                RadioLoginType5.Visibility = Visibility.Visible
                RadioLoginType0.Visibility = Visibility.Collapsed
            Case 2 '仅离线
                Type = PageType.Legacy
                Settings.Set("LoginType", McLoginType.Legacy)
                PanType.Visibility = Visibility.Collapsed
                PanTypeOne.Visibility = Visibility.Visible
                PathTypeOne.Data = (New GeometryConverter).ConvertFromString(Logo.IconButtonOffline)
                LabTypeOne.Text = "离线登录"
            Case 3 '统一通行证
                If Settings.Get(Of String)("CacheNideAccess") = "" Then
                    Type = PageType.Nide
                Else
                    Type = PageType.NideSkin
                End If
                Settings.Set("LoginType", McLoginType.Nide)
                PanType.Visibility = Visibility.Collapsed
                PanTypeOne.Visibility = Visibility.Visible
                PathTypeOne.Data = (New GeometryConverter).ConvertFromString(Logo.IconButtonCard)
                LabTypeOne.Text = "统一通行证登录"
            Case 4 'Authlib-Injector
                If Settings.Get(Of String)("CacheAuthAccess") = "" Then
                    Type = PageType.Auth
                Else
                    Type = PageType.AuthSkin
                End If
                Settings.Set("LoginType", McLoginType.Auth)
                PanType.Visibility = Visibility.Collapsed
                PanTypeOne.Visibility = Visibility.Visible
                PathTypeOne.Data = (New GeometryConverter).ConvertFromString(Logo.IconButtonCard)
                LabTypeOne.Text = If(McInstanceSelected Is Nothing, Settings.Get(Of String)("CacheAuthServerName"), Settings.Get(Of String)("VersionServerAuthName", Instance:=McInstanceSelected))
                If LabTypeOne.Text = "" Then LabTypeOne.Text = "第三方登录"
            Case Else
                Logger.Error($"未知的登录页面：{LoginPageType}", LogBehavior.Toast)
                GoTo UnknownType
        End Select
        '刷新离线用户名下拉框
        PanLegacyName.Visibility = If(Settings.Get(Of McLoginType)("LoginType") = McLoginType.Legacy, Visibility.Visible, Visibility.Collapsed)
        ReloadLegacyName(KeepInput)
        '刷新存档列表
        RefreshSaves()
        '刷新页面
        If PageCurrent = Type Then
            '登录页类型没变（切换实例时最常见）：不走 PageChange，但主页上的实例信息
            '（名称、版本徽标、图标、上次游玩等）仍然要立刻刷新，否则换实例后要等别的
            '回调兜底才更新，看起来就是"内容延迟切换"
            RefreshHomeInfo()
            Return
        End If
        PageChange(Type, Anim).Reload(KeepInput)
        Dim Control As MyRadioButton = FindName("RadioLoginType" & Settings.Get(Of McLoginType)("LoginType"))
        If Control IsNot Nothing Then Control.Checked = True
        RefreshHomeInfo()
    End Sub
    Private Sub RadioLoginType_Change(sender As Object, raiseByMouse As Boolean) Handles RadioLoginType0.Check, RadioLoginType5.Check
        If raiseByMouse Then RefreshPage(True, True)
    End Sub

#End Region

#Region "主页问候语的名字"

    ''' <summary>取账户在界面上显示的名字：优先玩家名（如 LittleSkin 的角色名），而不是邮箱。</summary>
    Private Function GetAccountDisplayName(Ref As AccountRef) As String
        Try
            If Ref Is Nothing Then Return ""
            Dim LoginTypeNow As McLoginType = McLoginType.Legacy
            Try
                LoginTypeNow = Settings.Get(Of McLoginType)("LoginType")
            Catch
            End Try
            If Ref.Type = LoginTypeNow Then
                Dim PlayerName As String = ""
                Select Case Ref.Type
                    Case McLoginType.Ms
                        PlayerName = Settings.Get(Of String)("CacheMsV2Name")
                    Case McLoginType.Nide
                        PlayerName = Settings.Get(Of String)("CacheNideName")
                    Case McLoginType.Auth
                        PlayerName = Settings.Get(Of String)("CacheAuthName")
                End Select
                If Not String.IsNullOrWhiteSpace(PlayerName) Then Return PlayerName.Trim()
            End If
            Return If(Ref.Name, "").Trim()
        Catch ex As Exception
            Logger.Warn(ex, "获取账户显示名失败")
            Return ""
        End Try
    End Function

    '===============================
    '  主页问候语
    '===============================

    Private Shared ReadOnly GreetingRandom As New Random()
    Private Shared _GreetingPlayLog As List(Of PlayLogModule.PlaySession) = Nothing
    Private Shared _GreetingPlayLogLoading As Boolean = False

    ''' <summary>
    ''' 游玩记录缓存：读文件放在后台线程，界面线程只用已经取到的结果。
    ''' 启动时同步读这个文件会造成一次明显卡顿。
    ''' </summary>
    Private Shared Function GetGreetingPlayLogCache() As List(Of PlayLogModule.PlaySession)
        Try
            If _GreetingPlayLog IsNot Nothing Then Return _GreetingPlayLog
            If Not _GreetingPlayLogLoading Then
                _GreetingPlayLogLoading = True
                RunInNewThread(
                    Sub()
                        Try
                            _GreetingPlayLog = PlayLogModule.LoadSessions()
                        Catch ex As Exception
                            Logger.Warn(ex, "后台读取游玩记录失败")
                        End Try
                        _GreetingPlayLogLoading = False
                    End Sub, "Greeting PlayLog", ThreadPriority.BelowNormal)
            End If
        Catch ex As Exception
        End Try
        Return _GreetingPlayLog
    End Function
    ''' <summary>
    ''' 主问候语 / 副标题的模板缓存（含 {0} 名字占位符）。
    ''' 进程内只抽一次，重新打开启动器才换——换版本、换账号、改显示名都只换名字。
    ''' </summary>
    Private Shared _GreetingCacheTitle As String = Nothing
    Private Shared _GreetingCacheSub As String = Nothing

    ''' <summary>等游玩记录读好用的重试计时器（每 150 ms 试一次，最多 10 次）。</summary>
    Private _GreetingRetryTimer As Windows.Threading.DispatcherTimer = Nothing
    Private _GreetingRetryCount As Integer = 0

    Private Sub StartGreetingRetryTimer()
        Try
            If _GreetingRetryTimer IsNot Nothing Then Return
            _GreetingRetryTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(150)}
            AddHandler _GreetingRetryTimer.Tick,
                Sub()
                    Try
                        _GreetingRetryTimer.Stop()
                    Catch ex As Exception
                    End Try
                    _GreetingRetryTimer = Nothing
                    Try
                        RefreshGreeting()
                    Catch ex As Exception
                    End Try
                End Sub
            _GreetingRetryTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "等待游玩记录超时，先按现有数据生成问候语")
        End Try
    End Sub

    ''' <summary>刷新主页问候语。同一账号 + 同一版本下句子保持不变，避免每次刷新文字都在跳。</summary>
    Private Sub RefreshGreeting()
        Try
            '与开屏动画联动：彩蛋 / 国庆 / 春节
            Dim Special As ModSplashEvent.SpecialSplashTypes = ModSplashEvent.SpecialSplashTypes.None
            Try
                If FrmMain IsNot Nothing Then Special = FrmMain.SplashPlayedSpecial
            Catch ex As Exception
            End Try
            Select Case Special
                Case ModSplashEvent.SpecialSplashTypes.EasterEgg
                    If LabGreetingTitle IsNot Nothing Then
                        LabGreetingTitle.Text = "这是一个彩蛋"
                        StartGreetingRainbow()
                    End If
                    If LabGreetingSub IsNot Nothing Then LabGreetingSub.Text = BuildGreetingSub(GreetingKind.Special)
                    Return
                Case ModSplashEvent.SpecialSplashTypes.NationalDay
                    ShowFestiveGreeting("国庆节快乐")
                    Return
                Case ModSplashEvent.SpecialSplashTypes.SpringFestival
                    ShowFestiveGreeting("春节快乐")
                    Return
            End Select
            StopGreetingRainbow()
            Dim GreetName As String = GetGreetingName()
            If GreetName = "未登录" OrElse GreetName = "点击注册账号" OrElse String.IsNullOrWhiteSpace(GreetName) Then GreetName = "史蒂夫"
            EnsureGreetingPlayLogStarted()
            '游玩记录是后台线程读的。还没读好时先等一小会儿再抽（最多约 1.5 秒），
            '否则这一轮候选中会缺「今日已经玩了多久」「累计玩了多久」这些句子。
            If _GreetingCacheTitle Is Nothing AndAlso _GreetingPlayLog Is Nothing AndAlso _GreetingRetryCount < 10 Then
                _GreetingRetryCount += 1
                StartGreetingRetryTimer()
                Return
            End If
            '整进程只抽一次：换版本、换账号、改显示名都只是把名字换进去，句子不变。
            '以前把「名字|版本」当缓存键，切一次版本就重新抽一句——
            '这就是"版本改版为什么问候语也变了"。现在只有重新打开启动器才会换。
            If _GreetingCacheTitle Is Nothing Then
                Dim TitleKind As GreetingKind = GreetingKind.General
                _GreetingCacheTitle = BuildGreetingTitleTemplate(TitleKind)
                _GreetingCacheSub = BuildGreetingSub(TitleKind)
            End If
            If LabGreetingTitle IsNot Nothing Then LabGreetingTitle.Text = RenderGreeting(_GreetingCacheTitle, GreetName)
            If LabGreetingSub IsNot Nothing Then LabGreetingSub.Text = RenderGreeting(_GreetingCacheSub, GreetName)
        Catch ex As Exception
            Logger.Warn(ex, "生成问候语失败")
        End Try
    End Sub

    ''' <summary>
    ''' 从候选里抽一条，避开最近用过的（记录存在设置里，跨启动生效）。
    ''' 池子里的句子在同样的时间/数据下是固定的，纯随机很容易反复撞到同几句。
    ''' </summary>
    Private Enum GreetingKind
        Time
        TodayDuration
        TodayLaunchCount
        LastPlayed
        TotalLaunchCount
        TotalDuration
        General
        Special
    End Enum

    Private Class GreetingCandidate
        ''' <summary>
        ''' 句子模板，<c>{0}</c> 是显示的名字占位符；不含名字的句子就写成普通文本。
        ''' 存模板而不是成品句子，是因为名字会变（切换账户 / 改显示名），
        ''' 而"今天抽到哪一句"应该在整个进程里保持不变。
        ''' </summary>
        Public ReadOnly Template As String
        Public ReadOnly Kind As GreetingKind
        ''' <summary>
        ''' 被抽中的相对权重。「早上好 / 中午好 / 下午好 / 晚上好」这类时段问候刻意加权，
        ''' 让它成为主页出现得最多的一句；其余句子权重都是 1。
        ''' </summary>
        Public ReadOnly Weight As Integer

        Public Sub New(Template As String, Kind As GreetingKind, Optional Weight As Integer = 1)
            Me.Template = If(Template, "")
            Me.Kind = Kind
            Me.Weight = Math.Max(1, Weight)
        End Sub

        ''' <summary>把名字占位符换成实际显示的名字。</summary>
        Public Function Render(GreetName As String) As String
            If String.IsNullOrEmpty(Template) Then Return ""
            If Template.IndexOf("{0}", StringComparison.Ordinal) < 0 Then Return Template
            Return Template.Replace("{0}", If(GreetName, ""))
        End Function
    End Class

    ''' <summary>把缓存的模板渲染成最终显示的句子。</summary>
    Private Shared Function RenderGreeting(Template As String, GreetName As String) As String
        If String.IsNullOrEmpty(Template) Then Return ""
        If Template.IndexOf("{0}", StringComparison.Ordinal) < 0 Then Return Template
        Return Template.Replace("{0}", If(GreetName, ""))
    End Function

    ''' <summary>时段问候的权重：其它句子都是 1，所以它的出现概率大约是 1/(1+其它句子数/本权重)。</summary>
    Private Const TimeGreetingWeight As Integer = 7

    Private Function PickGreeting(Candidates As List(Of GreetingCandidate)) As GreetingCandidate
        Try
            If Candidates Is Nothing OrElse Candidates.Count = 0 Then
                Return New GreetingCandidate("玩得开心", GreetingKind.General)
            End If
            Dim Recent As New List(Of String)
            Try
                Dim Raw As String = Settings.Get(Of String)("UiGreetingRecent")
                If Not String.IsNullOrWhiteSpace(Raw) Then
                    Recent.AddRange(Raw.Split(New String() {vbLf}, StringSplitOptions.RemoveEmptyEntries))
                End If
            Catch ex As Exception
            End Try
            Dim Pool As New List(Of GreetingCandidate)
            For Each Item As GreetingCandidate In Candidates
                If Not Recent.Contains(Item.Template) Then Pool.Add(Item)
            Next
            '候选都被用过了：清掉历史重来
            If Pool.Count = 0 Then
                Pool = Candidates
                Recent.Clear()
            End If
            '按权重抽：时段问候（TimeGreetingWeight）比其它句子更容易被抽到
            Dim TotalWeight As Integer = 0
            For Each Item As GreetingCandidate In Pool
                TotalWeight += Item.Weight
            Next
            Dim Roll As Integer = GreetingRandom.Next(Math.Max(1, TotalWeight))
            Dim Picked As GreetingCandidate = Pool(Pool.Count - 1)
            For Each Item As GreetingCandidate In Pool
                Roll -= Item.Weight
                If Roll < 0 Then
                    Picked = Item
                    Exit For
                End If
            Next
            Recent.Add(Picked.Template)
            While Recent.Count > 10
                Recent.RemoveAt(0)
            End While
            Dim HistoryText As String = String.Join(vbLf, Recent)
            RunInNewThread(
                Sub()
                    Try
                        Settings.Set("UiGreetingRecent", HistoryText)
                    Catch ex As Exception
                    End Try
                End Sub, "Greeting History", ThreadPriority.BelowNormal)
            Return Picked
        Catch ex As Exception
            Logger.Warn(ex, "抽取问候语失败")
            If Candidates Is Nothing OrElse Candidates.Count = 0 Then
                Return New GreetingCandidate("玩得开心", GreetingKind.General)
            End If
            Return Candidates(GreetingRandom.Next(Candidates.Count))
        End Try
    End Function

    Private _GreetingRainbowTimer As Windows.Threading.DispatcherTimer = Nothing
    Private _GreetingRainbowHue As Double = 0
    Private _GreetingNormalBrush As Brush = Nothing

    ''' <summary>彩蛋开屏：问候语逐帧换色，做成闪烁的彩虹色。</summary>
    Private Sub StartGreetingRainbow()
        Try
            If _GreetingNormalBrush Is Nothing AndAlso LabGreetingTitle IsNot Nothing Then _GreetingNormalBrush = LabGreetingTitle.Foreground
            If _GreetingRainbowTimer IsNot Nothing Then Return
            _GreetingRainbowHue = 0
            _GreetingRainbowTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(80)}
            AddHandler _GreetingRainbowTimer.Tick,
                Sub()
                    Try
                        _GreetingRainbowHue = (_GreetingRainbowHue + 26) Mod 360
                        If LabGreetingTitle IsNot Nothing Then
                            LabGreetingTitle.Foreground = New SolidColorBrush(HueToColor(_GreetingRainbowHue))
                        End If
                    Catch ex As Exception
                    End Try
                End Sub
            _GreetingRainbowTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "启动问候语彩虹色失败")
        End Try
    End Sub

    Private Sub StopGreetingRainbow()
        Try
            If _GreetingRainbowTimer IsNot Nothing Then
                _GreetingRainbowTimer.Stop()
                _GreetingRainbowTimer = Nothing
            End If
            If LabGreetingTitle IsNot Nothing AndAlso _GreetingNormalBrush IsNot Nothing Then
                LabGreetingTitle.Foreground = _GreetingNormalBrush
            End If
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>国庆 / 春节：喜庆红标题。</summary>
    Private Sub ShowFestiveGreeting(Text As String)
        Try
            StopGreetingRainbow()
            If LabGreetingTitle IsNot Nothing AndAlso LabGreetingTitle.Foreground IsNot Nothing AndAlso _GreetingNormalBrush Is Nothing Then
                _GreetingNormalBrush = LabGreetingTitle.Foreground
            End If
            If LabGreetingTitle IsNot Nothing Then
                LabGreetingTitle.Text = Text
                LabGreetingTitle.Foreground = New SolidColorBrush(FestiveColorFor(Text))
            End If
            If LabGreetingSub IsNot Nothing Then LabGreetingSub.Text = BuildGreetingSub(GreetingKind.Special)
        Catch ex As Exception
            Logger.Warn(ex, "显示节日问候语失败")
        End Try
    End Sub

    ''' <summary>国庆用正红，春节用更暖的灯火红。</summary>
    Private Function FestiveColorFor(Text As String) As Color
        If Text = "春节快乐" Then Return Color.FromRgb(214, 51, 43)
        Return Color.FromRgb(198, 40, 40)
    End Function

    ''' <summary>色相 → 高饱和高亮度的颜色（彩虹用）。</summary>
    Private Function HueToColor(Hue As Double) As Color
        Try
            Dim H As Double = ((Hue Mod 360) + 360) Mod 360
            Dim S As Double = 0.8
            Dim V As Double = 0.95
            Dim C As Double = V * S
            Dim X As Double = C * (1 - Math.Abs((H / 60) Mod 2 - 1))
            Dim M As Double = V - C
            Dim R As Double = 0, G As Double = 0, B As Double = 0
            Select Case CInt(Math.Floor(H / 60)) Mod 6
                Case 0
                    R = C : G = X
                Case 1
                    R = X : G = C
                Case 2
                    G = C : B = X
                Case 3
                    G = X : B = C
                Case 4
                    R = X : B = C
                Case 5
                    R = C : B = X
            End Select
            Return Color.FromRgb(ClampChannel((R + M) * 255), ClampChannel((G + M) * 255), ClampChannel((B + M) * 255))
        Catch ex As Exception
            Return Colors.Red
        End Try
    End Function

    Private Function ClampChannel(V As Double) As Byte
        If V <= 0 Then Return 0
        If V >= 255 Then Return 255
        Return CByte(Math.Round(V))
    End Function

    Private Shared Sub EnsureGreetingPlayLogStarted()
        Try
            If _GreetingPlayLog IsNot Nothing OrElse _GreetingPlayLogLoading Then Return
            GetGreetingPlayLogCache()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>生成副标题模板（日期 + 另一句问候），{0} 同样留给名字。</summary>
    Private Function BuildGreetingSub(MainKind As GreetingKind) As String
        Dim WeekNames = {"周日", "周一", "周二", "周三", "周四", "周五", "周六"}
        Dim DateText As String = $"{Date.Now.Month} 月 {Date.Now.Day} 日 · {WeekNames(CInt(Date.Now.DayOfWeek))}"
        Try
            Dim Candidates As List(Of GreetingCandidate) = CreateGreetingCandidates()
            Dim TailCandidates As New List(Of GreetingCandidate)
            For Each Item As GreetingCandidate In Candidates
                '时段问候只放主标题：它现在是加权候选，如果再让它进副标题，
                '就会出现「这是你的第 N 次启动 · 早上好，某某」这种读着别扭的组合。
                If Item.Kind <> MainKind AndAlso Item.Kind <> GreetingKind.Time Then TailCandidates.Add(Item)
            Next
            If TailCandidates.Count = 0 Then TailCandidates = Candidates
            If TailCandidates.Count > 0 Then
                Return $"{DateText} · {PickGreeting(TailCandidates).Template}"
            End If
        Catch ex As Exception
            Logger.Warn(ex, "生成问候语副标题失败")
        End Try
        Return $"{DateText} · 祝你玩得开心"
    End Function

    Private Function QuoteVersion(VersionName As String) As String
        If String.IsNullOrWhiteSpace(VersionName) Then Return "游戏"
        Return "「" & VersionName & "」"
    End Function

    Private Function FormatDurationText(Seconds As Long) As String
        If Seconds < 60 Then Return $"{Seconds} 秒"
        Dim Hours As Long = Seconds \ 3600
        Dim Minutes As Long = (Seconds Mod 3600) \ 60
        If Hours <= 0 Then Return $"{Minutes} 分钟"
        If Minutes <= 0 Then Return $"{Hours} 小时"
        Return $"{Hours} 小时 {Minutes} 分钟"
    End Function


    ''' <summary>
    ''' 按当前时间与游玩记录生成问候语候选。
    ''' 候选里统一用 <c>{0}</c> 表示名字，等真正显示时再替换——
    ''' 这样"抽到哪一句"可以整个进程固定，切换账户 / 版本只是换个名字，句子不变。
    ''' </summary>
    Private Function CreateGreetingCandidates() As List(Of GreetingCandidate)
        Dim Candidates As New List(Of GreetingCandidate)
        Try
            Dim NowTime As Date = Date.Now
            Dim HourNow As Integer = NowTime.Hour
            Dim TotalCount As Integer = 0
            Dim TodayCount As Integer = 0
            Dim TodaySeconds As Long = 0
            Dim TotalSeconds As Long = 0
            Dim LastStart As Date = Date.MinValue
            Try
                Dim Sessions = GetGreetingPlayLogCache()
                If Sessions IsNot Nothing Then
                    For Each S In Sessions
                        If S Is Nothing Then Continue For
                        TotalCount += 1
                        TotalSeconds += Math.Max(0, S.DurationSeconds)
                        If S.StartTime.Date = NowTime.Date Then
                            TodayCount += 1
                            TodaySeconds += Math.Max(0, S.DurationSeconds)
                        End If
                        If S.StartTime > LastStart Then LastStart = S.StartTime
                    Next
                End If
            Catch ex As Exception
            End Try
            Dim DaysSinceLast As Integer = If(LastStart > Date.MinValue, CInt((NowTime - LastStart).TotalDays), -1)

            '----- 时段（权重拉高，让它成为最常见的一句）-----
            If HourNow < 5 Then
                Candidates.Add(New GreetingCandidate("夜深了，早点睡", GreetingKind.Time, TimeGreetingWeight))
                Candidates.Add(New GreetingCandidate("{0}，这个点了还不睡？", GreetingKind.Time, TimeGreetingWeight))
            ElseIf HourNow < 11 Then
                Candidates.Add(New GreetingCandidate("早上好，{0}", GreetingKind.Time, TimeGreetingWeight))
                Candidates.Add(New GreetingCandidate("早，{0}", GreetingKind.Time, TimeGreetingWeight))
            ElseIf HourNow < 14 Then
                Candidates.Add(New GreetingCandidate("中午好，{0}", GreetingKind.Time, TimeGreetingWeight))
            ElseIf HourNow < 18 Then
                Candidates.Add(New GreetingCandidate("下午好，{0}", GreetingKind.Time, TimeGreetingWeight))
            Else
                '以前这句写成「名字，晚上好」，是唯一一个把问候语放在名字后面的，
                '和「早上好，名字」「中午好，名字」不统一，这里改过来
                Candidates.Add(New GreetingCandidate("晚上好，{0}", GreetingKind.Time, TimeGreetingWeight))
            End If

            '----- 今日游玩时长 -----
            If TodaySeconds >= 2 * 3600L Then
                Candidates.Add(New GreetingCandidate("{0}，你今天已经玩了" & FormatDurationText(TodaySeconds), GreetingKind.TodayDuration))
            End If

            '----- 今日启动次数 -----
            If TodayCount >= 5 Then
                Candidates.Add(New GreetingCandidate("{0}，这已经是今天第 " & TodayCount & " 次启动了", GreetingKind.TodayLaunchCount))
            End If

            '----- 距上次游玩 -----
            If DaysSinceLast >= 7 Then
                Candidates.Add(New GreetingCandidate("好久不见", GreetingKind.LastPlayed))
            ElseIf DaysSinceLast = 0 Then
                Candidates.Add(New GreetingCandidate("又见面了", GreetingKind.LastPlayed))
            End If

            '----- 累计数据 -----
            If TotalCount > 0 Then
                Candidates.Add(New GreetingCandidate($"这是你的第 {TotalCount + 1} 次启动", GreetingKind.TotalLaunchCount))
            End If
            If TotalSeconds > 0 Then
                Candidates.Add(New GreetingCandidate($"你已经累计玩了 {FormatDurationText(TotalSeconds)}", GreetingKind.TotalDuration))
            End If

            '----- 通用 -----
            Candidates.Add(New GreetingCandidate("玩得开心", GreetingKind.General))
        Catch ex As Exception
            Logger.Warn(ex, "生成问候语候选失败")
        End Try
        Return Candidates
    End Function

    ''' <summary>抽取主问候语模板，并记录它所属的类型。</summary>
    Private Function BuildGreetingTitleTemplate(ByRef MainKind As GreetingKind) As String
        MainKind = GreetingKind.Time
        Try
            Dim Candidates As List(Of GreetingCandidate) = CreateGreetingCandidates()
            If Candidates.Count = 0 Then Return GetGreetingPartOfDay(Date.Now.Hour) & "，{0}"
            Dim Picked As GreetingCandidate = PickGreeting(Candidates)
            MainKind = Picked.Kind
            Return Picked.Template
        Catch ex As Exception
            Logger.Warn(ex, "生成问候语失败")
            Return GetGreetingPartOfDay(Date.Now.Hour) & "，{0}"
        End Try
    End Function

    ''' <summary>
    ''' 时段问候（只在兜底文案里用）。
    ''' 边界与 CreateGreetingCandidates 保持一致：以前这里 0~4 点会返回「中午好」，13 点又算成「下午好」。
    ''' </summary>
    Private Function GetGreetingPartOfDay(HourNow As Integer) As String
        If HourNow < 5 Then Return "夜深了"
        If HourNow < 11 Then Return "早上好"
        If HourNow < 14 Then Return "中午好"
        If HourNow < 18 Then Return "下午好"
        Return "晚上好"
    End Function

    ''' <summary>按设置决定主页问候语里显示的名字。</summary>
    Private Function GetGreetingName() As String
        Try
            Dim Mode As Integer = 0
            Try
                Mode = Settings.Get(Of Integer)("UiGreetingNameMode")
            Catch
            End Try
            Select Case Mode
                Case 2
                    Dim Custom As String = Settings.Get(Of String)("UiGreetingNameCustom")
                    If Not String.IsNullOrWhiteSpace(Custom) Then Return Custom.Trim()
                Case 1
                    Dim GlobalName As String = GetAccountDisplayName(AccountPool.GetDefaultAccount())
                    If Not String.IsNullOrWhiteSpace(GlobalName) Then Return GlobalName
                Case Else
                    Dim VersionName As String = GetAccountDisplayName(AccountPool.GetVersionAccount())
                    If Not String.IsNullOrWhiteSpace(VersionName) Then Return VersionName
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "计算问候语名字失败")
        End Try
        Return LabAccountName.Text
    End Function

    ''' <summary>点击问候语：选择这里显示的名字。</summary>
    Private Sub LabGreetingTitle_Click() Handles LabGreetingTitle.MouseLeftButtonUp
        Try
            '彩蛋模式下点这句问候语：页面元素开始乱飞
            Dim SpecialNow As ModSplashEvent.SpecialSplashTypes = ModSplashEvent.SpecialSplashTypes.None
            Try
                If FrmMain IsNot Nothing Then SpecialNow = FrmMain.SplashPlayedSpecial
            Catch ex As Exception
            End Try
            Logger.Info($"点击问候语：特殊模式 = {SpecialNow}")
            If SpecialNow = ModSplashEvent.SpecialSplashTypes.EasterEgg Then
                FrmMain.ToggleEasterEggBounce()
                UpdateDodgeState()
                Return
            End If
            Dim Mode As Integer = 0
            Try
                Mode = Settings.Get(Of Integer)("UiGreetingNameMode")
            Catch
            End Try
            Dim VersionRef = AccountPool.GetVersionAccount()
            Dim GlobalRef = AccountPool.GetDefaultAccount()
            Dim Options As New List(Of IMyRadio) From {
                New MyRadioBox With {.Text = "当前实例的账户名称" & If(VersionRef Is Nothing, "（未设置）", "：" & GetAccountDisplayName(VersionRef))},
                New MyRadioBox With {.Text = "全局账户名称" & If(GlobalRef Is Nothing, "（未设置）", "：" & GetAccountDisplayName(GlobalRef))},
                New MyRadioBox With {.Text = "自定义显示名称"}
            }
            Dim Index As Integer? = MyMsgBoxSelect(Options, "主页问候语显示的名字", "确定", "取消")
            If Index Is Nothing Then Return
            If Index.Value = 2 Then
                Dim Input As String = MyMsgBoxInput("自定义显示名称", "输入主页问候语里显示的名字（留空则恢复为账户名）：",
                                                    Settings.Get(Of String)("UiGreetingNameCustom"), Button1:="确定", Button2:="取消")
                If Input Is Nothing Then Return
                Settings.Set("UiGreetingNameCustom", Input.Trim())
                '自定义留空时退回账户名
                Settings.Set("UiGreetingNameMode", If(String.IsNullOrWhiteSpace(Input), 0, 2))
            Else
                Settings.Set("UiGreetingNameMode", Index.Value)
            End If
            RefreshHomeInfo()
            Hint("已更新主页显示的名字", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "设置主页显示的名字失败")
        End Try
    End Sub

#End Region

#Region "离线用户名与存档"

    ''' <summary>
    ''' 刷新离线用户名下拉框（注册机制：从已注册的名称中选择）。
    ''' </summary>
    Public Sub ReloadLegacyName(Optional KeepInput As Boolean = False)
        Try
            If ComboName Is Nothing Then Return
            Dim Input As String = If(KeepInput, ComboName.Text.Trim, "")
            Dim Names As New List(Of String)
            If Settings.Get(Of String)("LoginLegacyName") <> "" Then
                Names.AddRange(Settings.Get(Of String)("LoginLegacyName").Split("¨").Where(Function(n) n.Trim <> ""))
            End If
            ComboName.ItemsSource = If(Names.Any, Names, Nothing)
            '优先保持账户池里选中的那个离线账户：否则切到 B 之后任何一次刷新都会跳回列表第一个，
            '看起来就像刚选的账户丢了
            Dim Pooled As AccountRef = Nothing
            Try
                Pooled = AccountPool.GetVersionAccount()
            Catch
            End Try
            If Pooled IsNot Nothing AndAlso Pooled.Type = McLoginType.Legacy AndAlso Names.Contains(Pooled.Name) Then
                ComboName.SelectedItem = Pooled.Name
            ElseIf Names.Contains(Input) Then
                ComboName.SelectedItem = Input
            ElseIf Names.Any Then
                ComboName.SelectedItem = Names(0)
            Else
                ComboName.SelectedItem = Nothing
            End If
            RefreshHomeInfo()
        Catch ex As Exception
            Logger.Error(ex, "刷新离线用户名列表失败")
        End Try
    End Sub

    ''' <summary>
    ''' 注册一个新的离线用户名。
    ''' </summary>
    Private Sub BtnNameAdd_Click(sender As Object, e As EventArgs) Handles BtnNameAdd.Click
        Try
            Dim NewName As String = MyMsgBoxInput("注册离线用户名", "请输入新的离线用户名（仅允许英文、数字、下划线，至多 16 个字符）：", HintText:="玩家名", Button1:="注册", Button2:="取消")
            If NewName Is Nothing Then Return
            NewName = NewName.Trim
            If NewName = "" Then
                Hint("玩家名不能为空！", HintType.Red)
                Return
            End If
            If Not NewName.RegexCheck("^[0-9A-Za-z_]+$") Then
                Hint("玩家名只能包含英文、数字、下划线！", HintType.Red)
                Return
            End If
            If NewName.Length > 16 Then
                Hint("玩家名最多 16 个字符！", HintType.Red)
                Return
            End If
            Dim Names As New List(Of String)
            If Settings.Get(Of String)("LoginLegacyName") <> "" Then Names.AddRange(Settings.Get(Of String)("LoginLegacyName").Split("¨"))
            If Names.Contains(NewName) Then
                Hint("该用户名已注册！", HintType.Red)
                Return
            End If
            Names.Add(NewName)
            Settings.Set("LoginLegacyName", Names.Join("¨"c))
            '注册完直接把它选为当前账户，否则账户池里没有它，界面会退回显示「离线账户」
            AccountPool.SetVersionAccount(New AccountRef With {.Type = McLoginType.Legacy, .Name = NewName})
            ReloadLegacyName(False)
            ComboName.SelectedItem = NewName
            RefreshAccountMenu()
            RefreshHomeInfo()
            Hint($"已注册离线用户名 {NewName}！", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "注册离线用户名失败")
        End Try
    End Sub

    ''' <summary>存档列表里的一条（主页的 3 条与「全部存档」浮层共用同一份数据）。</summary>
    Private Class SaveListEntry
        Public Name As String
        Public Info As String
        Public Logo As String
        ''' <summary>存档记录的游戏版本，例如 1.21.4；读不到时为空。</summary>
        Public Version As String
        ''' <summary>生存 / 创造 之类的游戏模式名。</summary>
        Public GameType As String
        ''' <summary>存档文件夹的上次修改时间，用于分组和相对时间显示。</summary>
        Public Modified As Date
    End Class

    ''' <summary>当前实例的全部存档，按上次修改时间倒序。主页只取前 3 条，其余在浮层里看。</summary>
    Private ReadOnly _SavesEntries As New List(Of SaveListEntry)    ''' <summary>_SavesEntries 属于哪个实例路径：切换实例后必须重扫，否则浮层会显示上一个版本的存档。</summary>
    Private _SavesEntriesInstance As String = Nothing
    ''' <summary>「查看全部」浮层只建一次，之后复用同一个实例（避免每次打开都重建列表与封面）。</summary>
    Private _SavesDialog As MySaveListDialog = Nothing
    ''' <summary>「查看全部」按钮当前是否显示（避免每次刷新都重播过渡动画）。</summary>
    Private _SavesAllShown As Boolean = False
    ''' <summary>「查看全部」宿主当前宽度：自己累加 + clamp，避免属性动画把 Width 写成负数。</summary>
    Private _SavesAllWidth As Double = 0

    ''' <summary>
    ''' 刷新存档数量显示，同时决定「查看全部」要不要出现。
    ''' </summary>
    Private Sub RefreshSavesCount()
        If LabSavesCount Is Nothing Then Return
        Dim HasInstance As Boolean = McInstanceSelected IsNot Nothing
        Dim Count As Integer = If(HasInstance, _SavesEntries.Count, 0)
        LabSavesCount.Text = If(Count = 0, "暂无", Count & " 个")
        If BtnSavesAll IsNot Nothing Then
            '只有超过 3 条才出现；出现/消失带过渡，切换版本时不会「啪」一下跳出来
            UpdateSavesAllButton(HasInstance AndAlso Count > 3)
        End If
    End Sub

    ''' <summary>
    ''' 「查看全部」的显隐过渡：宿主宽度 0↔76 平滑变化（外层 ClipToBounds 负责裁掉溢出的按钮），
    ''' 同时按钮淡入淡出。切换版本后存档数跨过 3 条时，按钮会「让出来 / 让回去」而不是突然出现。
    ''' </summary>
    Private Sub UpdateSavesAllButton(Show As Boolean)
        Try
            If PanSavesAllHost Is Nothing OrElse BtnSavesAll Is Nothing Then Return
            Const TargetWidth As Double = 76
            Dim IsShown As Boolean = PanSavesAllHost.Visibility = Visibility.Visible
            If Show = _SavesAllShown AndAlso Show = IsShown Then Return
            _SavesAllShown = Show
            AniStop("Saves All Button")
            If Show Then
                PanSavesAllHost.Visibility = Visibility.Visible
                If AniControlEnabled <> 0 Then
                    PanSavesAllHost.Width = TargetWidth
                    BtnSavesAll.Opacity = 1
                    _SavesAllWidth = TargetWidth
                    Return
                End If
                Dim StartWidth As Double = If(Double.IsNaN(PanSavesAllHost.Width), 0, Math.Max(0, PanSavesAllHost.Width))
                If StartWidth <= 0 Then BtnSavesAll.Opacity = 0
                _SavesAllWidth = StartWidth
                AniStart({
                    AaOpacity(BtnSavesAll, 1 - BtnSavesAll.Opacity, 170, 40, New AniEaseOutFluent(AniEasePower.Weak)),
                    AaDouble(Sub(d As Object)
                                 Try
                                     _SavesAllWidth = Math.Max(0, Math.Min(TargetWidth, _SavesAllWidth + CDbl(d)))
                                     PanSavesAllHost.Width = _SavesAllWidth
                                 Catch
                                 End Try
                             End Sub, Math.Max(0.1, TargetWidth - StartWidth), 210, 20, New AniEaseOutFluent(AniEasePower.Middle)),
                    AaCode(Sub()
                               PanSavesAllHost.Width = TargetWidth
                               _SavesAllWidth = TargetWidth
                           End Sub,, True)
                }, "Saves All Button")
            Else
                If Not IsShown Then Return
                If AniControlEnabled <> 0 Then
                    PanSavesAllHost.Width = 0
                    PanSavesAllHost.Visibility = Visibility.Collapsed
                    _SavesAllWidth = 0
                    Return
                End If
                Dim FromWidth As Double = If(Double.IsNaN(PanSavesAllHost.Width), PanSavesAllHost.ActualWidth, PanSavesAllHost.Width)
                If Double.IsInfinity(FromWidth) OrElse Double.IsNaN(FromWidth) OrElse FromWidth <= 0 Then FromWidth = TargetWidth
                _SavesAllWidth = FromWidth
                AniStart({
                    AaOpacity(BtnSavesAll, -BtnSavesAll.Opacity, 130, 0, New AniEaseInFluent(AniEasePower.Weak)),
                    AaDouble(Sub(d As Object)
                                 Try
                                     _SavesAllWidth = Math.Max(0, _SavesAllWidth - CDbl(d))
                                     PanSavesAllHost.Width = _SavesAllWidth
                                 Catch
                                 End Try
                             End Sub, FromWidth, 170, 20, New AniEaseInFluent(AniEasePower.Middle)),
                    AaCode(Sub()
                               PanSavesAllHost.Width = 0
                               PanSavesAllHost.Visibility = Visibility.Collapsed
                               _SavesAllWidth = 0
                           End Sub,, True)
                }, "Saves All Button")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "切换「查看全部」按钮失败")
        End Try
    End Sub

    ''' <summary>存档目录指纹：换实例、增删存档后都会变，没变就不用重扫。</summary>
    Private _SavesSign As String = Nothing
    ''' <summary>是否已有一条存档扫描线程在跑：同一时刻只扫一遍，期间的请求合并成「跑完补一次」。</summary>
    Private _SavesScanRunning As Boolean = False
    Private _SavesScanPending As Boolean = False
    Private _SavesScanPendingAnimate As Boolean = False
    Private _SavesScanPendingForce As Boolean = False

    ''' <summary>
    ''' 存档目录指纹：目录最后修改时间 + 子目录数量。
    ''' 只数文件夹、不读任何文件，比完整扫描便宜得多；增删/改名存档都会让它变化。
    ''' 返回空字符串表示算不出来，调用方会照常扫描。
    ''' </summary>
    Private Function SavesSignature(InstancePath As String) As String
        Try
            Dim Di As New IO.DirectoryInfo(InstancePath & "saves\")
            If Not Di.Exists Then Return "<none>"
            Dim Count As Integer = 0
            Dim MaxTick As Long = 0
            Try
                '只取目录元数据，不读任何文件：存档增删、改名、游戏内保存（Minecraft 会重写 level.dat）
                '都会让某个子目录的修改时间变，指纹也就跟着变
                For Each SubFolder As IO.DirectoryInfo In Di.EnumerateDirectories()
                    Count += 1
                    If SubFolder.LastWriteTimeUtc.Ticks > MaxTick Then MaxTick = SubFolder.LastWriteTimeUtc.Ticks
                Next
            Catch ex As Exception
                Count = -1
            End Try
            Return Di.LastWriteTimeUtc.Ticks.ToString() & "#" & Count.ToString() & "#" & MaxTick.ToString()
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 刷新当前版本下的存档列表。
    ''' </summary>
    ''' <param name="AnimateDone">True 时刷新完成后让列表依次淡入（手动点「刷新」时用）。</param>
    ''' <param name="OnDone">刷新结束（含未选版本、读取失败）后执行，用于恢复按钮状态。</param>
    ''' <param name="Force">True 时忽略目录指纹，强制重新扫描（手动点「刷新」时用）。</param>
    Public Sub RefreshSaves(Optional AnimateDone As Boolean = False, Optional OnDone As Action = Nothing, Optional Force As Boolean = False)
        Try
            If PanSavesList Is Nothing Then
                If OnDone IsNot Nothing Then OnDone()
                Return
            End If
            '不在此时清空列表：等待后台读取完成后一次性「清空 + 重建」，避免每次进入首页图标闪烁
            If McInstanceSelected Is Nothing Then
                _SavesEntries.Clear()
                _SavesEntriesInstance = Nothing
                _SavesSign = Nothing
                BuildSavesItems(PanSavesList, Nothing, "尚未选择版本")
                RefreshSavesCount()
                If OnDone IsNot Nothing Then OnDone()
                Return
            End If
            Dim InstancePath As String = McInstanceSelected.PathIndie
            Dim Sign As String = SavesSignature(InstancePath)
            '目录指纹没变、而且已经为这个实例建过列表：直接返回。
            '启动期 RefreshPage 会被触发好几次，以前每次都要新开一条线程把整个存档目录扫一遍。
            If Not Force AndAlso Sign <> "" AndAlso Sign = _SavesSign AndAlso _SavesEntriesInstance = InstancePath Then
                If OnDone IsNot Nothing Then OnDone()
                Return
            End If
            '已经有一条扫描线程在跑：合并成「跑完后再补一次」，不要并发开好几份扫同一个目录
            If _SavesScanRunning Then
                _SavesScanPending = True
                _SavesScanPendingAnimate = _SavesScanPendingAnimate OrElse AnimateDone
                _SavesScanPendingForce = _SavesScanPendingForce OrElse Force
                If OnDone IsNot Nothing Then OnDone()
                Return
            End If
            _SavesScanRunning = True
            _SavesSign = Sign
            RunInNewThread(
            Sub()
                Dim Entries As New List(Of SaveListEntry)
                Dim ScanOk As Boolean = True
                Try
                    Dim SavesFolder = DirectoryUtils.GetInfo(InstancePath & "saves\")
                    If SavesFolder.Exists Then
                        For Each Save In SavesFolder.EnumerateDirectories.OrderByDescending(Function(s) s.LastWriteTime)
                            Dim Sp = Save.FullName
                            '存档信息缓存：level.dat 没变就直接用上次解析的结果。
                            '以前每次回主页都要把每个存档的 level.dat 完整解一遍 NBT，存档多的玩家越用越慢。
                            Dim Info = GetSaveInfoCached(Sp)
                            Dim GameType As String = Info.GameType
                            Dim Parts As New List(Of String)
                            If Not String.IsNullOrWhiteSpace(Info.Version) Then Parts.Add(Info.Version)
                            Parts.Add(GameType)
                            Parts.Add("上次修改：" & StringUtils.FormatTimeSpan(Save.LastWriteTime - Date.Now, False))
                            Dim Cover = Sp.TrimEnd("\"c) & "\icon.png"
                            Entries.Add(New SaveListEntry With {
                                .Name = Save.Name,
                                .Info = String.Join(" · ", Parts),
                                .Logo = If(IO.File.Exists(Cover), Cover, PathImage & "Blocks/Grass.png"),
                                .Version = Info.Version,
                                .GameType = GameType,
                                .Modified = Save.LastWriteTime
                            })
                        Next
                    End If
                Catch ex As Exception
                    ScanOk = False
                    Logger.Warn(ex, "读取存档列表失败")
                End Try
                RunInUi(
                Sub()
                    Try
                        Dim Build As Action =
                        Sub()
                            Try
                                _SavesEntries.Clear()
                                _SavesEntries.AddRange(Entries)
                                _SavesEntriesInstance = InstancePath
                                '主页最多 3 条：其余只在「查看全部」浮层里出现
                                BuildSavesItems(PanSavesList, _SavesEntries.Take(3), "该版本还没有存档")
                                RefreshSavesCount()
                                If AnimateDone Then AnimateSavesRefreshed()
                                '扫描失败（权限、占用等）时不留下指纹：下次刷新还会重试，
                                '否则列表会一直停在空的「还没有存档」上
                                If Not ScanOk Then
                                    _SavesSign = Nothing
                                    _SavesEntriesInstance = Nothing
                                End If
                            Finally
                                If OnDone IsNot Nothing Then OnDone()
                            End Try
                        End Sub
                        '旧列表还在渐出时先别换内容：等它放完再重建，否则旧条目会被直接抹掉，渐出等于没播
                        Dim Wait As Integer = CInt(_SavesFadeOutUntil - GetTimeMs())
                        If Wait > 0 Then
                            ScheduleSavesBuild(Build, Wait)
                        Else
                            Build()
                        End If
                    Finally
                        '扫描收尾：期间又有人要求刷新（切了实例、点了刷新）就补跑一次
                        _SavesScanRunning = False
                        Dim Again As Boolean = _SavesScanPending
                        Dim AgainAnimate As Boolean = _SavesScanPendingAnimate
                        Dim AgainForce As Boolean = _SavesScanPendingForce
                        _SavesScanPending = False
                        _SavesScanPendingAnimate = False
                        _SavesScanPendingForce = False
                        If Again AndAlso Application.Current IsNot Nothing Then
                            Application.Current.Dispatcher.BeginInvoke(
                                New Action(Sub() RefreshSaves(AgainAnimate, Nothing, AgainForce)),
                                System.Windows.Threading.DispatcherPriority.Background)
                        End If
                    End Try
                End Sub)
            End Sub, "Refresh Saves List")
        Catch ex As Exception
            Logger.Error(ex, "刷新存档列表失败")
            If OnDone IsNot Nothing Then OnDone()
        End Try
    End Sub

    ''' <summary>存档列表只需要「版本」与「游戏模式」两个字段，连同 level.dat 的指纹一起缓存。</summary>
    Private Structure SaveInfoLite
        Public LevelDatTick As Long
        Public LevelDatSize As Long
        Public Version As String
        Public GameType As String
    End Structure
    Private Shared ReadOnly SaveInfoCache As New Dictionary(Of String, SaveInfoLite)
    Private Shared ReadOnly SaveInfoCacheLock As New Object

    ''' <summary>
    ''' 取存档的版本与游戏模式。level.dat 的最后修改时间与大小都没变时直接用缓存，
    ''' 避免每次刷新主页都把每个存档的 NBT 重新解析一遍。
    ''' </summary>
    Private Shared Function GetSaveInfoCached(SavePath As String) As SaveInfoLite
        Dim LevelDat As String = SavePath.TrimEnd("\"c) & "\level.dat"
        Dim Tick As Long = 0
        Dim Size As Long = 0
        Try
            Dim Fi As New IO.FileInfo(LevelDat)
            If Fi.Exists Then
                Tick = Fi.LastWriteTimeUtc.Ticks
                Size = Fi.Length
            End If
        Catch
        End Try
        SyncLock SaveInfoCacheLock
            Dim Cached As SaveInfoLite = Nothing
            If SaveInfoCache.TryGetValue(SavePath, Cached) AndAlso Cached.LevelDatTick = Tick AndAlso Cached.LevelDatSize = Size Then Return Cached
        End SyncLock
        Dim Info As New SaveInfoLite With {.LevelDatTick = Tick, .LevelDatSize = Size, .Version = "", .GameType = "未知"}
        Try
            Dim Si = ModSave.LoadSaveInfo(SavePath)
            Info.Version = If(Si.GameVersion, "")
            Info.GameType = ModSave.GameTypeName(Si.GameType)
        Catch ex As Exception
            Logger.Warn(ex, "读取存档信息失败")
        End Try
        SyncLock SaveInfoCacheLock
            If SaveInfoCache.Count > 500 Then SaveInfoCache.Clear() '防止切换大量存档目录后无限增长
            SaveInfoCache(SavePath) = Info
        End SyncLock
        Return Info
    End Function

    ''' <summary>
    ''' 把若干存档条目画进指定容器（主页的 PanSavesList）。
    ''' </summary>
    ''' <param name="Items">要显示的条目；为 Nothing 或空时显示占位文案。</param>
    ''' <param name="EmptyText">没有条目时的占位文案。</param>
    Private Sub BuildSavesItems(Target As Panel, Items As IEnumerable(Of SaveListEntry), EmptyText As String)
        If Target Is Nothing Then Return
        Target.Children.Clear()
        Dim HasAny As Boolean = False
        If Items IsNot Nothing Then
            For Each Entry In Items
                HasAny = True
                '存档文件夹名里可能带 § 颜色码：列表里只放纯文本，否则会显示成一串 §a 之类的符号
                Dim ShowName As String = McColorText.StripColorCodes(Entry.Name)
                If String.IsNullOrWhiteSpace(ShowName) Then ShowName = Entry.Name
                Dim Item As New MyListItem With {
                    .Title = ShowName,
                    .Info = Entry.Info,
                    .Height = 40,
                    .Type = MyListItem.CheckType.Clickable,
                    .Logo = Entry.Logo,
                    .LogoScale = 0.9
                }
                '在循环体里另存一份名字：VB 的 For Each 变量只有一份，直接在闭包里用它会让所有行都打开同一条
                Dim SaveName As String = Entry.Name
                AddHandler Item.Click, Sub(sender As Object, e As MouseButtonEventArgs)
                                           OpenSavePage(SaveName)
                                       End Sub
                Target.Children.Add(Item)
            Next
        End If
        If Not HasAny Then
            Target.Children.Add(New TextBlock With {
                .Text = EmptyText,
                .Margin = New Thickness(0, 2, 0, 0),
                .Foreground = FindResource("ColorBrushGray3"),
                .Opacity = 0.6
            })
        End If
    End Sub

    ''' <summary>「查看全部」：把当前版本的存档交给浮层，浮层从这颗按钮原地长出来。
    ''' 浮层只建一次，之后开合都复用——不然每次打开都像重新加载一遍。</summary>
    Private Sub BtnSavesAll_Click() Handles BtnSavesAll.Click
        Try
            If McInstanceSelected Is Nothing Then Return
            Dim Items As New List(Of SaveDialogItem)
            For Each Entry In _SavesEntries
                Items.Add(New SaveDialogItem With {
                    .Name = Entry.Name,
                    .Info = Entry.Info,
                    .Logo = Entry.Logo
                })
            Next
            Dim OwnerName As String = ""
            Try
                OwnerName = McInstanceSelected.Name
            Catch
            End Try
            If _SavesDialog Is Nothing Then _SavesDialog = New MySaveListDialog
            _SavesDialog.Open(BtnSavesAll, OwnerName, Items, AddressOf OpenSavesFolder, AddressOf OpenSavePage)
        Catch ex As Exception
            Logger.Error(ex, "打开存档浮层失败")
        End Try
    End Sub

    ''' <summary>旧列表渐出结束的时刻（毫秒时间戳）：重建列表要等它放完，否则旧条目会被直接抹掉。</summary>
    Private _SavesFadeOutUntil As Long = 0
    ''' <summary>等待渐出结束再执行的重建动作。</summary>
    Private _SavesBuildPending As Action = Nothing
    Private ReadOnly _SavesBuildTimer As New DispatcherTimer()
    Private _SavesBuildHooked As Boolean = False

    ''' <summary>点「刷新」时：当前列表整体渐变消失，并记下放完的时刻。</summary>
    Private Sub AnimateSavesFadeOut()
        Try
            If PanSavesList Is Nothing Then Return
            Const FadeTime As Integer = 160
            Const FadeStagger As Integer = 16
            Dim AniList As New List(Of AniData)
            Dim LastIndex As Integer = -1
            For i As Integer = 0 To PanSavesList.Children.Count - 1
                Dim El = TryCast(PanSavesList.Children(i), FrameworkElement)
                If El Is Nothing Then Continue For
                AniList.Add(AaOpacity(El, -El.Opacity, FadeTime, i * FadeStagger, New AniEaseOutFluent(AniEasePower.Weak)))
                LastIndex = i
            Next
            If AniList.Any() Then
                AniStart(AniList, "Saves Refresh Out")
                _SavesFadeOutUntil = GetTimeMs() + FadeTime + Math.Max(0, LastIndex) * FadeStagger
            Else
                _SavesFadeOutUntil = 0
            End If
        Catch ex As Exception
            Logger.Warn(ex, "存档列表淡出失败")
            _SavesFadeOutUntil = 0
        End Try
    End Sub

    ''' <summary>把重建列表的动作推迟到渐出放完之后。</summary>
    Private Sub ScheduleSavesBuild(Build As Action, WaitMs As Integer)
        Try
            If Build Is Nothing Then Return
            If Not _SavesBuildHooked Then
                _SavesBuildHooked = True
                AddHandler _SavesBuildTimer.Tick, AddressOf SavesBuildTimer_Tick
            End If
            _SavesBuildPending = Build
            _SavesBuildTimer.Stop()
            _SavesBuildTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, WaitMs))
            _SavesBuildTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "安排存档列表重建失败")
            Build()
        End Try
    End Sub

    Private Sub SavesBuildTimer_Tick()
        _SavesBuildTimer.Stop()
        Dim Build As Action = _SavesBuildPending
        _SavesBuildPending = Nothing
        If Build IsNot Nothing Then Build()
    End Sub

    ''' <summary>刷新完成：存档从屏幕外（列表左侧之外）一条条移进来。</summary>
    Private Sub AnimateSavesRefreshed()
        Try
            If PanSavesList Is Nothing Then Return
            '注意：不要给 MyListItem 换 RenderTransform —— 它内部把 RenderTransform 当 ScaleTransform 用，
            '换成 TranslateTransform 会在鼠标移上去时抛 InvalidCastException。
            '所以水平位移用 Margin.Left（AaX）来做，条目自己的变换保持原样；
            '起点给得足够远（-560），配合滚动区域的裁剪，看起来就是从屏幕外滑进来。
            Const SlideFrom As Double = 560
            Const SlideTime As Integer = 420
            Const SlideStagger As Integer = 140
            Dim Items = PanSavesList.Children.OfType(Of FrameworkElement)().ToList()
            Dim AniList As New List(Of AniData)
            For i As Integer = 0 To Items.Count - 1
                Dim El = Items(i)
                El.Opacity = 0
                El.Margin = New Thickness(-SlideFrom, El.Margin.Top, El.Margin.Right, El.Margin.Bottom)
                '先亮起来再滑到位：滑动过程中就能看见，不会出现"看不见的时候白滑"
                AniList.Add(AaOpacity(El, 1, 220, i * SlideStagger, New AniEaseOutFluent(AniEasePower.Weak)))
                AniList.Add(AaX(El, SlideFrom, SlideTime, i * SlideStagger, New AniEaseOutFluent(AniEasePower.Weak)))
            Next
            If AniList.Any() Then
                '兜底：整组跑完后把透明度与左边距拉正，避免某一条因为被打断停在半透明/偏移位置
                AniList.Add(AaCode(
                    Sub()
                        Try
                            If PanSavesList Is Nothing Then Return
                            For Each El In PanSavesList.Children.OfType(Of FrameworkElement)()
                                El.Opacity = 1
                                El.Margin = New Thickness(0, El.Margin.Top, El.Margin.Right, El.Margin.Bottom)
                            Next
                        Catch
                        End Try
                    End Sub,, True))
                AniStart(AniList, "Saves Refresh In")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "存档刷新完成动画失败")
            Try
                For Each El In PanSavesList.Children.OfType(Of FrameworkElement)()
                    El.Opacity = 1
                    El.Margin = New Thickness(0, El.Margin.Top, El.Margin.Right, El.Margin.Bottom)
                Next
            Catch
            End Try
        End Try
    End Sub

    ''' <summary>打开存档设置页（查看信息 / 修改 / 复制种子）。</summary>
    Private Sub OpenSavePage(SaveName As String)
        Try
            Dim SavePath As String = McInstanceSelected.PathIndie & "saves\" & SaveName
            If Not DirectoryUtils.Exists(SavePath) Then
                Hint("存档文件夹不存在", HintType.Red)
                Return
            End If
            Dim Page As New PageSaveSetup
            Page.Load(McInstanceSelected, SaveName, SavePath)
            FrmMain.PageChange(New FormMain.PageStackData With {
                .Page = FormMain.PageType.SaveInfo,
                .Additional = {"存档设置", Page}})
        Catch ex As Exception
            Logger.Error(ex, "打开存档设置失败")
        End Try
    End Sub

#End Region

#Region "皮肤"

    ''' <summary>
    ''' 把刚加载出来的皮肤按「账户名」记下来，供账户列表里各自的头像使用。
    ''' 注意只能用登录时用的账户名（邮箱 / 玩家名）：角色名可能和另一个账户名重名，
    ''' 按角色名记录会把头像串给别的账户，导致两个账户显示成同一张皮肤。
    ''' </summary>
    Private Shared Sub RememberSkinByName()
        Try
            If SkinMs IsNot Nothing AndAlso SkinMs.State = LoadState.Finished AndAlso Not String.IsNullOrWhiteSpace(SkinMs.Output) Then
                AccountSkinStore.AccountSkinSaveFromSession(McLoginType.Ms, SkinMs.Output)
            End If
            If SkinNide IsNot Nothing AndAlso SkinNide.State = LoadState.Finished AndAlso Not String.IsNullOrWhiteSpace(SkinNide.Output) Then
                AccountSkinStore.AccountSkinSaveFromSession(McLoginType.Nide, SkinNide.Output)
            End If
            If SkinAuth IsNot Nothing AndAlso SkinAuth.State = LoadState.Finished AndAlso Not String.IsNullOrWhiteSpace(SkinAuth.Output) Then
                AccountSkinStore.AccountSkinSaveFromSession(McLoginType.Auth, SkinAuth.Output)
            End If
            If SkinLegacy IsNot Nothing AndAlso SkinLegacy.State = LoadState.Finished AndAlso Not String.IsNullOrWhiteSpace(SkinLegacy.Output) Then
                AccountSkinStore.AccountSkinSave(McLoginType.Legacy, GetSessionName(McLoginType.Legacy), "", "", SkinLegacy.Output)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "记录账户头像失败")
        End Try
    End Sub

    ''' <summary>
    ''' 皮肤加载状态改变时刷新头像。
    ''' </summary>
    Private Sub OnSkinLoaderStateChanged()
        RememberSkinByName()
        RunInUi(Sub()
                    Try
                        RefreshHomeInfo()
                    Catch ex As Exception
                        Logger.Warn(ex, "刷新皮肤头像失败")
                    End Try
                End Sub, True)
    End Sub

    '微软正版皮肤
    Public Shared SkinMs As New LoaderTask(Of (String, String), String)("Loader Skin Ms", AddressOf SkinMsLoad, AddressOf SkinMsInput, ThreadPriority.AboveNormal)
    Private Shared Function SkinMsInput() As (String, String)
        '获取名称
        Return (Settings.Get(Of String)("CacheMsV2Name"), Settings.Get(Of String)("CacheMsV2Uuid"))
    End Function
    Private Shared Sub SkinMsLoad(Data As LoaderTask(Of (String, String), String))
        '清空已有皮肤
        '如果在输入时清空皮肤，若输入内容一样则不会执行 Load 方法，导致皮肤不被加载
        RunInUi(Sub() If FrmLoginMsSkin IsNot Nothing AndAlso FrmLoginMsSkin.Skin IsNot Nothing Then FrmLoginMsSkin.Skin.Clear())
        '获取 Url
        Dim UserName As String = Data.Input.Item1
        Dim Uuid As String = Data.Input.Item2
        If UserName = "" Then
            Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(UserName)) & ".png"
            Logger.Info("获取微软正版皮肤失败，ID 为空")
            GoTo Finish
        End If
        Try
            '先看玩家档案里有没有现成的皮肤地址：正版登录与令牌复用都会把档案 JSON 存下来，
            '里面就带着 skins。以前不管有没有档案都去 sessionserver 要一次，
            '于是每次启动都要为一个已经知道答案的问题多等一个跨境请求。
            Dim NoSkin As Boolean = False
            Dim ProfileSkin As String = ""
            If Uuid <> "" Then ProfileSkin = McSkinGetAddressFromProfile(Settings.Get(Of String)("CacheMsV2ProfileJson"), NoSkin, Uuid)
            If ProfileSkin <> "" Then
                '顺手记进皮肤索引：下次连档案都不用解析
                WriteIni(PathCache & "Skin\IndexMs.ini", Uuid, ProfileSkin)
                Data.Output = McSkinDownload(ProfileSkin)
                GoTo Finish
            End If
            If NoSkin Then
                '档案明确写着这个账号没有自定义皮肤：直接用内置头像，别再问服务器
                Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(UserName)) & ".png"
                Logger.Info("玩家档案里没有皮肤，使用内置头像")
                GoTo Finish
            End If
            Dim Result As String = McSkinGetAddress(Uuid, "Ms")
            If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & UserName)
            Result = McSkinDownload(Result)
            If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & UserName)
            Data.Output = Result
        Catch ex As Exception
            If ex.IsCanceled Then
                Data.Output = ""
                Return
            ElseIf ex.GetDisplay(False).Contains("(429)") Then
                Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(UserName)) & ".png"
                Logger.Error($"获取正版皮肤失败（{UserName}）：获取皮肤太过频繁，请 5 分钟后再试！", LogBehavior.Toast)
            ElseIf ex.GetDisplay(False).Contains("未设置自定义皮肤") Then
                Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(UserName)) & ".png"
                Logger.Info("用户未设置自定义皮肤，跳过皮肤加载")
            Else
                Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(UserName)) & ".png"
                Logger.Error(ex, $"获取微软正版皮肤失败（{UserName}）", LogBehavior.Toast)
            End If
        End Try
Finish:
        '刷新显示
        If FrmLoginMsSkin IsNot Nothing Then
            RunInUi(AddressOf FrmLoginMsSkin.Skin.Load)
        ElseIf Not Data.IsCanceled Then '如果已经中断，Input 也被清空，就不会再次刷新
            Data.Input = Nothing '清空输入，因为皮肤实际上没有被渲染，如果不清空切换到页面的 Start 会由于输入相同而不渲染
        End If
    End Sub

    '离线皮肤
    Public Shared SkinLegacy As New LoaderTask(Of (String, String), String)("Loader Skin Legacy", AddressOf SkinLegacyLoad, AddressOf SkinLegacyInput, ThreadPriority.AboveNormal)
    Private Shared Function SkinLegacyInput() As (String, String)
        '根据类型判断输入
        Dim Type As Integer = Settings.Get(Of Integer)("LaunchSkinType")
        Select Case Type
            Case 0
                Dim Name As String = ""
                If FrmLaunchLeft IsNot Nothing AndAlso FrmLaunchLeft.ComboName IsNot Nothing Then
                    Name = FrmLaunchLeft.ComboName.Text.Trim
                End If
                If Name = "" AndAlso Settings.Get(Of String)("LoginLegacyName") <> "" Then
                    Name = Settings.Get(Of String)("LoginLegacyName").ToString.BeforeFirst("¨")
                End If
                Return ("0", Name)
            Case 3
                Return ("3", Settings.Get(Of String)("LaunchSkinID"))
            Case Else
                Return (Type.ToString, "")
        End Select
    End Function
    Private Shared Sub SkinLegacyLoad(Data As LoaderTask(Of (String, String), String))
        '获取 Url
        Select Case CInt(Data.Input.Item1)
            Case 0 '默认
                Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(Data.Input.Item2)) & ".png"
            Case 1 'Steve
UseDefault:
                Data.Output = PathImage & "Skins/Steve.png"
            Case 2 'Alex
                Data.Output = PathImage & "Skins/Alex.png"
            Case 3 '正版
                Dim ID As String = Data.Input.Item2
                Try
                    If ID.Count < 2 Then
                        Data.Output = PathImage & "Skins/Steve.png"
                    Else
                        Dim Result As String = McLoginMojangUuid(ID, True)
                        If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & ID)
                        Result = McSkinGetAddress(Result, "Mojang")
                        If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & ID)
                        Result = McSkinDownload(Result)
                        If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & ID)
                        Data.Output = Result
                    End If
                Catch ex As Exception
                    If ex.IsCanceled Then
                        Data.Output = ""
                        Return
                    ElseIf ex.GetDisplay(False).Contains("(429)") Then
                        Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(ID)) & ".png"
                        Logger.Info($"获取离线登录使用的正版皮肤失败（{ID}）：获取皮肤太过频繁，请 5 分钟后再试！")
                    Else
                        Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(ID)) & ".png"
                        Logger.Warn(ex, $"获取离线登录使用的正版皮肤失败（{ID}）")
                    End If
                End Try
            Case 4 '自定义
                If Not FileUtils.Exists(PathSkin) Then
                    Hint("未找到离线皮肤自定义文件，可能它已被删除。缘启 将使用默认的 Steve 皮肤！")
                    Settings.Set("LaunchSkinType", 1)
                    GoTo UseDefault
                End If
                Data.Output = PathSkin
        End Select
    End Sub

    '统一通行证皮肤
    Public Shared SkinNide As New LoaderTask(Of (String, String), String)("Loader Skin Nide", AddressOf SkinNideLoad, AddressOf SkinNideInput, ThreadPriority.AboveNormal)
    Private Shared Function SkinNideInput() As (String, String)
        '获取名称
        Return (Settings.Get(Of String)("CacheNideName"), Settings.Get(Of String)("CacheNideUuid"))
    End Function
    Private Shared Sub SkinNideLoad(Data As LoaderTask(Of (String, String), String))
        '清空已有皮肤
        '如果在输入时清空皮肤，若输入内容一样则不会执行 Load 方法，导致皮肤不被加载
        RunInUi(Sub() If FrmLoginNideSkin IsNot Nothing AndAlso FrmLoginNideSkin.Skin IsNot Nothing Then FrmLoginNideSkin.Skin.Clear())
        '获取 Url
        Dim UserName As String = Data.Input.Item1
        Dim Uuid As String = Data.Input.Item2
        If UserName = "" Then
            Data.Output = PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(UserName)) & ".png"
            Logger.Info("获取统一通行证皮肤失败，ID 为空")
            GoTo Finish
        End If
        Try
            Dim Result As String = McSkinGetAddress(Uuid, "Nide")
            If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & UserName)
            Result = McSkinDownload(Result)
            If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & UserName)
            Data.Output = Result
        Catch ex As Exception
            If ex.IsCanceled Then
                Data.Output = ""
                Return
            ElseIf ex.GetDisplay(False).Contains("(429)") Then
                Data.Output = PathImage & "Skins/Steve.png"
                Logger.Error($"获取统一通行证皮肤失败（{UserName}）：获取皮肤太过频繁，请 5 分钟后再试！", LogBehavior.Toast)
            ElseIf ex.GetDisplay(False).Contains("未设置自定义皮肤") Then
                Data.Output = PathImage & "Skins/Steve.png"
                Logger.Info("用户未设置自定义皮肤，跳过皮肤加载")
            Else
                Data.Output = PathImage & "Skins/Steve.png"
                Logger.Error(ex, $"获取统一通行证皮肤失败（{UserName}）", LogBehavior.Toast)
            End If
        End Try
Finish:
        '刷新显示
        If FrmLoginNideSkin IsNot Nothing Then
            RunInUi(AddressOf FrmLoginNideSkin.Skin.Load)
        ElseIf Not Data.IsCanceled Then '如果已经中断，Input 也被清空，就不会再次刷新
            Data.Input = Nothing '清空输入，因为皮肤实际上没有被渲染，如果不清空切换到页面的 Start 会由于输入相同而不渲染
        End If
    End Sub

    'Authlib-Injector 皮肤
    Public Shared SkinAuth As New LoaderTask(Of (String, String), String)("Loader Skin Auth", AddressOf SkinAuthLoad, AddressOf SkinAuthInput, ThreadPriority.AboveNormal)
    Private Shared Function SkinAuthInput() As (String, String)
        '获取名称
        Return (Settings.Get(Of String)("CacheAuthName"), Settings.Get(Of String)("CacheAuthUuid"))
    End Function
    Private Shared Sub SkinAuthLoad(Data As LoaderTask(Of (String, String), String))
        '清空已有皮肤
        '如果在输入时清空皮肤，若输入内容一样则不会执行 Load 方法，导致皮肤不被加载
        RunInUi(Sub() If FrmLoginAuthSkin IsNot Nothing AndAlso FrmLoginAuthSkin.Skin IsNot Nothing Then FrmLoginAuthSkin.Skin.Clear())
        '获取 Url
        Dim UserName As String = Data.Input.Item1
        Dim UUID As String = Data.Input.Item2
        If UserName = "" Then
            Data.Output = PathImage & "Skins/Steve.png"
            Logger.Info("获取 Authlib-Injector 皮肤失败，ID 为空")
            GoTo Finish
        End If
        Try
            Dim Result As String = McSkinGetAddress(UUID, "Auth")
            If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & UserName)
            Result = McSkinDownload(Result)
            If Data.IsCanceled Then Throw New OperationCanceledException("当前任务已取消：" & UserName)
            Data.Output = Result
        Catch ex As Exception
            If ex.IsCanceled Then
                Data.Output = ""
                Return
            ElseIf ex.GetDisplay(False).Contains("(429)") Then
                Data.Output = PathImage & "Skins/Steve.png"
                Logger.Error($"获取 Authlib-Injector 皮肤失败（{UserName}）：获取皮肤太过频繁，请 5 分钟后再试！", LogBehavior.Toast)
            ElseIf ex.GetDisplay(False).Contains("未设置自定义皮肤") Then
                Data.Output = PathImage & "Skins/Steve.png"
                Logger.Info("用户未设置自定义皮肤，跳过皮肤加载")
            Else
                Data.Output = PathImage & "Skins/Steve.png"
                Logger.Error(ex, $"获取 Authlib-Injector 皮肤失败（{UserName}）", LogBehavior.Toast)
            End If
        End Try
Finish:
        '刷新显示
        If FrmLoginAuthSkin IsNot Nothing Then
            RunInUi(AddressOf FrmLoginAuthSkin.Skin.Load)
        ElseIf Not Data.IsCanceled Then '如果已经中断，Input 也被清空，就不会再次刷新
            Data.Input = Nothing '清空输入，因为皮肤实际上没有被渲染，如果不清空切换到页面的 Start 会由于输入相同而不渲染
        End If
    End Sub

    '全部皮肤加载器
    '需要放在其中元素的后面，否则会因为它提前被加载而莫名其妙变成 Nothing
    Public Shared SkinLoaders As New List(Of LoaderTask(Of (String, String), String)) From {SkinMs, SkinLegacy, SkinNide, SkinAuth}

#End Region

    '主页无版本快捷操作
    Private Sub BtnImportFolder_Click() Handles BtnImportFolder.Click
        If Not PageSetupUI.HiddenForceShow AndAlso Settings.Get(Of Boolean)("UiHiddenFunctionSelect") Then Return
        PageSelectLeft.AddFolderFromDialog()
    End Sub

    Private Sub BtnImportModpack_Click() Handles BtnImportModpack.Click
        If Not PageSetupUI.HiddenForceShow AndAlso Settings.Get(Of Boolean)("UiHiddenPageDownload") Then Return
        ModpackInstall()
    End Sub

    '版本选择按钮
    Private Sub BtnVersion_Click() Handles BtnVersion.Click
        If McLaunchLoader.State = LoadState.Loading Then Return
        FrmMain.PageChange(FormMain.PageType.InstanceSelect)
    End Sub

    '游玩洞察卡片：进入工具箱的「游戏统计」页
    Private Sub PanInsightCard_Click(sender As Object, e As MouseButtonEventArgs)
        If FrmMain Is Nothing Then Return
        FrmMain.PageChange(FormMain.PageType.Tools, FormMain.PageSubType.OtherGameStats)
    End Sub
    '启动按钮
    Public Sub LaunchButtonClick() Handles BtnLaunch.Click
        If McLaunchLoader.State = LoadState.Loading OrElse BtnLaunchState = 4 OrElse Not BtnLaunch.IsEnabled OrElse
            (FrmMain.PageRight IsNot Nothing AndAlso FrmMain.PageRight.PageState <> MyPageRight.PageStates.ContentStay AndAlso FrmMain.PageRight.PageState <> MyPageRight.PageStates.ContentEnter) Then Return
        '愚人节处理
        If IsAprilEnabled AndAlso Not IsAprilGiveup Then
            IsAprilGiveup = True
            Settings.Set("AprilYear", Date.Now.Year)
            FrmLaunchLeft.AprilScaleTrans.ScaleX = 1
            FrmLaunchLeft.AprilScaleTrans.ScaleY = 1
            FrmLaunchLeft.AprilPosTrans.X = 0
            FrmLaunchLeft.AprilPosTrans.Y = 0
            FrmMain.BtnExtraApril.ShowRefresh()
        End If
        '当前实例正在跑（且是当前账号开的）：按钮这时是"关闭游戏"
        If BtnLaunch.Text = "关闭游戏" Then
            Dim RunningWatcher As ModWatcher.Watcher = GetRunningWatcherForCurrent()
            If RunningWatcher IsNot Nothing Then
                RunningWatcher.Kill()
                Hint("已关闭当前实例的游戏", HintType.Green)
            End If
            RefreshLaunchButtonText()
            Return
        End If
        '实际的启动
        If BtnLaunch.Text = "启动游戏" Then
            McLaunchStart()
        ElseIf BtnLaunch.Text = "下载游戏" Then
            FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadInstall)
        End If
    End Sub
    '===============================
    '  运行状态 → 「启动游戏」变「关闭游戏」
    '===============================

    ''' <summary>
    ''' 取出「当前实例 + 当前账号」正在运行的游戏。
    ''' 账号不一致时返回 Nothing：那是另一个账号开的另一份游戏，要允许继续多开。
    ''' </summary>
    ''' <summary>启动按钮的两个图标：右侧三角 = 启动，实心方块 = 关闭。</summary>
    Private Const LaunchLogoPlay As String = "M6.8,4.4 L15.4,10 L6.8,15.6 Z"
    Private Const LaunchLogoStop As String = "M5.2,5.2 L14.8,5.2 L14.8,14.8 L5.2,14.8 Z"

    Private Function GetRunningWatcherForCurrent() As ModWatcher.Watcher
        Try
            If McInstanceSelected Is Nothing Then Return Nothing
            Dim CurrentName As String = If(McLoginName(), "")
            Dim CurrentType As McLoginType = McLoginType.Legacy
            Try
                Dim CurRef = AccountPool.GetVersionAccount()
                If CurRef IsNot Nothing Then CurrentType = CurRef.Type Else CurrentType = Settings.Get(Of McLoginType)("LoginType")
            Catch
            End Try
            For Each Watch As ModWatcher.Watcher In McWatcherList
                If Watch Is Nothing OrElse Watch.GameProcess Is Nothing Then Continue For
                If Watch.GameProcess.HasExited Then Continue For
                If Watch.Instance Is Nothing Then Continue For
                If Not PathUtils.IsSame(Watch.Instance.PathVersion, McInstanceSelected.PathVersion) Then Continue For
                If Not String.IsNullOrWhiteSpace(Watch.AccountName) AndAlso Not String.IsNullOrWhiteSpace(CurrentName) Then
                    If Not String.Equals(Watch.AccountName, CurrentName, StringComparison.OrdinalIgnoreCase) Then Continue For
                If Watch.AccountType <> CurrentType Then Continue For
                End If
                Return Watch
            Next
        Catch ex As Exception
        End Try
        Return Nothing
    End Function

    ''' <summary>按运行状态刷新启动按钮文字（只在版本已就绪时改）。</summary>
    Public Sub RefreshLaunchButtonText()
        Try
            If BtnLaunch Is Nothing OrElse Not BtnLaunch.IsLoaded Then Return
            If BtnLaunchState <> 3 Then Return
            Dim Running As ModWatcher.Watcher = GetRunningWatcherForCurrent()
            Dim Want As String = If(Running Is Nothing, "启动游戏", "关闭游戏")
            If FrmLaunchLeft.BtnLaunch.Text <> Want Then
                FrmLaunchLeft.BtnLaunch.Text = Want
                Logger.Info($"启动按钮：{Want}")
            End If
            '关闭游戏用红色 + 方块，启动游戏用主题色 + 三角
            Try
                If Running Is Nothing Then
                    If FrmLaunchLeft.BtnLaunch.ColorType <> MyButton.ColorState.Highlight Then FrmLaunchLeft.BtnLaunch.ColorType = MyButton.ColorState.Highlight
                    If FrmLaunchLeft.BtnLaunch.Logo <> LaunchLogoPlay Then FrmLaunchLeft.BtnLaunch.Logo = LaunchLogoPlay
                Else
                    If FrmLaunchLeft.BtnLaunch.ColorType <> MyButton.ColorState.Red Then FrmLaunchLeft.BtnLaunch.ColorType = MyButton.ColorState.Red
                    If FrmLaunchLeft.BtnLaunch.Logo <> LaunchLogoStop Then FrmLaunchLeft.BtnLaunch.Logo = LaunchLogoStop
                End If
            Catch ex As Exception
            End Try
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 账户池为空时同步主按钮的禁用状态；账号增删后无需重扫版本列表。
    ''' 游戏已经运行时仍优先保留“关闭游戏”。
    ''' </summary>
    Private Sub RefreshLaunchAccountAvailability()
        Try
            If BtnLaunch Is Nothing OrElse Not BtnLaunch.IsLoaded Then Return
            If McInstanceSelected Is Nothing Then Return
            If BtnLaunchState <> 3 AndAlso BtnLaunchState <> 4 Then Return
            If GetRunningWatcherForCurrent() IsNot Nothing Then
                If BtnLaunchState = 4 Then
                    BtnLaunchState = 3
                    FrmLaunchLeft.BtnLaunch.UseGrayDisabledBackground = False
                    FrmLaunchLeft.BtnLaunch.IsEnabled = True
                    RefreshLaunchButtonText()
                End If
                Return
            End If
            If Not HasAnyAccount() Then
                If BtnLaunchState <> 4 Then
                    BtnLaunchState = 4
                    FrmLaunchLeft.BtnLaunch.Text = "尚未注册账号"
                    FrmLaunchLeft.BtnLaunch.UseGrayDisabledBackground = True
                    FrmLaunchLeft.BtnLaunch.IsEnabled = True
                    FrmLaunchLeft.BtnLaunch.Logo = LaunchLogoPlay
                    Logger.Info("启动按钮：已选择版本但尚未注册账号")
                End If
            ElseIf BtnLaunchState = 4 Then
                BtnLaunchState = 3
                FrmLaunchLeft.BtnLaunch.UseGrayDisabledBackground = False
                FrmLaunchLeft.BtnLaunch.IsEnabled = True
                RefreshLaunchButtonText()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "刷新启动按钮账号状态失败")
        End Try
    End Sub

    '---- 彩蛋：启动按钮躲开鼠标 ----

    Private _DodgeTransform As TranslateTransform = Nothing
    Private _DodgeX As Double = 0
    Private _DodgeY As Double = 0
    Private _DodgeActive As Boolean = False
    Private _DodgeHooked As Boolean = False

    Private Function IsEasterEggMode() As Boolean
        Try
            Return FrmMain IsNot Nothing AndAlso FrmMain.SplashPlayedSpecial = ModSplashEvent.SpecialSplashTypes.EasterEgg
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>只有点了彩蛋问候语（整页弹跳已开始）才让按钮躲鼠标。</summary>
    Private Sub UpdateDodgeState()
        Try
            Dim Running As Boolean = False
            Try
                Running = IsEasterEggMode() AndAlso FrmMain.EasterEggChaosRunning
            Catch ex As Exception
            End Try
            If Running Then
                If _DodgeTransform Is Nothing AndAlso BtnLaunch IsNot Nothing Then
                    _DodgeTransform = New TranslateTransform(0, 0)
                    BtnLaunch.RenderTransform = _DodgeTransform
                End If
                '按钮带投影，纯位移也会整块重绘；缓存成位图后移动只走合成器
                If BtnLaunch IsNot Nothing AndAlso BtnLaunch.CacheMode Is Nothing Then
                    BtnLaunch.CacheMode = New BitmapCache(RenderAtScale:=1.0)
                End If
                If Not _DodgeHooked Then
                    _DodgeActive = False
                    AddHandler CompositionTarget.Rendering, AddressOf DodgeRender
                    _DodgeHooked = True
                End If
            Else
                If _DodgeHooked Then
                    RemoveHandler CompositionTarget.Rendering, AddressOf DodgeRender
                    _DodgeHooked = False
                End If
                If BtnLaunch IsNot Nothing Then BtnLaunch.CacheMode = Nothing
                ResetLaunchDodge()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "更新按钮躲避状态失败")
        End Try
    End Sub

    ''' <summary>
    ''' 每帧朝"远离鼠标"的目标靠拢，带阻尼与迟滞，不会抖。
    ''' 进入 150px 开始躲，退到 225px 才回来，避免来回横跳。
    ''' </summary>
    Private Sub DodgeRender(sender As Object, e As EventArgs)
        Try
            If BtnLaunch Is Nothing OrElse Not BtnLaunch.IsLoaded OrElse _DodgeTransform Is Nothing Then Return
            '距离要按按钮"没被推走时"的位置算：否则按钮一动，光标相对它的方向就翻了，会来回跳
            Dim Host As UIElement = Nothing
            Try
                Host = TryCast(VisualTreeHelper.GetParent(BtnLaunch), UIElement)
            Catch ex As Exception
            End Try
            If Host Is Nothing Then Host = BtnLaunch
            Dim CursorInHost As Point = Mouse.GetPosition(Host)
            Dim TopLeft As Point = BtnLaunch.TranslatePoint(New Point(0, 0), Host)
            Dim BaseCenterX As Double = TopLeft.X - _DodgeX + BtnLaunch.ActualWidth / 2
            Dim BaseCenterY As Double = TopLeft.Y - _DodgeY + BtnLaunch.ActualHeight / 2
            Dim Dx As Double = CursorInHost.X - BaseCenterX
            Dim Dy As Double = CursorInHost.Y - BaseCenterY
            Dim Dist As Double = Math.Sqrt(Dx * Dx + Dy * Dy)
            Const Radius As Double = 150
            If Dist < Radius Then
                _DodgeActive = True
            ElseIf Dist > Radius * 1.5 Then
                _DodgeActive = False
            End If
            Dim TargetX As Double = 0
            Dim TargetY As Double = 0
            If _DodgeActive Then
                Dim Len As Double = Math.Max(1, Dist)
                Dim Push As Double = Radius * 0.95
                TargetX = Math.Max(-320, Math.Min(320, -Dx / Len * Push))
                TargetY = Math.Max(-160, Math.Min(160, -Dy / Len * Push))
            End If
            _DodgeX += (TargetX - _DodgeX) * 0.22
            _DodgeY += (TargetY - _DodgeY) * 0.22
            _DodgeTransform.X = _DodgeX
            _DodgeTransform.Y = _DodgeY
        Catch ex As Exception
        End Try
    End Sub

    Private Sub ResetLaunchDodge()
        Try
            _DodgeActive = False
            _DodgeX = 0
            _DodgeY = 0
            If _DodgeTransform IsNot Nothing Then
                _DodgeTransform.X = 0
                _DodgeTransform.Y = 0
            End If
        Catch ex As Exception
        End Try
    End Sub
    Private _LaunchButtonTimer As Windows.Threading.DispatcherTimer = Nothing
    ''' <summary>每 500ms 同步一次：游戏启动/结束、切换账号都会反映到按钮上。</summary>
    Private Sub StartLaunchButtonTimer()
        Try
            If _LaunchButtonTimer IsNot Nothing Then Return
            _LaunchButtonTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(500)}
            AddHandler _LaunchButtonTimer.Tick,
                Sub()
                    RefreshLaunchAccountAvailability()
                    RefreshLaunchButtonText()
                    UpdateDodgeState()
                End Sub
            _LaunchButtonTimer.Start()
        Catch ex As Exception
        End Try
    End Sub

    Private BtnLaunchState As Integer = 0
    Private BtnLaunchInstance As McInstance = Nothing
    Public Sub RefreshButtonsUI() Handles BtnLaunch.Loaded
        If Not BtnLaunch.IsLoaded Then Return
        '按钮挂载同样发生在切换动画中途：重刷新并入统一延迟，避免动画中途卡顿（按钮文字状态仍立即更新）
        ScheduleLoadedRefresh()
        '获取当前状态
        Dim CurrentState As Integer
        Dim LoaderBusy As Boolean = McInstanceListLoader.State = LoadState.Loading OrElse McFolderListLoader.State = LoadState.Loading
        '已经有可用实例时，不要因为后台又扫了一遍版本列表就退回「正在加载」：
        '实例没变、按钮本来就能点，降级只会让按钮文字一退一进（日志里 41.749 → 42.275 → 42.489 就是它）。
        '只有「还没有实例」或「实例已经不属于当前游戏文件夹」时才按加载中处理。
        Dim InstanceUsable As Boolean = False
        If McInstanceSelected IsNot Nothing Then
            Try
                InstanceUsable = String.IsNullOrEmpty(McFolderSelected) OrElse PathUtils.IsParentOf(McFolderSelected, McInstanceSelected.PathVersion)
            Catch ex As Exception
                InstanceUsable = False
            End Try
        End If
        If Not IsLoadFinished Then
            CurrentState = 0
        ElseIf InstanceUsable Then
            '版本已就绪但账户池为空时，不把主按钮显示成可启动状态。
            '若当前实例已经有游戏在运行，仍优先保留“关闭游戏”。
            CurrentState = If(GetRunningWatcherForCurrent() Is Nothing AndAlso Not HasAnyAccount(), 4, 3)
        ElseIf LoaderBusy Then
            CurrentState = 0
        ElseIf McInstanceSelected Is Nothing Then
            If Settings.Get(Of Boolean)("UiHiddenPageDownload") AndAlso Not PageSetupUI.HiddenForceShow Then
                CurrentState = 1
            Else
                CurrentState = 2
            End If
        Else
            CurrentState = 3
        End If
        '更新状态
        If CurrentState = BtnLaunchState AndAlso
           If(McInstanceSelected Is Nothing, "", McInstanceSelected.PathVersion) = If(BtnLaunchInstance Is Nothing, "", BtnLaunchInstance.PathVersion) Then GoTo ExitRefresh
        BtnLaunchInstance = McInstanceSelected
        BtnLaunchState = CurrentState
        FrmLaunchLeft.BtnLaunch.UseGrayDisabledBackground = CurrentState = 4
        Select Case CurrentState
            Case 0
                Logger.Info("启动按钮：正在加载 Minecraft 版本")
                FrmLaunchLeft.BtnLaunch.Text = "正在加载"
                FrmLaunchLeft.BtnLaunch.IsEnabled = True
                FrmLaunchLeft.LabInstanceName.Text = "正在加载中，请稍候"
                FrmLaunchLeft.BtnVersion.IsEnabled = False
                FrmLaunchLeft.BtnMore.Visibility = Visibility.Collapsed
            Case 1
                Logger.Info("启动按钮：无 Minecraft 版本，下载已禁用")
                FrmLaunchLeft.BtnLaunch.Text = "启动游戏"
                FrmLaunchLeft.BtnLaunch.IsEnabled = False
                FrmLaunchLeft.LabInstanceName.Text = "未找到可用的游戏版本"
                FrmLaunchLeft.BtnVersion.IsEnabled = True
                FrmLaunchLeft.BtnMore.Visibility = Visibility.Collapsed
            Case 2
                Logger.Info("启动按钮：无 Minecraft 版本，要求下载")
                FrmLaunchLeft.BtnLaunch.Text = "下载游戏"
                FrmLaunchLeft.BtnLaunch.IsEnabled = True
                FrmLaunchLeft.LabInstanceName.Text = "未找到可用的游戏版本"
                FrmLaunchLeft.BtnVersion.IsEnabled = True
                FrmLaunchLeft.BtnMore.Visibility = Visibility.Collapsed
            Case 3
                Logger.Info($"启动按钮：Minecraft 版本：{McInstanceSelected.PathVersion}")
                FrmLaunchLeft.BtnLaunch.Text = "启动游戏"
                FrmLaunchLeft.BtnVersion.IsEnabled = True
                FrmLaunchLeft.BtnLaunch.IsEnabled = True
                FrmLaunchLeft.LabInstanceName.Text = McInstanceSelected.Name
                RefreshLaunchButtonText()
                'FrmLaunchLeft.BtnMore.Visibility = Visibility.Visible '由功能隐藏设置修改
            Case 4
                Logger.Info($"启动按钮：已选择版本但尚未注册账号：{McInstanceSelected.PathVersion}")
                FrmLaunchLeft.BtnLaunch.Text = "尚未注册账号"
                FrmLaunchLeft.BtnLaunch.IsEnabled = True
                FrmLaunchLeft.BtnLaunch.Logo = LaunchLogoPlay
                FrmLaunchLeft.BtnVersion.IsEnabled = True
                FrmLaunchLeft.LabInstanceName.Text = McInstanceSelected.Name
        End Select
ExitRefresh:
        '功能隐藏
        Dim SelectAvailable As Boolean = PageSetupUI.HiddenForceShow OrElse Not Settings.Get(Of Boolean)("UiHiddenFunctionSelect")
        Dim DownloadAvailable As Boolean = PageSetupUI.HiddenForceShow OrElse Not Settings.Get(Of Boolean)("UiHiddenPageDownload")
        Dim ShowNoInstanceImports As Boolean = CurrentState <> 0 AndAlso McInstanceSelected Is Nothing
        FrmLaunchLeft.BtnVersion.Visibility = If(SelectAvailable, Visibility.Visible, Visibility.Collapsed)
        FrmLaunchLeft.BtnImportFolder.Visibility = If(ShowNoInstanceImports AndAlso SelectAvailable, Visibility.Visible, Visibility.Collapsed)
        FrmLaunchLeft.BtnImportModpack.Visibility = If(ShowNoInstanceImports AndAlso DownloadAvailable, Visibility.Visible, Visibility.Collapsed)
        Dim HasSelectedVersion As Boolean = CurrentState = 3 OrElse CurrentState = 4
        FrmLaunchLeft.BtnInstanceFolder.Visibility = If(HasSelectedVersion, Visibility.Visible, Visibility.Collapsed)
        If HasSelectedVersion Then
            FrmLaunchLeft.BtnMore.Visibility = FrmLaunchLeft.BtnVersion.Visibility
        End If
    End Sub
    '取消按钮
    Public Sub BtnCancel_Click() Handles BtnCancel.Click
        If McLaunchLoaderReal IsNot Nothing Then
            McLaunchLoaderReal.Cancel()
            McLaunchLog("已取消启动")
            Try
                If McLaunchWatcher IsNot Nothing Then
                    McLaunchWatcher.Kill()
                ElseIf McLaunchProcess IsNot Nothing Then
                    If Not McLaunchProcess.HasExited Then McLaunchProcess.Kill()
                End If
            Catch ex As Exception
                Logger.Error(ex, "取消启动结束进程失败", LogBehavior.Toast)
            End Try
        End If
    End Sub
    '版本设置按钮
    Private Sub BtnMore_Click() Handles BtnMore.Click
        If McLaunchLoader.State = LoadState.Loading Then Return
        If McInstanceLock.IsLocked(McInstanceSelected) Then
            Hint("该版本正在被修改，暂时无法进入版本设置！", HintType.Red)
            Return
        End If
        McInstanceSelected.Load()
        PageInstanceLeft.Instance = McInstanceSelected
        FrmMain.PageChange(FormMain.PageType.InstanceSetup, 0)
    End Sub
    ''' <summary>
    ''' 每 0.1s 执行一次，刷新启动的数据 UI 显示。
    ''' </summary>
    Public Sub LaunchingRefresh()
        Try
            If McLaunchLoaderReal.State = LoadState.Canceled Then Return
            '阶段状态获取
            Dim IsLaunched As Boolean = False '是否已经启动游戏，只是在等待窗口
            Try
                For Each Loader In McLaunchLoaderReal.GetLoaderList(False)
                    If Loader.State = LoadState.Loading OrElse Loader.State = LoadState.Waiting Then
                        LabLaunchingStage.Text = Loader.Name
                        IsLaunched = Loader.Name = "等待游戏窗口出现" OrElse Loader.Name = "结束处理"
                        Exit Try
                    End If
                Next
                LabLaunchingStage.Text = "已完成"
            Catch ex As Exception
                Logger.Warn(ex, "获取是否启动完成失败，可能是由于启动状态改变导致集合已修改")
                Return
            End Try
            LabLaunchingTitle.Text = If(IsLaunched OrElse McLaunchLoaderReal.State = LoadState.Finished,
                "已启动游戏",
                If(CurrentLaunchOptions.SaveBatch Is Nothing, "正在启动游戏", "正在导出启动脚本"))
            If AniIsRun("Launch State Page") Then IsLaunched = False '等待页面切换动画完成
            '更新进度
            Dim ActualProgress = McLaunchLoaderReal.Progress
            If ActualProgress >= ShowProgress Then ShowProgress += (ActualProgress - ShowProgress) * 0.1 + 0.0025 '向实际进度靠一点
            If ActualProgress <= ShowProgress Then ShowProgress = ActualProgress '原来或处理后变得比实际进度高，直接回退
            If IsLaunched Then ShowProgress = 1 '如果已经完成了，就不卖关子了
            LabLaunchingProgress.Text = (ShowProgress * 100).ToString("0.00") & " %"
            '更新下载速度
            Dim HasLaunchDownloader As Boolean = False
            Try
                If NetManager.Speed = 0 AndAlso LabLaunchingDownload.Visibility = Visibility.Collapsed Then
                    '可能只是在检查文件，没有实际下载
                    HasLaunchDownloader = False
                Else
                    For Each Loader In NetManager.Tasks
                        If Loader.RealParent IsNot Nothing AndAlso Loader.RealParent.Name = "Minecraft 启动" AndAlso Loader.State = LoadState.Loading Then HasLaunchDownloader = True
                    Next
                End If
            Catch ex As Exception
                Logger.Warn(ex, "获取 Minecraft 启动下载器失败，可能是因为启动被取消")
                HasLaunchDownloader = False
            End Try
            LabLaunchingDownload.Text = StringUtils.FormatByteSize(NetManager.Speed) & "/s"
            '进度改变动画
            Dim AnimList As New List(Of AniData) From {
                 AaGridLengthWidth(ProgressLaunchingFinished, ShowProgress - ProgressLaunchingFinished.Width.Value, 130,, New AniEaseOutFluent),
                 AaGridLengthWidth(ProgressLaunchingUnfinished, 1 - ShowProgress - ProgressLaunchingUnfinished.Width.Value, 130,, New AniEaseOutFluent)
            }
            If HasLaunchDownloader = (LabLaunchingDownload.Visibility = Visibility.Collapsed) Then 'IsDownloadStateChanged
                LabLaunchingDownload.Visibility = Visibility.Visible
                LabLaunchingDownloadLeft.Visibility = Visibility.Visible
                AnimList.AddRange({
                    AaOpacity(LabLaunchingDownload, If(HasLaunchDownloader, 1, 0) - LabLaunchingDownload.Opacity, 90),
                    AaOpacity(LabLaunchingDownloadLeft, If(HasLaunchDownloader, 0.5, 0) - LabLaunchingDownloadLeft.Opacity, 90),
                    AaCode(
                    Sub()
                        If Not HasLaunchDownloader Then
                            LabLaunchingDownload.Visibility = Visibility.Collapsed
                            LabLaunchingDownloadLeft.Visibility = Visibility.Collapsed
                        End If
                    End Sub, 110)
                })
            End If
            If (Not IsLaunched) = (LabLaunchingProgress.Visibility = Visibility.Collapsed) Then 'IsProgressStateChanged
                LabLaunchingProgress.Visibility = Visibility.Visible
                LabLaunchingProgressLeft.Visibility = Visibility.Visible
                If IsLaunched Then PanLaunchingHint.Visibility = Visibility.Visible
                AnimList.AddRange({
                    AaOpacity(LabLaunchingProgress, If(Not IsLaunched, 1, 0) - LabLaunchingProgress.Opacity, 90),
                    AaOpacity(LabLaunchingProgressLeft, If(Not IsLaunched, 0.5, 0) - LabLaunchingProgressLeft.Opacity, 90),
                    AaOpacity(PanLaunchingHint, If(IsLaunched, 1, 0) - PanLaunchingHint.Opacity, 90)
                })
            End If
            AniStart(AnimList, "Launching Progress")
        Catch ex As Exception
            Logger.Error(ex, "刷新启动信息失败")
        End Try
    End Sub
    Private ShowProgress As Double = 0
    '尺寸改变动画
    Private IsWidthAnimating As Boolean = False
    Private ActualUsedWidth As Double
    Private Sub PanLaunchingInfo_SizeChangedW(sender As Object, e As SizeChangedEventArgs) Handles PanLaunchingInfo.SizeChanged
        Dim DeltaWidth As Double = e.NewSize.Width - e.PreviousSize.Width
        If e.PreviousSize.Width = 0 OrElse IsWidthAnimating OrElse Math.Abs(DeltaWidth) < 1 OrElse PanLaunchingInfo.ActualWidth = 0 Then Return
        AniStart({
            AaWidth(PanLaunchingInfo, DeltaWidth, 180,, New AniEaseOutFluent),
            AaCode(Sub()
                       IsWidthAnimating = False
                       PanLaunchingInfo.Width = ActualUsedWidth
                   End Sub,, True)
        }, "Launching Info Width")
        IsWidthAnimating = True
        ActualUsedWidth = PanLaunchingInfo.Width
        PanLaunchingInfo.Width = e.PreviousSize.Width
    End Sub
    Private IsHeightAnimating As Boolean = False
    Private ActualUsedHeight As Double
    Private Sub PanLaunchingInfo_SizeChangedH(sender As Object, e As SizeChangedEventArgs) Handles PanLaunchingInfo.SizeChanged
        Dim DeltaHeight As Double = e.NewSize.Height - e.PreviousSize.Height
        If e.PreviousSize.Height = 0 OrElse IsHeightAnimating OrElse Math.Abs(DeltaHeight) < 1 OrElse PanLaunchingInfo.ActualHeight = 0 Then Return
        AniStart({
            AaHeight(PanLaunchingInfo, DeltaHeight, 180,, New AniEaseOutFluent),
            AaCode(Sub()
                       IsHeightAnimating = False
                       PanLaunchingInfo.Height = ActualUsedHeight
                   End Sub,, True)
        }, "Launching Info Height")
        IsHeightAnimating = True
        ActualUsedHeight = PanLaunchingInfo.Height
        PanLaunchingInfo.Height = e.PreviousSize.Height
    End Sub

#Region "主页信息与交互"

    ''' <summary>
    ''' 当前账号对应的皮肤文件地址（用于头像）。
    ''' </summary>
    Public Shared Function GetAccountSkinAddress() As String
        Try
            Dim AccountType As McLoginType = McLoginType.Legacy
            Dim Ref As AccountRef = Nothing
            Try
                '优先按账户池中当前账户的类型取皮肤，避免页面切换时 LoginType 被旧登录页逻辑改写导致头像回退默认
                Ref = AccountPool.GetVersionAccount()
                If Ref IsNot Nothing Then
                    AccountType = Ref.Type
                Else
                    AccountType = Settings.Get(Of McLoginType)("LoginType")
                End If
            Catch ex As Exception
                Logger.Warn(ex, "读取账户类型失败")
            End Try

            '所选账户已经不是当前登录着的账户时，先用它自己存档里的头像，
            '否则会显示上一个账户的皮肤，看起来就是「一选中头像就变了」
            If Ref IsNot Nothing AndAlso Not String.Equals(Ref.Name.Trim(), GetSessionName(AccountType), StringComparison.OrdinalIgnoreCase) Then
                Dim AccountSkin As String = AccountSkinStore.AccountSkinGetSkin(AccountType, Ref.Name)
                If Not String.IsNullOrWhiteSpace(AccountSkin) AndAlso IO.File.Exists(AccountSkin) Then Return AccountSkin
            End If
            Dim Loader As LoaderTask(Of (String, String), String) = GetSkinLoader(AccountType)
            If Loader IsNot Nothing Then
                If Loader.State <> LoadState.Loading AndAlso Loader.State <> LoadState.Finished Then Loader.Start()
                If Not String.IsNullOrWhiteSpace(Loader.Output) Then Return Loader.Output
            End If
            If SkinLegacy IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(SkinLegacy.Output) Then Return SkinLegacy.Output
            '皮肤还在重新加载时，先用这个账户存档里的头像顶着，别闪成默认皮肤
            If Ref IsNot Nothing Then
                Dim CachedSkin As String = AccountSkinStore.AccountSkinGetSkin(AccountType, Ref.Name)
                If Not String.IsNullOrWhiteSpace(CachedSkin) AndAlso IO.File.Exists(CachedSkin) Then Return CachedSkin
            End If
        Catch ex As Exception
            Logger.Warn(ex, "获取当前皮肤地址失败")
        End Try
        Return PathImage & "Skins/Steve.png"
    End Function

    ''' <summary>
    ''' 全局账户（默认账户）自己的头像文件。
    ''' 左下角导航栏头像只认全局账户，不能跟着当前版本选中的账户变化。
    ''' </summary>
    Public Shared Function GetDefaultAccountSkin() As String
        Try
            Dim Ref As AccountRef = AccountPool.GetDefaultAccount()
            If Ref Is Nothing Then Return ""
            Return GetPoolAccountSkin(Ref.Type, Ref.Name)
        Catch ex As Exception
            Logger.Warn(ex, "读取全局账户头像失败")
        End Try
        Return ""
    End Function

    ''' <summary>按账户类型取对应的皮肤加载器。</summary>
    Public Shared Function GetSkinLoader(Type As McLoginType) As LoaderTask(Of (String, String), String)
        Select Case Type
            Case McLoginType.Ms
                Return SkinMs
            Case McLoginType.Nide
                Return SkinNide
            Case McLoginType.Auth
                Return SkinAuth
            Case Else
                Return SkinLegacy
        End Select
    End Function

    ''' <summary>强制重新加载某个类型的皮肤（切换账号后用）。</summary>
    Public Shared Sub RestartSkinLoader(Type As McLoginType)
        Try
            Dim Loader As LoaderTask(Of (String, String), String) = GetSkinLoader(Type)
            If Loader IsNot Nothing Then Loader.Start(IsForceRestart:=True)
        Catch ex As Exception
            Logger.Warn(ex, "刷新账户皮肤失败")
        End Try
    End Sub

    ''' <summary>
    ''' 时间差转换为「X 前」。
    ''' </summary>
    Private Function FormatTimeAgo(T As Date) As String
        Try
            Return StringUtils.FormatTimeSpan(T - Date.Now, False)
        Catch ex As Exception
            Return T.ToString("yyyy/MM/dd")
        End Try
    End Function

    ''' <summary>
    ''' 上次游玩时间：以该实例 logs\latest.log 的修改时间为准。
    ''' </summary>
    Private Function GetLastPlayTime(Instance As McInstance) As Date?
        Try
            Dim LogPath As String = Instance.PathIndie & "logs\latest.log"
            If IO.File.Exists(LogPath) Then Return IO.File.GetLastWriteTime(LogPath)
            If IO.Directory.Exists(Instance.PathIndie) Then Return IO.Directory.GetLastWriteTime(Instance.PathIndie)
        Catch ex As Exception
            Logger.Warn(ex, "读取上次游玩时间失败")
        End Try
        Return Nothing
    End Function

    ''' <summary>
    ''' 刷新主页：状态条、当前实例、账户头像、运行环境、存档数量。
    ''' </summary>
    Public Sub RefreshHomeInfo()
        '核心信息（账户、问候语、实例名与图标）同步刷新：全是轻量操作，切换实例后立刻可见；
        '重活（游玩日历重建、最近游玩列表、新闻、环境信息）延后到 Background 优先级，
        '避免卡住页面切换动画——这正是「换实例后主页内容切换慢」的主要来源。
        RefreshHomeInfoCore()
        RefreshHomeInfoExtra()
    End Sub

    ''' <summary>主页核心信息：账户区 + 实例区。两块各自带「没变就跳过」的判断。</summary>
    Public Sub RefreshHomeInfoCore()
        If LabChipInstance Is Nothing Then Return
        EnsureSkinHook()
        RefreshHomeAccountArea()
        RefreshHomeInstanceArea()
    End Sub

    ''' <summary>
    ''' 主页账户区：账户名与类型、头像、账户下拉。
    ''' 重建下拉会把每一行都解一次头像，所以只在账户真的变化后重做。
    ''' </summary>
    Public Sub RefreshHomeAccountArea()
        If LabChipInstance Is Nothing Then Return
        Try
            '账户：优先显示当前版本在账户池中选定的账户
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref IsNot Nothing Then
                LabAccountName.Text = Ref.Name
                LabAccountType.Text = AccountPool.TypeDisplay(Ref.Type)
            Else
                Dim LoginType As McLoginType = McLoginType.Legacy
                Try
                    LoginType = Settings.Get(Of McLoginType)("LoginType")
                Catch ex As Exception
                    Logger.Warn(ex, "读取登录方式失败")
                End Try
                Select Case LoginType
                    Case McLoginType.Ms
                        Dim MsName As String = Settings.Get(Of String)("CacheMsV2Name")
                        LabAccountName.Text = If(String.IsNullOrWhiteSpace(MsName), "未登录", MsName)
                        LabAccountType.Text = "正版"
                    Case McLoginType.Nide
                        Dim NideName As String = Settings.Get(Of String)("CacheNideName")
                        LabAccountName.Text = If(String.IsNullOrWhiteSpace(NideName), "未登录", NideName)
                        LabAccountType.Text = "统一通行证"
                    Case McLoginType.Auth
                        Dim AuthName As String = Settings.Get(Of String)("CacheAuthName")
                        LabAccountName.Text = If(String.IsNullOrWhiteSpace(AuthName), "未登录", AuthName)
                        LabAccountType.Text = "第三方登录"
                    Case Else
                        Dim LegacyName As String = ""
                        If ComboName IsNot Nothing Then LegacyName = If(ComboName.Text, "").Trim
                        If Not HasAnyAccount() Then
                            '一个账户都没有（新用户第一次用就是这个状态）：引导注册，
                            '不能显示「离线账户」——那会让人以为启动器已经自动建好账号了
                            LabAccountName.Text = "点击注册账号"
                            LabAccountType.Text = "还没有账户"
                        ElseIf String.IsNullOrWhiteSpace(LegacyName) Then
                            LabAccountName.Text = "选择账户"
                            LabAccountType.Text = "离线"
                        Else
                            LabAccountName.Text = LegacyName
                            LabAccountType.Text = "离线"
                        End If
                End Select
            End If
            If SkinHeadAccount IsNot Nothing Then SkinHeadAccount.SetSkin(GetAccountSkinAddress())
            RefreshSkinCapeButtons()
            RefreshLaunchAccountAvailability()
            '主页信息可能由后台头像补齐触发；菜单展开期间保持现有行不动。
            '先刷账户菜单（里面会确保全局账户已初始化），再刷导航栏头像，避免首次把全局账户头像刷成空。
            If PanAccountMenu Is Nothing OrElse PanAccountMenu.Visibility <> Visibility.Visible Then
                RefreshAccountMenu()
            End If
            FrmMain?.RefreshAccountAvatar()

            '问候语（每次启动随机一句；同一账号/实例下保持不变，切账号或换版本才重新抽）
            Try
                RefreshGreeting()
            Catch ex As Exception
                Logger.Warn(ex, "刷新问候语失败")
            End Try
        Catch ex As Exception
            Logger.Error(ex, "刷新主页账户信息失败")
        End Try
    End Sub

    ''' <summary>拖放只注册一次：Loaded 会随页面切换反复触发。</summary>
    Private _DropRegistered As Boolean = False

    ''' <summary>
    ''' 往主页拖文件夹或压缩包：识别类型 → 让用户确认 → 放进当前版本的对应目录。
    ''' </summary>
    Private Sub RegisterDropTarget()
        If _DropRegistered Then Return
        _DropRegistered = True
        Try
            Me.AllowDrop = True
            AddHandler Me.DragEnter, AddressOf PageLaunchLeft_DragOver
            AddHandler Me.DragOver, AddressOf PageLaunchLeft_DragOver
            AddHandler Me.Drop, AddressOf PageLaunchLeft_Drop
        Catch ex As Exception
            Logger.Warn(ex, "注册主页拖放失败")
        End Try
    End Sub

    Private Sub PageLaunchLeft_DragOver(sender As Object, e As DragEventArgs)
        Try
            Dim Files As String() = Nothing
            If e.Data IsNot Nothing AndAlso e.Data.GetDataPresent(DataFormats.FileDrop) Then
                Files = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
            End If
            '单个整合包文件可以直接导入，不需要先选版本；其余内容仍然要有当前版本才能放
            Dim ModpackDrop As Boolean = Files IsNot Nothing AndAlso Files.Length = 1 AndAlso LooksLikeModpackDrop(Files(0))
            Dim CanDrop As Boolean = (McInstanceSelected IsNot Nothing OrElse ModpackDrop) AndAlso Files IsNot Nothing
            e.Effects = If(CanDrop, DragDropEffects.Copy, DragDropEffects.None)
            e.Handled = True
        Catch ex As Exception
            e.Effects = DragDropEffects.None
        End Try
    End Sub

    Private Function LooksLikeModpackDrop(Path As String) As Boolean
        Try
            If String.IsNullOrWhiteSpace(Path) Then Return False
            If DirectoryUtils.Exists(Path) Then Return ModDropImport.IsModpackFile(Path)
            Dim Ext As String = PathUtils.GetExtension(Path)
            Return Ext = "mrpack" OrElse Ext = "zip" OrElse Ext = "rar"
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Sub PageLaunchLeft_Drop(sender As Object, e As DragEventArgs)
        Try
            e.Handled = True
            If e.Data Is Nothing OrElse Not e.Data.GetDataPresent(DataFormats.FileDrop) Then Return
            Dim Files As String() = CType(e.Data.GetData(DataFormats.FileDrop), String())
            If Files Is Nothing OrElse Files.Length = 0 Then Return
            '单个整合包直接走「导入整合包」流程，不再要求先选版本
            If Files.Length = 1 AndAlso ModDropImport.IsModpackFile(Files(0)) Then
                InstallDroppedModpack(Files(0))
                Return
            End If
            If McInstanceSelected Is Nothing Then
                Hint("请先在「启动」页选择要导入到哪个版本", HintType.Red)
                Return
            End If
            HandleDropImport(Files)
        Catch ex As Exception
            Logger.Error(ex, "处理拖入内容失败")
            Hint("导入失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    ''' <summary>主页拖入整合包：直接交给现有的整合包安装流程，并切到任务管理页显示进度。</summary>
    Private Sub InstallDroppedModpack(File As String)
        Try
            Logger.Info($"主页拖入整合包：{File}")
            RunInNewThread(
            Sub()
                Try
                    ModpackInstall(File)
                    RunInUi(Sub()
                                If FrmMain IsNot Nothing Then FrmMain.PageChange(FormMain.PageType.TaskManager)
                            End Sub)
                Catch ex As Exception
                    ex.ThrowIfCanceled()
                    Logger.Error(ex, "主页拖入整合包安装失败", LogBehavior.Alert)
                End Try
            End Sub, "主页拖入整合包")
        Catch ex As Exception
            Logger.Error(ex, "启动整合包导入失败")
            Hint("导入失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    ''' <summary>正在导入时不要再接新的拖入：两个任务并发往同一目录写会互相踩。</summary>
    Private _DropImporting As Boolean = False

    ''' <summary>
    ''' 批量导入：先展开每一项（装着存档、资源包、光影的混合文件夹会被拆开），
    ''' 认得出来的直接导，认不出来的逐个问，最后给一份汇总。
    ''' <para/>复制、解压、打包这些重活全部放到后台线程，界面只负责弹窗和进度。
    ''' </summary>
    Private Sub HandleDropImport(Paths As String())
        If _DropImporting Then
            Hint("上一次导入还没结束，请稍候", HintType.Blue)
            Return
        End If
        _DropImporting = True
        Try
            Dim Task As New LoaderTask(Of Integer, List(Of ModDropImport.DropOutcome))(
                "导入拖入内容", Sub(T) RunImportTask(T, Paths))
            Dim Loader As New LoaderCombo(Of Integer)("导入内容", {Task}) With {
                .OnStateChanged =
                Sub(L)
                    Try
                        Select Case L.State
                            Case LoadState.Finished
                                _DropImporting = False
                                Dim Outcomes As List(Of ModDropImport.DropOutcome) = Task.Output
                                RunInUi(Sub() FinishImport(Outcomes))
                            Case LoadState.Failed
                                _DropImporting = False
                                Dim Message As String = If(L.Error Is Nothing, "未知错误", L.Error.Message)
                                RunInUi(Sub() Hint("导入失败：" & Message, HintType.Red))
                            Case LoadState.Canceled
                                _DropImporting = False
                        End Select
                    Catch ex As Exception
                        _DropImporting = False
                        Logger.Warn(ex, "处理导入任务状态失败")
                    End Try
                End Sub}
            LoaderTaskbarAdd(Loader)
            Loader.Start(1)
        Catch ex As Exception
            _DropImporting = False
            Logger.Error(ex, "启动导入任务失败")
            Hint("导入失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    ''' <summary>后台执行的导入流程。进度按「已处理项数 / 总项数」推进。</summary>
    Private Sub RunImportTask(Task As LoaderTask(Of Integer, List(Of ModDropImport.DropOutcome)), Paths As String())
        Dim Outcomes As New List(Of ModDropImport.DropOutcome)
        Try
            Task.Progress = 0.02
            Dim Truncated As Boolean = False
            Dim Candidates As List(Of ModDropImport.DropCandidate) = ModDropImport.CollectCandidates(Paths, Truncated)
            If Candidates.Count = 0 Then
                Task.Output = Outcomes
                RunInUi(Sub() Hint("没有从拖入的内容里认出可以导入的东西", HintType.Red))
                Return
            End If

            '一次要导进几十项时先确认：拖错一个游戏根目录就会往版本里灌一堆东西
            If Candidates.Count >= 20 Then
                Dim Go As Boolean = False
                Dim Total As Integer = Candidates.Count
                RunInUiWait(Sub()
                                Go = (MyMsgBox($"这次要导入 {Total} 项，确定继续吗？",
                                               "确认批量导入", "导入", "取消", IsWarn:=True) = 1)
                            End Sub)
                If Not Go Then
                    Task.Output = Outcomes
                    Return
                End If
            End If
            If Truncated Then
                RunInUi(Sub() Hint($"内容太多，只处理前 {ModDropImport.MaxCandidatesText} 项", HintType.Blue))
            End If

            Dim AskedUnknown As Integer = 0
            For I As Integer = 0 To Candidates.Count - 1
                If Task.IsCanceled Then Exit For
                Dim Item As ModDropImport.DropCandidate = Candidates(I)
                Dim Kind As ModDropImport.DropKind = Item.Kind

                If Kind = ModDropImport.DropKind.Modpack Then
                    '整合包要装到 versions，跟这里的导入不是一回事
                    Outcomes.Add(New ModDropImport.DropOutcome With {
                        .SourcePath = Item.Path, .Kind = Kind, .Ok = False,
                        .ErrorMessage = "整合包请到「下载」页安装"})
                    Task.Progress = (I + 1) / Candidates.Count
                    Continue For
                End If

                If Kind = ModDropImport.DropKind.Unknown Then
                    '只问前几个：拖进一堆杂项时不该连着弹十几次
                    If AskedUnknown >= 3 Then
                        Outcomes.Add(New ModDropImport.DropOutcome With {
                            .SourcePath = Item.Path, .Kind = Kind, .Ok = False,
                            .ErrorMessage = "无法识别，已跳过"})
                        Task.Progress = (I + 1) / Candidates.Count
                        Continue For
                    End If
                    AskedUnknown += 1
                    Dim Path As String = Item.Path
                    Dim Detected As ModDropImport.DropKind = Kind
                    Dim Chosen As ModDropImport.DropKind = ModDropImport.DropKind.Unknown
                    RunInUiWait(Sub() Chosen = AskDropKind(Path, Detected))
                    If Chosen = ModDropImport.DropKind.Unknown Then
                        Outcomes.Add(New ModDropImport.DropOutcome With {
                            .SourcePath = Item.Path, .Kind = Kind, .Ok = False,
                            .ErrorMessage = "已跳过"})
                        Task.Progress = (I + 1) / Candidates.Count
                        Continue For
                    End If
                    Kind = Chosen
                End If

                Dim Outcome As New ModDropImport.DropOutcome With {.SourcePath = Item.Path, .Kind = Kind}
                Try
                    '名字带上正在处理的那一项：任务卡片上能看出卡在哪个文件
                    Dim ItemName As String = IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Item.Path))
                    Task.Name = $"导入{ModDropImport.KindName(Kind)}：{ItemName}（{I + 1}/{Candidates.Count}）"
                    '解压这类慢操作会上报细分进度，折算到「当前这一项」的区间里
                    Dim Index As Integer = I
                    Dim Total As Integer = Candidates.Count
                    Dim SubProgress As Action(Of Double) =
                        Sub(P As Double)
                            Try
                                Task.Progress = (Index + Math.Max(0, Math.Min(1, P))) / Total
                            Catch ex As Exception
                            End Try
                        End Sub
                    Outcome.TargetPath = ModDropImport.Import(Item.Path, Kind, McInstanceSelected, SubProgress)
                    Outcome.Ok = True
                Catch ex As Exception
                    '单项失败不能连累其他项：记下来继续
                    Outcome.ErrorMessage = ex.Message
                    Logger.Warn(ex, "导入失败：" & Item.Path)
                End Try
                Outcomes.Add(Outcome)
                Task.Progress = (I + 1) / Candidates.Count
            Next

            Task.Output = Outcomes
        Catch ex As Exception
            Logger.Error(ex, "导入过程出错")
            Task.Output = Outcomes
        End Try
    End Sub

    ''' <summary>导入结束后的收尾（在 UI 线程）：刷新存档列表并弹汇总。</summary>
    Private Sub FinishImport(Outcomes As List(Of ModDropImport.DropOutcome))
        Try
            If Outcomes Is Nothing Then Outcomes = New List(Of ModDropImport.DropOutcome)
            '导的是存档：主页那张存档卡片要跟着刷新
            If Outcomes.Any(Function(O) O.Ok AndAlso O.Kind = ModDropImport.DropKind.Map) Then
                RefreshSaves(False, Nothing, True)
            End If
            'List 的 Count 是属性，和 LINQ 的 Count() 撞名，这里用 Where(...).Count() 取数量
            Dim ModpackCount As Integer = Outcomes.Where(Function(O) Not O.Ok AndAlso
                                                              O.Kind = ModDropImport.DropKind.Modpack).Count()
            Dim Skipped As Integer = Outcomes.Where(Function(O) Not O.Ok AndAlso
                                                         O.Kind <> ModDropImport.DropKind.Modpack).Count()
            ShowImportSummary(Outcomes, Skipped, ModpackCount)
        Catch ex As Exception
            Logger.Warn(ex, "导入收尾失败")
        End Try
    End Sub

    ''' <summary>
    ''' 导入结果的汇总通知。
    ''' <para/>单项：确定 / 撤回导入 / 打开文件夹 / 删除原文件——四个键各管一件事，
    ''' 删原文件是独立按键，不再等弹窗关掉之后再追问一次。
    ''' 多项：确定 / 撤回全部 / 打开目录；原文件不批量删（拖错一个目录就会连锅端）。
    ''' </summary>
    Private Sub ShowImportSummary(Outcomes As List(Of ModDropImport.DropOutcome), Skipped As Integer, ModpackCount As Integer)
        Try
            If Outcomes.Count = 0 Then
                Dim Only As String = "没有导入任何内容。"
                If Skipped > 0 Then Only &= "跳过 " & Skipped & " 项（无法识别）。"
                If ModpackCount > 0 Then Only &= vbCrLf & "整合包请到「下载」页安装。"
                Hint(Only, HintType.Blue)
                Return
            End If

            Dim OkItems As List(Of ModDropImport.DropOutcome) = Outcomes.Where(Function(O) O.Ok).ToList()
            Dim FailItems As List(Of ModDropImport.DropOutcome) = Outcomes.Where(Function(O) Not O.Ok).ToList()
            Dim VersionName As String = If(McInstanceSelected Is Nothing, "", McInstanceSelected.Name)

            '单项成功
            If Outcomes.Count = 1 AndAlso OkItems.Count = 1 Then
                Dim Single_ As ModDropImport.DropOutcome = OkItems(0)
                Dim ItemName As String = IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Single_.SourcePath))
                Dim Caption As String = $"已将「{ItemName}」作为{ModDropImport.KindName(Single_.Kind)}导入到 {VersionName}。" &
                                        vbCrLf & vbCrLf & "位置：" & Single_.TargetPath
                '原文件还在才给「删除原文件」这个键，否则第四个键是空的，弹窗只显示三个
                Dim CanDelete As Boolean = SourceStillExists(Single_.SourcePath)
                Dim Choice As Integer
                If CanDelete Then
                    Choice = MyMsgBox(Caption, "导入完成", "确定", "撤回导入", "打开文件夹", HighLight:=False,
                                      Button4:="删除原文件")
                Else
                    Choice = MyMsgBox(Caption, "导入完成", "确定", "撤回导入", "打开文件夹", HighLight:=False)
                End If
                Select Case Choice
                    Case 2
                        UndoImports(New List(Of ModDropImport.DropOutcome) From {Single_})
                    Case 3
                        OpenImportedTarget(Single_.TargetPath)
                    Case 4
                        DeleteDropSource(Single_.SourcePath)
                End Select
                Return
            End If

            '多项：汇总列表
            Dim Text As New StringBuilder()
            Text.AppendLine($"成功导入 {OkItems.Count} 项到 {VersionName}。")
            If FailItems.Count > 0 Then Text.AppendLine($"失败 {FailItems.Count} 项。")
            If Skipped > 0 Then Text.AppendLine($"跳过 {Skipped} 项（无法识别）。")
            If ModpackCount > 0 Then Text.AppendLine($"整合包 {ModpackCount} 个未导入，请到「下载」页安装。")
            Text.AppendLine()

            Dim Shown As Integer = 0
            For Each O As ModDropImport.DropOutcome In Outcomes
                If Shown >= 12 Then
                    Text.AppendLine($"…… 另有 {Outcomes.Count - Shown} 项")
                    Exit For
                End If
                Dim Name As String = IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(
                    If(O.Ok, O.TargetPath, O.SourcePath)))
                If O.Ok Then
                    Text.AppendLine($"· {ModDropImport.KindName(O.Kind)}：{Name}")
                Else
                    Text.AppendLine($"· {Name}：{O.ErrorMessage}")
                End If
                Shown += 1
            Next

            Dim Result As Integer = MyMsgBox(Text.ToString(), "导入完成", "确定", "撤回全部", "打开目录", HighLight:=False)
            Select Case Result
                Case 2
                    UndoImports(OkItems)
                Case 3
                    If McInstanceSelected IsNot Nothing Then OpenImportedTarget(McInstanceSelected.PathIndie)
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "显示导入汇总失败")
        End Try
    End Sub

    ''' <summary>原文件/原文件夹是否还在：还在才把「删除原文件」这个键摆出来。</summary>
    Private Function SourceStillExists(Source As String) As Boolean
        Try
            If String.IsNullOrWhiteSpace(Source) Then Return False
            Return DirectoryUtils.Exists(Source) OrElse FileUtils.Exists(Source)
        Catch ex As Exception
            Logger.Warn(ex, "检查导入源文件是否存在失败")
            Return False
        End Try
    End Function

    ''' <summary>打开导入落地的位置：目标是文件夹就开它，是文件就开它所在的目录。</summary>
    Private Sub OpenImportedTarget(Target As String)
        Try
            If DirectoryUtils.Exists(Target) Then
                OpenExplorer(PathUtils.RemoveSlashSuffix(Target))
            ElseIf FileUtils.Exists(Target) Then
                OpenExplorer(IO.Path.GetDirectoryName(Target))
            End If
        Catch ex As Exception
            Logger.Warn(ex, "打开导入位置失败")
        End Try
    End Sub

    ''' <summary>
    ''' 撤回：把刚导进去的那几份删掉，原文件不动。
    ''' <para/>删除会进回收站，几十项时逐个走一遍很慢，所以放后台并带进度。
    ''' </summary>
    Private Sub UndoImports(Items As List(Of ModDropImport.DropOutcome))
        Try
            If Items Is Nothing OrElse Items.Count = 0 Then Return
            If _DropImporting Then
                Hint("上一次操作还没结束，请稍候", HintType.Blue)
                Return
            End If
            _DropImporting = True
            Dim HasMap As Boolean = Items.Any(Function(O) O.Kind = ModDropImport.DropKind.Map)
            Dim Task As New LoaderTask(Of Integer, Integer)("撤回导入", Sub(T) RunUndoTask(T, Items))
            Dim Loader As New LoaderCombo(Of Integer)("撤回导入", {Task}) With {
                .OnStateChanged =
                Sub(L)
                    Try
                        Select Case L.State
                            Case LoadState.Finished
                                _DropImporting = False
                                Dim Count As Integer = Task.Output
                                If HasMap Then RefreshSaves(False, Nothing, True)
                                RunInUi(Sub() Hint($"已撤回 {Count} 项导入", HintType.Green))
                            Case LoadState.Failed
                                _DropImporting = False
                                Dim Message As String = If(L.Error Is Nothing, "未知错误", L.Error.Message)
                                RunInUi(Sub() Hint("撤回失败：" & Message, HintType.Red))
                            Case LoadState.Canceled
                                _DropImporting = False
                        End Select
                    Catch ex As Exception
                        _DropImporting = False
                        Logger.Warn(ex, "处理撤回任务状态失败")
                    End Try
                End Sub}
            LoaderTaskbarAdd(Loader)
            Loader.Start(1)
        Catch ex As Exception
            _DropImporting = False
            Logger.Error(ex, "撤回导入失败")
            Hint("撤回失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    ''' <summary>后台执行的撤回：逐个删掉导入的目标，删不掉的只记日志不中断。</summary>
    Private Sub RunUndoTask(Task As LoaderTask(Of Integer, Integer), Items As List(Of ModDropImport.DropOutcome))
        Dim Count As Integer = 0
        Try
            Task.Progress = 0.02
            For I As Integer = 0 To Items.Count - 1
                If Task.IsCanceled Then Exit For
                Dim O As ModDropImport.DropOutcome = Items(I)
                Try
                    If DirectoryUtils.Exists(O.TargetPath) Then
                        DirectoryUtils.Delete(O.TargetPath, True)
                        Count += 1
                    ElseIf FileUtils.Exists(O.TargetPath) Then
                        FileUtils.Delete(O.TargetPath, True)
                        Count += 1
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "撤回单项失败：" & O.TargetPath)
                End Try
                Task.Progress = (I + 1) / Items.Count
            Next
            Task.Output = Count
        Catch ex As Exception
            Logger.Error(ex, "撤回过程出错")
            Task.Output = Count
        End Try
    End Sub

    ''' <summary>
    ''' 删除用户拖进来的原文件/原文件夹。不可逆。
    ''' <para/>从「导入完成」里点「删除原文件」进来时不二次确认——那一下已经是明确的删除意图，
    ''' 再弹一次只会变成连续两个弹窗。其它入口传 NeedConfirm:=True 才问。
    ''' </summary>
    Private Sub DeleteDropSource(Source As String, Optional NeedConfirm As Boolean = False)
        Try
            If NeedConfirm Then
                Dim ItemName As String = IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Source))
                If MyMsgBox($"确定要删除原文件「{ItemName}」吗？" & vbCrLf & "删除后无法恢复。",
                            "删除原文件", "删除", "取消", IsWarn:=True) <> 1 Then Return
            End If
            '删一个大文件夹可能要好几秒，同样放后台，别把界面冻住
            RunInNewThread(
            Sub()
                Try
                    If DirectoryUtils.Exists(Source) Then
                        DirectoryUtils.Delete(Source, True)
                    ElseIf FileUtils.Exists(Source) Then
                        FileUtils.Delete(Source, True)
                    End If
                    RunInUi(Sub() Hint("已删除原文件", HintType.Green))
                Catch ex As Exception
                    Logger.Error(ex, "删除原文件失败")
                    RunInUi(Sub() Hint("删除失败：" & ex.Message, HintType.Red))
                End Try
            End Sub, "Delete Drop Source")
        Catch ex As Exception
            Logger.Error(ex, "删除原文件失败")
            Hint("删除失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    ''' <summary>弹出类型选择；返回 Unknown 表示用户取消。</summary>
    Private Function AskDropKind(Path As String, Detected As ModDropImport.DropKind) As ModDropImport.DropKind
        Try
            Dim DefaultIndex As Integer = KindToChoiceIndex(Detected)
            Dim Controls As New List(Of IMyRadio)
            For I As Integer = 0 To ModDropImport.DropChoices.Length - 1
                Controls.Add(New MyRadioBox With {
                    .Text = ModDropImport.DropChoices(I),
                    .Checked = (I = DefaultIndex)
                })
            Next
            Dim Title As String = "导入 " & IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Path))
            Dim Result As Integer? = MyMsgBoxSelect(Controls, Title, "导入", "取消")
            If Result Is Nothing Then Return ModDropImport.DropKind.Unknown
            Return ChoiceIndexToKind(CInt(Result))
        Catch ex As Exception
            Logger.Warn(ex, "询问导入类型失败")
            Return ModDropImport.DropKind.Unknown
        End Try
    End Function

    Private Function KindToChoiceIndex(Kind As ModDropImport.DropKind) As Integer
        Select Case Kind
            Case ModDropImport.DropKind.Map : Return 0
            Case ModDropImport.DropKind.ResourcePack : Return 1
            Case ModDropImport.DropKind.ShaderPack : Return 2
            Case ModDropImport.DropKind.ModFile : Return 3
            Case Else : Return 0
        End Select
    End Function

    Private Function ChoiceIndexToKind(Index As Integer) As ModDropImport.DropKind
        Select Case Index
            Case 0 : Return ModDropImport.DropKind.Map
            Case 1 : Return ModDropImport.DropKind.ResourcePack
            Case 2 : Return ModDropImport.DropKind.ShaderPack
            Case 3 : Return ModDropImport.DropKind.ModFile
            Case Else : Return ModDropImport.DropKind.Unknown
        End Select
    End Function

    ''' <summary>
    ''' 账户卡片上的皮肤管理入口，按 设置 → 通用 → 启动器 → 皮肤管理入口 显示：
    ''' <para/>0 = 不显示；1 = 独立按键（账户胶囊右侧那颗皮肤按钮）；2 = 头像（隐藏按键，点头像打开）。
    ''' <para/>能不能改由浮层自己按账户类型判断：微软正版给完整界面，
    ''' 离线与第三方登录只给角色预览（它们的皮肤与披风归各自服务器管）。
    ''' </summary>
    Public Shared Sub ApplySkinEntryMode()
        Try
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.RefreshSkinCapeButtons()
        Catch ex As Exception
            Logger.Warn(ex, "应用皮肤入口设置失败")
        End Try
    End Sub

    ''' <summary>皮肤管理入口当前的展示模式：0 不显示 / 1 独立按键 / 2 头像。读不到按独立按键处理。</summary>
    Private Shared Function SkinEntryMode() As Integer
        Try
            Return Math.Max(0, Math.Min(2, Settings.Get(Of Integer)("UiSkinEntry")))
        Catch ex As Exception
            Return 1
        End Try
    End Function

    ''' <summary>当前生效账户属于哪个类型组：Ms / Legacy（离线）/ Third（第三方登录）。</summary>
    Private Shared Function CurrentAccountGroup() As String
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            Dim Type As McLoginType = If(Ref IsNot Nothing, Ref.Type, Settings.Get(Of McLoginType)("LoginType"))
            Select Case Type
                Case McLoginType.Ms : Return "Ms"
                Case McLoginType.Legacy : Return "Legacy"
                Case McLoginType.Nide, McLoginType.Auth : Return "Third"
            End Select
        Catch ex As Exception
        End Try
        Return "Legacy"
    End Function

    ''' <summary>独立按键是否允许在当前账户类型上显示（设置 → 通用 → 独立按键显示的账户）。</summary>
    Private Shared Function SkinEntryAllowedForGroup(Group As String) As Boolean
        Try
            Select Case Group
                Case "Ms" : Return Settings.Get(Of Boolean)("UiSkinEntryMs")
                Case "Third" : Return Settings.Get(Of Boolean)("UiSkinEntryThird")
                Case Else : Return Settings.Get(Of Boolean)("UiSkinEntryLegacy")
            End Select
        Catch ex As Exception
            Return True
        End Try
    End Function

    Private Sub RefreshSkinCapeButtons()
        Try
            If BtnSkinEdit Is Nothing Then Return
            Dim Mode As Integer = SkinEntryMode()
            '一个账户都没有的时候不摆这个入口：没有角色可管，按钮只会点出一片空
            Dim HasAccount As Boolean = HasCurrentAccount()
            '模式 1 = 独立按键；模式 2 = 头像（隐藏按键，点头像本身打开）；模式 0 = 都没有。
            '独立按键还受「显示的账户类型」多选限制：当前账户类型没勾选就不显示。
            Dim Allowed As Boolean = SkinEntryAllowedForGroup(CurrentAccountGroup())
            Dim Target As Visibility = If(Mode = 1 AndAlso HasAccount AndAlso Allowed, Visibility.Visible, Visibility.Collapsed)
            If BtnSkinEdit.Visibility <> Target Then BtnSkinEdit.Visibility = Target
        Catch ex As Exception
            Logger.Warn(ex, "刷新皮肤入口失败")
        End Try
    End Sub

    ''' <summary>当前是不是真的有一个生效的账户（账户池里有，或者某种登录方式下已经登录）。</summary>
    Private Function HasCurrentAccount() As Boolean
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(Ref.Name) Then Return True
        Catch ex As Exception
        End Try
        Try
            Select Case Settings.Get(Of McLoginType)("LoginType")
                Case McLoginType.Ms
                    Return Not String.IsNullOrWhiteSpace(Settings.Get(Of String)("CacheMsV2Name"))
                Case McLoginType.Nide
                    Return Not String.IsNullOrWhiteSpace(Settings.Get(Of String)("CacheNideName"))
                Case McLoginType.Auth
                    Return Not String.IsNullOrWhiteSpace(Settings.Get(Of String)("CacheAuthName"))
                Case Else
                    Return HasAnyAccount()
            End Select
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>当前生效的账户是不是微软正版。</summary>
    Private Function IsMsAccountCurrent() As Boolean
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref IsNot Nothing Then Return Ref.Type = McLoginType.Ms
            Return Settings.Get(Of McLoginType)("LoginType") = McLoginType.Ms
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 皮肤管理入口 = 头像：点头像本身打开皮肤与披风管理，胶囊其余区域保持原有的下拉行为。
    ''' 只在模式 2 且当前有账户时拦截；MouseLeftButtonDown 抢在胶囊 Button 的 Click 之前，
    ''' 把事件标记为已处理，胶囊不会再收到这次点击。
    ''' </summary>
    Private Sub SkinHeadAccount_Click(sender As Object, e As MouseButtonEventArgs) Handles SkinHeadAccount.MouseLeftButtonDown
        Try
            If SkinEntryMode() <> 2 OrElse Not HasCurrentAccount() Then Return
            e.Handled = True
            OpenSkinCapeDialog(SkinHeadAccount)
        Catch ex As Exception
            Logger.Warn(ex, "从头像打开皮肤管理失败")
        End Try
    End Sub

    '更换皮肤与披风：从这颗按钮原地长出浮层
    Private Sub BtnSkinEdit_Click(sender As Object, e As EventArgs) Handles BtnSkinEdit.Click
        OpenSkinCapeDialog(BtnSkinEdit)
    End Sub

    ''' <summary>皮肤披风浮层只建一次，之后复用同一个实例（3D 场景与两页内容重建一次就够）。</summary>
    Private _SkinCapeDialog As MySkinCapeDialog

    Private Sub OpenSkinCapeDialog(Anchor As FrameworkElement)
        Try
            If FrmMain Is Nothing Then Return
            If FrmMain.IsOverlayOpen Then FrmMain.ClearOverlay()
            If _SkinCapeDialog Is Nothing Then _SkinCapeDialog = New MySkinCapeDialog
            _SkinCapeDialog.Open(Anchor, GetAccountSkinAddress(), IsMsAccountCurrent())
        Catch ex As Exception
            Logger.Error(ex, "打开皮肤披风浮层失败")
        End Try
    End Sub

    Private _HomeInstanceSign As String = Nothing
    ''' <summary>
    ''' 实例区依赖的数据签名：版本路径、显示名、图标，以及自定义图标的修改时间
    ''' （用户换了版本图标但路径没变时也要能刷出来）。
    ''' </summary>
    Private Function HomeInstanceSignature() As String
        If McInstanceSelected Is Nothing Then Return "<none>"
        Dim Logo As String = If(McInstanceSelected.Logo, "")
        Dim LogoTick As Long = 0
        Try
            If Logo <> "" AndAlso Not Logo.StartsWithF("pack://") AndAlso Not Logo.StartsWithF(PathImage) Then
                Dim Fi As New IO.FileInfo(Logo)
                If Fi.Exists Then LogoTick = Fi.LastWriteTimeUtc.Ticks
            End If
        Catch ex As Exception
        End Try
        Return McInstanceSelected.PathVersion & "|" & McInstanceSelected.Name & "|" & Logo & "|" & LogoTick.ToString()
    End Function

    ''' <summary>
    ''' 主页实例区：版本徽标、名称、元信息、上次游玩、Hero 图标。
    ''' 签名没变就直接返回 —— 启动期这个刷新会被触发好几次，而实例其实一直是同一个。
    ''' </summary>
    Public Sub RefreshHomeInstanceArea()
        If LabChipInstance Is Nothing Then Return
        Dim Sign As String = HomeInstanceSignature()
        If Sign = _HomeInstanceSign Then Return
        Try
            '无版本时保留环境行来承载内存标签，但不重复显示“未选择版本”等实例信息。
            Dim HasInstance As Boolean = McInstanceSelected IsNot Nothing
            If PanInstanceEnvRow IsNot Nothing Then PanInstanceEnvRow.Visibility = Visibility.Visible
            If LabInstanceEnvTitle IsNot Nothing Then LabInstanceEnvTitle.Visibility = If(HasInstance, Visibility.Visible, Visibility.Collapsed)
            If PanChipInstance IsNot Nothing Then PanChipInstance.Visibility = If(HasInstance, Visibility.Visible, Visibility.Collapsed)
            If PanChipVersion IsNot Nothing Then PanChipVersion.Visibility = If(HasInstance, Visibility.Visible, Visibility.Collapsed)
            If PanChipJava IsNot Nothing Then PanChipJava.Visibility = If(HasInstance, Visibility.Visible, Visibility.Collapsed)
            If PanChipRam IsNot Nothing Then PanChipRam.Visibility = Visibility.Visible
            If PanPlayNote IsNot Nothing Then PanPlayNote.Visibility = If(HasInstance, Visibility.Visible, Visibility.Collapsed)
            '无版本时把标题行上移，但把省下的间距补到行尾，保证启动按钮和整个模块高度都不跳动。
            If PanInstanceIdentity IsNot Nothing Then
                PanInstanceIdentity.Margin = If(HasInstance, New Thickness(0, 14, 0, 0), New Thickness(0, 0, 0, 14))
            End If

            '实例
            If McInstanceSelected Is Nothing Then
                LabChipInstance.Text = "未选择版本"
                LabChipVersion.Text = "—"
                PanChipLoader.Visibility = Visibility.Collapsed
                LabInstanceName.Text = "未选择版本"
                LabInstanceMeta.Text = "前往「版本选择」挑选或安装一个游戏版本"
                LabPlayNoteTitle.Text = "提示"
                LabPlayNote.Text = "尚未选择游戏版本"
                LabPlayNoteRam.Text = ""
            Else
                LabChipInstance.Text = McInstanceSelected.Name
                Dim Display As String = ""
                Try
                    Display = McInstanceSelected.VersionDisplayName()
                Catch ex As Exception
                    Logger.Warn(ex, "读取版本显示名称失败")
                End Try
                Dim Parts = Display.Split({","c}, StringSplitOptions.RemoveEmptyEntries)
                Dim VanillaName As String = ""
                Try
                    VanillaName = McInstanceSelected.Version.VanillaName
                Catch ex As Exception
                    Logger.Warn(ex, "读取原版版本号失败")
                End Try
                LabChipVersion.Text = If(String.IsNullOrWhiteSpace(VanillaName), "—", VanillaName)
                If Parts.Length > 1 Then
                    PanChipLoader.Visibility = Visibility.Visible
                    LabChipLoader.Text = Parts(1).Trim()
                Else
                    PanChipLoader.Visibility = Visibility.Collapsed
                End If
                Dim Isolated As Boolean = False
                Try
                    Isolated = Not String.Equals(McInstanceSelected.PathIndie.TrimEnd("\"c), McInstanceSelected.PathVersion.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)
                Catch ex As Exception
                    Logger.Warn(ex, "判断版本隔离失败")
                End Try
                LabInstanceName.Text = McInstanceSelected.Name
                LabInstanceMeta.Text = Display.Replace(", ", "  ·  ") & If(Isolated, "  ·  版本隔离已开启", "")
                '上次游玩
                Dim Last As Date? = GetLastPlayTime(McInstanceSelected)
                LabPlayNoteTitle.Text = "上次游玩"
                LabPlayNote.Text = If(Last.HasValue, FormatTimeAgo(Last.Value), "还没有游玩记录")
            End If

            '实例图标（未选择实例时用启动器图标占位，不再显示草方块）
            Try
                Dim LogoPath As String = PathImage & "SplashIcon.png"
                If McInstanceSelected IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(McInstanceSelected.Logo) Then LogoPath = McInstanceSelected.Logo
                ImgInstanceLogo.Source = LogoPath
                If FrmMain IsNot Nothing Then FrmMain.SplashSyncInstanceIcon(ShowCard:=True) '启动动画仍在播放时同步卡片图标并让卡片浮现
            Catch ex As Exception
                Logger.Warn(ex, "刷新实例图标失败")
            End Try
            _HomeInstanceSign = Sign '刷新成功才记下签名：中途出错的话下次还会重试
        Catch ex As Exception
            Logger.Error(ex, "刷新主页实例信息失败")
        End Try
    End Sub

    ''' <summary>主页附加信息（较重）：环境信息、新闻、游玩统计、最近游玩。合并排队，在 UI 空闲时执行。</summary>
    Private _HomeInfoExtraQueued As Boolean = False
    Private Sub RefreshHomeInfoExtra()
        If _HomeInfoExtraQueued Then Return '已在排队：合并同一时间内的多次刷新，避免重复重建
        _HomeInfoExtraQueued = True
        Application.Current.Dispatcher.InvokeAsync(
            Sub()
                _HomeInfoExtraQueued = False
                Try
                    RefreshEnvInfo()
                    RefreshNews()
                    RefreshPlayStats()
                    RefreshRecentPlay()
                Catch ex As Exception
                    Logger.Error(ex, "刷新主页附加信息失败")
                End Try
            End Sub, Threading.DispatcherPriority.Background)
    End Sub

    ''' <summary>
    ''' 刷新运行环境与内存信息。
    ''' </summary>
    Private Sub RefreshEnvInfo()
        Try
            'Java（状态条）
            Dim JavaText As String = "自动选择"
            Try
                If McLaunchJavaSelected IsNot Nothing AndAlso McLaunchJavaSelected.Version IsNot Nothing Then
                    JavaText = "Java " & McLaunchJavaSelected.Version.Major
                End If
            Catch ex As Exception
                Logger.Warn(ex, "读取 Java 信息失败")
            End Try
            LabChipJava.Text = If(JavaText = "自动选择", "Java 自动", If(JavaText.StartsWithF("Java", True), JavaText, "Java " & JavaText))

            '分配内存（Hero 备注）
            Dim RamValue As Double = 0
            Try
                If McInstanceSelected IsNot Nothing Then
                    RamValue = PageSetupLaunch.GetRam(McInstanceSelected, False)
                End If
            Catch ex As Exception
                Logger.Warn(ex, "读取内存分配失败")
            End Try
            If LabPlayNoteRam IsNot Nothing Then
                LabPlayNoteRam.Text = If(RamValue > 0, "分配内存：" & If(RamValue = Math.Floor(RamValue), RamValue & ".0", RamValue) & " GB", "")
            End If

            '系统内存占用（状态条）
            Try
                Dim TotalRam As Double = My.Computer.Info.TotalPhysicalMemory / 1024 / 1024 / 1024
                Dim UsedRam As Double = TotalRam - My.Computer.Info.AvailablePhysicalMemory / 1024 / 1024 / 1024
                LabChipRam.Text = $"内存 {UsedRam:0.#} / {TotalRam:0.#} GB"
            Catch ex As Exception
                Logger.Warn(ex, "读取系统内存失败")
            End Try

            If LabSavesCount IsNot Nothing Then RefreshSavesCount()
        Catch ex As Exception
            Logger.Error(ex, "刷新运行环境失败")
        End Try
    End Sub

    '进入全屏沉浸模式：本页只负责转发，界面与行为由主窗口接口实现
    Private Sub BtnImmersive_Click() Handles BtnImmersive.Click
        If FrmMain Is Nothing Then Return
        FrmMain.EnterImmersiveMode()
    End Sub

    '打开当前实例目录
    Private Sub BtnInstanceFolder_Click() Handles BtnInstanceFolder.Click
        Try
            If McInstanceSelected Is Nothing Then
                OpenExplorer(Paths.Base)
            Else
                OpenExplorer(McInstanceSelected.PathVersion)
            End If
        Catch ex As Exception
            Logger.Error(ex, "打开实例目录失败", LogBehavior.Toast)
        End Try
    End Sub

    '刷新存档列表
    Private _SavesRefreshing As Boolean = False
    Private _SavesRefreshSpin As Boolean = False
    Private Sub BtnSavesRefresh_Click() Handles BtnSavesRefresh.Click
        If _SavesRefreshing Then Return
        _SavesRefreshing = True
        Try
            '图标按钮没有文字可换：变淡 + 图标转圈表示正在扫描（都走过渡，不要一下跳过去）
            BtnSavesRefresh.IsEnabled = False
            AniStart(AaOpacity(BtnSavesRefresh, 0.55 - BtnSavesRefresh.Opacity, 160, 0, New AniEaseOutFluent(AniEasePower.Weak)), "Saves Refresh Fade")
        Catch ex As Exception
            Logger.Warn(ex, "更新存档刷新按钮状态失败")
        End Try
        StartSavesRefreshSpin()
        '先把当前列表渐变消失，等读完了再从左边一条条移进来
        AnimateSavesFadeOut()
        RefreshSaves(AnimateDone:=True, OnDone:=AddressOf SavesRefreshDone, Force:=True)
    End Sub

    ''' <summary>刷新图标转圈：点一下转一圈，没扫完就接着转。</summary>
    Private Sub StartSavesRefreshSpin()
        Try
            If PathSavesRefreshIcon Is Nothing Then Return
            If TypeOf PathSavesRefreshIcon.RenderTransform IsNot RotateTransform Then
                PathSavesRefreshIcon.RenderTransform = New RotateTransform(0)
            End If
            PathSavesRefreshIcon.RenderTransformOrigin = New Point(0.5, 0.5)
            _SavesRefreshSpin = True
            AniStop("Saves Refresh Spin")
            AniStop("Saves Refresh Spin Stop")
            SpinSavesRefreshStep()
        Catch ex As Exception
            Logger.Warn(ex, "存档刷新图标旋转失败")
        End Try
    End Sub

    Private Sub SpinSavesRefreshStep()
        Try
            If Not _SavesRefreshSpin OrElse PathSavesRefreshIcon Is Nothing OrElse AniControlEnabled <> 0 Then Return
            Dim Rotate As RotateTransform = CType(PathSavesRefreshIcon.RenderTransform, RotateTransform)
            Rotate.Angle = 0
            AniStart({
                AaRotateTransform(PathSavesRefreshIcon, 360, 620,, New AniEaseLinear),
                AaCode(AddressOf SpinSavesRefreshStep,, True)
            }, "Saves Refresh Spin")
        Catch ex As Exception
            Logger.Warn(ex, "存档刷新图标旋转失败")
        End Try
    End Sub

    ''' <summary>
    ''' 停下旋圈：不是戛然而止——把当前这一圈用缓出补完（约 260ms），同时把按钮透明度淡回 1。
    ''' 否则扫完之后图标会「啪」一下归零、颜色瞬间恢复。
    ''' </summary>
    Private Sub StopSavesRefreshSpin()
        Try
            _SavesRefreshSpin = False
            AniStop("Saves Refresh Spin")
            If BtnSavesRefresh IsNot Nothing Then
                AniStart(AaOpacity(BtnSavesRefresh, 1 - BtnSavesRefresh.Opacity, 220, 0, New AniEaseOutFluent(AniEasePower.Weak)), "Saves Refresh Fade")
            End If
            If PathSavesRefreshIcon IsNot Nothing AndAlso TypeOf PathSavesRefreshIcon.RenderTransform Is RotateTransform Then
                Dim Rotate As RotateTransform = CType(PathSavesRefreshIcon.RenderTransform, RotateTransform)
                Dim Rest As Double = 360 - (Rotate.Angle Mod 360)
                If Rest <= 1 Then Rest = 360
                AniStart({
                    AaRotateTransform(PathSavesRefreshIcon, Rest, 260,, New AniEaseOutFluent(AniEasePower.Middle)),
                    AaCode(Sub()
                               If PathSavesRefreshIcon IsNot Nothing AndAlso TypeOf PathSavesRefreshIcon.RenderTransform Is RotateTransform Then
                                   CType(PathSavesRefreshIcon.RenderTransform, RotateTransform).Angle = 0
                               End If
                           End Sub,, True)
                }, "Saves Refresh Spin Stop")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "停止存档刷新图标旋转失败")
        End Try
    End Sub

    ''' <summary>刷新结束：图标缓冲停下即可，不弹提示（列表本身就是结果）。</summary>
    Private Sub SavesRefreshDone()
        Try
            _SavesRefreshing = False
            StopSavesRefreshSpin()
            If BtnSavesRefresh Is Nothing Then Return
            BtnSavesRefresh.IsEnabled = True
        Catch ex As Exception
            Logger.Warn(ex, "恢复存档刷新按钮失败")
        End Try
    End Sub

    '打开存档文件夹
    Private Sub BtnWorldFolder_Click() Handles BtnWorldFolder.Click
        OpenSavesFolder()
    End Sub

    ''' <summary>在资源管理器里打开当前版本的存档文件夹（卡片底部与浮层底栏共用）。</summary>
    Private Sub OpenSavesFolder()
        Try
            If McInstanceSelected Is Nothing Then
                OpenExplorer(Paths.Base)
                Return
            End If
            Dim Folder As String = McInstanceSelected.PathIndie & "saves\"
            '新下载的版本往往还没进过游戏，saves 根本不存在。
            '这里直接建出来再打开：用户点「打开存档文件夹」就是要放东西进去，
            '提示「还没有存档文件夹」等于把下一步也堵上了。
            If Not DirectoryUtils.Exists(Folder) Then DirectoryUtils.Create(Folder)
            OpenExplorer(Folder)
        Catch ex As Exception
            Logger.Error(ex, "打开存档文件夹失败", LogBehavior.Toast)
        End Try
    End Sub

    '快捷入口：打开下载页
    Private Sub BtnGoDownload_Click() Handles BtnGoDownload.Click
        Try
            FrmMain.PageChange(FormMain.PageType.Download)
        Catch ex As Exception
            Logger.Error(ex, "打开下载页失败", LogBehavior.Toast)
        End Try
    End Sub

    '快捷入口：查看游戏统计
    Private Sub BtnGoGameStats_Click() Handles BtnGoGameStats.Click
        Try
            FrmMain.PageChange(FormMain.PageType.Tools, FormMain.PageSubType.OtherGameStats)
        Catch ex As Exception
            Logger.Error(ex, "打开游戏统计失败", LogBehavior.Toast)
        End Try
    End Sub

    '快捷入口：矿石分布
    Private Sub BtnGoOreGuide_Click() Handles BtnGoOreGuide.Click
        Try
            FrmMain.PageChange(FormMain.PageType.Tools, FormMain.PageSubType.OtherOreGuide)
        Catch ex As Exception
            Logger.Error(ex, "打开矿石分布失败", LogBehavior.Toast)
        End Try
    End Sub

    '快捷入口：打开彩色文字生成器
    Private Sub BtnGoColorText_Click() Handles BtnGoColorText.Click
        Try
            FrmMain.PageChange(FormMain.PageType.Tools, FormMain.PageSubType.OtherColorText)
        Catch ex As Exception
            Logger.Error(ex, "打开彩色文字生成器失败", LogBehavior.Toast)
        End Try
    End Sub

#End Region

#Region "账户下拉"

    ''' <summary>账户池里是否有任何可用账户。</summary>
    Private Function HasAnyAccount() As Boolean
        Try
            Return AccountPool.GetAllAccounts().Count > 0
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 点击账户胶囊：展开或收起账号下拉面板；一个账户都没有时直接引导注册。
    ''' </summary>
    Private Sub BtnAccount_Click() Handles BtnAccount.Click
        Try
            '还没有任何账户：直接引导注册，而不是弹一个空列表
            If Not HasAnyAccount() Then
                BtnAccountAdd_Click()
                Return
            End If
            AniStop("Account Menu")
            Dim Open As Boolean = PanAccountMenu.Visibility <> Visibility.Visible
            '浮层展开时关掉胶囊的悬浮提示，否则它会在列表上方弹出来挡住账户项（见 PanAccountMenu_IsVisibleChanged）
            If Open Then
                RefreshAccountMenu()
                PanAccountMenu.Visibility = Visibility.Visible
                '量自然高度：临时放开 MaxHeight 同步量一次，立刻收回，这一帧还没排布所以不会闪
                PanAccountMenu.MaxHeight = Double.PositiveInfinity
                PanAccountMenu.Measure(New Size(Math.Max(1, PanAccountCard.ActualWidth - 24), Double.PositiveInfinity))
                Dim Target As Double = Math.Max(1, PanAccountMenu.DesiredSize.Height)
                If Double.IsInfinity(Target) OrElse Double.IsNaN(Target) Then Target = 120
                PanAccountMenu.MaxHeight = 0
                PanAccountMenu.Opacity = 1
                _AccountMenuHeight = 0
                '只做高度展开，不再叠一层整体淡入：
                '整体 Opacity < 1 时 WPF 会把整棵子树先合成到一张临时图层上，
                '头像这种像素画在图层里会被重新采样、落在半像素上，
                '展开过程中看起来就是"头像轻轻偏移了一下"，停下来才回正。
                '卡片是往上长出来的，靠 ClipToBounds 逐行露出来已经足够自然。
                AniStart({
                    AaDouble(Sub(d As Object)
                                 Try
                                     _AccountMenuHeight = Math.Min(Target, Math.Max(0, _AccountMenuHeight + CDbl(d)))
                                     PanAccountMenu.MaxHeight = _AccountMenuHeight
                                 Catch
                                 End Try
                             End Sub, Target, 240, 0, New AniEaseOutFluent(AniEasePower.Weak))
                }, "Account Menu")
            Else
                CloseAccountMenu()
            End If
            AniStart(AaRotateTransform(PathAccountArrow, If(Open, 180, 0) - CType(PathAccountArrow.RenderTransform, RotateTransform).Angle, 180,, New AniEaseOutFluent(AniEasePower.Weak)), "Account Arrow")
        Catch ex As Exception
            Logger.Error(ex, "打开账号下拉面板失败")
        End Try
    End Sub

    ''' <summary>
    ''' 收起账号列表：和展开对称（卡片高度 180ms 收回 + 淡出），任何路径收起都走这里，
    ''' 包括选中某个账号之后——以前那条路径是直接把 Visibility 抹掉，看着像「啪」一下没了。
    ''' </summary>
    Private Sub CloseAccountMenu()
        Try
            If PanAccountMenu Is Nothing Then Return
            If PanAccountMenu.Visibility <> Visibility.Visible Then
                '已经收起了：只把状态归位
                PanAccountMenu.MaxHeight = 0
                _AccountMenuHeight = 0
                Return
            End If
            AniStop("Account Menu")
            Dim StartHeight As Double = PanAccountMenu.MaxHeight
            If Double.IsInfinity(StartHeight) OrElse Double.IsNaN(StartHeight) OrElse StartHeight < 0 Then
                StartHeight = Math.Max(0, PanAccountMenu.ActualHeight)
            End If
            _AccountMenuHeight = StartHeight
            If AniControlEnabled <> 0 Then
                PanAccountMenu.Visibility = Visibility.Collapsed
                PanAccountMenu.MaxHeight = 0
                _AccountMenuHeight = 0
                Return
            End If
            AniStart({
                AaDouble(Sub(d As Object)
                             Try
                                 _AccountMenuHeight = Math.Max(0, _AccountMenuHeight - CDbl(d))
                                 PanAccountMenu.MaxHeight = _AccountMenuHeight
                             Catch
                             End Try
                         End Sub, StartHeight, 180, 0, New AniEaseInFluent(AniEasePower.Weak)),
                AaCode(Sub()
                           PanAccountMenu.Visibility = Visibility.Collapsed
                           PanAccountMenu.MaxHeight = 0
                           _AccountMenuHeight = 0
                       End Sub,, True)
            }, "Account Menu")
            '胶囊上的箭头也一起归位（从选中账号、外部入口收起时同样有效）
            If PathAccountArrow IsNot Nothing Then
                AniStart(AaRotateTransform(PathAccountArrow, 0 - CType(PathAccountArrow.RenderTransform, RotateTransform).Angle, 180,, New AniEaseOutFluent(AniEasePower.Weak)), "Account Arrow")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "收起账号列表失败")
        End Try
    End Sub

    ''' <summary>
    ''' 账号列表展开后不再「点空白收起」：只有再点一次账户胶囊才会收。
    ''' （选择账号、添加账号这些操作都在列表里，点别处就收会让人手忙脚乱）
    ''' </summary>
    Private Sub PageLaunchLeft_PreviewMouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseDown
        '保留这个钩子只是为了让点击不被别的逻辑打断；这里有意不做任何收起。
    End Sub

    ''' <summary>账号列表一展开就关掉胶囊的悬浮提示：否则提示会弹在列表上方挡住账户项。</summary>
    Private Sub PanAccountMenu_IsVisibleChanged(sender As Object, e As DependencyPropertyChangedEventArgs) Handles PanAccountMenu.IsVisibleChanged
        Dim Shown As Boolean = PanAccountMenu.Visibility = Visibility.Visible
        SetAccountTooltipEnabled(Not Shown)
        '展开动画只改高度、不改透明度，这里保证任何路径进来都是全不透明
        If Shown Then PanAccountMenu.Opacity = 1
        '不管从哪条路径收起（点外面、切页面），高度都要归零，否则下次展开会从一个奇怪的起点长
        If Not Shown Then
            PanAccountMenu.MaxHeight = 0
            _AccountMenuHeight = 0
        End If
    End Sub

    ''' <summary>账号列表的当前高度（自己累加，避免属性动画把 MaxHeight 写成负数）。</summary>
    Private _AccountMenuHeight As Double = 0

    ''' <summary>账号浮层展开/收起时开关胶囊的悬浮提示。</summary>
    Private Sub SetAccountTooltipEnabled(Enabled As Boolean)
        Try
            If BtnAccount Is Nothing Then Return
            ToolTipService.SetIsEnabled(BtnAccount, Enabled)
            If Not Enabled Then BtnAccount.ToolTip = Nothing Else BtnAccount.ToolTip = "切换或管理账号"
        Catch ex As Exception
            Logger.Warn(ex, "切换账号提示失败")
        End Try
    End Sub

    ''' <summary>
    ''' 「创建账号」入口：展开登录 / 注册页（复用既有登录分页）。
    ''' </summary>
    Private Sub BtnAccountAdd_Click() Handles BtnAccountAdd.Click
        Try
            '列表现在是卡片里的一块，点「创建账号」不该把它收回去（收回会让整张卡片跳一下）
            '选择要添加的账户类型
            Dim SelectionControl As New List(Of IMyRadio) From {
                New MyRadioBox With {.Text = "微软正版（Microsoft 账户）"},
                New MyRadioBox With {.Text = "离线账户"},
                New MyRadioBox With {.Text = "统一通行证"},
                New MyRadioBox With {.Text = "Authlib-Injector 第三方登录"},
                New MyRadioBox With {.Text = "LittleSkin 登录"}
            }
            '选「微软正版」时先别关窗：按钮变成「加载中…」，等内置网页真的出来了再关
            Dim Index As Integer? = MyMsgBoxSelect(SelectionControl, "选择要添加的账户类型", "下一步", "取消",
                ConfirmHold:=Function(I) I = 0,
                OnConfirmHold:=Sub(I) StartMsLoginKeepingDialog())
            If Index Is Nothing Then Return
            Select Case Index.Value
                Case 0
                    '微软登录已经在 OnConfirmHold 里启动过了，这里什么都不做
                Case 1
                    Dim Ref = MyMsgBoxAccountAdd(McLoginType.Legacy, "添加离线账户")
                    If Ref IsNot Nothing Then FinishAddAccount(Ref)
                Case 2
                    Dim Ref = MyMsgBoxAccountAdd(McLoginType.Nide, "添加统一通行证账户")
                    If Ref IsNot Nothing Then FinishAddAccount(Ref)
                Case 3
                    Dim Ref = MyMsgBoxAccountAdd(McLoginType.Auth, "添加第三方账户")
                    If Ref IsNot Nothing Then FinishAddAccount(Ref)
                Case 4
                    'LittleSkin 是 Authlib-Injector 的预设服务器，复用第三方登录
                    Dim Ref = MyMsgBoxAccountAdd(McLoginType.Auth, "添加 LittleSkin 账户", "https://littleskin.cn/api/yggdrasil")
                    If Ref IsNot Nothing Then FinishAddAccount(Ref)
            End Select
        Catch ex As Exception
            Logger.Error(ex, "打开创建账号页面失败")
        End Try
    End Sub

    ''' <summary>添加账户成功后：设为当前版本账户（或全局默认）并刷新。</summary>
    Private _AddAsGlobalDefault As Boolean = False
    Private Sub FinishAddAccount(Ref As AccountRef)
        If _AddAsGlobalDefault Then
            AccountPool.SetDefaultAccount(Ref)
            _AddAsGlobalDefault = False
        Else
            AccountPool.SetVersionAccount(Ref)
        End If
        RestartSkinLoader(Ref.Type)
        RefreshAccountMenuAndResize()
        RefreshHomeInfo()
        RefreshLaunchButtonText()
        PulseAccountCapsule()
        Hint($"已添加账户 {Ref.Name}", HintType.Green)
    End Sub

    ''' <summary>
    ''' 导航栏头像入口：从当前账户切换到另一个账户（不离开当前页面）。
    ''' 没有账户时引导去添加，只有一个账户时提示已是唯一账户。
    ''' </summary>
    Public Shared Sub ShowGlobalAccountSwitcher()
        Try
            Dim Accounts = AccountPool.GetAllAccounts()
            If Accounts.Count = 0 Then
                Hint("还没有账户，先在主页的账户卡片里添加一个吧", HintType.Blue)
                Return
            End If
            Dim Cur = AccountPool.GetDefaultAccount()
            Dim Others As New List(Of AccountRef)
            For Each A In Accounts
                If Cur IsNot Nothing AndAlso A.Type = Cur.Type AndAlso String.Equals(A.Name, Cur.Name, StringComparison.Ordinal) Then Continue For
                Others.Add(A)
            Next
            If Others.Count = 0 Then
                Hint($"当前已是唯一的账户：{If(Cur?.Name, "默认账户")}", HintType.Blue)
                Return
            End If
            Dim Options As New List(Of IMyRadio)
            For Each A In Others
                Options.Add(New MyRadioBox With {.Text = $"{AccountPool.TypeDisplay(A.Type)} · {A.Name}"})
            Next
            Dim DialogTitle As String = If(Cur Is Nothing, "选择一个全局账号", $"从「{Cur.Name}」切换全局账户")
            Dim Index As Integer? = MyMsgBoxSelect(Options, DialogTitle, "切换", "取消")
            If Index Is Nothing Then Return
            Dim Ref = Others(Index.Value)
            AccountPool.SetDefaultAccount(Ref)
            Hint($"已切换全局账户：{Ref.Name}", HintType.Green)
            RunInUi(
            Sub()
                If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.RefreshAccountUi()
            End Sub)
        Catch ex As Exception
            Logger.Error(ex, "切换全局账户失败")
        End Try
    End Sub

    ''' <summary>供外部（导航栏头像）在切换账户后刷新主页账户相关 UI。</summary>
    Public Sub RefreshAccountUi()
        Try
            '下拉菜单已经显示时，后台补头像不能重建正在看的账号行：
            '重建会销毁并重新创建每一行头像，表现为展开动画结束后头像又轻轻跳一下。
            '下次展开前 BtnAccount_Click 会统一刷新，因此这里跳过不会漏掉新头像。
            If PanAccountMenu Is Nothing OrElse PanAccountMenu.Visibility <> Visibility.Visible Then
                RefreshAccountMenu()
            End If
            RefreshHomeInfo()
            PulseAccountCapsule()
            '导航栏头像也要跟着换，本页未创建时同样生效
            If FrmMain IsNot Nothing Then FrmMain.RefreshAccountAvatar()
        Catch ex As Exception
            Logger.Warn(ex, "刷新账户 UI 失败")
        End Try
    End Sub

    ''' <summary>从导航栏头像入口：选择或注册全局默认账户。</summary>
    Public Sub ShowGlobalAccountPicker()
        Try
            CloseAccountMenu()
            Dim Accounts = AccountPool.GetAllAccounts()
            Dim Options As New List(Of IMyRadio)
            For Each A In Accounts
                Options.Add(New MyRadioBox With {.Text = $"{AccountPool.TypeDisplay(A.Type)} · {A.Name}"})
            Next
            Options.Add(New MyRadioBox With {.Text = "＋ 创建新账户"})
            Dim Index As Integer? = MyMsgBoxSelect(Options, "选择要全局使用的账户", "设为默认", "取消")
            If Index Is Nothing Then Return
            If Index.Value < Accounts.Count Then
                Dim Ref = Accounts(Index.Value)
                AccountPool.SetDefaultAccount(Ref)
                RefreshAccountMenu()
                RefreshHomeInfo()
                PulseAccountCapsule()
                Hint($"已设为全局默认账户 {Ref.Name}", HintType.Green)
            Else
                _AddAsGlobalDefault = True
                BtnAccountAdd_Click()
            End If
        Catch ex As Exception
            Logger.Error(ex, "打开全局账户选择失败")
        End Try
    End Sub

    ''' <summary>皮肤加载完成后刷新头像（避免启动时头像为空）。</summary>
    Private SkinHookAdded As Boolean = False
    Private Sub EnsureSkinHook()
        If SkinHookAdded Then Return
        SkinHookAdded = True
        AddHandler SkinMs.OnStateChangedUi, AddressOf OnSkinLoaded
        AddHandler SkinLegacy.OnStateChangedUi, AddressOf OnSkinLoaded
        AddHandler SkinNide.OnStateChangedUi, AddressOf OnSkinLoaded
        AddHandler SkinAuth.OnStateChangedUi, AddressOf OnSkinLoaded
    End Sub
    Private Sub OnSkinLoaded(Loader As LoaderBase, NewState As LoadState, OldState As LoadState)
        If NewState = LoadState.Finished Then
            RunInUi(
            Sub()
                ApplyAvatar()
            End Sub, True)
        End If
    End Sub

    ''' <summary>刷新账户胶囊头像与导航栏头像。</summary>
    Private Sub ApplyAvatar()
        Try
            If SkinHeadAccount IsNot Nothing Then SkinHeadAccount.SetSkin(GetAccountSkinAddress())
            If FrmMain IsNot Nothing Then FrmMain.RefreshAccountAvatar()
        Catch ex As Exception
            Logger.Warn(ex, "刷新头像失败")
        End Try
    End Sub

    ''' <summary>
    ''' 主页「最近游玩」：显示最近玩过的 3 个版本（不含当前版本）。
    ''' 按版本标识归并，所以版本改名后这里跟着改名，版本被删除后不再出现。
    ''' </summary>
    Private Sub RefreshRecentPlay()
        If PanRecentPlay Is Nothing Then Return
        Try
            PanRecentPlay.Children.Clear()
            ClearInstanceLogoTargets(OnlyRecent:=True)
            Dim CurrentInstance As McInstance = McInstanceSelected
            Dim ListReady As Boolean = InstanceIdentityModule.IsInstanceListReady()
            Dim LastPlay As New Dictionary(Of String, Date)(StringComparer.OrdinalIgnoreCase)
            Dim Sample As New Dictionary(Of String, PlayLogModule.PlaySession)(StringComparer.OrdinalIgnoreCase)
            For Each S In PlayLogModule.LoadSessions()
                Dim Key As String = PlayLogModule.GetSessionKey(S)
                If String.IsNullOrWhiteSpace(Key) OrElse Key = "n:" Then Continue For
                If LastPlay.ContainsKey(Key) Then
                    If S.EndTime > LastPlay(Key) Then
                        LastPlay(Key) = S.EndTime
                        Sample(Key) = S
                    End If
                Else
                    LastPlay(Key) = S.EndTime
                    Sample(Key) = S
                End If
            Next
            Dim Recent As New List(Of (Instance As McInstance, Name As String, Time As Date))
            For Each Pair In LastPlay.OrderByDescending(Function(kv) kv.Value)
                Dim S As PlayLogModule.PlaySession = Nothing
                If Not Sample.TryGetValue(Pair.Key, S) Then Continue For
                Dim Inst As McInstance = PlayLogModule.GetSessionInstance(S)
                Dim ShowName As String = PlayLogModule.GetSessionDisplayName(S)
                If Inst Is Nothing Then
                    '查不到版本：实例列表还没扫完时先按名字显示，扫完了说明版本已被删除，不再列出
                    If ListReady Then Continue For
                Else
                    '版本还在：用版本当前的名字，并跳过当前正在玩的版本
                    ShowName = Inst.Name.Trim()
                    If CurrentInstance IsNot Nothing AndAlso PathUtils.IsSame(Inst.PathVersion, CurrentInstance.PathVersion) Then Continue For
                End If
                If String.IsNullOrWhiteSpace(ShowName) Then Continue For
                Recent.Add((Inst, ShowName, Pair.Value))
                If Recent.Count >= 3 Then Exit For
            Next
            If Recent.Count = 0 Then
                PanRecentPlay.Children.Add(New TextBlock With {.Text = "暂无记录", .Style = CType(FindResource("MutedText"), Style), .Margin = New Thickness(4, 2, 4, 2)})
                Return
            End If
            For Each Item In Recent
                Dim Name As String = Item.Name
                Dim Btn As New Button With {.Style = CType(FindResource("LinkRow"), Style), .Height = 36, .HorizontalContentAlignment = HorizontalAlignment.Stretch, .Cursor = Cursors.Hand}
                Dim Row As New Grid
                Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                Dim Icon As New Border With {.Width = 28, .Height = 28, .CornerRadius = New CornerRadius(7), .ClipToBounds = True, .VerticalAlignment = VerticalAlignment.Center}
                Dim Ico As New MyImage With {.Stretch = Stretch.UniformToFill}
                Icon.Child = Ico
                SetInstanceLogo(Ico, Name, IntoRecent:=True)
                Row.Children.Add(Icon)
                Dim Txt As New TextBlock With {.Text = Name, .FontSize = 12.5, .VerticalAlignment = VerticalAlignment.Center, .TextTrimming = TextTrimming.CharacterEllipsis, .Margin = New Thickness(10, 0, 0, 0)}
                Dim Time As New TextBlock With {.Text = FormatTimeAgo(Item.Time), .FontSize = 11, .Foreground = CType(FindResource("BrushText3"), Brush), .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(8, 0, 4, 0)}
                Grid.SetColumn(Icon, 0) : Grid.SetColumn(Txt, 1) : Grid.SetColumn(Time, 2)
                Row.Children.Add(Txt) : Row.Children.Add(Time)
                Btn.Content = Row
                Dim Target As McInstance = Item.Instance
                AddHandler Btn.Click, Sub(s, e) SwitchVersionToInstance(Target, Name)
                PanRecentPlay.Children.Add(Btn)
            Next
            '实例列表可能还在扫描：图标没解析出来就短时间内重试，避免一直停在启动器图标
            EnsureInstanceLogosSettled()
        Catch ex As Exception
            Logger.Warn(ex, "刷新最近游玩失败")
        End Try
    End Sub

    '图标回填重试的序号：新的刷新会让旧的轮询自动失效
    Private _LogoSettleSerial As Integer = 0
    Private _LogoSettleTimer As DispatcherTimer = Nothing

    ''' <summary>
    ''' 首次打开启动器时实例列表往往还没扫描完（列表为空），此时「最近游玩」查不到实例，
    ''' 图标会落到启动器图标占位。
    ''' 这里用 DispatcherTimer 每 250ms 回填一次（不能用 AniStart —— 页面构建期 AniControlEnabled 非 0，
    ''' 那些动画会被抑制，之前"一直不恢复"就是这个原因）；仍在解析中就先强制加载一次实例列表。
    ''' </summary>
    Private Sub EnsureInstanceLogosSettled()
        '图标都已经解析出来了就别再起轮询：这个定时器 250ms 一跳、最多跑 10 秒，
        '以前每次重建日历/最近游玩都会开一个，没玩过的记录也照样空转。
        If AllLogoTargetsResolved() Then
            StopLogoSettleTimer()
            Return
        End If
        _LogoSettleSerial += 1
        Dim MySerial As Integer = _LogoSettleSerial
        StopLogoSettleTimer()
        Dim Attempt As Integer = 0
        Dim Forced As Boolean = False
        '重试上限按实例列表当前状态定：
        '已加载完 → 找不到就是版本被删了，补一次就够；
        '正在加载 → 等它的 LoadingStateChanged 回调即可，这里只补看几眼；
        '其他（还没开始 / 失败）→ 允许长一点，期间会主动发起一次强制加载。
        Dim MaxAttempt As Integer
        Select Case If(McInstanceListLoader Is Nothing, LoadState.Waiting, McInstanceListLoader.State)
            Case LoadState.Finished
                MaxAttempt = 1
            Case LoadState.Loading
                MaxAttempt = 4
            Case Else
                MaxAttempt = 40
        End Select
        Dim Timer As New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(250)}
        AddHandler Timer.Tick,
            Sub(s, e)
                If MySerial <> _LogoSettleSerial Then
                    Timer.Stop()
                    Return
                End If
                RefreshInstanceLogos()
                Attempt += 1
                If AllLogoTargetsResolved() OrElse Attempt >= MaxAttempt Then
                    Timer.Stop()
                    Return
                End If
                '还没解析出来：只有列表根本没在跑时才主动强制加载。
                'State=Loading 时 ForceRun 会把正在跑的那次扫描打断重来（Start(IsForceRestart:=True)
                '会 TriggerThreadInterrupt，旧线程结果直接丢掉），等于一次扫描干两遍；
                '这种情况等它的 LoadingStateChanged 回调就够了（页面已经挂了刷新图标 + 重建日历）。
                If Not Forced AndAlso NeedForceInstanceScan() Then
                    Forced = True
                    Logger.Info("实例列表：图标未就绪，强制重扫一次版本列表")
                    RunInThread(
                        Sub()
                            Try
                                LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun,
                                                MaxDepth:=1, ExtraPath:="versions\", WaitForExit:=True)
                            Catch ex As Exception
                                Logger.Warn(ex, "强制加载实例列表失败")
                            End Try
                            RunInUi(
                                Sub()
                                    RefreshInstanceLogos()
                                    RefreshRecentPlay()
                                End Sub)
                        End Sub)
                End If
            End Sub
        _LogoSettleTimer = Timer
        Timer.Start()
    End Sub

    ''' <summary>
    ''' 图标还没解析出来时，是否需要主动强制重扫实例列表。
    ''' 只在列表根本没在跑（还没开始 / 失败 / 取消）时返回 True；正在跑就等它跑完，
    ''' 已经跑完还找不到说明版本被删了，重扫也没有意义。
    ''' </summary>
    Private Function NeedForceInstanceScan() As Boolean
        Try
            If McInstanceListLoader Is Nothing Then Return True
            Select Case McInstanceListLoader.State
                Case LoadState.Loading, LoadState.Finished
                    Return False
                Case Else
                    Return True
            End Select
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Sub StopLogoSettleTimer()
        Try
            If _LogoSettleTimer IsNot Nothing Then
                _LogoSettleTimer.Stop()
                _LogoSettleTimer = Nothing
            End If
        Catch ex As Exception
            Logger.Warn(ex, "停止图标回填计时器失败")
        End Try
    End Sub

    ''' <summary>「最近游玩」里出现的名字是否都已经能在实例列表中找到。</summary>
    Private Function AllInstanceLogosResolved() As Boolean
        If PendingRecentLogos.Count = 0 Then Return True
        For Each T In PendingRecentLogos
            If String.IsNullOrWhiteSpace(T.Name) Then Continue For
            If FindInstanceByName(T.Name) Is Nothing Then Return False
        Next
        Return True
    End Function

    ''' <summary>两张登记表（日历当日列表、最近游玩）里的名字是否都已经能在实例列表里找到。</summary>
    Private Function AllLogoTargetsResolved() As Boolean
        If Not AllInstanceLogosResolved() Then Return False
        For Each T In PendingInstanceLogos
            If String.IsNullOrWhiteSpace(T.Name) Then Continue For
            If FindInstanceByName(T.Name) Is Nothing Then Return False
        Next
        Return True
    End Function

    ''' <summary>在实例列表里按名字找实例（名字比较忽略大小写，并去掉首尾空白）。</summary>
    Private Function FindInstanceByName(Name As String) As McInstance
        If String.IsNullOrWhiteSpace(Name) OrElse McInstanceList Is Nothing Then Return Nothing
        Dim Key As String = Name.Trim()
        For Each Group In McInstanceList.Values
            For Each I In Group
                If String.Equals(I.Name.Trim(), Key, StringComparison.OrdinalIgnoreCase) Then Return I
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>切换到指定实例（「最近游玩」已经拿到实例对象，不必再按名字查找）。</summary>
    Private Sub SwitchVersionToInstance(Instance As McInstance, DisplayName As String)
        Try
            If Instance Is Nothing Then
                Hint($"未找到版本「{DisplayName}」，它可能已被删除", HintType.Red)
                RefreshRecentPlay()
                Return
            End If
            AnimateHeroSwitch(
            Sub()
                '存档列表也走一遍「渐出 → 等放完 → 从左边滑进来」
                AnimateSavesFadeOut()
                McInstanceSelected = Instance
                RefreshHomeInfo()
                RefreshSaves(AnimateDone:=True)
                PulseVersionName()
                If FrmLaunchRight IsNot Nothing Then FrmLaunchRight.ForceRefresh()
            End Sub)
            '切版本不再弹提示：版本名本身有脉冲反馈，再弹一条只是打扰
        Catch ex As Exception
            Logger.Error(ex, "切换最近游玩版本失败")
        End Try
    End Sub

    ''' <summary>按版本名切换到指定版本。</summary>
    Private Sub SwitchVersionByName(Name As String)
        Try
            Dim Inst As McInstance = FindInstanceByName(Name)
            If Inst Is Nothing Then
                '刚打开启动器时实例列表可能还没扫描完（此时列表是空的）：
                '先强制加载一次再找，避免"点击显示版本不存在"
                If McInstanceListLoader IsNot Nothing AndAlso McInstanceListLoader.State <> LoadState.Finished Then
                    Try
                        LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun,
                                        MaxDepth:=1, ExtraPath:="versions\", WaitForExit:=True)
                    Catch ex As Exception
                        Logger.Warn(ex, "强制加载实例列表失败")
                    End Try
                    Inst = FindInstanceByName(Name)
                End If
            End If
            If Inst Is Nothing Then
                Hint($"未找到版本「{Name}」，它可能已被删除或改名", HintType.Red)
                Return
            End If
            AnimateHeroSwitch(
            Sub()
                '存档列表也走一遍「渐出 → 等放完 → 从左边滑进来」
                AnimateSavesFadeOut()
                McInstanceSelected = Inst
                RefreshHomeInfo()
                RefreshSaves(AnimateDone:=True)
                PulseVersionName()
                If FrmLaunchRight IsNot Nothing Then FrmLaunchRight.ForceRefresh()
            End Sub)
            '切版本不再弹提示：版本名本身有脉冲反馈
        Catch ex As Exception
            Logger.Error(ex, "切换最近游玩版本失败")
        End Try
    End Sub

    ' ==================== 版本切换过渡 ====================
    ''' <summary>换内容前的淡出时长；到点就换，不依赖动画是否被打断。</summary>
    Private ReadOnly _HeroSwitchTimer As New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(90)}
    ''' <summary>待执行的切换动作：连续点不同版本时只保留最后一次。</summary>
    Private _HeroSwitchAction As Action = Nothing
    Private _HeroSwitchHooked As Boolean = False

    ''' <summary>
    ''' 版本切换过渡：Hero 内容先快速淡出并轻微下沉，换完内容再从上方淡入回位。
    ''' 换内容用定时器而不是动画回调：即使动画被下一次切换打断，也一定会把内容刷成用户最后选的那个。
    ''' </summary>
    Private Sub AnimateHeroSwitch(Apply As Action)
        If Apply Is Nothing Then Return
        _HeroSwitchAction = Apply
        If PanHeroContent Is Nothing Then
            '页面还没挂好：直接换，不做动画
            _HeroSwitchTimer.Stop()
            Dim Direct As Action = _HeroSwitchAction
            _HeroSwitchAction = Nothing
            If Direct IsNot Nothing Then Direct()
            Return
        End If
        Try
            If Not _HeroSwitchHooked Then
                _HeroSwitchHooked = True
                AddHandler _HeroSwitchTimer.Tick, AddressOf HeroSwitchTimer_Tick
            End If
            AniStop("Hero Version Switch In")
            If Not TypeOf PanHeroContent.RenderTransform Is TranslateTransform Then
                PanHeroContent.RenderTransform = New TranslateTransform(0, 0)
            End If
            Dim Trans As TranslateTransform = DirectCast(PanHeroContent.RenderTransform, TranslateTransform)
            AniStart({
                AaOpacity(PanHeroContent, -PanHeroContent.Opacity, 90, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaTranslateY(PanHeroContent, 10 - Trans.Y, 110, 0, New AniEaseOutFluent(AniEasePower.Weak))
            }, "Hero Version Switch Out")
            _HeroSwitchTimer.Stop()
            _HeroSwitchTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "版本切换过渡动画失败")
            Dim Direct As Action = _HeroSwitchAction
            _HeroSwitchAction = Nothing
            If Direct IsNot Nothing Then Direct()
            Try
                PanHeroContent.Opacity = 1
            Catch
            End Try
        End Try
    End Sub

    Private Sub HeroSwitchTimer_Tick()
        _HeroSwitchTimer.Stop()
        Dim Apply As Action = _HeroSwitchAction
        _HeroSwitchAction = Nothing
        Try
            If Apply IsNot Nothing Then Apply()
        Catch ex As Exception
            Logger.Warn(ex, "切换版本后刷新失败")
        End Try
        If PanHeroContent Is Nothing Then Return
        Try
            AniStop("Hero Version Switch Out")
            PanHeroContent.Opacity = 0
            If TypeOf PanHeroContent.RenderTransform Is TranslateTransform Then
                DirectCast(PanHeroContent.RenderTransform, TranslateTransform).Y = -10
            End If
            AniStart({
                AaOpacity(PanHeroContent, 1, 190, 10, New AniEaseOutFluent(AniEasePower.Weak)),
                AaTranslateY(PanHeroContent, 10, 260, 10, New AniEaseOutBack(AniEasePower.Weak))
            }, "Hero Version Switch In")
        Catch ex As Exception
            Logger.Warn(ex, "版本切换淡入动画失败")
            Try
                PanHeroContent.Opacity = 1
            Catch
            End Try
        End Try
    End Sub

    ''' <summary>上一次版本名脉冲的时间戳，用于限制连续切换时的动画频率。</summary>
    Private _LastVersionPulseTick As Long = 0
    ''' <summary>版本切换反馈：版本名做一次轻微缩放脉冲。</summary>
    Private Sub PulseVersionName()
        Try
            If LabInstanceName Is Nothing Then Return
            '缩放中心取文字自己的中心：LabInstanceName 在 XAML 里是 HorizontalAlignment=Left（框贴着文字），
            '所以 0.5 就是文字中间；之前它是拉伸填满整列的，0.5 落在卡片中间，看着像从卡片中间弹出来
            LabInstanceName.RenderTransformOrigin = New Point(0.5, 0.5)
            If Not TypeOf LabInstanceName.RenderTransform Is ScaleTransform Then
                LabInstanceName.RenderTransform = New ScaleTransform(1, 1)
            End If
            '连续快速切换时，上一次脉冲会被打断停在中间倍率（比如 1.12）；不归位的话下一次从这里继续叠加，
            '版本名就会越切越大。这里先停掉旧脉冲、把缩放拉回 1，并限制两次脉冲的最小间隔。
            AniStop("Version Name Pulse")
            Dim Pulse As ScaleTransform = DirectCast(LabInstanceName.RenderTransform, ScaleTransform)
            Pulse.ScaleX = 1
            Pulse.ScaleY = 1
            Dim NowTick As Long = GetTimeMs()
            If NowTick - _LastVersionPulseTick < 420 Then Return
            _LastVersionPulseTick = NowTick
            AniStart({
                AaScaleTransform(LabInstanceName, -0.08, 90, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaScaleTransform(LabInstanceName, 0.12, 200, 90, New AniEaseOutBack(AniEasePower.Weak)),
                AaScaleTransform(LabInstanceName, -0.04, 120, 290, New AniEaseOutFluent(AniEasePower.Weak))
            }, "Version Name Pulse")
        Catch ex As Exception
            Logger.Warn(ex, "版本切换反馈动画失败")
        End Try
    End Sub

    ''' <summary>
    ''' 选了「微软正版」：账户类型弹窗先留着并显示「加载中…」，等内置网页真的显示出来再关掉它。
    ''' 这样不会出现「弹窗先没了、网页还在转圈」的空档。
    ''' </summary>
    Private Sub StartMsLoginKeepingDialog()
        Try
            '没填客户端 ID：关掉弹窗，走原来的引导去「设置 → 高级」
            If String.IsNullOrWhiteSpace(OAuthClientId) Then
                MyMsgBoxSelectFinish(0)
                Hint("还没有填写微软登录的客户端 ID，先到「设置 → 高级 → 微软登录」里填一下", HintType.Blue)
                FrmMain.PageChange(FormMain.PageType.Setup, FormMain.PageSubType.SetupAdvanced)
                Return
            End If
            '填了但格式不对：当场说清楚哪里不对，别等登录页甩一串英文报错
            Dim Reason As String = ""
            If Not CheckClientIdFormat(OAuthClientId, Reason) Then
                MyMsgBoxSelectFinish(0)
                MyMsgBox($"微软登录的客户端 ID 看起来不对：{Reason}。" & vbCrLf & vbCrLf &
                         "请到「设置 → 高级 → 微软登录」里改正，旁边有获取教程。",
                         "客户端 ID 格式有误", "去修改", "取消", IsWarn:=True)
                FrmMain.PageChange(FormMain.PageType.Setup, FormMain.PageSubType.SetupAdvanced)
                Return
            End If
            RunInNewThread(
            Sub()
                Try
                    AddMsAccount() '启动登录：会自己打开内置网页
                    '等网页出现：内核就绪且首屏加载完成，最多等 8 秒
                    Dim StartTick As Long = GetTimeMs()
                    Do While GetTimeMs() - StartTick < 8000
                        If PageWeb.LoginPageShown Then Exit Do
                        Thread.Sleep(100)
                    Loop
                Catch ex As Exception
                    Logger.Warn(ex, "等待微软登录网页出现失败")
                Finally
                    MyMsgBoxSelectFinish(0) '关掉弹窗（结果 0 表示「微软正版」）
                End Try
            End Sub, "Ms Login Keep Dialog")
        Catch ex As Exception
            Logger.Error(ex, "启动微软登录失败")
            MyMsgBoxSelectFinish(Nothing)
        End Try
    End Sub

    ''' <summary>微软正版：触发 OAuth 登录，成功后自动入池。</summary>
    Private Sub AddMsAccount()
        '没填客户端 ID 就直接引导去「设置 → 高级」，别甩一条微软原始错误
        If String.IsNullOrWhiteSpace(OAuthClientId) Then
            Hint("还没有填写微软登录的客户端 ID，先到「设置 → 高级 → 微软登录」里填一下（旁边有获取教程）", HintType.Blue)
            FrmMain.PageChange(FormMain.PageType.Setup, FormMain.PageSubType.SetupAdvanced)
            Return
        End If
        '填了但格式不对：先拦下来，别让它走到 OAuth 再拿一串英文报错
        Dim Reason As String = ""
        If Not CheckClientIdFormat(OAuthClientId, Reason) Then
            MyMsgBox($"微软登录的客户端 ID 看起来不对：{Reason}。" & vbCrLf & vbCrLf &
                     "请到「设置 → 高级 → 微软登录」里改正，旁边有获取教程。",
                     "客户端 ID 格式有误", "去修改", "取消", IsWarn:=True)
            FrmMain.PageChange(FormMain.PageType.Setup, FormMain.PageSubType.SetupAdvanced)
            Return
        End If
        RunInNewThread(
        Sub()
            Try
                McLoginMsLoader.Start(New McLoginMs, IsForceRestart:=True)
                Do While McLoginMsLoader.State = LoadState.Loading
                    Thread.Sleep(50)
                Loop
                If McLoginMsLoader.State = LoadState.Finished Then
                    '账户的登记与选中由 McLoginMsStart 统一完成（RegisterMsAccount），这里只做「设为全局账户」和界面刷新
                    Dim LoginName As String = If(McLoginMsLoader.Output.Name, "").Trim()
                    Dim AsGlobal As Boolean = _AddAsGlobalDefault
                    _AddAsGlobalDefault = False
                    RunInUi(
                    Sub()
                        Try
                            If AsGlobal AndAlso LoginName <> "" Then
                                AccountPool.SetDefaultAccount(New AccountRef With {.Type = McLoginType.Ms, .Name = LoginName})
                            End If
                            RefreshAccountMenuAndResize()
                            RefreshHomeInfo()
                            RefreshLaunchButtonText()
                            PulseAccountCapsule()
                        Catch ex As Exception
                            Logger.Warn(ex, "微软登录成功后刷新账户界面失败")
                        End Try
                    End Sub)
                ElseIf McLoginMsLoader.State = LoadState.Canceled Then
                    '取消不弹提示：网页横幅已经写明「已取消登录」
                    If PageWeb.HasLoginPage Then PageWeb.NotifyLoginFailed("已取消登录")
                    Logger.Info("微软登录：已取消，未添加账户")
                Else
                    '失败结果优先显示在网页横幅里；只有没有登录网页时才回退到弹窗
                    Dim LoginMessage As String = If(McLoginMsLoader.Error Is Nothing, "登录失败", McLoginMsLoader.Error.Message.TrimStart("$"))
                    Dim HasLoginBanner As Boolean = PageWeb.HasLoginPage
                    PageWeb.NotifyLoginFailed(LoginMessage)
                    If Not HasLoginBanner Then ShowLoginError(McLoginMsLoader.Error, "微软登录")
                End If
            Catch ex As Exception
                Dim HasLoginBanner As Boolean = PageWeb.HasLoginPage
                PageWeb.NotifyLoginFailed(ex.Message)
                If Not HasLoginBanner Then ShowLoginError(ex, "微软登录")
            End Try
        End Sub, "Add Ms Account")
    End Sub

    ''' <summary>
    ''' 把登录失败的原因呈现给用户：以「$」开头的消息是给用户看的，直接弹提示；
    ''' 其它异常按错误记录并弹错误框。取消不提示。
    ''' </summary>
    Private Shared Sub ShowLoginError(Ex As Exception, Action As String)
        Try
            If Ex Is Nothing Then
                Logger.Error(New Exception("未知错误"), $"{Action}失败", LogBehavior.Alert)
                Return
            End If
            If Ex.IsCanceled Then Return
            If Ex.Message.StartsWithF("$") Then
                Hint(Ex.Message.TrimStart("$"), HintType.Red)
            Else
                Logger.Error(Ex, $"{Action}失败", LogBehavior.Alert)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>账户下拉里的一行（先收集再统一排序，避免边收集边插入）。</summary>
    Private Class AccountRowInfo
        Public Ref As AccountRef
        Public TypeText As String
        Public IsCurrent As Boolean
        Public OnSelect As Action
        Public OnRemove As Action
    End Class

    ''' <summary>
    ''' 重建账号下拉面板：只列出「可以切过去」的账号。
    ''' <para/>当前已登录的账户不再出现在列表里——下拉面板的作用是切换，
    ''' 而正在用的那个已经在卡片上方显示着，再列一遍既占地方又容易点到自己。
    ''' 账户池里的记录本身照旧保留，只是不在这个菜单里显示。
    ''' </summary>
    Private Sub RefreshAccountMenu()
        If PanAccountList Is Nothing Then Return
        Try
            EnsureSkinNameCacheVersion()
            AccountPool.EnsureDefaultAccount() '全局账户只初始化一次，不随版本账户变
            '没有头像记录的第三方账户会在后台补一次（只补缺的，之后一直用缓存）
            AccountSkinStore.AccountSkinEnsureAll()
            PanAccountList.Children.Clear()
            Dim Cur = AccountPool.GetVersionAccount()
            Dim Rows As New List(Of AccountRowInfo)
            For Each Ref As AccountRef In AccountPool.GetAllAccounts()
                Dim Target As AccountRef = Ref
                '当前已登录的账户不进切换列表
                If Cur IsNot Nothing AndAlso Cur.Type = Target.Type AndAlso
                   String.Equals(Cur.Name, Target.Name, StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim Row As New AccountRowInfo With {.Ref = Target, .IsCurrent = False,
                                                    .TypeText = AccountPool.TypeDisplay(Target.Type)}
                Row.OnSelect = BuildSwitchAction(Target)
                Row.OnRemove = Sub() RemoveAccount(Target.Name, Target.Type)
                Rows.Add(Row)
            Next
            For Each Row In Rows
                PanAccountList.Children.Add(BuildAccountRow(Row.Ref.Name, Row.TypeText, Row.IsCurrent,
                    GetPoolAccountSkin(Row.Ref.Type, Row.Ref.Name), Row.OnSelect, Row.OnRemove))
            Next
            '没有可切账户时，列表区是空的：那条分割线也别留下
            If RectAccountMenuDivider IsNot Nothing Then
                RectAccountMenuDivider.Visibility = If(PanAccountList.Children.Count > 0, Visibility.Visible, Visibility.Collapsed)
            End If
        Catch ex As Exception
            Logger.Error(ex, "刷新账号下拉列表失败")
        End Try
    End Sub

    ''' <summary>按账户类型挑切换动作（三种登录方式各走各的）。</summary>
    Private Function BuildSwitchAction(Ref As AccountRef) As Action
        Dim Name As String = Ref.Name
        Select Case Ref.Type
            Case McLoginType.Ms
                Dim Token As String = AccountPool.GetMsRefreshToken(Name)
                Return Sub() SwitchMsAccount(Name, Token)
            Case McLoginType.Legacy
                Return Sub() SwitchLegacyAccount(Name)
            Case McLoginType.Nide
                Return Sub() SwitchThirdPartyAccount("Nide", Name, AccountPool.GetThirdPartyPass("Nide", Name))
            Case McLoginType.Auth
                Return Sub() SwitchThirdPartyAccount("Auth", Name, AccountPool.GetThirdPartyPass("Auth", Name))
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>供账户池变更通知调用：不管下拉开着还是关着，立刻重建列表。</summary>
    Public Sub RefreshAccountMenuNow()
        Try
            If PanAccountMenu IsNot Nothing AndAlso PanAccountMenu.Visibility = Visibility.Visible Then
                RefreshAccountMenuAndResize()
            Else
                RefreshAccountMenu()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "刷新账户列表失败")
        End Try
    End Sub

    ''' <summary>
    ''' 重建账号列表，并把卡片高度跟上。
    ''' 列表展开时高度是固定写在 PanAccountMenu.MaxHeight 上的：增删账号后不重新量，
    ''' 新加的行会被旧的 MaxHeight 裁掉（看起来像「刚添加的账号/之前的账号不见了」）。
    ''' </summary>
    Private Sub RefreshAccountMenuAndResize()
        RefreshAccountMenu()
        Try
            If PanAccountMenu Is Nothing OrElse PanAccountMenu.Visibility <> Visibility.Visible Then Return
            Dim StartHeight As Double = Math.Max(0, PanAccountMenu.ActualHeight)
            '临时放开量自然高度，量完立刻按当前高度收回去，避免闪一帧
            PanAccountMenu.MaxHeight = Double.PositiveInfinity
            PanAccountMenu.Measure(New Size(Math.Max(1, PanAccountCard.ActualWidth - 24), Double.PositiveInfinity))
            Dim Target As Double = PanAccountMenu.DesiredSize.Height
            If Double.IsInfinity(Target) OrElse Double.IsNaN(Target) OrElse Target < 0 Then Target = StartHeight
            PanAccountMenu.MaxHeight = StartHeight
            _AccountMenuHeight = StartHeight
            AniStop("Account Menu Resize")
            AniStart({
                AaDouble(Sub(d As Object)
                             Try
                                 _AccountMenuHeight = Math.Max(0, Math.Min(Target, _AccountMenuHeight + CDbl(d)))
                                 PanAccountMenu.MaxHeight = _AccountMenuHeight
                             Catch
                             End Try
                         End Sub, Math.Max(0, Target - StartHeight), 200, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaCode(Sub()
                           PanAccountMenu.MaxHeight = Target
                           _AccountMenuHeight = Target
                       End Sub,, True)
            }, "Account Menu Resize")
        Catch ex As Exception
            Logger.Warn(ex, "调整账号列表高度失败")
        End Try
    End Sub

    ''' <summary>
    ''' 构建一行账号（头像 + 名字 + 右侧移除按钮）。
    ''' <paramref name="IsCurrent"/> 为 True 时这一行是「使用中」：名字后面挂一个小标记，
    ''' 整行不可点、也不显示删除键，避免把正在用的账户误删。
    ''' </summary>
    Private Function BuildAccountRow(Name As String, TypeText As String, IsCurrent As Boolean,
                                     SkinAddress As String, OnSelect As Action, OnRemove As Action) As FrameworkElement
        Dim Root As New Grid With {.Height = 40, .Margin = New Thickness(0, 1, 0, 1),
                                   .UseLayoutRounding = True, .SnapsToDevicePixels = True}

        Dim SelectBtn As New Button With {
            .Style = FindResource("LinkRow"),
            .Height = 40,
            .Padding = New Thickness(8, 0, 8, 0),
            .HorizontalContentAlignment = HorizontalAlignment.Stretch,
            .Cursor = If(IsCurrent, Cursors.Arrow, Cursors.Hand)
        }
        Dim Layout As New Grid
        Layout.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Layout.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Layout.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

        Dim Head As New MySkinHead With {.Width = 28, .Height = 28, .CornerRadius = 7, .VerticalAlignment = VerticalAlignment.Center}
        Head.SetSkin(SkinAddress)
        Layout.Children.Add(Head)

        Dim Info As New StackPanel With {.Margin = New Thickness(9, 0, 4, 0), .VerticalAlignment = VerticalAlignment.Center}
        Dim NameText As New TextBlock With {.Text = Name, .FontSize = 12.5, .FontWeight = FontWeights.SemiBold, .TextTrimming = TextTrimming.CharacterEllipsis}
        NameText.SetResourceReference(TextBlock.ForegroundProperty, "BrushText1")
        Info.Children.Add(NameText)
        If Not String.IsNullOrWhiteSpace(TypeText) Then
            Dim SubText As New TextBlock With {.Text = TypeText, .FontSize = 10.5, .Margin = New Thickness(0, 1, 0, 0), .TextTrimming = TextTrimming.CharacterEllipsis}
            SubText.SetResourceReference(TextBlock.ForegroundProperty, "BrushText3")
            Info.Children.Add(SubText)
        End If
        Grid.SetColumn(Info, 1)
        Layout.Children.Add(Info)

        '「使用中」小标记：放在名字右侧，切换后当场就能看出哪个账户在用
        If IsCurrent Then
            Dim Tag As New Border With {
                .CornerRadius = New CornerRadius(4),
                .Padding = New Thickness(6, 1, 6, 1),
                .Margin = New Thickness(8, 0, 2, 0),
                .VerticalAlignment = VerticalAlignment.Center}
            Tag.SetResourceReference(Border.BackgroundProperty, "BrushAccentSoft")
            Dim TagText As New TextBlock With {.Text = "使用中", .FontSize = 10}
            TagText.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush3")
            Tag.Child = TagText
            Grid.SetColumn(Tag, 2)
            Layout.Children.Add(Tag)
        End If

        SelectBtn.Content = Layout
        SelectBtn.Tag = OnSelect
        AddHandler SelectBtn.Click, AddressOf AccountRow_Click
        Root.Children.Add(SelectBtn)

        If Not IsCurrent Then
            Dim RemoveBtn As New MyIconButton With {
                .Tag = Name,
                .Height = 22,
                .Width = 22,
                .Margin = New Thickness(0, 0, 7, 0),
                .VerticalAlignment = VerticalAlignment.Center,
                .HorizontalAlignment = HorizontalAlignment.Right,
                .Logo = "F1 M 26.9166,22.1667L 37.9999,33.25L 49.0832,22.1668L 53.8332,26.9168L 42.7499,38L 53.8332,49.0834L 49.0833,53.8334L 37.9999,42.75L 26.9166,53.8334L 22.1666,49.0833L 33.25,38L 22.1667,26.9167L 26.9166,22.1667 Z"
            }
            RemoveBtn.Tag = OnRemove
            AddHandler RemoveBtn.Click, AddressOf AccountRemove_Click
            Root.Children.Add(RemoveBtn)
        End If

        Return Root
    End Function

    ''' <summary>
    ''' 账号行点击：执行该行绑定的切换动作（动作存储在 Button.Tag）。
    ''' </summary>
    Private Sub AccountRow_Click(sender As Object, e As RoutedEventArgs)
        Try
            Dim Act = TryCast(CType(sender, Button).Tag, Action)
            If Act IsNot Nothing Then Act()
        Catch ex As Exception
            Logger.Error(ex, "切换账号失败")
        End Try
    End Sub

    ''' <summary>
    ''' 账号移除键点击：执行该行绑定的移除动作（动作存储在 MyIconButton.Tag）。
    ''' </summary>
    Private Sub AccountRemove_Click(sender As Object, e As EventArgs)
        Try
            Dim Act = TryCast(CType(sender, MyIconButton).Tag, Action)
            If Act Is Nothing Then Return
            '这一行整块（头像 + 名字 + 删除按钮）就是外层的 Grid
            Dim Btn As FrameworkElement = TryCast(sender, FrameworkElement)
            Dim RowEl As FrameworkElement = If(Btn IsNot Nothing, TryCast(Btn.Parent, FrameworkElement), Nothing)
            If RowEl Is Nothing OrElse AniControlEnabled <> 0 Then
                Act()
                Return
            End If
            '先淡出 + 收高，下面的行自然补位；动画放完再改数据并重建列表（这时行已经是 0 高，重建看不出跳）
            AniStop("Account Row Remove")
            AniStart({
                AaOpacity(RowEl, -RowEl.Opacity, 150, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaHeight(RowEl, -Math.Max(1, RowEl.ActualHeight), 200, 40, New AniEaseOutFluent(AniEasePower.Middle)),
                AaCode(Sub()
                           '放到本帧动画循环之后再做数据改动与重建，避免在动画刻里增删动画组
                           Dispatcher.BeginInvoke(New Action(
                               Sub()
                                   Try
                                       Act()
                                   Catch ex As Exception
                                       Logger.Error(ex, "移除账号失败")
                                       '没删成：把刚收起来的那行恢复回来
                                       RefreshAccountMenu()
                                   End Try
                               End Sub), DispatcherPriority.Background)
                       End Sub,, True)
            }, "Account Row Remove")
        Catch ex As Exception
            Logger.Error(ex, "移除账号失败")
        End Try
    End Sub

    ''' <summary>
    ''' 获取账户池行要显示的皮肤：当前登录的那个账户用最新加载的皮肤，
    ''' 其余账户用各自记下的皮肤，都没有则回退到 Steve/Alex 兜底头像。
    ''' 不管哪条路，最终都显示账户自己的那份副本，不显示共享皮肤缓存里的文件——
    ''' 共享缓存会被「刷新皮肤」清掉或被后台重写，直接指向它有概率让头像突然消失。
    ''' </summary>
    Private Shared Function GetPoolAccountSkin(Type As McLoginType, Name As String) As String
        Try
            '离线账户共用本机选择的离线皮肤，但同样存一份副本再显示
            If Type = McLoginType.Legacy AndAlso SkinLegacy IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(SkinLegacy.Output) Then
                Dim LiveLegacy As String = SkinLegacy.Output
                '没配离线皮肤名字时（LaunchSkinType = 正版但 ID 为空、或读取失败）这里给出的是内置 Steve / Alex。
                '那是兜底头像而不是这个账户自己的头像：既不要写进记录，也不要拿它挡住已有的记录，
                '否则用户之后改了离线皮肤，账户列表里的头像也不会跟着变。
                If Not AccountSkinStore.IsBuiltinSkin(LiveLegacy) Then
                    AccountSkinStore.AccountSkinSave(Type, Name, "", "", LiveLegacy)
                    Dim LegacyCopy As String = AccountSkinStore.AccountSkinGetSkin(Type, Name)
                    If Not String.IsNullOrWhiteSpace(LegacyCopy) Then Return LegacyCopy
                    Return LiveLegacy
                End If
                Dim LegacyRecorded As String = AccountSkinStore.AccountSkinGetSkin(Type, Name)
                If Not String.IsNullOrWhiteSpace(LegacyRecorded) Then Return LegacyRecorded
                '没有记录、实时的又是内置兜底：绝不能拿这个实时值当头像——
                '它随皮肤加载器在 Steve / Alex 之间来回变，切换账号时整列头像会跟着一起闪。
                '这里改为按账户名算一个固定的兜底头像。
                Return GetAccountFallbackSkin(Name)
            End If
            '正在登录的那个账户：用刚加载出来的皮肤，并顺手记到它自己名下
            If String.Equals(GetSessionName(Type), If(Name, "").Trim(), StringComparison.OrdinalIgnoreCase) Then
                Dim Live As String = ""
                Select Case Type
                    Case McLoginType.Ms
                        If SkinMs IsNot Nothing Then Live = SkinMs.Output
                    Case McLoginType.Nide
                        If SkinNide IsNot Nothing Then Live = SkinNide.Output
                    Case McLoginType.Auth
                        If SkinAuth IsNot Nothing Then Live = SkinAuth.Output
                End Select
                If Not String.IsNullOrWhiteSpace(Live) Then
                    AccountSkinStore.AccountSkinSaveFromSession(Type, Live)
                    '优先显示副本：共享缓存下次被刷新时就不会把这个头像一起带走
                    Dim LiveCopy As String = AccountSkinStore.AccountSkinGetSkin(Type, Name)
                    If Not String.IsNullOrWhiteSpace(LiveCopy) Then Return LiveCopy
                    Return Live
                End If
            End If
            '其余账户用各自记录的头像，绝不借用别的账户的皮肤
            Dim CachedSkin As String = AccountSkinStore.AccountSkinGetSkin(Type, Name)
            If Not String.IsNullOrWhiteSpace(CachedSkin) Then Return CachedSkin
        Catch ex As Exception
            Logger.Warn(ex, "获取账户头像失败")
        End Try
        Return GetAccountFallbackSkin(Name)
    End Function

    ''' <summary>
    ''' 当前会话登录着的「账户名」（账户列表里的那一串：正版是玩家名，Nide / Auth 是登录用的邮箱，
    ''' 离线是下拉框里选中的名字）；没有登录则返回空串。
    ''' </summary>
    Public Shared Function GetSessionName(Type As McLoginType) As String
        Try
            Select Case Type
                Case McLoginType.Ms
                    Return If(Settings.Get(Of String)("CacheMsV2Name"), "").Trim()
                Case McLoginType.Nide
                    Return If(Settings.Get(Of String)("CacheNideUsername"), "").Trim()
                Case McLoginType.Auth
                    Return If(Settings.Get(Of String)("CacheAuthUsername"), "").Trim()
                Case Else
                    If FrmLaunchLeft IsNot Nothing AndAlso FrmLaunchLeft.ComboName IsNot Nothing Then
                        Return If(FrmLaunchLeft.ComboName.Text, "").Trim()
                    End If
                    Return ""
            End Select
        Catch
            Return ""
        End Try
    End Function

    Private Shared SkinNameCacheChecked As Boolean = False

    ''' <summary>
    ''' 旧版本按角色名记录过头像，角色名和别的账户名重名时会把头像串错，这里一次性清掉重记。
    ''' </summary>
    Private Shared Sub EnsureSkinNameCacheVersion()
        If SkinNameCacheChecked Then Return
        SkinNameCacheChecked = True
        Try
            If Settings.Get(Of String)("SkinNameCacheVersion") = "3" Then Return
            For Each Type As McLoginType In {McLoginType.Ms, McLoginType.Nide, McLoginType.Auth, McLoginType.Legacy}
                Dim CacheFile As String = GetSkinNameCachePath(Type)
                If IO.File.Exists(CacheFile) Then IO.File.Delete(CacheFile)
            Next
            Settings.Set("SkinNameCacheVersion", "3")
        Catch ex As Exception
            Logger.Warn(ex, "重置账户头像缓存失败")
        End Try
    End Sub

    Private Shared Function GetSkinNameCachePath(Type As McLoginType) As String
        Return PathCache & "Skin\ByName" & Type.ToString() & ".ini"
    End Function


    ''' <summary>
    ''' 依据玩家名生成确定的 Steve / Alex 头像兜底。
    ''' </summary>
    Private Shared Function GetAccountFallbackSkin(Name As String) As String
        Try
            Return PathImage & "Skins/" & McSkinSex(McLoginLegacyUuid(If(Name, ""))) & ".png"
        Catch ex As Exception
            Return PathImage & "Skins/Steve.png"
        End Try
    End Function

    ''' <summary>上一次账户胶囊脉冲的时间戳，连续切换时只保留第一次反馈。</summary>
    Private _LastAccountPulseTick As Long = 0

    ''' <summary>账户切换反馈：账户胶囊做一次轻微缩放脉冲。</summary>
    Private Sub PulseAccountCapsule()
        Try
            If BtnAccount Is Nothing Then Return
            '切换成功后的刷新也会调到这里，和点击瞬间那一次只播一个。
            '重复调用必须先直接返回：不能先 AniStop / 复位缩放，否则正版账号秒切时
            '紧接着的 RefreshAccountUi() 会把刚启动的弹跳动画当场掐掉。
            Dim NowTick As Long = GetTimeMs()
            If NowTick - _LastAccountPulseTick < 420 Then Return
            _LastAccountPulseTick = NowTick
            BtnAccount.RenderTransformOrigin = New Point(0.5, 0.5)
            If Not TypeOf BtnAccount.RenderTransform Is ScaleTransform Then
                BtnAccount.RenderTransform = New ScaleTransform(1, 1)
            End If
            AniStop("Account Capsule Pulse")
            '缩放动画是相对当前值的，动画被打断时缩放会残留，必须复位回 1，否则每切换一次账户就变大一点
            Dim PulseScale As ScaleTransform = DirectCast(BtnAccount.RenderTransform, ScaleTransform)
            PulseScale.ScaleX = 1
            PulseScale.ScaleY = 1
            AniStart({
                AaScaleTransform(BtnAccount, -0.05, 90, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaScaleTransform(BtnAccount, 0.08, 200, 90, New AniEaseOutBack(AniEasePower.Weak)),
                AaScaleTransform(BtnAccount, -0.03, 120, 290, New AniEaseOutFluent(AniEasePower.Weak))
            }, "Account Capsule Pulse")
        Catch ex As Exception
            Logger.Warn(ex, "账户卡反馈动画失败")
        End Try
    End Sub

    ''' <summary>
    ''' 切换正版账号：复用微软登录加载器，用该账号的 RefreshToken 换取新 AccessToken。
    ''' </summary>
    ''' <summary>
    ''' 切换账户前，先把「当前账户」正在显示的头像存进它自己的记录。
    ''' 切走之后它不再是登录中的账户，只能靠历史记录显示头像；记录缺失就会掉成默认头像。
    ''' </summary>
    Private Sub SnapshotCurrentAccountSkin()
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref Is Nothing Then Ref = AccountPool.GetDefaultAccount()
            If Ref Is Nothing Then Return
            Dim Skin As String = GetPoolAccountSkin(Ref.Type, Ref.Name)
            If String.IsNullOrWhiteSpace(Skin) OrElse Not IO.File.Exists(Skin) Then Return
            '兜底的 Steve/Alex 不算真头像，别写进记录
            If String.Equals(Skin, GetAccountFallbackSkin(Ref.Name), StringComparison.OrdinalIgnoreCase) Then Return
            AccountSkinStore.AccountSkinSave(Ref.Type, Ref.Name, "", "", Skin)
        Catch ex As Exception
            Logger.Warn(ex, "保存当前账户头像失败")
        End Try
    End Sub
    ''' <summary>
    ''' 切换正版账号。分两条路：
    ''' <para/>① 这个账户的 Minecraft 令牌还在缓存里且没过期 → 直接把令牌套上去，一次网络请求都不发，
    ''' 切过去是瞬时的（以前无论什么情况都要重走六次串行请求，所以每次切换都要干等好几秒）；
    ''' <para/>② 没有可用令牌 → 才走完整登录链路，期间先把界面刷成新账户，不让用户以为没点上。
    ''' </summary>
    Private Sub SwitchMsAccount(Name As String, Token As String)
        Try
            CloseAccountMenu()
            SnapshotCurrentAccountSkin() '先把当前账户的头像存好
            PulseAccountCapsule() '点了就给反馈，不等登录结果
            Dim Ref As New AccountRef With {.Type = McLoginType.Ms, .Name = Name}
            AccountPool.SetVersionAccount(Ref)
            '先按「已经切过去了」刷新界面：账户胶囊、列表里的「使用中」、启动按钮立刻变
            RefreshAccountMenu()
            RefreshHomeInfo()
            RefreshLaunchButtonText() '换了账号：别人开的游戏不该再显示「关闭游戏」

            '① 秒切：缓存里有还能用的令牌（而且得是绑定了玩家档案的令牌，否则进服务器会提示无效会话）
            Dim Cached = MsTokenCache.TryGetToken(Name)
            If MsTokenCache.IsTokenUsable(Cached) AndAlso Not String.IsNullOrWhiteSpace(Cached.Uuid) AndAlso
               MsTokenCache.CanReuseToken(Cached.AccessToken, Cached.Uuid) Then
                ApplyMsToken(Name, Cached)
                RefreshAccountUi()
                Hint($"已切换到 {Name}", HintType.Green, Key:=AccountSwitchHintKey)
                '只剩不到 15 分钟：后台悄悄续一次，用户看不到任何等待
                If Cached.ExpiresAt - GetUnixTimestampUtc() < 15 * 60 Then RefreshMsTokenInBackground(Name, Token)
                Return
            End If

            If String.IsNullOrWhiteSpace(Token) Then
                Hint("该账号缺少登录令牌，无法切换", HintType.Red)
                Return
            End If

            '② 老老实实登录
            RunInNewThread(
            Sub()
                Try
                    McLoginMsLoader.WaitForExit(New McLoginMs With {.OAuthRefreshToken = Token, .UserName = Name}, IsForceRestart:=True)
                    RunInUi(
                    Sub()
                        Try
                            RefreshAccountMenu()
                            RefreshHomeInfo()
                            RefreshLaunchButtonText()
                            RestartSkinLoader(McLoginType.Ms) '强制刷新新账号皮肤头像
                            Hint($"已切换到 {Name}", HintType.Green, Key:=AccountSwitchHintKey)
                        Catch ex As Exception
                            Logger.Error(ex, "切换正版账号后刷新失败")
                        End Try
                    End Sub)
                Catch ex As Exception
                    If Not ex.IsCanceled Then
                        Logger.Error(ex, $"切换正版账号失败（{Name}）", LogBehavior.Toast)
                    End If
                End Try
            End Sub, "Ms Switch Account")
        Catch ex As Exception
            Logger.Error(ex, "切换正版账号失败")
        End Try
    End Sub

    ''' <summary>把缓存里的令牌套到「当前正版登录」上，不联网。</summary>
    Private Sub ApplyMsToken(Name As String, E As MsTokenCache.TokenEntry)
        Try
            Settings.Set("LoginType", McLoginType.Ms)
            Settings.Set("CacheMsV2OAuthRefresh", AccountPool.GetMsRefreshToken(Name))
            Settings.Set("CacheMsV2Access", E.AccessToken)
            Settings.Set("CacheMsV2Uuid", E.Uuid)
            Settings.Set("CacheMsV2Name", Name)
            Settings.Set("CacheMsV2ProfileJson", E.ProfileJson)
            Settings.Set("CacheMsV2Expires", E.ExpiresAt)
            RestartSkinLoader(McLoginType.Ms)
        Catch ex As Exception
            Logger.Warn(ex, "套用正版令牌失败")
        End Try
    End Sub

    ''' <summary>后台续一次正版令牌（快过期时用），失败也不打扰用户。</summary>
    Private Sub RefreshMsTokenInBackground(Name As String, Token As String)
        If String.IsNullOrWhiteSpace(Token) Then Return
        RunInNewThread(
        Sub()
            Try
                McLoginMsLoader.WaitForExit(New McLoginMs With {.OAuthRefreshToken = Token, .UserName = Name}, IsForceRestart:=True)
            Catch ex As Exception
                Logger.Warn(ex, $"后台续期正版令牌失败（{Name}）")
            End Try
        End Sub, "Ms Token Renew")
    End Sub

    ''' <summary>
    ''' 切换离线账号：复用离线用户名下拉框的选中项。
    ''' </summary>
    Private Sub SwitchLegacyAccount(Name As String)
        Try
            CloseAccountMenu()
            SnapshotCurrentAccountSkin()
            PulseAccountCapsule() '点了就给反馈
            AccountPool.SetVersionAccount(New AccountRef With {.Type = McLoginType.Legacy, .Name = Name})
            If ComboName IsNot Nothing Then
                '离线用户名下拉框不可编辑，只能通过选中列表项来切换
                ReloadLegacyName(False)
                Dim FoundItem As Object = Nothing
                For Each Item In ComboName.Items
                    If Item IsNot Nothing AndAlso String.Equals(Item.ToString(), Name, StringComparison.OrdinalIgnoreCase) Then
                        FoundItem = Item
                        Exit For
                    End If
                Next
                ComboName.SelectedItem = If(FoundItem, Name)
            End If
            RestartSkinLoader(McLoginType.Legacy)
            RefreshAccountMenu() '列表里的「使用中」当场换到这一行
            RefreshHomeInfo()
            RefreshLaunchButtonText() '换了账号：别人开的游戏不该再显示「关闭游戏」
            Hint($"已切换到离线账号 {Name}", HintType.Green, Key:=AccountSwitchHintKey)
        Catch ex As Exception
            Logger.Error(ex, "切换离线账号失败")
        End Try
    End Sub

    ''' <summary>
    ''' 切换第三方账号：回填到对应登录页并展开，由用户点击「登录」完成校验。
    ''' </summary>
    Private Sub SwitchThirdPartyAccount(Token As String, Name As String, Pass As String)
        Try
            CloseAccountMenu()
            SnapshotCurrentAccountSkin()
            PulseAccountCapsule() '点了就给反馈
            Dim Ref As New AccountRef With {.Type = If(Token = "Nide", McLoginType.Nide, McLoginType.Auth), .Name = Name}
            AccountPool.SetVersionAccount(Ref)
            RefreshAccountMenu()
            RefreshHomeInfo()
            RefreshLaunchButtonText() '换了账号：别人开的游戏不该再显示「关闭游戏」

            '真正登录这个账户：登录成功后皮肤会按这个账户重新加载，头像也就跟着对了，
            '不用先启动一次游戏
            RunInNewThread(
            Sub()
                Try
                    Dim LoginData As McLoginData = AccountPool.ResolveLoginData(Ref)
                    If LoginData Is Nothing Then Throw New Exception("无法解析该账户的登录信息")
                    McLoginLoader.WaitForExit(LoginData, IsForceRestart:=True)
                    RunInUi(Sub()
                                RestartSkinLoader(Ref.Type) '用新账户的角色重新取一次皮肤
                                RefreshAccountUi()
                                Hint($"已切换到 {Name}", HintType.Green, Key:=AccountSwitchHintKey)
                            End Sub)
                Catch ex As Exception
                    If Not ex.IsCanceled Then Logger.Error(ex, $"切换账户失败（{Name}）", LogBehavior.Toast)
                End Try
            End Sub, "ThirdParty Switch Account")
        Catch ex As Exception
            Logger.Error(ex, "切换第三方账号失败")
        End Try
    End Sub

    ''' <summary>
    ''' 移除账号：存储与删除统一交给 <see cref="AccountPool.Remove"/>（忽略大小写、重复项一并清掉），
    ''' 这里只负责把登录页上那份列表同步过去，然后重建账户列表。
    ''' </summary>
    Private Sub RemoveAccount(Name As String, Type As McLoginType)
        Try
            Dim Ref As New AccountRef With {.Type = Type, .Name = Name}
            If Not AccountPool.Remove(Ref) Then Return
            Select Case Type
                Case McLoginType.Ms
                    If FrmLoginMs IsNot Nothing AndAlso FrmLoginMs.ComboAccounts IsNot Nothing Then
                        Dim Target As Object = Nothing
                        For Each It As Object In FrmLoginMs.ComboAccounts.Items
                            If TypeOf It Is MyListItem AndAlso
                               String.Equals(CType(It, MyListItem).Title, Name, StringComparison.OrdinalIgnoreCase) Then
                                Target = It
                                Exit For
                            End If
                        Next
                        If Target IsNot Nothing Then
                            If FrmLoginMs.ComboAccounts.SelectedItem Is Target Then FrmLoginMs.ComboAccounts.SelectedIndex = 0
                            FrmLoginMs.ComboAccounts.Items.Remove(Target)
                        End If
                    End If
                Case McLoginType.Legacy
                    ReloadLegacyName(False)
                Case Else
                    Dim KeyList = AccountPool.GetThirdPartyNames(Type)
                    Dim ValueList = KeyList.Select(Function(N) AccountPool.GetThirdPartyPass(Type.ToString(), N)).ToList()
                    Select Case Type
                        Case McLoginType.Nide
                            If FrmLoginNide IsNot Nothing AndAlso FrmLoginNide.ComboName IsNot Nothing Then
                                FrmLoginNide.ComboName.ItemsSource = KeyList
                                FrmLoginNide.ComboName.Text = If(KeyList.Any, KeyList(0), "")
                                FrmLoginNide.TextPass.Password = If(ValueList.Any, ValueList(0), "")
                            End If
                        Case McLoginType.Auth
                            If FrmLoginAuth IsNot Nothing AndAlso FrmLoginAuth.ComboName IsNot Nothing Then
                                FrmLoginAuth.ComboName.ItemsSource = KeyList
                                FrmLoginAuth.ComboName.Text = If(KeyList.Any, KeyList(0), "")
                                FrmLoginAuth.TextPass.Password = If(ValueList.Any, ValueList(0), "")
                            End If
                    End Select
            End Select
            RefreshAccountMenuAndResize()
            RefreshHomeInfo()
        Catch ex As Exception
            Logger.Error(ex, "移除账号失败")
        End Try
    End Sub

#End Region

#Region "游玩日历与洞察"

    Private DisplayMonth As Date = New Date(Date.Now.Year, Date.Now.Month, 1)
    Private SelectedDay As Date = Date.Now.Date
    Private LastPlayLogVersion As Integer = -1
    Private LastCalendarMonth As Date = Date.MinValue
    Private LastSelectedDay As Date = Date.MinValue
    Private ReadOnly CalendarDayCells As New Dictionary(Of Date, Button)
    ''' <summary>
    ''' 当前这套日历格子。它不写在 XAML 里，而是由 <see cref="EnsureCalendarPanel"/> 动态创建——
    ''' 切换月份时要把新旧两套同时放进裁剪容器里滑动，固定控件做不到这一点。
    ''' </summary>
    Private PanCalDays As UniformGrid = Nothing
    Private ReadOnly CalendarSelectionTimer As New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(180)}
    Private CalendarSelectionTimerHooked As Boolean

    ''' <summary>刷新「日历」与「游玩洞察」模块。</summary>
    ''' <param name="Force">忽略缓存强制重建（例如实例列表刚加载完，图标要从占位图换成真实图标）。</param>
    ''' <param name="SkipDayList">跳过下方「当日游玩」列表的重建（点日期时已经先刷过一次，避免重建两遍闪一下）。</param>
    Public Sub RefreshPlayStats(Optional Force As Boolean = False, Optional SkipDayList As Boolean = False)
        Try
            '注意不能因为 PanCalDays 为空就直接返回：切换月份动画期间旧容器刚被搬走，
            '此时它正好是空的，但页面本身是好的。真正的判断是「裁剪容器在不在」。
            If PanCalSlide Is Nothing Then Return
            Dim V = PlayLogModule.PlayLogVersion
            Dim HasCells As Boolean = PanCalDays IsNot Nothing AndAlso PanCalDays.Children.Count > 0
            If Not Force AndAlso V = LastPlayLogVersion AndAlso DisplayMonth = LastCalendarMonth AndAlso SelectedDay = LastSelectedDay AndAlso HasCells Then Return
            LastPlayLogVersion = V
            LastCalendarMonth = DisplayMonth
            LastSelectedDay = SelectedDay
            BuildCalendar(SkipDayList)
            BuildInsights()
            '实例列表可能还没加载完，图标先占位；这里开始短周期重试，列表就绪后自动换成真实图标
            EnsureInstanceLogosSettled()
        Catch ex As Exception
            Logger.Warn(ex, "刷新游玩统计失败")
        End Try
    End Sub

    ''' <summary>
    ''' 换主题后重建日历与洞察：日历里每天的热度色块是按主题强调色算好再填进去的，
    ''' 不重建就会一直停在旧颜色上（以前必须点一下日期才会更新）。
    ''' </summary>
    Public Sub RefreshThemeColors()
        Try
            LastPlayLogVersion = -1 '强制重建，不吃「同一天同一月就不重建」的缓存
            RefreshPlayStats(True)
        Catch ex As Exception
            Logger.Warn(ex, "刷新主页配色失败")
        End Try
    End Sub

    Private Sub BtnCalPrev_Click() Handles BtnCalPrev.Click
        CalendarSelectionTimer.Stop()
        SwitchCalendarMonth(-1)
    End Sub

    Private Sub BtnCalNext_Click() Handles BtnCalNext.Click
        CalendarSelectionTimer.Stop()
        SwitchCalendarMonth(1)
    End Sub

    ''' <summary>
    ''' 切换月份，带左右滑动动画。
    ''' <paramref name="Direction"/>：-1 上一月、1 下一月。
    ''' <para/>要的是「翻页」：旧内容往一侧滑走的同时，新内容从另一侧滑进来，
    ''' 两者在同一段时间里一起动，而不是先淡出、停一下、再淡入。
    ''' <para/>做法：把旧日历抓成一张快照盖在原位让它滑走，
    ''' 同时把真日历换成新月份、放到另一侧滑进来。
    ''' </summary>
    Private Sub SwitchCalendarMonth(Direction As Integer)
        Dim Target = If(Direction < 0, DisplayMonth.AddMonths(-1), DisplayMonth.AddMonths(1))
        Try
            If AniControlEnabled <> 0 OrElse PanCalSlide Is Nothing OrElse PanCalDays Is Nothing Then
                DisplayMonth = Target
                RefreshPlayStats(True)
                Return
            End If
            AniStop("Calendar Month Slide")
            Dim Snap As FrameworkElement = FreezeCalendarSnapshot(PanCalDays)
            '下一月（Direction=1）：旧内容往左滑走，新内容从右边进来；上一月反过来。
            '所以旧内容滑向 -Slide，新内容起点是 +Slide。
            Dim Slide As Double = Math.Max(60, PanCalClip.ActualWidth) * Direction
            '真日历换成新月份，先挪到侧边
            DisplayMonth = Target
            RefreshPlayStats(True)
            If PanCalDays Is Nothing Then
                RemoveCalendarSnapshot(Snap)
                Return
            End If
            PanCalDays.RenderTransform = New TranslateTransform(Slide, 0)
            Dim Anims As New List(Of AniData)
            If Snap IsNot Nothing Then
                Anims.Add(AaTranslateX(Snap, -Slide, 250, , New AniEaseOutFluent(AniEasePower.Middle)))
            End If
            Anims.Add(AaTranslateX(PanCalDays, -Slide, 250, , New AniEaseOutFluent(AniEasePower.Middle)))
            Anims.Add(AaCode(Sub()
                                 Try
                                     RemoveCalendarSnapshot(Snap)
                                     If PanCalDays IsNot Nothing Then
                                         Dim T = TryCast(PanCalDays.RenderTransform, TranslateTransform)
                                         If T IsNot Nothing Then T.X = 0
                                     End If
                                 Catch ex As Exception
                                     Logger.Warn(ex, "清理日历切换快照失败")
                                 End Try
                             End Sub, 250, True))
            AniStart(Anims.ToArray(), "Calendar Month Slide")
        Catch ex As Exception
            Logger.Warn(ex, "切换日历月份失败")
            DisplayMonth = Target
            RefreshPlayStats(True)
        End Try
    End Sub

    ''' <summary>
    ''' 把日历冻结成一张覆盖在原位的快照，用于滑动动画的「上一页」。
    ''' <para/>必须用 RenderTargetBitmap 真正抓一份像素：VisualBrush 是「活的」，
    ''' 源控件内容一变它也跟着变，而我们紧接着就要重建同一个控件。
    ''' </summary>
    Private Function FreezeCalendarSnapshot(Source As FrameworkElement) As FrameworkElement
        Try
            If Source Is Nothing OrElse PanCalSlide Is Nothing Then Return Nothing
            Dim W As Double = Source.ActualWidth
            Dim H As Double = Source.ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
            Dim Bmp As New RenderTargetBitmap(CInt(W), CInt(H), 96, 96, PixelFormats.Pbgra32)
            Bmp.Render(Source)
            Bmp.Freeze()
            Dim Overlay As New Border With {
                .Width = W, .Height = H,
                .HorizontalAlignment = HorizontalAlignment.Left,
                .VerticalAlignment = VerticalAlignment.Top,
                .IsHitTestVisible = False,
                .RenderTransform = New TranslateTransform(0, 0),
                .Background = New ImageBrush(Bmp) With {.Stretch = Stretch.None, .AlignmentX = AlignmentX.Left, .AlignmentY = AlignmentY.Top}
            }
            PanCalSlide.Children.Add(Overlay)
            Return Overlay
        Catch ex As Exception
            Logger.Warn(ex, "创建日历快照失败")
            Return Nothing
        End Try
    End Function

    Private Sub RemoveCalendarSnapshot(Overlay As FrameworkElement)
        Try
            If Overlay Is Nothing OrElse PanCalSlide Is Nothing Then Return
            PanCalSlide.Children.Remove(Overlay)
        Catch
        End Try
    End Sub

    ''' <summary>日期选中时先让旧边框淡出、新边框缩放淡入，再重建日历内容。</summary>
    Private Sub SelectDay(D As Date)
        D = D.Date
        If D = SelectedDay Then Return

        Dim OldDay As Date = SelectedDay
        Dim OldCell As Button = Nothing
        Dim NewCell As Button = Nothing
        CalendarDayCells.TryGetValue(OldDay, OldCell)
        CalendarDayCells.TryGetValue(D, NewCell)
        SelectedDay = D

        If NewCell Is Nothing Then
            RefreshPlayStats(Force:=True)
            Return
        End If

        PreviewCalendarCellSelection(NewCell)
        If OldCell IsNot Nothing Then AnimateCalendarRing(OldCell, False)
        AnimateCalendarRing(NewCell, True)

        '下方「当日游玩」立刻换成新的一天。
        '以前这一步是在 180ms 的日历重建计时器里一起做的，看着就是「点了日期，下面过一会才变」；
        '列表只依赖选中日期和已有的游玩记录（LoadSessions 有缓存），当场刷一遍没有代价。
        Try
            BuildDayList(PlayLogModule.LoadSessions())
        Catch ex As Exception
            Logger.Warn(ex, "刷新当日游玩列表失败")
        End Try

        If Not CalendarSelectionTimerHooked Then
            AddHandler CalendarSelectionTimer.Tick, AddressOf CalendarSelectionTimer_Tick
            CalendarSelectionTimerHooked = True
        End If
        CalendarSelectionTimer.Stop()
        CalendarSelectionTimer.Start()
    End Sub

    Private Sub CalendarSelectionTimer_Tick()
        CalendarSelectionTimer.Stop()
        '列表已经刷过了，这里只补日历格子的选中态重建
        RefreshPlayStats(Force:=True, SkipDayList:=True)
    End Sub

    ''' <summary>点击后立刻把新日期按钮的描边切到选中样式；稍后重建时会再按正式状态生成。</summary>
    Private Sub PreviewCalendarCellSelection(Cell As Button)
        Dim Txt As TextBlock = TryCast(Cell.Content, TextBlock)
        If Txt Is Nothing Then Return

        Txt.FontWeight = FontWeights.Bold
        Cell.BorderThickness = New Thickness(1.8)
        Cell.Tag = "sel"
        '描边颜色只看格子自己有多深：深色块用加深后的主题绿，浅色块用主题绿。
        '底色一律不动，热度色块该是什么色还是什么色。
        If CalendarCellUsesWhiteInk(Cell) Then
            Txt.Foreground = Brushes.White
            Cell.SetResourceReference(Border.BorderBrushProperty, "ColorBrush2")
        Else
            Txt.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush3")
            Cell.SetResourceReference(Border.BorderBrushProperty, "ColorBrush3")
        End If
    End Sub

    Private Function CalendarCellUsesWhiteInk(Cell As Button) As Boolean
        Dim BackgroundBrush As SolidColorBrush = TryCast(Cell.Background, SolidColorBrush)
        Return BackgroundBrush IsNot Nothing AndAlso BackgroundBrush.Color.A >= 128
    End Function

    Private Sub AnimateCalendarRing(Cell As Button, Entering As Boolean)
        If Cell Is Nothing Then Return
        Dim Ring As Border = Nothing
        Dim Scale As ScaleTransform = Nothing
        Try
            Cell.ApplyTemplate()
            Ring = TryCast(Cell.Template.FindName("Ring", Cell), Border)
            If Ring Is Nothing Then Return

            '模板里不再放共享的 ScaleTransform：WPF 会冻结它，直接修改会抛 InvalidOperationException。
            Scale = TryCast(Ring.RenderTransform, ScaleTransform)
            If Scale Is Nothing OrElse Scale.IsFrozen Then
                Scale = New ScaleTransform(1, 1)
                Ring.RenderTransform = Scale
            End If

            If Entering Then
                '鼠标点击时悬浮边框已经显示在格子上。若再从透明和缩小状态播放进入动画，
                '用户会先看到浅色边框消失，再看到选中边框弹出来。这里保持描边连续可见，
                '只让它从略大的尺寸轻微收拢；非悬浮场景才使用完整的淡入缩放动画。
                If Cell.IsMouseOver Then
                    Ring.Opacity = 1
                    Scale.ScaleX = 1.025
                    Scale.ScaleY = 1.025
                    AniStart({
                        AaScaleTransform(Ring, -0.025, 130, 0, New AniEaseOutFluent(AniEasePower.Weak))
                    }, "Calendar Ring Settle " & Cell.GetHashCode())
                Else
                    Ring.Opacity = 0
                    Scale.ScaleX = 0.74
                    Scale.ScaleY = 0.74
                    AniStart({
                        AaOpacity(Ring, 1, 170, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                        AaScaleTransform(Ring, 1 - 0.74, 170, 0, New AniEaseOutBack(AniEasePower.Weak))
                    }, "Calendar Ring In " & Cell.GetHashCode())
                End If
            Else
                Ring.Opacity = 1
                Scale.ScaleX = 1
                Scale.ScaleY = 1
                AniStart({
                    AaOpacity(Ring, -1, 130, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                    AaScaleTransform(Ring, 0.74 - 1, 130, 0, New AniEaseOutFluent(AniEasePower.Weak))
                }, "Calendar Ring Out " & Cell.GetHashCode())
            End If
        Catch ex As Exception
            '动画只是反馈，不能因为模板冻结或资源状态异常把整个主页拖崩。
            Logger.Warn(ex, "播放日历选中动画失败")
            Try
                If Ring IsNot Nothing Then
                    Ring.Opacity = 1
                    Dim CurrentScale As ScaleTransform = TryCast(Ring.RenderTransform, ScaleTransform)
                    If CurrentScale Is Nothing OrElse CurrentScale.IsFrozen Then
                        Ring.RenderTransform = New ScaleTransform(1, 1)
                    Else
                        CurrentScale.ScaleX = 1
                        CurrentScale.ScaleY = 1
                    End If
                End If
            Catch
            End Try
        End Try
    End Sub
    Private Function GetAccentColor() As Color
        Try
            Dim B = TryCast(TryFindResource("ColorBrush3"), SolidColorBrush)
            If B IsNot Nothing Then Return B.Color
        Catch
        End Try
        Return Colors.Green
    End Function

    ''' <summary>
    ''' 取得当前要用的日历格子容器；没有就新建一个挂进 PanCalSlide。
    ''' <para/>PanCalSlide 里同一时刻可能有两套格子（切换月份动画中新旧并排），
    ''' 这里返回的是「当前这套」——最后加进去的那个。
    ''' </summary>
    Private Function EnsureCalendarPanel() As UniformGrid
        If PanCalDays IsNot Nothing AndAlso PanCalDays.Parent Is PanCalSlide Then Return PanCalDays
        Dim Grid As New UniformGrid With {.Rows = 6, .Columns = 7, .RenderTransform = New TranslateTransform(0, 0)}
        PanCalDays = Grid
        PanCalSlide.Children.Add(Grid)
        Return Grid
    End Function

    Private Sub BuildCalendar(Optional SkipDayList As Boolean = False)
        LabCalMonth.Text = DisplayMonth.ToString("yyyy年M月")
        '日历格子是动态建的：切换月份时要把新旧两套同时放进裁剪容器里滑动，
        '所以不能固定写在 XAML 里，得能随时换一个新的 UniformGrid。
        If PanCalSlide Is Nothing Then Return
        Dim Grid As UniformGrid = EnsureCalendarPanel()
        Grid.Children.Clear()
        Grid.RenderTransform = New TranslateTransform(0, 0)
        Grid.Opacity = 1
        '星期表头
        PanCalWeek.Children.Clear()
        For Each W As String In {"一", "二", "三", "四", "五", "六", "日"}
            Dim T As New TextBlock With {.Text = W, .FontSize = 11.5, .HorizontalAlignment = HorizontalAlignment.Center, .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(2)}
            T.SetResourceReference(TextBlock.ForegroundProperty, "BrushText3")
            PanCalWeek.Children.Add(T)
        Next
        '汇总每日分钟数
        Dim Sessions = PlayLogModule.LoadSessions()
        Dim DayMinutes As New Dictionary(Of Long, Integer)
        For Each S In Sessions
            Dim Key = S.StartTime.Date.Ticks
            DayMinutes(Key) = If(DayMinutes.ContainsKey(Key), DayMinutes(Key), 0) + CInt((S.EndTime - S.StartTime).TotalMinutes)
        Next
        '首格日期（周一开头）
        Dim Offset = (CInt(DisplayMonth.DayOfWeek) + 6) Mod 7
        Dim FirstDay = DisplayMonth.AddDays(-Offset)
        Dim Accent = GetAccentColor()
        '样式只查一次：42 个格子各查一遍资源字典没有意义
        Dim CellStyle As Style = TryCast(FindResource("CalDayCell"), Style)
        Grid.Children.Clear()
        CalendarDayCells.Clear()
        For i As Integer = 0 To 41
            Dim D = FirstDay.AddDays(i)
            If D.Month <> DisplayMonth.Month Then
                Grid.Children.Add(New Border With {.Height = 34, .Margin = New Thickness(2), .Background = Nothing})
                Continue For
            End If
            Dim Minutes As Integer = If(DayMinutes.ContainsKey(D.Ticks), DayMinutes(D.Ticks), 0)
            Dim Cell As New Button With {.Style = CellStyle, .Height = 34, .Margin = New Thickness(2), .Padding = New Thickness(0), .HorizontalContentAlignment = HorizontalAlignment.Center}
            Dim Txt As New TextBlock With {.Text = D.Day.ToString, .FontSize = 12.5, .VerticalAlignment = VerticalAlignment.Center, .HorizontalAlignment = HorizontalAlignment.Center}
            '热度背景
            Dim Op As Double = 0
            If Minutes > 0 Then
                If Minutes < 15 Then
                    Op = 0.16
                ElseIf Minutes < 60 Then
                    Op = 0.32
                ElseIf Minutes < 120 Then
                    Op = 0.5
                ElseIf Minutes < 240 Then
                    Op = 0.7
                Else
                    Op = 0.92
                End If
                Cell.Background = New SolidColorBrush(Color.FromArgb(CByte(Op * 255), Accent.R, Accent.G, Accent.B))
            End If
            '描边：浅色块用主题绿，深色块用更深的绿（ColorBrush2）。
            '深色块本身已经接近主题绿，再拿主题绿描边就糊成一片，看着像框消失了。
            If Op >= 0.5 Then
                Cell.SetResourceReference(Border.BorderBrushProperty, "ColorBrush2")
            Else
                Cell.SetResourceReference(Border.BorderBrushProperty, "ColorBrush3")
            End If
            '选中的日期用同一圈描边表示（Tag 控制模板里的 Ring），不再往内容里塞额外的 Border，
            '避免悬浮时出现「两层框」或框与热度色块尺寸不一致
            If D = SelectedDay Then
                Txt.FontWeight = FontWeights.Bold
                Cell.BorderThickness = New Thickness(1.8)
                If Op >= 0.5 Then
                    Txt.Foreground = Brushes.White
                    Cell.Tag = "sel"
                Else
                    Txt.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush3")
                    Cell.Tag = "sel"
                End If
            Else
                Cell.BorderThickness = New Thickness(0)
                If Op >= 0.5 Then
                    Txt.Foreground = Brushes.White
                Else
                    Txt.SetResourceReference(TextBlock.ForegroundProperty, "BrushText1")
                End If
            End If
            Cell.Content = Txt
            Dim DayDate = D
            AddHandler Cell.Click, Sub() SelectDay(DayDate)
            CalendarDayCells(DayDate) = Cell
            Grid.Children.Add(Cell)
        Next
        If Not SkipDayList Then BuildDayList(Sessions)
    End Sub

    Private Sub BuildDayList(Sessions As List(Of PlayLogModule.PlaySession))
        PanCalDayList.Children.Clear()
        ClearInstanceLogoTargets()
        '标题只放日期：有记录时下面是版本列表，没记录时下面写一句"这天没有游玩"，不用再拼"你游玩了："这种半截话
        LabCalDayTitle.Text = $"{SelectedDay.Month}月{SelectedDay.Day}日"
        Dim Total As New Dictionary(Of String, Long)(StringComparer.OrdinalIgnoreCase)
        Dim ShowNames As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each S In Sessions
            If S.StartTime.Date = SelectedDay Then
                Dim Key As String = PlayLogModule.GetSessionKey(S)
                If String.IsNullOrWhiteSpace(Key) OrElse Key = "n:" Then Continue For
                Total(Key) = If(Total.ContainsKey(Key), Total(Key), 0) + S.DurationSeconds
                '显示版本当前的名字：版本改名后这里也跟着变
                ShowNames(Key) = PlayLogModule.GetSessionDisplayName(S)
            End If
        Next
        If Not Total.Any Then
            '没有记录：占住同一行高度（模块高度不变），用一句自然的灰字说明
            Dim T As New TextBlock With {.Text = "这天没有游玩", .FontSize = 12, .Height = 40,
                                         .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(2, 0, 0, 0)}
            T.SetResourceReference(TextBlock.ForegroundProperty, "BrushText3")
            PanCalDayList.Children.Add(T)
            ResetCalDayScroll()
            Return
        End If
        For Each Kvp In Total.OrderByDescending(Function(k) k.Value)
            Dim ShowName As String = ""
            If Not ShowNames.TryGetValue(Kvp.Key, ShowName) Then ShowName = "未知版本"
            PanCalDayList.Children.Add(BuildPlayRow(ShowName, Kvp.Value))
        Next
        ResetCalDayScroll()
    End Sub

    ''' <summary>「当日游玩」区域回到第一条记录（避免切换日期后还停在旧的滚动位置）。</summary>
    Private Sub ResetCalDayScroll()
        Try
            If PanCalDayScroll IsNot Nothing Then PanCalDayScroll.ScrollToVerticalOffset(0)
        Catch ex As Exception
            Logger.Warn(ex, "重置当日游玩滚动失败")
        End Try
    End Sub

    ''' <summary>光标在「当日游玩」区域时，滚轮一次翻一个版本；模块高度固定为一行。</summary>
    Private Sub PanCalDayArea_MouseWheel(sender As Object, e As MouseWheelEventArgs)
        Try
            If PanCalDayScroll Is Nothing Then Return
            Dim StepH As Double = 36
            If PanCalDayList.Children.Count > 0 Then
                Dim Fe = TryCast(PanCalDayList.Children(0), FrameworkElement)
                If Fe IsNot Nothing AndAlso Fe.ActualHeight > 1 Then StepH = Fe.ActualHeight
            End If
            Dim Target As Double = PanCalDayScroll.VerticalOffset - Math.Sign(e.Delta) * StepH
            Target = Math.Max(0, Math.Min(PanCalDayScroll.ScrollableHeight, Target))
            PanCalDayScroll.ScrollToVerticalOffset(Target)
            e.Handled = True
        Catch ex As Exception
            Logger.Warn(ex, "滚动当日游玩记录失败")
        End Try
    End Sub

    Private Function BuildPlayRow(Name As String, Seconds As Long) As FrameworkElement
        '高度与「当日游玩」区域一致（40），保证一次只露出一行、不会看到下一条的边缘
        Dim Row As New Grid With {.Height = 40, .Margin = New Thickness(2, 0, 2, 0)}
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Dim Icon As New Border With {.Width = 30, .Height = 30, .CornerRadius = New CornerRadius(7), .ClipToBounds = True, .VerticalAlignment = VerticalAlignment.Center}
        Dim Ico As New MyImage With {.Stretch = Stretch.UniformToFill}
        Icon.Child = Ico
        SetInstanceLogo(Ico, Name)
        Row.Children.Add(Icon)
        Dim Info As New StackPanel With {.Margin = New Thickness(10, 0, 0, 0), .VerticalAlignment = VerticalAlignment.Center}
        Dim N As New TextBlock With {.Text = Name, .FontSize = 12.5, .FontWeight = FontWeights.SemiBold, .TextTrimming = TextTrimming.CharacterEllipsis}
        N.SetResourceReference(TextBlock.ForegroundProperty, "BrushText1")
        Info.Children.Add(N)
        Dim D As New TextBlock With {.Text = FormatDuration(Seconds), .FontSize = 11.5, .Margin = New Thickness(0, 1, 0, 0)}
        D.SetResourceReference(TextBlock.ForegroundProperty, "BrushText3")
        Info.Children.Add(D)
        Grid.SetColumn(Info, 1)
        Row.Children.Add(Info)
        Return Row
    End Function

    ''' <summary>
    ''' 实例图标待绑定项：实例列表可能是后加载完的（图标 Logo 那时才有值），
    ''' 所以先用占位图显示，等列表就绪后再统一重新绑定，避免"最近游玩"等处图标一直是启动器图标。
    ''' </summary>
    Private Class InstanceLogoTarget
        Public Img As MyImage
        Public Name As String
    End Class
    Private ReadOnly PendingInstanceLogos As New List(Of InstanceLogoTarget)
    ''' <summary>「最近游玩」自己的登记表（与日历当日列表分开，互不清理）。</summary>
    Private ReadOnly PendingRecentLogos As New List(Of InstanceLogoTarget)

    ''' <summary>设置实例图标并登记，列表加载完成后可再次重绑。</summary>
    Private Sub SetInstanceLogo(Img As MyImage, Name As String, Optional IntoRecent As Boolean = False)
        If Img Is Nothing Then Return
        Img.Source = GetInstanceLogoByName(Name)
        Dim Bucket As List(Of InstanceLogoTarget) = If(IntoRecent, PendingRecentLogos, PendingInstanceLogos)
        For Each T In Bucket
            If ReferenceEquals(T.Img, Img) Then
                T.Name = Name
                Return
            End If
        Next
        Bucket.Add(New InstanceLogoTarget With {.Img = Img, .Name = Name})
    End Sub

    ''' <summary>清空登记（重建列表前调用，避免旧控件泄漏）。</summary>
    Private Sub ClearInstanceLogoTargets(Optional OnlyRecent As Boolean = False)
        If OnlyRecent Then
            PendingRecentLogos.Clear()
        Else
            PendingInstanceLogos.Clear()
        End If
    End Sub

    ''' <summary>重新给所有已登记的图标解析一次（实例列表加载完成 / 延时兜底时调用）。</summary>
    Public Sub RefreshInstanceLogos()
        Try
            For Each T In PendingInstanceLogos
                If T.Img Is Nothing Then Continue For
                T.Img.Source = GetInstanceLogoByName(T.Name)
            Next
            For Each T In PendingRecentLogos
                If T.Img Is Nothing Then Continue For
                T.Img.Source = GetInstanceLogoByName(T.Name)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "刷新实例图标失败")
        End Try
    End Sub

    Private Function GetInstanceLogoByName(Name As String) As String
        Try
            If String.IsNullOrWhiteSpace(Name) Then Return PathImage & "SplashIcon.png"
            Dim Key As String = Name.Trim()
            '优先用当前实例：日历时可能在实例列表加载完成前就构建好了，那时查不到会落到启动器图标占位
            If McInstanceSelected IsNot Nothing AndAlso String.Equals(McInstanceSelected.Name.Trim(), Key, StringComparison.OrdinalIgnoreCase) AndAlso
                Not String.IsNullOrWhiteSpace(McInstanceSelected.Logo) Then
                Return McInstanceSelected.Logo
            End If
            Dim Inst = FindInstanceByName(Key)
            If Inst IsNot Nothing Then
                If Not String.IsNullOrWhiteSpace(Inst.Logo) Then Return Inst.Logo
                Return PathImage & "SplashIcon.png"
            End If
            '列表里也没有（改名 / 加载未完成 / 大小写或空格差异）：直接从版本文件夹里找图标，
            '这样即使实例列表没就绪，历史记录里也能显示真实图标，而不是一直停在启动器图标
            Dim FromDisk As String = FindInstanceLogoOnDisk(Key)
            If Not String.IsNullOrWhiteSpace(FromDisk) Then Return FromDisk
        Catch
        End Try
        Return PathImage & "SplashIcon.png"
    End Function

    ''' <summary>按版本名（= versions 下的文件夹名）直接在磁盘上找图标文件。</summary>
    ''' <summary>
    ''' 直接按版本文件夹解析实例图标（不依赖实例列表，冷启动时列表往往还是空的）：
    ''' ① YQL\Setup.ini 里缓存的 Logo（PCL 加载过版本就会写入，pack:// 或路径都能直接用）
    ''' ② 版本目录里的自定义图标文件  ③ 按加载器推断 PCL 自带的方块图标
    ''' </summary>
    Private Function FindInstanceLogoOnDisk(Name As String) As String
        Try
            If String.IsNullOrWhiteSpace(Name) OrElse String.IsNullOrWhiteSpace(McFolderSelected) Then Return Nothing
            Dim VersionsRoot As String = IO.Path.Combine(McFolderSelected, "versions")
            If Not IO.Directory.Exists(VersionsRoot) Then Return Nothing
            Dim Target As String = IO.Path.Combine(VersionsRoot, Name)
            If Not IO.Directory.Exists(Target) Then
                Target = Nothing
                For Each FolderPath In IO.Directory.EnumerateDirectories(VersionsRoot)
                    If String.Equals(IO.Path.GetFileName(FolderPath), Name, StringComparison.OrdinalIgnoreCase) Then
                        Target = FolderPath
                        Exit For
                    End If
                Next
            End If
            If String.IsNullOrEmpty(Target) Then Return Nothing
            '① 缓存里的 Logo（PCL 自己写进去的那份，例如 Blocks/Grass.png、Blocks/Anvil.png）
            Dim IniLogo As String = ReadIni(IO.Path.Combine(Target, "YQL\Setup.ini"), "Logo", "")
            If Not String.IsNullOrWhiteSpace(IniLogo) Then Return IniLogo
            '② 版本目录里的自定义图标
            For Each SubFolder In {"YQL\", ""}
                For Each Ext In {"png", "jpg", "jpeg", "ico", "bmp"}
                    For Each BaseName In {"Logo", "icon", "logo"}
                        Dim F As String = IO.Path.Combine(Target, SubFolder & BaseName & "." & Ext)
                        If IO.File.Exists(F) Then Return F
                    Next
                Next
            Next
            '③ 兜底：按文件夹名里的加载器推断，和 PCL 选图标的那套保持一致
            Dim Key As String = Name.ToLowerInvariant()
            If Key.IndexOf("neoforge", StringComparison.Ordinal) >= 0 Then Return PathImage & "Blocks/NeoForge.png"
            If Key.IndexOf("fabric", StringComparison.Ordinal) >= 0 OrElse
               Key.IndexOf("quilt", StringComparison.Ordinal) >= 0 Then Return PathImage & "Blocks/Fabric.png"
            If Key.IndexOf("forge", StringComparison.Ordinal) >= 0 Then Return PathImage & "Blocks/Anvil.png"
            If Key.IndexOf("optifine", StringComparison.Ordinal) >= 0 Then Return PathImage & "Blocks/GrassPath.png"
            If Key.IndexOf("liteloader", StringComparison.Ordinal) >= 0 Then Return PathImage & "Blocks/Egg.png"
            Return PathImage & "Blocks/Grass.png"
        Catch ex As Exception
            Logger.Warn(ex, "从磁盘查找实例图标失败")
        End Try
        Return Nothing
    End Function

    Private Function FormatDuration(Seconds As Long) As String
        If Seconds < 60 Then Return Math.Max(0, Seconds) & " 秒"
        Dim Min = CInt(Seconds \ 60)
        If Min < 60 Then Return Min & " 分钟"
        Dim H = Min \ 60, M = Min Mod 60
        Return H & " 小时" & If(M > 0, " " & M & " 分钟", "")
    End Function

    Private Sub BuildInsights()
        Dim Sessions = PlayLogModule.LoadSessions()
        Dim Today = Date.Now.Date
        Dim Offset = (CInt(Today.DayOfWeek) + 6) Mod 7
        Dim WeekStart = Today.AddDays(-Offset)
        Dim LastWeekStart = WeekStart.AddDays(-7)
        Dim ThisSec As Long = 0, LastSec As Long = 0
        Dim Fav As New Dictionary(Of String, Long)
        For Each S In Sessions
            Dim D = S.StartTime.Date
            If D >= WeekStart AndAlso D < WeekStart.AddDays(7) Then
                ThisSec += S.DurationSeconds
                Fav(S.Name) = If(Fav.ContainsKey(S.Name), Fav(S.Name), 0) + S.DurationSeconds
            ElseIf D >= LastWeekStart AndAlso D < WeekStart Then
                LastSec += S.DurationSeconds
            End If
        Next
        Dim WeekText = FormatDuration(ThisSec)
        If LastSec > 0 Then
            Dim Diff = ThisSec - LastSec
            Dim Pct = CInt(Math.Abs(Diff) * 100 / LastSec)
            WeekText &= "（比上周" & If(Diff <= 0, "少", "多") & " " & Pct & "%）"
        End If
        LabInsightWeek.Text = WeekText
        '连续天数
        Dim Days As New HashSet(Of Long)
        For Each S In Sessions : Days.Add(S.StartTime.Date.Ticks) : Next
        Dim Streak As Integer = 0
        Dim Cur As Date = If(Days.Contains(Today.Ticks), Today, Today.AddDays(-1))
        Do While Days.Contains(Cur.Ticks)
            Streak += 1
            Cur = Cur.AddDays(-1)
        Loop
        LabInsightStreak.Text = If(Streak > 0, Streak & " 天", "暂无记录")
        '常玩
        LabInsightFav.Text = If(Fav.Any, Fav.OrderByDescending(Function(k) k.Value).First.Key, "—")
    End Sub

#End Region

#Region "新闻"

    Private Shared NewsCache As String = Nothing
    Private Shared NewsFetchedAt As Date = Date.MinValue
    Private Const NewsApi As String = "https://news.bugjump.net/apis/versions/latest"
    Private Const NewsHomepage As String = "https://news.bugjump.net/News.json"
    Private NewsDetailLink As String = NewsHomepage
    ''' <summary>新闻接口的磁盘缓存有效期（分钟）= 半个月：启动时先用它立刻显示，不必每次等网络。</summary>
    Private Const NewsDiskMaxAgeMinutes As Integer = 15 * 24 * 60

    Private Shared ReadOnly Property NewsDiskPath As String
        Get
            Return Paths.Base & "YQL\Cache\NewsLatest.json"
        End Get
    End Property

    ''' <summary>
    ''' 刷新「新闻」单行信息（数据来自 PCL2-NewsHomepage API）。
    ''' </summary>
    '静默刷新只做一次，避免同一会话反复请求
    Private Shared NewsSilentRefreshed As Boolean = False
    ''' <summary>是否已经有一次新闻请求在飞：启动时主页会从多处触发刷新，必须合并成一次。</summary>
    Private Shared NewsFetching As Boolean = False

    Public Sub RefreshNews(Optional Force As Boolean = False, Optional Silent As Boolean = False)
        If LabNewsLine Is Nothing Then Return
        Try
            If Not Force AndAlso NewsCache IsNot Nothing AndAlso (Date.Now - NewsFetchedAt).TotalMinutes < 10 Then
                SetNewsLine(NewsCache)
                Return
            End If
            '已经有一次请求在飞：等它回来就行。以前这里没有合并，启动时同一个接口会被请求好几遍，
            '每次都要建一个多线程下载任务、开一个临时目录、在任务列表里刷一条记录。
            If Not Force AndAlso NewsFetching Then Return
            '会话内还没拉过：先看磁盘缓存（30 分钟内）直接显示，避免每次启动都等一次网络
            If Not Force AndAlso NewsCache Is Nothing Then
                Try
                    Dim F = NewsDiskPath
                    If FileUtils.Exists(F) AndAlso (Date.Now - IO.File.GetLastWriteTime(F)).TotalMinutes < NewsDiskMaxAgeMinutes Then
                        Dim DiskJson As String = FileUtils.ReadAsString(F)
                        If Not String.IsNullOrWhiteSpace(DiskJson) Then
                            NewsCache = DiskJson
                            NewsFetchedAt = IO.File.GetLastWriteTime(F)
                            SetNewsLine(DiskJson)
                            '缓存只负责"立刻显示"：超过 6 小时就在后台悄悄更新一次，不转圈也不打断
                            If Not NewsSilentRefreshed AndAlso (Date.Now - NewsFetchedAt).TotalHours > 6 Then
                                NewsSilentRefreshed = True
                                AniStart(AaCode(Sub() RefreshNews(Force:=True, Silent:=True), 1200), "News Silent Refresh")
                            End If
                            Return
                        End If
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "读取新闻磁盘缓存失败")
                End Try
            End If
            If Not Silent Then LabNewsLine.Text = "加载中…"
            NewsFetching = True
            RunInNewThread(
            Sub()
                Try
                    '轻量 GET：直接走 HttpClient（带 HTTP 缓存），不再为了一行新闻创建多线程下载任务、
                    '开临时目录、往任务列表里塞一条「下载 xxx」记录。
                    Dim Json As String = NetRequestByClient(NewsApi, Timeout:=15000, RequireJson:=True, MakeLog:=False)
                    If String.IsNullOrWhiteSpace(Json) Then Throw New Exception("新闻服务器返回为空")
                    NewsCache = Json
                    NewsFetchedAt = Date.Now
                    Try
                        DirectoryUtils.Create(IO.Path.GetDirectoryName(NewsDiskPath))
                        FileUtils.Write(NewsDiskPath, Json)
                    Catch ex As Exception
                        Logger.Warn(ex, "写入新闻磁盘缓存失败")
                    End Try
                    RunInUi(Sub()
                                Try
                                    SetNewsLine(Json)
                                Catch ex As Exception
                                    Logger.Error(ex, "解析新闻数据失败")
                                End Try
                            End Sub)
                Catch ex As Exception
                    Logger.Warn(ex, "获取新闻失败")
                    If Not Silent Then RunInUi(Sub() LabNewsLine.Text = "新闻获取失败")
                Finally
                    NewsFetching = False
                End Try
            End Sub, "News Fetch")
        Catch ex As Exception
            NewsFetching = False '别让标志卡住，否则本次会话再也刷不了新闻
            Logger.Error(ex, "刷新新闻失败")
        End Try
    End Sub

    ''' <summary>
    ''' 把版本数据压缩成单行文本（最新正式版优先，其次快照版）。
    ''' </summary>
    Private Sub SetNewsLine(Json As String)
        Dim Root As JObject = TryCast(Json.DeserializeJson(), JObject)
        If Root Is Nothing Then
            LabNewsLine.Text = "暂无版本信息"
            Return
        End If
        Dim Node As JObject = TryCast(Root("release"), JObject)
        Dim TypeText As String = "正式版"
        If Node Is Nothing Then
            Node = TryCast(Root("snapshot"), JObject)
            TypeText = "快照版"
        End If
        If Node Is Nothing Then
            LabNewsLine.Text = "暂无版本信息"
            Return
        End If
        Dim Version As String = If(Node("title")?.ToString, "")
        If String.IsNullOrWhiteSpace(Version) Then Version = Node("version-id")?.ToString
        LabNewsLine.Text = "最新" & TypeText & " " & If(String.IsNullOrWhiteSpace(Version), "", Version)
        NewsDetailLink = If(Node("homepage-json-link")?.ToString, "")
        If String.IsNullOrWhiteSpace(NewsDetailLink) Then NewsDetailLink = NewsHomepage
        Try
            PageOtherHelpDetail.Prefetch(NewsDetailLink)
        Catch ex As Exception
            Logger.Warn(ex, "预取版本详情失败")
        End Try
    End Sub

    ''' <summary>诊断用：命令行 --opennews 时自动打开新闻页，用于测量耗时。</summary>
    '点击新闻单行，打开最新版本详情
    Private Sub BtnNewsLine_Click() Handles BtnNewsLine.Click
        Try
            PageOtherHelpDetail.Open(NewsDetailLink, "版本详情")
        Catch ex As Exception
            Logger.Error(ex, "打开版本详情失败", LogBehavior.Toast)
        End Try
    End Sub

#End Region

    ' ===== 添加账户（新设计） =====

    Private Sub BtnAddOffline_Click() Handles BtnAddOffline.Click
        Try
            Dim NewName = TextAddOfflineName.Text.Trim
            If NewName = "" Then Hint("玩家名不能为空", HintType.Red) : Return
            If Not NewName.RegexCheck("^[0-9A-Za-z_]+$") Then Hint("玩家名只能包含英文、数字、下划线", HintType.Red) : Return
            If NewName.Length > 16 Then Hint("玩家名至多 16 个字符", HintType.Red) : Return
            Dim Names As New List(Of String)
            If Settings.Get(Of String)("LoginLegacyName") <> "" Then Names.AddRange(Settings.Get(Of String)("LoginLegacyName").Split("¨"))
            If Names.Contains(NewName) Then Hint("该用户名已存在", HintType.Red) : Return
            Names.Add(NewName)
            Settings.Set("LoginLegacyName", Names.Join("¨"c))
            ReloadLegacyName(False)
            AccountPool.SetVersionAccount(New AccountRef With {.Type = McLoginType.Legacy, .Name = NewName})
            PanAddAccount.Visibility = Visibility.Collapsed
            TextAddOfflineName.Text = ""
            RefreshAccountMenu()
            RefreshHomeInfo()
            Hint($"已添加离线账户 {NewName}", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "添加离线账户失败")
        End Try
    End Sub

    ''' <summary>
    ''' 账户面板里的「登录微软账户」：和账户卡片的「微软正版」走同一条流程
    ''' （内置网页 + 顶部横幅），不再自己跑一遍加载器、也不弹「已添加」提示。
    ''' </summary>
    Private Sub BtnAddMs_Click() Handles BtnAddMs.Click
        Try
            '没填客户端 ID 就直接引导去「设置 → 高级」，别甩一条微软原始错误
            If String.IsNullOrWhiteSpace(OAuthClientId) Then
                Hint("还没有填写微软登录的客户端 ID，先到「设置 → 高级 → 微软登录」里填一下", HintType.Blue)
                FrmMain.PageChange(FormMain.PageType.Setup, FormMain.PageSubType.SetupAdvanced)
                Return
            End If
            PanAddAccount.Visibility = Visibility.Collapsed
            AddMsAccount()
        Catch ex As Exception
            Logger.Error(ex, "添加微软账户失败")
        End Try
    End Sub

    Private Sub BtnMsGuide_Click() Handles BtnMsGuide.Click
        Try
            If String.IsNullOrWhiteSpace(MsClientIdGuideUrl) Then
                Hint("教程链接还没配置：改一下 ModSecret.MsClientIdGuideUrl 就行", HintType.Blue)
                Return
            End If
            '按「网页打开手势」打开：左键默认内置浏览器，右键用系统浏览器（设置里可对调）
            OpenWebsite(MsClientIdGuideUrl)
        Catch ex As Exception
            Logger.Error(ex, "打开微软登录教程失败")
        End Try
    End Sub

    Private Sub BtnAddNide_Click() Handles BtnAddNide.Click
        Try
            Dim Server = TextAddNideServer.Text.Trim
            Dim Email = TextAddNideEmail.Text.Trim.Replace("¨", "")
            Dim Pass = TextAddNidePass.Password.Trim.Replace("¨", "")
            If Server = "" Then Hint("请输入服务器 ID", HintType.Red) : Return
            If Email = "" OrElse Pass = "" Then Hint("请输入账号和密码", HintType.Red) : Return
            If McInstanceSelected IsNot Nothing Then Settings.Set("VersionServerNide", Server, Instance:=McInstanceSelected)
            Settings.Set("CacheNideServer", Server)
            AddThirdPartyAccount("Nide", Email, Pass)
            AccountPool.SetVersionAccount(New AccountRef With {.Type = McLoginType.Nide, .Name = Email})
            PanAddAccount.Visibility = Visibility.Collapsed
            TextAddNideServer.Text = "" : TextAddNideEmail.Text = "" : TextAddNidePass.Password = ""
            RefreshAccountMenu()
            RefreshHomeInfo()
            Hint($"已添加统一通行证账户 {Email}", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "添加统一通行证账户失败")
        End Try
    End Sub

    Private Sub BtnAddAuth_Click() Handles BtnAddAuth.Click
        Try
            Dim Server = TextAddAuthServer.Text.Trim
            Dim Email = TextAddAuthEmail.Text.Trim.Replace("¨", "")
            Dim Pass = TextAddAuthPass.Password.Trim.Replace("¨", "")
            If Server = "" Then Hint("请输入认证服务器地址", HintType.Red) : Return
            If Email = "" OrElse Pass = "" Then Hint("请输入账号和密码", HintType.Red) : Return
            If McInstanceSelected IsNot Nothing Then Settings.Set("VersionServerAuthServer", Server, Instance:=McInstanceSelected)
            Settings.Set("CacheAuthServerServer", Server)
            AddThirdPartyAccount("Auth", Email, Pass)
            AccountPool.SetVersionAccount(New AccountRef With {.Type = McLoginType.Auth, .Name = Email})
            PanAddAccount.Visibility = Visibility.Collapsed
            TextAddAuthServer.Text = "" : TextAddAuthEmail.Text = "" : TextAddAuthPass.Password = ""
            RefreshAccountMenu()
            RefreshHomeInfo()
            Hint($"已添加第三方账户 {Email}", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "添加第三方账户失败")
        End Try
    End Sub

    ''' <summary>把第三方账号写入对应的¨分隔存储（存在则更新密码）。</summary>
    Private Sub AddThirdPartyAccount(Token As String, Email As String, Pass As String)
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
        Dim Idx = Names.IndexOf(Email)
        If Idx >= 0 Then
            Passs(Idx) = Pass
        Else
            Names.Add(Email) : Passs.Add(Pass)
        End If
        Settings.Set("Login" & Token & "Email", String.Join("¨", Names))
        Settings.Set("Login" & Token & "Pass", String.Join("¨", Passs))
    End Sub

    ' ==================== Hero 卡片悬停高亮 ====================

    ''' <summary>悬停层完全收起时的透明度：保留极小值，让位图缓存在页面首次呈现时就建好，悬停起手不再临时栅格化。</summary>
    Private Const HeroHoverRestOpacity As Double = 0.001
    Private Const HeroHoverEnterMs As Integer = 240
    Private Const HeroHoverLeaveMs As Integer = 280

    ''' <summary>
    ''' 给当前实例卡片的静态卡面与悬停层按屏幕 DPI 建位图缓存。
    ''' 卡面连同投影只栅格化一次；悬停动画只改悬停层的透明度，不再每帧重算径向渐变和阴影。
    ''' </summary>
    Private Sub SetupHeroHoverCaches()
        Try
            If PanHeroBase Is Nothing OrElse PanHeroHover Is Nothing Then Return
            If TypeOf PanHeroBase.CacheMode Is BitmapCache AndAlso TypeOf PanHeroHover.CacheMode Is BitmapCache Then Return
            Dim Scale As Double = 1.0
            Try
                Scale = Math.Max(1.0, VisualTreeHelper.GetDpi(PanHeroBase).DpiScaleX)
            Catch
            End Try
            PanHeroBase.CacheMode = New BitmapCache() With {.RenderAtScale = Scale, .SnapsToDevicePixels = True, .EnableClearType = False}
            PanHeroHover.CacheMode = New BitmapCache() With {.RenderAtScale = Scale, .SnapsToDevicePixels = True, .EnableClearType = False}
        Catch ex As Exception
            Logger.Warn(ex, "初始化当前实例卡片缓存失败")
        End Try
    End Sub

    ''' <summary>悬停：顶层高亮整层淡入（描边、光晕与底色提亮同步过渡，内容层保持不动）。</summary>
    Private Sub PanHero_MouseEnter(sender As Object, e As MouseEventArgs) Handles PanHero.MouseEnter
        AnimateHeroHover(1.0, HeroHoverEnterMs)
    End Sub

    Private Sub PanHero_MouseLeave(sender As Object, e As MouseEventArgs) Handles PanHero.MouseLeave
        AnimateHeroHover(HeroHoverRestOpacity, HeroHoverLeaveMs)
    End Sub

    ''' <summary>
    ''' 从当前实际透明度过渡到目标值：中途移入/移出时接着当前进度走，不会跳回起点。
    ''' 只动画一个经过缓存的图层，缓动用正弦缓出，起手轻、收尾稳。
    ''' </summary>
    Private Sub AnimateHeroHover(Target As Double, DurationMs As Integer)
        Try
            If PanHeroHover Is Nothing Then Return
            Dim Current As Double = PanHeroHover.Opacity
            If Math.Abs(Current - Target) < 0.0005 Then Return
            Dim Anim As New DoubleAnimation() With {
                .From = Current,
                .To = Target,
                .Duration = New Duration(TimeSpan.FromMilliseconds(DurationMs)),
                .EasingFunction = New SineEase() With {.EasingMode = EasingMode.EaseOut},
                .FillBehavior = FillBehavior.HoldEnd
            }
            PanHeroHover.BeginAnimation(UIElement.OpacityProperty, Anim)
        Catch ex As Exception
            Logger.Warn(ex, "当前实例卡片悬停动画失败")
            Try
                PanHeroHover.BeginAnimation(UIElement.OpacityProperty, Nothing)
                PanHeroHover.Opacity = Target
            Catch
            End Try
        End Try
    End Sub

    ' ==================== 启动按钮悬停抬升与投影 ====================

    ''' <summary>悬停：轻微上浮，投影扩大加深（配合 MyButton 自带的变色与按压缩放）。</summary>
    Private Sub BtnLaunch_MouseEnter(sender As Object, e As MouseEventArgs) Handles BtnLaunch.MouseEnter
        Try
            If Not BtnLaunch.IsEnabled Then Return
            '与 MyButton 的悬停变色同长（100ms），按钮、投影和文字保持同一节奏
            HeroBtnLift(-2, 36, 6, 100)
        Catch
        End Try
    End Sub

    Private Sub BtnLaunch_MouseLeave(sender As Object, e As MouseEventArgs) Handles BtnLaunch.MouseLeave
        Try
            HeroBtnLift(0, 28, 4, 200)
        Catch
        End Try
    End Sub

    ''' <summary>按下：下压归位，投影收紧（与 MyButton 自带的按压缩放叠加）。</summary>
    Private Sub BtnLaunch_PreviewDown(sender As Object, e As MouseButtonEventArgs) Handles BtnLaunch.PreviewMouseLeftButtonDown
        Try
            If Not BtnLaunch.IsEnabled OrElse BtnLaunchState = 4 Then Return
            '与 MyButton 的按下缩放同长（80ms）
            HeroBtnLift(0, 14, 2, 80)
        Catch
        End Try
    End Sub

    ''' <summary>抬起：恢复悬停态。</summary>
    Private Sub BtnLaunch_PreviewUp(sender As Object, e As MouseButtonEventArgs) Handles BtnLaunch.PreviewMouseLeftButtonUp
        Try
            If Not BtnLaunch.IsEnabled OrElse BtnLaunchState = 4 Then Return
            '与 MyButton 松手回弹同长（300ms）
            HeroBtnLift(-2, 26, 6, 300)
        Catch
        End Try
    End Sub

    ''' <summary>平滑驱动按钮的上浮位移与投影参数（均为相对当前值的增量），沿用按钮自身的变色 / 缩放时长，避免文字与按钮看起来脱节。</summary>
    Private Sub HeroBtnLift(OffsetY As Double, Blur As Double, Depth As Double, Time As Integer)
        Dim Trans = CType(HeroBtnBorder.RenderTransform, TranslateTransform)
        Dim Ease As New AniEaseOutFluent(AniEasePower.Weak)
        AniStart({
            AaTranslateY(HeroBtnBorder, OffsetY - Trans.Y, Time, , Ease),
            AaDouble(HeroBtnShadow, System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, Blur - HeroBtnShadow.BlurRadius, Time, , Ease),
            AaDouble(HeroBtnShadow, System.Windows.Media.Effects.DropShadowEffect.ShadowDepthProperty, Depth - HeroBtnShadow.ShadowDepth, Time, , Ease)
        }, "Hero Btn Lift")
    End Sub

End Class
