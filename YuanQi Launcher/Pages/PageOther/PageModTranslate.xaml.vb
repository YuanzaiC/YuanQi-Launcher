Imports System.Collections.ObjectModel
Imports System.Diagnostics
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Documents
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Animation
Imports System.Windows.Media.Effects
Imports System.Windows.Media.Media3D
Imports System.Windows.Threading
Imports WPath = System.Windows.Shapes.Path
Imports WEllipse = System.Windows.Shapes.Ellipse

''' <summary>
''' 工具箱 · 模组翻译：左侧模组列表与翻译队列，右侧管理资源包里包含哪些模组的译文，
''' 底部实时日志默认收起、可按需展开。
''' </summary>
Public Class PageModTranslate

    Public Class ModRowUi
        Public Info As ModTranslate.ModTranslateFileInfo
        Public Owner As PageModTranslate
        Public Host As Border
        Public Head As Grid
        Public NameText As TextBlock
        Public FileNameText As TextBlock
        Public CoverageRun As Run
        Public StatusText As TextBlock
        Public PulseDot As WEllipse
        Public ActionButton As Button
        Public Chevron As WPath
        Public DetailHost As Border
        Public DetailStats As Grid
        Public DetailEmptyText As TextBlock
        Public StatLabels As New List(Of TextBlock)
        Public StatValues As New List(Of TextBlock)
        Public DetailFootPath As TextBlock
        Public DetailFootNs As TextBlock
        Public IsExpanded As Boolean
        Public LastCategory As String = ""
        ''' <summary>列表虚拟化时，只有滚到可见区域的条目才会创建视觉树。</summary>
        Public ReadOnly Property HostView As Border
            Get
                Return Owner.EnsureRowHost(Me)
            End Get
        End Property
    End Class

    Public Class PackModRowUi
        Public PackItem As ModTranslate.ModTranslatePackMod
        Public Owner As PageModTranslate
        Public FilePath As String = ""
        Public Included As Boolean
        Public Keys As Integer
        Public Root As Border
        Public NameText As TextBlock
        Public SubText As TextBlock
        Public Avatar As Border
        Public Switch As CheckBox
        ''' <summary>右侧资源包列表同样按可见区域延迟创建视觉树。</summary>
        Public ReadOnly Property RootView As Border
            Get
                Return Owner.EnsurePackRowRoot(Me)
            End Get
        End Property
    End Class

    Private Const LogCollapsedHeight As Double = 38
    Private Const LogExpandedHeight As Double = 182
    Private Shared ReadOnly AddedRegex As New Regex("新增\s*(\d+)\s*条", RegexOptions.Compiled)

    Private Shared ReadOnly ToneBgs As String() = {"#EEF6E8", "#EBF4F1", "#F4F5E8", "#F7F1E7", "#EEF1F7", "#F4EEF6"}
    Private Shared ReadOnly ToneInks As String() = {"#397226", "#2B6D5C", "#5C6825", "#79592C", "#3E5680", "#6A4C78"}
    Private Shared ReadOnly ToneLines As String() = {"#D1E4C5", "#C8E0D8", "#DDE1C3", "#E4D7C3", "#D2DAEB", "#E1D3E7"}

    Private ReadOnly _Rows As New List(Of ModRowUi)
    '<summary>虚拟化列表实际绑定的可见条目集合；翻译状态变化时做增量同步，不重置列表滚动位置。</summary>
    Private ReadOnly _VisibleRows As New ObservableCollection(Of ModRowUi)
    Private ReadOnly _RowByPath As New Dictionary(Of String, ModRowUi)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _PackRows As New List(Of PackModRowUi)
    Private ReadOnly _ExternalFiles As New List(Of String)
    Private ReadOnly _LogDisplayLines As New List(Of String)

    Private _RefreshGeneration As Integer
    Private _ScanCts As CancellationTokenSource
    Private _HandlersHooked As Boolean
    Private _ScanInfos As New List(Of ModTranslate.ModTranslateFileInfo)
    Private _ActiveFilter As String = "all"
    Private _SearchText As String = ""
    Private _Scanning As Boolean
    Private _VisibleCount As Integer
    Private _HasInstance As Boolean
    Private _CurrentModsFolder As String = ""
    Private _CurrentPackPath As String = ""
    Private _CurrentPackDir As String = ""
    Private _SuppressPackSwitch As Boolean
    Private _SuppressCfpaSwitch As Boolean
    Private _PackToggleBusy As Boolean
    Private _LogExpanded As Boolean
    Private _IdleSummary As String = "最近一次：等待开始翻译"
    Private _CopyResetTimer As DispatcherTimer
    Private _AnimateNextScan As Boolean = True
    Private _LogAnimToken As Integer

    Private Sub PageModTranslate_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        If Not _HandlersHooked Then
            _HandlersHooked = True
            AddHandler ModTranslate.LogAdded, AddressOf OnTranslateLogAdded
            AddHandler ModTranslate.FileStateChanged, AddressOf OnTranslateFileStateChanged
            AddHandler ModTranslate.JobRunningChanged, AddressOf OnTranslateJobRunningChanged
            AddHandler Me.PreviewKeyDown, AddressOf PageModTranslate_PreviewKeyDown
            AddHandler Me.PreviewMouseDown, AddressOf PageModTranslate_PreviewMouseDown
        End If
        UpdateEngineChip()
        RenderLogHistory()
        SetLogExpanded(ModTranslate.IsRunning, False)
        If PanModList.ItemsSource Is Nothing Then PanModList.ItemsSource = _VisibleRows
        RefreshList(True, False)
        RefreshPackPanel()
        SyncRunningUi()
    End Sub

    Private Sub PageModTranslate_Unloaded(sender As Object, e As RoutedEventArgs) Handles Me.Unloaded
        If _HandlersHooked Then
            _HandlersHooked = False
            RemoveHandler ModTranslate.LogAdded, AddressOf OnTranslateLogAdded
            RemoveHandler ModTranslate.FileStateChanged, AddressOf OnTranslateFileStateChanged
            RemoveHandler ModTranslate.JobRunningChanged, AddressOf OnTranslateJobRunningChanged
            RemoveHandler Me.PreviewKeyDown, AddressOf PageModTranslate_PreviewKeyDown
            RemoveHandler Me.PreviewMouseDown, AddressOf PageModTranslate_PreviewMouseDown
        End If
        If PopVersion IsNot Nothing Then PopVersion.IsOpen = False
        If PopEngine IsNot Nothing Then PopEngine.IsOpen = False
        If _CopyResetTimer IsNot Nothing Then _CopyResetTimer.Stop()
        CancelScan()
    End Sub

    Private Sub CancelScan()
        If _ScanCts IsNot Nothing Then
            Try
                _ScanCts.Cancel()
            Catch
            End Try
        End If
    End Sub

    Private Sub PageModTranslate_PageExit() Handles Me.PageExit
        CancelScan()
        AniStop("ModTranslate Enter")
        AniStop("ModTranslate Rows Enter")
        If PopVersion IsNot Nothing Then PopVersion.IsOpen = False
        If PopEngine IsNot Nothing Then PopEngine.IsOpen = False
    End Sub

    ''' <summary>
    ''' 页面进入动画：页头、主工作区、实时日志自上而下逐块淡入上浮，
    ''' 列表里已有的模组条目随后错峰跟进。
    ''' </summary>
    Public Overrides Sub TriggerEnterAnimation(ParamArray Elements As FrameworkElement())
        Dim Blocks As FrameworkElement() = {PanHeader, PanWorkspace, PanLogCard}
        Try
            For Each El In Elements
                If El Is Nothing Then Continue For
                El.Visibility = Visibility.Visible
                El.Opacity = 1
                For Each Ctl As FrameworkElement In GetAllAnimControls(El, True)
                    Ctl.Opacity = 1
                    Ctl.IsHitTestVisible = True
                    If TypeOf Ctl.RenderTransform Is TranslateTransform Then Ctl.RenderTransform = Nothing
                Next
            Next
            For Each Row In _Rows
                If Row.Host Is Nothing Then Continue For
                Row.Host.Opacity = 1
                Row.Host.RenderTransform = Nothing
            Next
            AniStop("ModTranslate Enter")
            AniStop("ModTranslate Rows Enter")

            If AniControlEnabled <> 0 Then
                For Each Blk In Blocks
                    If Blk IsNot Nothing Then
                        Blk.Opacity = 1
                        Blk.RenderTransform = Nothing
                    End If
                Next
                PageOnEnterAnimationFinished()
                Return
            End If

            Dim Anims As New List(Of AniData)
            Dim Delay As Integer = 0
            For Each Blk In Blocks
                If Blk Is Nothing Then Continue For
                Blk.Opacity = 0
                Blk.RenderTransform = New TranslateTransform(0, 14)
                Anims.Add(AaOpacity(Blk, 1, 230, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Blk, -14, 320, Delay, New AniEaseOutFluent(AniEasePower.Middle)))
                Delay += 40
            Next
            Anims.Add(AaCode(Sub() PageOnEnterAnimationFinished(),, True))
            AniStart(Anims.ToArray(), "ModTranslate Enter")
            If _Rows.Count > 0 Then PlayRowsEnter(105)
        Catch ex As Exception
            Logger.Warn(ex, "模组翻译进入动画失败")
            For Each Blk In Blocks
                If Blk IsNot Nothing Then
                    Blk.Opacity = 1
                    Blk.RenderTransform = Nothing
                End If
            Next
            Try
                PageOnEnterAnimationFinished()
            Catch
            End Try
        End Try
    End Sub

    ''' <summary>模组列表里的条目错峰淡入上浮，只给当前已显示的少量条目做动画，大型整合包直接跳过避免掉帧。</summary>
    Private Sub PlayRowsEnter(Optional StartDelay As Integer = 40)
        AniStop("ModTranslate Rows Enter")
        For Each Row In _Rows
            If Row.Host Is Nothing Then Continue For
            Row.Host.Opacity = 1
            Row.Host.RenderTransform = Nothing
        Next
        If AniControlEnabled <> 0 OrElse _Rows.Count > 60 Then Return

        Dim Anims As New List(Of AniData)
        Dim Delay As Integer = StartDelay
        Dim Index As Integer = 0
        For Each Row In _Rows
            If Row.Host Is Nothing Then Continue For
            If Index >= 10 Then Exit For
            Row.Host.Opacity = 0
            Row.Host.RenderTransform = New TranslateTransform(0, 8)
            Anims.Add(AaOpacity(Row.Host, 1, 190, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
            Anims.Add(AaTranslateY(Row.Host, -8, 250, Delay, New AniEaseOutFluent(AniEasePower.Middle)))
            Delay += 24
            Index += 1
        Next
        If Anims.Count > 0 Then AniStart(Anims.ToArray(), "ModTranslate Rows Enter")
    End Sub

    Private Sub PageModTranslate_PreviewKeyDown(sender As Object, e As KeyEventArgs)
        If (e.Key = Key.Oem2 OrElse e.Key = Key.Divide) Then
            Dim Focused = Keyboard.FocusedElement
            If Focused Is TxtSearch OrElse TypeOf Focused Is TextBox Then Return
            TxtSearch.Focus()
            e.Handled = True
        ElseIf e.Key = Key.Escape Then
            If TxtSearch.IsKeyboardFocusWithin AndAlso TxtSearch.Text <> "" Then
                TxtSearch.Text = ""
                e.Handled = True
            End If
        End If
    End Sub

#Region "小工具"

    Private Shared Function HexBrush(Hex As String) As SolidColorBrush
        Dim C = DirectCast(ColorConverter.ConvertFromString(Hex), Color)
        Dim B As New SolidColorBrush(C)
        B.Freeze()
        Return B
    End Function

    Private Shared Function GetToneIndex(Key As String) As Integer
        If String.IsNullOrEmpty(Key) Then Return 0
        Dim Sum As Integer = 0
        For Each Ch In Key
            Sum = (Sum + AscW(Ch)) Mod 9973
        Next
        Return Sum Mod 6
    End Function

    Private Shared Function GetInitial(Name As String) As String
        If String.IsNullOrWhiteSpace(Name) Then Return "?"
        Dim Parts = Name.Trim().Split({" "c, "-"c, "_"c}, StringSplitOptions.RemoveEmptyEntries)
        Dim Result As New Text.StringBuilder()
        For Each P In Parts
            If P.Length = 0 Then Continue For
            Dim Ch = P(0)
            If Char.IsLetterOrDigit(Ch) Then
                Result.Append(Char.ToUpperInvariant(Ch))
                If Result.Length >= 2 Then Exit For
            End If
        Next
        If Result.Length = 0 Then Result.Append(Char.ToUpperInvariant(Name.Trim()(0)))
        Return Result.ToString()
    End Function

    Private Shared Function ParseAddedCount(Detail As String) As Integer
        If String.IsNullOrEmpty(Detail) Then Return 0
        Dim M = AddedRegex.Match(Detail)
        If Not M.Success Then Return 0
        Dim V As Integer
        If Integer.TryParse(M.Groups(1).Value, V) Then Return V
        Return 0
    End Function

    Private Shared Function FormatCount(V As Integer) As String
        Return V.ToString("N0")
    End Function

    Private Shared Function FormatFileSize(Bytes As Long) As String
        If Bytes >= 1048576 Then Return (Bytes / 1048576.0).ToString("0.0") & " MB"
        If Bytes >= 1024 Then Return (Bytes / 1024.0).ToString("0") & " KB"
        Return Bytes & " B"
    End Function

    Private Shared Function FormatUpdatedTime(T As DateTime) As String
        If T.Date = DateTime.Today Then Return "今天 " & T.ToString("HH:mm")
        If T.Year = DateTime.Now.Year Then Return T.ToString("M月d日 HH:mm")
        Return T.ToString("yyyy年M月d日 HH:mm")
    End Function

    Private Shared Function IsWithin(Source As Object, Container As DependencyObject) As Boolean
        If Source Is Nothing OrElse Container Is Nothing Then Return False
        Dim Cur = TryCast(Source, DependencyObject)
        While Cur IsNot Nothing
            If Cur Is Container Then Return True
            If TypeOf Cur Is Visual OrElse TypeOf Cur Is Visual3D Then
                Cur = VisualTreeHelper.GetParent(Cur)
            Else
                Cur = TryCast(LogicalTreeHelper.GetParent(Cur), DependencyObject)
            End If
        End While
        Return False
    End Function

    Private Shared Function FindVisualAncestorButton(Source As Object, StopAt As DependencyObject) As Button
        Dim Cur = TryCast(Source, DependencyObject)
        While Cur IsNot Nothing
            If Cur Is StopAt Then Return Nothing
            Dim Btn = TryCast(Cur, Button)
            If Btn IsNot Nothing Then Return Btn
            If TypeOf Cur Is Visual OrElse TypeOf Cur Is Visual3D Then
                Cur = VisualTreeHelper.GetParent(Cur)
            Else
                Cur = TryCast(LogicalTreeHelper.GetParent(Cur), DependencyObject)
            End If
        End While
        Return Nothing
    End Function

    Private Sub PageModTranslate_PreviewMouseDown(sender As Object, e As MouseButtonEventArgs)
        If PopVersion Is Nothing OrElse PopEngine Is Nothing Then Return
        Dim Src = e.OriginalSource
        If PopVersion.IsOpen AndAlso Not IsWithin(Src, BtnVersionChip) Then PopVersion.IsOpen = False
        If PopEngine.IsOpen AndAlso Not IsWithin(Src, BtnEngineChip) Then PopEngine.IsOpen = False
    End Sub

    Private Sub SetChevronAngle(El As FrameworkElement, Angle As Double, Animate As Boolean)
        If El Is Nothing Then Return
        Dim Rot = TryCast(El.RenderTransform, RotateTransform)
        If Rot Is Nothing Then
            Rot = New RotateTransform(0)
            El.RenderTransform = Rot
            El.RenderTransformOrigin = New Point(0.5, 0.5)
        End If
        If Animate AndAlso AniControlEnabled = 0 Then
            Dim Current = Rot.Angle
            Dim Anim As New DoubleAnimation(Current, Angle, TimeSpan.FromMilliseconds(180)) With {
                .EasingFunction = New QuadraticEase With {.EasingMode = EasingMode.EaseOut}
            }
            Rot.BeginAnimation(RotateTransform.AngleProperty, Anim)
        Else
            Rot.BeginAnimation(RotateTransform.AngleProperty, Nothing)
            Rot.Angle = Angle
        End If
    End Sub

#End Region

#Region "页头：版本 / 翻译通道"

    Private Sub UpdateInstanceHeader(Inst As McInstance, ModsFolder As String, PackDir As String, PackPath As String)
        _HasInstance = Inst IsNot Nothing
        Dim NameText = If(Inst Is Nothing OrElse String.IsNullOrWhiteSpace(Inst.Name), "未选择版本", Inst.Name)
        LabChipVersion.Text = NameText
        BtnVersionChip.ToolTip = "当前版本：" & NameText & "（点击查看目录）"
        LabPopVersionName.Text = NameText
        If Inst IsNot Nothing Then
            LabPopModsPath.Text = If(String.IsNullOrWhiteSpace(ModsFolder), "未找到 mods 目录", ModsFolder)
            LabPopModsPath.ToolTip = LabPopModsPath.Text
            LabPopPackPath.Text = If(String.IsNullOrWhiteSpace(PackDir), "未找到 resourcepacks 目录", PackDir)
            LabPopPackPath.ToolTip = LabPopPackPath.Text
            BtnOpenVersionDir.IsEnabled = True
        Else
            LabPopModsPath.Text = "未选择版本"
            LabPopModsPath.ToolTip = Nothing
            LabPopPackPath.Text = "未选择版本"
            LabPopPackPath.ToolTip = Nothing
            BtnOpenVersionDir.IsEnabled = False
        End If
    End Sub

    Private Sub UpdateEngineChip()
        Try
            Dim Engine = ModTranslate.GetEngine()
            Dim Online = ModTranslate.GetCfpaOnline()
            LabEngineChip.Text = If(Engine = 1, "AI 翻译", "微软翻译")
            LabCfpaChip.Text = If(Online, "CFPA 联网", "CFPA 已关")
            LabCfpaChip.Foreground = HexBrush(If(Online, "#5A7E4E", "#A5ADA2"))
            BdrMsCurrent.Visibility = If(Engine = 0, Visibility.Visible, Visibility.Collapsed)
            BdrAiCurrent.Visibility = If(Engine = 1, Visibility.Visible, Visibility.Collapsed)
            BtnEngineChip.ToolTip = "翻译通道：" & If(Engine = 1, "AI 翻译", "微软翻译") & " · CFPA 联网匹配" & If(Online, "已开启", "已关闭")
            _SuppressCfpaSwitch = True
            ChkCfpaOnline.IsChecked = Online
            _SuppressCfpaSwitch = False
        Catch ex As Exception
            Logger.Warn(ex, "更新模组翻译通道信息失败")
        End Try
    End Sub

    Private Sub BtnVersionChip_Click(sender As Object, e As RoutedEventArgs)
        If PopEngine.IsOpen Then PopEngine.IsOpen = False
        If PopVersion.IsOpen Then
            PopVersion.IsOpen = False
            Return
        End If
        UpdateEngineChip()
        PopVersion.HorizontalOffset = Math.Min(0.0, BtnVersionChip.ActualWidth - 326.0)
        PopVersion.VerticalOffset = 0
        PopVersion.IsOpen = True
        SetChevronAngle(IcVersionChev, 180, True)
    End Sub

    Private Sub PopVersion_Closed(sender As Object, e As EventArgs)
        SetChevronAngle(IcVersionChev, 0, True)
    End Sub

    Private Sub BtnEngineChip_Click(sender As Object, e As RoutedEventArgs)
        If PopVersion.IsOpen Then PopVersion.IsOpen = False
        If PopEngine.IsOpen Then
            PopEngine.IsOpen = False
            Return
        End If
        UpdateEngineChip()
        PopEngine.HorizontalOffset = Math.Min(0.0, BtnEngineChip.ActualWidth - 302.0)
        PopEngine.VerticalOffset = 0
        PopEngine.IsOpen = True
        SetChevronAngle(IcEngineChev, 180, True)
    End Sub

    Private Sub PopEngine_Closed(sender As Object, e As EventArgs)
        SetChevronAngle(IcEngineChev, 0, True)
    End Sub

    Private Sub BtnOpenVersionDir_Click(sender As Object, e As RoutedEventArgs)
        PopVersion.IsOpen = False
        If Not _HasInstance OrElse McInstanceSelected Is Nothing Then
            Hint("请先选择一个游戏版本。", HintType.Red)
            Return
        End If
        Try
            Dim Dir = If(McInstanceSelected.PathIndie, "")
            If String.IsNullOrWhiteSpace(Dir) OrElse Not IO.Directory.Exists(Dir) Then
                Hint("找不到当前版本的目录。", HintType.Red)
                Return
            End If
            OpenExplorer(Dir)
        Catch ex As Exception
            Logger.Warn(ex, "打开版本目录失败")
            Hint("打开目录失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub BtnOpenPackDir_Click(sender As Object, e As RoutedEventArgs)
        If Not _HasInstance OrElse String.IsNullOrWhiteSpace(_CurrentPackDir) Then
            Hint("请先选择一个游戏版本。", HintType.Red)
            Return
        End If
        Try
            IO.Directory.CreateDirectory(_CurrentPackDir)
            OpenExplorer(_CurrentPackDir)
        Catch ex As Exception
            Logger.Warn(ex, "打开资源包目录失败")
            Hint("打开目录失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub ChkCfpaOnline_Changed(sender As Object, e As RoutedEventArgs)
        If _SuppressCfpaSwitch OrElse Not IsLoaded Then Return
        Try
            Dim Want = ChkCfpaOnline.IsChecked = True
            Settings.Set("ToolModTranslateCfpaOnline", Want)
            UpdateEngineChip()
        Catch ex As Exception
            Logger.Warn(ex, "保存 CFPA 联网匹配设置失败")
        End Try
    End Sub

    Private Sub BtnOpenTranslateSettings_Click(sender As Object, e As RoutedEventArgs)
        PopEngine.IsOpen = False
        FrmMain.PageChange(FormMain.PageType.Setup, FormMain.PageSubType.SetupLink)
    End Sub

#End Region

#Region "模组列表与扫描"

    Private Sub RefreshList(Optional ClearStates As Boolean = True, Optional KeepRows As Boolean = False)
        _RefreshGeneration += 1
        Dim Gen = _RefreshGeneration
        If ClearStates AndAlso Not ModTranslate.IsRunning Then ModTranslate.ClearFinishedFileStates()

        Dim Inst = McInstanceSelected
        Dim ModsFolder = ModTranslate.GetModsFolder(Inst)
        Dim PackDir = ""
        Dim PackPath = ""
        If Inst IsNot Nothing Then
            Try
                If Not String.IsNullOrWhiteSpace(Inst.PathIndie) Then
                    PackDir = IO.Path.Combine(Inst.PathIndie, "resourcepacks")
                    PackPath = IO.Path.Combine(PackDir, ModTranslate.PackName)
                End If
            Catch ex As Exception
                Logger.Warn(ex, "计算模组翻译输出路径失败")
            End Try
        End If
        _CurrentModsFolder = ModsFolder
        _CurrentPackDir = PackDir
        _CurrentPackPath = PackPath
        UpdateInstanceHeader(Inst, ModsFolder, PackDir, PackPath)

        _Scanning = True
        _AnimateNextScan = Not KeepRows
        CancelScan()
        Dim ScanCts As New CancellationTokenSource
        _ScanCts = ScanCts
        Dim Token = ScanCts.Token
        If Not KeepRows Then
            _Rows.Clear()
            _RowByPath.Clear()
            _VisibleRows.Clear()
            PanEmpty.Visibility = Visibility.Visible
            LabEmptyTitle.Text = "正在读取模组列表…"
            LabEmptyHint.Text = "马上就好"
            BtnClearFilter.Visibility = Visibility.Collapsed
            LabModCount.Text = "正在读取…"
        Else
            PanModList.Opacity = 0.42
        End If
        SyncRunningUi()

        Dim ExternalSnapshot As New List(Of String)(_ExternalFiles)
        '放到低优先级后台线程并分批让出时间片，避免整合包里上百个 jar 一起解压时抢占前台导致整机卡顿
        Dim ScanThread As New Thread(
            Sub()
                ScanModsInBackground(Gen, ModsFolder, PackPath, ExternalSnapshot, Inst IsNot Nothing, Token)
            End Sub)
        ScanThread.IsBackground = True
        ScanThread.Priority = ThreadPriority.BelowNormal
        ScanThread.Start()
    End Sub

    Private Sub ScanModsInBackground(Gen As Integer, ModsFolder As String, PackPath As String,
                                     ExternalFiles As List(Of String), HasInstance As Boolean,
                                     Token As CancellationToken)
        Dim Infos As New List(Of ModTranslate.ModTranslateFileInfo)
        Try
            If Token.IsCancellationRequested Then Return
            If Not ModTranslate.IsRunning Then ModTranslate.EnsurePackIcon(PackPath)
            If Token.IsCancellationRequested Then Return
            Dim PackIndex = ModTranslate.LoadPackLanguageIndex(PackPath)
            If Token.IsCancellationRequested Then Return
            Dim Seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim AllFiles As New List(Of String)
            For Each P In ModTranslate.ListModJars(ModsFolder)
                If Seen.Add(P) Then AllFiles.Add(P)
            Next
            For Each P In ExternalFiles
                Try
                    Dim Full = IO.Path.GetFullPath(P)
                    If IO.File.Exists(Full) AndAlso Seen.Add(Full) Then AllFiles.Add(Full)
                Catch
                End Try
            Next

            Dim ModsFull = ""
            Try
                If Not String.IsNullOrWhiteSpace(ModsFolder) Then
                    ModsFull = IO.Path.GetFullPath(ModsFolder).TrimEnd("\"c) & "\"
                End If
            Catch
            End Try

            Dim SliceWatch As Stopwatch = Stopwatch.StartNew()
            For Each P In AllFiles
                If Token.IsCancellationRequested Then Return
                Dim Info = ModTranslate.InspectModFile(P, PackIndex)
                Try
                    Dim Full = IO.Path.GetFullPath(P)
                    Info.FilePath = Full
                    Info.IsExternal = ModsFull = "" OrElse Not Full.StartsWith(ModsFull, StringComparison.OrdinalIgnoreCase)
                Catch
                    Info.IsExternal = True
                End Try
                Infos.Add(Info)
                '每连续占用一小段时间就让出一次 CPU，避免首次扫描上百个 jar 时整机都跟着卡
                If SliceWatch.ElapsedMilliseconds >= 80 Then
                    Thread.Sleep(12)
                    SliceWatch.Restart()
                End If
            Next

            If Token.IsCancellationRequested Then Return
            Infos.Sort(AddressOf CompareModInfo)
        Catch ex As Exception
            Logger.Warn(ex, "扫描模组列表失败")
        End Try
        If Token.IsCancellationRequested Then Return

        RunInUi(
            Sub()
                ApplyScanResult(Gen, Infos, HasInstance, ModsFolder, PackPath)
            End Sub)
    End Sub

    Private Function CompareModInfo(A As ModTranslate.ModTranslateFileInfo, B As ModTranslate.ModTranslateFileInfo) As Integer
        Dim RA = GetInfoSortRank(A)
        Dim RB = GetInfoSortRank(B)
        If RA <> RB Then Return RA.CompareTo(RB)
        Dim C = StringComparer.CurrentCultureIgnoreCase.Compare(A.DisplayName, B.DisplayName)
        If C <> 0 Then Return C
        Return StringComparer.OrdinalIgnoreCase.Compare(A.FileName, B.FileName)
    End Function

    Private Function GetInfoSortRank(Info As ModTranslate.ModTranslateFileInfo) As Integer
        Dim St = ModTranslate.GetFileState(Info.FilePath)
        If St IsNot Nothing Then
            Select Case St.State
                Case ModTranslate.StateWaiting, ModTranslate.StateRunning
                    Return -1
                Case ModTranslate.StateDone
                    Return 2
            End Select
        End If
        If Info.ErrorText <> "" Then Return 5
        If Info.IsMissingLanguage OrElse Info.TotalKeys <= 0 Then Return 4
        If Info.IsOwnComplete Then Return 3
        If Info.IsPackComplete Then Return 2
        Return 0
    End Function

    Private Sub ApplyScanResult(Gen As Integer, Infos As List(Of ModTranslate.ModTranslateFileInfo),
                                HasInstance As Boolean, ModsFolder As String, PackPath As String)
        If Gen <> _RefreshGeneration Then Return
        _Scanning = False
        _ScanInfos = Infos
        PanModList.Opacity = 1
        _HasInstance = HasInstance
        _CurrentModsFolder = ModsFolder
        _CurrentPackPath = PackPath
        '_Rows 重建期间先解绑，批量填好可见集合后再一次性交回虚拟化列表，避免上百次逐条通知
        PanModList.ItemsSource = Nothing
        _Rows.Clear()
        _RowByPath.Clear()
        _VisibleRows.Clear()
        LabModCount.Text = Infos.Count & " 个模组"

        '只建立轻量的数据对象，条目的视觉树交给虚拟化列表在滚入可见区域时再创建
        For Each Info In Infos
            Dim Row As New ModRowUi With {.Info = Info, .Owner = Me}
            _Rows.Add(Row)
            If Not String.IsNullOrEmpty(Info.FilePath) Then _RowByPath(Info.FilePath) = Row
        Next
        RefreshPackPanel()
        UpdateListStatsAndFilter()
        PanModList.ItemsSource = _VisibleRows
        UpdateEmptyState()
        If _AnimateNextScan AndAlso Infos.Count <= 60 Then
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, New Action(
                Sub()
                    If Gen = _RefreshGeneration Then PlayRowsEnter(115)
                End Sub))
        End If
        SyncRunningUi()
        UpdateJobSummary()
    End Sub

    ''' <summary>条目滚入可见区域时创建视觉树，并套用当前状态。</summary>
    Private Function EnsureRowHost(Row As ModRowUi) As Border
        If Row.Host Is Nothing Then
            BuildRowVisual(Row)
            ApplyRowVisual(Row)
            If Row.LastCategory = "" Then Row.LastCategory = GetRowCategory(Row)
        End If
        Return Row.Host
    End Function

    Private Sub BuildRowVisual(Row As ModRowUi)
        Dim Info = Row.Info
        Dim Tone = GetToneIndex(Info.DisplayName)
        Dim DisplayName = If(String.IsNullOrWhiteSpace(Info.DisplayName), Info.FileName, Info.DisplayName)

        Dim Host As New Border With {
            .Background = Brushes.White,
            .BorderBrush = HexBrush("#E8EBE6"),
            .BorderThickness = New Thickness(1),
            .CornerRadius = New CornerRadius(10),
            .Margin = New Thickness(0, 0, 0, 6),
            .SnapsToDevicePixels = True
        }
        Dim Layout As New Grid()
        Layout.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        Layout.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        Dim Head As New Grid With {.Cursor = Cursors.Hand, .Background = Brushes.Transparent, .Margin = New Thickness(10, 8, 10, 8)}
        Head.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Head.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Head.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(146)})
        Head.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Head.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(11)})

        '头像
        Dim Avatar As New Border With {
            .Width = 32,
            .Height = 32,
            .CornerRadius = New CornerRadius(8),
            .Background = HexBrush(ToneBgs(Tone)),
            .BorderBrush = HexBrush(ToneLines(Tone)),
            .BorderThickness = New Thickness(1),
            .Margin = New Thickness(0, 0, 9, 0),
            .VerticalAlignment = VerticalAlignment.Center
        }
        Dim AvatarText As New TextBlock With {
            .Text = GetInitial(DisplayName),
            .FontSize = 10.5,
            .FontWeight = FontWeights.Bold,
            .Foreground = HexBrush(ToneInks(Tone)),
            .HorizontalAlignment = HorizontalAlignment.Center,
            .VerticalAlignment = VerticalAlignment.Center
        }
        Avatar.Child = AvatarText
        Grid.SetColumn(Avatar, 0)
        Head.Children.Add(Avatar)

        '名称 + 文件名 / 覆盖率
        Dim InfoPanel As New StackPanel With {.Margin = New Thickness(0, 0, 9, 0), .VerticalAlignment = VerticalAlignment.Center}
        Dim NameLine As New Grid()
        NameLine.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        NameLine.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Dim NameText As New TextBlock With {
            .Text = DisplayName,
            .FontSize = 12.5,
            .FontWeight = FontWeights.SemiBold,
            .Foreground = HexBrush("#272D26"),
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .VerticalAlignment = VerticalAlignment.Center,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .ToolTip = Info.FilePath
        }
        Grid.SetColumn(NameText, 0)
        NameLine.Children.Add(NameText)
        If Info.IsExternal Then
            Dim Badge As New Border With {
                .Height = 16,
                .CornerRadius = New CornerRadius(4),
                .Background = HexBrush("#F3F5F1"),
                .BorderBrush = HexBrush("#E4E8E1"),
                .BorderThickness = New Thickness(1),
                .Padding = New Thickness(5, 0, 5, 0),
                .Margin = New Thickness(6, 0, 0, 0),
                .VerticalAlignment = VerticalAlignment.Center
            }
            Badge.Child = New TextBlock With {.Text = "外部", .FontSize = 9.5, .Foreground = HexBrush("#858D82"), .VerticalAlignment = VerticalAlignment.Center}
            Grid.SetColumn(Badge, 1)
            NameLine.Children.Add(Badge)
        End If
        InfoPanel.Children.Add(NameLine)

        '文件名 · 覆盖率放在同一行，过长时整行省略，避免两段文字贴在一起
        Dim CoverageRun As New Run("")
        Dim FileBlock As New TextBlock With {
            .FontSize = 10.5,
            .Foreground = HexBrush("#939A91"),
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .Margin = New Thickness(0, 3, 0, 0),
            .ToolTip = Info.FilePath
        }
        FileBlock.Inlines.Add(New Run(Info.FileName) With {.Foreground = HexBrush("#939A91")})
        FileBlock.Inlines.Add(New Run(" · ") With {.Foreground = HexBrush("#C5CAC2")})
        FileBlock.Inlines.Add(CoverageRun)
        InfoPanel.Children.Add(FileBlock)
        Grid.SetColumn(InfoPanel, 1)
        Head.Children.Add(InfoPanel)

        '状态
        Dim StatusPanel As New StackPanel With {
            .Orientation = Orientation.Horizontal,
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Center,
            .Margin = New Thickness(0, 0, 9, 0)
        }
        Dim PulseDot As New WEllipse With {
            .Width = 6,
            .Height = 6,
            .Fill = HexBrush("#3D8A2D"),
            .Margin = New Thickness(0, 0, 5, 0),
            .VerticalAlignment = VerticalAlignment.Center,
            .Visibility = Visibility.Collapsed
        }
        Dim StatusText As New TextBlock With {
            .FontSize = 11.5,
            .TextAlignment = TextAlignment.Right,
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .VerticalAlignment = VerticalAlignment.Center,
            .MaxWidth = 124
        }
        StatusPanel.Children.Add(PulseDot)
        StatusPanel.Children.Add(StatusText)
        Grid.SetColumn(StatusPanel, 2)
        Head.Children.Add(StatusPanel)

        '操作按钮
        Dim Btn As New Button With {
            .Style = TryCast(FindResource("UiBtn"), Style),
            .Height = 26,
            .MinWidth = 58,
            .Padding = New Thickness(9, 0, 9, 0),
            .FontSize = 11.5,
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Center,
            .Margin = New Thickness(0, 0, 9, 0),
            .Content = "翻译"
        }
        Grid.SetColumn(Btn, 3)
        Head.Children.Add(Btn)

        '展开箭头
        Dim Chev As New WPath With {
            .Data = Geometry.Parse("M2.5,4 L5.5,7 L8.5,4"),
            .Stroke = HexBrush("#A3AAA1"),
            .StrokeThickness = 1.6,
            .StrokeStartLineCap = PenLineCap.Round,
            .StrokeEndLineCap = PenLineCap.Round,
            .StrokeLineJoin = PenLineJoin.Round,
            .Width = 11,
            .Height = 11,
            .Stretch = Stretch.None,
            .HorizontalAlignment = HorizontalAlignment.Center,
            .VerticalAlignment = VerticalAlignment.Center,
            .RenderTransform = New RotateTransform(0),
            .RenderTransformOrigin = New Point(0.5, 0.5)
        }
        Grid.SetColumn(Chev, 4)
        Head.Children.Add(Chev)
        Grid.SetRow(Head, 0)
        Layout.Children.Add(Head)

        '展开详情
        Dim DetailHost As New Border With {
            .Visibility = Visibility.Collapsed,
            .ClipToBounds = True,
            .Background = HexBrush("#F8FAF6"),
            .BorderBrush = HexBrush("#EDF1EA"),
            .BorderThickness = New Thickness(1),
            .CornerRadius = New CornerRadius(8),
            .Margin = New Thickness(51, 0, 10, 9),
            .Padding = New Thickness(10, 8, 10, 7),
            .MaxHeight = 0,
            .Opacity = 0
        }
        Dim DetailStack As New StackPanel()
        Dim StatsGrid As New Grid()
        For i = 0 To 4
            StatsGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Next
        Dim Labels = {"英文词条", "模组自带中文", "资源包已有", "合计覆盖", "待翻译"}
        Dim StatLabels As New List(Of TextBlock)
        Dim StatValues As New List(Of TextBlock)
        For i = 0 To 4
            Dim Cell As New Border With {
                .Background = Brushes.White,
                .BorderBrush = HexBrush("#EEF1EC"),
                .BorderThickness = New Thickness(1),
                .CornerRadius = New CornerRadius(6),
                .Padding = New Thickness(7, 4, 7, 5),
                .Margin = New Thickness(0, 0, If(i < 4, 5, 0), 0)
            }
            Dim CellStack As New StackPanel()
            Dim Lab As New TextBlock With {.Text = Labels(i), .FontSize = 9.5, .Foreground = HexBrush("#92998F"), .Margin = New Thickness(0, 0, 0, 2), .TextTrimming = TextTrimming.CharacterEllipsis}
            Dim Val As New TextBlock With {.Text = "0 条", .FontSize = 11.5, .FontWeight = FontWeights.SemiBold, .Foreground = HexBrush("#3D4A39"), .TextTrimming = TextTrimming.CharacterEllipsis}
            CellStack.Children.Add(Lab)
            CellStack.Children.Add(Val)
            Cell.Child = CellStack
            Grid.SetColumn(Cell, i)
            StatsGrid.Children.Add(Cell)
            StatLabels.Add(Lab)
            StatValues.Add(Val)
        Next
        DetailStack.Children.Add(StatsGrid)

        Dim EmptyText As New TextBlock With {
            .FontSize = 11,
            .Foreground = HexBrush("#7F877D"),
            .TextWrapping = TextWrapping.Wrap,
            .LineHeight = 18,
            .Visibility = Visibility.Collapsed,
            .Margin = New Thickness(1, 1, 1, 3)
        }
        DetailStack.Children.Add(EmptyText)

        Dim Foot As New Grid With {.Margin = New Thickness(0, 6, 0, 0)}
        Foot.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Foot.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Dim FootPath As New TextBlock With {.FontSize = 10, .Foreground = HexBrush("#969D93"), .TextTrimming = TextTrimming.CharacterEllipsis}
        Grid.SetColumn(FootPath, 0)
        Foot.Children.Add(FootPath)
        Dim FootNs As New TextBlock With {.FontSize = 10, .Foreground = HexBrush("#969D93"), .TextTrimming = TextTrimming.CharacterEllipsis, .MaxWidth = 150, .Margin = New Thickness(12, 0, 0, 0)}
        Grid.SetColumn(FootNs, 1)
        Foot.Children.Add(FootNs)
        DetailStack.Children.Add(Foot)
        DetailHost.Child = DetailStack
        Grid.SetRow(DetailHost, 1)
        Layout.Children.Add(DetailHost)

        Host.Child = Layout
        Row.Host = Host
        Row.Head = Head
        Row.NameText = NameText
        Row.CoverageRun = CoverageRun
        Row.StatusText = StatusText
        Row.PulseDot = PulseDot
        Row.ActionButton = Btn
        Row.Chevron = Chev
        Row.DetailHost = DetailHost
        Row.DetailStats = StatsGrid
        Row.DetailEmptyText = EmptyText
        Row.StatLabels = StatLabels
        Row.StatValues = StatValues
        Row.DetailFootPath = FootPath
        Row.DetailFootNs = FootNs
        Head.Tag = Row
        Host.Tag = Row
        Btn.Tag = Row
        AddHandler Btn.Click, AddressOf RowTranslate_Click
        AddHandler Head.MouseLeftButtonUp, AddressOf RowHead_MouseLeftButtonUp
        AddHandler Host.MouseEnter, AddressOf RowHost_MouseEnter
        AddHandler Host.MouseLeave, AddressOf RowHost_MouseLeave
    End Sub

    Private Sub RowHost_MouseEnter(sender As Object, e As MouseEventArgs)
        Dim Host = TryCast(sender, Border)
        Dim Row = TryCast(Host?.Tag, ModRowUi)
        If Row Is Nothing OrElse Row.IsExpanded Then Return
        Host.Background = HexBrush("#FCFDFC")
        Host.BorderBrush = HexBrush("#D6E3CF")
    End Sub

    Private Sub RowHost_MouseLeave(sender As Object, e As MouseEventArgs)
        Dim Host = TryCast(sender, Border)
        Dim Row = TryCast(Host?.Tag, ModRowUi)
        If Row Is Nothing OrElse Row.IsExpanded Then Return
        Host.Background = Brushes.White
        Host.BorderBrush = HexBrush("#E8EBE6")
    End Sub

    Private Sub RowHead_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
        Dim Head = TryCast(sender, Grid)
        Dim Row = TryCast(Head?.Tag, ModRowUi)
        If Row Is Nothing Then Return
        If FindVisualAncestorButton(e.OriginalSource, Head) IsNot Nothing Then Return
        ToggleRowDetail(Row)
    End Sub

    Private Sub SetRowOpenVisual(Row As ModRowUi, Open As Boolean)
        If Open Then
            Row.Host.Background = Brushes.White
            Row.Host.BorderBrush = HexBrush("#C4DCB6")
            Row.Host.Effect = New DropShadowEffect With {
                .BlurRadius = 11, .ShadowDepth = 3, .Direction = 270, .Opacity = 0.055,
                .Color = Color.FromRgb(42, 71, 30), .RenderingBias = RenderingBias.Performance
            }
            Row.Chevron.Stroke = HexBrush("#6F7F68")
        Else
            Row.Host.Background = Brushes.White
            Row.Host.BorderBrush = HexBrush("#E8EBE6")
            Row.Host.Effect = Nothing
            Row.Chevron.Stroke = HexBrush("#A3AAA1")
        End If
    End Sub

    Private Sub ToggleRowDetail(Row As ModRowUi)
        Dim Detail = Row.DetailHost
        If Not Row.IsExpanded Then
            Row.IsExpanded = True
            Detail.BeginAnimation(FrameworkElement.MaxHeightProperty, Nothing)
            Detail.Visibility = Visibility.Visible
            Detail.Opacity = 0
            '先解除 MaxHeight 限制再测量真实内容高度，否则测到的是被压成 0 的高度，展开后会只剩一条空条
            Detail.MaxHeight = Double.PositiveInfinity
            Dim ParentEl = TryCast(Detail.Parent, FrameworkElement)
            Dim W = If(ParentEl IsNot Nothing AndAlso ParentEl.ActualWidth > 0, ParentEl.ActualWidth, Math.Max(200.0, Row.Host.ActualWidth))
            Detail.Measure(New Size(W, Double.PositiveInfinity))
            Dim TargetH = Math.Max(Detail.DesiredSize.Height + 2, 80.0)
            Detail.MaxHeight = 0
            Dim HA As New DoubleAnimation(0, TargetH, TimeSpan.FromMilliseconds(240)) With {
                .EasingFunction = New QuadraticEase With {.EasingMode = EasingMode.EaseOut}
            }
            AddHandler HA.Completed, Sub(S, E)
                                      If Row.IsExpanded Then
                                          Detail.BeginAnimation(FrameworkElement.MaxHeightProperty, Nothing)
                                          Detail.MaxHeight = TargetH
                                      End If
                                  End Sub
            Detail.BeginAnimation(FrameworkElement.MaxHeightProperty, HA)
            Detail.BeginAnimation(UIElement.OpacityProperty, New DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)))
            SetChevronAngle(Row.Chevron, 180, True)
            SetRowOpenVisual(Row, True)
        Else
            Row.IsExpanded = False
            Dim StartH = If(Double.IsNaN(Detail.ActualHeight) OrElse Detail.ActualHeight <= 0, 0.0, Detail.ActualHeight)
            Detail.BeginAnimation(FrameworkElement.MaxHeightProperty, Nothing)
            Detail.MaxHeight = StartH
            Dim HA As New DoubleAnimation(StartH, 0, TimeSpan.FromMilliseconds(200)) With {
                .EasingFunction = New QuadraticEase With {.EasingMode = EasingMode.EaseIn}
            }
            AddHandler HA.Completed, Sub(S, E)
                                      If Not Row.IsExpanded Then
                                          Detail.Visibility = Visibility.Collapsed
                                          Detail.Opacity = 0
                                          Detail.BeginAnimation(FrameworkElement.MaxHeightProperty, Nothing)
                                          Detail.MaxHeight = 0
                                      End If
                                  End Sub
            Detail.BeginAnimation(FrameworkElement.MaxHeightProperty, HA)
            Detail.BeginAnimation(UIElement.OpacityProperty, New DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160)))
            SetChevronAngle(Row.Chevron, 0, True)
            SetRowOpenVisual(Row, False)
        End If
    End Sub

    Private Sub SetActionButton(Row As ModRowUi, Text As String, Enabled As Boolean, Kind As Integer)
        Dim Btn = Row.ActionButton
        Btn.Content = Text
        Btn.IsEnabled = Enabled
        Btn.Height = 26
        Btn.MinWidth = 58
        Btn.Padding = New Thickness(8, 0, 8, 0)
        Btn.FontSize = 11.5
        If Kind = 2 Then
            Btn.Style = TryCast(FindResource("UiBtnDanger"), Style)
            Btn.ClearValue(Control.ForegroundProperty)
            Btn.ClearValue(Control.BorderBrushProperty)
            Btn.ClearValue(Control.BackgroundProperty)
        Else
            Btn.Style = TryCast(FindResource("UiBtn"), Style)
            If Kind = 0 Then
                Btn.Foreground = HexBrush("#9BA198")
                Btn.BorderBrush = HexBrush("#E5E8E2")
                Btn.Background = HexBrush("#FBFCFB")
            Else
                Btn.Foreground = HexBrush("#34751F")
                Btn.BorderBrush = HexBrush("#CEE0C4")
                Btn.Background = Brushes.White
            End If
        End If
    End Sub

    Private Sub SetRowStatus(Row As ModRowUi, Text As String, ColorHex As String, ShowPulse As Boolean, Optional Tip As String = Nothing)
        Row.StatusText.Text = Text
        Row.StatusText.Foreground = HexBrush(ColorHex)
        Row.StatusText.ToolTip = Tip
        If ShowPulse Then
            Row.PulseDot.Visibility = Visibility.Visible
            Dim Anim As New DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(650)) With {
                .AutoReverse = True,
                .RepeatBehavior = RepeatBehavior.Forever
            }
            Row.PulseDot.BeginAnimation(UIElement.OpacityProperty, Anim)
        Else
            Row.PulseDot.Visibility = Visibility.Collapsed
            Row.PulseDot.BeginAnimation(UIElement.OpacityProperty, Nothing)
            Row.PulseDot.Opacity = 1
        End If
    End Sub

    Private Sub UpdateRowCoverage(Row As ModRowUi, St As ModTranslate.ModTranslateFileState)
        Dim Info = Row.Info
        Dim Txt As String
        Dim ColorHex As String
        If Info.ErrorText <> "" OrElse Info.IsMissingLanguage Then
            Txt = "无英文词条"
            ColorHex = "#A4AAA1"
        ElseIf Info.TotalKeys <= 0 Then
            Txt = "无需翻译"
            ColorHex = "#A4AAA1"
        ElseIf (St IsNot Nothing AndAlso St.State = ModTranslate.StateDone) OrElse Info.IsOwnComplete OrElse Info.IsPackComplete Then
            Txt = "已覆盖 100%"
            ColorHex = "#4B8A3A"
        Else
            Dim Pct = CInt(Math.Round(100.0 * Info.PackCoveredKeys / Info.TotalKeys))
            If Pct < 0 Then Pct = 0
            If Pct > 100 Then Pct = 100
            Txt = "已覆盖 " & Pct & "%"
            ColorHex = If(Pct >= 100, "#4B8A3A", "#6F7A6B")
        End If
        Row.CoverageRun.Text = Txt
        Row.CoverageRun.Foreground = HexBrush(ColorHex)
    End Sub

    Private Sub UpdateRowDetail(Row As ModRowUi, St As ModTranslate.ModTranslateFileState)
        Dim Info = Row.Info
        If Info.ErrorText <> "" Then
            Row.DetailStats.Visibility = Visibility.Collapsed
            Row.DetailEmptyText.Visibility = Visibility.Visible
            Row.DetailEmptyText.Text = "读取失败：" & Info.ErrorText
        ElseIf Info.IsMissingLanguage Then
            Row.DetailStats.Visibility = Visibility.Collapsed
            Row.DetailEmptyText.Visibility = Visibility.Visible
            Row.DetailEmptyText.Text = "没有在这个 jar 里找到 en_us.json 或 en_US.lang，通常是纯技术库或没有需要本地化的文本，无需翻译。"
        ElseIf Info.TotalKeys <= 0 Then
            Row.DetailStats.Visibility = Visibility.Collapsed
            Row.DetailEmptyText.Visibility = Visibility.Visible
            Row.DetailEmptyText.Text = "英文语言文件里没有需要翻译的文本，无需翻译。"
        Else
            Row.DetailStats.Visibility = Visibility.Visible
            Row.DetailEmptyText.Visibility = Visibility.Collapsed
            Row.StatValues(0).Text = FormatCount(Info.TotalKeys) & " 条"
            Row.StatValues(1).Text = FormatCount(Info.OwnCoveredKeys) & " 条"
            Row.StatValues(2).Text = FormatCount(Info.PackOnlyKeys) & " 条"
            Row.StatValues(3).Text = FormatCount(Info.PackCoveredKeys) & " 条"
            If St IsNot Nothing AndAlso St.State = ModTranslate.StateDone Then
                Dim Added = ParseAddedCount(St.Detail)
                Row.StatLabels(4).Text = "本次新增"
                Row.StatValues(4).Text = "+" & FormatCount(Added) & " 条"
                Row.StatValues(4).Foreground = HexBrush("#357D24")
            Else
                Row.StatLabels(4).Text = "待翻译"
                Row.StatValues(4).Text = FormatCount(Info.PendingKeys) & " 条"
                Row.StatValues(4).Foreground = HexBrush(If(Info.PendingKeys > 0, "#9A6219", "#3D4A39"))
            End If
        End If
        Row.DetailFootPath.Text = "文件：" & Info.FilePath
        Row.DetailFootPath.ToolTip = Info.FilePath
        Dim NsText = ""
        If Info.Namespaces IsNot Nothing AndAlso Info.Namespaces.Count > 0 Then
            NsText = String.Join("、", Info.Namespaces.Select(Function(N) N.NsName))
        End If
        Row.DetailFootNs.Text = If(NsText <> "", "命名空间：" & NsText, "")
        Row.DetailFootNs.ToolTip = NsText
    End Sub

    Private Sub ApplyRowVisual(Row As ModRowUi, Optional StateOverride As ModTranslate.ModTranslateFileState = Nothing)
        '还没滚到可见区域、尚未创建视觉树的条目不需要更新控件；等它显示时会自动套用最新状态
        If Row.Host Is Nothing Then Return
        Dim Info = Row.Info
        Dim St = If(StateOverride, ModTranslate.GetFileState(Info.FilePath))
        Dim Running = ModTranslate.IsRunning
        Row.ActionButton.ToolTip = Nothing

        If St IsNot Nothing Then
            Select Case St.State
                Case ModTranslate.StateWaiting
                    Dim Stopping = St.Detail = "正在停止…" OrElse St.Detail = "停止中"
                    If Stopping Then
                        SetRowStatus(Row, "正在停止…", "#98621B", False)
                        SetActionButton(Row, "停止中", False, 0)
                    Else
                        Dim Pos = ModTranslate.GetQueuePosition(Info.FilePath)
                        Dim PosText = If(Pos > 0, "等待中 · 第 " & Pos & " 位", "等待中")
                        SetRowStatus(Row, PosText, "#98621B", False, "等待队列第 " & If(Pos > 0, Pos, 1) & " 位")
                        SetActionButton(Row, "停止", True, 2)
                        Row.ActionButton.ToolTip = "从等待队列中移除"
                    End If
                Case ModTranslate.StateRunning
                    Dim Stopping = St.Detail = "正在停止…" OrElse St.Detail = "停止中"
                    Dim Text = If(Stopping, "正在停止…", If(String.IsNullOrWhiteSpace(St.Detail), "翻译中…", St.Detail))
                    SetRowStatus(Row, Text, "#357D24", Not Stopping, St.Detail)
                    If Stopping Then
                        SetActionButton(Row, "停止中", False, 0)
                    Else
                        SetActionButton(Row, "停止", True, 2)
                        Row.ActionButton.ToolTip = "停止翻译这个模组"
                    End If
                Case ModTranslate.StateDone
                    Dim Added = ParseAddedCount(St.Detail)
                    Dim Text = "已完成" & If(Added > 0, " · +" & FormatCount(Added) & " 条", "")
                    SetRowStatus(Row, Text, "#3B8229", False, St.Detail)
                    SetActionButton(Row, "已完成", False, 0)
                Case ModTranslate.StateCanceled
                    Dim Removed = St.Detail = "已移出队列"
                    SetRowStatus(Row, If(Removed, "已移出队列", "已停止"), "#98621B", False, St.Detail)
                    Dim CanRetry = Info.HasEnglishFile AndAlso Info.TotalKeys > 0 AndAlso Not Info.IsOwnComplete
                    SetActionButton(Row, "翻译", CanRetry, If(CanRetry, 1, 0))
                Case ModTranslate.StateFailed
                    If St.Detail = "无英文语言文件" Then
                        SetRowStatus(Row, "无英文语言文件", "#939A91", False, "没有找到 en_us.json 或 en_US.lang")
                        SetActionButton(Row, "翻译", False, 0)
                        Row.ActionButton.ToolTip = "没有找到 en_us.json 或 en_US.lang"
                    Else
                        SetRowStatus(Row, "翻译失败", "#C42B1C", False, St.Detail)
                        Dim CanRetry = Info.HasEnglishFile AndAlso Info.TotalKeys > 0
                        SetActionButton(Row, "重试", CanRetry, If(CanRetry, 1, 0))
                        Row.ActionButton.ToolTip = St.Detail
                    End If
            End Select
            UpdateRowCoverage(Row, St)
            UpdateRowDetail(Row, St)
            Return
        End If

        If Info.ErrorText <> "" Then
            SetRowStatus(Row, "读取失败", "#C42B1C", False, Info.ErrorText)
            SetActionButton(Row, "翻译", False, 0)
            Row.ActionButton.ToolTip = Info.ErrorText
        ElseIf Info.IsMissingLanguage Then
            SetRowStatus(Row, "无英文语言文件", "#939A91", False, "没有找到 en_us.json 或 en_US.lang")
            SetActionButton(Row, "翻译", False, 0)
            Row.ActionButton.ToolTip = "没有找到 en_us.json 或 en_US.lang"
        ElseIf Info.TotalKeys <= 0 Then
            SetRowStatus(Row, "无需翻译", "#939A91", False, "英文语言文件里没有需要翻译的文本")
            SetActionButton(Row, "翻译", False, 0)
            Row.ActionButton.ToolTip = "英文语言文件里没有需要翻译的文本"
        ElseIf Info.IsOwnComplete Then
            SetRowStatus(Row, "已有完整中文", "#7E867C", False)
            SetActionButton(Row, "已完成", False, 0)
        ElseIf Info.IsPackComplete Then
            SetRowStatus(Row, "已完成", "#3B8229", False)
            SetActionButton(Row, "已完成", False, 0)
        Else
            SetRowStatus(Row, "待翻译 " & FormatCount(Info.PendingKeys) & " 条", "#6E766C", False)
            Dim CanTranslate = Info.HasEnglishFile AndAlso Info.TotalKeys > 0
            SetActionButton(Row, "翻译", CanTranslate, If(CanTranslate, 1, 0))
        End If
        UpdateRowCoverage(Row, St)
        UpdateRowDetail(Row, St)
    End Sub

    Private Function FindRow(FilePath As String) As ModRowUi
        If String.IsNullOrEmpty(FilePath) Then Return Nothing
        Dim Row As ModRowUi = Nothing
        If _RowByPath.TryGetValue(FilePath, Row) Then Return Row
        Return Nothing
    End Function

    Private Sub RowTranslate_Click(sender As Object, e As RoutedEventArgs)
        Try
            Dim Btn = TryCast(sender, Button)
            Dim Row = TryCast(Btn?.Tag, ModRowUi)
            If Row Is Nothing Then Return
            Dim BtnText = TryCast(Btn.Content, String)

            If BtnText = "停止" Then
                Btn.IsEnabled = False
                Btn.Content = "停止中"
                If Not ModTranslate.CancelFileTranslation(Row.Info.FilePath) Then
                    ApplyRowVisual(Row)
                End If
                Return
            End If

            If BtnText <> "翻译" AndAlso BtnText <> "重试" Then Return
            Dim Ok = ModTranslate.StartTranslation(New List(Of String) From {Row.Info.FilePath}, McInstanceSelected)
            If Ok Then
                SetLogExpanded(True, True)
                ApplyRowVisual(Row)
                UpdateListStatsAndFilter()
                UpdateJobSummary()
            Else
                SetLogExpanded(True, True)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "启动或停止模组翻译失败")
        End Try
    End Sub

    Private Sub BtnTranslateAll_Click(sender As Object, e As RoutedEventArgs)
        Try
            Dim Paths As New List(Of String)
            For Each Row In _Rows
                If IsRowActionablePending(Row) Then Paths.Add(Row.Info.FilePath)
            Next
            If Paths.Count = 0 Then Return
            Dim Ok = ModTranslate.StartTranslation(Paths, McInstanceSelected)
            If Ok Then
                SetLogExpanded(True, True)
                For Each Row In _Rows
                    ApplyRowVisual(Row)
                Next
                UpdateListStatsAndFilter()
                UpdateJobSummary()
            Else
                SetLogExpanded(True, True)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "全部翻译失败")
        End Try
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As RoutedEventArgs)
        If _Scanning OrElse ModTranslate.IsRunning Then Return
        UpdateEngineChip()
        RefreshList(True, True)
    End Sub

    Private Sub BtnSelectFile_Click(sender As Object, e As RoutedEventArgs)
        Try
            If _Scanning OrElse ModTranslate.IsRunning Then Return
            Dim Files = Dialogs.SelectFile("选择要翻译的模组文件", True, filter:={({"jar"}, "模组文件 (.jar)")})
            If Files Is Nothing OrElse Files.Count = 0 Then Return
            Dim Added As Boolean = False
            For Each F In Files
                If String.IsNullOrWhiteSpace(F) OrElse Not IO.File.Exists(F) Then Continue For
                Dim Full = IO.Path.GetFullPath(F)
                If Not _ExternalFiles.Any(Function(P) String.Equals(P, Full, StringComparison.OrdinalIgnoreCase)) Then
                    _ExternalFiles.Add(Full)
                    Added = True
                End If
            Next
            If Added Then RefreshList(True, True)
        Catch ex As Exception
            Logger.Warn(ex, "选择模组文件失败")
        End Try
    End Sub

    Private Sub BtnStopAll_Click(sender As Object, e As RoutedEventArgs)
        Try
            If Not ModTranslate.IsRunning Then Return
            BtnStopAll.IsEnabled = False
            ModTranslate.CancelTranslation()
        Catch ex As Exception
            Logger.Warn(ex, "停止全部模组翻译失败")
        End Try
    End Sub

    Private Function IsRowActionablePending(Row As ModRowUi) As Boolean
        Dim Info = Row.Info
        If Info Is Nothing Then Return False
        Dim St = ModTranslate.GetFileState(Info.FilePath)
        If St IsNot Nothing Then
            Select Case St.State
                Case ModTranslate.StateWaiting, ModTranslate.StateRunning, ModTranslate.StateDone
                    Return False
            End Select
        End If
        If Info.ErrorText <> "" OrElse Not Info.HasEnglishFile OrElse Info.TotalKeys <= 0 Then Return False
        If St Is Nothing AndAlso (Info.IsOwnComplete OrElse Info.IsPackComplete) Then Return False
        Return True
    End Function

    Private Function GetRowCategory(Row As ModRowUi) As String
        Dim Info = Row.Info
        Dim St = ModTranslate.GetFileState(Info.FilePath)
        If St IsNot Nothing Then
            Select Case St.State
                Case ModTranslate.StateDone
                    Return "done"
                Case ModTranslate.StateFailed
                    If St.Detail = "无英文语言文件" Then Return "noenglish"
                    Return "todo"
                Case ModTranslate.StateWaiting, ModTranslate.StateRunning, ModTranslate.StateCanceled
                    Return "todo"
            End Select
        End If
        If Info.ErrorText <> "" Then Return "noenglish"
        If Info.IsMissingLanguage OrElse Info.TotalKeys <= 0 Then Return "noenglish"
        If Info.IsOwnComplete OrElse Info.IsPackComplete Then Return "done"
        Return "todo"
    End Function

    Private Sub UpdateListStatsAndFilter()
        Dim CountAll = _Rows.Count
        Dim CountTodo = 0, CountDone = 0, CountNoEng = 0, CountExt = 0
        Dim Query = If(_SearchText, "").Trim().ToLowerInvariant()
        Dim VisibleRows As New List(Of ModRowUi)
        For Each Row In _Rows
            Dim Cat = GetRowCategory(Row)
            Row.LastCategory = Cat
            If Cat = "todo" Then CountTodo += 1
            If Cat = "done" Then CountDone += 1
            If Cat = "noenglish" Then CountNoEng += 1
            If Row.Info.IsExternal Then CountExt += 1
            Dim MatchFilter = True
            Select Case _ActiveFilter
                Case "todo" : MatchFilter = (Cat = "todo")
                Case "done" : MatchFilter = (Cat = "done")
                Case "noenglish" : MatchFilter = (Cat = "noenglish")
                Case "external" : MatchFilter = Row.Info.IsExternal
            End Select
            Dim MatchSearch = True
            If Query <> "" Then
                Dim Hay = ((Row.Info.DisplayName & " ") & Row.Info.FileName).ToLowerInvariant()
                MatchSearch = Hay.Contains(Query)
            End If
            If MatchFilter AndAlso MatchSearch Then VisibleRows.Add(Row)
        Next
        _VisibleCount = VisibleRows.Count
        '只把筛选后的轻量数据交给虚拟化列表，不为屏幕外的条目创建控件；
        '原地增量同步可见集合，翻译完成或筛选变化时不重置滚动位置、不重建已有条目
        SyncVisibleRows(VisibleRows)
        TabAll.Content = "全部 " & CountAll
        TabTodo.Content = "待翻译 " & CountTodo
        TabDone.Content = "已完成 " & CountDone
        TabNoEnglish.Content = "无英文 " & CountNoEng
        TabExternal.Content = "外部 " & CountExt
        LabModCount.Text = CountAll & " 个模组"
        UpdateEmptyState(_VisibleCount)
        UpdateTranslateAllUi()
    End Sub

    Private Sub SyncVisibleRows(Wanted As List(Of ModRowUi))
        Dim Same As Boolean = (_VisibleRows.Count = Wanted.Count)
        If Same Then
            For I = 0 To Wanted.Count - 1
                If Not Object.ReferenceEquals(_VisibleRows(I), Wanted(I)) Then
                    Same = False
                    Exit For
                End If
            Next
        End If
        If Same Then Return

        '先移除不再可见的条目（从后往前，索引不会错位）
        Dim WantSet As New HashSet(Of ModRowUi)(Wanted)
        For I = _VisibleRows.Count - 1 To 0 Step -1
            If Not WantSet.Contains(_VisibleRows(I)) Then _VisibleRows.RemoveAt(I)
        Next
        '再按目标顺序补齐缺少的条目或调整顺序
        For I = 0 To Wanted.Count - 1
            Dim R = Wanted(I)
            Dim CurIdx = _VisibleRows.IndexOf(R)
            If CurIdx < 0 Then
                _VisibleRows.Insert(I, R)
            ElseIf CurIdx <> I Then
                _VisibleRows.RemoveAt(CurIdx)
                _VisibleRows.Insert(I, R)
            End If
        Next
        '兜底：清单只应包含 Wanted 中的条目
        For I = _VisibleRows.Count - 1 To Wanted.Count Step -1
            _VisibleRows.RemoveAt(I)
        Next
    End Sub

    Private Sub UpdateEmptyState(Optional VisibleCount As Integer = -1)
        If VisibleCount < 0 Then VisibleCount = _VisibleCount
        If _Rows.Count = 0 Then
            PanEmpty.Visibility = Visibility.Visible
            BtnClearFilter.Visibility = Visibility.Collapsed
            If String.IsNullOrWhiteSpace(_CurrentModsFolder) OrElse Not _HasInstance Then
                If _ExternalFiles.Count = 0 Then
                    If Not _HasInstance Then
                        LabEmptyTitle.Text = "未选择游戏版本"
                        LabEmptyHint.Text = "可以直接点击上方「选择模组」翻译外部模组；选择一个版本后会自动列出它的 mods 文件夹"
                    Else
                        LabEmptyTitle.Text = "没有找到 mods 文件夹"
                        LabEmptyHint.Text = "启动一次这个版本，或手动创建 mods 文件夹并放入模组后再点「刷新」"
                    End If
                Else
                    LabEmptyTitle.Text = "还没有模组"
                    LabEmptyHint.Text = "把模组放进 mods 文件夹后点「刷新」"
                End If
            ElseIf Not IO.Directory.Exists(_CurrentModsFolder) Then
                LabEmptyTitle.Text = "没有找到 mods 文件夹"
                LabEmptyHint.Text = "启动一次这个版本，或手动创建 mods 文件夹并放入模组后再点「刷新」"
            Else
                LabEmptyTitle.Text = "当前版本还没有模组"
                LabEmptyHint.Text = "把模组放进 mods 文件夹后点「刷新」，也可以点击上方「选择模组」"
            End If
        ElseIf VisibleCount = 0 Then
            PanEmpty.Visibility = Visibility.Visible
            LabEmptyTitle.Text = "没有匹配的模组"
            LabEmptyHint.Text = "换个关键词或筛选条件试试"
            BtnClearFilter.Visibility = Visibility.Visible
        Else
            PanEmpty.Visibility = Visibility.Collapsed
        End If
    End Sub

    Private Sub UpdateTranslateAllUi()
        If BtnTranslateAll Is Nothing Then Return
        Dim Remain = 0
        For Each Row In _Rows
            If IsRowActionablePending(Row) Then Remain += 1
        Next
        LabTranslateAllCount.Text = Remain.ToString()
        If ModTranslate.IsRunning AndAlso Remain = 0 Then
            LabTranslateAllText.Text = "全部已入队"
        Else
            LabTranslateAllText.Text = "翻译全部"
        End If
        BtnTranslateAll.IsEnabled = Not _Scanning AndAlso Remain > 0
    End Sub

    Private Sub FilterTab_Checked(sender As Object, e As RoutedEventArgs)
        If Not IsLoaded Then Return
        Dim Tab = TryCast(sender, RadioButton)
        If Tab Is Nothing Then Return
        If Tab Is TabTodo Then
            _ActiveFilter = "todo"
        ElseIf Tab Is TabDone Then
            _ActiveFilter = "done"
        ElseIf Tab Is TabNoEnglish Then
            _ActiveFilter = "noenglish"
        ElseIf Tab Is TabExternal Then
            _ActiveFilter = "external"
        Else
            _ActiveFilter = "all"
        End If
        UpdateListStatsAndFilter()
    End Sub

    Private Sub BtnClearFilter_Click(sender As Object, e As RoutedEventArgs)
        _ActiveFilter = "all"
        TabAll.IsChecked = True
        TxtSearch.Text = ""
        UpdateSearchChrome()
        UpdateListStatsAndFilter()
    End Sub

    Private Sub BdrSearch_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        TxtSearch.Focus()
        e.Handled = True
    End Sub

    Private Sub TxtSearch_TextChanged(sender As Object, e As TextChangedEventArgs)
        If Not IsLoaded Then Return
        _SearchText = If(TxtSearch.Text, "").Trim()
        UpdateSearchChrome()
        UpdateListStatsAndFilter()
    End Sub

    Private Sub TxtSearch_PreviewKeyDown(sender As Object, e As KeyEventArgs)
        If e.Key = Key.Escape Then
            TxtSearch.Text = ""
            e.Handled = True
        End If
    End Sub

    Private Sub BtnSearchClear_Click(sender As Object, e As RoutedEventArgs)
        TxtSearch.Text = ""
        TxtSearch.Focus()
    End Sub

    Private Sub UpdateSearchChrome()
        Dim HasText = Not String.IsNullOrEmpty(If(TxtSearch.Text, ""))
        LabSearchPlaceholder.Visibility = If(HasText, Visibility.Collapsed, Visibility.Visible)
        BdrSearchKbd.Visibility = If(HasText, Visibility.Collapsed, Visibility.Visible)
        BtnSearchClear.Visibility = If(HasText, Visibility.Visible, Visibility.Collapsed)
    End Sub

