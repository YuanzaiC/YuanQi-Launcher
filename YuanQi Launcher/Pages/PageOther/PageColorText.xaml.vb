Imports System.Windows.Threading
Imports System.Windows.Media.Effects
Imports System.Windows.Media.Imaging

''' <summary>
''' 彩色文字生成器：左侧编辑（输入 / 样式 / 颜色 / 渐变），右侧预览（聊天 / MotD / 标题三场景）与输出（§码、&amp;码、JSON、MiniMessage 四格式）。
''' </summary>
Public Class PageColorText

    ' ==================== 撤销 / 重做（快照栈） ====================
    Private _UndoList As New List(Of String)
    Private _UndoPtr As Integer = -1
    Private _Restoring As Boolean = False
    Private _ProgrammaticOp As Boolean = False
    Private _LastPushTick As Integer = 0
    Private _LastPushTyping As Boolean = False
    Private Const MaxUndo As Integer = 100

    ' ==================== 场景 / 格式 / 渐变 ====================
    Private _Format As McColorText.McOutputFormat = McColorText.McOutputFormat.Section
    Private _GradStart As Color = Color.FromRgb(255, 210, 120)
    Private _GradEnd As Color = Color.FromRgb(255, 40, 0)
    Private _RainbowBar As Boolean = False
    Private _BrushDuo As LinearGradientBrush
    Private _BrushRainbow As LinearGradientBrush

    ' ==================== 混淆动画 ====================
    Private _ObfTimer As New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(100)}
    ' 每个混淆片段对应一组 Run：主层 +（阴影开启时）阴影层，共用同一串随机字符，避免两层乱码不同步
    Private _ObfGroups As New List(Of Run())

    ' ==================== 预览选项 / 刷新 ====================
    Private _PreviewShadow As Boolean = True
    Private _PreviewLightBg As Boolean = False
    Private _PreviewRefreshQueued As Boolean = False

    ' ==================== 场景左右翻页 ====================
    Private Const SceneSlideTime As Integer = 280
    Private _SceneIndex As Integer = 0
    Private _SceneShown As FrameworkElement
    Private _SceneSnap As FrameworkElement
    Private _SceneMover As FrameworkElement
    Private _SceneSlideActive As Boolean = False
    Private _SceneSlideDeadline As Long = 0
    Private _SceneGuardHooked As Boolean = False
    Private _CrossfadeSnap As FrameworkElement
    Private ReadOnly SceneGuardTimer As New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(120)}

    ' ==================== 输出格式切换 ====================
    Private _FormatIndex As Integer = 0

    ' ==================== 色块 ====================
    Private _Swatches As New List(Of Button)

    Private Sub PageColorText_Loaded() Handles Me.Loaded
        InitPreviewOptions()
        InitClassicColors()
        InitGradient()
        '撤销栈种子：保留最初空状态
        _UndoList.Clear()
        _UndoList.Add(TextColorInput.Text)
        _UndoPtr = 0
        UpdateUndoButtons()
        AddHandler _ObfTimer.Tick, AddressOf ObfTimer_Tick
        If Not _SceneGuardHooked Then
            _SceneGuardHooked = True
            AddHandler SceneGuardTimer.Tick, AddressOf SceneGuardTick
        End If
        '挂载处于切页动画的 AniControlEnabled 抑制窗口内：入场动画延迟 30ms 触发，每次进入都播放
        AniStart({AaCode(Sub() AnimateModulesEnter(), 30, True)}, "PageColorText Enter Trigger")
        InitSceneState()
        UpdateSceneClip()
        RefreshAll()
        '窄窗口下把标题与右侧控件改成上下两排（重复进入页面时不重复挂事件）
        If Not _ResponsiveHooked Then
            _ResponsiveHooked = True
            AddHandler SizeChanged, AddressOf PageColorText_SizeChanged
        End If
        ApplyResponsiveHeader()
        '等首次布局算出各分段按钮实际宽度后，把选中滑块直接摆到位（不播动画）
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, New Action(
            Sub()
                If Not IsLoaded Then Return
                MoveAllSegSliders(False)
            End Sub))
    End Sub

    ' ==================== 窄窗口自适应 ====================
    ' 窗口缩到标题与右侧控件会互相遮挡时，把右侧控件挪到下一排
    Private Const ResponsiveNarrowWidth As Double = 780
    Private _ResponsiveHooked As Boolean = False

    Private Sub PageColorText_SizeChanged(sender As Object, e As SizeChangedEventArgs)
        ApplyResponsiveHeader()
    End Sub

    ''' <summary>预览翻页时裁切区也按卡片圆角裁切，避免滑到边界露出一条直角切边。</summary>
    Private Sub UpdateSceneClip()
        Try
            If PanSceneClip Is Nothing Then Return
            Dim W As Double = PanSceneClip.ActualWidth
            Dim H As Double = PanSceneClip.ActualHeight
            If W < 1 OrElse H < 1 Then Return
            Dim Geo As New RectangleGeometry(New Rect(0, 0, W, H), 10, 10)
            Geo.Freeze()
            PanSceneClip.Clip = Geo
        Catch ex As Exception
            Logger.Warn(ex, "更新彩色文字预览圆角裁切失败")
        End Try
    End Sub

    Private Sub PanSceneClip_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanSceneClip.SizeChanged
        UpdateSceneClip()
    End Sub

    Private Sub ApplyResponsiveHeader()
        Try
            Dim Narrow As Boolean = ActualWidth > 0 AndAlso ActualWidth < ResponsiveNarrowWidth
            ReflowHeader(PanHeader, PanHeaderRight, Narrow)
            ReflowHeader(PanTextInputHead, LabTextInputHint, Narrow)
            ReflowHeader(PanColorHead, LabColorName, Narrow)
            ReflowHeader(PanGradientHead, LabGradientHint, Narrow)
            ReflowHeader(PanSceneHead, PanSceneSeg, Narrow)
            ReflowHeader(PanFormatHead, PanFormatSeg, Narrow)
        Catch ex As Exception
            Logger.Warn(ex, "调整彩色文字页面布局失败")
        End Try
    End Sub

    ''' <summary>把「标题 + 右侧控件」在单排 / 两排之间切换。</summary>
    Private Sub ReflowHeader(Head As Grid, RightPart As FrameworkElement, Narrow As Boolean)
        If Head Is Nothing OrElse RightPart Is Nothing Then Return
        If Narrow Then
            If Grid.GetRow(RightPart) = 1 Then Return
            Grid.SetRow(RightPart, 1)
            Grid.SetColumn(RightPart, 0)
            Grid.SetColumnSpan(RightPart, 2)
            RightPart.HorizontalAlignment = HorizontalAlignment.Left
            RightPart.Margin = New Thickness(0, 8, 0, 0)
        Else
            If Grid.GetRow(RightPart) = 0 Then Return
            Grid.SetRow(RightPart, 0)
            Grid.SetColumn(RightPart, 1)
            Grid.SetColumnSpan(RightPart, 1)
            RightPart.HorizontalAlignment = HorizontalAlignment.Right
            RightPart.Margin = New Thickness(0)
        End If
    End Sub

    Private Sub PageColorText_Unloaded() Handles Me.Unloaded
        _ObfTimer.IsEnabled = False
        Try
            AniStop("Color Scene Slide")
            AniStop("Color Format Switch")
            AniStop("Color Preview Option")
            AniStop("Color Shadow Toggle")
            AniStop("Color Bg Toggle")
            AniStop("Color Scene Slider")
            AniStop("Color Format Slider")
            CleanupSceneSlide()
            CleanupPreviewCrossfade()
            SceneGuardTimer.Stop()
            ResetFormatOutputVisual()
        Catch ex As Exception
            Logger.Warn(ex, "离开彩色文字页时复位过渡失败")
        End Try
    End Sub

        ' <summary>模块依次淡入上移：页头 + 左右两栏的各卡片交错入场。</summary>
    Private Sub AnimateModulesEnter()
        Try
            If AniControlEnabled <> 0 Then Return
            Dim Order As New List(Of UIElement) From {PanHeader}
            Dim LeftList = PanColLeft.Children.OfType(Of UIElement)().ToList()
            Dim RightList = PanColRight.Children.OfType(Of UIElement)().ToList()
            For i As Integer = 0 To Math.Max(LeftList.Count, RightList.Count) - 1
                If i < LeftList.Count Then Order.Add(LeftList(i))
                If i < RightList.Count Then Order.Add(RightList(i))
            Next
            Dim Anims As New List(Of AniData)
            For i As Integer = 0 To Order.Count - 1
                Dim Elem As UIElement = Order(i)
                Elem.Opacity = 0
                Elem.RenderTransform = New TranslateTransform(0, 16)
                Anims.Add(AaOpacity(Elem, 1, 240, 60 + i * 45, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Elem, -16, 320, 60 + i * 45, New AniEaseOutFluent(AniEasePower.Weak)))
            Next
            AniStart(Anims.ToArray(), "PageColorText Enter")
        Catch ex As Exception
            Logger.Warn(ex, "彩色文字页入场动画失败")
        End Try
    End Sub

    ' ==================== 撤销 / 重做 ====================

    ''' <summary>在程序化修改文本外包裹此方法，使撤销栈记录为独立操作（不打并与输入合并）。</summary>
    Private Sub ApplyChange(action As Action)
        _ProgrammaticOp = True
        Try
            action()
        Finally
            _ProgrammaticOp = False
        End Try
    End Sub

    Private Sub PushUndo(typing As Boolean)
        Dim text = TextColorInput.Text
        Dim tick = Environment.TickCount
        If _UndoList.Count > 0 AndAlso _UndoPtr >= 0 AndAlso _UndoList(_UndoPtr) = text Then
            _LastPushTyping = typing
            Return
        End If
        If typing AndAlso _LastPushTyping AndAlso _UndoList.Count > 0 AndAlso tick - _LastPushTick < 600 Then
            '连续击键合并为一条快照
            _UndoList(_UndoPtr) = text
        Else
            If _UndoPtr < _UndoList.Count - 1 Then _UndoList.RemoveRange(_UndoPtr + 1, _UndoList.Count - _UndoPtr - 1)
            _UndoList.Add(text)
            If _UndoList.Count > MaxUndo Then _UndoList.RemoveAt(0)
            _UndoPtr = _UndoList.Count - 1
        End If
        _LastPushTick = tick
        _LastPushTyping = typing
        UpdateUndoButtons()
    End Sub

    Private Sub Undo()
        If _UndoPtr <= 0 Then Return
        _UndoPtr -= 1
        RestoreState(_UndoList(_UndoPtr))
    End Sub

    Private Sub Redo()
        If _UndoPtr >= _UndoList.Count - 1 Then Return
        _UndoPtr += 1
        RestoreState(_UndoList(_UndoPtr))
    End Sub

    Private Sub RestoreState(text As String)
        _Restoring = True
        Try
            TextColorInput.Text = text
            TextColorInput.CaretIndex = text.Length
        Finally
            _Restoring = False
        End Try
        RefreshAll()
        UpdateUndoButtons()
    End Sub

    Private Sub UpdateUndoButtons()
        If BtnColorUndo Is Nothing OrElse BtnColorRedo Is Nothing Then Return
        BtnColorUndo.IsEnabled = _UndoPtr > 0
        BtnColorRedo.IsEnabled = _UndoPtr < _UndoList.Count - 1
    End Sub

    Private Sub TextColorInput_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TextColorInput.TextChanged
        If _Restoring Then Return
        PushUndo(Not _ProgrammaticOp)
        '统计与光标状态立即更新，预览与输出合并到下一帧统一重建，连续输入时不会重复解析三份场景
        Dim raw = If(TextColorInput.Text, "")
        UpdateStats(raw)
        UpdateCaretState()
        QueuePreviewRefresh()
    End Sub

    Private Sub TextColorInput_SelectionChanged(sender As Object, e As RoutedEventArgs) Handles TextColorInput.SelectionChanged
        UpdateCaretState()
    End Sub

    Private Sub BtnColorUndo_Click(sender As Object, e As RoutedEventArgs) Handles BtnColorUndo.Click
        Undo()
    End Sub

    Private Sub BtnColorRedo_Click(sender As Object, e As RoutedEventArgs) Handles BtnColorRedo.Click
        Redo()
    End Sub

    ' ==================== 编辑操作 ====================

    Private Sub InsertAtCaret(code As String)
        Dim pos = Math.Min(TextColorInput.CaretIndex, TextColorInput.Text.Length)
        TextColorInput.Text = TextColorInput.Text.Insert(pos, code)
        TextColorInput.CaretIndex = Math.Min(pos + code.Length, TextColorInput.Text.Length)
    End Sub

    ''' <summary>是不是颜色码字符（0-9 a-f 与重置用的 r）。</summary>
    Private Shared Function IsColorCodeChar(c As Char) As Boolean
        Dim lower As Char = Char.ToLowerInvariant(c)
        Return (lower >= "0"c AndAlso lower <= "9"c) OrElse
               (lower >= "a"c AndAlso lower <= "f"c) OrElse
               lower = "r"c
    End Function

    ''' <summary>
    ''' 插入颜色码。光标前正好压着一个颜色码时直接把它换掉，而不是再插一个。
    ''' <para/>连续点几次颜色，输入框里就不会堆成 §c§e§a 一串——只有最后一个生效，
    ''' 前面那些全是噪声，还容易看错当前用的是哪个颜色。
    ''' </summary>
    Private Sub InsertColorCode(code As String)
        Try
            Dim text = TextColorInput.Text
            Dim pos = Math.Min(TextColorInput.CaretIndex, text.Length)
            If pos >= 2 AndAlso text(pos - 2) = "§"c AndAlso IsColorCodeChar(text(pos - 1)) Then
                ApplyChange(Sub()
                                TextColorInput.Text = text.Remove(pos - 2, 2).Insert(pos - 2, code)
                                TextColorInput.CaretIndex = pos
                            End Sub)
                Return
            End If
            ApplyChange(Sub() InsertAtCaret(code))
        Catch ex As Exception
            Logger.Warn(ex, "插入颜色码失败")
        End Try
    End Sub

    ''' <summary>样式码切换：作用于选中文字（含撤销重建），否则作用于光标处。</summary>
    Private Sub ToggleStyle(code As Char)
        Try
            Dim raw = TextColorInput.Text
            If TextColorInput.SelectionLength > 0 Then
                Dim s = TextColorInput.SelectionStart, l = TextColorInput.SelectionLength
                Dim state = McColorText.GetStateAt(raw, s)
                Dim sel = McColorText.RemoveStyleCode(raw.Substring(s, l), code)
                Dim newSel As String
                If McColorText.IsStyleActive(state, code) Then
                    newSel = "§r" & McColorText.ResumeCodes(state, code) & sel
                Else
                    newSel = "§" & code & sel
                End If
                ApplyChange(Sub()
                                TextColorInput.SelectedText = newSel
                                TextColorInput.SelectionLength = 0
                            End Sub)
            Else
                If McColorText.IsStyleActive(McColorText.GetStateAt(raw, TextColorInput.CaretIndex), code) Then
                    Dim state = McColorText.GetStateAt(raw, TextColorInput.CaretIndex)
                    ApplyChange(Sub() InsertAtCaret("§r" & McColorText.ResumeCodes(state, code)))
                Else
                    ApplyChange(Sub() InsertAtCaret("§" & code))
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "切换样式失败")
        End Try
    End Sub

    ''' <summary>
    ''' 只去掉颜色码，保留样式码（粗体、斜体等）。
    ''' <para/>给选中文字上色时用它：以前走的是 StripColorCodes，会把样式一并剥掉，
    ''' 「给一段粗体换个颜色」就变成了「连粗体也没了」。
    ''' </summary>
    Private Shared Function StripOnlyColors(s As String) As String
        If String.IsNullOrEmpty(s) Then Return ""
        Dim sb As New Text.StringBuilder()
        Dim i As Integer = 0
        While i < s.Length
            If s(i) = "§"c AndAlso i + 1 < s.Length Then
                Dim c As Char = Char.ToLowerInvariant(s(i + 1))
                If c = "x"c Then
                    '§x 渐变：后面跟 6 组「§ + 十六进制」，整段跳过
                    Dim skip As Integer = 2
                    Dim j As Integer = i + 2
                    Dim pairs As Integer = 0
                    While pairs < 6 AndAlso j + 1 < s.Length AndAlso s(j) = "§"c
                        skip += 2
                        j += 2
                        pairs += 1
                    End While
                    i += skip
                    Continue While
                End If
                If IsColorCodeChar(c) Then
                    i += 2
                    Continue While
                End If
                '样式码原样留下
                sb.Append(s(i)).Append(s(i + 1))
                i += 2
                Continue While
            End If
            sb.Append(s(i))
            i += 1
        End While
        Return sb.ToString()
    End Function

    ''' <summary>应用颜色：作用于选中文字（只换颜色、保留样式并恢复后续状态），否则插入到光标处。</summary>
    Private Sub ApplyColorToTarget(color As Color)
        Try
            Dim raw = TextColorInput.Text
            If TextColorInput.SelectionLength > 0 Then
                Dim s = TextColorInput.SelectionStart, l = TextColorInput.SelectionLength
                Dim state = McColorText.GetStateAt(raw, s)
                Dim sel = raw.Substring(s, l)
                Dim sb As New Text.StringBuilder()
                sb.Append(McColorText.ColorCodeFor(color)).Append(StripOnlyColors(sel))
                If s + l < raw.Length Then sb.Append(McColorText.ResumeCodes(state))
                ApplyChange(Sub()
                                TextColorInput.SelectedText = sb.ToString()
                                TextColorInput.SelectionLength = 0
                            End Sub)
            Else
                InsertColorCode(McColorText.ColorCodeFor(color))
            End If
        Catch ex As Exception
            Logger.Warn(ex, "应用颜色失败")
        End Try
    End Sub

    ''' <summary>应用渐变（presetName 为空时使用当前起止色），作用于选中文字或全文。</summary>
    Private Sub ApplyGradientToTarget(presetName As String)
        Try
            Dim raw = TextColorInput.Text
            If raw = "" Then
                Hint("请先输入文字", HintType.Blue)
                Return
            End If
            If TextColorInput.SelectionLength > 0 Then
                Dim s = TextColorInput.SelectionStart, l = TextColorInput.SelectionLength
                Dim state = McColorText.GetStateAt(raw, s)
                Dim src = raw.Substring(s, l)
                Dim grad = If(presetName Is Nothing,
                    McColorText.ApplyGradient(src, _GradStart, _GradEnd),
                    McColorText.PresetGradient(presetName, src))
                Dim sb As New Text.StringBuilder(grad)
                If s + l < raw.Length Then sb.Append(McColorText.ResumeCodes(state))
                ApplyChange(Sub()
                                TextColorInput.SelectedText = sb.ToString()
                                TextColorInput.SelectionLength = 0
                            End Sub)
            Else
                ApplyChange(Sub()
                                TextColorInput.Text = If(presetName Is Nothing,
                                    McColorText.ApplyGradient(raw, _GradStart, _GradEnd),
                                    McColorText.PresetGradient(presetName, raw))
                                TextColorInput.CaretIndex = TextColorInput.Text.Length
                            End Sub)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "应用渐变失败")
        End Try
    End Sub

    Private Sub BtnStyleBold_Click(sender As Object, e As RoutedEventArgs) Handles BtnStyleBold.Click
        ToggleStyle("l"c)
    End Sub

    Private Sub BtnStyleItalic_Click(sender As Object, e As RoutedEventArgs) Handles BtnStyleItalic.Click
        ToggleStyle("o"c)
    End Sub

    Private Sub BtnStyleUnderline_Click(sender As Object, e As RoutedEventArgs) Handles BtnStyleUnderline.Click
        ToggleStyle("n"c)
    End Sub

    Private Sub BtnStyleStrike_Click(sender As Object, e As RoutedEventArgs) Handles BtnStyleStrike.Click
        ToggleStyle("m"c)
    End Sub

    Private Sub BtnStyleObf_Click(sender As Object, e As RoutedEventArgs) Handles BtnStyleObf.Click
        ToggleStyle("k"c)
    End Sub

    ' ==================== 颜色 ====================

    Private Sub InitClassicColors()
        If _Swatches.Count > 0 Then Return
        For Each Info In McColorText.ClassicColors
            Dim Btn As New Button With {
                .Style = CType(Resources("SwatchBtn"), Style),
                .Background = New SolidColorBrush(Info.Color),
                .Tag = Info,
                .Margin = New Thickness(0, 0, 6, 6),
                .ToolTip = $"{Info.Name}（§{Info.Code}）"}
            AddHandler Btn.Click,
                Sub(s, e) ApplyColorToTarget(CType(CType(s, Button).Tag, McColorText.McColorInfo).Color)
            PanClassicColors.Children.Add(Btn)
            _Swatches.Add(Btn)
        Next
    End Sub

    ''' <summary>根据光标处状态刷新样式按钮激活态、颜色选中态与名称。</summary>
    Private Sub UpdateCaretState()
        If PanClassicColors Is Nothing OrElse LabColorName Is Nothing Then Return
        Dim state = McColorText.GetStateAt(TextColorInput.Text, TextColorInput.SelectionStart)
        SetToggle(BtnStyleBold, state.Bold)
        SetToggle(BtnStyleItalic, state.Italic)
        SetToggle(BtnStyleUnderline, state.Underline)
        SetToggle(BtnStyleStrike, state.Strike)
        SetToggle(BtnStyleObf, state.Obf)
        Dim matched As McColorText.McColorInfo = Nothing
        For Each Info In McColorText.ClassicColors
            If Info.Color.Equals(state.Color) Then
                matched = Info
                Exit For
            End If
        Next
        For Each Btn In _Swatches
            Dim Info = CType(Btn.Tag, McColorText.McColorInfo)
            If Info Is matched Then
                Btn.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "ColorBrush3")
                Btn.BorderThickness = New Thickness(2)
                Dim lum = (0.299 * Info.Color.R + 0.587 * Info.Color.G + 0.114 * Info.Color.B) / 255.0
                Btn.Content = New TextBlock With {
                    .Text = "✓", .FontSize = 11, .FontWeight = FontWeights.Bold,
                    .Foreground = If(lum > 0.6, System.Windows.Media.Brushes.Black, System.Windows.Media.Brushes.White)}
            Else
                Btn.ClearValue(System.Windows.Controls.Control.BorderBrushProperty)
                Btn.BorderThickness = New Thickness(1)
                Btn.Content = Nothing
            End If
        Next
        LabColorName.Text = If(matched IsNot Nothing,
            $"当前：{matched.Name}（§{matched.Code}）",
            $"当前：#{state.Color.R:X2}{state.Color.G:X2}{state.Color.B:X2}")
    End Sub

    ''' <summary>切换样式类按钮的激活视觉（激活 = 浅绿底 + 主色描边）。</summary>
    Private Sub SetToggle(btn As Button, active As Boolean)
        If active Then
            btn.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "BrushAccentSoft")
            btn.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "ColorBrush3")
            btn.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ColorBrush1")
        Else
            btn.ClearValue(System.Windows.Controls.Control.BackgroundProperty)
            btn.ClearValue(System.Windows.Controls.Control.BorderBrushProperty)
            btn.ClearValue(System.Windows.Controls.Control.ForegroundProperty)
        End If
    End Sub

    Private Sub BtnPickColor_Click(sender As Object, e As RoutedEventArgs) Handles BtnPickColor.Click
        Dim c = PickColorDialog()
        If c.HasValue Then ApplyColorToTarget(c.Value)
    End Sub

    Private Sub TextHexInput_KeyDown(sender As Object, e As KeyEventArgs) Handles TextHexInput.KeyDown
        If e.Key = Key.Enter Then
            e.Handled = True
            ApplyHexInput()
        End If
    End Sub

    Private Sub ApplyHexInput()
        Dim c As Color
        If McColorText.TryParseHex(TextHexInput.Text, c) Then
            ApplyColorToTarget(c)
        ElseIf TextHexInput.Text.Trim() <> "" Then
            Hint("HEX 格式不正确，应为 #RRGGBB（如 #54A13D）", HintType.Red)
        End If
    End Sub

    Private Function PickColorDialog() As Nullable(Of Color)
        Try
            Using Dlg As New System.Windows.Forms.ColorDialog()
                Dlg.FullOpen = True
                If Dlg.ShowDialog() = System.Windows.Forms.DialogResult.OK Then
                    Return Color.FromRgb(Dlg.Color.R, Dlg.Color.G, Dlg.Color.B)
                End If
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "打开取色器失败")
        End Try
        Return Nothing
    End Function

    ' ==================== 渐变 ====================

    Private Sub InitGradient()
        _BrushDuo = New LinearGradientBrush With {.StartPoint = New Point(0, 0), .EndPoint = New Point(1, 0)}
        _BrushDuo.GradientStops.Add(New GradientStop(_GradStart, 0))
        _BrushDuo.GradientStops.Add(New GradientStop(_GradEnd, 1))
        _BrushRainbow = New LinearGradientBrush With {.StartPoint = New Point(0, 0), .EndPoint = New Point(1, 0)}
        For Each P In {("#FF5C5C", 0.0), ("#FFE95C", 0.25), ("#6FDF6F", 0.5), ("#5CB8FF", 0.75), ("#B07CFF", 1.0)}
            Dim C As Color
            If McColorText.TryParseHex(P.Item1, C) Then _BrushRainbow.GradientStops.Add(New GradientStop(C, P.Item2))
        Next
        UpdateGradBar()
    End Sub

    Private Sub UpdateGradBar()
        If BdGradBar Is Nothing Then Return
        BdGradBar.Background = If(_RainbowBar, CType(_BrushRainbow, Brush), CType(_BrushDuo, Brush))
        If Not _RainbowBar Then
            _BrushDuo.GradientStops(0).Color = _GradStart
            _BrushDuo.GradientStops(1).Color = _GradEnd
        End If
    End Sub

    Private Sub UpdateGradSwatches()
        BtnGradStart.Background = New SolidColorBrush(_GradStart)
        BtnGradEnd.Background = New SolidColorBrush(_GradEnd)
    End Sub

    Private Sub ClearPresetChips()
        SetToggle(BtnPresetRainbow, False)
        SetToggle(BtnPresetIce, False)
        SetToggle(BtnPresetLava, False)
        SetToggle(BtnPresetPurple, False)
        SetToggle(BtnPresetGold, False)
    End Sub

    Private Sub SetPreset(name As String)
        Select Case name
            Case "彩虹"
                _RainbowBar = True
            Case "冰蓝"
                _RainbowBar = False : _GradStart = Color.FromRgb(120, 255, 255) : _GradEnd = Color.FromRgb(40, 90, 255)
            Case "熔岩"
                _RainbowBar = False : _GradStart = Color.FromRgb(255, 210, 60) : _GradEnd = Color.FromRgb(255, 40, 0)
            Case "紫色梦幻"
                _RainbowBar = False : _GradStart = Color.FromRgb(200, 90, 255) : _GradEnd = Color.FromRgb(70, 130, 255)
            Case "金色"
                _RainbowBar = False : _GradStart = Color.FromRgb(255, 240, 150) : _GradEnd = Color.FromRgb(255, 160, 20)
        End Select
        ClearPresetChips()
        SetToggle(If(name = "彩虹", BtnPresetRainbow,
                 If(name = "冰蓝", BtnPresetIce,
                 If(name = "熔岩", BtnPresetLava,
                 If(name = "紫色梦幻", BtnPresetPurple, BtnPresetGold)))), True)
        UpdateGradBar()
        UpdateGradSwatches()
        ApplyGradientToTarget(name)
    End Sub

    Private Sub BtnGradStart_Click(sender As Object, e As RoutedEventArgs) Handles BtnGradStart.Click
        Dim c = PickColorDialog()
        If c.HasValue Then
            _GradStart = c.Value
            _RainbowBar = False
            ClearPresetChips()
            UpdateGradBar()
            UpdateGradSwatches()
        End If
    End Sub

    Private Sub BtnGradEnd_Click(sender As Object, e As RoutedEventArgs) Handles BtnGradEnd.Click
        Dim c = PickColorDialog()
        If c.HasValue Then
            _GradEnd = c.Value
            _RainbowBar = False
            ClearPresetChips()
            UpdateGradBar()
            UpdateGradSwatches()
        End If
    End Sub

    Private Sub BtnApplyGrad_Click(sender As Object, e As RoutedEventArgs) Handles BtnApplyGrad.Click
        ApplyGradientToTarget(Nothing)
    End Sub

    Private Sub BtnPresetRainbow_Click(sender As Object, e As RoutedEventArgs) Handles BtnPresetRainbow.Click
        SetPreset("彩虹")
    End Sub

    Private Sub BtnPresetIce_Click(sender As Object, e As RoutedEventArgs) Handles BtnPresetIce.Click
        SetPreset("冰蓝")
    End Sub

    Private Sub BtnPresetLava_Click(sender As Object, e As RoutedEventArgs) Handles BtnPresetLava.Click
        SetPreset("熔岩")
    End Sub

    Private Sub BtnPresetPurple_Click(sender As Object, e As RoutedEventArgs) Handles BtnPresetPurple.Click
        SetPreset("紫色梦幻")
    End Sub

    Private Sub BtnPresetGold_Click(sender As Object, e As RoutedEventArgs) Handles BtnPresetGold.Click
        SetPreset("金色")
    End Sub

    ' ==================== 输入卡底部操作 ====================

    Private Sub BtnColorClear_Click(sender As Object, e As RoutedEventArgs) Handles BtnColorClear.Click
        ApplyChange(Sub()
                        TextColorInput.Text = ""
                        TextColorInput.CaretIndex = 0
                    End Sub)
    End Sub

    Private Sub BtnColorReset_Click(sender As Object, e As RoutedEventArgs) Handles BtnColorReset.Click
        ApplyChange(Sub()
                        Dim pos = TextColorInput.CaretIndex
                        TextColorInput.Text = McColorText.StripColorCodes(TextColorInput.Text)
                        TextColorInput.CaretIndex = Math.Min(pos, TextColorInput.Text.Length)
                    End Sub)
    End Sub

    Private Sub BtnInsertExample_Click(sender As Object, e As RoutedEventArgs) Handles BtnInsertExample.Click
        Dim demo = "§a欢迎来到 §6§l缘启服务器§r" & vbCrLf &
                   "§f本周六 §b§l建筑比赛§r§f 即将开始！§r" & vbCrLf &
                   "§x§F§F§D§2§7§8渐§x§F§F§A§8§5§A变§x§F§F§5§3§1§F文§x§F§F§2§8§0§0字 §d§o稀有限定"
        ApplyChange(Sub()
                        TextColorInput.Text = demo
                        TextColorInput.CaretIndex = demo.Length
                    End Sub)
    End Sub

    ' ==================== 场景与输出 ====================

    Private Sub SceneChanged(sender As Object, e As RoutedEventArgs) Handles RSceneChat.Checked, RSceneMotd.Checked, RSceneTitle.Checked
        If PanSceneChat Is Nothing Then Return
        Dim NewIdx As Integer = ActiveSceneIndex()
        Dim Target As FrameworkElement = SceneByIndex(NewIdx)
        If Target Is Nothing Then Return
        If Not IsLoaded OrElse _SceneShown Is Nothing Then
            ' 页面初始化阶段：只对齐可见性，等 Loaded 后统一建内容
            SyncSceneVisibility()
            _SceneIndex = NewIdx
            _SceneShown = Target
            Return
        End If
        If Target Is _SceneShown Then
            SyncSceneVisibility()
            Return
        End If
        MoveSegSlider(PanSceneRail, PanSceneSlider, SceneRadioByIndex(NewIdx), True, "Color Scene Slider")
        Dim Raw = If(TextColorInput.Text, "")
        If AniControlEnabled <> 0 Then
            AniStop("Color Scene Slide")
            CleanupSceneSlide()
            _SceneIndex = NewIdx
            _SceneShown = Target
            SyncSceneVisibility()
            Target.Opacity = 1
            ResetTranslateX(Target)
            UpdatePreview(Raw)
            Return
        End If
        SlideSceneTo(NewIdx, Target, Raw)
    End Sub

    Private Function ActiveSceneIndex() As Integer
        If RSceneMotd IsNot Nothing AndAlso RSceneMotd.IsChecked = True Then Return 1
        If RSceneTitle IsNot Nothing AndAlso RSceneTitle.IsChecked = True Then Return 2
        Return 0
    End Function

    Private Function SceneByIndex(Index As Integer) As FrameworkElement
        Select Case Index
            Case 1 : Return PanSceneMotd
            Case 2 : Return PanSceneTitle
            Case Else : Return PanSceneChat
        End Select
    End Function

    Private Function SceneRadioByIndex(Index As Integer) As RadioButton
        Select Case Index
            Case 1 : Return RSceneMotd
            Case 2 : Return RSceneTitle
            Case Else : Return RSceneChat
        End Select
    End Function

    Private Function FormatRadioByIndex(Index As Integer) As RadioButton
        Select Case Index
            Case 1 : Return RFmtAmp
            Case 2 : Return RFmtJson
            Case 3 : Return RFmtMini
            Case Else : Return RFmtSection
        End Select
    End Function

    ' ==================== 分段按钮选中滑块 ====================

    Private Sub MoveAllSegSliders(Animate As Boolean)
        MoveSegSlider(PanSceneRail, PanSceneSlider, SceneRadioByIndex(_SceneIndex), Animate, "Color Scene Slider")
        MoveSegSlider(PanFormatRail, PanFormatSlider, FormatRadioByIndex(_FormatIndex), Animate, "Color Format Slider")
    End Sub

    ''' <summary>和矿石分布页一样：选中项的白色底块在按钮之间左右滑动，并随手把宽度过渡到目标按钮宽度。</summary>
    Private Sub MoveSegSlider(Rail As Grid, Slider As Border, Btn As RadioButton, Animate As Boolean, Group As String)
        Try
            If Rail Is Nothing OrElse Slider Is Nothing OrElse Btn Is Nothing OrElse Btn.ActualWidth < 1 Then Return
            Dim TargetX As Double
            Try
                TargetX = Btn.TransformToAncestor(Rail).Transform(New Point(0, 0)).X
            Catch
                Return
            End Try
            Dim T As TranslateTransform = EnsureTranslateX(Slider)
            If Not Animate OrElse AniControlEnabled <> 0 Then
                AniStop(Group)
                T.X = TargetX
                Slider.Width = Btn.ActualWidth
                Return
            End If
            AniStop(Group)
            Dim CurW As Double = If(Double.IsNaN(Slider.Width), Btn.ActualWidth, Slider.Width)
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
            AniStart({
                AaTranslateX(Slider, TargetX - T.X, 220, 0, Ease),
                AaWidth(Slider, Btn.ActualWidth - CurW, 220, 0, Ease)
            }, Group)
        Catch ex As Exception
            Logger.Warn(ex, "彩色文字分段滑块过渡失败")
        End Try
    End Sub

    Private Function ActiveSceneElement() As FrameworkElement
        Return SceneByIndex(ActiveSceneIndex())
    End Function

    Private Sub InitSceneState()
        If PanSceneChat Is Nothing Then Return
        Try
            AniStop("Color Scene Slide")
            CleanupSceneSlide()
            _SceneIndex = ActiveSceneIndex()
            _SceneShown = ActiveSceneElement()
            SyncSceneVisibility()
            If _SceneShown IsNot Nothing Then
                _SceneShown.Opacity = 1
                ResetTranslateX(_SceneShown)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "初始化彩色文字预览场景失败")
        End Try
    End Sub

    Private Sub SyncSceneVisibility()
        If PanSceneChat Is Nothing Then Return
        Dim Cur As Integer = ActiveSceneIndex()
        PanSceneChat.Visibility = If(Cur = 0, Visibility.Visible, Visibility.Collapsed)
        PanSceneMotd.Visibility = If(Cur = 1, Visibility.Visible, Visibility.Collapsed)
        PanSceneTitle.Visibility = If(Cur = 2, Visibility.Visible, Visibility.Collapsed)
    End Sub

    ''' <summary>
    ''' 切换预览类型（聊天 / MotD / 标题）：和矿石分布页一样把旧场景冻结成快照向左或向右滑出，
    ''' 新场景从另一侧滑入。往前切换（聊天 → MotD → 标题）整块向左翻，往回切向右翻。
    ''' </summary>
    Private Sub SlideSceneTo(NewIdx As Integer, Target As FrameworkElement, Raw As String)
        Dim Old As FrameworkElement = _SceneShown
        Dim Dir As Integer = If(NewIdx >= _SceneIndex, 1, -1)
        Try
            ' 连点打断上一轮：先收掉残留快照、底色淡入与位移，再以当前完整场景作为新的起点
            AniStop("Color Scene Slide")
            AniStop("Color Preview Option")
            AniStop("Color Shadow Toggle")
            AniStop("Color Bg Toggle")
            CleanupPreviewCrossfade()
            FinishShadowToggleImmediate()
            If Old IsNot Nothing Then Old.Opacity = 1
            CleanupSceneSlide()
            Dim W As Double = Math.Max(120, If(PanSceneClip IsNot Nothing AndAlso PanSceneClip.ActualWidth > 1, PanSceneClip.ActualWidth, 420))
            Dim Snap As FrameworkElement = FreezeSceneSnapshot(Old, PanSceneSnapLayer)
            If Snap Is Nothing Then
                _SceneIndex = NewIdx
                _SceneShown = Target
                SyncSceneVisibility()
                Target.Opacity = 1
                ResetTranslateX(Target)
                UpdatePreview(Raw)
                Return
            End If
            ' 先把旧场景的快照挂到最上层，再隐藏旧场景、让新场景从另一侧就位
            _SceneSnap = Snap
            _SceneMover = Target
            _SceneIndex = NewIdx
            _SceneShown = Target
            PanSceneChat.Visibility = If(Target Is PanSceneChat, Visibility.Visible, Visibility.Collapsed)
            PanSceneMotd.Visibility = If(Target Is PanSceneMotd, Visibility.Visible, Visibility.Collapsed)
            PanSceneTitle.Visibility = If(Target Is PanSceneTitle, Visibility.Visible, Visibility.Collapsed)
            Dim EnterFrom As Double = Dir * W
            EnsureTranslateX(Target).X = EnterFrom
            Target.Opacity = 0.88
            ' 新场景还在裁切区外时就把内容建好，开始滑动后不再临时解析造成掉帧
            UpdatePreview(Raw)
            _SceneSlideActive = True
            _SceneSlideDeadline = GetTimeMs() + CLng((SceneSlideTime + 260) / Math.Max(0.1, AniSpeed))
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
            AniStart({
                AaTranslateX(Snap, -EnterFrom, SceneSlideTime, 0, Ease),
                AaTranslateX(Target, -EnterFrom, SceneSlideTime, 0, Ease),
                AaOpacity(Target, 0.12, SceneSlideTime, 0, Ease),
                AaCode(Sub() CleanupSceneSlide(), 0, True)
            }, "Color Scene Slide", True)
            If Not SceneGuardTimer.IsEnabled Then SceneGuardTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "彩色文字预览场景左右滑动失败")
            AniStop("Color Scene Slide")
            CleanupSceneSlide()
            _SceneIndex = NewIdx
            _SceneShown = Target
            SyncSceneVisibility()
            Target.Opacity = 1
            ResetTranslateX(Target)
            UpdatePreview(Raw)
        End Try
    End Sub

    Private Sub CleanupSceneSlide()
        Try
            If _SceneSnap IsNot Nothing AndAlso PanSceneSnapLayer IsNot Nothing Then
                PanSceneSnapLayer.Children.Remove(_SceneSnap)
            End If
            _SceneSnap = Nothing
            If _SceneMover IsNot Nothing Then
                _SceneMover.Opacity = 1
                ResetTranslateX(_SceneMover)
            End If
            _SceneMover = Nothing
            _SceneSlideActive = False
            SceneGuardTimer.Stop()
        Catch ex As Exception
            Logger.Warn(ex, "清理彩色文字预览翻页残留失败")
        End Try
    End Sub

    ''' <summary>翻页兜底：动画组被外部打断时，超时强制撤掉快照并复位位移。</summary>
    Private Sub SceneGuardTick()
        Try
            If Not _SceneSlideActive Then
                SceneGuardTimer.Stop()
                Return
            End If
            If GetTimeMs() >= _SceneSlideDeadline Then
                AniStop("Color Scene Slide")
                CleanupSceneSlide()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "彩色文字预览翻页兜底失败")
            SceneGuardTimer.Stop()
        End Try
    End Sub

    ''' <summary>把当前场景按实际 DPI 抓成快照；关闭缓存再抓，保证滑出的旧内容与新内容同样清晰。</summary>
    Private Function FreezeSceneSnapshot(Source As FrameworkElement, Host As Panel) As FrameworkElement
        Try
            If Source Is Nothing OrElse Host Is Nothing Then Return Nothing
            Dim W As Double = Source.ActualWidth
            Dim H As Double = Source.ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
            Dim Dpi As DpiScale
            Try
                Dpi = VisualTreeHelper.GetDpi(Source)
            Catch
                Dpi = New DpiScale(1, 1)
            End Try
            Dim ScaleX As Double = If(Dpi.DpiScaleX > 0.1, Dpi.DpiScaleX, 1)
            Dim ScaleY As Double = If(Dpi.DpiScaleY > 0.1, Dpi.DpiScaleY, 1)
            Dim Bmp As New RenderTargetBitmap(CInt(Math.Ceiling(W * ScaleX)), CInt(Math.Ceiling(H * ScaleY)),
                                              96 * ScaleX, 96 * ScaleY, PixelFormats.Pbgra32)
            Dim OldCache = Source.CacheMode
            Try
                Source.CacheMode = Nothing
                Source.InvalidateVisual()
                Source.UpdateLayout()
                Bmp.Render(Source)
            Finally
                Source.CacheMode = OldCache
            End Try
            Bmp.Freeze()
            Dim Snap As New Border With {
                .Width = W, .Height = H,
                .HorizontalAlignment = HorizontalAlignment.Left,
                .VerticalAlignment = VerticalAlignment.Top,
                .IsHitTestVisible = False,
                .RenderTransform = New TranslateTransform(0, 0),
                .Background = New ImageBrush(Bmp) With {
                    .Stretch = Stretch.UniformToFill,
                    .AlignmentX = AlignmentX.Left,
                    .AlignmentY = AlignmentY.Top}}
            Dim Pos As New Point(0, 0)
            Try
                Pos = Source.TransformToAncestor(Host).Transform(New Point(0, 0))
            Catch
                Pos = New Point(0, 0)
            End Try
            Canvas.SetLeft(Snap, Pos.X)
            Canvas.SetTop(Snap, Pos.Y)
            Panel.SetZIndex(Snap, 500)
            Host.Children.Add(Snap)
            Return Snap
        Catch ex As Exception
            Logger.Warn(ex, "创建彩色文字预览快照失败")
            Return Nothing
        End Try
    End Function

    Private Function EnsureTranslateX(E As FrameworkElement) As TranslateTransform
        Dim T = TryCast(E.RenderTransform, TranslateTransform)
        If T Is Nothing Then
            T = New TranslateTransform(0, 0)
            E.RenderTransform = T
        End If
        Return T
    End Function

    Private Sub ResetTranslateX(E As FrameworkElement)
        Dim T = TryCast(E.RenderTransform, TranslateTransform)
        If T IsNot Nothing Then T.X = 0
    End Sub

    Private Sub FormatChanged(sender As Object, e As RoutedEventArgs) Handles RFmtSection.Checked, RFmtAmp.Checked, RFmtJson.Checked, RFmtMini.Checked
        If TextColorOutput Is Nothing Then Return
        Dim NewFmt As McColorText.McOutputFormat
        Dim NewIdx As Integer
        If RFmtSection IsNot Nothing AndAlso RFmtSection.IsChecked = True Then
            NewFmt = McColorText.McOutputFormat.Section : NewIdx = 0
        ElseIf RFmtAmp IsNot Nothing AndAlso RFmtAmp.IsChecked = True Then
            NewFmt = McColorText.McOutputFormat.Amp : NewIdx = 1
        ElseIf RFmtJson IsNot Nothing AndAlso RFmtJson.IsChecked = True Then
            NewFmt = McColorText.McOutputFormat.Json : NewIdx = 2
        Else
            NewFmt = McColorText.McOutputFormat.MiniMessage : NewIdx = 3
        End If
        If NewFmt = _Format AndAlso NewIdx = _FormatIndex Then Return
        Dim OldIdx As Integer = _FormatIndex
        _Format = NewFmt
        _FormatIndex = NewIdx
        MoveSegSlider(PanFormatRail, PanFormatSlider, FormatRadioByIndex(NewIdx), True, "Color Format Slider")
        Dim Raw = If(TextColorInput.Text, "")
        Dim Dir As Integer = If(NewIdx >= OldIdx, 1, -1)
        If IsLoaded AndAlso AniControlEnabled = 0 AndAlso Not _Restoring Then
            AnimateFormatSwitch(Dir, Raw)
        Else
            UpdateOutput(Raw)
        End If
    End Sub

    ''' <summary>输出格式切换：新格式从切换方向轻滑入并淡入，避免文字框内容硬切。</summary>
    Private Sub AnimateFormatSwitch(Dir As Integer, raw As String)
        Try
            AniStop("Color Format Switch")
            ResetFormatOutputVisual()
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
            EnsureTranslateX(TextColorOutput).X = Dir * 14
            TextColorOutput.Opacity = 0.15
            If LabFormatNote IsNot Nothing Then
                EnsureTranslateX(LabFormatNote).X = Dir * 8
                LabFormatNote.Opacity = 0.15
            End If
            UpdateOutput(raw)
            Dim Anims As New List(Of AniData) From {
                AaTranslateX(TextColorOutput, -Dir * 14, 220, 0, Ease),
                AaOpacity(TextColorOutput, 0.85, 180, 0, Ease)
            }
            If LabFormatNote IsNot Nothing Then
                Anims.Add(AaTranslateX(LabFormatNote, -Dir * 8, 220, 0, Ease))
                Anims.Add(AaOpacity(LabFormatNote, 0.85, 180, 0, Ease))
            End If
            Anims.Add(AaCode(Sub() ResetFormatOutputVisual(), 0, True))
            AniStart(Anims.ToArray(), "Color Format Switch", True)
        Catch ex As Exception
            Logger.Warn(ex, "切换输出格式过渡失败")
            ResetFormatOutputVisual()
            UpdateOutput(raw)
        End Try
    End Sub

    Private Sub ResetFormatOutputVisual()
        Try
            If TextColorOutput IsNot Nothing Then
                TextColorOutput.Opacity = 1
                ResetTranslateX(TextColorOutput)
            End If
            If LabFormatNote IsNot Nothing Then
                LabFormatNote.Opacity = 1
                ResetTranslateX(LabFormatNote)
            End If
        Catch
        End Try
    End Sub

    ' ==================== 总刷新 ====================

    Private Sub RefreshAll()
        If TextColorOutput Is Nothing OrElse LabChatPreview Is Nothing Then Return
        Dim raw = If(TextColorInput.Text, "")
        UpdateStats(raw)
        UpdatePreview(raw)
        UpdateOutput(raw)
        UpdateCaretState()
    End Sub

    ''' <summary>把同一次输入激发的多次刷新合并到下一帧：连续输入或粘贴时只重建一次当前场景。</summary>
    Private Sub QueuePreviewRefresh()
        If _PreviewRefreshQueued Then Return
        _PreviewRefreshQueued = True
        Dispatcher.BeginInvoke(DispatcherPriority.Render, New Action(
            Sub()
                _PreviewRefreshQueued = False
                If Not IsLoaded Then Return
                Dim raw = If(TextColorInput.Text, "")
                UpdatePreview(raw)
                UpdateOutput(raw)
            End Sub))
    End Sub

    ' ==================== 预览选项 ====================

    Private Sub InitPreviewOptions()
        Try
            _PreviewShadow = Settings.Get(Of Boolean)("ToolsColorTextShadow")
            _PreviewLightBg = Settings.Get(Of Boolean)("ToolsColorTextLightSurface")
        Catch ex As Exception
            Logger.Warn(ex, "读取彩色文字预览选项失败")
        End Try
        ApplyPreviewPalette()
        UpdatePreviewOptionButtons()
    End Sub

    Private Sub UpdatePreviewOptionButtons()
        If BtnPreviewShadow Is Nothing OrElse BtnPreviewBg Is Nothing Then Return
        BtnPreviewShadow.Content = If(_PreviewShadow, "阴影：开", "阴影：关")
        SetToggle(BtnPreviewShadow, _PreviewShadow)
        BtnPreviewBg.Content = If(_PreviewLightBg, "底色：浅", "底色：深")
        SetToggle(BtnPreviewBg, _PreviewLightBg)
        If LabPreviewHint IsNot Nothing Then
            LabPreviewHint.Text = If(_PreviewLightBg,
                "浅色底检查文字在界面背景上的可读性；§k 混淆段将动态乱码滚动",
                "深色底模拟游戏内聊天；§k 混淆段将动态乱码滚动")
        End If
    End Sub

    Private Shared Function PreviewBrush(hex As String) As SolidColorBrush
        Dim B As New SolidColorBrush(CType(ColorConverter.ConvertFromString(hex), Color))
        B.Freeze()
        Return B
    End Function

    Private Shared Function PreviewGradient(top As Color, bottom As Color) As LinearGradientBrush
        Dim B As New LinearGradientBrush(top, bottom, 90)
        B.Freeze()
        Return B
    End Function

    ''' <summary>按深色游戏底 / 浅色界面底切换三个场景的底色与占位文字对比度。</summary>
    Private Sub ApplyPreviewPalette()
        If PanChatBg Is Nothing Then Return
        If _PreviewLightBg Then
            PanChatBg.Background = PreviewBrush("#FFF6F7F9")
            PanChatBg.BorderBrush = PreviewBrush("#1F000000")
            PanMotdBg.Background = PreviewGradient(Color.FromRgb(255, 255, 255), Color.FromRgb(240, 245, 242))
            PanMotdBg.BorderBrush = PreviewBrush("#1F000000")
            LabChatEmpty.Foreground = PreviewBrush("#777A80")
            LabMotdEmpty.Foreground = PreviewBrush("#777A80")
            LabTitleEmpty.Foreground = PreviewBrush("#5B6B62")
            LabMotdStat.Foreground = PreviewBrush("#666F6B")
            PanTitleSky.Background = PreviewGradient(Color.FromRgb(239, 248, 255), Color.FromRgb(229, 243, 228))
            PanTitleHillFar.Fill = PreviewBrush("#FFD3E6C6")
            PanTitleHillNear.Fill = PreviewBrush("#FFB4D4A3")
            PanTitleSun.Background = PreviewBrush("#FFFFF0B8")
            PanTitleSun.Opacity = 1
            PanTitleGlow.Opacity = 0.55
            PanTitleClouds.Opacity = 0.72
            PanTitleStars.Opacity = 0
            PanTitleOverlay.Background = System.Windows.Media.Brushes.Transparent
            PanTitleBg.BorderBrush = PreviewBrush("#1F000000")
        Else
            PanChatBg.Background = PreviewBrush("#F0101013")
            PanChatBg.BorderBrush = PreviewBrush("#26FFFFFF")
            PanMotdBg.Background = PreviewGradient(Color.FromRgb(34, 38, 45), Color.FromRgb(21, 24, 29))
            PanMotdBg.BorderBrush = PreviewBrush("#2EFFFFFF")
            LabChatEmpty.Foreground = PreviewBrush("#88FFFFFF")
            LabMotdEmpty.Foreground = PreviewBrush("#77FFFFFF")
            LabTitleEmpty.Foreground = PreviewBrush("#88FFFFFF")
            LabMotdStat.Foreground = PreviewBrush("#A0A6B0")
            PanTitleSky.Background = PreviewGradient(Color.FromRgb(20, 34, 44), Color.FromRgb(13, 22, 24))
            PanTitleHillFar.Fill = PreviewBrush("#FF1E3027")
            PanTitleHillNear.Fill = PreviewBrush("#FF15231C")
            PanTitleSun.Background = PreviewBrush("#FFE8EEF6")
            PanTitleSun.Opacity = 0.72
            PanTitleGlow.Opacity = 0.15
            PanTitleClouds.Opacity = 0.08
            PanTitleStars.Opacity = 0.58
            PanTitleOverlay.Background = PreviewGradient(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(72, 0, 0, 0))
            PanTitleBg.BorderBrush = PreviewBrush("#26FFFFFF")
        End If
    End Sub

    Private Sub BtnPreviewShadow_Click(sender As Object, e As RoutedEventArgs) Handles BtnPreviewShadow.Click
        _PreviewShadow = Not _PreviewShadow
        Try : Settings.Set("ToolsColorTextShadow", _PreviewShadow) : Catch : End Try
        UpdatePreviewOptionButtons()
        AnimateShadowToggle()
    End Sub

    Private Function ActiveShadowElement() As TextBlock
        Select Case ActiveSceneIndex()
            Case 1 : Return LabMotdShadow
            Case 2 : Return LabTitleShadow
            Case Else : Return LabChatShadow
        End Select
    End Function

    ''' <summary>阴影开关：阴影层始终保留完整内容，这里只对透明度做渐变，不再瞬间显隐。</summary>
    Private Sub AnimateShadowToggle()
        Try
            Dim Sh As TextBlock = ActiveShadowElement()
            If Sh Is Nothing OrElse Sh.Visibility <> Visibility.Visible Then Return
            AniStop("Color Shadow Toggle")
            Dim From As Double = Sh.Opacity
            Dim Target As Double = If(_PreviewShadow, 1.0, 0.0)
            If Not IsLoaded OrElse AniControlEnabled <> 0 OrElse Math.Abs(From - Target) < 0.01 Then
                Sh.Opacity = Target
                Return
            End If
            AniStart(AaOpacity(Sh, Target - From, 220, 0, New AniEaseOutFluent(AniEasePower.Middle)), "Color Shadow Toggle", True)
        Catch ex As Exception
            Logger.Warn(ex, "彩色文字阴影切换过渡失败")
            Try : ActiveShadowElement().Opacity = If(_PreviewShadow, 1, 0) : Catch : End Try
        End Try
    End Sub

    Private Sub FinishShadowToggleImmediate()
        Try
            AniStop("Color Shadow Toggle")
            Dim Sh As TextBlock = ActiveShadowElement()
            If Sh IsNot Nothing Then Sh.Opacity = If(_PreviewShadow, 1, 0)
        Catch ex As Exception
            Logger.Warn(ex, "结束彩色文字阴影切换过渡失败")
        End Try
    End Sub

    Private Sub BtnPreviewBg_Click(sender As Object, e As RoutedEventArgs) Handles BtnPreviewBg.Click
        TogglePreviewBackground(If(TextColorInput.Text, ""))
    End Sub

    ''' <summary>深色底 / 浅色底切换：旧场景冻结成快照覆盖并淡出，下方直接换好新配色，形成完整的渐变过渡。</summary>
    Private Sub TogglePreviewBackground(raw As String)
        Try
            AniStop("Color Bg Toggle")
            CleanupPreviewCrossfade()
            Dim Snap As FrameworkElement = Nothing
            Dim CanAnimate As Boolean = IsLoaded AndAlso AniControlEnabled = 0 AndAlso Not _SceneSlideActive AndAlso _SceneShown IsNot Nothing
            If CanAnimate Then Snap = FreezeSceneSnapshot(_SceneShown, PanSceneSnapLayer)
            _PreviewLightBg = Not _PreviewLightBg
            Try : Settings.Set("ToolsColorTextLightSurface", _PreviewLightBg) : Catch : End Try
            ApplyPreviewPalette()
            UpdatePreviewOptionButtons()
            UpdatePreview(raw)
            If Snap IsNot Nothing Then
                _CrossfadeSnap = Snap
                Snap.Opacity = 1
                AniStart({
                    AaOpacity(Snap, -1, 240, 0, New AniEaseOutFluent(AniEasePower.Middle)),
                    AaCode(Sub() CleanupPreviewCrossfade(), 0, True)
                }, "Color Bg Toggle", True)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "彩色文字底色切换过渡失败")
            CleanupPreviewCrossfade()
        End Try
    End Sub

    Private Sub CleanupPreviewCrossfade()
        Try
            If _CrossfadeSnap IsNot Nothing AndAlso PanSceneSnapLayer IsNot Nothing Then
                PanSceneSnapLayer.Children.Remove(_CrossfadeSnap)
            End If
            _CrossfadeSnap = Nothing
        Catch ex As Exception
            Logger.Warn(ex, "清理彩色文字底色淡入快照失败")
        End Try
    End Sub

    Private Sub UpdateStats(raw As String)
        Dim visible = McColorText.CountVisibleChars(raw)
        Dim over = visible > 256
        LabStats.Text = $"实际字符 {visible} / 256 · 含格式码 {raw.Length}"
        LabStats.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, If(over, "BrushDanger", "BrushText3"))
        LabHeadCount.Text = $"实际字符 {visible} / 256"
        DotHeadCount.Fill = If(over, TryFindResource("BrushDanger"), TryFindResource("ColorBrush3"))
    End Sub

    ''' <summary>只重建当前可见的场景，隐藏场景等切换过去时再填充。</summary>
    Private Sub UpdatePreview(raw As String)
        If LabChatPreview Is Nothing Then Return
        _ObfGroups.Clear()
        Dim Active As FrameworkElement = ActiveSceneElement()
        If Active Is PanSceneChat Then
            FillScene(LabChatPreview, LabChatShadow, LabChatEmpty, raw, "输入文字开始生成…")
        ElseIf Active Is PanSceneMotd Then
            FillScene(LabMotdPreview, LabMotdShadow, LabMotdEmpty, raw, "服务器 MotD 预览")
        ElseIf Active Is PanSceneTitle Then
            FillScene(LabTitlePreview, LabTitleShadow, LabTitleEmpty, raw, "标题预览")
        End If
        _ObfTimer.IsEnabled = _ObfGroups.Count > 0
    End Sub

    ''' <summary>标题场景根据文字行数和长度自动选 48 / 36 / 24 三档像素字号，避免长标题挤爆预览框。</summary>
    Private Sub ApplyTitleFit(raw As String)
        Dim Plain = McColorText.StripColorCodes(If(raw, ""))
        Dim Lines = Plain.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(ChrW(10))
        Dim MaxUnits As Integer = 0
        For Each Line In Lines
            Dim Units As Integer = 0
            For Each Ch In Line
                Units += If(AscW(Ch) > 255, 2, 1)
            Next
            If Units > MaxUnits Then MaxUnits = Units
        Next
        Dim LineCount As Integer = Math.Max(1, Lines.Length)
        Dim Size As Double = 48, LineH As Double = 60, Shift As Double = 4
        If Plain.Length > 0 Then
            If LineCount <= 1 AndAlso MaxUnits <= 12 Then
                Size = 48 : LineH = 60 : Shift = 4
            ElseIf LineCount <= 2 AndAlso MaxUnits <= 22 Then
                Size = 36 : LineH = 48 : Shift = 3
            Else
                Size = 24 : LineH = 36 : Shift = 2
            End If
        End If
        LabTitlePreview.FontSize = Size : LabTitleShadow.FontSize = Size
        LabTitlePreview.LineHeight = LineH : LabTitleShadow.LineHeight = LineH
        Dim Tf = TryCast(LabTitleShadow.RenderTransform, TranslateTransform)
        If Tf IsNot Nothing Then
            Tf.X = Shift : Tf.Y = Shift
        End If
    End Sub

    ''' <summary>填充一个场景的主层与阴影层；阴影层始终保留完整内容，只通过透明度开关，方便做渐变切换。</summary>
    Private Sub FillScene(main As TextBlock, shadow As TextBlock, empty As TextBlock, raw As String, emptyText As String)
        If main Is LabTitlePreview Then ApplyTitleFit(raw)
        main.Inlines.Clear()
        shadow.Inlines.Clear()
        Dim MainPairs = McColorText.BuildRunPairs(raw, Nothing, False, _PreviewLightBg)
        Dim ShadowPairs = McColorText.BuildRunPairs(raw, Nothing, True, _PreviewLightBg)
        Dim HasText As Boolean = False
        For Each P In MainPairs
            main.Inlines.Add(P.Inline)
            If P.Seg.Text.Length > 0 Then HasText = True
        Next
        For Each P In ShadowPairs
            shadow.Inlines.Add(P.Inline)
        Next
        Dim PairCount As Integer = Math.Min(MainPairs.Count, ShadowPairs.Count)
        For i As Integer = 0 To PairCount - 1
            If MainPairs(i).Seg.Obfuscated Then
                _ObfGroups.Add({MainPairs(i).Inline, ShadowPairs(i).Inline})
            End If
        Next
        empty.Text = emptyText
        Dim ShowMain As Visibility = If(HasText, Visibility.Visible, Visibility.Collapsed)
        main.Visibility = ShowMain
        shadow.Visibility = If(HasText, Visibility.Visible, Visibility.Collapsed)
        shadow.Opacity = If(_PreviewShadow, 1, 0)
        empty.Visibility = If(HasText, Visibility.Collapsed, Visibility.Visible)
    End Sub

    Private Sub ObfTimer_Tick(sender As Object, e As EventArgs)
        For Each Group In _ObfGroups
            If Group.Length = 0 Then Continue For
            '主层与阴影层共用同一串随机字符，且保留换行与空格，乱码时行结构不会塌掉
            Dim Txt As String = McColorText.RandomObfText(Group(0).Text)
            For Each R In Group
                R.Text = Txt
            Next
        Next
    End Sub

    Private Sub UpdateOutput(raw As String)
        Dim outText = McColorText.Serialize(raw, _Format)
        TextColorOutput.Text = outText
        LabOutStat.Text = $"输出 {outText.Length} 字符"
        Select Case _Format
            Case McColorText.McOutputFormat.Section
                LabFormatNote.Text = "提示 · §x 彩色码需要 BungeeCord / Spigot 系服务端支持；原版 1.16+ 完整支持请改用 JSON 格式。"
            Case McColorText.McOutputFormat.Amp
                LabFormatNote.Text = "提示 · 常用于 Bukkit / Spigot 插件配置（motd、插件消息），由插件转换为 § 码。"
            Case McColorText.McOutputFormat.Json
                LabFormatNote.Text = "提示 · 适用于 /tellraw、/title 与原版 1.16+ 客户端，完整支持自定义颜色。"
            Case McColorText.McOutputFormat.MiniMessage
                LabFormatNote.Text = "提示 · 适用于 Paper / Adventure 生态的 MiniMessage 格式。"
        End Select
    End Sub

    Private Sub CopyOutput()
        If TextColorOutput.Text <> "" Then ClipboardSet(TextColorOutput.Text)
    End Sub

    Private Sub BtnColorCopy_Click(sender As Object, e As RoutedEventArgs) Handles BtnColorCopy.Click, BtnCopyHeader.Click
        CopyOutput()
    End Sub

    ' ==================== 快捷键 ====================

    Private Sub TextColorInput_PreviewKeyDown(sender As Object, e As KeyEventArgs) Handles TextColorInput.PreviewKeyDown
        If Keyboard.Modifiers = ModifierKeys.Control Then
            Select Case e.Key
                Case Key.B : ToggleStyle("l"c) : e.Handled = True
                Case Key.I : ToggleStyle("o"c) : e.Handled = True
                Case Key.U : ToggleStyle("n"c) : e.Handled = True
                Case Key.S : ToggleStyle("m"c) : e.Handled = True
                Case Key.D : ToggleStyle("k"c) : e.Handled = True
                Case Key.Enter : CopyOutput() : e.Handled = True
                Case Key.Z : Undo() : e.Handled = True
                Case Key.Y : Redo() : e.Handled = True
            End Select
        End If
    End Sub

End Class
