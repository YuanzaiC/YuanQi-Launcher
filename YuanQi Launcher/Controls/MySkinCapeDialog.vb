Imports System.Windows.Media.Animation
Imports System.Windows.Media.Effects
Imports System.Windows.Shapes
Imports System.Windows.Threading

''' <summary>
''' 主页「皮肤 / 披风」浮层。
''' <para/>
''' 结构与存档「查看全部」同一套：外框从触发按钮那块矩形长到对话框，
''' 内容是固定最终尺寸、只靠圆角矩形裁切来显影，中途不会有文字重排。
''' 不是模态对话框：不 PushFrame、不阻塞后台线程，Esc / 点遮罩 / 点关闭都能收起。
''' <para/>
''' 两页共用同一个尺寸（560×420）：页签切换时浮层不再变形，只做内容交叉淡入，
''' 3D 模型常驻不重建，来回切页不会重新构建立方体。
''' </summary>
Public Class MySkinCapeDialog
    Inherits Grid

    Private ReadOnly Uuid As Integer = GetUuid()

#Region "常量"

    Private Const DialogWidth As Double = 560
    Private Const DialogHeight As Double = 420
    Private Const HeaderHeight As Double = 54

    ''' <summary>非微软账户只看角色：浮层收成一个窄框，只留 3D 预览。</summary>
    Private Const PreviewWidth As Double = 300
    Private Const PreviewHeight As Double = 400

    ''' <summary>本次实际使用的宽高（预览模式与完整模式不同）。</summary>
    Private _DlgW As Double = DialogWidth
    Private _DlgH As Double = DialogHeight
    ''' <summary>这次打开是不是「只看角色」。</summary>
    Private _PreviewOnly As Boolean = False
    ''' <summary>展开 460ms：与存档浮层一致。</summary>
    Private Const OpenTime As Integer = 460
    ''' <summary>收起 300ms。</summary>
    Private Const CloseTime As Integer = 300
    Private Const CloseDelay As Integer = 10
    Private Const DimTime As Integer = 220
    ''' <summary>皮肤 / 披风两页的内容切换时长。</summary>
    Private Const PageOutTime As Integer = 120
    Private Const PageInTime As Integer = 180
    ''' <summary>接口冷却：连点会被微软限流，按下后这段时间内按钮不再响应。</summary>
    Private Const ActionCooldown As Integer = 1500

#End Region

#Region "外壳"

    Private ReadOnly PanDim As New Border With {
        .Background = New SolidColorBrush(Color.FromArgb(&H40, 0, 0, 0)),
        .Opacity = 0
    }
    Private ReadOnly PanStage As New Canvas With {.ClipToBounds = False}
    Private ReadOnly PanFrame As New Border
    ''' <summary>打开/收起时代表触发入口的那颗图标：从账户处一路飞到预览区，途中逐渐透明。</summary>
    Private ReadOnly GhostIcon As New Image With {
        .Stretch = Stretch.Fill,
        .IsHitTestVisible = False,
        .Visibility = Visibility.Collapsed
    }
    Private ReadOnly PanClip As New Grid With {.ClipToBounds = True}
    Private ReadOnly PanBody As New Grid
    Private ReadOnly PanBodyScale As New ScaleTransform(1, 1)
    Private ReadOnly FrameShadow As New DropShadowEffect
    Private ReadOnly GhostLabel As New TextBlock

    Private ReadOnly FrameFill As New SolidColorBrush(Color.FromRgb(&HFF, &HFF, &HFF))
    ''' <summary>外框描边单独一份画刷：独立图标按键展开时和白色底一起渐显，不能影响全局资源。</summary>
    Private ReadOnly FrameBorder As New SolidColorBrush(Color.FromRgb(&HE5, &HE5, &HE5))

    Private _Anchor As FrameworkElement
    Private _Closing As Boolean
    Private _LayoutRetry As Integer
    Private _SrcX, _SrcY, _SrcW, _SrcH As Double
    Private _DstX, _DstY, _DstW, _DstH As Double
    Private _MorphP As Double
    Private _Generation As Integer
    ''' <summary>打开前就量好的触发元素矩形（相对窗口）。
    ''' 挂上浮层之后再量会受宿主布局变化影响，先量后挂保证起点就是触发元素本身。</summary>
    Private _PreRect As Rect? = Nothing
    ''' <summary>本次打开是否成功截下了入口图标（截取失败则退回原来的原地淡出）。</summary>
    Private _HasGhost As Boolean = False
    ''' <summary>入口原本的圆角半径：展开第一帧要和入口一模一样，之后才随背景框一起变化。</summary>
    Private _AnchorR As Double = 4
    ''' <summary>头像入口随背景框铺满放大；独立的图标按键不拉伸，只把原尺寸图标摆在背景框中心。</summary>
    Private _GhostStretch As Boolean = True

#End Region

#Region "内容"

    Private ReadOnly TabSkin As New TextBlock
    Private ReadOnly TabCape As New TextBlock
    Private ReadOnly TabGlider As New Border
    Private ReadOnly PanSkinPage As New Grid
    Private ReadOnly PanCapePage As New Grid
    Private ReadOnly PanCapeList As New StackPanel
    Private ReadOnly CapeScroll As New MyScrollViewer
    Private ReadOnly Model As New MySkinModel3D
    ''' <summary>3D 预览那一块（预览模式下要它占满整行）。</summary>
    Private _Stage As Border
    ''' <summary>皮肤页右栏（上传、手臂粗细）；预览模式下整栏收起。</summary>
    Private _RightPanel As Grid
    ''' <summary>标题行的页签容器；预览模式下收起。</summary>
    Private _TabsHost As Grid
    ''' <summary>预览模式下的标题（页签收起时顶上来）。</summary>
    Private ReadOnly LabPreviewTitle As New TextBlock

    Private ReadOnly LabModelType As New TextBlock
    Private ReadOnly PanUpload As New Grid
    Private ReadOnly LabUploadState As New TextBlock
    ''' <summary>预览模式下的手臂切换条。</summary>
    Private PanPreviewBar As StackPanel
    ''' <summary>所有「粗手臂 / 细手臂」按钮：完整模式与预览模式各一份，选中状态要一起刷。</summary>
    Private ReadOnly _SlimButtons As New List(Of Tuple(Of Border, Boolean))
    Private ReadOnly LabCapeHint As New TextBlock

    Private _Page As Integer = 0
    Private _TabP As Double = 0
    Private _Busy As Boolean
    Private _Capes As New List(Of ModSkinApi.CapeInfo)
    Private _CapeHoverSeq As Integer
    Private _ProfileJson As String = ""
    Private _SkinUrl As String = ""
    Private _Slim As Boolean = False
    Private _CapeUrl As String = ""
    ''' <summary>最近一次档案里的皮肤资源地址（用来和缓存、最新档案比对）。</summary>
    Private _SkinRemoteUrl As String = ""
    ''' <summary>当前显示的角色名（正版档案或上一次缓存里的名字）。</summary>
    Private _DisplayedName As String = ""
    ''' <summary>披风列表签名：后台拿到的最新披风与当前一致时不动列表，避免无意义的重建和闪烁。</summary>
    Private _CapeListSignature As String = ""
    ''' <summary>正版皮肤详情永久缓存键（按账户 UUID，没有 UUID 时退回账户名哈希）。</summary>
    Private _ProfileCacheKey As String = ""
    ''' <summary>这次打开是否已经用永久缓存铺过界面；有缓存时后台获取失败也不清空界面。</summary>
    Private _MsCacheEntryLoaded As Boolean = False
    ''' <summary>3D 模型上当前是否已经是某条披风（空串表示已确认不显示披风）。</summary>
    Private _CapeModelReady As Boolean = False
    Private _AppliedCapeUrl As String = ""
    Private _CapeDownloadingUrl As String = ""
    ''' <summary>本次打开时锁定的账户名：期间切换账户不会把皮肤传到另一个号上。</summary>
    Private _LockedName As String = ""
    ''' <summary>拿不到正版皮肤时用的本地皮肤（离线账户）。</summary>
    Private _FallbackSkin As String = ""
    ''' <summary>第三方账户的显示名（微软缓存里那个键取不到时用它）。</summary>
    Private _FallbackName As String = ""
    ''' <summary>当前账户是不是微软正版；不是的话只让看，不让改。</summary>
    Private _IsMs As Boolean = True

#End Region

