Imports System.Windows.Media.Effects
Imports System.Windows.Threading

''' <summary>
''' 存档浮层里的一条（名字 / 信息 / 图标）。主页列表与浮层共用同一份数据。
''' </summary>
Public Class SaveDialogItem
    Public Name As String
    Public Info As String
    Public Logo As String
End Class

''' <summary>
''' 「查看全部」浮层。
''' 外框的起点就是触发按钮那块矩形，尺寸、位置、圆角一起插值到对话框，
''' 内容是固定最终尺寸、只靠圆角矩形裁切来显影——中途不会有文字重排。
''' 不是模态对话框：不 PushFrame、不阻塞后台线程，Esc / 点遮罩 / 点关闭都能收起。
''' </summary>
Public Class MySaveListDialog
    Inherits Grid

    Private ReadOnly Uuid As Integer = GetUuid()

    Private Const DialogWidth As Double = 460
    Private Const RowHeight As Double = 40
    Private Const MaxRows As Integer = 7
    Private Const HeaderHeight As Double = 54
    Private Const FooterHeight As Double = 44

    Private ReadOnly PanDim As New Border With {
        .Background = New SolidColorBrush(Color.FromArgb(&H40, 0, 0, 0)),
        .Opacity = 0
    }
    ''' <summary>绝对定位层：没有 Background，所以空白处的点击会穿到下面的遮罩上。</summary>
    Private ReadOnly PanStage As New Canvas With {.ClipToBounds = False}
    Private ReadOnly PanFrame As New Border
    Private ReadOnly PanClip As New Grid With {.ClipToBounds = True}
    Private ReadOnly PanBody As New Grid
    Private ReadOnly PanBodyScale As New ScaleTransform(1, 1)
    Private ReadOnly PanList As New StackPanel
    Private ReadOnly PanScroll As New MyScrollViewer
    Private ReadOnly FrameShadow As New DropShadowEffect
    ''' <summary>
    ''' 按钮上那四个字：外框长出来的一瞬间先由它「顶着」原来的位置，再慢慢化掉。
    ''' 有了它，点下去看到的是「这块按钮带着文字变成了页面」，而不是按钮一闪、页面才冒出来。
    ''' </summary>
    Private ReadOnly GhostLabel As New TextBlock

    Private ReadOnly _Rows As New List(Of FrameworkElement)
    Private _Anchor As FrameworkElement
    Private _Closing As Boolean
    Private _LayoutRetry As Integer
    Private _SrcX, _SrcY, _SrcW, _SrcH As Double
    Private _DstX, _DstY, _DstW, _DstH As Double

    ''' <summary>内容签名：名字 + 数量不变就复用上一次建好的行，不再重新构建、重新解码封面。</summary>
    Private _BuildSignature As String = ""
    ''' <summary>本次是新建还是复用：只有新建才播放「逐行浮起」，复用直接显示。</summary>
    Private _FreshBuild As Boolean = False
    ''' <summary>行点击与底栏回调：由主页每次传入，避免复用旧闭包。</summary>
    Private _OnPick As Action(Of String)
    Private _OnOpenFolder As Action
    ''' <summary>每次打开自增：用来区分「这是一次旧收尾」，避免把刚重新打开浮层拆掉。</summary>
    Private _Generation As Integer
    ''' <summary>标题「存档」：它的显影要等「查看全部」走到位之后才开始，两段字不重叠。</summary>
    Private _TitleText As TextBlock

    Public Sub New()
        SnapsToDevicePixels = True
        UseLayoutRounding = True

        '遮罩：点它关闭
        Children.Add(PanDim)
        AddHandler PanDim.MouseLeftButtonDown, Sub(sender As Object, e As MouseButtonEventArgs) CloseDialog()

        Children.Add(PanStage)

        FrameShadow.BlurRadius = 16
        FrameShadow.ShadowDepth = 4
        FrameShadow.Direction = 270
        FrameShadow.Color = Colors.Black
        FrameShadow.Opacity = 0
        FrameShadow.RenderingBias = RenderingBias.Performance

        PanFrame.Background = FrameFill
        PanFrame.BorderBrush = FindResource("BrushBorder")
        PanFrame.BorderThickness = New Thickness(1)
        PanFrame.CornerRadius = New CornerRadius(4)
        '第一次打开时先别让它按内容尺寸排一遍——否则挂上宿主的那一帧会闪出一个整页的白块
        PanFrame.Width = 1
        PanFrame.Height = 1
        PanFrame.Visibility = Visibility.Collapsed
        '阴影不能裁：圆角裁切全部交给 PanClip
        PanFrame.ClipToBounds = False
        PanFrame.Effect = FrameShadow
        PanFrame.HorizontalAlignment = HorizontalAlignment.Left
        PanFrame.VerticalAlignment = VerticalAlignment.Top
        PanStage.Children.Add(PanFrame)

        PanFrame.Child = PanClip
        PanClip.Children.Add(PanBody)
        PanBody.HorizontalAlignment = HorizontalAlignment.Left
        PanBody.VerticalAlignment = VerticalAlignment.Top
        PanBody.Background = FindResource("BrushSurface")
        PanBody.RenderTransform = PanBodyScale
        PanBody.RenderTransformOrigin = New Point(0.5, 0.5)
        PanBody.Opacity = 0

        '按钮上那四个字：它不原地消失，而是从按钮中间一路走到标题位置，字号 13→15，
        '最后和标题「存档」交叉淡化——看上去就是这四个字变成了页面的标题
        GhostLabel.Text = "查看全部"
        GhostLabel.FontSize = 13
        GhostLabel.Foreground = FindResource("BrushText1")
        GhostLabel.HorizontalAlignment = HorizontalAlignment.Center
        GhostLabel.VerticalAlignment = VerticalAlignment.Center
        GhostLabel.IsHitTestVisible = False
        GhostLabel.Opacity = 0
        PanClip.Children.Add(GhostLabel)
    End Sub

    ''' <summary>
    ''' 打开浮层：把自己挂进 FormMain 的浮层宿主，然后从按钮矩形长到对话框。
    ''' </summary>
    ''' <param name="Anchor">触发按钮：变形以它的矩形为起点。</param>
    ''' <param name="OwnerName">当前实例名，显示在标题旁边。</param>
    ''' <param name="Items">要列出的存档；超过 7 条时浮层内部滚动。</param>
    Public Sub Open(Anchor As FrameworkElement, OwnerName As String, Items As List(Of SaveDialogItem),
                    OnOpenFolder As Action, OnPick As Action(Of String))
        Try
            _Anchor = Anchor
            _OnOpenFolder = OnOpenFolder
            _OnPick = OnPick

            '同一个版本、同一批存档就复用上次建好的行：开合只是动画，不重新建界面、不重新解码封面
            Dim Signature As String = MakeSignature(OwnerName, Items)
            _FreshBuild = (_BuildSignature <> Signature)
            If _FreshBuild Then
                BuildContent(OwnerName, Items, OnOpenFolder, OnPick)
                _BuildSignature = Signature
            End If

            '复位上一次播放留下的状态
            _Closing = False
            _LayoutRetry = 0
            _MorphP = 0
            _Generation += 1

            FrmMain.ShowOverlay(Me)
            '等宿主完成一次布局再量坐标，否则 ActualWidth 还是 0
            Dispatcher.BeginInvoke(New Action(AddressOf StartOpen), DispatcherPriority.Loaded)
        Catch ex As Exception
            Logger.Error(ex, "显示存档浮层失败")
            FinishAndRemove()
        End Try
    End Sub

    ''' <summary>内容签名：实例名 + 条数 + 每条存档名。名字或数量变了才需要重建。</summary>
    Private Shared Function MakeSignature(OwnerName As String, Items As List(Of SaveDialogItem)) As String
        Dim Parts As New List(Of String)
        Parts.Add(OwnerName)
        If Items IsNot Nothing Then
            Parts.Add(Items.Count.ToString())
            For Each Item In Items
                Parts.Add(Item.Name)
            Next
        Else
            Parts.Add("0")
        End If
        Return String.Join(vbLf, Parts)
    End Function

