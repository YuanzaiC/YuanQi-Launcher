'一个万能的自动图片类型转换工具类

Imports System.Drawing.Imaging

Public Class MyBitmap

    ''' <summary>
    ''' 存储的图片
    ''' </summary>
    Public Pic As System.Drawing.Bitmap

    ''' <summary>
    ''' 本地图片的源标识（路径 + 修改时间 + 大小），用于结果缓存。
    ''' 内置资源与内存图片为空，不参与缓存。
    ''' </summary>
    Public SourceKey As String = Nothing

    '---- 本地图片缓存 ----
    '以前只有内置资源（PathImage）走缓存，硬盘上的头像、实例图标、存档封面每次用都要
    '重新 GDI+ 解码 + 整幅拷一份内存。账户下拉一重建就是 N 次解码，全在 UI 线程上。
    '这里按「路径 + 修改时间 + 大小」缓存解码结果与转换后的冻结位图，文件被替换后指纹变化会自动失效。
    Private Shared ReadOnly LocalBitmapCache As New Concurrent.ConcurrentDictionary(Of String, MyBitmap)
    Private Shared ReadOnly LocalSourceCache As New Concurrent.ConcurrentDictionary(Of String, ImageSource)
    ''' <summary>
    ''' 内置资源（PathImage 下的固定图片）→ 已冻结的 ImageSource。
    ''' <para/>这些图一个文件可能被列控件、列表行反复用到（炼药查询一次重建就是几十个图标），
    ''' 以前每次都要重新 LockBits 一遍位图再复制一份像素；现在按路径缓存冻结结果。
    ''' </summary>
    Private Shared ReadOnly ResourceSourceCache As New Concurrent.ConcurrentDictionary(Of String, ImageSource)
    ''' <summary>
    ''' 列表小图标画刷缓存：键为「路径 + 目标尺寸 + 文件指纹」，值为已冻结的缩略图 ImageBrush。
    ''' 列表每行复用同一张缩略图和冻结画刷，避免软件渲染下对 128px 原图逐行缩放。
    ''' </summary>
    Private Shared ReadOnly ListIconBrushCache As New Concurrent.ConcurrentDictionary(Of String, ImageBrush)
    Private Const ListIconBrushLimit As Integer = 400
    ''' <summary>内置资源 ImageSource 缓存的键前缀，用来和本地文件缓存区分。</summary>
    Private Const ResourceKeyPrefix As String = "res|"
    Private Shared ReadOnly LocalCacheLock As New Object
    ''' <summary>共享位图的 GDI+ 访问锁：缓存后同一张图会被多处共用一个 Bitmap，LockBits/DrawImage 需要串行。</summary>
    Private Shared ReadOnly BitmapAccessLock As New Object
    Private Const LocalCacheLimit As Integer = 300

    ''' <summary>生成本地文件的缓存键；文件不存在或取不到元数据时返回 Nothing（不缓存）。</summary>
    Private Shared Function LocalFileKey(FilePath As String) As String
        Try
            Dim Fi As New IO.FileInfo(FilePath)
            If Not Fi.Exists Then Return Nothing
            Return FilePath.ToLowerInvariant() & "|" & Fi.LastWriteTimeUtc.Ticks.ToString() & "|" & Fi.Length.ToString()
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Private Shared Sub TrimLocalCache()
        Try
            SyncLock LocalCacheLock
                If LocalBitmapCache.Count > LocalCacheLimit Then LocalBitmapCache.Clear()
                If LocalSourceCache.Count > LocalCacheLimit Then LocalSourceCache.Clear()
            End SyncLock
        Catch ex As Exception
        End Try
    End Sub

    '自动类型转换
    '支持的类：Image，ImageSource，Bitmap，ImageBrush，BitmapSource
    Public Shared Widening Operator CType(Image As System.Drawing.Image) As MyBitmap
        If Image Is Nothing Then Return Nothing
        Return New MyBitmap(Image)
    End Operator
    Public Shared Widening Operator CType(Image As MyBitmap) As System.Drawing.Image
        If Image Is Nothing Then Return Nothing
        Return Image.Pic
    End Operator
    Public Shared Widening Operator CType(Image As ImageSource) As MyBitmap
        If Image Is Nothing Then Return Nothing
        Return New MyBitmap(Image)
    End Operator
    Public Shared Widening Operator CType(Image As MyBitmap) As ImageSource
        If Image Is Nothing Then Return Nothing
        Dim Key As String = Image.SourceKey
        If Key IsNot Nothing Then
            Dim Cached As ImageSource = Nothing
            If TryGetCachedSource(Key, Cached) AndAlso Cached IsNot Nothing Then Return Cached
        End If
        Dim BitmapPic As System.Drawing.Bitmap = Image.Pic
        Dim rect = New System.Drawing.Rectangle(0, 0, BitmapPic.Width, BitmapPic.Height)
        Dim Result As BitmapSource
        SyncLock BitmapAccessLock
            Dim bitmapData = BitmapPic.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb)
            Try
                Result = BitmapSource.Create(BitmapPic.Width, BitmapPic.Height, BitmapPic.HorizontalResolution, BitmapPic.VerticalResolution,
                                           PixelFormats.Bgra32, Nothing, bitmapData.Scan0,
                                           rect.Width * rect.Height * 4, bitmapData.Stride)
                Result.Freeze()
            Finally
                BitmapPic.UnlockBits(bitmapData)
            End Try
        End SyncLock
        If Key IsNot Nothing Then StoreCachedSource(Key, Result)
        Return Result
    End Operator
    ''' <summary>读缓存：内置资源与本地文件分开两张表。</summary>
    Private Shared Function TryGetCachedSource(Key As String, ByRef Result As ImageSource) As Boolean
        If Key.StartsWith(ResourceKeyPrefix, StringComparison.Ordinal) Then Return ResourceSourceCache.TryGetValue(Key, Result)
        Return LocalSourceCache.TryGetValue(Key, Result)
    End Function
    ''' <summary>写缓存：内置资源单独封顶，避免和本地文件缓存互相把对方挤掉。</summary>
    Private Shared Sub StoreCachedSource(Key As String, Source As ImageSource)
        If Source Is Nothing Then Return
        If Key.StartsWith(ResourceKeyPrefix, StringComparison.Ordinal) Then
            '只缓存图标这类小图：大背景图本来只解码一两次，缓存它只会白占几十 MB 内存
            If Source.Width * Source.Height > 1024 * 1024 Then Return
            If ResourceSourceCache.Count > 800 Then Return '封顶后不再增长，已有的继续命中
            ResourceSourceCache(Key) = Source
        Else
            TrimLocalCache()
            LocalSourceCache(Key) = Source
        End If
    End Sub
    Public Shared Widening Operator CType(Image As System.Drawing.Bitmap) As MyBitmap
        If Image Is Nothing Then Return Nothing
        Return New MyBitmap(Image)
    End Operator
    Public Shared Widening Operator CType(Image As MyBitmap) As System.Drawing.Bitmap
        If Image Is Nothing Then Return Nothing
        Return Image.Pic
    End Operator
    Public Shared Widening Operator CType(Image As ImageBrush) As MyBitmap
        If Image Is Nothing Then Return Nothing
        Return New MyBitmap(Image)
    End Operator
    Public Shared Widening Operator CType(Image As MyBitmap) As ImageBrush
        If Image Is Nothing Then Return Nothing
        Return New ImageBrush(New MyBitmap(Image.Pic))
    End Operator

    ''' <summary>
    ''' 获取列表图标用的共享冻结画刷：先把原图按比例缩到最长边 PixelSize 的小图并缓存，
    ''' 同一图标在列表里重复出现时复用同一个小纹理和冻结画刷，不再每一行都对大图做一次软件缩放。
    ''' 缩略图只在首次使用时生成一次；失败时退回普通画刷，保证不影响原有显示。
    ''' </summary>
    Public Shared Function GetListIconBrush(FilePath As String, PixelSize As Integer) As ImageBrush
        If String.IsNullOrEmpty(FilePath) OrElse PixelSize <= 0 Then Return Nothing
        Dim Bmp As MyBitmap
        Try
            Bmp = New MyBitmap(FilePath)
        Catch ex As Exception
            Return Nothing
        End Try
        If Bmp.Pic Is Nothing Then Return Nothing
        Dim NormalizedPath As String = FilePath.Replace("pack://application:,,,/images/", PathImage).ToLowerInvariant()
        Dim Key As String = NormalizedPath & "|s" & PixelSize.ToString()
        If Bmp.SourceKey IsNot Nothing Then Key &= "|" & Bmp.SourceKey
        Dim Cached As ImageBrush = Nothing
        If ListIconBrushCache.TryGetValue(Key, Cached) AndAlso Cached IsNot Nothing Then Return Cached
        Try
            Dim Source As ImageSource
            Dim Pic As System.Drawing.Bitmap = Bmp.Pic
            If Math.Max(Pic.Width, Pic.Height) <= PixelSize Then
                Source = CType(Bmp, ImageSource)
            Else
                Dim Scale As Double = PixelSize / Math.Max(Pic.Width, Pic.Height)
                Dim Tw As Integer = Math.Max(1, CInt(Math.Round(Pic.Width * Scale)))
                Dim Th As Integer = Math.Max(1, CInt(Math.Round(Pic.Height * Scale)))
                Dim Thumb As New System.Drawing.Bitmap(Tw, Th, PixelFormat.Format32bppArgb)
                Try
                    SyncLock BitmapAccessLock
                        Using G As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(Thumb)
                            G.Clear(System.Drawing.Color.Transparent)
                            G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                            G.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality
                            G.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality
                            G.DrawImage(Pic, New System.Drawing.Rectangle(0, 0, Tw, Th), 0, 0, Pic.Width, Pic.Height, System.Drawing.GraphicsUnit.Pixel)
                        End Using
                    End SyncLock
                    Dim Temp As New MyBitmap(Thumb)
                    Source = CType(Temp, ImageSource)
                Finally
                    Thumb.Dispose()
                End Try
            End If
            Dim Brush As New ImageBrush(Source)
            Brush.Freeze()
            If ListIconBrushCache.Count > ListIconBrushLimit Then ListIconBrushCache.Clear()
            ListIconBrushCache(Key) = Brush
            Return Brush
        Catch ex As Exception
            '缩略图失败不影响正常显示，退回原图冻结画刷
            Dim Source As ImageSource = Nothing
            Try
                Source = CType(Bmp, ImageSource)
            Catch
                Return Nothing
            End Try
            Dim Brush As New ImageBrush(Source)
            Brush.Freeze()
            Return Brush
        End Try
    End Function

    '构造函数
    Public Sub New()
    End Sub
    Public Sub New(FilePathOrResourceName As String)
        Try
            FilePathOrResourceName = FilePathOrResourceName.Replace("pack://application:,,,/images/", PathImage)
            If FilePathOrResourceName.StartsWithF(PathImage) Then
                '内置资源：解码结果与转换后的 ImageSource 都按路径缓存（后者见 CType 转换）
                SourceKey = ResourceKeyPrefix & FilePathOrResourceName
                '使用缓存
                Static Cache As New Concurrent.ConcurrentDictionary(Of String, MyBitmap)
                If Cache.ContainsKey(FilePathOrResourceName) Then
                    Pic = Cache(FilePathOrResourceName).Pic
                Else
                    Pic = New MyBitmap(CType((New ImageSourceConverter).ConvertFromString(FilePathOrResourceName), ImageSource))
                    Cache.TryAdd(FilePathOrResourceName, Pic)
                End If
            Else
                '本地文件：先查缓存（键 = 路径 + 修改时间 + 大小），命中就直接共用已解码的位图
                SourceKey = LocalFileKey(FilePathOrResourceName)
                If SourceKey IsNot Nothing Then
                    Dim Cached As MyBitmap = Nothing
                    If LocalBitmapCache.TryGetValue(SourceKey, Cached) AndAlso Cached IsNot Nothing AndAlso Cached.Pic IsNot Nothing Then
                        Pic = Cached.Pic
                        Return
                    End If
                End If
                '使用这种自己接管 FileStream 的方法加载才能解除文件占用
                Using InputStream = FileUtils.ReadAsStream(FilePathOrResourceName)
                    '判断是否为 WebP 文件头
                    Dim Header(1) As Byte
                    InputStream.Read(Header, 0, 2)
                    InputStream.Seek(0, SeekOrigin.Begin)
                    If Header(0) = 82 AndAlso Header(1) = 73 Then
                        '读取 WebP
                        Dim FileBytes(InputStream.Length - 1) As Byte
                        InputStream.Read(FileBytes, 0, FileBytes.Length)
                        Pic = WebPDecoder.DecodeFromBytes(FileBytes) '将代码隔离在另外一个类中，这样只要不走进这个分支就不会加载 Imazen.WebP.dll
                    Else
                        Pic = New System.Drawing.Bitmap(InputStream)
                    End If
                End Using
                If SourceKey IsNot Nothing AndAlso Pic IsNot Nothing Then
                    TrimLocalCache()
                    LocalBitmapCache(SourceKey) = Me
                End If
            End If
        Catch ex As Exception
            Pic = My.Application.TryFindResource(FilePathOrResourceName)
            If Pic Is Nothing Then
                Pic = New System.Drawing.Bitmap(1, 1)
                If TypeOf ex Is ArgumentException Then
                    Throw New Exception($"图片格式不支持，或图片文件损坏（{FilePathOrResourceName}）", ex)
                Else
                    Throw New Exception($"加载 MyBitmap 意外失败（{FilePathOrResourceName}）", ex)
                End If
            Else
                Logger.Warn(ex, $"指定类型有误的 MyBitmap 加载（{FilePathOrResourceName}）")
                Exit Try
            End If
        End Try
    End Sub
    Public Sub New(Image As ImageSource)
        Using MS = New MemoryStream()
            Dim Encoder = New PngBitmapEncoder()
            Encoder.Frames.Add(BitmapFrame.Create(Image))
            Encoder.Save(MS)
            Pic = New System.Drawing.Bitmap(MS)
        End Using
    End Sub
    Public Sub New(Image As System.Drawing.Image)
        Pic = Image
    End Sub
    Public Sub New(Image As System.Drawing.Bitmap)
        Pic = Image
    End Sub
    Public Sub New(Image As ImageBrush)
        Using MS = New MemoryStream()
            Dim Encoder = New BmpBitmapEncoder()
            Encoder.Frames.Add(BitmapFrame.Create(Image.ImageSource))
            Encoder.Save(MS)
            Pic = New System.Drawing.Bitmap(MS)
        End Using
    End Sub
    Private Class WebPDecoder '将代码隔离在另外一个类中，这样只要不调用这个方法就不会加载 Imazen.WebP.dll
        Public Shared Function DecodeFromBytes(Bytes As Byte()) As System.Drawing.Bitmap
            Return New Imazen.WebP.SimpleDecoder().DecodeFromBytes(Bytes, Bytes.Length)
        End Function
    End Class

    ''' <summary>
    ''' 获取裁切的图片，这个方法不会导致原对象改变且会返回一个新的对象。
    ''' </summary>
    Public Function Clip(X As Integer, Y As Integer, Width As Integer, Height As Integer) As MyBitmap
        Dim bmp As New System.Drawing.Bitmap(Width, Height, Pic.PixelFormat)
        bmp.SetResolution(Pic.HorizontalResolution, Pic.VerticalResolution)
        SyncLock BitmapAccessLock '共享位图的 GDI+ 访问要串行
            Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(bmp)
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                g.TranslateTransform(-X, -Y)
                g.DrawImage(Pic, New System.Drawing.Rectangle(0, 0, Pic.Width, Pic.Height))
            End Using
        End SyncLock
        Return bmp
    End Function

    ''' <summary>
    ''' 获取旋转或翻转后的图片，这个方法不会导致原对象改变且会返回一个新的对象。
    ''' </summary>
    Public Function RotateFlip(Type As System.Drawing.RotateFlipType) As MyBitmap
        Dim bmp As New System.Drawing.Bitmap(Pic)
        bmp.SetResolution(Pic.HorizontalResolution, Pic.VerticalResolution)
        bmp.RotateFlip(Type)
        Return bmp
    End Function

    ''' <summary>
    ''' 将图像保存到文件。
    ''' </summary>
    Public Sub Save(FilePath As String)
        Dim encoder As BitmapEncoder = New PngBitmapEncoder()
        encoder.Frames.Add(BitmapFrame.Create(Me))
        Using fileStream = FileUtils.CreateAsStream(FilePath)
            encoder.Save(fileStream)
        End Using
    End Sub

End Class