#Region "构造"

    Public Sub New()
        SnapsToDevicePixels = True
        UseLayoutRounding = True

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
        Dim BorderRes As SolidColorBrush = TryCast(FindResource("BrushBorder"), SolidColorBrush)
        If BorderRes IsNot Nothing Then FrameBorder.Color = BorderRes.Color
        PanFrame.BorderBrush = FrameBorder
        PanFrame.BorderThickness = New Thickness(1)
        PanFrame.CornerRadius = New CornerRadius(4)
        PanFrame.Width = 1
        PanFrame.Height = 1
        PanFrame.Visibility = Visibility.Collapsed
        PanFrame.ClipToBounds = False
        PanFrame.Effect = FrameShadow
        PanFrame.HorizontalAlignment = HorizontalAlignment.Left
        PanFrame.VerticalAlignment = VerticalAlignment.Top
        PanStage.Children.Add(PanFrame)
        PanStage.Children.Add(GhostIcon)

        PanFrame.Child = PanClip
        PanClip.Children.Add(PanBody)
        PanBody.HorizontalAlignment = HorizontalAlignment.Left
        PanBody.VerticalAlignment = VerticalAlignment.Top
        PanBody.Background = FindResource("BrushSurface")
        PanBody.RenderTransform = PanBodyScale
        PanBody.RenderTransformOrigin = New Point(0.5, 0.5)
        PanBody.Opacity = 0
        PanBody.Width = DialogWidth - 2
        PanBody.Height = DialogHeight - 2

        '入口是图标键、上面没有文字，所以这一层只留一个空壳（保持与存档浮层同一套收尾流程）
        GhostLabel.Text = ""
        GhostLabel.FontSize = 13
        GhostLabel.Foreground = FindResource("BrushText1")
        GhostLabel.HorizontalAlignment = HorizontalAlignment.Center
        GhostLabel.VerticalAlignment = VerticalAlignment.Center
        GhostLabel.IsHitTestVisible = False
        GhostLabel.Opacity = 0
        PanClip.Children.Add(GhostLabel)

        BuildLayout()
    End Sub

    ''' <summary>整块内容只建一次，之后开合与切页都只改属性。</summary>
    Private Sub BuildLayout()
        PanBody.RowDefinitions.Clear()
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(HeaderHeight, GridUnitType.Pixel)})
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Pixel)})
        PanBody.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})

        '标题行：页签 + 关闭
        Dim Header As New Grid With {.Margin = New Thickness(20, 0, 12, 0)}
        Dim Tabs As New Grid With {.HorizontalAlignment = HorizontalAlignment.Left, .VerticalAlignment = VerticalAlignment.Center}
        _TabsHost = Tabs

        '预览模式下页签收起，这里补一个标题，别让标题栏空着只剩关闭键
        LabPreviewTitle.Text = "角色预览"
        LabPreviewTitle.FontSize = 15
        LabPreviewTitle.FontWeight = FontWeights.SemiBold
        LabPreviewTitle.Foreground = FindResource("BrushText1")
        LabPreviewTitle.VerticalAlignment = VerticalAlignment.Center
        LabPreviewTitle.Visibility = Visibility.Collapsed
        Header.Children.Add(LabPreviewTitle)
        TabGlider.Width = 58
        TabGlider.Height = 28
        TabGlider.CornerRadius = New CornerRadius(14)
        TabGlider.Background = FindResource("BrushAccentSoft2")
        TabGlider.HorizontalAlignment = HorizontalAlignment.Left
        TabGlider.VerticalAlignment = VerticalAlignment.Center
        TabGlider.RenderTransform = New TranslateTransform(0, 0)
        Tabs.Children.Add(TabGlider)

        Dim TabRow As New StackPanel With {.Orientation = Orientation.Horizontal}
        SetupTab(TabSkin, "皮肤", 0)
        SetupTab(TabCape, "披风", 1)
        TabRow.Children.Add(TabSkin)
        TabRow.Children.Add(TabCape)
        Tabs.Children.Add(TabRow)
        Header.Children.Add(Tabs)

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

        '内容宿主
        Dim Host As New Grid With {.Margin = New Thickness(20, 14, 20, 16), .ClipToBounds = True}
        PanSkinPage.Visibility = Visibility.Visible
        PanCapePage.Visibility = Visibility.Collapsed
        BuildSkinPage()
        BuildCapePage()
        Host.Children.Add(PanSkinPage)
        Host.Children.Add(PanCapePage)
        Grid.SetRow(Host, 2)
        PanBody.Children.Add(Host)

        ApplyTabVisual(0)
    End Sub

    Private Sub SetupTab(Text As TextBlock, Label As String, Index As Integer)
        Text.Text = Label
        Text.FontSize = 13
        Text.FontWeight = FontWeights.SemiBold
        Text.Foreground = FindResource("BrushText3")
        Text.Width = 58
        Text.TextAlignment = TextAlignment.Center
        Text.VerticalAlignment = VerticalAlignment.Center
        Text.Cursor = Cursors.Hand
        AddHandler Text.MouseLeftButtonDown, Sub(sender As Object, e As MouseButtonEventArgs)
                                                 SwitchPage(Index)
                                                 e.Handled = True
                                             End Sub
    End Sub

#End Region

#Region "皮肤页"

    Private Sub BuildSkinPage()
        PanSkinPage.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
        PanSkinPage.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        PanSkinPage.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(232, GridUnitType.Pixel)})
        PanSkinPage.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

        '左：3D 预览
        Dim Stage As New Border With {
            .CornerRadius = New CornerRadius(14),
            .Background = FindResource("BrushAccentSoft2"),
            .ClipToBounds = True,
            .Child = Model
        }
        _Stage = Stage
        Grid.SetColumn(Stage, 0)
        PanSkinPage.Children.Add(Stage)

        '右：说明 + 上传 + 手臂粗细。用 Grid 分行，中间的上传框吃掉剩余高度，不留一大片空白
        Dim Right As New Grid With {.Margin = New Thickness(20, 2, 0, 0)}
        _RightPanel = Right
        Right.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        Right.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
        Right.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        Right.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        Dim Head As New StackPanel
        Head.Children.Add(New TextBlock With {
            .Text = "当前角色",
            .FontSize = 11.5,
            .Foreground = FindResource("BrushText3")
        })
        '名字一行；模型类型不在这儿重复标一遍，下面「手臂模型」那组按钮已经高亮当前选择
        Dim NameRow As New Grid With {.Margin = New Thickness(0, 3, 0, 0)}
        LabModelType.Text = "正在读取……"
        LabModelType.FontSize = 15
        LabModelType.FontWeight = FontWeights.SemiBold
        LabModelType.Foreground = FindResource("BrushText1")
        LabModelType.VerticalAlignment = VerticalAlignment.Center
        LabModelType.TextTrimming = TextTrimming.CharacterEllipsis
        NameRow.Children.Add(LabModelType)
        Head.Children.Add(NameRow)
        Grid.SetRow(Head, 0)
        Right.Children.Add(Head)

        '上传区：虚线框，点击选文件，也可以把图片拖进来。
        '高度不写死，随右栏剩余空间伸缩，把页面填满
        PanUpload.Margin = New Thickness(0, 14, 0, 0)
        PanUpload.Background = Brushes.Transparent
        PanUpload.AllowDrop = True
        PanUpload.Cursor = Cursors.Hand
        PanUpload.VerticalAlignment = VerticalAlignment.Stretch

        Dim Dash As New Rectangle With {
            .Stroke = FindResource("BrushBorder"),
            .StrokeThickness = 1,
            .StrokeDashArray = New DoubleCollection({4, 3}),
            .RadiusX = 10,
            .RadiusY = 10,
            .Fill = New SolidColorBrush(Color.FromArgb(&H14, &H88, &H88, &H88)),
            .Opacity = 0.55,
            .IsHitTestVisible = False
        }
        PanUpload.Children.Add(Dash)

        Dim Inner As New StackPanel With {
            .VerticalAlignment = VerticalAlignment.Center,
            .HorizontalAlignment = HorizontalAlignment.Center,
            .Margin = New Thickness(14, 0, 14, 0)
        }
        Inner.Children.Add(New TextBlock With {
            .Text = "上传新皮肤",
            .FontSize = 12.5,
            .Foreground = FindResource("BrushText2"),
            .HorizontalAlignment = HorizontalAlignment.Center
        })
        LabUploadState.Text = "点击选择文件，或将图片拖入此处" & vbLf & "支持 64×64 或 64×32 像素的 PNG，小于 24 KB"
        LabUploadState.FontSize = 11
        LabUploadState.Foreground = FindResource("BrushText3")
        LabUploadState.HorizontalAlignment = HorizontalAlignment.Center
        LabUploadState.TextAlignment = TextAlignment.Center
        LabUploadState.TextWrapping = TextWrapping.Wrap
        LabUploadState.Margin = New Thickness(0, 6, 0, 0)
        Inner.Children.Add(LabUploadState)
        PanUpload.Children.Add(Inner)

        AddHandler PanUpload.MouseLeftButtonUp, Sub(sender As Object, e As MouseButtonEventArgs)
                                                    PickSkinFile()
                                                    e.Handled = True
                                                End Sub
        AddHandler PanUpload.DragOver, Sub(sender As Object, e As DragEventArgs)
                                           If e.Data.GetDataPresent(DataFormats.FileDrop) Then
                                               e.Effects = DragDropEffects.Copy
                                               AniStart(AaOpacity(Dash, 1 - Dash.Opacity, 120), "SkinCapeDrop " & Uuid)
                                           Else
                                               e.Effects = DragDropEffects.None
                                           End If
                                           e.Handled = True
                                       End Sub
        AddHandler PanUpload.DragLeave, Sub(sender As Object, e As DragEventArgs)
                                            AniStart(AaOpacity(Dash, 0.55 - Dash.Opacity, 160), "SkinCapeDrop " & Uuid)
                                        End Sub
        AddHandler PanUpload.Drop, Sub(sender As Object, e As DragEventArgs)
                                       AniStart(AaOpacity(Dash, 0.55 - Dash.Opacity, 160), "SkinCapeDrop " & Uuid)
                                       Try
                                           Dim Files As String() = CType(e.Data.GetData(DataFormats.FileDrop), String())
                                           If Files IsNot Nothing AndAlso Files.Length > 0 Then UploadSkinFile(Files(0))
                                       Catch ex As Exception
                                           Logger.Warn(ex, "拖入皮肤文件失败")
                                       End Try
                                       e.Handled = True
                                   End Sub
        Grid.SetRow(PanUpload, 1)
        Right.Children.Add(PanUpload)

        '手臂粗细：默认沿用当前皮肤，想改再点
        Dim SlimBlock As New StackPanel With {.Margin = New Thickness(0, 14, 0, 0)}
        SlimBlock.Children.Add(New TextBlock With {
            .Text = "手臂模型",
            .FontSize = 11.5,
            .Foreground = FindResource("BrushText3")
        })
        Dim SlimRow As New StackPanel With {.Orientation = Orientation.Horizontal, .Margin = New Thickness(0, 7, 0, 0)}
        FillSlimRow(SlimRow)
        SlimBlock.Children.Add(SlimRow)
        Grid.SetRow(SlimBlock, 2)
        Right.Children.Add(SlimBlock)

        Dim Tip As New TextBlock With {
            .Text = "提交后由 Minecraft 审核，通常在 1 分钟内生效。",
            .FontSize = 11,
            .Foreground = FindResource("BrushText3"),
            .TextWrapping = TextWrapping.Wrap,
            .Margin = New Thickness(0, 14, 0, 0)
        }
        Grid.SetRow(Tip, 3)
        Right.Children.Add(Tip)

        Grid.SetColumn(Right, 1)
        PanSkinPage.Children.Add(Right)

        '预览模式（非微软账户）没有右栏，手臂切换单独给一条，摆在预览框下面
        PanPreviewBar = New StackPanel With {
            .Orientation = Orientation.Horizontal,
            .HorizontalAlignment = HorizontalAlignment.Center,
            .VerticalAlignment = VerticalAlignment.Center,
            .Margin = New Thickness(0, 10, 0, 0),
            .Visibility = Visibility.Collapsed
        }
        FillSlimRow(PanPreviewBar)
        Grid.SetRow(PanPreviewBar, 1)
        Grid.SetColumnSpan(PanPreviewBar, 2)
        PanSkinPage.Children.Add(PanPreviewBar)
    End Sub

    ''' <summary>往一行里塞一组「粗手臂 / 细手臂」，完整模式和预览模式各要一份。</summary>
    Private Sub FillSlimRow(Row As StackPanel)
        Dim Classic As New Border
        Dim Slim As New Border
        SetupSlimChoice(Classic, "粗手臂", False)
        SetupSlimChoice(Slim, "细手臂", True)
        Row.Children.Add(Classic)
        Row.Children.Add(Slim)
        _SlimButtons.Add(Tuple.Create(Classic, False))
        _SlimButtons.Add(Tuple.Create(Slim, True))
    End Sub

    Private Sub SetupSlimChoice(Target As Border, Label As String, Slim As Boolean)
        Target.Height = 28
        Target.Padding = New Thickness(12, 0, 12, 0)
        Target.Margin = New Thickness(0, 0, 8, 0)
        Target.CornerRadius = New CornerRadius(14)
        Target.Cursor = Cursors.Hand
        Target.Background = If(Slim = _Slim, FindResource("BrushAccentSoft2"), Brushes.Transparent)
        Target.Child = New TextBlock With {
            .Text = Label,
            .FontSize = 12,
            .Foreground = If(Slim = _Slim, FindResource("ColorBrush3"), FindResource("BrushText2")),
            .VerticalAlignment = VerticalAlignment.Center
        }
        AddHandler Target.MouseLeftButtonUp, Sub(sender As Object, e As MouseButtonEventArgs)
                                                 SetSlim(Slim)
                                                 e.Handled = True
                                             End Sub
    End Sub

    Private Sub SetSlim(Slim As Boolean)
        _Slim = Slim
        Model.Slim = Slim
        ApplySlimVisual()
        '记下这个账户选的粗细：下次打开、换账户回来都按这个来，不再每次重新猜
        SaveSlimChoice(Slim)
    End Sub

    ''' <summary>
    ''' 按账户存手臂粗细。不能用 Settings：那边只接受预先注册过的键，动态键会抛异常。
    ''' 和账户头像一样放缓存目录下的 ini。
    ''' </summary>
    Private Function SlimIniFile() As String
        Return PathCache & "Skin\Slim.ini"
    End Function

    Private Function SlimAccountKey() As String
        Dim Key As String = If(String.IsNullOrWhiteSpace(_LockedName), _FallbackName, _LockedName)
        If String.IsNullOrWhiteSpace(Key) Then Key = "Default"
        Return Key.Trim()
    End Function

    ''' <summary>读这个账户记住的手臂粗细；没记过返回 Nothing。</summary>
    Private Function LoadSlimChoice() As Boolean?
        Try
            Dim Raw As String = ReadIni(SlimIniFile(), SlimAccountKey())
            If Raw = "Slim" Then Return True
            If Raw = "Classic" Then Return False
        Catch ex As Exception
        End Try
        Return Nothing
    End Function

    Private Sub SaveSlimChoice(Slim As Boolean)
        Try
            WriteIni(SlimIniFile(), SlimAccountKey(), If(Slim, "Slim", "Classic"))
        Catch ex As Exception
            Logger.Warn(ex, "保存手臂粗细失败")
        End Try
    End Sub

    Private Sub ApplySlimVisual()
        For Each Pair In _SlimButtons
            Dim Active As Boolean = (Pair.Item2 = _Slim)
            Pair.Item1.Background = If(Active, FindResource("BrushAccentSoft2"), Brushes.Transparent)
            If TypeOf Pair.Item1.Child Is TextBlock Then
                DirectCast(Pair.Item1.Child, TextBlock).Foreground =
                    If(Active, FindResource("ColorBrush3"), FindResource("BrushText2"))
            End If
        Next
    End Sub

#End Region

#Region "披风页"

    Private Sub BuildCapePage()
        PanCapePage.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
        PanCapePage.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        CapeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        CapeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        CapeScroll.DeltaMult = 0.7
        CapeScroll.Content = PanCapeList
        PanCapePage.Children.Add(CapeScroll)

        LabCapeHint.Text = "选择任意一项即可切换，角色预览会随之更新。"
        LabCapeHint.FontSize = 11
        LabCapeHint.Foreground = FindResource("BrushText3")
        LabCapeHint.Margin = New Thickness(2, 8, 0, 0)
        Grid.SetRow(LabCapeHint, 1)
        PanCapePage.Children.Add(LabCapeHint)

        RefreshCapeList()
    End Sub

    ''' <summary>重建披风列表：第一行是「无披风」，其余按接口返回顺序。</summary>
    Private Sub RefreshCapeList()
        Try
            PanCapeList.Children.Clear()

            PanCapeList.Children.Add(BuildCapeRow("", "无披风", "", Nothing,
                                                  Not _Capes.Any(Function(c) c.Active)))

            If _Capes.Count = 0 Then
                PanCapeList.Children.Add(New TextBlock With {
                    .Text = "该账户暂无可更换的披风。",
                    .FontSize = 12,
                    .Foreground = FindResource("BrushText3"),
                    .Margin = New Thickness(10, 14, 0, 0)
                })
            Else
                For Each Cape In _Capes
                    Dim Id As String = Cape.Id
                    Dim Url As String = Cape.Url
                    PanCapeList.Children.Add(BuildCapeRow(Id, Cape.Name, If(Cape.Active, "使用中", ""), Url, Cape.Active))
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "刷新披风列表失败")
        End Try
    End Sub

    Private Function BuildCapeRow(Id As String, Name As String, Info As String, Url As String, Active As Boolean) As FrameworkElement
        '占位缩进与缩略图同宽，统一在列内水平居中，和下方披风缩略图对齐
        Dim HasThumb As Boolean = Not String.IsNullOrWhiteSpace(Url)
        Dim Row As New Grid With {.Height = 52, .Margin = New Thickness(0, 0, 0, 2), .Background = Brushes.Transparent}
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(46, GridUnitType.Pixel)})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

        If HasThumb Then
            '按披风本身的比例（10×16）给框，别拉成 30×36 那种扁的
            Dim Thumb As New Border With {
                .Width = 24,
                .Height = 38,
                .CornerRadius = New CornerRadius(4),
                .Background = New SolidColorBrush(Color.FromArgb(&H14, &H88, &H88, &H88)),
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center,
                .ClipToBounds = True
            }
            Dim Img As New Image With {.Stretch = Stretch.Uniform}
            RenderOptions.SetBitmapScalingMode(Img, BitmapScalingMode.NearestNeighbor)
            Thumb.Child = Img
            LoadCapeThumb(Img, Url)
            Grid.SetColumn(Thumb, 0)
            Row.Children.Add(Thumb)
        Else
            '「无披风」没有图：画个虚线空框占住位置，居中对齐下面的缩略图
            Dim Placeholder As New Rectangle With {
                .Width = 24,
                .Height = 38,
                .Stroke = FindResource("BrushText3"),
                .StrokeThickness = 1.2,
                .StrokeDashArray = New DoubleCollection({2, 2}),
                .RadiusX = 4,
                .RadiusY = 4,
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center,
                .IsHitTestVisible = False
            }
            Grid.SetColumn(Placeholder, 0)
            Row.Children.Add(Placeholder)
        End If

        Dim Text As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(10, 0, 0, 0)}
        Text.Children.Add(New TextBlock With {
            .Text = Name,
            .FontSize = 12.5,
            .Foreground = FindResource("BrushText1"),
            .TextTrimming = TextTrimming.CharacterEllipsis
        })
        If Not String.IsNullOrWhiteSpace(Info) Then
            Text.Children.Add(New TextBlock With {
                .Text = Info,
                .FontSize = 11,
                .Foreground = FindResource("ColorBrush3"),
                .Margin = New Thickness(0, 2, 0, 0)
            })
        End If
        Grid.SetColumn(Text, 1)
        Row.Children.Add(Text)

        If Active Then
            Dim Mark As New TextBlock With {
                .Text = "当前使用",
                .FontSize = 11,
                .Foreground = FindResource("ColorBrush3"),
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(8, 0, 10, 0)
            }
            Grid.SetColumn(Mark, 2)
            Row.Children.Add(Mark)
        End If

        '整行点击：换披风。选中的那一行常亮一层浅底，一眼能看出当前用的是哪条
        Dim Highlight As New Border With {
            .CornerRadius = New CornerRadius(8),
            .Background = If(Active,
                             DirectCast(FindResource("BrushAccentSoft2"), Brush),
                             New SolidColorBrush(Color.FromArgb(&H12, &H88, &H88, &H88))),
            .Opacity = If(Active, 1, 0),
            .IsHitTestVisible = False
        }
        Dim Layer As New Grid
        Layer.Children.Add(Highlight)
        Layer.Children.Add(Row)
        '当前使用的那一行常亮，不参与悬浮淡入淡出；否则鼠标移走后会把选中底色也一起淡掉
        If Not Active Then
            '每行各用各的动画名：以前所有行共用账户 Uuid，划到下一行时会把上一行的淡出动画顶掉，
            '上一行就卡在半亮或彻底不消失
            _CapeHoverSeq += 1
            Dim HoverKey As String = "CapeRowHover " & _CapeHoverSeq
            AddHandler Layer.MouseEnter, Sub() AniStart(AaOpacity(Highlight, 1 - Highlight.Opacity, 120), HoverKey)
            AddHandler Layer.MouseLeave, Sub() AniStart(AaOpacity(Highlight, -Highlight.Opacity, 160), HoverKey)
        End If
        AddHandler Layer.MouseLeftButtonUp, Sub(sender As Object, e As MouseButtonEventArgs)
                                                If Active Then Return
                                                ApplyCape(Id)
                                                e.Handled = True
                                            End Sub
        Return Layer
    End Function

    ''' <summary>披风缩略图：优先直接用本地缓存，没有再后台下载；失败就留个空框，不打断列表。</summary>
    Private Sub LoadCapeThumb(Img As Image, Url As String)
        Dim Cached As BitmapSource = TryReadCachedCapeImage(Url)
        If Cached IsNot Nothing Then
            Try
                Img.Source = CropCapeFace(Cached)
                Return
            Catch ex As Exception
                Logger.Warn(ex, "加载缓存披风缩略图失败")
            End Try
        End If
        RunInNewThread(
        Sub()
            Try
                Dim Source As BitmapSource = DownloadCapeImage(Url)
                If Source Is Nothing Then Return
                Dim Face As BitmapSource = CropCapeFace(Source)
                RunInUi(Sub() Img.Source = Face)
            Catch ex As Exception
                Logger.Warn(ex, "加载披风缩略图失败")
            End Try
        End Sub, "Cape Thumb")
    End Sub

    ''' <summary>
    ''' 把整张 cape.png 裁成披风正面那一块。
    ''' <para/>披风贴图是 64×32，除了披风本身还画着鞘翅，整张缩略图会把鞘翅也带出来；
    ''' 披风正面在 (1,1)，大小 10×16，只取这一块。
    ''' </summary>
    Private Shared Function CropCapeFace(Source As BitmapSource) As BitmapSource
        Try
            If Source Is Nothing Then Return Nothing
            Dim Conv As BitmapSource = Source
            If Conv.Format <> PixelFormats.Bgra32 Then
                Dim Converted As New FormatConvertedBitmap(Conv, PixelFormats.Bgra32, Nothing, 0)
                Converted.Freeze()
                Conv = Converted
            End If
            Const SX As Integer = 1
            Const SY As Integer = 1
            Dim SW As Integer = Math.Min(10, Conv.PixelWidth - SX)
            Dim SH As Integer = Math.Min(16, Conv.PixelHeight - SY)
            '图小到裁不出披风（少数站点给的是别的布局）：原样返回，总比空框强
            If SW <= 0 OrElse SH <= 0 Then Return Source
            Dim Face As New CroppedBitmap(Conv, New Int32Rect(SX, SY, SW, SH))
            Face.Freeze()
            Return Face
        Catch ex As Exception
            Logger.Warn(ex, "裁切披风缩略图失败")
            Return Source
        End Try
    End Function

