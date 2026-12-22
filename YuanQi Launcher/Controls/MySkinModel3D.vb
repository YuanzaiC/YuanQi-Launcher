Imports System.Windows.Media.Animation
Imports System.Windows.Media.Media3D

''' <summary>
''' 可拖动旋转的 Minecraft 角色模型，原生 WPF 3D 实现，不依赖第三方库。
''' <para/>
''' 六个部件按「1 像素 = 1 单位」搭建：脚底 y = -16、头顶 y = +16，整体高 32。
''' 每个面单独从皮肤上裁一块贴上去（Viewbox 用绝对像素、UV 固定 0–1）——
''' 早先给整张皮肤配一个 brush 再靠 UV 取区域，WPF 会按每个面自己的 UV 包围盒去拉伸，
''' 结果每个面都糊上整张贴图，看起来就是一团碎片。
''' <para/>
''' 相机固定不动，拖动只改两个 AxisAngleRotation3D 的角度，不重建网格；
''' 静止时不挂任何逐帧回调，分层窗口下不会持续吃 CPU。
''' </summary>
Public Class MySkinModel3D
    Inherits Grid

#Region "尺寸与布局"

    '头部 8×8×8，身体 8×12×4，四肢 4×12×4（细手臂时手臂宽 3）
    Private Const HeadW As Double = 8
    Private Const HeadH As Double = 8
    Private Const HeadD As Double = 8
    Private Const TorsoW As Double = 8
    Private Const TorsoH As Double = 12
    Private Const TorsoD As Double = 4
    Private Const LimbH As Double = 12
    Private Const LimbD As Double = 4

    '竖直方向：腿 -16..-4，身体 -4..+8，头 +8..+16
    Private Const HeadCY As Double = 12
    Private Const TorsoCY As Double = 2
    Private Const LimbCY As Double = 2
    Private Const LegCY As Double = -10

    ''' <summary>披风贴图里的两片：外侧在 (12,1)，内侧在 (1,1)，各 10×16。</summary>
    Private Const CapeW As Double = 10
    Private Const CapeH As Double = 16

#End Region