#Region "内容"

    Private Sub BuildContent(OwnerName As String, Items As List(Of SaveDialogItem),
                             OnOpenFolder As Action, OnPick As Action(Of String))
        Dim Count As Integer = If(Items Is Nothing, 0, Items.Count)
        Dim ShowRows As Integer = Math.Max(1, Math.Min(Count, MaxRows))
        Dim BodyH As Double = HeaderHeight + 1 + 12 + ShowRows * RowHeight + FooterHeight

        PanBody.Width = DialogWidth - 2
        PanBody.Height = BodyH
        PanBody.RowDefinitions.Clear()
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(HeaderHeight, GridUnitType.Pixel)})
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Pixel)})
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(FooterHeight, GridUnitType.Pixel)})

        '标题行：存档 + 实例名 · 5 个 + 关闭
        Dim Header As New Grid With {.Margin = New Thickness(20, 0, 12, 0)}
        Dim TitleRow As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
        _TitleText = New TextBlock With {
            .Text = "存档",
            .FontSize = 15,
            .FontWeight = FontWeights.SemiBold,
            .Foreground = FindResource("BrushText1"),
            .VerticalAlignment = VerticalAlignment.Center,
            .Opacity = 0
        }
        TitleRow.Children.Add(_TitleText)
        TitleRow.Children.Add(New TextBlock With {
            .Text = If(String.IsNullOrWhiteSpace(OwnerName), Count & " 个", OwnerName & " · " & Count & " 个"),
            .FontSize = 11.5,
            .Foreground = FindResource("BrushText3"),
            .Margin = New Thickness(9, 2, 0, 0),
            .VerticalAlignment = VerticalAlignment.Center,
            .TextTrimming = TextTrimming.CharacterEllipsis
        })
        Header.Children.Add(TitleRow)
        Dim BtnClose As New Button With {
            .Style = FindResource("BtnGhost"),
            .Content = "✕",
            .Width = 28,
            .Height = 28,
            .Padding = New Thickness(0),
            .FontSize = 12.5,
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Center,
            .ToolTip = "关闭"
        }
        AddHandler BtnClose.Click, Sub() CloseDialog()
        Header.Children.Add(BtnClose)
        Grid.SetRow(Header, 0)
        PanBody.Children.Add(Header)

        Dim Divider As New Border With {
            .Background = FindResource("BrushBorder"),
            .Height = 1
        }
        Grid.SetRow(Divider, 1)
        PanBody.Children.Add(Divider)

        '列表：和主页卡片同一套 40 高 MyListItem
        PanList.Children.Clear()
        _Rows.Clear()
        If Count = 0 Then
            PanList.Children.Add(New TextBlock With {
                .Text = "该版本还没有存档",
                .FontSize = 12.5,
                .Foreground = FindResource("BrushText3"),
                .Margin = New Thickness(6, 10, 0, 0)
            })
        Else
            For Each Item In Items
                Dim SaveName As String = Item.Name
                Dim ShowName As String = McColorText.StripColorCodes(SaveName)
                If String.IsNullOrWhiteSpace(ShowName) Then ShowName = SaveName
                Dim Row As New MyListItem With {
                    .Title = ShowName,
                    .Info = Item.Info,
                    .Height = RowHeight,
                    .Margin = New Thickness(4, 0, 4, 0),
                    .Type = MyListItem.CheckType.Clickable,
                    .Logo = Item.Logo,
                    .LogoScale = 0.9,
                    .Opacity = 0
                }
                AddHandler Row.Click, Sub(sender As Object, e As MouseButtonEventArgs)
                                          '收起动画和页面跳转同时进行：先把收起动画开起来，再立刻跳页，
                                          '浮层挂在 FormMain 上，页面在它下面换，能看到面板缩回去
                                          CloseDialog()
                                          Dim Handler As Action(Of String) = _OnPick
                                          If Handler IsNot Nothing Then Handler(SaveName)
                                      End Sub
                PanList.Children.Add(Row)
                _Rows.Add(Row)
            Next
        End If

        PanScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        PanScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        PanScroll.DeltaMult = 0.7
        PanScroll.MaxHeight = MaxRows * RowHeight
        PanScroll.Content = PanList
        '左右都留出空隙：行的高亮块不要贴着面板边框
        Dim ListHost As New Grid With {.Margin = New Thickness(12, 6, 8, 6)}
        ListHost.Children.Add(PanScroll)
        Grid.SetRow(ListHost, 2)
        PanBody.Children.Add(ListHost)

        '底栏
        Dim Footer As New Grid With {.Margin = New Thickness(20, 0, 20, 0)}
        Dim BtnFolder As New Button With {
            .Style = FindResource("BtnGhost"),
            .Content = "打开存档文件夹 ›",
            .Height = 26,
            .Padding = New Thickness(8, 0, 8, 0),
            .FontSize = 11.5,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .VerticalAlignment = VerticalAlignment.Center
        }
        AddHandler BtnFolder.Click,
            Sub()
                CloseDialog()
                Dim Handler As Action = _OnOpenFolder
                If Handler IsNot Nothing Then Handler()
            End Sub
        Footer.Children.Add(BtnFolder)
        Footer.Children.Add(New TextBlock With {
            .Text = "点击存档查看详情",
            .FontSize = 11,
            .Foreground = FindResource("BrushText3"),
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Center
        })
        Grid.SetRow(Footer, 3)
        PanBody.Children.Add(Footer)
    End Sub