#End Region

#Region "打开与收起"

    ''' <summary>打开浮层：从按钮矩形长到对话框。</summary>
    ''' <param name="Anchor">触发按钮：变形以它的矩形为起点。</param>
    ''' <param name="FallbackSkin">拿不到正版皮肤时先用这张（离线账户的本地皮肤），别让模型空着。</param>
    ''' <param name="IsMicrosoftAccount">当前是不是微软正版账户；不是的话只让看，不让改。</param>
    Public Sub Open(Anchor As FrameworkElement, Optional FallbackSkin As String = "",
                    Optional IsMicrosoftAccount As Boolean = True)
        Try
            _Anchor = Anchor
            _Closing = False
            _LayoutRetry = 0
            _MorphP = 0
            _Generation += 1
            _AnchorR = 4
            _GhostStretch = TypeOf Anchor Is MySkinHead
            Dim AnchorHead As MySkinHead = TryCast(Anchor, MySkinHead)
            If AnchorHead IsNot Nothing Then _AnchorR = Math.Max(0, AnchorHead.CornerRadius)
            _Page = 0
            _Busy = False
            _Capes = New List(Of ModSkinApi.CapeInfo)
            _CapeUrl = ""
            _ProfileJson = ""
            _SkinUrl = ""
            _SkinRemoteUrl = ""
            _DisplayedName = ""
            _CapeListSignature = ""
            _ProfileCacheKey = ""
            _MsCacheEntryLoaded = False
            _CapeModelReady = False
            _AppliedCapeUrl = ""
            _CapeDownloadingUrl = ""
            '停掉上一次打开时可能还在跑的局部过渡，避免新内容带着旧透明度出现
            LabModelType.BeginAnimation(OpacityProperty, Nothing)
            LabModelType.Opacity = 1
            PanCapeList.BeginAnimation(OpacityProperty, Nothing)
            PanCapeList.Opacity = 1
            '挂浮层之前先把触发元素的窗口矩形量下来：此时它还在原来的界面里，
            '坐标最可靠。挂上去之后再量，宿主布局已变，可能量歪甚至量失败。
            _PreRect = Nothing
            Try
                If Anchor IsNot Nothing AndAlso FrmMain IsNot Nothing Then
                    Dim Pt As Point = Anchor.TransformToAncestor(FrmMain).Transform(New Point(0, 0))
                    _PreRect = New Rect(Pt.X, Pt.Y, Math.Max(1, Anchor.ActualWidth), Math.Max(1, Anchor.ActualHeight))
                End If
            Catch ex As Exception
                Logger.Warn(ex, "预量皮肤浮层起点失败")
            End Try
            '在入口还完整显示时截下它的样子：展开时由这张图代替入口飞向预览区并慢慢淡出
            GhostIcon.Source = Nothing
            _HasGhost = False
            GhostIcon.Visibility = Visibility.Collapsed
            If Anchor IsNot Nothing Then
                Dim Shot As ImageSource = CaptureAnchorVisual(Anchor)
                If Shot IsNot Nothing Then
                    GhostIcon.Source = Shot
                    _HasGhost = True
                End If
            End If
            ApplyTabVisual(0, True)
            PanSkinPage.Visibility = Visibility.Visible
            PanSkinPage.Opacity = 1
            PanSkinPage.RenderTransform = New TranslateTransform(0, 0)
            PanCapePage.Visibility = Visibility.Collapsed
            PanCapePage.Opacity = 1
            PanCapePage.RenderTransform = New TranslateTransform(0, 0)
            LabUploadState.Text = "点击选择文件，或将图片拖入此处" & vbLf & "支持 64×64 或 64×32 像素的 PNG，小于 24 KB"
            LabModelType.Text = "正在读取……"
            LabCapeHint.Text = "选择任意一项即可切换，角色预览会随之更新。"
            Model.ResetView()
            _LockedName = Settings.Get(Of String)("CacheMsV2Name")
            _FallbackSkin = If(FallbackSkin, "")
            Try
                Dim Ref = AccountPool.GetVersionAccount()
                _FallbackName = If(Ref Is Nothing, "", Ref.Name)
            Catch ex As Exception
                _FallbackName = ""
            End Try
            _IsMs = IsMicrosoftAccount
            ApplyMode()

            '先把记住的手臂粗细套上：档案回来之前模型就已经是上次选的那种
            Dim RememberedSlim As Boolean? = LoadSlimChoice()
            If RememberedSlim.HasValue Then
                _Slim = RememberedSlim.Value
                Model.Slim = _Slim
                ApplySlimVisual()
            End If

            '有本地皮肤就先贴上，档案回来之前模型不是空的
            If Not String.IsNullOrWhiteSpace(_FallbackSkin) Then
                Try
                    If _FallbackSkin.StartsWithF(PathImage) OrElse FileUtils.Exists(_FallbackSkin) Then
                        Model.SetSkin(New MyBitmap(_FallbackSkin))
                        _SkinUrl = _FallbackSkin
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "预载本地皮肤失败")
                End Try
            End If

            '正版账户：先把上一次的名字、披风和本地已缓存的贴图直接铺上，后台再去取最新档案比对
            If _IsMs Then
                _ProfileCacheKey = BuildMsCacheKey(Settings.Get(Of String)("CacheMsV2Uuid"), _LockedName)
                Dim Cached As MsProfileCacheEntry = LoadMsProfileCache()
                If Cached IsNot Nothing Then
                    _MsCacheEntryLoaded = True
                    _ProfileJson = Cached.ProfileJson
                    _Capes = ModSkinApi.ParseCapes(Cached.ProfileJson)
                    _CapeListSignature = CapeListSignature(_Capes)
                    Dim CachedName As String = If(Cached.Name, "").Trim
                    If CachedName = "" Then CachedName = ModSkinApi.GetProfileName(Cached.ProfileJson)
                    If CachedName = "" Then CachedName = If(_LockedName, "").Trim
                    If CachedName = "" Then CachedName = _FallbackName
                    _DisplayedName = CachedName
                    LabModelType.Text = If(CachedName = "", "正在读取……", CachedName)
                    _SkinRemoteUrl = McSkinGetAddressFromProfile(Cached.ProfileJson)
                    Dim CachedSkin As String = McSkinGetCachedFile(_SkinRemoteUrl)
                    If Not String.IsNullOrWhiteSpace(CachedSkin) Then
                        Try
                            Model.SetSkin(New MyBitmap(CachedSkin))
                            _SkinUrl = CachedSkin
                        Catch ex As Exception
                            Logger.Warn(ex, "预载缓存皮肤失败")
                        End Try
                    End If
                    Dim Active As ModSkinApi.CapeInfo = FindActiveCape(_Capes)
                    _CapeUrl = If(Active Is Nothing, "", Active.Url)
                    RefreshCapeList()
                    ApplyCapeToModel(_CapeUrl)
                Else
                    RefreshCapeList()
                    ApplyCapeToModel("")
                End If
            Else
                RefreshCapeList()
                ApplyCapeToModel("")
            End If

            FrmMain.ShowOverlay(Me)
            Dispatcher.BeginInvoke(New Action(AddressOf StartOpen), DispatcherPriority.Loaded)
            LoadData()
        Catch ex As Exception
            Logger.Error(ex, "显示皮肤浮层失败")
            FinishAndRemove()
        End Try
    End Sub

    ''' <summary>
    ''' 按当前账户决定用哪套尺寸与内容：
    ''' 微软账户是完整版（页签 + 上传 + 披风列表），其余账户只显示角色预览。
    ''' </summary>
    Private Sub ApplyMode()
        Try
            _PreviewOnly = Not _IsMs
            If _PreviewOnly Then
                _DlgW = PreviewWidth
                _DlgH = PreviewHeight
                '页签、右栏、披风页全部收起，3D 预览占满整块
                If _TabsHost IsNot Nothing Then _TabsHost.Visibility = Visibility.Collapsed
                LabPreviewTitle.Visibility = Visibility.Visible
                If _RightPanel IsNot Nothing Then _RightPanel.Visibility = Visibility.Collapsed
                '预览模式没有右栏，手臂切换单独摆在预览框下面
                If PanPreviewBar IsNot Nothing Then PanPreviewBar.Visibility = Visibility.Visible
                PanCapePage.Visibility = Visibility.Collapsed
                PanSkinPage.ColumnDefinitions(0).Width = New GridLength(1, GridUnitType.Star)
                PanSkinPage.ColumnDefinitions(1).Width = New GridLength(0)
            Else
                _DlgW = DialogWidth
                _DlgH = DialogHeight
                If _TabsHost IsNot Nothing Then _TabsHost.Visibility = Visibility.Visible
                LabPreviewTitle.Visibility = Visibility.Collapsed
                If _RightPanel IsNot Nothing Then _RightPanel.Visibility = Visibility.Visible
                If PanPreviewBar IsNot Nothing Then PanPreviewBar.Visibility = Visibility.Collapsed
                PanSkinPage.ColumnDefinitions(0).Width = New GridLength(232, GridUnitType.Pixel)
                PanSkinPage.ColumnDefinitions(1).Width = New GridLength(1, GridUnitType.Star)
            End If
            PanBody.Width = _DlgW - 2
            PanBody.Height = _DlgH - 2
        Catch ex As Exception
            Logger.Warn(ex, "切换皮肤浮层模式失败")
        End Try
    End Sub

    Private Sub StartOpen()
        Try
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
            _DstW = _DlgW
            _DstH = _DlgH
            _DstX = Math.Max(0, (ActualWidth - _DstW) / 2)
            _DstY = Math.Max(0, (ActualHeight - _DstH) / 2)

            GhostLabel.Opacity = 1
            GhostLabel.FontSize = 13
            PanDim.Opacity = 0
            PanFrame.Visibility = Visibility.Visible
            If _HasGhost Then
                GhostIcon.Visibility = Visibility.Visible
            Else
                GhostIcon.Visibility = Visibility.Collapsed
            End If
            MorphStep(0)

            If AniControlEnabled <> 0 Then
                PanDim.Opacity = 1
                MorphStep(1)
                Return
            End If

            _MorphP = 0
            AniStart({
                AaOpacity(PanDim, 1, DimTime,, New AniEaseOutFluent(AniEasePower.Weak)),
                AaDouble(Sub(i As Object) OnMorphDelta(CDbl(i)), 1, OpenTime,, New AniEaseInoutFluent(AniEasePower.Middle)),
                AaCode(Sub() MorphStep(1),, True)
            }, "MySkinCapeDialog " & Uuid)
        Catch ex As Exception
            Logger.Error(ex, "展开皮肤浮层失败")
            FinishAndRemove()
        End Try
    End Sub

    Private Sub OnMorphDelta(Delta As Double)
        _MorphP = Math.Max(0, Math.Min(1, _MorphP + Delta))
        MorphStep(_MorphP)
    End Sub

    ''' <summary>一条进度 p 驱动全部几何量：尺寸走在 p 上，位置取 p^1.15，圆角中途鼓一下。</summary>
    Private Sub MorphStep(P As Double)
        Try
            P = Math.Max(0, Math.Min(1, P))

            Dim W As Double = _SrcW + (_DstW - _SrcW) * P
            Dim H As Double = _SrcH + (_DstH - _SrcH) * P
            Dim Pos As Double = Math.Pow(P, 1.15)
            Dim SrcCX As Double = _SrcX + _SrcW / 2
            Dim SrcCY As Double = _SrcY + _SrcH / 2
            Dim DstCX As Double = _DstX + _DstW / 2
            Dim DstCY As Double = _DstY + _DstH / 2
            Dim CX As Double = SrcCX + (DstCX - SrcCX) * Pos
            Dim CY As Double = SrcCY + (DstCY - SrcCY) * Pos

            Dim FrameX As Double = CX - W / 2
            Dim FrameY As Double = CY - H / 2
            Dim FrameR As Double = _AnchorR + (14 - _AnchorR) * Math.Pow(P, 0.82) + 4 * Math.Sin(Math.PI * P)
            SetFrame(FrameX, FrameY, W, H, FrameR)

            '有头像图标快照时，入口立刻让位、由图标自己飞向预览区；浮层白底从一开始就是实心的，不再先透明再显形。
            '没有快照（截取失败）时退回原来的互补淡出：触发元素渐隐、白底同时渐显，保证开合都不闪。
            If _Anchor IsNot Nothing Then
                If _HasGhost Then
                    _Anchor.Opacity = 0
                Else
                    _Anchor.Opacity = 1 - SmoothStep(Fade(P, 0.04, 0.5))
                End If
            End If
            UpdateGhost(P, FrameX, FrameY, W, H, FrameR)
            Dim FrameA As Double
            If _HasGhost Then
                '头像入口的白底从一开始就是实心；独立图标按键的白底和外框描边则一起从透明逐渐显出来
                If _GhostStretch Then
                    FrameA = 1
                Else
                    FrameA = SmoothStep(Fade(P, 0.0, 0.5))
                End If
            Else
                FrameA = SmoothStep(Fade(P, 0.04, 0.5))
            End If
            FrameFill.Opacity = FrameA
            FrameBorder.Opacity = FrameA
            PanFrame.Opacity = 1
            GhostLabel.Opacity = 1 - SmoothStep(Fade(P, 0, 0.06))
            FrameShadow.Opacity = 0.16 * SmoothStep(Fade(P, 0.18, 1))

            PanBody.Opacity = SmoothStep(Fade(P, 0.08, 0.55))
            Dim Scale As Double = 0.93 + 0.07 * SmoothStep(Fade(P, 0.05, 0.9))
            PanBodyScale.ScaleX = Scale
            PanBodyScale.ScaleY = Scale
        Catch ex As Exception
            Logger.Warn(ex, "皮肤浮层变形出错")
        End Try
    End Sub

    ''' <summary>
    ''' 把触发元素当前显示的样子（头像或皮肤入口图标）截成一张带透明通道的小位图。
    ''' 截取时临时去掉圆角裁切，让贴图铺满整块矩形：之后它要随背景框一起放大，不能被原来的小圆角带出缺口。
    ''' 浮层挂上之后要靠它来做「头像随背景框展开」的动画；失败时返回 Nothing，由调用方退回原地淡出。
    ''' </summary>
    Private Shared Function CaptureAnchorVisual(Anchor As FrameworkElement) As ImageSource
        Try
            If Anchor Is Nothing Then Return Nothing
            Dim W As Double = Anchor.ActualWidth
            Dim H As Double = Anchor.ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
            Dim Scale As Double = 1.0
            Try
                Scale = Math.Max(1.0, VisualTreeHelper.GetDpi(Anchor).DpiScaleX)
            Catch
            End Try
            '头像本身带圆角裁切，直接用它自动生成无圆角的完整脸图画布，避免去改原控件的 Clip 导致点击瞬间闪方角
            Dim Head As MySkinHead = TryCast(Anchor, MySkinHead)
            If Head IsNot Nothing Then
                Dim HeadShot As ImageSource = Head.CaptureFlatSnapshot(Scale)
                If HeadShot IsNot Nothing Then Return HeadShot
            End If
            Dim PxW As Integer = Math.Max(1, CInt(Math.Ceiling(W * Scale)))
            Dim PxH As Integer = Math.Max(1, CInt(Math.Ceiling(H * Scale)))
            Dim Brush As New VisualBrush(Anchor) With {
                .Stretch = Stretch.Fill,
                .ViewboxUnits = BrushMappingMode.Absolute,
                .Viewbox = New Rect(0, 0, W, H),
                .AlignmentX = AlignmentX.Left,
                .AlignmentY = AlignmentY.Top
            }
            Dim DV As New DrawingVisual()
            Using DC As DrawingContext = DV.RenderOpen()
                DC.DrawRectangle(Brush, Nothing, New Rect(0, 0, W, H))
            End Using
            Dim Shot As New RenderTargetBitmap(PxW, PxH, 96.0 * Scale, 96.0 * Scale, PixelFormats.Pbgra32)
            Shot.Render(DV)
            Shot.Freeze()
            Return Shot
        Catch ex As Exception
            Logger.Warn(ex, "截取皮肤预览入口图标失败")
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 头像随背景框一起展开：位置、宽高和圆角完全跟着当前外框走（一开始和入口等大，之后铺满整块背景框），
    ''' 展开过程中宽高始终与背景框一致，头像随框一起放大并逐渐淡出；收起时 P 反向走，头像跟着缩回入口并渐渐显出来。
    ''' </summary>
    Private Sub UpdateGhost(P As Double, FrameX As Double, FrameY As Double, FrameW As Double, FrameH As Double, FrameR As Double)
        Try
            If Not _HasGhost OrElse GhostIcon Is Nothing Then Return
            P = Math.Max(0, Math.Min(1, P))
            Dim W As Double = Math.Max(1, FrameW)
            Dim H As Double = Math.Max(1, FrameH)
            Dim R As Double = Math.Max(0, FrameR)
            If _GhostStretch Then
                Canvas.SetLeft(GhostIcon, FrameX)
                Canvas.SetTop(GhostIcon, FrameY)
                GhostIcon.Width = W
                GhostIcon.Height = H
                GhostIcon.Clip = New RectangleGeometry(New Rect(0, 0, W, H), R, R)
            Else
                '独立按键上的小图标保持原尺寸，只跟着背景框中心移动，不跟着拉大
                Dim GW As Double = Math.Max(1, _SrcW)
                Dim GH As Double = Math.Max(1, _SrcH)
                Canvas.SetLeft(GhostIcon, FrameX + (W - GW) / 2)
                Canvas.SetTop(GhostIcon, FrameY + (H - GH) / 2)
                GhostIcon.Width = GW
                GhostIcon.Height = GH
                GhostIcon.Clip = Nothing
            End If
            '从点击图标开始匀速淡出，展开到约三分之一时完全透明
            GhostIcon.Opacity = 1 - Fade(P, 0.0, 0.36)
        Catch ex As Exception
            Logger.Warn(ex, "更新皮肤预览头像展开动画失败")
        End Try
    End Sub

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
        Dim CW As Double = Math.Max(0, W - 2)
        Dim CH As Double = Math.Max(0, H - 2)
        PanClip.Clip = New RectangleGeometry(New Rect(0, 0, CW, CH), Math.Max(0, R - 1), Math.Max(0, R - 1))
    End Sub

    Private Shared Function Fade(P As Double, StartP As Double, FinishP As Double) As Double
        If FinishP <= StartP Then Return If(P >= FinishP, 1, 0)
        Return Math.Max(0, Math.Min(1, (P - StartP) / (FinishP - StartP)))
    End Function

    Private Function GetAnchorRect() As Rect
        '优先用挂浮层前量好的矩形（Open 里抓的，最可靠）
        If _PreRect.HasValue Then Return _PreRect.Value
        Try
            If _Anchor IsNot Nothing AndAlso FrmMain IsNot Nothing Then
                Dim PtBtn As Point = _Anchor.TransformToAncestor(FrmMain).Transform(New Point(0, 0))
                Dim PtSelf As Point = Me.TransformToAncestor(FrmMain).Transform(New Point(0, 0))
                Return New Rect(PtBtn.X - PtSelf.X, PtBtn.Y - PtSelf.Y,
                                Math.Max(1, _Anchor.ActualWidth), Math.Max(1, _Anchor.ActualHeight))
            End If
        Catch ex As Exception
            Logger.Warn(ex, "计算皮肤浮层起点失败")
        End Try
        Return New Rect(Math.Max(0, (ActualWidth - _DlgW) / 2), Math.Max(0, ActualHeight / 2 - 12), _DlgW, 24)
    End Function

    Public Sub CloseDialog()
        Try
            If _Closing Then Return
            _Closing = True
            If AniControlEnabled <> 0 Then
                FinishAndRemove()
                Return
            End If
            AniStop("MySkinCapeDialog " & Uuid)
            AniStart({
                AaOpacity(PanDim, -PanDim.Opacity, CloseTime,, New AniEaseInFluent(AniEasePower.Weak)),
                AaDouble(Sub(i As Object) OnMorphDelta(CDbl(i)), -1, CloseTime, CloseDelay, New AniEaseInoutFluent(AniEasePower.Weak)),
                AaCode(AddressOf PostFinish,, True)
            }, "MySkinCapeDialog " & Uuid)
        Catch ex As Exception
            Logger.Warn(ex, "收起皮肤浮层失败")
            FinishAndRemove()
        End Try
    End Sub

    Private Sub PostFinish()
        Try
            Dim MyGeneration As Integer = _Generation
            Dispatcher.BeginInvoke(New Action(
                Sub()
                    If MyGeneration <> _Generation Then Return
                    FinishAndRemove()
                End Sub), DispatcherPriority.Background)
        Catch ex As Exception
            Logger.Warn(ex, "安排皮肤浮层收尾失败")
            FinishAndRemove()
        End Try
    End Sub

    Private Sub FinishAndRemove()
        Try
            If _Anchor IsNot Nothing Then _Anchor.Opacity = 1
            GhostIcon.Visibility = Visibility.Collapsed
            GhostIcon.Source = Nothing
            _HasGhost = False
            PanFrame.Visibility = Visibility.Collapsed
            If Me.Parent IsNot Nothing Then FrmMain.ClearOverlay()
        Catch ex As Exception
            Logger.Warn(ex, "清理皮肤浮层失败")
        End Try
    End Sub

