Public Class PageDownloadLeft
    Implements IRefreshable

#Region "页面切换"

    ''' <summary>
    ''' 当前页面的编号。
    ''' </summary>
    Public PageID As FormMain.PageSubType = FormMain.PageSubType.DownloadInstall

    ''' <summary>
    ''' 勾选事件改变页面。
    ''' </summary>
    Private Sub PageCheck(sender As FrameworkElement, e As RouteEventArgs) Handles ItemInstall.Check, ItemMod.Check, ItemPack.Check, ItemResourcePack.Check, ItemShader.Check, ItemDataPack.Check, ItemMap.Check
        '尚未初始化控件属性时，sender.Tag 为 Nothing，会导致切换到页面 0
        '若使用 IsLoaded，则会导致模拟点击不被执行（模拟点击切换页面时，控件的 IsLoaded 为 False）
        If sender.Tag IsNot Nothing Then PageChange(Val(sender.Tag))
    End Sub

    Public Function PageGet(Optional ID As FormMain.PageSubType = -1)
        If ID = -1 Then ID = PageID
        Select Case ID
            Case FormMain.PageSubType.DownloadInstall
                If FrmDownloadInstall Is Nothing Then FrmDownloadInstall = New PageDownloadInstall
                Return FrmDownloadInstall
            Case FormMain.PageSubType.DownloadMod
                If FrmDownloadMod Is Nothing Then FrmDownloadMod = New PageDownloadMod
                Return FrmDownloadMod
            Case FormMain.PageSubType.DownloadPack
                If FrmDownloadPack Is Nothing Then FrmDownloadPack = New PageDownloadPack
                Return FrmDownloadPack
            Case FormMain.PageSubType.DownloadResourcePack
                If FrmDownloadResourcePack Is Nothing Then FrmDownloadResourcePack = New PageDownloadResourcePack
                Return FrmDownloadResourcePack
            Case FormMain.PageSubType.DownloadShader
                If FrmDownloadShader Is Nothing Then FrmDownloadShader = New PageDownloadShader
                Return FrmDownloadShader
            Case FormMain.PageSubType.DownloadDataPack
                If FrmDownloadDataPack Is Nothing Then FrmDownloadDataPack = New PageDownloadDataPack
                Return FrmDownloadDataPack
            Case FormMain.PageSubType.DownloadMap
                If FrmDownloadMap Is Nothing Then FrmDownloadMap = New PageDownloadMap
                Return FrmDownloadMap
            Case Else
                Throw New Exception("未知的下载子页面种类：" & ID)
        End Select
    End Function

    ''' <summary>
    ''' 切换现有页面。
    ''' </summary>
    Public Sub PageChange(ID As FormMain.PageSubType)
        If PageID = ID Then Return
        AniControlEnabled += 1
        Try
            PageChangeRun(PageGet(ID))
            PageID = ID
        Catch ex As Exception
            Logger.Error(ex, $"切换分页面失败（ID {ID}）")
        Finally
            AniControlEnabled -= 1
        End Try
    End Sub
    Private Shared Sub PageChangeRun(Target As MyPageRight)
        AniStop("FrmMain PageChangeRight") '停止主页面的右页面切换动画，防止它与本动画一起触发多次 PageOnEnter
        If Target.Parent IsNot Nothing Then Target.SetValue(ContentPresenter.ContentProperty, Nothing)
        FrmMain.PageRight = Target
        CType(FrmMain.PanMainRight.Child, MyPageRight).PageOnExit()
        AniStart({
            AaCode(
            Sub()
                CType(FrmMain.PanMainRight.Child, MyPageRight).PageOnForceExit()
                FrmMain.PanMainRight.Child = FrmMain.PageRight
                FrmMain.PageRight.Opacity = 0
            End Sub, 130),
            AaCode(
            Sub()
                '延迟触发页面通用动画，以使得在 Loaded 事件中加载的控件得以处理
                FrmMain.PageRight.Opacity = 1
                FrmMain.PageRight.PageOnEnter()
            End Sub, 30, True)
        }, "PageLeft PageChange")
    End Sub

#End Region

    '强制刷新（只由边栏刷新按钮调用，按钮本身负责显示刷新进度）
    Private _DownloadRefreshRunning As Boolean = False
    Private _DownloadRefreshSpin As Boolean = False
    Private _DownloadRefreshButton As MyIconButton = Nothing
    Private _DownloadRefreshStartedAt As Long = 0
    Private _DownloadRefreshTimer As Windows.Threading.DispatcherTimer = Nothing

    Public Sub Refresh_Click(sender As Object, e As EventArgs)
        If _DownloadRefreshRunning Then Return
        Dim Button = TryCast(sender, MyIconButton)
        If Button Is Nothing Then Return

        _DownloadRefreshRunning = True
        _DownloadRefreshStartedAt = GetTimeMs()
        Dim SubType As FormMain.PageSubType = CType(CInt(Val(sender.Tag)), FormMain.PageSubType)
        Try
            StartDownloadRefreshFeedback(Button)
            Refresh(SubType, Force:=True)
            WaitForDownloadRefresh(SubType)
        Catch ex As Exception
            Logger.Warn(ex, "启动下载页刷新失败")
            FinishDownloadRefreshFeedback()
        End Try
    End Sub

    Private Sub StartDownloadRefreshFeedback(Button As MyIconButton)
        Try
            _DownloadRefreshButton = Button
            If TypeOf Button.RenderTransform IsNot RotateTransform Then Button.RenderTransform = New RotateTransform(0)
            Button.RenderTransformOrigin = New Point(0.5, 0.5)
            AniStop("Download Refresh Fade")
            AniStart(AaOpacity(Button, 0.55 - Button.Opacity, 160, 0, New AniEaseOutFluent(AniEasePower.Weak)), "Download Refresh Fade")
            _DownloadRefreshSpin = True
            AniStop("Download Refresh Spin")
            AniStop("Download Refresh Spin Stop")
            SpinDownloadRefreshStep()
        Catch ex As Exception
            Logger.Warn(ex, "启动下载页刷新动画失败")
        End Try
    End Sub

    Private Sub SpinDownloadRefreshStep()
        Try
            If Not _DownloadRefreshSpin OrElse _DownloadRefreshButton Is Nothing OrElse AniControlEnabled <> 0 Then Return
            Dim Rotate As RotateTransform = CType(_DownloadRefreshButton.RenderTransform, RotateTransform)
            Rotate.Angle = 0
            AniStart({
                AaRotateTransform(_DownloadRefreshButton, 360, 620,, New AniEaseLinear),
                AaCode(AddressOf SpinDownloadRefreshStep,, True)
            }, "Download Refresh Spin")
        Catch ex As Exception
            Logger.Warn(ex, "旋转下载页刷新图标失败")
        End Try
    End Sub

    Private Sub WaitForDownloadRefresh(SubType As FormMain.PageSubType)
        StopDownloadRefreshTimer()
        Dim Timer As New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(70)}
        _DownloadRefreshTimer = Timer
        AddHandler Timer.Tick,
            Sub()
                Try
                    If Not _DownloadRefreshRunning Then
                        StopDownloadRefreshTimer()
                        Return
                    End If
                    If GetTimeMs() - _DownloadRefreshStartedAt < 480 Then Return
                    If DownloadRefreshStillLoading(SubType) Then Return
                    FinishDownloadRefreshFeedback()
                Catch ex As Exception
                    Logger.Warn(ex, "等待下载页刷新完成失败")
                    FinishDownloadRefreshFeedback()
                End Try
            End Sub
        Timer.Start()
    End Sub

    Private Sub StopDownloadRefreshTimer()
        If _DownloadRefreshTimer Is Nothing Then Return
        _DownloadRefreshTimer.Stop()
        _DownloadRefreshTimer = Nothing
    End Sub

    Private Function DownloadRefreshStillLoading(SubType As FormMain.PageSubType) As Boolean
        Select Case SubType
            Case FormMain.PageSubType.DownloadInstall
                '刷新反馈跟随当前页面的主版本列表；加载器列表有各自的加载状态，不能因为它们尚未结束就让刷新图标一直旋转
                Return DlClientListLoader.State = LoadState.Loading
            Case FormMain.PageSubType.DownloadMod
                Return FrmDownloadMod IsNot Nothing AndAlso FrmDownloadMod.Content.Loader.State = LoadState.Loading
            Case FormMain.PageSubType.DownloadPack
                Return FrmDownloadPack IsNot Nothing AndAlso FrmDownloadPack.Content.Loader.State = LoadState.Loading
            Case FormMain.PageSubType.DownloadResourcePack
                Return FrmDownloadResourcePack IsNot Nothing AndAlso FrmDownloadResourcePack.Content.Loader.State = LoadState.Loading
            Case FormMain.PageSubType.DownloadShader
                Return FrmDownloadShader IsNot Nothing AndAlso FrmDownloadShader.Content.Loader.State = LoadState.Loading
            Case FormMain.PageSubType.DownloadDataPack
                Return FrmDownloadDataPack IsNot Nothing AndAlso FrmDownloadDataPack.Content.Loader.State = LoadState.Loading
            Case FormMain.PageSubType.DownloadMap
                Return FrmDownloadMap IsNot Nothing AndAlso FrmDownloadMap.Content.Loader.State = LoadState.Loading
        End Select
        Return False
    End Function

    Private Sub FinishDownloadRefreshFeedback()
        Dim Button = _DownloadRefreshButton
        StopDownloadRefreshTimer()
        _DownloadRefreshRunning = False
        _DownloadRefreshSpin = False
        AniStop("Download Refresh Spin")
        Try
            If Button IsNot Nothing Then
                AniStart(AaOpacity(Button, 1 - Button.Opacity, 220, 0, New AniEaseOutFluent(AniEasePower.Weak)), "Download Refresh Fade")
                If TypeOf Button.RenderTransform Is RotateTransform Then
                    Dim Rotate As RotateTransform = CType(Button.RenderTransform, RotateTransform)
                    Dim Rest As Double = 360 - (Rotate.Angle Mod 360)
                    If Rest <= 1 Then Rest = 360
                    AniStart({
                        AaRotateTransform(Button, Rest, 260,, New AniEaseOutFluent(AniEasePower.Middle)),
                        AaCode(Sub()
                                   If Button IsNot Nothing AndAlso TypeOf Button.RenderTransform Is RotateTransform Then
                                       CType(Button.RenderTransform, RotateTransform).Angle = 0
                                   End If
                               End Sub,, True)
                    }, "Download Refresh Spin Stop")
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "停止下载页刷新动画失败")
        End Try
        _DownloadRefreshButton = Nothing
    End Sub
    Public Sub Refresh() Implements IRefreshable.Refresh
        Refresh(FrmMain.PageCurrentSub)
    End Sub
    ''' <summary>
    ''' 设定各版本列表加载器的重复拉取间隔（只设一次）。
    ''' 原来每次进入「下载」页都用 IsForceRestart 强制重拉 8 个版本清单，网络压力很大；
    ''' 这些清单本身更新很慢（游戏版本 / 加载器版本），改为两天才刷新一次，手动点刷新可立即重拉。
    ''' </summary>
    Private Sub EnsureListReloadTimeouts()
        Const Interval As Integer = 2 * 24 * 60 * 60 * 1000 '2 天
        If DlClientListLoader.ReloadTimeout = Interval Then Return
        DlClientListLoader.ReloadTimeout = Interval
        DlOptiFineListLoader.ReloadTimeout = Interval
        DlForgeListLoader.ReloadTimeout = Interval
        DlNeoForgeListLoader.ReloadTimeout = Interval
        DlLiteLoaderListLoader.ReloadTimeout = Interval
        DlFabricListLoader.ReloadTimeout = Interval
        DlFabricApiLoader.ReloadTimeout = Interval
        DlOptiFabricLoader.ReloadTimeout = Interval
        Logger.Info("下载页版本列表：已设为 2 天内不重复拉取")
    End Sub

    ''' <param name="Force">用户手动点刷新时为 True，此时才强制重新拉取。</param>
    Public Sub Refresh(SubType As FormMain.PageSubType, Optional Force As Boolean = False)
        ResourceProject.Cache.Clear()
        ResourceVersion.ProjectFilesCache.Clear()
        Select Case SubType
            Case FormMain.PageSubType.DownloadInstall
                '进入页面：2 天内复用上次结果；手动刷新（Force）才重新拉取（并让接口缓存也让路）
                If Force Then NetCacheBypassUntil = GetTimeMs() + 120000
                EnsureListReloadTimeouts()
                DlClientListLoader.Start(IsForceRestart:=Force)
                DlOptiFineListLoader.Start(IsForceRestart:=Force)
                DlForgeListLoader.Start(IsForceRestart:=Force)
                DlNeoForgeListLoader.Start(IsForceRestart:=Force)
                DlLiteLoaderListLoader.Start(IsForceRestart:=Force)
                DlFabricListLoader.Start(IsForceRestart:=Force)
                DlFabricApiLoader.Start(IsForceRestart:=Force)
                DlOptiFabricLoader.Start(IsForceRestart:=Force)
                ItemInstall.Checked = True
            Case FormMain.PageSubType.DownloadMod
                If FrmDownloadMod IsNot Nothing Then
                    '没有结果（或手动刷新）才重新搜索；已有结果就直接复用，避免每次进页面都“正在获取列表”
                    If Force OrElse Not FrmDownloadMod.Content.Storage.Results.Any() Then
                        FrmDownloadMod.Content.Storage = New ResourceSearcher.SearchResult
                        FrmDownloadMod.Content.Page = 0
                        If Force Then FrmDownloadMod.Content.InvalidateSearchCache()
                        FrmDownloadMod.PageLoaderRestart(IsForceRestart:=Force)
                    End If
                End If
                ItemMod.Checked = True
            Case FormMain.PageSubType.DownloadPack
                If FrmDownloadPack IsNot Nothing Then
                    '没有结果（或手动刷新）才重新搜索；已有结果就直接复用，避免每次进页面都“正在获取列表”
                    If Force OrElse Not FrmDownloadPack.Content.Storage.Results.Any() Then
                        FrmDownloadPack.Content.Storage = New ResourceSearcher.SearchResult
                        FrmDownloadPack.Content.Page = 0
                        If Force Then FrmDownloadPack.Content.InvalidateSearchCache()
                        FrmDownloadPack.PageLoaderRestart(IsForceRestart:=Force)
                    End If
                End If
                ItemPack.Checked = True
            Case FormMain.PageSubType.DownloadResourcePack
                If FrmDownloadResourcePack IsNot Nothing Then
                    '没有结果（或手动刷新）才重新搜索；已有结果就直接复用，避免每次进页面都“正在获取列表”
                    If Force OrElse Not FrmDownloadResourcePack.Content.Storage.Results.Any() Then
                        FrmDownloadResourcePack.Content.Storage = New ResourceSearcher.SearchResult
                        FrmDownloadResourcePack.Content.Page = 0
                        If Force Then FrmDownloadResourcePack.Content.InvalidateSearchCache()
                        FrmDownloadResourcePack.PageLoaderRestart(IsForceRestart:=Force)
                    End If
                End If
                ItemResourcePack.Checked = True
            Case FormMain.PageSubType.DownloadShader
                If FrmDownloadShader IsNot Nothing Then
                    '没有结果（或手动刷新）才重新搜索；已有结果就直接复用，避免每次进页面都“正在获取列表”
                    If Force OrElse Not FrmDownloadShader.Content.Storage.Results.Any() Then
                        FrmDownloadShader.Content.Storage = New ResourceSearcher.SearchResult
                        FrmDownloadShader.Content.Page = 0
                        If Force Then FrmDownloadShader.Content.InvalidateSearchCache()
                        FrmDownloadShader.PageLoaderRestart(IsForceRestart:=Force)
                    End If
                End If
                ItemShader.Checked = True
            Case FormMain.PageSubType.DownloadDataPack
                If FrmDownloadDataPack IsNot Nothing Then
                    '没有结果（或手动刷新）才重新搜索；已有结果就直接复用，避免每次进页面都“正在获取列表”
                    If Force OrElse Not FrmDownloadDataPack.Content.Storage.Results.Any() Then
                        FrmDownloadDataPack.Content.Storage = New ResourceSearcher.SearchResult
                        FrmDownloadDataPack.Content.Page = 0
                        If Force Then FrmDownloadDataPack.Content.InvalidateSearchCache()
                        FrmDownloadDataPack.PageLoaderRestart(IsForceRestart:=Force)
                    End If
                End If
                ItemDataPack.Checked = True
            Case FormMain.PageSubType.DownloadMap
                If FrmDownloadMap IsNot Nothing Then
                    '没有结果（或手动刷新）才重新搜索；已有结果就直接复用
                    If Force OrElse Not FrmDownloadMap.Content.Storage.Results.Any() Then
                        FrmDownloadMap.Content.Storage = New ResourceSearcher.SearchResult
                        FrmDownloadMap.Content.Page = 0
                        If Force Then FrmDownloadMap.Content.InvalidateSearchCache()
                        FrmDownloadMap.PageLoaderRestart(IsForceRestart:=Force)
                    End If
                End If
                ItemMap.Checked = True
        End Select
    End Sub

    '点击返回
    Private Sub ItemInstall_Click(sender As Object, e As MouseButtonEventArgs) Handles ItemInstall.Click
        If Not ItemInstall.Checked Then Return
        FrmDownloadInstall.ExitSelectPage()
    End Sub

End Class
