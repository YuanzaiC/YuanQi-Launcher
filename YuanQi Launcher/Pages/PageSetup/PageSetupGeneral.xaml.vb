' =============================================================================
'  PageSetupGeneral —— 设置 · 通用页
'  内容：更新提醒（含立即检查更新）、启动器行为、性能、设置与体检。
'  说明：整页控件均通过 SettingService.Key 直接绑定设置项，页面本身只负责
'        「刷新显示」（Reload）、「重置本页」（Reset）与几个按钮的点击处理。
' =============================================================================
Public Class PageSetupGeneral

    Private Sub PageSetupGeneral_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded

        '更新检查：按钮跟着「检查中」状态走，不弹提示气泡
        RemoveHandler ModTools.UpdateCheckStarted, AddressOf OnUpdateCheckStarted
        RemoveHandler ModTools.UpdateCheckFinished, AddressOf OnUpdateCheckFinished
        AddHandler ModTools.UpdateCheckStarted, AddressOf OnUpdateCheckStarted
        AddHandler ModTools.UpdateCheckFinished, AddressOf OnUpdateCheckFinished
        ApplyUpdateCheckState()

        '重复加载部分
        PanBack.ScrollToHome()

        '缓存占用：每次进页都重新统计一遍（列表只在第一次进页时建）
        InitCachePanel()

        '非重复加载部分
        Static IsLoaded As Boolean = False
        If IsLoaded Then Return
        IsLoaded = True

        AniControlEnabled += 1
        MigrateWebClickGesture()
        Reload()
        AniControlEnabled -= 1
        '行显隐按当前设置落位（要在 Reload 之后跑，读到的是刚刷新的值）
        RunInUi(AddressOf ApplySkinEntryTypeRow)

    End Sub
    Private Sub PageSetupGeneral_Unloaded(sender As Object, e As RoutedEventArgs) Handles Me.Unloaded
        RemoveHandler ModTools.UpdateCheckStarted, AddressOf OnUpdateCheckStarted
        RemoveHandler ModTools.UpdateCheckFinished, AddressOf OnUpdateCheckFinished
    End Sub
    Private Sub OnUpdateCheckStarted()
        RunInUi(Sub() ApplyUpdateCheckState())
    End Sub
    Private Sub OnUpdateCheckFinished()
        RunInUi(Sub() ApplyUpdateCheckState())
    End Sub
    ''' <summary>检查更新按钮跟着检查状态走：检查中禁用并显示「检查中」。</summary>
    Private Sub ApplyUpdateCheckState()
        Try
            Dim Busy As Boolean = ModTools.IsCheckingUpdate
            BtnSystemCheckUpdate.IsEnabled = Not Busy
            BtnSystemCheckUpdate.Text = If(Busy, "检查中……", "立即检查更新")
        Catch ex As Exception
            Logger.Warn(ex, "刷新检查更新按钮状态失败")
        End Try
    End Sub

    ''' <summary>
    ''' 把旧的「交换左右键」开关迁移成新的「网页打开手势」下拉值（只迁一次：
    ''' 设置项默认 -1 表示没迁移过，迁过之后就是 0/1）。
    ''' </summary>
    Private Shared Sub MigrateWebClickGesture()
        Try
            If Settings.Get(Of Integer)("UiWebClickGesture") >= 0 Then Return
            Dim Swapped As Boolean = Settings.Get(Of Boolean)("UiSwapWebClick")
            Settings.Set("UiWebClickGesture", If(Swapped, 1, 0))
            Logger.Info($"已把「交换左右键」迁移为网页打开手势：{If(Swapped, 1, 0)}")
        Catch ex As Exception
            Logger.Warn(ex, "迁移网页打开手势设置失败")
        End Try
    End Sub

    ''' <summary>
    ''' 「独立按键显示的账户」只在皮肤入口 = 独立按键时显示：
    ''' 改变可见性后让卡片高度动画跟着走，不跳变。
    ''' </summary>
    Private Sub ApplySkinEntryTypeRow()
        Try
            If PanSkinEntryTypes Is Nothing Then Return
            Dim Show As Boolean = Settings.Get(Of Integer)("UiSkinEntry") = 1
            Dim Target As Visibility = If(Show, Visibility.Visible, Visibility.Collapsed)
            If PanSkinEntryTypes.Visibility = Target Then Return
            Dim Card As MyCard = TryCast(PanSkinEntryTypes.Parent, StackPanel)?.Parent
            If Show Then
                PanSkinEntryTypes.Visibility = Visibility.Visible
                PanSkinEntryTypes.Opacity = 0
                If Card IsNot Nothing Then Card.TriggerForceResize()
                AniStart({AaOpacity(PanSkinEntryTypes, 1, 140, 0, New AniEaseOutFluent)}, "Setup SkinEntryTypes")
            Else
                AniStop("Setup SkinEntryTypes")
                PanSkinEntryTypes.Visibility = Visibility.Collapsed
                PanSkinEntryTypes.Opacity = 1
                If Card IsNot Nothing Then Card.TriggerForceResize()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "切换独立按键账户行显示失败")
        End Try
    End Sub

    Private Sub ComboSkinEntry_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboSkinEntry.SelectionChanged
        RunInUi(AddressOf ApplySkinEntryTypeRow)
    End Sub

    Public Sub Reload()
        SettingService.RefreshSettings(Me)
    End Sub
    Public Sub Reset()
        Try
            SettingService.ResetSettings(Me)
            Logger.Info("已初始化通用页设置")
            Hint("已初始化通用页设置！", HintType.Green, False)
        Catch ex As Exception
            Logger.Error(ex, "初始化通用页设置失败", LogBehavior.Alert)
        End Try
        Reload()
    End Sub

#Region "缓存"

    '缓存分类只在第一次进入本页时建一次，之后每次进页只重新统计大小
    Private CacheCategories As List(Of CacheManager.CacheCategory)
    Private ReadOnly CacheSizeTexts As New Dictionary(Of CacheManager.CacheKind, TextBlock)
    Private ReadOnly CacheBars As New Dictionary(Of CacheManager.CacheKind, Border)
    Private IsCacheMeasuring As Boolean
    Private IsCacheClearing As Boolean
    ''' <summary>占比条的固定宽度：按最大的一类撑满，其余按比例。</summary>
    Private Const CacheBarWidth As Double = 132

    ''' <summary>建立缓存列表并统计占用（重复调用只重新统计）。</summary>
    Private Sub InitCachePanel()
        Try
            If PanCacheList Is Nothing Then Return
            If CacheCategories Is Nothing Then
                CacheCategories = CacheManager.GetCategories()
                CacheSizeTexts.Clear()
                CacheBars.Clear()
                PanCacheList.Children.Clear()
                Dim IsFirst As Boolean = True
                For Each Cat In CacheCategories
                    Dim Current As CacheManager.CacheCategory = Cat 'VB 的 For Each 变量是共用的，闭包必须拷一份
                    If Not IsFirst Then PanCacheList.Children.Add(New Border With {.Height = 1, .Margin = New Thickness(0, 2, 0, 0), .Background = CType(FindResource("ColorBrushGray7"), Brush)})
                    IsFirst = False
                    PanCacheList.Children.Add(BuildCacheRow(Current))
                Next
            End If
            RefreshCacheUsage()
        Catch ex As Exception
            Logger.Error(ex, "建立缓存列表失败", LogBehavior.Toast)
        End Try
    End Sub

    ''' <summary>一行缓存：名称与说明、占用条与大小、单独的清理按钮。</summary>
    Private Function BuildCacheRow(Cat As CacheManager.CacheCategory) As UIElement
        Dim Row As New Grid With {.Margin = New Thickness(0, 11, 0, 5)}
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

        '左：名称 + 说明
        Dim Info As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(0, 0, 18, 0)}
        Info.Children.Add(New TextBlock With {.Text = Cat.Name, .FontSize = 13.5})
        Dim LabHint As New TextBlock With {.Text = Cat.Hint, .FontSize = 11.5, .TextWrapping = TextWrapping.Wrap, .Margin = New Thickness(0, 3, 0, 0)}
        LabHint.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray4")
        Info.Children.Add(LabHint)
        Row.Children.Add(Info)

        '中：占比条 + 大小
        Dim BarPanel As New StackPanel With {.Width = CacheBarWidth, .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(0, 0, 16, 0)}
        Dim Track As New Border With {.Height = 6, .CornerRadius = New CornerRadius(3), .HorizontalAlignment = HorizontalAlignment.Stretch}
        Track.SetResourceReference(Border.BackgroundProperty, "ColorBrushGray6")
        Dim Fill As New Border With {.Height = 6, .CornerRadius = New CornerRadius(3), .HorizontalAlignment = HorizontalAlignment.Left, .Width = 0}
        Fill.SetResourceReference(Border.BackgroundProperty, "ColorBrush3")
        Track.Child = Fill
        Dim LabSize As New TextBlock With {.Text = "—", .FontSize = 12, .HorizontalAlignment = HorizontalAlignment.Right, .Margin = New Thickness(0, 5, 0, 0)}
        LabSize.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3")
        BarPanel.Children.Add(Track)
        BarPanel.Children.Add(LabSize)
        Grid.SetColumn(BarPanel, 1)
        Row.Children.Add(BarPanel)

        '右：单独清理
        Dim Btn As New MyButton With {.Height = 30, .MinWidth = 76, .Text = "清理", .Padding = New Thickness(13, 0, 13, 0), .VerticalAlignment = VerticalAlignment.Center}
        Btn.ToolTip = "只清理这一类的缓存。"
        AddHandler Btn.Click,
            Sub(sender As Object, e As MouseButtonEventArgs)
                ClearCacheCategory(Cat)
            End Sub
        Grid.SetColumn(Btn, 2)
        Row.Children.Add(Btn)

        CacheSizeTexts(Cat.Kind) = LabSize
        CacheBars(Cat.Kind) = Fill
        Return Row
    End Function

    ''' <summary>后台统计各类缓存占用，统计完回 UI 线程刷新显示。</summary>
    Private Sub RefreshCacheUsage()
        If CacheCategories Is Nothing OrElse IsCacheMeasuring OrElse IsCacheClearing Then Return
        IsCacheMeasuring = True
        Try
            LabCacheTotal.Text = "正在统计缓存占用……"
            LabCacheSub.Text = ""
            BtnCacheRefresh.IsEnabled = False
            For Each Kind In CacheSizeTexts.Keys.ToList()
                CacheSizeTexts(Kind).Text = "…"
            Next
        Catch ex As Exception
        End Try
        RunInNewThread(
            Sub()
                CacheManager.MeasureAll(CacheCategories)
                RunInUi(Sub() ApplyCacheUsage())
            End Sub, "Cache Measure", ThreadPriority.BelowNormal)
    End Sub

    ''' <summary>把统计结果画到界面上。</summary>
    Private Sub ApplyCacheUsage()
        Try
            IsCacheMeasuring = False
            BtnCacheRefresh.IsEnabled = True
            If CacheCategories Is Nothing Then Return
            Dim Total As Long = CacheManager.TotalBytes(CacheCategories)
            Dim TotalFiles As Integer = CacheManager.TotalFiles(CacheCategories)
            Dim Max As Long = 1
            For Each Cat In CacheCategories
                If Cat.Bytes > Max Then Max = Cat.Bytes
            Next
            For Each Cat In CacheCategories
                If CacheSizeTexts.ContainsKey(Cat.Kind) Then CacheSizeTexts(Cat.Kind).Text = Cat.SizeText
                If CacheBars.ContainsKey(Cat.Kind) Then
                    Dim Ratio As Double = If(Cat.Bytes <= 0, 0, CDbl(Cat.Bytes) / Max)
                    CacheBars(Cat.Kind).Width = If(Cat.Bytes <= 0, 0, Math.Max(2, CacheBarWidth * Ratio))
                End If
            Next
            LabCacheTotal.Text = If(Total <= 0, "当前没有缓存", "缓存共占用 " & ModArchive.FormatSize(Total))
            LabCacheSub.Text = If(TotalFiles <= 0, "", $"共 {TotalFiles} 个文件")
        Catch ex As Exception
            Logger.Warn(ex, "刷新缓存占用显示失败")
        End Try
    End Sub

    '重新统计
    Private Sub BtnCacheRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheRefresh.Click
        RefreshCacheUsage()
    End Sub
    '展开 / 收起各类占用
    Private Sub BtnCacheExpand_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheExpand.Click
        Try
            Dim Show As Boolean = PanCacheList.Visibility <> Visibility.Visible
            PanCacheList.Visibility = If(Show, Visibility.Visible, Visibility.Collapsed)
            BtnCacheExpand.Text = If(Show, "收起各类占用 ▴", "展开各类占用 ▾")
            If Show Then RefreshCacheUsage()
        Catch ex As Exception
            Logger.Warn(ex, "切换缓存列表显示失败")
        End Try
    End Sub
    '打开缓存文件夹
    Private Sub BtnCacheOpen_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheOpen.Click
        Try
            DirectoryUtils.Create(PathCache)
            OpenExplorer(PathCache)
        Catch ex As Exception
            Logger.Error(ex, "打开缓存文件夹失败", LogBehavior.Toast)
        End Try
    End Sub
    '全部清理
    Private Sub BtnCacheClearAll_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheClearAll.Click
        If CacheCategories Is Nothing Then Return
        If MyMsgBox("清理全部缓存？" & vbCrLf & "会释放占用的空间，之后用到的内容会重新生成；内置网页的登录状态也会退出。" & vbCrLf &
                    "存档、游戏与设置都不受影响。", "清理全部缓存", "全部清理", "取消", IsWarn:=True) <> 1 Then Return
        RunClearCache(New List(Of CacheManager.CacheCategory)(CacheCategories))
    End Sub

    ''' <summary>清理单类缓存：需要确认的会先问一句。</summary>
    Private Sub ClearCacheCategory(Cat As CacheManager.CacheCategory)
        If Cat Is Nothing OrElse CacheCategories Is Nothing Then Return
        If Cat.Confirm IsNot Nothing Then
            If MyMsgBox(Cat.Confirm, "清理" & Cat.Name, "清理", "取消", IsWarn:=True) <> 1 Then Return
        End If
        RunClearCache(New List(Of CacheManager.CacheCategory) From {Cat})
    End Sub

    ''' <summary>后台清理，清完重新统计并提示结果。</summary>
    Private Sub RunClearCache(Targets As List(Of CacheManager.CacheCategory))
        If IsCacheClearing Then Return
        If IsCacheMeasuring Then
            Hint("还在统计缓存占用，稍等一下再清理", HintType.Blue, False)
            Return
        End If
        IsCacheClearing = True
        Try
            BtnCacheClearAll.IsEnabled = False
            BtnCacheRefresh.IsEnabled = False
        Catch ex As Exception
        End Try
        RunInNewThread(
            Sub()
                Dim Count As Integer = 0
                Dim Failed As New List(Of String)
                For Each Cat In Targets
                    Try
                        Count += CacheManager.Clear(Cat)
                    Catch ex As Exception
                        Failed.Add(Cat.Name)
                        Logger.Warn(ex, $"清理缓存失败：{Cat.Name}")
                    End Try
                Next
                RunInUi(
                    Sub()
                        Try
                            IsCacheClearing = False
                            BtnCacheClearAll.IsEnabled = True
                            BtnCacheRefresh.IsEnabled = True
                        Catch ex As Exception
                        End Try
                        If Failed.Any() Then
                            Hint($"已清理 {Count} 个缓存文件，{Failed.Join("、")} 没能全部清理（可能正被占用）", HintType.Red, False)
                        ElseIf Count = 0 Then
                            Hint("这些缓存本来就是空的", HintType.Blue, False)
                        Else
                            Hint($"已清理 {Count} 个缓存文件", HintType.Green, False)
                        End If
                        RefreshCacheUsage()
                    End Sub)
            End Sub, "Cache Clear", ThreadPriority.BelowNormal)
    End Sub