#Region "UV 表（64×64 基准，像素坐标）"

    Private Structure FaceUV
        Public X, Y, W, H As Double
    End Structure

    Private Structure BoxUV
        Public Top, Bottom, Right, Front, Left, Back As FaceUV
    End Structure

    Private Shared ReadOnly HeadUV As New BoxUV With {
        .Top = New FaceUV With {.X = 8, .Y = 0, .W = 8, .H = 8},
        .Bottom = New FaceUV With {.X = 16, .Y = 0, .W = 8, .H = 8},
        .Right = New FaceUV With {.X = 0, .Y = 8, .W = 8, .H = 8},
        .Front = New FaceUV With {.X = 8, .Y = 8, .W = 8, .H = 8},
        .Left = New FaceUV With {.X = 16, .Y = 8, .W = 8, .H = 8},
        .Back = New FaceUV With {.X = 24, .Y = 8, .W = 8, .H = 8}}

    Private Shared ReadOnly TorsoUV As New BoxUV With {
        .Top = New FaceUV With {.X = 20, .Y = 16, .W = 8, .H = 4},
        .Bottom = New FaceUV With {.X = 28, .Y = 16, .W = 8, .H = 4},
        .Right = New FaceUV With {.X = 16, .Y = 20, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 20, .Y = 20, .W = 8, .H = 12},
        .Left = New FaceUV With {.X = 28, .Y = 20, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 32, .Y = 20, .W = 8, .H = 12}}

    Private Shared ReadOnly ArmRightUV As New BoxUV With {
        .Top = New FaceUV With {.X = 44, .Y = 16, .W = 4, .H = 4},
        .Bottom = New FaceUV With {.X = 48, .Y = 16, .W = 4, .H = 4},
        .Right = New FaceUV With {.X = 40, .Y = 20, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 44, .Y = 20, .W = 4, .H = 12},
        .Left = New FaceUV With {.X = 48, .Y = 20, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 52, .Y = 20, .W = 4, .H = 12}}

    Private Shared ReadOnly LegRightUV As New BoxUV With {
        .Top = New FaceUV With {.X = 4, .Y = 16, .W = 4, .H = 4},
        .Bottom = New FaceUV With {.X = 8, .Y = 16, .W = 4, .H = 4},
        .Right = New FaceUV With {.X = 0, .Y = 20, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 4, .Y = 20, .W = 4, .H = 12},
        .Left = New FaceUV With {.X = 8, .Y = 20, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 12, .Y = 20, .W = 4, .H = 12}}

    ''' <summary>1.8 之后的皮肤才有独立的左臂左腿，位置在贴图下半张。</summary>
    Private Shared ReadOnly ArmLeftUV As New BoxUV With {
        .Top = New FaceUV With {.X = 36, .Y = 48, .W = 4, .H = 4},
        .Bottom = New FaceUV With {.X = 40, .Y = 48, .W = 4, .H = 4},
        .Right = New FaceUV With {.X = 32, .Y = 52, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 36, .Y = 52, .W = 4, .H = 12},
        .Left = New FaceUV With {.X = 40, .Y = 52, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 44, .Y = 52, .W = 4, .H = 12}}

    ''' <summary>
    ''' 细手臂（Alex）的 UV：手臂只有 3 像素宽，正面/背面/上下都是 3 宽，
    ''' 左右两侧仍然是 4 深。按 4 宽去采样会多取一列（那里通常是透明的），
    ''' 表现就是手臂上一条透明缝。
    ''' </summary>
    Private Shared ReadOnly ArmRightSlimUV As New BoxUV With {
        .Top = New FaceUV With {.X = 44, .Y = 16, .W = 3, .H = 4},
        .Bottom = New FaceUV With {.X = 47, .Y = 16, .W = 3, .H = 4},
        .Right = New FaceUV With {.X = 40, .Y = 20, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 44, .Y = 20, .W = 3, .H = 12},
        .Left = New FaceUV With {.X = 47, .Y = 20, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 51, .Y = 20, .W = 3, .H = 12}}

    Private Shared ReadOnly ArmLeftSlimUV As New BoxUV With {
        .Top = New FaceUV With {.X = 36, .Y = 48, .W = 3, .H = 4},
        .Bottom = New FaceUV With {.X = 39, .Y = 48, .W = 3, .H = 4},
        .Right = New FaceUV With {.X = 32, .Y = 52, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 36, .Y = 52, .W = 3, .H = 12},
        .Left = New FaceUV With {.X = 39, .Y = 52, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 43, .Y = 52, .W = 3, .H = 12}}

    Private Shared ReadOnly LegLeftUV As New BoxUV With {
        .Top = New FaceUV With {.X = 20, .Y = 48, .W = 4, .H = 4},
        .Bottom = New FaceUV With {.X = 24, .Y = 48, .W = 4, .H = 4},
        .Right = New FaceUV With {.X = 16, .Y = 52, .W = 4, .H = 12},
        .Front = New FaceUV With {.X = 20, .Y = 52, .W = 4, .H = 12},
        .Left = New FaceUV With {.X = 24, .Y = 52, .W = 4, .H = 12},
        .Back = New FaceUV With {.X = 28, .Y = 52, .W = 4, .H = 12}}

    ''' <summary>头部第二层（帽子），贴在 8.5 的壳上。</summary>
    Private Shared ReadOnly HatUV As New BoxUV With {
        .Top = New FaceUV With {.X = 40, .Y = 0, .W = 8, .H = 8},
        .Bottom = New FaceUV With {.X = 48, .Y = 0, .W = 8, .H = 8},
        .Right = New FaceUV With {.X = 32, .Y = 8, .W = 8, .H = 8},
        .Front = New FaceUV With {.X = 40, .Y = 8, .W = 8, .H = 8},
        .Left = New FaceUV With {.X = 48, .Y = 8, .W = 8, .H = 8},
        .Back = New FaceUV With {.X = 56, .Y = 8, .W = 8, .H = 8}}

#End Region

#Region "场景"

    Private ReadOnly View As New Viewport3D With {.IsHitTestVisible = False, .ClipToBounds = True}
    Private ReadOnly Group As New Model3DGroup
    Private ReadOnly Root As New ModelVisual3D
    Private ReadOnly Yaw As New AxisAngleRotation3D(New Vector3D(0, 1, 0), 24)
    Private ReadOnly Pitch As New AxisAngleRotation3D(New Vector3D(1, 0, 0), 0)

    Private _Skin As BitmapSource
    Private _Cape As BitmapSource
    Private _Slim As Boolean

    ''' <summary>模型的默认朝向：略微侧一点，比正对镜头耐看。</summary>
    Private Const DefaultYaw As Double = 24
    Private Const PitchLimit As Double = 25

    Public Sub New()
        Background = Brushes.Transparent
        ClipToBounds = True

        Dim Camera As New PerspectiveCamera With {
            .Position = New Point3D(0, 0, 78),
            .LookDirection = New Vector3D(0, 0, -1),
            .UpDirection = New Vector3D(0, 1, 0),
            .FieldOfView = 32,
            .NearPlaneDistance = 1,
            .FarPlaneDistance = 500
        }
        View.Camera = Camera
        Children.Add(View)

        '没有灯光的话 DiffuseMaterial 会渲染成纯黑：用环境光让贴图颜色保持原样
        Group.Children.Add(New AmbientLight(Colors.White))
        Root.Content = Group

        Dim Trans As New Transform3DGroup
        Trans.Children.Add(New RotateTransform3D(Pitch))
        Trans.Children.Add(New RotateTransform3D(Yaw))
        Root.Transform = Trans
        View.Children.Add(Root)

        Rebuild()
    End Sub