#End Region

#Region "页签"

    Private Sub SwitchPage(Index As Integer)
        If _Page = Index Then Return
        _Page = Index
        ApplyTabVisual(Index)

        Dim ShowPage As Grid = If(Index = 0, PanSkinPage, PanCapePage)
        Dim HidePage As Grid = If(Index = 0, PanCapePage, PanSkinPage)

        If AniControlEnabled <> 0 Then
            HidePage.Visibility = Visibility.Collapsed
            ShowPage.Visibility = Visibility.Visible
            ShowPage.Opacity = 1
            ShowPage.RenderTransform = New TranslateTransform(0, 0)
            Return
        End If

        '旧内容淡出并右移一点，新内容从左 8px 归位：方向感一致，不左右乱跳
        If TypeOf ShowPage.RenderTransform IsNot TranslateTransform Then ShowPage.RenderTransform = New TranslateTransform(0, 0)
        Dim OutTrans As TranslateTransform = If(TypeOf HidePage.RenderTransform Is TranslateTransform, DirectCast(HidePage.RenderTransform, TranslateTransform), New TranslateTransform(0, 0))
        Dim InTrans As TranslateTransform = DirectCast(ShowPage.RenderTransform, TranslateTransform)

        ShowPage.Visibility = Visibility.Visible
        ShowPage.Opacity = 0
        InTrans.X = -8

        AniStart({
            AaOpacity(HidePage, -HidePage.Opacity, PageOutTime),
            AaDouble(Sub(i As Object) OutTrans.X = OutTrans.X + CDbl(i), 8, PageOutTime),
            AaCode(Sub()
                       HidePage.Visibility = Visibility.Collapsed
                       HidePage.Opacity = 1
                       OutTrans.X = 0
                   End Sub,, True),
            AaOpacity(ShowPage, 1, PageInTime, PageOutTime, New AniEaseOutFluent(AniEasePower.Weak)),
            AaDouble(Sub(i As Object) InTrans.X = Math.Min(0, InTrans.X + CDbl(i)), 8, PageInTime, PageOutTime)
        }, "SkinCapePage " & Uuid)
    End Sub

    Private Sub ApplyTabVisual(Index As Integer, Optional Immediate As Boolean = False)
        TabSkin.Foreground = If(Index = 0, FindResource("BrushText1"), FindResource("BrushText3"))
        TabCape.Foreground = If(Index = 1, FindResource("BrushText1"), FindResource("BrushText3"))

        Dim Target As Double = Index * 58
        If Immediate OrElse AniControlEnabled <> 0 Then
            _TabP = Target
            DirectCast(TabGlider.RenderTransform, TranslateTransform).X = Target
            Return
        End If
        _TabP = DirectCast(TabGlider.RenderTransform, TranslateTransform).X
        AniStart(AaDouble(Sub(i As Object)
                              _TabP = Math.Max(0, Math.Min(58, _TabP + CDbl(i)))
                              DirectCast(TabGlider.RenderTransform, TranslateTransform).X = _TabP
                          End Sub, Target - _TabP, 180,, New AniEaseOutFluent(AniEasePower.Middle)), "SkinCapeTab " & Uuid)
    End Sub

