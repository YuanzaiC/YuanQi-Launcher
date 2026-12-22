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
        RunInUi(AddressOf ApplyBrowserTranslateRow)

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

    ''' <summary>「翻译设置」按键只在开启浏览器翻译后显示，和复选框同一行居中；出现和收起都带渐显/渐隐。</summary>
    Private Sub ApplyBrowserTranslateRow()
        Try
            If BtnBrowserTranslateSettings Is Nothing OrElse CheckBrowserTranslate Is Nothing Then Return
            Dim Show As Boolean = CheckBrowserTranslate.Checked
            If Show Then
                If BtnBrowserTranslateSettings.Visibility = Visibility.Visible AndAlso BtnBrowserTranslateSettings.Opacity >= 0.999 Then Return
                AniStop("Setup BrowserTranslateSettings")
                BtnBrowserTranslateSettings.Visibility = Visibility.Visible
                If AniControlEnabled = 0 AndAlso IsLoaded Then
                    BtnBrowserTranslateSettings.Opacity = 0
                    AniStart(AaOpacity(BtnBrowserTranslateSettings, 1, 180, 0, New AniEaseOutFluent(AniEasePower.Weak)), "Setup BrowserTranslateSettings")
                Else
                    BtnBrowserTranslateSettings.Opacity = 1
                End If
            Else
                If BtnBrowserTranslateSettings.Visibility <> Visibility.Visible Then
                    BtnBrowserTranslateSettings.Opacity = 1
                    Return
                End If
                AniStop("Setup BrowserTranslateSettings")
                If AniControlEnabled = 0 AndAlso IsLoaded Then
                    AniStart({
                        AaOpacity(BtnBrowserTranslateSettings, -BtnBrowserTranslateSettings.Opacity, 140, 0, New AniEaseInFluent(AniEasePower.Weak)),
                        AaCode(
                        Sub()
                            If CheckBrowserTranslate IsNot Nothing AndAlso CheckBrowserTranslate.Checked Then Return
                            BtnBrowserTranslateSettings.Visibility = Visibility.Collapsed
                            BtnBrowserTranslateSettings.Opacity = 1
                        End Sub,, True)
                    }, "Setup BrowserTranslateSettings")
                Else
                    BtnBrowserTranslateSettings.Visibility = Visibility.Collapsed
                    BtnBrowserTranslateSettings.Opacity = 1
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "切换翻译设置按键显示失败")
        End Try
    End Sub

    Private Sub CheckBrowserTranslate_Change(sender As Object, user As Boolean) Handles CheckBrowserTranslate.Change
        RunInUi(AddressOf ApplyBrowserTranslateRow)
    End Sub

    Private Sub BtnBrowserTranslateSettings_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnBrowserTranslateSettings.Click
        Try
            PageWeb.OpenTranslationSettings()
        Catch ex As Exception
            Logger.Warn(ex, "打开翻译插件设置页失败")
            Hint("打开翻译设置失败，请稍后再试", HintType.Red, False)
        End Try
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

    '占用分类只在第一次进入本页时建一次，之后每次进页只重新统计大小
    Private CacheCategories As List(Of CacheManager.CacheCategory)
    Private IsCacheMeasuring As Boolean
    Private IsCacheClearing As Boolean
    Private IsCacheRowAnimating As Boolean
    Private _CacheClearBtnTimer As Windows.Threading.DispatcherTimer
    ''' <summary>占比条的固定宽度：按最大的一类撑满，其余按比例。</summary>
    Private Const CacheBarWidth As Double = 132

    ''' <summary>建立占用列表并统计（重复调用只重新统计）。</summary>
    Private Sub InitCachePanel()
        Try
            If PanCacheList Is Nothing Then Return
            If CacheCategories Is Nothing Then
                CacheCategories = CacheManager.GetCategories()
                PanCacheList.Children.Clear()
            End If
            RefreshCacheUsage()
        Catch ex As Exception
            Logger.Error(ex, "建立占用列表失败", LogBehavior.Toast)
        End Try
    End Sub

    ''' <summary>一条占用项：可整体收起的分隔线 + 名称说明、占比条、清理按钮（不推荐清理的用红色）。</summary>
    Private Function BuildCacheRow(Cat As CacheManager.CacheCategory, MaxBytes As Long, ShowSeparator As Boolean) As FrameworkElement
        Dim Holder As New StackPanel
        If ShowSeparator Then
            Holder.Children.Add(New Border With {.Height = 1, .Margin = New Thickness(0, 2, 0, 0), .Background = CType(FindResource("ColorBrushGray7"), Brush)})
        End If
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
        Grid.SetColumn(Info, 0)
        Row.Children.Add(Info)

        '中：占比条 + 大小
        Dim BarPanel As New StackPanel With {.Width = CacheBarWidth, .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(0, 0, 16, 0)}
        Dim Track As New Border With {.Height = 6, .CornerRadius = New CornerRadius(3), .HorizontalAlignment = HorizontalAlignment.Stretch}
        Track.SetResourceReference(Border.BackgroundProperty, "ColorBrushGray6")
        Dim Ratio As Double = If(Cat.Bytes <= 0 OrElse MaxBytes <= 0, 0, CDbl(Cat.Bytes) / MaxBytes)
        Dim Fill As New Border With {.Height = 6, .CornerRadius = New CornerRadius(3), .HorizontalAlignment = HorizontalAlignment.Left,
                                     .Width = If(Cat.Bytes <= 0, 0, Math.Max(2, CacheBarWidth * Ratio))}
        Fill.SetResourceReference(Border.BackgroundProperty, "ColorBrush3")
        Track.Child = Fill
        Dim LabSize As New TextBlock With {.Text = Cat.SizeText, .FontSize = 12, .HorizontalAlignment = HorizontalAlignment.Right, .Margin = New Thickness(0, 5, 0, 0)}
        LabSize.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3")
        BarPanel.Children.Add(Track)
        BarPanel.Children.Add(LabSize)
        Grid.SetColumn(BarPanel, 1)
        Row.Children.Add(BarPanel)

        '右：每一类都有单独的清理按钮，不推荐清理的用红色并二次确认
        Dim Btn As New MyButton With {.Height = 30, .MinWidth = 76, .Text = "清理", .Padding = New Thickness(13, 0, 13, 0), .VerticalAlignment = VerticalAlignment.Center}
        If Cat.Recommended Then
            Btn.ToolTip = "只清理这一类内容。"
        Else
            Btn.ColorType = MyButton.ColorState.Red
            Btn.ToolTip = "不推荐清理，点击后会先确认。"
        End If
        AddHandler Btn.Click,
            Sub(sender As Object, e As MouseButtonEventArgs)
                ClearCacheCategory(Cat, Holder)
            End Sub
        Grid.SetColumn(Btn, 2)
        Row.Children.Add(Btn)
        Holder.Children.Add(Row)
        Return Holder
    End Function

    ''' <summary>后台统计各类占用，统计完回 UI 线程刷新显示。</summary>
    Private Sub RefreshCacheUsage()
        If CacheCategories Is Nothing OrElse IsCacheMeasuring OrElse IsCacheClearing Then Return
        IsCacheMeasuring = True
        Try
            LabCacheTotal.Text = "正在统计占用……"
            LabCacheSub.Text = ""
            BtnCacheRefresh.IsEnabled = False
        Catch ex As Exception
        End Try
        RunInNewThread(
            Sub()
                CacheManager.MeasureAll(CacheCategories)
                RunInUi(Sub() ApplyCacheUsage())
            End Sub, "Cache Measure", ThreadPriority.BelowNormal)
    End Sub

    ''' <summary>把统计结果按占用从大到小画到界面上，没有占用的条目直接不显示。</summary>
    Private Sub ApplyCacheUsage()
        Try
            IsCacheMeasuring = False
            BtnCacheRefresh.IsEnabled = True
            If CacheCategories Is Nothing Then Return
            Dim Total As Long = CacheManager.TotalBytes(CacheCategories)
            Dim TotalFiles As Integer = CacheManager.TotalFiles(CacheCategories)
            Dim VisibleCats As New List(Of CacheManager.CacheCategory)
            For Each Cat In CacheCategories
                If Cat.Bytes > 0 Then VisibleCats.Add(Cat)
            Next
            VisibleCats.Sort(Function(A, B)
                                 Dim Cmp As Integer = B.Bytes.CompareTo(A.Bytes)
                                 If Cmp <> 0 Then Return Cmp
                                 Return String.Compare(A.Name, B.Name, StringComparison.CurrentCulture)
                             End Function)
            PanCacheList.Children.Clear()
            If VisibleCats.Count = 0 Then
                Dim EmptyHint As New TextBlock With {.Text = "当前没有可显示的占用", .FontSize = 12, .Margin = New Thickness(0, 12, 0, 6), .HorizontalAlignment = HorizontalAlignment.Center}
                EmptyHint.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray4")
                PanCacheList.Children.Add(EmptyHint)
            Else
                Dim MaxBytes As Long = VisibleCats(0).Bytes
                For i = 0 To VisibleCats.Count - 1
                    Dim CurrentCat As CacheManager.CacheCategory = VisibleCats(i) 'VB 的 For 变量是共用的，闭包必须拷一份
                    PanCacheList.Children.Add(BuildCacheRow(CurrentCat, MaxBytes, i > 0))
                Next
            End If
            LabCacheTotal.Text = If(Total <= 0, "当前没有可统计的占用", "共占用 " & ModArchive.FormatSize(Total))
            LabCacheSub.Text = If(TotalFiles <= 0, "", $"共 {TotalFiles} 个文件")
        Catch ex As Exception
            Logger.Warn(ex, "刷新占用显示失败")
        End Try
    End Sub

    '重新统计
    Private Sub BtnCacheRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheRefresh.Click
        RefreshCacheUsage()
    End Sub
    '展开 / 收起占用明细
    Private Sub BtnCacheExpand_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheExpand.Click
        Try
            Dim Show As Boolean = PanCacheList.Visibility <> Visibility.Visible
            PanCacheList.Visibility = If(Show, Visibility.Visible, Visibility.Collapsed)
            BtnCacheExpand.Text = If(Show, "收起占用明细 ▴", "展开占用明细 ▾")
            If Show Then RefreshCacheUsage()
        Catch ex As Exception
            Logger.Warn(ex, "切换占用明细显示失败")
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
    '清理推荐项：点一下直接清理，不弹确认，按钮显示清理中与完成状态
    Private Sub BtnCacheClearAll_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCacheClearAll.Click
        If CacheCategories Is Nothing OrElse IsCacheClearing OrElse IsCacheRowAnimating Then Return
        If IsCacheMeasuring Then
            Hint("还在统计占用，稍等一下再清理", HintType.Blue, False)
            Return
        End If
        Dim Targets As New List(Of CacheManager.CacheCategory)
        For Each Cat In CacheCategories
            If Cat.Recommended Then Targets.Add(Cat)
        Next
        If Targets.Count = 0 Then Return
        BtnCacheClearAll.IsEnabled = False
        BtnCacheClearAll.Text = "清理中..."
        RunClearCache(Targets, Nothing, True)
    End Sub

    ''' <summary>清理单类内容：不推荐的红色按钮会先二次确认，清完后整条占用以收起动画消失。</summary>
    Private Sub ClearCacheCategory(Cat As CacheManager.CacheCategory, RowControl As FrameworkElement)
        If Cat Is Nothing OrElse CacheCategories Is Nothing OrElse IsCacheClearing OrElse IsCacheRowAnimating Then Return
        If Cat.Confirm IsNot Nothing Then
            Dim Warn As Boolean = Not Cat.Recommended
            If MyMsgBox(Cat.Confirm, "清理" & Cat.Name, "清理", "取消", IsWarn:=Warn) <> 1 Then Return
        End If
        RunClearCache(New List(Of CacheManager.CacheCategory) From {Cat}, RowControl)
    End Sub

    ''' <summary>后台清理，清完后刷新占用；单条清理会先播放消除动画。</summary>
    Private Sub RunClearCache(Targets As List(Of CacheManager.CacheCategory), Optional RowToRemove As FrameworkElement = Nothing, Optional FromRecommended As Boolean = False)
        If IsCacheClearing OrElse IsCacheRowAnimating Then Return
        If IsCacheMeasuring Then
            Hint("还在统计占用，稍等一下再清理", HintType.Blue, False)
            Return
        End If
        IsCacheClearing = True
        Try
            If Not FromRecommended Then BtnCacheClearAll.IsEnabled = False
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
                        Logger.Warn(ex, $"清理占用失败：{Cat.Name}")
                    End Try
                Next
                RunInUi(
                    Sub()
                        Try
                            IsCacheClearing = False
                            BtnCacheRefresh.IsEnabled = True
                        Catch ex As Exception
                        End Try
                        If FromRecommended Then
                            If Failed.Any() Then Hint($"部分内容没能清理（{Failed.Join("、")}，可能正被占用）", HintType.Red, False)
                            Try
                                BtnCacheClearAll.Text = "清理完成"
                                ScheduleCacheClearButtonReset()
                            Catch ex As Exception
                            End Try
                            RefreshCacheUsage()
                            Return
                        End If
                        Try
                            BtnCacheClearAll.IsEnabled = True
                        Catch ex As Exception
                        End Try
                        If Failed.Any() Then
                            Hint($"已清理 {Count} 个文件，{Failed.Join("、")} 没能全部清理（可能正被占用）", HintType.Red, False)
                        ElseIf Count = 0 Then
                            Hint("这一类内容现在没有可清理的文件（可能正被占用）", HintType.Blue, False)
                        End If
                        If RowToRemove IsNot Nothing AndAlso Count > 0 Then
                            IsCacheRowAnimating = True
                            RemoveCacheRowAnimated(RowToRemove,
                                Sub()
                                    IsCacheRowAnimating = False
                                    RefreshCacheUsage()
                                End Sub)
                        Else
                            RefreshCacheUsage()
                        End If
                    End Sub)
            End Sub, "Cache Clear", ThreadPriority.BelowNormal)
    End Sub

    ''' <summary>单条占用清完后：淡出并收起高度，动画结束再重新统计刷新列表。</summary>
    Private Sub RemoveCacheRowAnimated(RowControl As FrameworkElement, OnDone As Action)
        If RowControl Is Nothing OrElse RowControl.Parent Is Nothing Then
            If OnDone IsNot Nothing Then OnDone()
            Return
        End If
        RowControl.IsHitTestVisible = False
        Dim StartHeight As Double = If(RowControl.ActualHeight > 0, RowControl.ActualHeight, 40)
        AniStart({
            AaOpacity(RowControl, -1, 170, 20, New AniEaseOutFluent(AniEasePower.Weak)),
            AaHeight(RowControl, -StartHeight, 220, 20, New AniEaseOutFluent(AniEasePower.Weak)),
            AaCode(Sub()
                       If OnDone IsNot Nothing Then OnDone()
                   End Sub, , True)
        }, "Cache Row Remove " & Guid.NewGuid().ToString("N"))
    End Sub

    ''' <summary>「清理完成」显示一小会儿后恢复成「清理推荐项」并重新可用。</summary>
    Private Sub ScheduleCacheClearButtonReset()
        If _CacheClearBtnTimer IsNot Nothing Then _CacheClearBtnTimer.Stop()
        Dim T As New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(1400)}
        AddHandler T.Tick,
            Sub(s, e)
                T.Stop()
                If _CacheClearBtnTimer Is T Then _CacheClearBtnTimer = Nothing
                Try
                    BtnCacheClearAll.Text = "清理推荐项"
                    BtnCacheClearAll.IsEnabled = True
                Catch ex As Exception
                End Try
            End Sub
        _CacheClearBtnTimer = T
        T.Start()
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