#End Region

#Region "对外设置"

    ''' <summary>设置皮肤贴图（64×64 / 64×32 / 128×128 都支持）。传 Nothing 显示 Steve。</summary>
    Public Sub SetSkin(Source As BitmapSource)
        _Skin = Source
        Rebuild()
    End Sub

    ''' <summary>设置披风贴图（64×32 的 cape.png）。传 Nothing 表示不显示披风。</summary>
    Public Sub SetCape(Source As BitmapSource)
        _Cape = Source
        Rebuild()
    End Sub

    ''' <summary>是否细手臂（Alex）。</summary>
    Public Property Slim As Boolean
        Get
            Return _Slim
        End Get
        Set(value As Boolean)
            If _Slim = value Then Return
            _Slim = value
            Rebuild()
        End Set
    End Property

    ''' <summary>回到默认朝向（切换账户、重新打开时调用）。</summary>
    Public Sub ResetView()
        Yaw.BeginAnimation(AxisAngleRotation3D.AngleProperty, Nothing)
        Pitch.BeginAnimation(AxisAngleRotation3D.AngleProperty, Nothing)
        Yaw.Angle = DefaultYaw
        Pitch.Angle = 0
        _SpinSpeed = 0
    End Sub

    
#End Region

#Region "构建"

    Private Sub Rebuild()
        Try
            '保留灯光，其余全清
            While Group.Children.Count > 1
                Group.Children.RemoveAt(Group.Children.Count - 1)
            End While

            Dim Skin As BitmapSource = _Skin
            If Skin Is Nothing Then
                Try
                    Skin = New MyBitmap(PathImage & "Skins/Steve.png")
                Catch ex As Exception
                    Logger.Warn(ex, "3D 皮肤：默认皮肤加载失败")
                    Return
                End Try
            End If

            Dim Scale As Double = Math.Max(1.0, Skin.PixelWidth / 64.0)
            Dim Legacy As Boolean = Skin.PixelHeight < 64 '64×32 的老皮肤没有独立左臂左腿

            '头
            AddBox(HeadUV, 0, HeadCY, 0, HeadW, HeadH, HeadD, Skin, Scale, False)
            '帽子（第二层）：壳稍大一圈，透明部分会露出下面的头
            If Skin.PixelHeight >= 64 Then
                AddBox(HatUV, 0, HeadCY, 0, HeadW + 0.5, HeadH + 0.5, HeadD + 0.5, Skin, Scale, False)
            End If
            '身体
            AddBox(TorsoUV, 0, TorsoCY, 0, TorsoW, TorsoH, TorsoD, Skin, Scale, False)
            '右臂（模型的右侧，屏幕左边）
            '细手臂要用 3 宽的 UV，按 4 宽采样会多取一列透明像，看起来像手臂后头有条透明缝
            Dim ArmW As Double = If(_Slim, 3.0, 4.0)
            Dim RightArmUV As BoxUV = If(_Slim, ArmRightSlimUV, ArmRightUV)
            Dim LeftArmUV As BoxUV = If(_Slim, ArmLeftSlimUV, ArmLeftUV)
            AddBox(RightArmUV, TorsoW / 2 + ArmW / 2, LimbCY, 0, ArmW, LimbH, LimbD, Skin, Scale, False)
            '左臂：老皮肤用右臂镜像
            If Legacy Then
                AddBox(ArmRightUV, -(TorsoW / 2 + ArmW / 2), LimbCY, 0, ArmW, LimbH, LimbD, Skin, Scale, True)
            Else
                AddBox(LeftArmUV, -(TorsoW / 2 + ArmW / 2), LimbCY, 0, ArmW, LimbH, LimbD, Skin, Scale, False)
            End If
            '右腿
            AddBox(LegRightUV, 2, LegCY, 0, 4, LimbH, LimbD, Skin, Scale, False)
            '左腿
            If Legacy Then
                AddBox(LegRightUV, -2, LegCY, 0, 4, LimbH, LimbD, Skin, Scale, True)
            Else
                AddBox(LegLeftUV, -2, LegCY, 0, 4, LimbH, LimbD, Skin, Scale, False)
            End If
            '披风
            If _Cape IsNot Nothing Then AddCape()
        Catch ex As Exception
            Logger.Warn(ex, "3D 皮肤：构建模型失败")
        End Try
    End Sub

    ''' <summary>一个立方体：六个面各贴一块贴图。</summary>
    Private Sub AddBox(UV As BoxUV, CX As Double, CY As Double, CZ As Double,
                       W As Double, H As Double, D As Double,
                       Skin As BitmapSource, Scale As Double, FlipU As Boolean)
        Dim X0 As Double = CX - W / 2, X1 As Double = CX + W / 2
        Dim Y0 As Double = CY - H / 2, Y1 As Double = CY + H / 2
        Dim Z0 As Double = CZ - D / 2, Z1 As Double = CZ + D / 2

        '前（+Z）
        AddFace(UV.Front, Skin, Scale, FlipU,
                New Point3D(X0, Y1, Z1), New Point3D(X1, Y1, Z1), New Point3D(X1, Y0, Z1), New Point3D(X0, Y0, Z1))
        '后（-Z）
        AddFace(UV.Back, Skin, Scale, FlipU,
                New Point3D(X1, Y1, Z0), New Point3D(X0, Y1, Z0), New Point3D(X0, Y0, Z0), New Point3D(X1, Y0, Z0))
        '右（+X）
        AddFace(UV.Right, Skin, Scale, FlipU,
                New Point3D(X1, Y1, Z0), New Point3D(X1, Y1, Z1), New Point3D(X1, Y0, Z1), New Point3D(X1, Y0, Z0))
        '左（-X）
        AddFace(UV.Left, Skin, Scale, FlipU,
                New Point3D(X0, Y1, Z1), New Point3D(X0, Y1, Z0), New Point3D(X0, Y0, Z0), New Point3D(X0, Y0, Z1))
        '顶（+Y）
        AddFace(UV.Top, Skin, Scale, FlipU,
                New Point3D(X0, Y1, Z0), New Point3D(X1, Y1, Z0), New Point3D(X1, Y1, Z1), New Point3D(X0, Y1, Z1))
        '底（-Y）
        AddFace(UV.Bottom, Skin, Scale, FlipU,
                New Point3D(X0, Y0, Z1), New Point3D(X1, Y0, Z1), New Point3D(X1, Y0, Z0), New Point3D(X0, Y0, Z0))
    End Sub

    ''' <summary>
    ''' 贴一个面：从贴图上按绝对像素裁出这一块，UV 固定 0–1。
    ''' <para/>不能给整张皮肤配一个 brush 再靠 UV 取区域——那样 WPF 会按每个面自己的
    ''' UV 包围盒去拉伸 brush，每个面都会被糊上整张贴图。
    ''' <para/>FlipU 用于 64×32 老皮肤的左臂左腿：那两块直接镜像右臂右腿。
    ''' </summary>
    Private Sub AddFace(Face As FaceUV, Skin As BitmapSource, Scale As Double, FlipU As Boolean,
                        P0 As Point3D, P1 As Point3D, P2 As Point3D, P3 As Point3D)
        Dim Mesh As New MeshGeometry3D()
        Mesh.Positions.Add(P0)
        Mesh.Positions.Add(P1)
        Mesh.Positions.Add(P2)
        Mesh.Positions.Add(P3)
        Dim UL As Double = If(FlipU, 1.0, 0.0)
        Dim UR As Double = If(FlipU, 0.0, 1.0)
        Mesh.TextureCoordinates.Add(New Point(UL, 0))
        Mesh.TextureCoordinates.Add(New Point(UR, 0))
        Mesh.TextureCoordinates.Add(New Point(UR, 1))
        Mesh.TextureCoordinates.Add(New Point(UL, 1))
        Mesh.TriangleIndices.Add(0)
        Mesh.TriangleIndices.Add(1)
        Mesh.TriangleIndices.Add(2)
        Mesh.TriangleIndices.Add(0)
        Mesh.TriangleIndices.Add(2)
        Mesh.TriangleIndices.Add(3)

        '先把这一面裁出来、按最近邻放大再当纹理：
        '3D 的纹理采样永远是线性的，纹理本身不够大就必然糊，边缘还会插值到外面那圈透明像素上。
        Dim Tile As BitmapSource = CropAndUpscale(Skin, Face, Scale, TextureUpscale)
        If Tile Is Nothing Then Return
        '整面全透明就不建：透明材质照样会写深度，会把后面的部件挡出一圈「描边」。
        '帽子层大部分区域是空的，不跳过就正好是一整圈透明边框。
        If IsFullyTransparent(Tile) Then Return
        Dim Brush As New ImageBrush(Tile) With {
            .ViewboxUnits = BrushMappingMode.Absolute,
            .Viewbox = New Rect(0, 0, Tile.PixelWidth, Tile.PixelHeight),
            .Stretch = Stretch.Fill
        }
        Brush.Freeze()
        Dim Material As New DiffuseMaterial(Brush)
        Material.Freeze()

        Dim Model As New GeometryModel3D(Mesh, Material)
        Model.BackMaterial = Material
        Group.Children.Add(Model)
    End Sub

    ''' <summary>纹理放大倍数：模型在屏幕上约 400 像素高、32 个单位，1 个单位约 12 像素，放大 16 倍足够锐利。</summary>
    Private Const TextureUpscale As Integer = 16

    ''' <summary>
    ''' 从皮肤上裁一块，再按最近邻放大 <paramref name="Factor"/> 倍。
    ''' <para/>不能靠 RenderOptions.SetBitmapScalingMode——它对 DrawingVisual 和 3D 纹理都不生效，
    ''' 画出来仍然是双线性。这里直接按像素复制。
    ''' <para/>源图可能是 Indexed8（1 字节/像素），必须先统一转成 Bgra32 再按 4 字节读，否则整幅错位。
    ''' </summary>
    Private Shared Function CropAndUpscale(Skin As BitmapSource, Face As FaceUV, Scale As Double, Factor As Integer) As BitmapSource
        Dim Src As BitmapSource = Skin
        If Src.Format <> PixelFormats.Bgra32 Then
            Dim Conv As New FormatConvertedBitmap(Src, PixelFormats.Bgra32, Nothing, 0)
            Conv.Freeze()
            Src = Conv
        End If

        Dim SX As Integer = CInt(Math.Round(Face.X * Scale))
        Dim SY As Integer = CInt(Math.Round(Face.Y * Scale))
        Dim SW As Integer = Math.Max(1, CInt(Math.Round(Face.W * Scale)))
        Dim SH As Integer = Math.Max(1, CInt(Math.Round(Face.H * Scale)))
        '裁切范围不能越界，否则 CopyPixels 会抛
        If SX < 0 Then SX = 0
        If SY < 0 Then SY = 0
        If SX + SW > Src.PixelWidth Then SW = Src.PixelWidth - SX
        If SY + SH > Src.PixelHeight Then SH = Src.PixelHeight - SY
        If SW <= 0 OrElse SH <= 0 Then Return Src

        Dim SrcStride As Integer = Src.PixelWidth * 4
        Dim SrcPixels(SrcStride * Src.PixelHeight - 1) As Byte
        Src.CopyPixels(SrcPixels, SrcStride, 0)

        Dim DW As Integer = SW * Factor
        Dim DH As Integer = SH * Factor
        Dim DstStride As Integer = DW * 4
        Dim Dst(DstStride * DH - 1) As Byte
        For Y As Integer = 0 To DH - 1
            Dim SrcY As Integer = SY + Y \ Factor
            Dim RowBase As Integer = SrcY * SrcStride
            Dim DstRow As Integer = Y * DstStride
            For X As Integer = 0 To DW - 1
                Dim SI As Integer = RowBase + (SX + X \ Factor) * 4
                Dim DI As Integer = DstRow + X * 4
                Dst(DI) = SrcPixels(SI)
                Dst(DI + 1) = SrcPixels(SI + 1)
                Dst(DI + 2) = SrcPixels(SI + 2)
                Dst(DI + 3) = SrcPixels(SI + 3)
            Next
        Next
        Dim Result As BitmapSource = BitmapSource.Create(DW, DH, 96, 96, PixelFormats.Pbgra32, Nothing, Dst, DstStride)
        Result.Freeze()
        Return Result
    End Function

    ''' <summary>
    ''' 这一面是不是整块全透明。
    ''' <para/>透明面在 WPF 3D 里依然参与深度写入，会把后面的部件挡掉，
    ''' 表现出来就是轮廓外多一圈底色描边。帽子层绝大多数区域本来就是空的，必须跳过。
    ''' </summary>
    Private Shared Function IsFullyTransparent(Tile As BitmapSource) As Boolean
        Try
            Dim Stride As Integer = Tile.PixelWidth * 4
            Dim Pixels(Stride * Tile.PixelHeight - 1) As Byte
            Tile.CopyPixels(Pixels, Stride, 0)
            For I As Integer = 3 To Pixels.Length - 1 Step 4
                If Pixels(I) <> 0 Then Return False
            Next
            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 把一块贴图水平镜像。
    ''' <para/>披风的内侧面用 BackMaterial，WPF 会按背面视角再翻一次；
    ''' 而 (1,1) 那块本身是按「贴着背看到的」方向画的，不预翻就成了画面上的反的。
    ''' </summary>
    Private Shared Function FlipHorizontal(Tile As BitmapSource) As BitmapSource
        Try
            Dim Stride As Integer = Tile.PixelWidth * 4
            Dim Pixels(Stride * Tile.PixelHeight - 1) As Byte
            Tile.CopyPixels(Pixels, Stride, 0)
            Dim Dst(Stride * Tile.PixelHeight - 1) As Byte
            For Y As Integer = 0 To Tile.PixelHeight - 1
                Dim Row As Integer = Y * Stride
                For X As Integer = 0 To Tile.PixelWidth - 1
                    Dim SI As Integer = Row + X * 4
                    Dim DI As Integer = Row + (Tile.PixelWidth - 1 - X) * 4
                    Dst(DI) = Pixels(SI)
                    Dst(DI + 1) = Pixels(SI + 1)
                    Dst(DI + 2) = Pixels(SI + 2)
                    Dst(DI + 3) = Pixels(SI + 3)
                Next
            Next
            Dim Result As BitmapSource = BitmapSource.Create(Tile.PixelWidth, Tile.PixelHeight, 96, 96, PixelFormats.Pbgra32, Nothing, Dst, Stride)
            Result.Freeze()
            Return Result
        Catch ex As Exception
            Logger.Warn(ex, "3D 皮肤：披风镜像失败")
            Return Tile
        End Try
    End Function

    ''' <summary>披风底边向后扬起多少（单位与皮肤像素一致）：像被风轻轻带起来。</summary>
    Private Const CapeFlare As Double = 2.6
    ''' <summary>披风厚度：内外两片之间的间隙。</summary>
    Private Const CapeThickness As Double = 0.35

    ''' <summary>
    ''' 披风：身体背后一整片 10×16 的薄板，整体向后倾一个角度，内外两片留一点厚度。
    ''' <para/>外侧（从背后看）用 (1,1)，内侧（贴着背）用 (12,1)。
    ''' </summary>
    Private Sub AddCape()
        Try
            Dim Cape As BitmapSource = _Cape
            '披风底边到膝盖附近，顶边与肩膀齐
            Dim Y1 As Double = TorsoCY + TorsoH / 2 - 1
            Dim Y0 As Double = Y1 - CapeH
            Dim ZBack As Double = -TorsoD / 2

            Dim OuterTile As BitmapSource = CropAndUpscale(Cape, New FaceUV With {.X = 1, .Y = 1, .W = CapeW, .H = CapeH}, 1, TextureUpscale)
            Dim InnerTile As BitmapSource = CropAndUpscale(Cape, New FaceUV With {.X = 12, .Y = 1, .W = CapeW, .H = CapeH}, 1, TextureUpscale)
            If OuterTile Is Nothing Then Return
            If IsFullyTransparent(OuterTile) AndAlso IsFullyTransparent(InnerTile) Then Return

            Dim OuterMat As DiffuseMaterial = CapeMaterial(OuterTile)
            Dim InnerMat As DiffuseMaterial = CapeMaterial(InnerTile)

            '外片：靠后一点；内片：贴着背。两片合起来就是那点厚度
            AddCapePlane(OuterMat, Y1, Y0, ZBack - CapeFlare - CapeThickness / 2, ZBack - CapeThickness / 2, True)
            AddCapePlane(InnerMat, Y1, Y0, ZBack - CapeFlare + CapeThickness / 2, ZBack + CapeThickness / 2, False)
        Catch ex As Exception
            Logger.Warn(ex, "3D 皮肤：披风构建失败")
        End Try
    End Sub

    Private Function CapeMaterial(Tile As BitmapSource) As DiffuseMaterial
        Dim Brush As New ImageBrush(Tile) With {
            .ViewboxUnits = BrushMappingMode.Absolute,
            .Viewbox = New Rect(0, 0, Tile.PixelWidth, Tile.PixelHeight),
            .Stretch = Stretch.Fill
        }
        Brush.Freeze()
        Dim Mat As New DiffuseMaterial(Brush)
        Mat.Freeze()
        Return Mat
    End Function

    ''' <summary>
    ''' 一整片披风。上边贴着背，下边往后让开 <see cref="CapeFlare"/>，看上去就是被吹起来的角度。
    ''' <para/><paramref name="FlipU"/>：外片从背后看时世界的 -X 落在屏幕右侧，U 要反过来才不镜像；
    ''' 内片是正面朝向观察者的，U 保持原样。
    ''' </summary>
    Private Sub AddCapePlane(Material As Material, YTop As Double, YBot As Double,
                             ZBot As Double, ZTop As Double, FlipU As Boolean)
        Dim W As Double = CapeW / 2
        Dim Mesh As New MeshGeometry3D()
        Mesh.Positions.Add(New Point3D(-W, YTop, ZTop))
        Mesh.Positions.Add(New Point3D(W, YTop, ZTop))
        Mesh.Positions.Add(New Point3D(W, YBot, ZBot))
        Mesh.Positions.Add(New Point3D(-W, YBot, ZBot))
        Dim UL As Double = If(FlipU, 1.0, 0.0)
        Dim UR As Double = If(FlipU, 0.0, 1.0)
        Mesh.TextureCoordinates.Add(New Point(UL, 0))
        Mesh.TextureCoordinates.Add(New Point(UR, 0))
        Mesh.TextureCoordinates.Add(New Point(UR, 1))
        Mesh.TextureCoordinates.Add(New Point(UL, 1))
        Mesh.TriangleIndices.Add(0)
        Mesh.TriangleIndices.Add(1)
        Mesh.TriangleIndices.Add(2)
        Mesh.TriangleIndices.Add(0)
        Mesh.TriangleIndices.Add(2)
        Mesh.TriangleIndices.Add(3)

        Dim Model As New GeometryModel3D(Mesh, Material) With {.BackMaterial = Material}
        Group.Children.Add(Model)
    End Sub

#End Region

#Region "拖动"

    Private _Dragging As Boolean
    Private _LastPoint As Point
    Private _SpinSpeed As Double

    Protected Overrides Sub OnMouseLeftButtonDown(e As MouseButtonEventArgs)
        MyBase.OnMouseLeftButtonDown(e)
        If e.ButtonState <> MouseButtonState.Pressed Then Return
        _Dragging = True
        _SpinSpeed = 0
        _LastPoint = e.GetPosition(Me)
        '停掉还在跑的惯性动画，否则拖动时角度会被动画抢回去
        Yaw.BeginAnimation(AxisAngleRotation3D.AngleProperty, Nothing)
        Pitch.BeginAnimation(AxisAngleRotation3D.AngleProperty, Nothing)
        CaptureMouse()
        e.Handled = True
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If Not _Dragging Then Return
        Dim Now As Point = e.GetPosition(Me)
        Dim DX As Double = Now.X - _LastPoint.X
        Dim DY As Double = Now.Y - _LastPoint.Y
        _LastPoint = Now

        Yaw.Angle += DX * 0.55
        Pitch.Angle = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch.Angle + DY * 0.35))
        '记录瞬时角速度，松手后用来做惯性
        _SpinSpeed = DX * 0.55
        e.Handled = True
    End Sub

    Protected Overrides Sub OnMouseLeftButtonUp(e As MouseButtonEventArgs)
        MyBase.OnMouseLeftButtonUp(e)
        If Not _Dragging Then Return
        _Dragging = False
        ReleaseMouseCapture()
        e.Handled = True
        StartInertia()
    End Sub

    ''' <summary>松手后按最后一段的角速度继续转一小段，指数缓出到停。</summary>
    Private Sub StartInertia()
        Try
            If AniControlEnabled <> 0 OrElse Math.Abs(_SpinSpeed) < 0.4 Then Return
            Dim Target As Double = Yaw.Angle + _SpinSpeed * 14
            Dim Anim As New DoubleAnimation(Yaw.Angle, Target,
                New Duration(TimeSpan.FromMilliseconds(460))) With {
                .EasingFunction = New CubicEase With {.EasingMode = EasingMode.EaseOut}
            }
            Yaw.BeginAnimation(AxisAngleRotation3D.AngleProperty, Anim)
            _SpinSpeed = 0
        Catch ex As Exception
            Logger.Warn(ex, "3D 皮肤：惯性动画失败")
        End Try
    End Sub

    Protected Overrides Sub OnMouseLeave(e As MouseEventArgs)
        MyBase.OnMouseLeave(e)
        '鼠标拖到控件外面才松手时，MouseLeftButtonUp 可能收不到
        If _Dragging AndAlso e.LeftButton <> MouseButtonState.Pressed Then
            _Dragging = False
            ReleaseMouseCapture()
            StartInertia()
        End If
    End Sub

#End Region

End Class