#End Region

#Region "资源包内容管理"

    Private Sub RefreshPackPanel()
        If PanPackCard Is Nothing OrElse Not IsLoaded Then Return
        If _ScanInfos Is Nothing Then _ScanInfos = New List(Of ModTranslate.ModTranslateFileInfo)

        Dim Mods As List(Of ModTranslate.ModTranslatePackMod)
        Try
            Mods = ModTranslate.GetPackMods(_CurrentPackPath, _ScanInfos)
        Catch ex As Exception
            Logger.Warn(ex, "读取资源包内容失败")
            Mods = New List(Of ModTranslate.ModTranslatePackMod)
        End Try

        _PackRows.Clear()
        PanPackModList.ItemsSource = Nothing
        For Each M In Mods
            _PackRows.Add(New PackModRowUi With {
                .PackItem = M,
                .Owner = Me,
                .FilePath = M.FilePath,
                .Included = M.Included,
                .Keys = M.Keys
            })
        Next
        PanPackModList.ItemsSource = _PackRows
        PanPackEmpty.Visibility = If(Mods.Count = 0, Visibility.Visible, Visibility.Collapsed)

        Dim IncludedMods = 0
        Dim IncludedKeys = 0
        For Each M In Mods
            If M.Included Then
                IncludedMods += 1
                IncludedKeys += M.Keys
            End If
        Next
        Dim TotalWords = 0
        For Each Info In _ScanInfos
            If Info IsNot Nothing AndAlso Info.TotalKeys > 0 Then TotalWords += Info.TotalKeys
        Next
        Dim Pct = If(TotalWords > 0, CInt(Math.Round(100.0 * IncludedKeys / TotalWords)), 0)
        If Pct < 0 Then Pct = 0
        If Pct > 100 Then Pct = 100
        LabPackCoverage.Text = Pct & "%"
        If Mods.Count > 0 AndAlso IncludedMods = 0 Then
            LabPackCoverDetail.Text = "未包含译文 · 共 " & FormatCount(TotalWords) & " 条"
        Else
            LabPackCoverDetail.Text = "已包含 " & FormatCount(IncludedKeys) & " / " & FormatCount(TotalWords) & " 条"
        End If
        BarPackCoverage.Value = Pct
        LabPackModCount.Text = IncludedMods & " / " & Mods.Count
        If IncludedMods < Mods.Count Then
            BdrPackModCount.Background = HexBrush("#FFF4E5")
            LabPackModCount.Foreground = HexBrush("#96611A")
        Else
            BdrPackModCount.Background = HexBrush("#EEF6E8")
            LabPackModCount.Foreground = HexBrush("#3A7528")
        End If

        Dim PackExists = Not String.IsNullOrWhiteSpace(_CurrentPackPath) AndAlso IO.File.Exists(_CurrentPackPath)
        Dim Enabled = PackExists AndAlso _HasInstance AndAlso McInstanceSelected IsNot Nothing AndAlso ModTranslate.IsResourcePackEnabled(McInstanceSelected)
        If PackExists Then
            Try
                Dim Fi As New IO.FileInfo(_CurrentPackPath)
                LabPackSize.Text = FormatFileSize(Fi.Length)
                LabPackUpdated.Text = "更新于 " & FormatUpdatedTime(Fi.LastWriteTime)
                LabPackUpdated.ToolTip = Fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
            Catch
                LabPackSize.Text = "0 KB"
                LabPackUpdated.Text = "尚未生成"
            End Try
        Else
            LabPackSize.Text = "0 KB"
            LabPackUpdated.Text = "尚未生成"
            LabPackUpdated.ToolTip = Nothing
        End If

        If Not PackExists Then
            LabPackBrief.Text = "尚未生成 · 0 个模组译文"
            LabPackBrief.Foreground = HexBrush("#8C9489")
            DotPackState.Fill = HexBrush("#B9C0B6")
        ElseIf Mods.Count > 0 AndAlso IncludedMods = 0 Then
            LabPackBrief.Text = If(Enabled, "已启用 · 资源包为空", "已停用 · 资源包为空")
            LabPackBrief.Foreground = HexBrush(If(Enabled, "#517C44", "#8C9489"))
            DotPackState.Fill = HexBrush(If(Enabled, "#3D8A2D", "#B9C0B6"))
        Else
            LabPackBrief.Text = If(Enabled, "已启用 · ", "已停用 · ") & IncludedMods & " 个模组译文"
            LabPackBrief.Foreground = HexBrush(If(Enabled, "#517C44", "#8C9489"))
            DotPackState.Fill = HexBrush(If(Enabled, "#3D8A2D", "#B9C0B6"))
        End If
        LabPackBrief.ToolTip = LabPackBrief.Text

        _SuppressPackSwitch = True
        ChkPackEnabled.IsChecked = Enabled
        ChkPackEnabled.IsEnabled = PackExists AndAlso _HasInstance
        _SuppressPackSwitch = False

        Dim GameRunning = ModTranslate.IsGameRunning()
        LabGameState.Text = If(GameRunning, "游戏运行中", "游戏未运行")
        DotGameState.Fill = HexBrush(If(GameRunning, "#D99A3A", "#7EB06C"))
        LabGameState.Foreground = HexBrush(If(GameRunning, "#9D711F", "#7E8D77"))
    End Sub

    ''' <summary>右侧资源包条目滚入可见区域时再创建视觉树。</summary>
    Private Function EnsurePackRowRoot(PR As PackModRowUi) As Border
        If PR.Root Is Nothing Then BuildPackRowVisual(PR)
        Return PR.Root
    End Function

    Private Sub BuildPackRowVisual(PR As PackModRowUi)
        Dim M = PR.PackItem
        Dim Tone = GetToneIndex(M.DisplayName)
        Dim Root As New Border With {
            .Background = Brushes.White,
            .BorderBrush = HexBrush("#EDF0EB"),
            .BorderThickness = New Thickness(1),
            .CornerRadius = New CornerRadius(8),
            .Margin = New Thickness(0, 0, 0, 5),
            .Padding = New Thickness(5, 5, 7, 5),
            .MinHeight = 43,
            .SnapsToDevicePixels = True
        }
        Dim Layout As New Grid()
        Layout.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Layout.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Layout.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

        Dim Avatar As New Border With {
            .Width = 24,
            .Height = 24,
            .CornerRadius = New CornerRadius(6),
            .Background = HexBrush(ToneBgs(Tone)),
            .BorderBrush = HexBrush(ToneLines(Tone)),
            .BorderThickness = New Thickness(1),
            .VerticalAlignment = VerticalAlignment.Center
        }
        Avatar.Child = New TextBlock With {
            .Text = GetInitial(M.DisplayName),
            .FontSize = 8.5,
            .FontWeight = FontWeights.Bold,
            .Foreground = HexBrush(ToneInks(Tone)),
            .HorizontalAlignment = HorizontalAlignment.Center,
            .VerticalAlignment = VerticalAlignment.Center
        }
        Grid.SetColumn(Avatar, 0)
        Layout.Children.Add(Avatar)

        Dim NameStack As New StackPanel With {.Margin = New Thickness(7, 1, 5, 1), .VerticalAlignment = VerticalAlignment.Center}
        Dim NameText As New TextBlock With {
            .Text = M.DisplayName,
            .FontSize = 11,
            .FontWeight = FontWeights.SemiBold,
            .Foreground = HexBrush("#30372F"),
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .ToolTip = M.FileName
        }
        Dim SubText As New TextBlock With {
            .Text = If(M.Included, FormatCount(M.Keys) & " 条译文", "已排除 · " & FormatCount(M.Keys) & " 条未写入"),
            .FontSize = 9.5,
            .Foreground = HexBrush(If(M.Included, "#92998F", "#A0A69D")),
            .Margin = New Thickness(0, 2, 0, 0),
            .TextTrimming = TextTrimming.CharacterEllipsis
        }
        NameStack.Children.Add(NameText)
        NameStack.Children.Add(SubText)
        Grid.SetColumn(NameStack, 1)
        Layout.Children.Add(NameStack)

        Dim Chk As New CheckBox With {
            .Style = TryCast(FindResource("ToggleSwitchSmall"), Style),
            .VerticalAlignment = VerticalAlignment.Center,
            .ToolTip = If(M.Included, "关闭后把这个模组移出资源包", "开启后把这个模组重新加入资源包")
        }
        If Not M.Included Then
            Root.Background = HexBrush("#FAFBF9")
            Root.BorderBrush = HexBrush("#EEF0EC")
            Avatar.Opacity = 0.48
            NameText.Opacity = 0.48
        End If
        Grid.SetColumn(Chk, 2)
        Layout.Children.Add(Chk)
        Root.Child = Layout

        PR.Root = Root
        PR.NameText = NameText
        PR.SubText = SubText
        PR.Avatar = Avatar
        PR.Switch = Chk
        Chk.Tag = PR
        _SuppressPackSwitch = True
        Chk.IsChecked = M.Included
        _SuppressPackSwitch = False
        AddHandler Chk.Checked, AddressOf PackSwitch_Changed
        AddHandler Chk.Unchecked, AddressOf PackSwitch_Changed
    End Sub

    Private Sub PackSwitch_Changed(sender As Object, e As RoutedEventArgs)
        If _SuppressPackSwitch OrElse Not IsLoaded Then Return
        Dim Chk = TryCast(sender, CheckBox)
        Dim PR = TryCast(Chk?.Tag, PackModRowUi)
        If PR Is Nothing Then Return
        Dim Include As Boolean = Chk.IsChecked = True
        If Not _HasInstance OrElse String.IsNullOrWhiteSpace(_CurrentPackPath) OrElse McInstanceSelected Is Nothing Then
            RefreshPackPanel()
            Return
        End If
        Try
            Dim PackFmt = ModTranslate.GetResourcePackFormat(McInstanceSelected)
            Dim Info = _ScanInfos.FirstOrDefault(Function(I) String.Equals(I.FilePath, PR.FilePath, StringComparison.OrdinalIgnoreCase))
            Dim Ok = ModTranslate.SetModPackIncluded(_CurrentPackPath, PR.FilePath, Include, PackFmt, Info)
            If Not Ok Then Hint("修改资源包内容失败，请查看实时日志。", HintType.Red)
        Catch ex As Exception
            Logger.Warn(ex, "修改资源包包含的模组失败")
            Hint("修改资源包内容失败：" & ex.Message, HintType.Red)
        Finally
            RefreshPackPanel()
        End Try
    End Sub

    Private Sub ChkPackEnabled_Changed(sender As Object, e As RoutedEventArgs)
        If _SuppressPackSwitch OrElse _PackToggleBusy OrElse Not IsLoaded Then Return
        If Not _HasInstance OrElse McInstanceSelected Is Nothing Then
            RefreshPackPanel()
            Return
        End If
        _PackToggleBusy = True
        Try
            Dim Want = ChkPackEnabled.IsChecked = True
            Dim Ok = ModTranslate.SetResourcePackEnabled(McInstanceSelected, Want)
            If Not Ok Then SetLogExpanded(True, True)
        Catch ex As Exception
            Logger.Warn(ex, "切换资源包启用状态失败")
        Finally
            _PackToggleBusy = False
            _SuppressPackSwitch = True
            RefreshPackPanel()
            _SuppressPackSwitch = False
        End Try
    End Sub

    Private Sub SyncRunningUi()
        Try
            Dim Running = ModTranslate.IsRunning
            BtnStopAll.Visibility = If(Running, Visibility.Visible, Visibility.Collapsed)
            BtnStopAll.IsEnabled = Running AndAlso Not _Scanning
            BtnStopAll.Content = "停止全部"
            BtnStopAll.Style = TryCast(FindResource(If(Running, "UiBtnDangerSolid", "UiBtnDanger")), Style)
            BtnRefresh.IsEnabled = Not Running AndAlso Not _Scanning
            BtnSelectFile.IsEnabled = Not Running AndAlso Not _Scanning
            LabRefresh.Text = If(_Scanning, "读取中…", "刷新")
            UpdateTranslateAllUi()
        Catch ex As Exception
            Logger.Warn(ex, "刷新模组翻译按钮状态失败")
        End Try
    End Sub

#End Region

#Region "状态与日志"

    Private Sub OnTranslateFileStateChanged(FilePath As String, State As Integer, Detail As String)
        RunInUi(
            Sub()
                If Not IsLoaded Then Return
                Dim Row = FindRow(FilePath)
                If Row Is Nothing Then Return
                Dim OldCategory = Row.LastCategory
                ApplyRowVisual(Row, New ModTranslate.ModTranslateFileState With {.State = State, .Detail = Detail})
                If State = ModTranslate.StateDone Then
                    _IdleSummary = "最近一次：" & If(String.IsNullOrWhiteSpace(Row.Info.DisplayName), Row.Info.FileName, Row.Info.DisplayName) & " · 已完成"
                End If
                If State = ModTranslate.StateRunning OrElse State = ModTranslate.StateDone OrElse
                   State = ModTranslate.StateFailed OrElse State = ModTranslate.StateCanceled Then
                    RefreshBuiltWaitingRows()
                End If
                '翻译进度刷新不会改变分类时不必重算并重建整个筛选列表，避免大量模组时每次进度都卡一下
                If GetRowCategory(Row) <> OldCategory Then UpdateListStatsAndFilter()
                UpdateJobSummary()
            End Sub)
    End Sub

    ''' <summary>队列前移时只刷新当前已创建视觉树的等待条目，更新它们显示的排队位置。</summary>
    Private Sub RefreshBuiltWaitingRows()
        For Each R In _Rows
            If R.Host Is Nothing Then Continue For
            Dim S = ModTranslate.GetFileState(R.Info.FilePath)
            If S IsNot Nothing AndAlso S.State = ModTranslate.StateWaiting Then ApplyRowVisual(R, S)
        Next
    End Sub

    Private Sub OnTranslateJobRunningChanged(Running As Boolean)
        RunInUi(
            Sub()
                SyncRunningUi()
                If Not IsLoaded Then Return
                If Running Then
                    If Not _LogExpanded Then SetLogExpanded(True, True)
                    For Each Row In _Rows
                        ApplyRowVisual(Row)
                    Next
                    UpdateListStatsAndFilter()
                    UpdateJobSummary()
                Else
                    UpdateJobSummary()
                    '任务结束后重新扫描一次（保留本次已完成/已停止状态）让右侧资源包内容与覆盖数跟着更新
                    RefreshList(False, True)
                End If
            End Sub)
    End Sub

    Private Sub UpdateJobSummary()
        If DotLog Is Nothing Then Return
        Dim Running = ModTranslate.IsRunning
        If Running Then
            Dim Cur As ModRowUi = Nothing
            Dim CurState As ModTranslate.ModTranslateFileState = Nothing
            For Each Row In _Rows
                Dim St = ModTranslate.GetFileState(Row.Info.FilePath)
                If St IsNot Nothing AndAlso St.State = ModTranslate.StateRunning Then
                    Cur = Row
                    CurState = St
                    Exit For
                End If
            Next
            DotLog.Fill = HexBrush("#3D8A2D")
            If Cur IsNot Nothing Then
                Dim Detail = If(CurState IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(CurState.Detail), CurState.Detail, "翻译中…")
                LabLogSummary.Text = "正在翻译：" & If(String.IsNullOrWhiteSpace(Cur.Info.DisplayName), Cur.Info.FileName, Cur.Info.DisplayName) & " · " & Detail
            Else
                LabLogSummary.Text = "正在准备下一个模组…"
            End If
            Dim QCount = 0
            Try
                QCount = ModTranslate.GetQueuedFiles().Count
            Catch
            End Try
            BdrJobPill.Visibility = Visibility.Visible
            LabJobPill.Text = If(QCount > 0, "队列 " & QCount, "进行中")
        Else
            DotLog.Fill = HexBrush("#BFD5B4")
            BdrJobPill.Visibility = Visibility.Collapsed
            LabLogSummary.Text = _IdleSummary
        End If
        LabLogSummary.ToolTip = LabLogSummary.Text
    End Sub

    Private Sub OnTranslateLogAdded(Line As String, Level As Integer)
        RunInUi(
            Sub()
                If Not IsLoaded Then Return
                AppendLogLine(Line, Level, True)
                UpdateLogEmptyState()
                If _LogExpanded Then ScrollLogToEnd()
            End Sub)
    End Sub

    Private Sub RenderLogHistory()
        PanLogLines.Children.Clear()
        _LogDisplayLines.Clear()
        Dim History = ModTranslate.GetLogHistory()
        For Each Entry In History
            AppendLogRow(Entry.TimeText, Entry.Message, Entry.Level, False)
        Next
        UpdateLogEmptyState()
        If _LogExpanded Then ScrollLogToEnd()
    End Sub

    Private Sub AppendLogLine(Line As String, Level As Integer, Animate As Boolean)
        Dim TimeText = DateTime.Now.ToString("HH:mm:ss")
        Dim Msg = If(Line, "")
        If Msg.StartsWith("[") Then
            Dim Idx = Msg.IndexOf("] ")
            If Idx > 1 AndAlso Idx <= 10 Then
                TimeText = Msg.Substring(1, Idx - 1)
                Msg = Msg.Substring(Idx + 2)
            End If
        End If
        AppendLogRow(TimeText, Msg, Level, Animate)
    End Sub

    Private Sub AppendLogRow(TimeText As String, Message As String, Level As Integer, Animate As Boolean)
        Dim LineGrid As New Grid With {.Margin = New Thickness(0, 1, 0, 1), .SnapsToDevicePixels = True}
        LineGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        LineGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Dim TbTime As New TextBlock With {
            .Text = TimeText,
            .FontSize = 10.5,
            .Foreground = HexBrush("#A9AFA6"),
            .Margin = New Thickness(0, 0, 7, 0),
            .LineHeight = 18,
            .LineStackingStrategy = System.Windows.LineStackingStrategy.BlockLineHeight,
            .VerticalAlignment = VerticalAlignment.Top
        }
        Grid.SetColumn(TbTime, 0)
        LineGrid.Children.Add(TbTime)
        Dim TbMsg As New TextBlock With {
            .Text = Message,
            .FontSize = 11,
            .LineHeight = 18,
            .LineStackingStrategy = System.Windows.LineStackingStrategy.BlockLineHeight,
            .TextWrapping = TextWrapping.Wrap,
            .VerticalAlignment = VerticalAlignment.Top
        }
        Select Case Level
            Case ModTranslate.LogError
                TbMsg.Foreground = HexBrush("#C42B1C")
            Case ModTranslate.LogWarn
                TbMsg.Foreground = HexBrush("#96611A")
            Case ModTranslate.LogSuccess
                TbMsg.Foreground = HexBrush("#347A22")
            Case Else
                TbMsg.Foreground = HexBrush("#5F675D")
        End Select
        Grid.SetColumn(TbMsg, 1)
        LineGrid.Children.Add(TbMsg)

        If Animate AndAlso AniControlEnabled = 0 Then
            LineGrid.Opacity = 0
            Dim Trans As New TranslateTransform(0, 3)
            LineGrid.RenderTransform = Trans
            LineGrid.BeginAnimation(UIElement.OpacityProperty, New DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)))
            Trans.BeginAnimation(TranslateTransform.YProperty, New DoubleAnimation(3, 0, TimeSpan.FromMilliseconds(180)) With {
                .EasingFunction = New QuadraticEase With {.EasingMode = EasingMode.EaseOut}
            })
        End If

        PanLogLines.Children.Add(LineGrid)
        _LogDisplayLines.Add("[" & TimeText & "] " & Message)
        While PanLogLines.Children.Count > 400
            PanLogLines.Children.RemoveAt(0)
            If _LogDisplayLines.Count > 0 Then _LogDisplayLines.RemoveAt(0)
        End While
        While _LogDisplayLines.Count > 400
            _LogDisplayLines.RemoveAt(0)
        End While
    End Sub

    Private Sub UpdateLogEmptyState()
        LabLogEmpty.Visibility = If(PanLogLines.Children.Count = 0, Visibility.Visible, Visibility.Collapsed)
    End Sub

    Private Sub ScrollLogToEnd()
        Dispatcher.BeginInvoke(DispatcherPriority.Background, New Action(
            Sub()
                Try
                    If PanLogScroll IsNot Nothing Then PanLogScroll.ScrollToEnd()
                Catch
                End Try
            End Sub))
    End Sub

    Private Sub SetLogExpanded(Expanded As Boolean, Animate As Boolean)
        If PanLogCard Is Nothing Then Return
        _LogExpanded = Expanded
        _LogAnimToken += 1
        Dim Token = _LogAnimToken
        Dim Target = If(Expanded, LogExpandedHeight, LogCollapsedHeight)
        LabLogToggleLabel.Visibility = If(Expanded, Visibility.Collapsed, Visibility.Visible)
        BtnCopyLog.Visibility = If(Expanded, Visibility.Visible, Visibility.Collapsed)
        BtnClearLog.Visibility = If(Expanded, Visibility.Visible, Visibility.Collapsed)
        SetChevronAngle(IcLogToggle, If(Expanded, 0, 180), Animate)
        PanLogCard.BeginAnimation(FrameworkElement.HeightProperty, Nothing)
        Dim CurrentH = PanLogCard.ActualHeight
        If CurrentH <= 0 Then CurrentH = If(Double.IsNaN(PanLogCard.Height), LogCollapsedHeight, PanLogCard.Height)
        If CurrentH <= 0 Then CurrentH = LogCollapsedHeight
        If Animate AndAlso AniControlEnabled = 0 AndAlso Math.Abs(CurrentH - Target) > 0.5 Then
            PanLogCard.Height = Target
            Dim HA As New DoubleAnimation(CurrentH, Target, TimeSpan.FromMilliseconds(260)) With {
                .EasingFunction = New QuadraticEase With {.EasingMode = EasingMode.EaseOut}
            }
            AddHandler HA.Completed, Sub(S, E)
                                      If Token <> _LogAnimToken Then Return
                                      PanLogCard.BeginAnimation(FrameworkElement.HeightProperty, Nothing)
                                      PanLogCard.Height = Target
                                  End Sub
            PanLogCard.BeginAnimation(FrameworkElement.HeightProperty, HA)
        Else
            PanLogCard.Height = Target
        End If
        If Expanded Then ScrollLogToEnd()
    End Sub

    Private Sub BtnLogToggle_Click(sender As Object, e As RoutedEventArgs)
        SetLogExpanded(Not _LogExpanded, True)
    End Sub

    Private Sub BtnCopyLog_Click(sender As Object, e As RoutedEventArgs)
        Try
            If _LogDisplayLines.Count = 0 Then Return
            Clipboard.SetText(String.Join(vbCrLf, _LogDisplayLines))
            BtnCopyLog.Content = "已复制"
            BtnCopyLog.IsEnabled = False
            If _CopyResetTimer Is Nothing Then
                _CopyResetTimer = New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(1200)}
                AddHandler _CopyResetTimer.Tick, Sub(Ts, Te)
                                                     _CopyResetTimer.Stop()
                                                     BtnCopyLog.Content = "复制"
                                                     BtnCopyLog.IsEnabled = True
                                                 End Sub
            End If
            _CopyResetTimer.Stop()
            _CopyResetTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "复制模组翻译日志失败")
            BtnCopyLog.Content = "复制"
            BtnCopyLog.IsEnabled = True
        End Try
    End Sub

    Private Sub BtnClearLog_Click(sender As Object, e As RoutedEventArgs)
        ModTranslate.ClearLogHistory()
        PanLogLines.Children.Clear()
        _LogDisplayLines.Clear()
        UpdateLogEmptyState()
    End Sub

#End Region

End Class