#End Region

#Region "数据"

    ''' <summary>拉一次档案：披风列表、当前皮肤地址、手臂粗细。</summary>
    Private Sub LoadData()
        '非微软账户没有微软档案，但第三方登录（LittleSkin 这类）自己的 /profile 里也带皮肤与披风
        If Not _IsMs Then
            LoadThirdPartyData()
            Return
        End If
        Dim Gen As Integer = _Generation
        Dim CacheKey As String = _ProfileCacheKey
        Dim HadCache As Boolean = _MsCacheEntryLoaded
        Dim FallbackSkin As String = _FallbackSkin
        RunInNewThread(
        Sub()
            Try
                Dim Fetched As String = ModSkinApi.GetProfileJson()
                Dim FreshName As String = ModSkinApi.GetProfileName(Fetched)
                Dim Profile As String = Fetched
                If String.IsNullOrWhiteSpace(FreshName) Then
                    '接口没拿到有效档案：已经用缓存铺过界面就保持原样，不打扰用户
                    If HadCache Then Return
                    Dim LegacyProfile As String = Settings.Get(Of String)("CacheMsV2ProfileJson")
                    If Not String.IsNullOrWhiteSpace(LegacyProfile) Then
                        Dim CurrentUuid As String = Settings.Get(Of String)("CacheMsV2Uuid")
                        Dim SameAccount As Boolean
                        If NormalizeUuid(CurrentUuid) <> "" Then
                            SameAccount = ProfileMatchesUuid(LegacyProfile, CurrentUuid)
                        Else
                            SameAccount = String.Equals(ModSkinApi.GetProfileName(LegacyProfile),
                                                        Settings.Get(Of String)("CacheMsV2Name"), StringComparison.OrdinalIgnoreCase)
                        End If
                        If SameAccount Then Profile = LegacyProfile
                    End If
                    FreshName = ModSkinApi.GetProfileName(Profile)
                    If FreshName = "" Then FreshName = Settings.Get(Of String)("CacheMsV2Name")
                Else
                    '每次打开都获取最新档案；有变化才写回永久缓存，没变化不产生额外写入
                    WriteMsProfileCache(CacheKey, FreshName, Profile)
                End If
                If String.IsNullOrWhiteSpace(Profile) Then
                    RunInUi(Sub()
                                If Gen <> _Generation Then Return
                                If String.IsNullOrWhiteSpace(_DisplayedName) Then LabModelType.Text = "读取失败"
                            End Sub)
                    Return
                End If

                Dim SkinUrl As String = McSkinGetAddressFromProfile(Profile)
                Dim SkinFile As String = ""
                If Not String.IsNullOrWhiteSpace(SkinUrl) Then
                    Try
                        SkinFile = McSkinDownload(SkinUrl)
                    Catch ex As Exception
                        Logger.Warn(ex, "下载当前皮肤失败")
                    End Try
                End If
                '正版档案里没皮肤（或者根本登不上正版）：退回本地那张，模型至少是当前账户的样子
                If String.IsNullOrWhiteSpace(SkinFile) Then SkinFile = FallbackSkin
                Dim Capes As List(Of ModSkinApi.CapeInfo) = ModSkinApi.ParseCapes(Profile)
                Dim Slim As Boolean = ParseSlimFromProfile(Profile)
                RunInUi(Sub()
                            If Gen <> _Generation Then Return
                            ApplyMsData(FreshName, Profile, SkinUrl, SkinFile, Capes, Slim)
                        End Sub)
            Catch ex As Exception
                Logger.Error(ex, "读取皮肤与披风失败")
                If Not HadCache Then
                    RunInUi(Sub()
                                If Gen <> _Generation Then Return
                                If String.IsNullOrWhiteSpace(_DisplayedName) Then LabModelType.Text = "读取失败"
                            End Sub)
                End If
            End Try
        End Sub, "Skin Cape Load")
    End Sub

    Private Shared Function ParseSlimFromProfile(Profile As String) As Boolean
        Dim Slim As Boolean = False
        Try
            Dim Root = Profile.DeserializeJson()
            If Root IsNot Nothing AndAlso Root("skins") IsNot Nothing Then
                For Each Node In Root("skins")
                    If String.Equals(If(Node("state")?.ToString, ""), "ACTIVE", StringComparison.OrdinalIgnoreCase) Then
                        Dim ModelName As String = If(Node("metadata")?("model")?.ToString, "").Trim
                        Slim = String.Equals(ModelName, "slim", StringComparison.OrdinalIgnoreCase)
                        Exit For
                    End If
                Next
            End If
        Catch ex As Exception
        End Try
        Return Slim
    End Function

    ''' <summary>
    ''' 第三方登录（Authlib-Injector，例如 LittleSkin）与统一通行证：
    ''' 它们自己的档案接口里同样带皮肤与披风，只是地址与令牌不同。
    ''' 拿不到就退回本地那张皮肤，界面照常能用。
    ''' </summary>
    Private Sub LoadThirdPartyData()
        RunInNewThread(
        Sub()
            Try
                Dim AccountType As McLoginType = CurrentAccountType()
                Dim Uuid As String = ""
                Dim TypeName As String = ""
                Select Case AccountType
                    Case McLoginType.Auth
                        Uuid = Settings.Get(Of String)("CacheAuthUuid")
                        TypeName = "Auth"
                    Case McLoginType.Nide
                        Uuid = Settings.Get(Of String)("CacheNideUuid")
                        TypeName = "Nide"
                    Case Else
                        '离线账户没有服务器可问，只用本地皮肤
                        RunInUi(Sub() ApplyData("", _FallbackSkin, New List(Of ModSkinApi.CapeInfo), False))
                        Return
                End Select

                Dim SkinFile As String = ""
                If Not String.IsNullOrWhiteSpace(Uuid) Then
                    '皮肤：优先用档案里那条，失败就用本地缓存的那张
                    Try
                        Dim SkinUrl As String = McSkinGetAddress(Uuid, TypeName)
                        If Not String.IsNullOrWhiteSpace(SkinUrl) Then SkinFile = McSkinDownload(SkinUrl)
                    Catch ex As Exception
                        Logger.Info($"读取第三方皮肤失败（{TypeName}）：{ex.Message}")
                    End Try
                End If
                If String.IsNullOrWhiteSpace(SkinFile) Then SkinFile = _FallbackSkin

                '披风：第三方皮肤站支持就用，没有就空着
                Dim CapeFile As String = ""
                If Not String.IsNullOrWhiteSpace(Uuid) Then
                    Try
                        Dim CapeUrl As String = McSkinGetCapeAddress(Uuid, TypeName)
                        If Not String.IsNullOrWhiteSpace(CapeUrl) Then CapeFile = CapeUrl
                    Catch ex As Exception
                        Logger.Info($"读取第三方披风失败（{TypeName}）：{ex.Message}")
                    End Try
                End If
                _CapeUrl = CapeFile

                RunInUi(Sub() ApplyData("", SkinFile, New List(Of ModSkinApi.CapeInfo), False))
            Catch ex As Exception
                Logger.Warn(ex, "读取第三方角色资料失败")
                RunInUi(Sub() ApplyData("", _FallbackSkin, New List(Of ModSkinApi.CapeInfo), False))
            End Try
        End Sub, "Skin Third Party")
    End Sub

    ''' <summary>当前生效的账户类型（账户池优先，其次登录方式）。</summary>
    Private Function CurrentAccountType() As McLoginType
        Try
            Dim Ref = AccountPool.GetVersionAccount()
            If Ref IsNot Nothing Then Return Ref.Type
        Catch ex As Exception
        End Try
        Try
            Return Settings.Get(Of McLoginType)("LoginType")
        Catch ex As Exception
            Return McLoginType.Legacy
        End Try
    End Function

    Private Sub ApplyData(Profile As String, SkinFile As String, Capes As List(Of ModSkinApi.CapeInfo), Slim As Boolean)
        Try
            _ProfileJson = Profile
            _Capes = If(Capes, New List(Of ModSkinApi.CapeInfo))
            '用户手动选过就以他选的为准：档案里那份只是默认值
            Dim Remembered As Boolean? = LoadSlimChoice()
            If Remembered.HasValue Then Slim = Remembered.Value
            _Slim = Slim
            Model.Slim = Slim
            ApplySlimVisual()

            SetDisplayedName(Settings.Get(Of String)("CacheMsV2Name"), False)

            If Not String.IsNullOrWhiteSpace(SkinFile) AndAlso
               Not String.Equals(SkinFile, _SkinUrl, StringComparison.OrdinalIgnoreCase) Then
                Try
                    Dim Bmp As New MyBitmap(SkinFile)
                    Model.SetSkin(Bmp)
                    _SkinUrl = SkinFile
                Catch ex As Exception
                    Logger.Warn(ex, "加载皮肤贴图失败")
                End Try
            End If

            '当前披风贴到模型上。第三方登录没有披风列表，只有一条地址，这里不要把它覆盖掉。
            If _Capes.Count > 0 Then
                Dim Active As ModSkinApi.CapeInfo = FindActiveCape(_Capes)
                _CapeUrl = If(Active Is Nothing, "", Active.Url)
            End If
            ApplyCapeToModel(_CapeUrl)

            _CapeListSignature = CapeListSignature(_Capes)
            RefreshCapeList()
        Catch ex As Exception
            Logger.Warn(ex, "应用皮肤与披风数据失败")
        End Try
    End Sub

    ''' <summary>应用正版账户后台取到的最新档案：只有名字、皮肤、披风真的变了才动界面。</summary>
    Private Sub ApplyMsData(FreshName As String, Profile As String, SkinUrl As String,
                            SkinFile As String, Capes As List(Of ModSkinApi.CapeInfo), Slim As Boolean)
        Try
            _ProfileJson = Profile
            _SkinRemoteUrl = If(SkinUrl, "").Trim

            Dim Remembered As Boolean? = LoadSlimChoice()
            If Remembered.HasValue Then Slim = Remembered.Value
            _Slim = Slim
            Model.Slim = Slim
            ApplySlimVisual()

            SetDisplayedName(FreshName, True)

            If Not String.IsNullOrWhiteSpace(SkinFile) AndAlso
               Not String.Equals(SkinFile, _SkinUrl, StringComparison.OrdinalIgnoreCase) Then
                Try
                    Dim Bmp As New MyBitmap(SkinFile)
                    Model.SetSkin(Bmp)
                    _SkinUrl = SkinFile
                Catch ex As Exception
                    Logger.Warn(ex, "加载皮肤贴图失败")
                End Try
            End If

            Dim SafeCapes As List(Of ModSkinApi.CapeInfo) = If(Capes, New List(Of ModSkinApi.CapeInfo))
            Dim NewSig As String = CapeListSignature(SafeCapes)
            If Not String.Equals(NewSig, _CapeListSignature, StringComparison.Ordinal) Then
                _Capes = SafeCapes
                _CapeListSignature = NewSig
                SwapCapeList(True)
            End If

            Dim Active As ModSkinApi.CapeInfo = FindActiveCape(_Capes)
            _CapeUrl = If(Active Is Nothing, "", Active.Url)
            ApplyCapeToModel(_CapeUrl)
        Catch ex As Exception
            Logger.Warn(ex, "应用正版皮肤与披风数据失败")
        End Try
    End Sub

    ''' <summary>更新右栏角色名；名字和当前一致时什么都不做，有变化时做一次柔和的淡出淡入。</summary>
    Private Sub SetDisplayedName(RawName As String, Animate As Boolean)
        Dim Clean As String = If(RawName, "").Trim
        If Clean = "" AndAlso Not String.IsNullOrWhiteSpace(_DisplayedName) Then Clean = _DisplayedName
        If Clean = "" Then Clean = Settings.Get(Of String)("CacheMsV2Name")
        If Clean = "" AndAlso Not String.IsNullOrWhiteSpace(_FallbackName) Then Clean = _FallbackName
        Dim TargetText As String = If(String.IsNullOrWhiteSpace(Clean), "未登录", Clean)
        If String.Equals(Clean, _DisplayedName, StringComparison.Ordinal) AndAlso
           String.Equals(LabModelType.Text, TargetText, StringComparison.Ordinal) Then Return
        _DisplayedName = Clean
        FadeSwapText(LabModelType, TargetText, Animate)
    End Sub

    Private Sub FadeSwapText(Target As TextBlock, NewText As String, Animate As Boolean)
        Target.BeginAnimation(OpacityProperty, Nothing)
        If Not Animate OrElse AniControlEnabled <> 0 OrElse Not IsLoaded OrElse _Closing Then
            Target.Opacity = 1
            Target.Text = NewText
            Return
        End If
        Dim Gen As Integer = _Generation
        Dim FromOpacity As Double = If(Target.Opacity > 0, Target.Opacity, 1)
        Dim OutAnim As New DoubleAnimation(FromOpacity, 0, New Duration(TimeSpan.FromMilliseconds(90)))
        OutAnim.FillBehavior = FillBehavior.HoldEnd
        OutAnim.EasingFunction = New CubicEase With {.EasingMode = EasingMode.EaseIn}
        AddHandler OutAnim.Completed, Sub()
                                      If Gen <> _Generation OrElse _Closing Then Return
                                      Target.BeginAnimation(OpacityProperty, Nothing)
                                      Target.Text = NewText
                                      Target.Opacity = 0
                                      Dim InAnim As New DoubleAnimation(0, 1, New Duration(TimeSpan.FromMilliseconds(170)))
                                      InAnim.FillBehavior = FillBehavior.HoldEnd
                                      InAnim.EasingFunction = New CubicEase With {.EasingMode = EasingMode.EaseOut}
                                      Target.BeginAnimation(OpacityProperty, InAnim)
                                  End Sub
        Target.BeginAnimation(OpacityProperty, OutAnim)
    End Sub

    ''' <summary>后台档案里的披风列表与当前列表不同时，用一次很短的淡出淡入换掉，避免列表硬切。</summary>
    Private Sub SwapCapeList(Animate As Boolean)
        If Not Animate OrElse AniControlEnabled <> 0 OrElse Not IsLoaded OrElse _Closing OrElse
           PanCapePage.Visibility <> Visibility.Visible Then
            PanCapeList.BeginAnimation(OpacityProperty, Nothing)
            PanCapeList.Opacity = 1
            RefreshCapeList()
            Return
        End If
        Dim Gen As Integer = _Generation
        Dim FromOpacity As Double = If(PanCapeList.Opacity > 0, PanCapeList.Opacity, 1)
        PanCapeList.BeginAnimation(OpacityProperty, Nothing)
        Dim OutAnim As New DoubleAnimation(FromOpacity, 0, New Duration(TimeSpan.FromMilliseconds(90)))
        OutAnim.FillBehavior = FillBehavior.HoldEnd
        OutAnim.EasingFunction = New CubicEase With {.EasingMode = EasingMode.EaseIn}
        AddHandler OutAnim.Completed, Sub()
                                      If Gen <> _Generation OrElse _Closing Then Return
                                      PanCapeList.BeginAnimation(OpacityProperty, Nothing)
                                      RefreshCapeList()
                                      PanCapeList.Opacity = 0
                                      Dim InAnim As New DoubleAnimation(0, 1, New Duration(TimeSpan.FromMilliseconds(160)))
                                      InAnim.FillBehavior = FillBehavior.HoldEnd
                                      InAnim.EasingFunction = New CubicEase With {.EasingMode = EasingMode.EaseOut}
                                      PanCapeList.BeginAnimation(OpacityProperty, InAnim)
                                  End Sub
        PanCapeList.BeginAnimation(OpacityProperty, OutAnim)
    End Sub

    Private Shared Function FindActiveCape(Capes As List(Of ModSkinApi.CapeInfo)) As ModSkinApi.CapeInfo
        If Capes Is Nothing Then Return Nothing
        For Each Cape In Capes
            If Cape IsNot Nothing AndAlso Cape.Active Then Return Cape
        Next
        Return Nothing
    End Function

    Private Shared Function CapeListSignature(Capes As List(Of ModSkinApi.CapeInfo)) As String
        If Capes Is Nothing OrElse Capes.Count = 0 Then Return ""
        Dim Parts As New List(Of String)
        For Each Cape In Capes
            If Cape Is Nothing Then Continue For
            Parts.Add(If(Cape.Id, "") & "|" & If(Cape.Url, "") & "|" & If(Cape.Active, "1", "0") & "|" & If(Cape.Name, ""))
        Next
        Return String.Join(ControlChars.Lf, Parts)
    End Function

    ''' <summary>把某个地址的披风贴到 3D 模型上（空串 = 不显示披风）。本地有缓存就直接贴，不重建、不闪。</summary>
    Private Sub ApplyCapeToModel(Url As String)
        Try
            Url = If(Url, "").Trim()
            If _CapeModelReady AndAlso String.Equals(Url, _AppliedCapeUrl, StringComparison.OrdinalIgnoreCase) Then Return
            If Url = "" Then
                Model.SetCape(Nothing)
                _AppliedCapeUrl = ""
                _CapeModelReady = True
                _CapeDownloadingUrl = ""
                Return
            End If
            Dim Cached As BitmapSource = TryReadCachedCapeImage(Url)
            If Cached IsNot Nothing Then
                Model.SetCape(Cached)
                _AppliedCapeUrl = Url
                _CapeModelReady = True
                _CapeDownloadingUrl = ""
                Return
            End If
            If String.Equals(_CapeDownloadingUrl, Url, StringComparison.OrdinalIgnoreCase) Then Return
            _CapeDownloadingUrl = Url
            Dim Gen As Integer = _Generation
            RunInNewThread(
            Sub()
                Try
                    Dim Source As BitmapSource = DownloadCapeImage(Url)
                    RunInUi(Sub()
                                If Gen <> _Generation Then Return
                                If Not String.Equals(_CapeDownloadingUrl, Url, StringComparison.OrdinalIgnoreCase) Then Return
                                _CapeDownloadingUrl = ""
                                If Source IsNot Nothing AndAlso String.Equals(_CapeUrl, Url, StringComparison.OrdinalIgnoreCase) Then
                                    Model.SetCape(Source)
                                    _AppliedCapeUrl = Url
                                    _CapeModelReady = True
                                End If
                            End Sub)
                Catch ex As Exception
                    Logger.Warn(ex, "加载披风贴图失败")
                    RunInUi(Sub()
                                If Gen = _Generation AndAlso String.Equals(_CapeDownloadingUrl, Url, StringComparison.OrdinalIgnoreCase) Then
                                    _CapeDownloadingUrl = ""
                                End If
                            End Sub)
                End Try
            End Sub, "Cape Model")
        Catch ex As Exception
            Logger.Warn(ex, "应用披风到模型失败")
        End Try
    End Sub

    Private Shared Function CachedCapeFile(Url As String) As String
        Try
            If String.IsNullOrWhiteSpace(Url) Then Return ""
            Dim File As String = PathCache & "Cape\" & Url.GetStableHashCode() & ".png"
            If FileUtils.Exists(File) Then Return File
        Catch ex As Exception
        End Try
        Return ""
    End Function

    Private Shared Function TryReadCachedCapeImage(Url As String) As BitmapSource
        Try
            Dim File As String = CachedCapeFile(Url)
            If String.IsNullOrWhiteSpace(File) Then Return Nothing
            Return New MyBitmap(File)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Private Function DownloadCapeImage(Url As String) As BitmapSource
        Try
            If String.IsNullOrWhiteSpace(Url) Then Return Nothing
            Dim Dir As String = PathCache & "Cape\"
            If Not DirectoryUtils.Exists(Dir) Then DirectoryUtils.Create(Dir)
            Dim File As String = Dir & Url.GetStableHashCode() & ".png"
            If Not FileUtils.Exists(File) Then
                NetDownloadByClient(Url, File & ".YQLDownloading")
                FileUtils.Move(File & ".YQLDownloading", File)
            End If
            Dim Bmp As New MyBitmap(File)
            Return Bmp
        Catch ex As Exception
            Logger.Warn(ex, "下载披风贴图失败")
            Return Nothing
        End Try
    End Function

#Region "正版皮肤详情永久缓存"

    Private Class MsProfileCacheEntry
        Public Name As String = ""
        Public ProfileJson As String = ""
    End Class

    Private Shared ReadOnly MsCacheWriteLock As New Object

    Private Shared Function NormalizeUuid(Value As String) As String
        Return If(Value, "").Trim().Replace("-", "").ToLowerInvariant()
    End Function

    Private Shared Function BuildMsCacheKey(Uuid As String, Name As String) As String
        Dim CleanUuid As String = NormalizeUuid(Uuid)
        If CleanUuid <> "" Then Return "u_" & CleanUuid
        Dim CleanName As String = If(Name, "").Trim().ToLowerInvariant()
        If CleanName <> "" Then Return "n_" & CleanName.GetStableHashCode().ToString("X8")
        Return ""
    End Function

    Private Shared Function ProfileMatchesUuid(Profile As String, Uuid As String) As Boolean
        Try
            Dim Want As String = NormalizeUuid(Uuid)
            If Want = "" Then Return False
            Dim Root = Profile.DeserializeJson()
            If Root Is Nothing Then Return False
            Dim Got As String = NormalizeUuid(If(Root("id")?.ToString, ""))
            Return Got <> "" AndAlso String.Equals(Got, Want, StringComparison.OrdinalIgnoreCase)
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Function LoadMsProfileCache() As MsProfileCacheEntry
        Try
            If String.IsNullOrWhiteSpace(_ProfileCacheKey) Then Return Nothing
            Dim File As String = PathCache & "MsProfile\" & _ProfileCacheKey & ".json"
            If FileUtils.Exists(File) Then
                Try
                    Dim Node = IO.File.ReadAllText(File).DeserializeJson()
                    If Node IsNot Nothing Then
                        Dim Profile As String = If(Node("profile")?.ToString, "")
                        If Not String.IsNullOrWhiteSpace(Profile) Then
                            Dim Name As String = If(Node("name")?.ToString, "").Trim
                            If Name = "" Then Name = ModSkinApi.GetProfileName(Profile)
                            Return New MsProfileCacheEntry With {.Name = Name, .ProfileJson = Profile}
                        End If
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "读取正版皮肤详情缓存失败")
                End Try
            End If
            '旧版只有设置里的全局档案：首次把它迁成按账户永久保存，之后不再依赖设置里的那份
            Dim LegacyProfile As String = Settings.Get(Of String)("CacheMsV2ProfileJson")
            Dim CurrentUuid As String = Settings.Get(Of String)("CacheMsV2Uuid")
            Dim LegacyOk As Boolean = False
            If Not String.IsNullOrWhiteSpace(LegacyProfile) Then
                If NormalizeUuid(CurrentUuid) <> "" Then
                    LegacyOk = ProfileMatchesUuid(LegacyProfile, CurrentUuid)
                Else
                    Try
                        Dim Root = LegacyProfile.DeserializeJson()
                        LegacyOk = Root IsNot Nothing AndAlso
                                   String.Equals(If(Root("name")?.ToString, ""), If(_LockedName, ""), StringComparison.OrdinalIgnoreCase)
                    Catch ex As Exception
                    End Try
                End If
            End If
            If LegacyOk Then
                Dim LegacyName As String = Settings.Get(Of String)("CacheMsV2Name")
                If String.IsNullOrWhiteSpace(LegacyName) Then LegacyName = ModSkinApi.GetProfileName(LegacyProfile)
                Dim Entry As New MsProfileCacheEntry With {.Name = LegacyName, .ProfileJson = LegacyProfile}
                WriteMsProfileCache(_ProfileCacheKey, LegacyName, LegacyProfile)
                Return Entry
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取正版皮肤详情缓存失败")
        End Try
        Return Nothing
    End Function

    ''' <summary>写入正版皮肤详情永久缓存（无过期时间）；内容没变就不写盘。</summary>
    Private Shared Sub WriteMsProfileCache(CacheKey As String, Name As String, Profile As String)
        Try
            SyncLock MsCacheWriteLock
                If String.IsNullOrWhiteSpace(CacheKey) OrElse String.IsNullOrWhiteSpace(Profile) Then Return
                Dim Dir As String = PathCache & "MsProfile\"
                If Not DirectoryUtils.Exists(Dir) Then DirectoryUtils.Create(Dir)
                Dim File As String = Dir & CacheKey & ".json"
                Dim Node As New JObject(
                    New JProperty("name", If(Name, "").Trim),
                    New JProperty("profile", Profile))
                Dim Text As String = Node.ToString(0)
                Try
                    If FileUtils.Exists(File) AndAlso String.Equals(IO.File.ReadAllText(File), Text, StringComparison.Ordinal) Then Return
                Catch ex As Exception
                End Try
                Dim Tmp As String = File & ".tmp"
                IO.File.WriteAllText(Tmp, Text)
                If FileUtils.Exists(File) Then
                    Try
                        IO.File.Replace(Tmp, File, Nothing)
                    Catch ex As Exception
                        IO.File.Copy(Tmp, File, True)
                    End Try
                Else
                    IO.File.Move(Tmp, File)
                End If
                Try
                    If IO.File.Exists(Tmp) Then IO.File.Delete(Tmp)
                Catch ex As Exception
                End Try
            End SyncLock
        Catch ex As Exception
            Logger.Warn(ex, "写入正版皮肤详情缓存失败")
        End Try
    End Sub