#End Region

#Region "变形动画"

    ''' <summary>打开 460ms；容器的「大位移 + 大改形」低于 300ms 看不清从按钮长出来，高于 600ms 会等得不耐烦。</summary>
    Private Const OpenTime As Integer = 460
    ''' <summary>收起 300ms（约打开时长的 0.65）：撤销动作只需要「缩回原处」的空间暗示。</summary>
    Private Const CloseTime As Integer = 300
    ''' <summary>收起延迟：让点击先落地，避免同一帧内开关看起来没动画。</summary>
    Private Const CloseDelay As Integer = 10
    ''' <summary>遮罩淡入 220ms，比外框早结束：先把环境压暗，视线自然追到还在变形的外框上。</summary>
    Private Const DimTime As Integer = 220

    ''' <summary>外框面色：白面，不再做按压变色（变色会闪，像硬切）。</summary>
    Private ReadOnly FrameFill As New SolidColorBrush(Color.FromRgb(&HFF, &HFF, &HFF))

    Private Sub StartOpen()
        Try
            '宿主还没完成布局时再等一帧：否则量到的 ActualWidth 是 0，浮层会缩成一个小点
            If Not IsLoaded OrElse ActualWidth <= 0 OrElse ActualHeight <= 0 Then
                If _LayoutRetry < 20 Then
                    _LayoutRetry += 1
                    Dispatcher.BeginInvoke(New Action(AddressOf StartOpen), DispatcherPriority.Loaded)
                    Return
                End If
            End If
            If _Closing Then Return
            Dim Src As Rect = GetAnchorRect()
            _SrcX = Src.X
            _SrcY = Src.Y
            _SrcW = Math.Max(1, Src.Width)
            _SrcH = Math.Max(1, Src.Height)
            _DstW = DialogWidth
            _DstH = PanBody.Height + 2
            _DstX = Math.Max(0, (ActualWidth - _DstW) / 2)
            _DstY = Math.Max(0, (ActualHeight - _DstH) / 2)

            GhostLabel.Opacity = 1
            GhostLabel.FontSize = 13
            GhostLabel.Margin = New Thickness(0)
            PanDim.Opacity = 0

            '量好起点再让外框现身：这一帧里它已经在按钮的位置上，不会闪
            PanFrame.Visibility = Visibility.Visible
            MorphStep(0)

            If AniControlEnabled <> 0 Then
                PanDim.Opacity = 1
                MorphStep(1)
                Return
            End If
            'Δp 由 ModAnimation 的每帧增量累加（lambda 收到的是增量，不是绝对进度）。
            '曲线用「缓入缓出」而不是缓出：缓出会在前 1/4 时间就走完 68%，那一段就是「按键瞬间变成页面」；
            '缓入缓出在前 1/4 只走 6%，按键变大是能一眼看清的。
            _MorphP = 0
            AniStart({
                AaOpacity(PanDim, 1, DimTime,, New AniEaseOutFluent(AniEasePower.Weak)),
                AaDouble(Sub(i As Object) OnMorphDelta(CDbl(i)), 1, OpenTime,, New AniEaseInoutFluent(AniEasePower.Middle)),
                AaCode(Sub() MorphStep(1),, True)
            }, "MySaveListDialog " & Uuid)
        Catch ex As Exception
            Logger.Error(ex, "展开存档浮层失败")
            FinishAndRemove()
        End Try
    End Sub

    ''' <summary>变形进度 p（0→1）。AaDouble 给的是每帧增量，必须累加后再 clamp。</summary>
    Private _MorphP As Double

    Private Sub OnMorphDelta(Delta As Double)
        _MorphP = Math.Max(0, Math.Min(1, _MorphP + Delta))
        MorphStep(_MorphP)
    End Sub

    ''' <summary>
    ''' 一条进度 p 驱动全部几何量（p 本身已由 AniEaseOutFluent(Strong) 缓动过）：
    ''' 尺寸线性走在 p 上，位置取 p^1.15 —— 尺寸领先约 60ms 到位，这是「从按钮长出来」和「整块平移」的分水岭；
    ''' 圆角 4→14 并按 sin(πp) 鼓 4px，峰值在半程；
    ''' 内容先亮后定：透明度 p 0.08→0.55，缩放 0.93→1 拖到 p 0.90；
    ''' 第 i 行在 p 0.38+0.045i 起浮起，间隔约 1.2 帧，看着是连续铺开而不是一条条打点。
    ''' 阴影 BlurRadius 固定 16（逐帧改模糊半径很贵），只动 Opacity。
    ''' </summary>
    Private Sub MorphStep(P As Double)
        Try
            P = Math.Max(0, Math.Min(1, P))

            '尺寸：线性走在 p 上
            Dim W As Double = _SrcW + (_DstW - _SrcW) * P
            Dim H As Double = _SrcH + (_DstH - _SrcH) * P
            '位置：比尺寸慢半拍
            Dim Pos As Double = Math.Pow(P, 1.15)
            Dim SrcCX As Double = _SrcX + _SrcW / 2
            Dim SrcCY As Double = _SrcY + _SrcH / 2
            Dim DstCX As Double = _DstX + _DstW / 2
            Dim DstCY As Double = _DstY + _DstH / 2
            Dim CX As Double = SrcCX + (DstCX - SrcCX) * Pos
            Dim CY As Double = SrcCY + (DstCY - SrcCY) * Pos

            '圆角：4→14，中途鼓一下
            SetFrame(CX - W / 2, CY - H / 2, W, H, 4 + 10 * Math.Pow(P, 0.82) + 4 * Math.Sin(Math.PI * P))

            '按钮：外框与按钮同尺寸的那一帧之后就不必再画了
            If _Anchor IsNot Nothing Then _Anchor.Opacity = If(P <= 0.01, 1, 0)
            PanFrame.Opacity = 1
            '按钮上那四个字：开头这 100ms 左右就化掉（p 0.06 对应约 115ms），别让它拖到面板长开之后
            GhostLabel.Opacity = 1 - SmoothStep(Fade(P, 0, 0.06))

            '阴影：只动不透明度
            FrameShadow.Opacity = 0.16 * SmoothStep(Fade(P, 0.18, 1))

            '内容：先亮后定
            PanBody.Opacity = SmoothStep(Fade(P, 0.08, 0.55))
            Dim Scale As Double = 0.93 + 0.07 * SmoothStep(Fade(P, 0.05, 0.9))
            PanBodyScale.ScaleX = Scale
            PanBodyScale.ScaleY = Scale
            If _TitleText IsNot Nothing Then _TitleText.Opacity = 1

            '行：逐条浮起（只有新建时播，复用时直接显示）
            If _FreshBuild Then
                For I As Integer = 0 To _Rows.Count - 1
                    Dim StartP As Double = 0.38 + 0.045 * I
                    _Rows(I).Opacity = SmoothStep(Fade(P, StartP, StartP + 0.24))
                Next
            Else
                For I As Integer = 0 To _Rows.Count - 1
                    _Rows(I).Opacity = 1
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "存档浮层变形出错")
        End Try
    End Sub

    ''' <summary>smoothstep：t²(3-2t)，两端导数为 0，用在内容/行的显影上不会有硬边。</summary>
    Private Shared Function SmoothStep(X As Double) As Double
        X = Math.Max(0, Math.Min(1, X))
        Return X * X * (3 - 2 * X)
    End Function

    Private Sub SetFrame(X As Double, Y As Double, W As Double, H As Double, R As Double)
        Canvas.SetLeft(PanFrame, X)
        Canvas.SetTop(PanFrame, Y)
        PanFrame.Width = Math.Max(1, W)
        PanFrame.Height = Math.Max(1, H)
        PanFrame.CornerRadius = New CornerRadius(Math.Max(0, R))
        '裁切矩形跟着外框走（外框有 1px 描边，内尺寸减 2）
        Dim CW As Double = Math.Max(0, W - 2)
        Dim CH As Double = Math.Max(0, H - 2)
        PanClip.Clip = New RectangleGeometry(New Rect(0, 0, CW, CH), Math.Max(0, R - 1), Math.Max(0, R - 1))
    End Sub

    Private Shared Function Fade(P As Double, StartP As Double, FinishP As Double) As Double
        If FinishP <= StartP Then Return If(P >= FinishP, 1, 0)
        Return Math.Max(0, Math.Min(1, (P - StartP) / (FinishP - StartP)))
    End Function

    ''' <summary>
    ''' 起点 = 按钮矩形。按钮在页面里、浮层是它的兄弟节点，两者没有祖孙关系，
    ''' 所以各自换算到 FrmMain 再相减（直接 ToAncestor(浮层) 会抛「指定的 Visual 不是此 Visual 的上级」）。
    ''' </summary>
    Private Function GetAnchorRect() As Rect
        Try
            If _Anchor IsNot Nothing AndAlso FrmMain IsNot Nothing Then
                Dim PtBtn As Point = _Anchor.TransformToAncestor(FrmMain).Transform(New Point(0, 0))
                Dim PtSelf As Point = Me.TransformToAncestor(FrmMain).Transform(New Point(0, 0))
                Return New Rect(PtBtn.X - PtSelf.X, PtBtn.Y - PtSelf.Y,
                                Math.Max(1, _Anchor.ActualWidth), Math.Max(1, _Anchor.ActualHeight))
            End If
        Catch ex As Exception
            Logger.Warn(ex, "计算存档浮层起点失败")
        End Try
        '退回：从中间一小块长出来，至少不会崩
        Return New Rect(Math.Max(0, (ActualWidth - DialogWidth) / 2), Math.Max(0, ActualHeight / 2 - 12), DialogWidth, 24)
    End Function

#End Region

#Region "收起"

    ''' <summary>收起：把同一条 p 反向跑 300ms（延迟 10ms，让点击先落地），外框原路缩回按钮。</summary>
    Public Sub CloseDialog()
        Try
            If _Closing Then Return
            _Closing = True
            If AniControlEnabled <> 0 Then
                FinishAndRemove()
                Return
            End If
            '先停掉还在跑的展开动画，别让两组动画抢同一个进度。
            'Δp 取负值：先慢后快，像被吸回按钮；收尾挂在动画组上（After），窗口被遮挡时由兜底定时器保证执行。
            AniStop("MySaveListDialog " & Uuid)
            AniStart({
                AaOpacity(PanDim, -PanDim.Opacity, CloseTime,, New AniEaseInFluent(AniEasePower.Weak)),
                AaDouble(Sub(i As Object) OnMorphDelta(CDbl(i)), -1, CloseTime, CloseDelay, New AniEaseInoutFluent(AniEasePower.Weak)),
                AaCode(AddressOf PostFinish,, True)
            }, "MySaveListDialog " & Uuid)
        Catch ex As Exception
            Logger.Warn(ex, "收起存档浮层失败")
            FinishAndRemove()
        End Try
    End Sub

    ''' <summary>立刻摘掉浮层（不播动画）。正常关闭都走 CloseDialog，这里只留给兜底路径。</summary>
    Private Sub CloseImmediate()
        Try
            _Closing = True
            AniStop("MySaveListDialog " & Uuid)
        Catch
        End Try
        FinishAndRemove()
    End Sub

    ''' <summary>
    ''' 动画组最后一帧只负责「排个队」：真正的拆浮层与跳转放到本刻动画循环结束后再做。
    ''' 直接在动画刻里拆浮层 / 切页面会改动 AniGroups，动画循环会报「索引超出范围」。
    ''' </summary>
    Private Sub PostFinish()
        Try
            Dim MyGeneration As Integer = _Generation
            Dispatcher.BeginInvoke(New Action(
                Sub()
                    '这中间又被打开了：这次收尾作废，别把新浮层拆掉
                    If MyGeneration <> _Generation Then Return
                    FinishAndRemove()
                End Sub), DispatcherPriority.Background)
        Catch ex As Exception
            Logger.Warn(ex, "安排浮层收尾失败")
            FinishAndRemove()
        End Try
    End Sub

    Private Sub FinishAndRemove()
        Try
            '按钮可能在动画中途还是半透明的，收尾一律恢复，免得回到主页看到一个「消失的按钮」
            If _Anchor IsNot Nothing Then _Anchor.Opacity = 1
            '外框收起来：下次打开要先量好起点再让它现身，否则会闪
            PanFrame.Visibility = Visibility.Collapsed
            '被别的浮层顶替时 Parent 已经是 Nothing，这时不能再去清宿主，否则会把新浮层一起清掉
            If Me.Parent IsNot Nothing Then FrmMain.ClearOverlay()
        Catch ex As Exception
            Logger.Warn(ex, "清理存档浮层失败")
        End Try
    End Sub

#End Region

End Class
