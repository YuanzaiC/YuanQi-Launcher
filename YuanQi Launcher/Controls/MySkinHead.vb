''' <summary>
''' 皮肤头像：裁切皮肤图片中的脸部（含头部第二层）显示为圆角方块。
''' 支持 pack:// 内置皮肤与本地皮肤文件，自动识别 64×64 / 128×128 等倍数尺寸。
''' </summary>
Public Class MySkinHead
    Inherits Grid

    Private ReadOnly ImgFace As New Image With {.Stretch = Stretch.Fill, .SnapsToDevicePixels = True, .IsHitTestVisible = False}
    Private ReadOnly ImgHat As New Image With {.Stretch = Stretch.Fill, .SnapsToDevicePixels = True, .IsHitTestVisible = False}

    Private _CornerRadius As Double = 8
    ''' <summary>
    ''' 圆角半径。设为宽度的一半即为圆形头像。
    ''' </summary>
    Public Property CornerRadius As Double
        Get
            Return _CornerRadius
        End Get
        Set(value As Double)
            _CornerRadius = value
            UpdateClip()
        End Set
    End Property

    Public Sub New()
        Width = 44
        Height = 44
        ClipToBounds = True
        '皮肤是像素画：整块控件按整像素对齐，否则父容器尺寸一变（比如账户下拉在长高）
        '圆角裁切就会落在半个像素上，头像看起来会轻轻偏移一下。
        UseLayoutRounding = True
        SnapsToDevicePixels = True
        RenderOptions.SetBitmapScalingMode(ImgFace, BitmapScalingMode.NearestNeighbor)
        RenderOptions.SetBitmapScalingMode(ImgHat, BitmapScalingMode.NearestNeighbor)
        Children.Add(ImgFace)
        Children.Add(ImgHat)
        SetSkin(Nothing)
    End Sub

    Private Sub UpdateClip() Handles Me.SizeChanged
        If ActualWidth <= 0 OrElse ActualHeight <= 0 Then Return
        '裁切矩形按取整后的尺寸算，和 UseLayoutRounding 的排布结果保持一致
        Dim W As Double = Math.Round(ActualWidth)
        Dim H As Double = Math.Round(ActualHeight)
        Clip = New RectangleGeometry(New Rect(0, 0, W, H), _CornerRadius, _CornerRadius)
    End Sub

    ''' <summary>
    ''' 设置要显示的皮肤（pack:// 地址或本地文件路径），无效时回退到 Steve。
    ''' 文件暂时读不到或解码失败时会隔一小会儿重试一次：账户头像文件可能正被
    ''' 后台线程替换，读到写了一半的图就会解码失败，那不该直接变成默认头像。
    ''' </summary>
    Public Sub SetSkin(Address As String)
        SetSkinInternal(Address, 0)
    End Sub

    ''' <summary>
    ''' 已解码头像缓存：脸一层、帽子一层。
    ''' <para/>
    ''' 账户下拉每次展开都会把所有行重建一遍，以前每个 MySkinHead 都要重新解码 PNG 再裁两张图。
    ''' 解码期间头像先是空的 / 默认皮肤，解码完再跳成真实皮肤——看起来就是"头像偏移/闪了一下"。
    ''' 同一张皮肤只解码一次，重建行时直接复用同一份 BitmapSource，像素完全一致。
    ''' 缓存键带上文件的修改时间与长度，皮肤文件被替换后会自动失效。
    ''' </summary>
    Private Shared ReadOnly HeadCache As New Dictionary(Of String, Tuple(Of ImageSource, ImageSource))

    ''' <summary>缓存键：本地文件带修改时间与长度，pack:// 内置资源直接用地址。</summary>
    Private Shared Function HeadCacheKey(Address As String) As String
        Try
            If String.IsNullOrWhiteSpace(Address) Then Return Nothing
            If Address.StartsWithF("pack:") Then Return Address
            Dim Fi As New IO.FileInfo(Address)
            If Not Fi.Exists Then Return Nothing
            Return Address & "|" & Fi.LastWriteTimeUtc.Ticks.ToString() & "|" & Fi.Length.ToString()
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Private Sub SetSkinInternal(Address As String, RetryLevel As Integer)
        Dim Original As String = Address
        Try
            If String.IsNullOrWhiteSpace(Address) Then Address = PathImage & "Skins/Steve.png"
            If Not Address.StartsWithF(PathImage) AndAlso Not FileUtils.Exists(Address) Then
                If RetryLevel = 0 AndAlso Not String.IsNullOrWhiteSpace(Original) Then
                    ScheduleRetry(Original)
                    Return
                End If
                Logger.Warn($"皮肤头像文件不存在，改用默认头像：{Address}")
                Address = PathImage & "Skins/Steve.png"
            End If
            Dim Key As String = HeadCacheKey(Address)
            If Key IsNot Nothing Then
                Dim Cached As Tuple(Of ImageSource, ImageSource) = Nothing
                SyncLock HeadCache
                    If Not HeadCache.TryGetValue(Key, Cached) Then Cached = Nothing
                End SyncLock
                If Cached IsNot Nothing Then
                    ImgFace.Source = Cached.Item1
                    ImgHat.Source = Cached.Item2
                    Return
                End If
            End If
            Dim Bmp As New MyBitmap(Address)
            Dim Scale As Integer = Math.Max(1, CInt(Math.Floor(Bmp.Pic.Width / 64.0)))
            Dim FaceSource As ImageSource = Bmp.Clip(8 * Scale, 8 * Scale, 8 * Scale, 8 * Scale)
            Dim HatSource As ImageSource = Nothing
            If Bmp.Pic.Width >= 64 * Scale AndAlso Bmp.Pic.Height >= 64 * Scale Then
                HatSource = Bmp.Clip(40 * Scale, 8 * Scale, 8 * Scale, 8 * Scale)
            End If
            ImgFace.Source = FaceSource
            ImgHat.Source = HatSource
            If Key IsNot Nothing Then
                SyncLock HeadCache
                    HeadCache(Key) = Tuple.Create(FaceSource, HatSource)
                End SyncLock
            End If
        Catch ex As Exception
            If RetryLevel = 0 AndAlso Not String.IsNullOrWhiteSpace(Original) Then
                ScheduleRetry(Original)
                Return
            End If
            Logger.Warn(ex, $"加载皮肤头像失败：{Original}")
            Try
                ImgHat.Source = Nothing
                Dim DefaultBmp As New MyBitmap(PathImage & "Skins/Steve.png")
                Dim DefaultScale As Integer = Math.Max(1, CInt(Math.Floor(DefaultBmp.Pic.Width / 64.0)))
                ImgFace.Source = DefaultBmp.Clip(8 * DefaultScale, 8 * DefaultScale, 8 * DefaultScale, 8 * DefaultScale)
            Catch
            End Try
        End Try
    End Sub

    ''' <summary>
    ''' 按当前显示的样子生成一张没有圆角裁切的矩形快照（脸一层、帽子一层直接画满整块），
    ''' 供皮肤/披风浮层展开时做头像过渡用。不会修改控件本身的 Clip，点击瞬间不会闪一下方角。
    ''' </summary>
    Public Function CaptureFlatSnapshot(Scale As Double) As ImageSource
        Try
            Dim W As Double = ActualWidth
            Dim H As Double = ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
            Scale = Math.Max(1.0, Scale)
            Dim PxW As Integer = Math.Max(1, CInt(Math.Ceiling(W * Scale)))
            Dim PxH As Integer = Math.Max(1, CInt(Math.Ceiling(H * Scale)))
            Dim DV As New DrawingVisual()
            RenderOptions.SetBitmapScalingMode(DV, BitmapScalingMode.NearestNeighbor)
            Using DC As DrawingContext = DV.RenderOpen()
                If ImgFace.Source IsNot Nothing Then DC.DrawImage(ImgFace.Source, New Rect(0, 0, W, H))
                If ImgHat.Source IsNot Nothing Then DC.DrawImage(ImgHat.Source, New Rect(0, 0, W, H))
            End Using
            Dim Shot As New RenderTargetBitmap(PxW, PxH, 96.0 * Scale, 96.0 * Scale, PixelFormats.Pbgra32)
            Shot.Render(DV)
            Shot.Freeze()
            Return Shot
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>隔 160 ms 再试一次加载，给对方线程把文件写完的时间。</summary>
    Private Sub ScheduleRetry(Address As String)
        Try
            Dim Timer As New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(160)}
            AddHandler Timer.Tick,
                Sub(Sender As Object, E As EventArgs)
                    Timer.Stop()
                    SetSkinInternal(Address, 1)
                End Sub
            Timer.Start()
        Catch ex As Exception
        End Try
    End Sub

End Class
