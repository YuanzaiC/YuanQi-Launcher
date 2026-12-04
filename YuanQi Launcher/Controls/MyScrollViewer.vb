Public Class MyScrollViewer
    Inherits ScrollViewer

    Public Property DeltaMult As Double = 1

    Private RealOffset As Double
    Private Sub MyScrollViewer_PreviewMouseWheel(sender As Object, e As MouseWheelEventArgs) Handles Me.PreviewMouseWheel
        If e.Delta = 0 OrElse ActualHeight = 0 OrElse ScrollableHeight = 0 Then Return
        Dim SourceType = e.Source.GetType
        If Content.TemplatedParent Is Nothing AndAlso (
                (GetType(ComboBox).IsAssignableFrom(SourceType) AndAlso CType(e.Source, ComboBox).IsDropDownOpen) OrElse
                (GetType(TextBox).IsAssignableFrom(SourceType) AndAlso CType(e.Source, TextBox).AcceptsReturn) OrElse
                GetType(ComboBoxItem).IsAssignableFrom(SourceType) OrElse
                (TypeOf e.Source Is Visual AndAlso
                    PresentationSource.FromVisual(e.Source)?.RootVisual?.GetType().FullName = "System.Windows.Controls.Primitives.PopupRoot")) Then
            '如果当前是在对有滚动条的下拉框或文本框执行，则不接管操作
            Return
        End If
        e.Handled = True
        PerformVerticalOffsetDelta(-e.Delta)
    End Sub
    Public Sub PerformVerticalOffsetDelta(Delta As Double)
        AniStart(
            AaDouble(
            Sub(AnimDelta As Double)
                '滚动结束位置必须落在整设备像素上：账户头像这类像素画用 NearestNeighbor 采样，
                '内容只要停在半个像素上，头像在滚动过程和停下之后都会看起来"轻轻抖一下"。
                RealOffset = SnapToDevicePixel((RealOffset + AnimDelta).Clamp(0, ExtentHeight - ActualHeight))
                ScrollToVerticalOffset(RealOffset)
            End Sub, Delta * DeltaMult, 300,, New AniEaseOutFluent(6)))
    End Sub

    ''' <summary>把滚动偏移对齐到整设备像素（150% 缩放时 1 DIP = 1.5 像素，所以要按 DPI 取整）。</summary>
    Private Function SnapToDevicePixel(Value As Double) As Double
        Try
            Dim Scale As Double = VisualTreeHelper.GetDpi(Me).DpiScaleY
            If Scale <= 0.01 Then Return Math.Round(Value)
            Return Math.Round(Value * Scale) / Scale
        Catch ex As Exception
            Return Math.Round(Value)
        End Try
    End Function
    Private Sub MyScrollViewer_ScrollChanged(sender As Object, e As ScrollChangedEventArgs) Handles Me.ScrollChanged
        RealOffset = VerticalOffset
        '拖滚动条 / 键盘 / 触摸这些不经过滚轮动画的路径也把停下位置吸附到整设备像素，
        '否则内容会长期停在半个像素上，像素画头像看起来一直是"歪的"。
        If Not _SnappingOffset Then SnapRestOffset()
        If FrmMain IsNot Nothing AndAlso (e.VerticalChange OrElse e.ViewportHeightChange) Then FrmMain.BtnExtraBack.ShowRefresh()
    End Sub

    ''' <summary>正在做吸附回写：避免 ScrollToVerticalOffset 再次触发 ScrollChanged 形成递归。</summary>
    Private _SnappingOffset As Boolean = False

    ''' <summary>把当前滚动位置吸附到整设备像素。</summary>
    Private Sub SnapRestOffset()
        Try
            If ScrollableHeight <= 0 Then Return
            Dim Current As Double = VerticalOffset
            Dim Snapped As Double = SnapToDevicePixel(Current)
            If Math.Abs(Snapped - Current) <= 0.01 Then Return
            _SnappingOffset = True
            ScrollToVerticalOffset(Snapped)
        Catch ex As Exception
        Finally
            _SnappingOffset = False
        End Try
    End Sub
    Private Sub MyScrollViewer_IsVisibleChanged(sender As Object, e As DependencyPropertyChangedEventArgs) Handles Me.IsVisibleChanged
        FrmMain.BtnExtraBack.ShowRefresh()
    End Sub

    Public ScrollBar As MyScrollBar
    Private Sub Load() Handles Me.Loaded
        ScrollBar = GetTemplateChild("PART_VerticalScrollBar")
    End Sub

    Private Sub MyScrollViewer_PreviewGotKeyboardFocus(sender As Object, e As KeyboardFocusChangedEventArgs) Handles Me.PreviewGotKeyboardFocus
        If e.NewFocus IsNot Nothing AndAlso TypeOf e.NewFocus Is MySlider Then e.Handled = True '#3854，阻止获得焦点时自动滚动
    End Sub
End Class