#End Region

#Region "设置与体检"

    '检查更新
    Private Sub BtnSystemCheckUpdate_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemCheckUpdate.Click
        CheckLauncherUpdate()
    End Sub
    '环境体检
    Private Sub BtnSystemEnvCheck_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemEnvCheck.Click
        ShowEnvCheck()
    End Sub

    '重新查看使用引导
    Private Sub BtnSystemGuide_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemGuide.Click
        ModGuide.StartGuide()
    End Sub

    '导出设置
    Private Sub BtnSystemSettingExp_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemSettingExp.Click
        Try
            Dim FilePath = Dialogs.SaveFile("保存缘启设置", $"缘启设置 {Now:yyyy-MM-dd}.json", SetupConfigDefaultFolder(),
                                            {("json", "缘启设置文件")})
            If FilePath Is Nothing Then Return '用户取消
            Settings.Set("CacheSetupConfig", FilePath) '下次直接从这次选的位置打开
            Dim Count = ExportConfig(FilePath)
            Hint($"已导出 {Count} 项设置！", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "导出设置失败")
            MyMsgBox("导出设置失败：" & vbCrLf & ex.Message, "导出设置", "确定", IsWarn:=True)
        End Try
    End Sub

    '导入设置
    Private Sub BtnSystemSettingImp_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemSettingImp.Click
        Try
            If MyMsgBox($"导入设置会覆盖当前的启动器设置，且无法撤销。{vbCrLf}建议先使用「导出设置」备份当前的设置。{vbCrLf}{vbCrLf}确定要继续吗？", "导入设置", "继续", "取消") = 2 Then Return
            Dim FileList = Dialogs.SelectFile("选择缘启设置文件", False, SetupConfigDefaultFolder(),
                                              {({"json"}, "缘启设置文件")})
            If FileList Is Nothing OrElse Not FileList.Any() Then Return '用户取消
            Settings.Set("CacheSetupConfig", FileList.First()) '下次直接从这次选的位置打开
            Dim Count = ImportConfig(FileList.First())
            Reload() '刷新当前页面上显示的设置
            MyMsgBox($"导入完成，共应用了 {Count} 项设置。{vbCrLf}部分设置（如主题颜色、界面尺寸）需要重启启动器后才能完全生效。", "导入设置")
        Catch ex As Exception
            Logger.Error(ex, "导入设置失败")
            MyMsgBox("导入设置失败：" & vbCrLf & ex.Message, "导入设置", "确定", IsWarn:=True)
        End Try
    End Sub

    ''' <summary>
    ''' 设置导出/导入对话框的默认位置：优先上次选过的地方（记的是完整文件路径，对话框会落到它所在文件夹），
    ''' 没有记录时用桌面，最后兜底为启动器目录。
    ''' </summary>
    Private Shared Function SetupConfigDefaultFolder() As String
        Try
            Dim Cached As String = Settings.Get(Of String)("CacheSetupConfig")
            If Not String.IsNullOrWhiteSpace(Cached) Then Return Cached
        Catch ex As Exception
        End Try
        Try
            Dim DesktopPath As String = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            If Not String.IsNullOrWhiteSpace(DesktopPath) Then Return DesktopPath & "\"
        Catch ex As Exception
        End Try
        Return Paths.BaseThenName
    End Function
#End Region

End Class