#End Region

#End Region

#Region "操作"

    Private Function PickSkinFile()
        If Not _IsMs Then
            Hint("当前账户非微软正版账户，不支持修改皮肤")
            Return False
        End If
        If _Busy Then
            Hint("上一次操作尚未完成，请稍候")
            Return False
        End If
        Try
            Dim File As String = Dialogs.SelectFile("选择皮肤文件", False,
                filter:={({"png", "jpg", "jpeg", "webp"}, "皮肤文件")}).FirstOrDefault()
            If String.IsNullOrWhiteSpace(File) Then Return False
            UploadSkinFile(File)
            Return True
        Catch ex As Exception
            Logger.Warn(ex, "选择皮肤文件失败")
            Return False
        End Try
    End Function

    ''' <summary>校验并上传。校验规则与旧流程一致：64×64 / 64×32、小于 24 KB。</summary>
    Private Sub UploadSkinFile(File As String)
        If _Busy Then
            Hint("上一次操作尚未完成，请稍候")
            Return
        End If
        Try
            If Not FileUtils.Exists(File) Then Return
            Dim Image As New MyBitmap(File)
            If Image.Pic.Width <> 64 OrElse Not (Image.Pic.Height = 32 OrElse Image.Pic.Height = 64) Then
                Hint("皮肤图片尺寸应为 64×64 或 64×32 像素", HintType.Red)
                Return
            End If
            Dim Info = FileUtils.GetInfo(File)
            If Info.Length > 24 * 1024 Then
                Hint("皮肤文件需小于 24 KB，当前文件为 " & Math.Round(Info.Length / 1024, 1) & " KB", HintType.Red)
                Return
            End If

            _Busy = True
            LabUploadState.Text = "正在提交……"
            Dim Slim As Boolean = _Slim
            Dim LockedName As String = _LockedName

            RunInNewThread(
            Sub()
                Try
                    Dim Outcome As ModSkinApi.SkinOpOutcome = ModSkinApi.UploadSkin(File, Slim)
                    If Not Outcome.Ok AndAlso Outcome.NeedRelogin Then
                        RunInUi(Sub() LabUploadState.Text = "登录状态已失效，正在重新登录……")
                        If ModSkinApi.Relogin() Then
                            Outcome = ModSkinApi.UploadSkin(File, Slim)
                        End If
                    End If
                    RunInUi(Sub() FinishUpload(Outcome, LockedName))
                Catch ex As Exception
                    Logger.Error(ex, "上传皮肤失败")
                    RunInUi(Sub()
                                LabUploadState.Text = "提交失败"
                                _Busy = False
                            End Sub)
                End Try
            End Sub, "Skin Upload")
        Catch ex As Exception
            Logger.Warn(ex, "上传皮肤前检查失败")
            _Busy = False
        End Try
    End Sub

    Private Sub FinishUpload(Outcome As ModSkinApi.SkinOpOutcome, LockedName As String)
        Try
            _Busy = False
            If Not Outcome.Ok Then
                LabUploadState.Text = "提交失败：" & Outcome.Message
                Logger.Warn($"上传皮肤被拒绝：{Outcome.Message}")
                Return
            End If
            '打开浮层之后切了账户：这次结果不往当前界面上贴，免得把 A 的皮肤显示成 B 的
            Dim CurrentName As String = Settings.Get(Of String)("CacheMsV2Name")
            If Not String.IsNullOrWhiteSpace(LockedName) AndAlso
               Not String.Equals(CurrentName, LockedName, StringComparison.OrdinalIgnoreCase) Then
                Logger.Info("上传完成时账户已切换，跳过界面刷新")
                Return
            End If
            LabUploadState.Text = "已提交审核，通常在 1 分钟内生效"

            '从返回的档案里取新皮肤地址，刷新模型与账户头像
            Dim NewUrl As String = McSkinGetAddressFromProfile(Outcome.ProfileJson)
            If Not String.IsNullOrWhiteSpace(NewUrl) Then
                _SkinRemoteUrl = NewUrl
                Try
                    '删掉旧缓存，强制按新地址重新下载
                    Dim NewFile As String = McSkinDownload(NewUrl)
                    Dim Bmp As New MyBitmap(NewFile)
                    Model.SetSkin(Bmp)
                    _SkinUrl = NewFile
                    MySkin.ReloadCache(NewUrl)
                Catch ex As Exception
                    Logger.Warn(ex, "刷新新皮肤失败")
                End Try
            End If
            '返回的档案同时刷新永久缓存、角色名与披风列表
            Dim OutcomeName As String = ModSkinApi.GetProfileName(Outcome.ProfileJson)
            If Not String.IsNullOrWhiteSpace(OutcomeName) Then
                _ProfileJson = Outcome.ProfileJson
                SetDisplayedName(OutcomeName, True)
                WriteMsProfileCache(_ProfileCacheKey, OutcomeName, Outcome.ProfileJson)
            End If
            '档案里可能也带了披风变化
            Dim Capes As List(Of ModSkinApi.CapeInfo) = ModSkinApi.ParseCapes(Outcome.ProfileJson)
            If Capes.Count > 0 Then
                _Capes = Capes
                _CapeListSignature = CapeListSignature(_Capes)
                RefreshCapeList()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "处理上传结果失败")
        End Try
    End Sub

    ''' <summary>点披风行：切换。Id 为空串表示取消披风。</summary>
    Private Sub ApplyCape(Id As String)
        If Not _IsMs Then
            Hint("当前账户非微软正版账户，不支持切换披风")
            Return
        End If
        If _Busy Then
            Hint("上一次操作尚未完成，请稍候")
            Return
        End If
        _Busy = True
        LabCapeHint.Text = "正在切换……"
        RunInNewThread(
        Sub()
            Try
                Dim Outcome As ModSkinApi.SkinOpOutcome = ModSkinApi.SetCape(Id)
                If Not Outcome.Ok AndAlso Outcome.NeedRelogin Then
                    If ModSkinApi.Relogin() Then Outcome = ModSkinApi.SetCape(Id)
                End If
                RunInUi(Sub() FinishCape(Outcome, Id))
            Catch ex As Exception
                Logger.Error(ex, "切换披风失败")
                RunInUi(Sub()
                            _Busy = False
                            LabCapeHint.Text = "切换失败"
                        End Sub)
            End Try
        End Sub, "Cape Set")
    End Sub

    Private Sub FinishCape(Outcome As ModSkinApi.SkinOpOutcome, Id As String)
        Try
            _Busy = False
            If Not Outcome.Ok Then
                LabCapeHint.Text = "切换失败：" & Outcome.Message
                Logger.Warn($"切换披风被拒绝：{Outcome.Message}")
                Return
            End If

            Dim Capes As List(Of ModSkinApi.CapeInfo) = ModSkinApi.ParseCapes(Outcome.ProfileJson)
            If Capes.Count > 0 Then _Capes = Capes
            For Each Cape In _Capes
                Cape.Active = String.Equals(Cape.Id, Id, StringComparison.OrdinalIgnoreCase)
            Next
            If String.IsNullOrWhiteSpace(Id) Then
                For Each Cape In _Capes
                    Cape.Active = False
                Next
            End If

            '档案缓存同步：账户头像与下次打开都靠它
            If Not String.IsNullOrWhiteSpace(Outcome.ProfileJson) Then
                _ProfileJson = Outcome.ProfileJson
                Settings.Set("CacheMsV2ProfileJson", Outcome.ProfileJson)
                Dim OutcomeName As String = ModSkinApi.GetProfileName(Outcome.ProfileJson)
                If Not String.IsNullOrWhiteSpace(OutcomeName) Then SetDisplayedName(OutcomeName, True)
                WriteMsProfileCache(_ProfileCacheKey, If(OutcomeName, _DisplayedName), Outcome.ProfileJson)
            End If

            Dim Active As ModSkinApi.CapeInfo = FindActiveCape(_Capes)
            _CapeUrl = If(Active Is Nothing, "", Active.Url)
            _CapeListSignature = CapeListSignature(_Capes)
            ApplyCapeToModel(_CapeUrl)
            RefreshCapeList()
            LabCapeHint.Text = If(Active Is Nothing, "已设为不佩戴披风", "已切换为「" & Active.Name & "」")
        Catch ex As Exception
            Logger.Warn(ex, "处理披风切换结果失败")
        End Try
    End Sub

#End Region

End Class
