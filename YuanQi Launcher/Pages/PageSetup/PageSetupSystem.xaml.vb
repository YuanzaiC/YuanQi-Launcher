Public Class PageSetupSystem


    Private Sub PageSetupSystem_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded

        '重复加载部分
        PanBack.ScrollToHome()

        '非重复加载部分
        Static IsLoaded As Boolean = False
        If IsLoaded Then Return
        IsLoaded = True

        AniControlEnabled += 1
        '初始化期间 ComboBox 填值会触发 SelectionChanged，那不是用户操作，
        '不屏蔽的话每次打开设置页都会跑一遍模板同步，把快照覆盖成当前值
        _SuppressSourceModeEvent = True
        Try
            MigrateDownloadSources()
            Reload()
            RefreshSourceModePanels()
            SliderLoad()
            '记下当前模式，供后续区分「用户真的切换了」
            _LastSourceMode = Settings.Get(Of Integer)("ToolDownloadSourceMode")
        Finally
            _SuppressSourceModeEvent = False
            AniControlEnabled -= 1
        End Try

    End Sub

    ''' <summary>
    ''' 把旧的单一「Mod 文件」下载源（ToolDownloadMod）拆进 CurseForge / Modrinth 两项，
    ''' 「资源文件」默认跟随「游戏文件」。新设置默认 -1 表示还没迁移，只迁一次。
    ''' </summary>
    Private Shared Sub MigrateDownloadSources()
        Try
            Dim ModValue As Integer = Settings.Get(Of Integer)("ToolDownloadMod")
            If ModValue < 0 Then ModValue = 2
            If Settings.Get(Of Integer)("ToolDownloadCurseForgeSource") < 0 Then Settings.Set("ToolDownloadCurseForgeSource", ModValue)
            If Settings.Get(Of Integer)("ToolDownloadModrinthSource") < 0 Then Settings.Set("ToolDownloadModrinthSource", ModValue)
            Dim GameValue As Integer = Settings.Get(Of Integer)("ToolDownloadSource")
            If GameValue < 0 Then GameValue = 1
            If Settings.Get(Of Integer)("ToolDownloadAssetSource") < 0 Then Settings.Set("ToolDownloadAssetSource", GameValue)
            Logger.Info($"下载源已细分：CurseForge={Settings.Get(Of Integer)("ToolDownloadCurseForgeSource")}，" &
                        $"Modrinth={Settings.Get(Of Integer)("ToolDownloadModrinthSource")}，" &
                        $"资源文件={Settings.Get(Of Integer)("ToolDownloadAssetSource")}")
        Catch ex As Exception
            Logger.Warn(ex, "迁移细分下载源设置失败")
        End Try
    End Sub

    ''' <summary>
    ''' 把「当前生效的五个档位」存进自定义缓存。
    ''' <para/>只在「从自定义切到模板」那一刻调用，确保存的是用户亲手挑的组合。
    ''' 这个快照只用于「旧版本升级上来的用户」：他们设置里的值可能已被旧版模板覆盖，
    ''' 快照能帮他们把自定义组合找回来。
    ''' </summary>
    Public Shared Sub SaveCustomSnapshot()
        Try
            Settings.Set("ToolDownloadCustomSource", Settings.Get(Of Integer)("ToolDownloadSource"))
            Settings.Set("ToolDownloadCustomVersion", Settings.Get(Of Integer)("ToolDownloadVersion"))
            Settings.Set("ToolDownloadCustomAsset", Math.Max(0, Settings.Get(Of Integer)("ToolDownloadAssetSource")))
            Settings.Set("ToolDownloadCustomCurseForge", Math.Max(0, Settings.Get(Of Integer)("ToolDownloadCurseForgeSource")))
            Settings.Set("ToolDownloadCustomModrinth", Math.Max(0, Settings.Get(Of Integer)("ToolDownloadModrinthSource")))
            Logger.Info("已保存自定义下载源快照")
        Catch ex As Exception
            Logger.Warn(ex, "保存自定义下载源快照失败")
        End Try
    End Sub

    ''' <summary>上一次同步时的模式，用来判断「是不是刚离开自定义」。</summary>
    Private Shared _LastSourceMode As Integer = -1

    ''' <summary>
    ''' 源模式切换后的界面同步。
    ''' <para/>核心规则：模板模式绝不写那五个设置项。
    ''' 模板值只在读取时覆盖（见 DlSourceValue），用户的自定义组合原封不动留在设置里，
    ''' 所以切回自定义时不需要「还原」，该是什么就是什么。
    ''' 以前模板会把这五项直接改掉，于是「用过模板」本身就永久污染了自定义的选项，
    ''' 甚至切到国内再切全球都会把自定义快照覆盖成模板值。
    ''' 这里只负责切换面板显隐、维护快照与刷新界面。
    ''' </summary>
    Private Sub ApplySourceMode()
        Try
            AniControlEnabled += 1
            Dim Mode As Integer = Settings.Get(Of Integer)("ToolDownloadSourceMode")
            If Mode = 1 Then
                '自定义：设置里本来就是用户的值，只需要把面板显示出来
                PanSourceCustom.Visibility = Visibility.Visible
                PanSourcePreset.Visibility = Visibility.Collapsed
            Else
                '模板：只在刚离开自定义的那一刻存快照，之后切环境都不再覆盖
                If _LastSourceMode = 1 Then SaveCustomSnapshot()
                PanSourceCustom.Visibility = Visibility.Collapsed
                PanSourcePreset.Visibility = Visibility.Visible
            End If
            _LastSourceMode = Mode
            SettingService.RefreshSettings(PanSourceCustom)
            Reload()
            AniControlEnabled -= 1
        Catch ex As Exception
            AniControlEnabled -= 1
            Logger.Error(ex, "应用下载源模式失败")
        End Try
    End Sub
    Public Sub Reload()
        SettingService.RefreshSettings(Me)
    End Sub
    Public Sub Reset()
        Try
            SettingService.ResetSettings(Me)
            Logger.Info("已初始化下载页设置")
            Hint("已初始化下载页设置！", HintType.Green, False)
        Catch ex As Exception
            Logger.Error(ex, "初始化下载页设置失败", LogBehavior.Alert)
        End Try
        '恢复默认后设置项已回到出厂值，快照也要跟着更新，
        '否则自定义模式里还会拿到恢复前存下的那一份
        SaveCustomSnapshot()
        _LastSourceMode = Settings.Get(Of Integer)("ToolDownloadSourceMode")
        Reload()
        RefreshSourceModePanels()
    End Sub

    ''' <summary>按当前模式显示 / 隐藏「网络环境」与「自定义」两块，模板模式下才显示环境选择。</summary>
    Private Sub RefreshSourceModePanels()
        Try
            Dim IsCustom As Boolean = Settings.Get(Of Integer)("ToolDownloadSourceMode") = 1
            If PanSourceCustom IsNot Nothing Then
                PanSourceCustom.Visibility = If(IsCustom, Visibility.Visible, Visibility.Collapsed)
            End If
            If PanSourcePreset IsNot Nothing Then
                PanSourcePreset.Visibility = If(IsCustom, Visibility.Collapsed, Visibility.Visible)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "刷新下载源模式界面失败")
        End Try
    End Sub

    ''' <summary>页面初始化期间为 True：此时 ComboBox 的 SelectionChanged 是程序填值造成的，不是用户操作。</summary>
    Private _SuppressSourceModeEvent As Boolean = False

    Private Sub ComboDownloadSourceMode_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboDownloadSourceMode.SelectionChanged
        If _SuppressSourceModeEvent Then Return
        SyncSourceModeFromUser()
    End Sub

    Private Sub ComboDownloadSourcePreset_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboDownloadSourcePreset.SelectionChanged
        If _SuppressSourceModeEvent Then Return
        SyncSourceModeFromUser()
    End Sub

    ''' <summary>
    ''' 用户切换「选择方式 / 网络环境」后的同步。
    ''' <para/>放到 Background 优先级：ComboBox 的选中项变化先由 SettingService 写盘，
    ''' 这里再按新值刷新界面，否则读到的还是旧模式。
    ''' </summary>
    Private Sub SyncSourceModeFromUser()
        Dispatcher.BeginInvoke(New Action(Sub()
                                              ApplySourceMode()
                                              RefreshSourceModePanels()
                                          End Sub), Windows.Threading.DispatcherPriority.Background)
    End Sub

    '滑动条
    Private Sub SliderLoad()
        SliderDownloadThread.GetHintText = Function(v) v + 1
        SliderDownloadSpeed.GetHintText =
        Function(v)
            Select Case v
                Case Is <= 14
                    Return (v + 1) * 0.1 & " M/s"
                Case Is <= 31
                    Return (v - 11) * 0.5 & " M/s"
                Case Is <= 41
                    Return (v - 21) & " M/s"
                Case Else
                    Return "无限制"
            End Select
        End Function
        '慢速重连：速度 1 KB/s ~ 1 MB/s（滑条 0~1023 对应 1~1024 KB/s）
        SliderDownloadSlowSpeed.GetHintText = Function(v) (v + 1) & " KB/s"
        '慢速重连：时长 1~20 秒（滑条 0~19 对应 1~20 秒）
        SliderDownloadSlowWindow.GetHintText = Function(v) (v + 1) & " 秒"
    End Sub
    Private Sub SliderDownloadThread_PreviewChange(sender As Object, e As RouteEventArgs) Handles SliderDownloadThread.PreviewChange
        If SliderDownloadThread.Value < 100 Then Return
        If Not Settings.Get(Of Boolean)("HintDownloadThread") Then
            Settings.Set("HintDownloadThread", True)
            MyMsgBox("下载线程数过多时会出现明显卡顿。" & vbCrLf &
                     "通常 64 线程已满足多数下载需求，更高的线程数并无必要。", "警告", "我知道了", IsWarn:=True)
        End If
    End Sub

    ''' <summary>
    ''' 启动器是否已经是最新版？
    ''' 若返回 Nothing，则代表无更新缓存文件或出错。
    ''' </summary>
    Public Shared Function IsLauncherNewest() As Boolean?
        '缘启不包含自动更新功能，始终视为最新版
        Return True
    End Function

End Class
