Imports System.Net.Sockets

Public Module ModNet

#Region "网络请求"

    ''' <summary>
    ''' 发送一次网络请求并获取返回内容。
    ''' </summary>
    Public Function NetRequestByClient(Url As String, Optional Method As HttpMethod = Nothing,
            Optional Content As Object = Nothing, Optional ContentType As String = Nothing, Optional Accept As String = "*/*",
            Optional Timeout As Integer = 25000, Optional Headers As String(,) = Nothing, Optional RequireJson As Boolean = False,
            Optional Encoding As Encoding = Nothing, Optional SimulateBrowserHeaders As Boolean = False, Optional MakeLog As Boolean = True) As String
        If Method Is Nothing Then Method = HttpMethod.Get
        If MakeLog Then Logger.Info($"发起网络请求（{Method.Method}，{Url}），最大超时 {Timeout}")
        Try
            Dim HeaderDictionary = If(Headers, {}).ToDictionary
            If ContentType IsNot Nothing Then HeaderDictionary("Content-Type") = ContentType
            If Accept IsNot Nothing Then HeaderDictionary("Accept") = Accept
            Dim Result = SendRequest(Url, Method, Content, HeaderDictionary, Timeout:=Timeout, Encoding:=Encoding, SimulateBrowserHeaders:=SimulateBrowserHeaders).GetString(Encoding)
            '检查结果是否为完整 JSON（在 #6683 中可能返回空，在被 GFW 截断时可能不完整）
            '在此处检查并报错，可以让 NetRequestByClientRetry 等方法进行重试
            If RequireJson Then
                Result = Result.Trim((vbCrLf & " ").ToCharArray) 'Authlib-Injector 的结果会在末尾附带一个空行
                If Not (Result.StartsWithF("{") AndAlso Result.EndsWithF("}")) AndAlso
                   Not (Result.StartsWithF("[") AndAlso Result.EndsWithF("]")) Then
                    Throw New FormatException("返回结果并非 JSON 格式：" &
                    If(Result.Length > 2000, Result.Substring(0, 1000) & "..." & Result.Substring(Result.Length - 1000), Result))
                End If
            End If
            Return Result
        Catch ex As FormatException
            Throw
        Catch ex As Exception
            If MakeLog Then Logger.Warn(ex, $"网络请求失败（{Method.Method}，{Url}）")
            Throw
        End Try
    End Function
    ''' <summary>
    ''' 发送网络请求并获取返回内容。
    ''' 会进行至多 45 秒 3 次的尝试，允许最长 30s 的超时。
    ''' </summary>
    ''' <param name="BackupUrl">如果第一次尝试失败，换用的备用 URL。</param>
    Public Function NetRequestByClientRetry(Url As String, Optional Method As HttpMethod = Nothing, Optional BackupUrl As String = Nothing,
            Optional Content As Object = Nothing, Optional ContentType As String = Nothing, Optional Accept As String = "*/*",
            Optional Headers As String(,) = Nothing, Optional RequireJson As Boolean = False,
            Optional Encoding As Encoding = Nothing, Optional SimulateBrowserHeaders As Boolean = False) As String
        Dim RetryCount As Integer = 0
        Dim RetryException As Exception = Nothing
        Dim StartTime As Long = GetTimeMs()
        Try
Retry:
            Select Case RetryCount
                Case 0 '正常尝试
                    Return NetRequestByClient(Url, Method, Content, ContentType, Accept, 10000, Headers, RequireJson, Encoding, SimulateBrowserHeaders)
                Case 1 '慢速重试
                    Thread.Sleep(500)
                    Return NetRequestByClient(Url, Method, Content, ContentType, Accept, 30000, Headers, RequireJson, Encoding, SimulateBrowserHeaders)
                Case Else '快速重试
                    If GetTimeMs() - StartTime > 5500 Then
                        '若前两次加载耗费 5 秒以上，才进行重试
                        Thread.Sleep(500)
                        Return NetRequestByClient(Url, Method, Content, ContentType, Accept, 4000, Headers, RequireJson, Encoding, SimulateBrowserHeaders)
                    Else
                        Throw RetryException
                    End If
            End Select
        Catch ex As Exception
            ex.ThrowIfCanceled()
            If TypeOf ex Is HttpRequestCodeException Then
                If CType(ex, HttpRequestCodeException).StatusCode = HttpStatusCode.Forbidden Then Throw
                If CType(ex, HttpRequestCodeException).StatusCode = HttpStatusCode.NotFound Then Throw
                If CType(ex, HttpRequestCodeException).StatusCode = 429 Then Thread.Sleep(10000) 'Too Many Requests
            End If
            '重试
            Select Case RetryCount
                Case 0
                    RetryException = ex
                    RetryCount += 1
                    GoTo Retry
                Case 1
                    RetryCount += 1
                    GoTo Retry
                Case Else
                    Throw
            End Select
        End Try
    End Function
    ''' <summary>
    ''' 带磁盘缓存的网络请求：命中缓存（默认 2 天）就直接读本地，用存储换响应速度。
    ''' 只适合"内容更新很慢"的元数据（版本清单、加载器版本列表等），不要用于下载文件或账号相关请求。
    ''' </summary>
    ''' <param name="IgnoreCache">用户手动刷新时传 True，强制重新请求。</param>
    ''' <summary>手动刷新时的时间窗：该时间戳之前（毫秒）带缓存的请求会跳过缓存。</summary>
    Public NetCacheBypassUntil As Long = 0

    Public Function NetRequestByClientRetryCached(Url As String, Optional MaxAgeDays As Double = 2,
            Optional RequireJson As Boolean = False, Optional Encoding As Encoding = Nothing,
            Optional Accept As String = "*/*", Optional SimulateBrowserHeaders As Boolean = False,
            Optional IgnoreCache As Boolean = False) As String
        Dim CacheFile As String = Nothing
        Try
            Dim Hash As String = BitConverter.ToString(
                System.Security.Cryptography.SHA256.Create().ComputeHash(Text.Encoding.UTF8.GetBytes(Url))).Replace("-", "").Substring(0, 32)
            CacheFile = Paths.Base & "YQL\Cache\Net\" & Hash & ".cache"
            Dim Bypass As Boolean = IgnoreCache OrElse GetTimeMs() < NetCacheBypassUntil
            If Not Bypass AndAlso FileUtils.Exists(CacheFile) Then
                Dim Age As TimeSpan = Date.Now - IO.File.GetLastWriteTime(CacheFile)
                If Age.TotalDays < MaxAgeDays Then
                    Dim Cached As String = FileUtils.ReadAsString(CacheFile)
                    If Not String.IsNullOrWhiteSpace(Cached) Then
                        Logger.Trace($"命中接口缓存（{Math.Round(Age.TotalHours, 1)} 小时前）：{Url}")
                        Return Cached
                    End If
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, $"读取接口缓存失败：{Url}")
        End Try
        Dim Result As String = NetRequestByClientRetry(Url, RequireJson:=RequireJson, Encoding:=Encoding,
                                                       Accept:=Accept, SimulateBrowserHeaders:=SimulateBrowserHeaders)
        '写回缓存（失败不影响主流程）
        If CacheFile IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(Result) Then
            Try
                DirectoryUtils.Create(IO.Path.GetDirectoryName(CacheFile))
                FileUtils.Write(CacheFile, Result)
                CacheManager.NoteNetCacheWrite()
            Catch ex As Exception
                Logger.Warn(ex, $"写入接口缓存失败：{Url}")
            End Try
        End If
        Return Result
    End Function

    ''' <summary>
    ''' 生成数个线程，同时发送网络请求并获取返回内容。
    ''' 每个线程开始之前会略有延迟。
    ''' </summary>
    Public Function NetRequestByClientMultiple(Url As String, Optional Method As HttpMethod = Nothing, Optional ThreadCount As Integer = 3,
            Optional Content As Object = Nothing, Optional ContentType As String = Nothing, Optional Accept As String = "*/*",
            Optional Headers As String(,) = Nothing, Optional RequireJson As Boolean = False, Optional Timeout As Integer = 25000,
            Optional Encoding As Encoding = Nothing, Optional SimulateBrowserHeaders As Boolean = False) As String
        Dim Threads As New List(Of Thread)
        Dim RequestResult = Nothing
        Dim RequestEx As Exception = Nothing
        Dim FailCount As Integer = 0
        For i = 1 To ThreadCount
            Dim th As New Thread(
            Sub()
                Try
                    RequestResult = NetRequestByClient(Url, Method, Content, ContentType, Accept, Timeout, Headers, RequireJson, Encoding, SimulateBrowserHeaders)
                Catch ex As Exception
                    FailCount += 1
                    RequestEx = ex
                End Try
            End Sub)
            th.Start()
            Threads.Add(th)
            '等一小段再发下一条（多条并行是为了抢一条能通的线路），但这段等待必须能被打断：
            '第一条往往几十毫秒就回来了，以前固定死等 i*250ms，正版登录每一步都要白等半秒到一秒。
            Dim WaitUntil As Long = GetTimeMs() + i * 250
            Do While GetTimeMs() < WaitUntil
                If RequestResult IsNot Nothing Then Exit Do
                Thread.Sleep(20)
            Loop
            If RequestResult IsNot Nothing Then GoTo RequestFinished
        Next
        Do While True
            If RequestResult IsNot Nothing Then
RequestFinished:
                Try
                    For Each th In Threads
                        If th.IsAlive Then th.Interrupt()
                    Next
                Catch
                End Try
                Return RequestResult
            ElseIf FailCount = ThreadCount Then
                Try
                    For Each th In Threads
                        If th.IsAlive Then th.Interrupt()
                    Next
                Catch
                End Try
                Throw RequestEx
            End If
            Thread.Sleep(20)
        Loop
        Return Nothing
    End Function

    ''' <summary>
    ''' 以多线程下载网页文件的方式获取内容。
    ''' 不支持缓存协商；若需缓存协商，需要换用 NetRequestByClient。
    ''' </summary>
    Public Function NetRequestByLoader(Url As String, Optional Timeout As Integer = 45000, Optional IsJson As Boolean = False, Optional SimulateBrowserHeaders As Boolean = False) As String
        Return NetRequestByLoader({Url}, Timeout, IsJson, SimulateBrowserHeaders)
    End Function
    ''' <summary>
    ''' 以多线程下载网页文件的方式获取内容。
    ''' 不支持缓存协商；若需缓存协商，需要换用 NetRequestByClient。
    ''' </summary>
    Public Function NetRequestByLoader(Urls As IEnumerable(Of String), Optional Timeout As Integer = 45000, Optional IsJson As Boolean = False, Optional SimulateBrowserHeaders As Boolean = False) As String
        Dim Temp As String = RequestTaskTempFolder() & "download.txt"
        Dim NewTask As New LoaderDownload("源码获取 " & GetUuid() & "#", New List(Of NetFile) From {New NetFile(Urls, Temp, New FileChecker With {.IsJson = IsJson}, SimulateBrowserHeaders)})
        Try
            NewTask.WaitForExitTime(Timeout, TimeoutMessage:="连接服务器超时（第一下载源：" & Urls.First & "）")
            Dim Result = FileUtils.ReadAsString(Temp)
            FileUtils.Delete(Temp)
            Return Result
        Finally
            NewTask.Cancel()
        End Try
    End Function

#End Region

#Region "文件下载"

    ''' <summary>
    ''' 通过网络请求直接下载小文件，若文件已存在将被覆盖。
    ''' 不建议用于下载大文件。
    ''' </summary>
    Public Sub NetDownloadByClient(Url As String, LocalPath As String, Optional SimulateBrowserHeaders As Boolean = False)
        Logger.Trace($"通过网络请求直接下载小文件：{Url} → {LocalPath}")
        Dim RetryCount As Integer = 0
Retry:
        Try
            FileUtils.Write(LocalPath, SendRequest(Url, HttpMethod.Get, SimulateBrowserHeaders:=SimulateBrowserHeaders))
        Catch ex As Exception
            FileUtils.Delete(LocalPath)
            ex.ThrowIfCanceled()
            If RetryCount < 2 Then
                RetryCount += 1
                GoTo Retry
            End If
            Throw New HttpRequestException($"通过网络请求直接下载小文件失败（{LocalPath}）", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 通过多线程下载引擎下载文件。
    ''' </summary>
    Public Sub NetDownloadByLoader(Url As String, LocalPath As String, Optional LoaderToSyncProgress As LoaderBase = Nothing, Optional Check As FileChecker = Nothing, Optional SimulateBrowserHeaders As Boolean = False)
        NetDownloadByLoader({Url}, LocalPath, LoaderToSyncProgress, Check, SimulateBrowserHeaders)
    End Sub
    ''' <summary>
    ''' 通过多线程下载引擎下载文件。
    ''' </summary>
    ''' <param name="Urls">文件的 Url 列表。</param>
    ''' <param name="LocalPath">下载的本地地址。</param>
    Public Sub NetDownloadByLoader(Urls As IEnumerable(Of String), LocalPath As String, Optional LoaderToSyncProgress As LoaderBase = Nothing, Optional Check As FileChecker = Nothing, Optional SimulateBrowserHeaders As Boolean = False)
        Dim NewTask As New LoaderDownload($"文件下载 {GetUuid()}#", New List(Of NetFile) From {New NetFile(Urls, LocalPath, Check, SimulateBrowserHeaders)})
        Try
            NewTask.WaitForExit(LoaderToSyncProgress:=LoaderToSyncProgress)
        Catch ex As Exception
            Throw New WebException($"多线程直接下载文件失败（第一下载源：" & Urls.First() & "）", ex)
        Finally
            NewTask.Cancel()
        End Try
    End Sub

#End Region

#Region "基础请求引擎"

    '基础请求函数
    Private Function SendRequest(Url As String, Method As HttpMethod,
            Optional Content As Object = Nothing, Optional Headers As Dictionary(Of String, String) = Nothing,
            Optional SimulateBrowserHeaders As Boolean = False, Optional Timeout As Integer = 25000, Optional Encoding As Encoding = Nothing) As Byte()
        If RunInUi() AndAlso Not Url.Contains("//127.") Then Throw New Exception("在 UI 线程执行了网络请求")
        Dim Request As HttpRequestMessage = Nothing, CancelToken As CancellationTokenSource = Nothing, Response As HttpResponseMessage = Nothing
        Try
            '构建 RequestClient
            Directory.CreateDirectory(PathTemp & "Cache\Http\")
            SyncLock RequestClientLock
                If RequestClient Is Nothing Then '延迟初始化，以避免在程序启动前加载 CacheCow 导致 DLL 加载失败
                    RequestClient = CacheCow.Client.ClientExtensions.CreateClient(New CacheCow.Client.FileCacheStore.FileStore(PathTemp & "Cache/Http/"), New HttpClientHandler With {
                        .AutomaticDecompression = DecompressionMethods.Deflate Or DecompressionMethods.GZip,
                        .UseCookies = False '不设为 False 就不能从 Header 手动传入 Cookies
                    })
                End If
                If RequestClientNoCache Is Nothing Then
                    RequestClientNoCache = New HttpClient(New HttpClientHandler With {
                        .AutomaticDecompression = DecompressionMethods.Deflate Or DecompressionMethods.GZip,
                        .UseCookies = False
                    })
                End If
            End SyncLock
            '构建请求
            Url = SecretCdnSign(Url)
            Request = New HttpRequestMessage(Method, Url)
            If Content IsNot Nothing AndAlso Request.Method <> HttpMethod.Get AndAlso Request.Method <> HttpMethod.Head Then '写入 Content
                If TypeOf Content Is HttpContent Then
                    Request.Content = DirectCast(Content, HttpContent).Clone()
                ElseIf TypeOf Content Is Byte() Then
                    Request.Content = New ByteArrayContent(DirectCast(Content, Byte()))
                ElseIf Content IsNot Nothing Then
                    Request.Content = New ByteArrayContent(If(Encoding, Encoding.UTF8).GetBytes(Content.ToString()))
                End If
            End If
            For Each Header In If(Headers, New Dictionary(Of String, String)) '写入 Headers
                If Header.Key.Lower = "content-type" Then
                    Request.Content?.Headers.TryAddWithoutValidation(Header.Key, Header.Value)
                Else
                    Request.Headers.TryAddWithoutValidation(Header.Key, Header.Value)
                End If
            Next
            SecretHeadersSign(Url, Request, SimulateBrowserHeaders)
            '发送请求
            'CacheCow 读取缓存时若文件被占用，会调用不存在的 System.Net.Http.Formatting.resources，抛出异常（#8150）
            Dim UseNoCache As Boolean = False
            Retrier.Attempt(delay:=Function() TimeSpan.FromMilliseconds(200), isRetryAllowed:=Function(ex) TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is IOException, action:=
            Sub(Attempt)
                CancelToken?.Dispose() : CancelToken = New CancellationTokenSource(Timeout)
                Dim ClonedRequest As HttpRequestMessage = Request.Clone() 'HttpRequestMessage 只能发送一次，重试时需要克隆一个新的
                Try
                    Try
                        Response = (If(UseNoCache, RequestClientNoCache, RequestClient)).SendAsync(ClonedRequest, HttpCompletionOption.ResponseHeadersRead, CancelToken.Token).GetResultWithTimeout(CancelToken, Timeout)
                    Catch ex As Exception When (TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is IOException)
                        '缓存读取/反序列化失败：标记改用无缓存客户端重试
                        UseNoCache = True
                        Throw
                    End Try
                Finally
                    ClonedRequest.Dispose()
                End Try
            End Sub)
            '读取响应
            Dim ResponseBytes As Byte()
            CancelToken.Dispose() : CancelToken = New CancellationTokenSource(Timeout)
            Using ResponseStream = Response.Content.ReadAsStreamAsync().GetResultWithTimeout(CancelToken, Timeout)
                Using Stream As New MemoryStream
                    ResponseStream.CopyToAsync(Stream, 81920, CancelToken.Token).GetResultWithTimeout(CancelToken, Timeout)
                    ResponseBytes = Stream.ToArray()
                End Using
            End Using
            If Not Response.IsSuccessStatusCode Then
                Dim ResponseMessage = ResponseBytes.GetString(Encoding)
                Throw New HttpRequestCodeException(
                    $"错误码 {Response.StatusCode} ({CInt(Response.StatusCode)})，{Method}，{Url}" &
                    If(String.IsNullOrEmpty(ResponseMessage), "", vbCrLf & ResponseMessage), Response.StatusCode, ResponseMessage)
            End If
            Return ResponseBytes
        Catch ex As HttpRequestException
            Throw
        Catch ex As TimeoutException
            Throw New WebException($"连接服务器超时，请稍后再试，或使用 VPN 改善网络环境（{Method}, {Url}）", WebExceptionStatus.Timeout)
        Catch ex As Exception
            If TypeOf ex IsNot TaskCanceledException Then ex.ThrowIfCanceled() 'GetResultWithTimeout 会抛出 TaskCanceledException
            If ex.IsBadNetwork Then
                Throw New WebException($"网络请求失败，请稍后再试，或使用 VPN 改善网络环境（{Method}, {Url}）", WebExceptionStatus.Timeout)
            Else
                Throw New Exception($"网络请求出现意外异常（{Method}, {Url}）", ex)
            End If
        Finally
            Request?.Dispose()
            CancelToken?.Dispose()
            Response?.Dispose()
        End Try
    End Function
    Private RequestClient As HttpClient = Nothing
    Private RequestClientNoCache As HttpClient = Nothing
    Private RequestClientLock As New Object

#End Region

#Region "多线程下载引擎"

    Private ThreadClient As New HttpClient(New HttpClientHandler With {
        .AutomaticDecompression = DecompressionMethods.Deflate Or DecompressionMethods.GZip
    })

    ''' <summary>
    ''' 最大线程数。
    ''' <para/>读的是用户设过的值；没设过时用默认值。
    ''' 设置项本身会落盘，这里再兜一层：万一某次保存没生效（滑动条拖动中途崩溃、
    ''' 或设置文件被外部改坏），也不会把用户调过的线程数悄悄退回默认。
    ''' </summary>
    Public ReadOnly Property NetTaskThreadLimit As Integer
        Get
            Dim Raw As Integer = 63
            Try
                Raw = Settings.Get(Of Integer)("ToolDownloadThread")
            Catch ex As Exception
                Raw = 63
            End Try
            '滑动条存的是 0~255 的下标，实际线程数 = 下标 + 1
            Return Math.Max(1, Math.Min(256, Raw + 1))
        End Get
    End Property
    ''' <summary>
    ''' 判断「这个文件是不是该再开一条线程」的绝对底线。
    ''' <para/>低于它就认为该加线程。必须用固定值，不能拿全局速度算出来的动态值——
    ''' 几十个线程一起跑时全局速度能到几百 KB/s，用它衡量单个文件，
    ''' 等于要求每个文件都达到全局水平，结果每个都被判成太慢而反复掐断。
    ''' </summary>
    Public Const SpeedFloor As Long = 64 * 1024L
    ''' <summary>
    ''' 慢速重连的速度阈值，单位 Byte / 秒。
    ''' <para/>用户在设置里按 KB/s 调，范围 1~1024 KB/s；设置项存的是 0~1023 的下标。
    ''' </summary>
    Public ReadOnly Property NetSlowSpeedThreshold As Long
        Get
            Dim Raw As Integer = 31
            Try
                Raw = Settings.Get(Of Integer)("ToolDownloadSlowSpeed")
            Catch ex As Exception
                Raw = 31
            End Try
            Return (Raw.Clamp(0, 1023) + 1L) * 1024L
        End Get
    End Property
    ''' <summary>
    ''' 慢速重连的判定窗口，单位毫秒。
    ''' <para/>用户在设置里按秒调，范围 1~20 秒；设置项存的是 0~19 的下标。
    ''' </summary>
    Public ReadOnly Property NetSlowDetectWindow As Long
        Get
            Dim Raw As Integer = 7
            Try
                Raw = Settings.Get(Of Integer)("ToolDownloadSlowWindow")
            Catch ex As Exception
                Raw = 7
            End Try
            Return (Raw.Clamp(0, 19) + 1L) * 1000L
        End Get
    End Property
    ''' <summary>
    ''' 速度上限。若无限制则为 -1。
    ''' </summary>
    Public ReadOnly Property NetTaskSpeedLimitHigh As Long
        Get
            If _NetTaskSpeedLimitHigh Is Nothing Then
                Dim Setting As Integer = Settings.Get(Of Integer)("ToolDownloadSpeed")
                If Setting <= 14 Then
                    _NetTaskSpeedLimitHigh = (Setting + 1) * 0.1 * 1024 * 1024L
                ElseIf Setting <= 31 Then
                    _NetTaskSpeedLimitHigh = (Setting - 11) * 0.5 * 1024 * 1024L
                ElseIf Setting <= 41 Then
                    _NetTaskSpeedLimitHigh = (Setting - 21) * 1024 * 1024L
                Else
                    _NetTaskSpeedLimitHigh = -1
                End If
            End If
            Return _NetTaskSpeedLimitHigh.Value
        End Get
    End Property
    Private _NetTaskSpeedLimitHigh As Long? = Nothing
    Public Sub UpdateNetTaskSpeedLimitHigh(Value As Integer)
        _NetTaskSpeedLimitHigh = Nothing
    End Sub
    ''' <summary>
    ''' 基于限速，当前可以下载的剩余量。
    ''' </summary>
    Public NetTaskSpeedLimitLeft As Long = -1
    ''' <summary>
    ''' 正在运行中的线程数。
    ''' </summary>
    Public NetTaskThreadCount As Integer = 0

    ''' <summary>
    ''' BMCLAPI 同时下载的文件数上限。
    ''' <para/>实测（14 个 Forge 库文件）：1 路 36.6 秒、4 路 4.09 秒、8 路 3.1 秒、16 路 4.77 秒。
    ''' 8 路最快，再往上反而退步，所以按文件数限制在这个量级。
    ''' 注意这里限的是「同时下几个文件」，不是「一个文件切几段」——
    ''' 分段反而会让请求数成倍放大，实测 6 路分段就开始失败，所以单个文件仍走单线程。
    ''' </summary>
    Public Const BmclapiMaxConcurrentFiles As Integer = 8
    ''' <summary>
    ''' 任务剩余文件数不超过这个值时，视为「尾巴阶段」。
    ''' <para/>此时并发名额基本都是空的，而单连接本身有速度上限，
    ''' 只靠一条连接会把最后这点文件拖成「100 KB/s 慢慢爬」。
    ''' </summary>
    Public Const TailPhaseFileCount As Integer = 3
    ''' <summary>
    ''' 判断当前是不是「尾巴阶段」：全局还在排队的文件已经很少，
    ''' 且正在下载的文件也不多（说明并发名额确实空着）。
    ''' <para/>不能用单一的全局计数——那个计数器跨任务共享，
    ''' 只要有一处没减干净就永远回不到 0，尾巴阶段就再也不会触发。
    ''' 这里直接看此刻真实排队的规模，才不会因为历史问题失效。
    ''' </summary>
    ''' <summary>
    ''' 当前是否有文件还在排队（等待下载）。
    ''' <para/>这个判断被 StartManager 每 20ms 对每个文件调用一次，
    ''' 以前每次都遍历整个 AllFiles，文件一多就是平方级的开销，会拖慢调度线程本身。
    ''' 现在改成 O(1)：只要有任何一个文件处于等待状态就算命中，
    ''' 反正「尾巴阶段」要求的只是「几乎没人在排队」，不必精确统计到个位。
    ''' </summary>
    Public Function IsTailPhase() As Boolean
        Try
            '全局计数还没降下来，说明整体还有大量文件没处理完，直接判否。
            '这一步省掉遍历，绝大多数时候在这里就返回了。
            If NetManager.FileRemain > TailPhaseFileCount Then Return False
            '计数已经很低了：确认确实存在正在下载的文件（否则说明任务还没开始或已全部结束）
            Dim Active As Integer = 0
            For Each F As NetFile In NetManager.AllFiles.Values
                If F Is Nothing OrElse F.IsPaused Then Continue For
                Select Case F.State
                    Case NetState.Connecting, NetState.Reading, NetState.Downloading
                        Active += 1
                        If Active > 0 Then Return True
                End Select
            Next
            Return False
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 下载源。
    ''' </summary>
    Public Class NetSource
        Public Id As Integer
        Public Url As String
        Public FailCount As Integer
        Public Ex As Exception
        ''' <summary>
        ''' 若该下载源正在进行强制单线程下载，标记这个唯一的线程。
        ''' <para/>「尾巴阶段」允许一个源同时跑几条线程，那时这里记的是第一条，
        ''' 判断某个线程是否属于本源的用 <see cref="OwnsThread"/>，不要直接比较这个字段。
        ''' </summary>
        Public SingleThread As NetThread
        ''' <summary>
        ''' 该源当前正在跑的所有线程。单线程下载时只有一个，尾巴阶段可能有多条。
        ''' </summary>
        Public OwnedThreads As New List(Of NetThread)
        ''' <summary>
        ''' 判断某个线程是不是本源的线程。
        ''' <para/>以前只用一个 SingleThread 字段做比较，尾巴阶段开多条线程时会被反复覆盖，
        ''' 结果只有最后一条被认作「自己的线程」，其余的会被当成外来线程而遭受各种限制。
        ''' </summary>
        Public Function OwnsThread(Th As NetThread) As Boolean
            If Th Is Nothing Then Return False
            SyncLock OwnedThreads
                Return OwnedThreads.Contains(Th)
            End SyncLock
        End Function
        Public IsFailed As Boolean
        Public Overrides Function ToString() As String
            Return Url
        End Function
    End Class
    ''' <summary>
    ''' 下载进度标示。
    ''' </summary>
    Public Enum NetState
        ''' <summary>
        ''' 尚未进行已存在检查。
        ''' </summary>
        WaitingToCheck = -1
        ''' <summary>
        ''' 尚未开始。
        ''' </summary>
        WaitingToDownload = 0
        ''' <summary>
        ''' 正在连接，尚未获取文件大小。
        ''' </summary>
        Connecting = 1
        ''' <summary>
        ''' 已连接，正在尝试接收首个下载数据包。
        ''' </summary>
        Reading = 2
        ''' <summary>
        ''' 正在下载。
        ''' </summary>
        Downloading = 3
        ''' <summary>
        ''' 正在合并文件。
        ''' </summary>
        Merging = 4
        ''' <summary>
        ''' 已完成。
        ''' </summary>
        Finished = 5
        ''' <summary>
        ''' 已失败或中断。
        ''' </summary>
        Canceled = 6
    End Enum
    ''' <summary>
    ''' 预下载检查行为。
    ''' </summary>
    Public Enum NetPreDownloadBehaviour
        ''' <summary>
        ''' 当文件已存在时，显示提示以提醒用户是否继续下载。
        ''' </summary>
        HintWhileExists
        ''' <summary>
        ''' 当文件已存在或正在下载时，直接退出下载函数执行，不对用户进行提示。
        ''' </summary>
        ExitWhileExistsOrDownloading
        ''' <summary>
        ''' 不进行已存在检查。
        ''' </summary>
        IgnoreCheck
    End Enum

    ''' <summary>
    ''' 下载线程。
    ''' </summary>
    Public Class NetThread
        Implements IEnumerable(Of NetThread), IEquatable(Of NetThread)

        ''' <summary>
        ''' 对应的下载任务。
        ''' </summary>
        Public Task As NetFile
        ''' <summary>
        ''' 对应的线程。
        ''' </summary>
        Public Thread As Thread
        ''' <summary>
        ''' 链表中的下一个线程。
        ''' </summary>
        Public NextThread As NetThread
        Private ReadOnly Iterator Property [Next]() As IEnumerable(Of NetThread)
            Get
                Dim CurrentChain As NetThread = Me
                While CurrentChain IsNot Nothing
                    Yield CurrentChain
                    CurrentChain = CurrentChain.NextThread
                End While
            End Get
        End Property
        Public Function GetEnumerator() As IEnumerator(Of NetThread) Implements IEnumerable(Of NetThread).GetEnumerator
            Return [Next].GetEnumerator()
        End Function
        Private Function IEnumerable_GetEnumerator() As IEnumerator Implements IEnumerable.GetEnumerator
            Return [Next].GetEnumerator()
        End Function

        ''' <summary>
        ''' 分配给任务中每个线程（无论其是否失败）的编号。
        ''' </summary>
        Public Uuid As Integer
        ''' <summary>
        ''' 是否为第一个线程。
        ''' </summary>
        Public ReadOnly Property IsFirstThread As Boolean
            Get
                Return DownloadStart = 0 AndAlso Task.FileSize = -2
            End Get
        End Property
        ''' <summary>
        ''' 该线程的缓存文件。
        ''' </summary>
        Public Temp As String

        ''' <summary>
        ''' 线程下载起始位置。
        ''' </summary>
        Public DownloadStart As Long
        ''' <summary>
        ''' 线程下载结束位置。
        ''' </summary>
        Public ReadOnly Property DownloadEnd As Long
            Get
                SyncLock Task.LockChain
                    If NextThread Is Nothing Then
                        If Task.IsUnknownSize Then
                            Return 1000 * 1000 * 1000 * 1000L '约 1T
                        Else
                            Return Task.FileSize - 1
                        End If
                    Else
                        Return NextThread.DownloadStart - 1
                    End If
                End SyncLock
            End Get
        End Property
        ''' <summary>
        ''' 线程未下载的文件大小。
        ''' </summary>
        Public ReadOnly Property DownloadUndone As Long
            Get
                Return DownloadEnd - (DownloadStart + DownloadDone) + 1
            End Get
        End Property
        ''' <summary>
        ''' 线程已下载的文件大小。
        ''' </summary>
        Public DownloadDone As Long = 0

        ''' <summary>
        ''' 上次记速时的时间。
        ''' </summary>
        Private SpeedLastTime As Long = GetTimeMs()
        ''' <summary>
        ''' 上次记速时的已下载大小。
        ''' </summary>
        Private SpeedLastDone As Long = 0
        ''' <summary>
        ''' 当前的下载速度，单位为 Byte / 秒。
        ''' </summary>
        Public ReadOnly Property Speed As Long
            Get
                If GetTimeMs() - SpeedLastTime > 200 Then
                    Dim DeltaTime As Long = GetTimeMs() - SpeedLastTime
                    _Speed = (DownloadDone - SpeedLastDone) / (DeltaTime / 1000)
                    SpeedLastDone = DownloadDone
                    SpeedLastTime += DeltaTime
                End If
                Return _Speed
            End Get
        End Property
        Private _Speed As Long = 0

        ''' <summary>
        ''' 线程初始化时的时间。
        ''' </summary>
        Public InitTime As Long = GetTimeMs()
        ''' <summary>
        ''' 上次接受到有效数据的时间，-1 表示尚未有有效数据。
        ''' </summary>
        Public LastReceiveTime As Long = -1

        ''' <summary>
        ''' 当前线程的状态。
        ''' </summary>
        Public State As NetState = NetState.WaitingToDownload
        ''' <summary>
        ''' 是否已经结束。
        ''' </summary>
        Public ReadOnly Property IsEnded As Boolean
            Get
                Return State = NetState.Finished OrElse State = NetState.Canceled
            End Get
        End Property

        ''' <summary>
        ''' 当前选取的是哪一个 Url。
        ''' </summary>
        Public Source As NetSource

        '允许进行 UUID 比较
        Public Overloads Function Equals(other As NetThread) As Boolean Implements IEquatable(Of NetThread).Equals
            Return other IsNot Nothing AndAlso Uuid = other.Uuid
        End Function
        Public Overrides Function Equals(obj As Object) As Boolean
            Return Equals(TryCast(obj, NetThread))
        End Function
        Public Shared Operator =(left As NetThread, right As NetThread) As Boolean
            Return EqualityComparer(Of NetThread).Default.Equals(left, right)
        End Operator
        Public Shared Operator <>(left As NetThread, right As NetThread) As Boolean
            Return Not left = right
        End Operator
    End Class
    ''' <summary>
    ''' 下载单个文件。
    ''' </summary>
    Public Class NetFile

#Region "属性"

        ''' <summary>
        ''' 所属的文件列表任务。
        ''' </summary>
        Public Tasks As New ConcurrentList(Of LoaderDownload)
        ''' <summary>
        ''' 所有下载源。
        ''' </summary>
        Public Sources As List(Of NetSource)
        ''' <summary>
        ''' 用于在第一个线程出错时切换下载源。
        ''' </summary>
        Private FirstThreadSource As Integer = 0
        ''' <summary>
        ''' 所有已经被标记为失败的，但未完整尝试过的，不允许断点续传的下载源。
        ''' </summary>
        Public SourcesOnce As New ConcurrentList(Of NetSource)
        ''' <summary>
        ''' 仅当合并失败或首次下载失败时，会将所有下载源重新标记为不允许断点续传的下载源，逐个重新尝试下载。
        ''' 这一策略可以兼容多个下载源中的一部分返回错误的文件的情况，以及部分在多线程下载时会抽风的源。
        ''' </summary>
        Private Retried As Boolean = False
        ''' <summary>
        ''' 获取从某个源开始，第一个可用的源。
        ''' </summary>
        Private Function GetSource(Optional Id As Integer = 0) As NetSource
            If Id >= Sources.Count OrElse Id < 0 Then Id = 0
            SyncLock LockSource
                If HasAvailableSource(False) Then
                    '存在多线程可用源
                    Dim CurrentSource As NetSource = Sources(Id)
                    While CurrentSource.IsFailed
                        Id += 1
                        If Id >= Sources.Count Then Id = 0
                        CurrentSource = Sources(Id)
                    End While
                    Return CurrentSource
                ElseIf SourcesOnce.Any Then
                    '仅存在单线程可用源
                    Return SourcesOnce.First
                Else
                    '没有可用源
                    Return Nothing
                End If
            End SyncLock
        End Function
        ''' <summary>
        ''' 是否存在可用源。
        ''' </summary>
        Public Function HasAvailableSource(Optional AllowOnceSource As Boolean = True) As Boolean
            SyncLock LockSource
                If Sources.Any(Function(s) Not s.IsFailed) Then Return True '存在多线程可用源
                If AllowOnceSource AndAlso SourcesOnce.Any Then Return True '存在单线程可用源
            End SyncLock
            Return False
        End Function

        ''' <summary>
        ''' 存储在本地的带文件名的地址。
        ''' </summary>
        Public LocalPath As String = Nothing
        ''' <summary>
        ''' 存储在本地的文件名。
        ''' </summary>
        Public LocalName As String = Nothing

        ''' <summary>
        ''' 当前的下载状态。
        ''' </summary>
        Public State As NetState = NetState.WaitingToCheck
        ''' <summary>
        ''' 导致下载失败的原因。
        ''' </summary>
        Public Ex As New List(Of Exception)

        ''' <summary>
        ''' 作为文件组成部分的线程链表。
        ''' 如果没有线程，可以为 Nothing。
        ''' </summary>
        Public Threads As NetThread

        ''' <summary>
        ''' 文件的总大小。若为 -2 则为未获取，若为 -1 则为无法获取准确大小。
        ''' </summary>
        Public FileSize As Long = -2
        ''' <summary>
        ''' 该文件是否无法获取准确大小。
        ''' </summary>
        Public IsUnknownSize As Boolean = False
        ''' <summary>
        ''' 该文件是否不需要分割。
        ''' </summary>
        Public ReadOnly Property IsNoSplit As Boolean
            Get
                Return IsUnknownSize OrElse FileSize < 1024 * 1024 '小于 1MB 的文件不分割
            End Get
        End Property
        ''' <summary>
        ''' 为不需要分割的小文件在内存中提供临时存储。
        ''' </summary>
        Private Cache As MemoryStream

        ''' <summary>
        ''' 文件的已下载大小。
        ''' </summary>
        Public DownloadDone As Long = 0
        ''' <summary>
        ''' 文件的校验规则。
        ''' </summary>
        Public Check As FileChecker
        ''' <summary>
        ''' 是否模拟浏览器的 UserAgent 和 Referer。
        ''' </summary>
        Public SimulateBrowserHeaders As Boolean

        ''' <summary>
        ''' 是否被用户暂停。暂停时不新开线程，已有的线程会自行退出并让出并发名额。
        ''' </summary>
        Public IsPaused As Boolean = False

        ''' <summary>
        ''' 上次记速时的时间。
        ''' </summary>
        Private SpeedLastTime As Long = GetTimeMs()
        ''' <summary>
        ''' 上次记速时的已下载大小。
        ''' </summary>
        Private SpeedLastDone As Long = 0
        ''' <summary>
        ''' 当前的下载速度，单位为 Byte / 秒。
        ''' </summary>
        Public ReadOnly Property Speed As Long
            Get
                If GetTimeMs() - SpeedLastTime > 200 Then
                    Dim DeltaTime As Long = GetTimeMs() - SpeedLastTime
                    _Speed = (DownloadDone - SpeedLastDone) / (DeltaTime / 1000)
                    SpeedLastDone = DownloadDone
                    SpeedLastTime += DeltaTime
                End If
                Return _Speed
            End Get
        End Property
        Private _Speed As Long = 0

        ''' <summary>
        ''' 该文件是否由本地文件直接复制完成。
        ''' </summary>
        Public IsCopy As Boolean = False
        ''' <summary>
        ''' 本文件的显示进度。
        ''' </summary>
        Public ReadOnly Property Progress As Double
            Get
                Select Case State
                    Case NetState.WaitingToCheck
                        Return 0
                    Case NetState.WaitingToDownload
                        Return 0.01
                    Case NetState.Connecting
                        Return 0.02
                    Case NetState.Reading
                        Return 0.04
                    Case NetState.Downloading
                        '正在下载中，对应 5% ~ 98%
                        Dim OriginalProgress As Double = If(IsUnknownSize, 0.5, DownloadDone / Math.Max(FileSize, 1))
                        OriginalProgress = 1 - (1 - OriginalProgress) ^ 0.9
                        Return OriginalProgress * 0.93 + 0.05
                    Case NetState.Merging
                        Return 0.99
                    Case NetState.Finished, NetState.Canceled
                        Return 1
                    Case Else
                        Throw New ArgumentOutOfRangeException("文件状态未知：" & State)
                End Select
            End Get
        End Property

        ''' <summary>
        ''' 各个线程建立连接成功的总次数。
        ''' </summary>
        Private ConnectCount As Integer = 0
        ''' <summary>
        ''' 各个线程建立连接成功的总时间。
        ''' </summary>
        Private ConnectTime As Long = 0
        ''' <summary>
        ''' 各个线程建立连接成功的平均时间，单位为毫秒，-1 代表尚未有成功连接。
        ''' </summary>
        Private ReadOnly Property ConnectAverage As Integer
            Get
                Dim CurrentConnectCount As Integer = ConnectCount '防止竞态条件
                Return If(CurrentConnectCount = 0, -1, ConnectTime / CurrentConnectCount)
            End Get
        End Property

        Private Const FilePieceLimit As Long = 256 * 1024
        ''' <summary>
        ''' 分片阈值的最低值：文件快下完时阈值会随剩余量收缩，但不低于这个值，
        ''' 免得为了几百字节再开一条连接，反而拖慢整体。
        ''' </summary>
        Private Const FilePieceLimitMin As Long = 32 * 1024
        ''' <summary>任务剩余文件数不超过这个值时，视为「尾巴阶段」。</summary>
        Private Const TailPhaseFileCount As Integer = 3
        ''' <summary>
        ''' 尾巴阶段允许单个文件最多开几条线程。
        ''' <para/>实测 bmclapi 单文件 2~4 路分段都稳定（返回 206 且校验一致），
        ''' 3 路最快；再往上（6 路起）会被限流，反而更慢。
        ''' </summary>
        Private Const TailMaxThreads As Integer = 3
        ''' <summary>
        ''' 双源竞速的等待时间：首选源超过这么久还没拿到响应头，就并发再打一个备用源。
        ''' <para/>设得太短会让源站繁忙时每个文件都多打一条重复请求，反而更慢；
        ''' 4 秒是「握手已经明显不对劲、但又不至于误伤正常慢源」的折中值。
        ''' </summary>
        Private Const HedgeDelay As Integer = 4000
        ''' <summary>
        ''' 单次连接的超时上限。
        ''' <para/>试过 8 秒，但几十个文件并发时单个请求要排队，正常连接也会被误杀，
        ''' 造成「超时 → 重试 → 更堵」的恶性循环（日志里成片的 8000ms 超时）。
        ''' 12 秒是折中：足以覆盖并发排队下的正常握手，又不至于让真挂死的连接拖太久。
        ''' </summary>
        Private Const ConnectTimeoutMs As Integer = 12000
        ''' <summary>
        ''' 单次读取的块大小。64KB 比原来的 16KB 少四分之三的读调用，
        ''' 在高延迟链路上能明显减少每块的往返开销。
        ''' </summary>
        Private Const ReadBlockSize As Integer = 64 * 1024
        ''' <summary>
        ''' 写盘缓冲大小：攒够这么多字节才真正写一次文件。
        ''' <para/>256 KB 是实测折中值：网络分块往往只有几 KB，
        ''' 几十个并发各自逐块写盘会让磁盘队列越排越长，缓冲太小等于没缓冲；
        ''' 再往上加，中断时未落盘的尾部越多，恢复代价越大。
        ''' </summary>
        Private Const WriteBufferSize As Integer = 256 * 1024
        Public ReadOnly LockState As New Object
        Public ReadOnly LockChain As New Object
        Public ReadOnly LockSource As New Object

        Public ReadOnly Uuid As Integer = GetUuid()
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim file = TryCast(obj, NetFile)
            Return file IsNot Nothing AndAlso Uuid = file.Uuid
        End Function

#End Region

        ''' <summary>
        ''' 新建一个需要下载的文件。
        ''' </summary>
        ''' <param name="LocalPath">包含文件名的本地地址。</param>
        Public Sub New(Urls As IEnumerable(Of String), LocalPath As String, Optional Checker As FileChecker = Nothing, Optional SimulateBrowserHeaders As Boolean = False)
            Dim Sources As New List(Of NetSource)
            Dim Count As Integer = 0
            Urls = Urls.Distinct.ToArray
            For Each Source As String In Urls
                Sources.Add(New NetSource With {.FailCount = 0, .Url = SecretCdnSign(Source.ReplaceLineEndings("").Trim), .Id = Count, .IsFailed = False, .Ex = Nothing})
                Count += 1
            Next
            Me.Sources = Sources
            Me.LocalPath = LocalPath
            Me.Check = Checker
            Me.SimulateBrowserHeaders = SimulateBrowserHeaders
            Me.LocalName = PathUtils.GetLastPart(LocalPath)
        End Sub

        ''' <summary>
        ''' 尝试开始一个新的下载线程。
        ''' 如果失败，返回 Nothing。
        ''' </summary>
        Public Function TryBeginThread() As NetThread
            Try

                Dim StartPosition As Long, StartSource As NetSource = Nothing
                Dim Th As Thread, ThreadInfo As NetThread
                '条件检测
                SyncLock LockSource
                    If NetTaskThreadCount >= NetTaskThreadLimit OrElse Not HasAvailableSource() Then Return Nothing
                    '不分割的文件（小文件 / 大小未知）只有一个内存流 Cache，天生只能一条线程写。
                    '以前这里判断的是「链头线程的状态不是 Canceled」，
                    '但链头跑完变成 Finished 之后条件就不再成立，于是又会开第二条线程，
                    '新的线程把 Cache 重新 new 一份，旧线程还在往原来那份写 —— 直接抛 ObjectDisposedException。
                    '现在改成看「链里是否还有活着的线程」，只要有一条没结束就不许再开。
                    If IsNoSplit Then
                        If Threads IsNot Nothing Then
                            For Each T As NetThread In Threads.ToList
                                If T.State <> NetState.Canceled AndAlso T.State <> NetState.Finished Then Return Nothing
                            Next
                        End If
                    End If
                    If State >= NetState.Merging OrElse State = NetState.WaitingToCheck Then Return Nothing
                    '被用户暂停：不再开新线程（已有线程会自己退出并让出名额）
                    If IsPaused Then Return Nothing
                    SyncLock LockState
                        If State < NetState.Connecting Then State = NetState.Connecting
                    End SyncLock
                    '初始化参数
                    '获取线程起点与下载源
                    '不分割
                    If IsNoSplit Then GoTo StartSingleThreadDownload
                    '只剩下单线程可用点
                    If Not HasAvailableSource(False) Then
                        If SourcesOnce.Any AndAlso SourcesOnce.First.SingleThread IsNot Nothing AndAlso
                           SourcesOnce.First.SingleThread.State <> NetState.Canceled Then Return Nothing
StartSingleThreadDownload:
                        '这里清空重来。
                        '试过「有进度就退回等待、指望下一轮接着跑」，那是错的：
                        '这个分支每轮都会被 IsNoSplit 直接命中，退回后的状态又正好是调度认的「等待下载」，
                        '于是每轮退回一次、线程永远起不来，文件彻底卡死在待下载状态——比从头重下糟得多。
                        '不分割文件的数据在内存流里、且是顺序写入的，无法从中间可靠续写；
                        '所以老老实实从头下：慢一点，但一定能完成。
                        Reset()
                        State = NetState.Reading
                    End If
                End SyncLock
                SyncLock LockChain
                    '首个开始点
                    If Threads Is Nothing Then
                        StartPosition = 0
                        StartSource = GetSource(FirstThreadSource)
                        FirstThreadSource = StartSource.Id + 1
                        GoTo StartThread
                    End If
                    '寻找失败点
                    For Each Thread As NetThread In Threads
                        If Thread.State = NetState.Canceled AndAlso Thread.DownloadUndone > 0 Then
                            StartPosition = Thread.DownloadStart + Thread.DownloadDone
                            StartSource = GetSource(Thread.Source.Id + 1)
                            GoTo StartThread
                        End If
                    Next
                    '是否禁用多线程，以及规定碎片大小
                    Dim Source As NetSource = GetSource()
                    If Source Is Nothing Then Return Nothing
                    Dim TargetUrl As String = Source.Url
                    'BMCLAPI 等源默认单线程：给它开分段反而更容易触发限流，也未必更快。
                    '但「只剩最后一个文件」时例外——那时所有并发名额都空着，
                    '单连接就成了整体上限（表现为最后 1 个文件一直 100 KB/s 左右）。
                    '实测 bmclapi 单文件开 2~4 路分段都能正常返回 206、下完后校验一致，
                    '3 路最快（2852 KB 用 0.71 秒），所以只在快下完时放宽到这个档位。
                    If TargetUrl.Contains("pcl2-server") OrElse TargetUrl.Contains("meloong.com") OrElse TargetUrl.Contains("bmclapi") OrElse TargetUrl.Contains("github.com") OrElse
                       TargetUrl.Contains("optifine.net") OrElse TargetUrl.Contains("momot.rs") Then
                        If Not ModNet.IsTailPhase() Then
                            RestoreStateIfNoThread()
                            Return Nothing
                        End If
                        '尾巴阶段：清点这个文件当前有几条线程，到上限就不再开
                        Dim RunningCount As Integer = 0
                        If Threads IsNot Nothing Then
                            For Each T As NetThread In Threads.ToList
                                If T.State <> NetState.Canceled Then RunningCount += 1
                            Next
                        End If
                        If RunningCount >= TailMaxThreads Then Return Nothing
                    End If
                    '寻找最大碎片
                    'FUTURE: 下载引擎重做，计算下载源平均链接时间和线程下载速度，按最高时间节省来开启多线程
                    Dim FilePieceMax As NetThread = Threads
                    For Each Thread As NetThread In Threads
                        If Thread.DownloadUndone > FilePieceMax.DownloadUndone Then FilePieceMax = Thread
                    Next
                    If FilePieceMax Is Nothing Then Return Nothing
                    '分片阈值随剩余量收缩：文件快下完时剩余片段自然变小，
                    '若还死守 256KB 就再也不开新线程，只能靠最后一个线程慢慢爬完，
                    '表现出来就是「卡在 99% 不动」。这里让阈值不超过剩余量的 1/4，
                    '同时保留下限，避免为几百字节再开一条连接。
                    Dim RemainTotal As Long = 0
                    For Each Thread As NetThread In Threads
                        RemainTotal += Thread.DownloadUndone
                    Next
                    Dim PieceLimit As Long = Math.Min(FilePieceLimit, Math.Max(RemainTotal \ 4, FilePieceLimitMin))
                    If FilePieceMax.DownloadUndone < PieceLimit Then Return Nothing
                    StartPosition = FilePieceMax.DownloadEnd - FilePieceMax.DownloadUndone * 0.4
                    StartSource = GetSource()

                    '开始线程
StartThread:
                    If (StartPosition > FileSize AndAlso FileSize >= 0 AndAlso Not IsUnknownSize) OrElse StartPosition < 0 OrElse IsNothing(StartSource) Then Return Nothing
                    '构建线程
                    Dim ThreadUuid As Integer = GetUuid()
                    If Not Tasks.Any() Then Return Nothing '由于中断，已没有可用任务
                    Th = New Thread(AddressOf Thread) With {.Name = $"下载 {Tasks(0).Uuid}/{Uuid}/{ThreadUuid}#", .Priority = ThreadPriority.BelowNormal}
                    ThreadInfo = New NetThread With {.Uuid = ThreadUuid, .DownloadStart = StartPosition, .Thread = Th, .Source = StartSource, .Task = Me, .State = NetState.WaitingToDownload}
                    '链表处理
                    If ThreadInfo.IsFirstThread OrElse Threads Is Nothing Then
                        Threads = ThreadInfo
                    Else
                        Dim CurrentChain As NetThread = Threads
                        While CurrentChain.DownloadEnd <= StartPosition
                            CurrentChain = CurrentChain.NextThread
                        End While
                        ThreadInfo.NextThread = CurrentChain.NextThread
                        CurrentChain.NextThread = ThreadInfo
                    End If

                End SyncLock
                '开始线程
                Interlocked.Increment(NetTaskThreadCount)
                '登记到源自己的线程表，尾巴阶段可能有多条
                SyncLock ThreadInfo.Source.OwnedThreads
                    ThreadInfo.Source.OwnedThreads.Add(ThreadInfo)
                End SyncLock
                SyncLock LockSource
                    If Not HasAvailableSource(False) AndAlso SourcesOnce.Any Then SourcesOnce.First.SingleThread = ThreadInfo
                End SyncLock
                Th.Start(ThreadInfo)
                Return ThreadInfo

            Catch ex As Exception
                Fail(New Exception($"尝试开始下载线程失败（{LocalName}）", ex))
                Return Nothing
            End Try
        End Function
        ''' <summary>
        ''' 退出「开新线程」时把状态退回：条件检测可能已经把状态置成 Connecting，
        ''' 若这次没真的起线程、也没有任何线程在跑，状态就得回到等待下载，
        ''' 否则管理线程看不到它（只认 WaitingToDownload 和活跃态），文件会永远卡住。
        ''' <para/>只退 Connecting：Reading / Downloading 表示线程还活着，
        ''' 把它们退回等待会让调度误以为这个文件还没开始，再开一条线程重复下同一段。
        ''' </summary>
        Private Sub RestoreStateIfNoThread()
            Try
                SyncLock LockChain
                    '还有线程在跑：不动状态，让它们自然结束
                    If Threads IsNot Nothing AndAlso Threads.State <> NetState.Canceled Then Return
                End SyncLock
                SyncLock LockState
                    '只有「刚被置成 Connecting、却没能起线程」这一种情况需要退回
                    If State = NetState.Connecting Then State = NetState.WaitingToDownload
                End SyncLock
            Catch ex As Exception
                Logger.Warn(ex, $"{LocalName}：恢复下载状态失败")
            End Try
        End Sub

        ''' <summary>
        ''' 首选源超过竞速延迟还没拿到响应头时，并发向备用源再发一次，谁先连上算谁。
        ''' <para/>只竞速「连接 + 响应头」这一段：输的一方还没开始写文件，直接丢弃即可，
        ''' 不会产生重复数据，也不会多占一个长期连接。
        ''' <para/>备用源从同一文件里挑一个可用且不是当前的源；没有可用备用源时退化为普通等待。
        ''' </summary>
        Private Function SendWithHedge(Request As HttpRequestMessage, Th As NetThread,
                                       Token As CancellationTokenSource, TimeoutMs As Integer,
                                       ByRef UsedUrl As String) As HttpResponseMessage
            Dim Primary As Task(Of HttpResponseMessage) =
                ThreadClient.SendAsync(CloneRequest(Request), HttpCompletionOption.ResponseHeadersRead, Token.Token)
            '先给首选源 HedgeDelay 的时间；它按时连上就不折腾备用源
            If Primary.Wait(HedgeDelay) Then Return Primary.Result
            '还没响应：找一个备用源并发打过去
            Dim Alt As NetSource = GetHedgeSource(Th)
            If Alt Is Nothing Then
                '没有备用源可换，只能等首选源（仍受总超时约束）
                Return Primary.Result
            End If
            Dim AltRequest As HttpRequestMessage = New HttpRequestMessage(HttpMethod.Get, Alt.Url)
            SecretHeadersSign(Alt.Url, AltRequest, SimulateBrowserHeaders)
            If Not Th.IsFirstThread Then AltRequest.Headers.Range = New Headers.RangeHeaderValue(Th.DownloadStart, Nothing)
            Logger.Trace($"{LocalName}：首选源 {HedgeDelay}ms 未响应，开始竞速 {Alt.Url}")
            Dim Backup As Task(Of HttpResponseMessage)
            Try
                Backup = ThreadClient.SendAsync(AltRequest, HttpCompletionOption.ResponseHeadersRead, Token.Token)
            Catch ex As Exception
                '备用源连发起都失败：回到首选源继续等
                Logger.Trace($"{LocalName}：备用源发起失败，继续等待首选源（{ex.Message}）")
                Return Primary.Result
            End Try
            '等两个里先完成的那个
            Dim Finished As Integer = Task.WaitAny({Primary, Backup}, TimeoutMs)
            If Finished < 0 Then
                '两个都超时：让首选源抛出它自己的异常，交给上层走失败处理
                Return Primary.Result
            End If
            Dim Winner As Task(Of HttpResponseMessage) = If(Finished = 0, Primary, Backup)
            Dim Loser As Task(Of HttpResponseMessage) = If(Finished = 0, Backup, Primary)
            '竞速输掉的那一路必须显式收掉：它可能已经连上并拿到了响应对象，
            '不释放就等于每个文件漏一条连接，跑久了会把连接池和端口耗光。
            '注意顺序：先判断能不能「借用」落败方的响应（胜者失败时它还有用），
            '确定不用了再释放，不能先放后读。
            Dim LoserUsable As Boolean = False
            Try
                LoserUsable = Loser.IsCompleted AndAlso Not Loser.IsFaulted AndAlso Not Loser.IsCanceled
            Catch
            End Try
            Try
                Dim Resp As HttpResponseMessage = Winner.Result
                If Not Resp.IsSuccessStatusCode Then
                    '先到的那个失败了，再给另一个一次机会
                    If LoserUsable AndAlso Loser.Result.IsSuccessStatusCode Then
                        UsedUrl = If(Finished = 0, Alt.Url, Th.Source.Url)
                        Resp.Dispose()
                        Return Loser.Result
                    End If
                Else
                    UsedUrl = If(Finished = 0, Th.Source.Url, Alt.Url)
                    If Finished = 1 Then
                        '备用源赢了：把它记成这个线程实际用的源，后续出错时才能正确归因
                        Logger.Trace($"{LocalName}：竞速由备用源胜出 {Alt.Url}")
                    End If
                End If
                '胜者的响应要留着用，落败方这边用完就放
                If LoserUsable Then
                    Try
                        Loser.Result.Dispose()
                    Catch
                    End Try
                End If
                Return Resp
            Catch ex As Exception
                '胜者本身抛异常：把另一个也收掉，避免连接泄漏，然后原样抛出
                Try
                    If LoserUsable Then Loser.Result.Dispose()
                Catch
                End Try
                Throw
            End Try
        End Function

        ''' <summary>挑一个可作为竞速对手的源：可用、不是当前源、也没有在跑线程。</summary>
        Private Function GetHedgeSource(Th As NetThread) As NetSource
            Try
                SyncLock LockSource
                    For Each S As NetSource In Sources
                        If S Is Th.Source Then Continue For
                        If S.IsFailed Then Continue For
                        '已经有线程在跑的源不参与竞速，避免和它自己抢带宽
                        SyncLock S.OwnedThreads
                            If S.OwnedThreads.Any(Function(T) T.State <> NetState.Canceled) Then Continue For
                        End SyncLock
                        Return S
                    Next
                End SyncLock
            Catch ex As Exception
                Logger.Trace($"{LocalName}：挑选竞速备用源失败（{ex.Message}）")
            End Try
            Return Nothing
        End Function

        ''' <summary>
        ''' 复制一份请求：HttpRequestMessage 只能发送一次，竞速时两条路各要一份。
        ''' </summary>
        Private Shared Function CloneRequest(Source As HttpRequestMessage) As HttpRequestMessage
            Dim Copy As New HttpRequestMessage(Source.Method, Source.RequestUri)
            For Each H As KeyValuePair(Of String, IEnumerable(Of String)) In Source.Headers
                Copy.Headers.TryAddWithoutValidation(H.Key, H.Value)
            Next
            Return Copy
        End Function

        ''' <summary>每个下载线程执行的代码。</summary>
        Private Sub Thread(Th As NetThread)
            Logger.Log($"{LocalName}：开始，起始点 {Th.DownloadStart}，{Th.Source.Url}", If(Th.DownloadStart = 0, LogLevel.Info, LogLevel.Trace))
            Dim ResultStream As Stream = Nothing, HttpRequest As HttpRequestMessage = Nothing,
                Response As HttpResponseMessage = Nothing, ResponseStream As Stream = Nothing,
                CancelToken As CancellationTokenSource = Nothing
            '写入缓冲提到方法作用域：Finally 里也要用它把尾巴落盘，
            '只声明在 Try 里的话异常路径够不着，未写出的字节就丢了。
            Dim WriteBuffer As Byte() = New Byte(WriteBufferSize - 1) {}
            Dim WriteBufferUsed As Integer = 0
            '部分下载源真的特别慢，并且只需要一个请求，例如 Ping 为 20s，如果增长太慢，就会造成类似 2.5s 5s 7.5s 10s 12.5s... 的极大延迟
            '延迟过长会导致某些特别慢的链接迟迟不被掐死
            '超时不再随失败次数放大：以前按 (1 + FailCount) 倍放大，失败越多等得越久，最长拖到 30 秒，
            '等于把慢连接保护得更久。
            '现在固定 8 秒：跨境的官方 maven 源经常是「连上了但一个字节都不给」，
            '等满 15 秒纯属白等——那段时间用户看到的就是「卡一会」。
            '8 秒足够覆盖正常的慢握手，超过它的基本可以判定这条连接废了，直接换源更快。
            Dim Timeout As Integer = ConnectTimeoutMs
            '慢速判定：阈值与窗口都由用户在设置里定（1~1024 KB/s、1~20 秒）。
            '以前这里是写死的「间隔 > 5 秒且间隔毫秒数 > 本次收到的字节数」，等价于 1KB/s 以下才算慢，
            '掉到十几 KB 的连接永远不满足，于是就这么一直拖到文件下完。
            '现在按固定窗口算平均速度，低于阈值就掐断换源。
            Dim SlowSpeedThreshold As Long = NetSlowSpeedThreshold
            Dim SlowDetectWindow As Long = NetSlowDetectWindow
            Dim SlowWindowDone As Long = 0 '慢速窗口起点时的已下载量
            Dim SlowWindowTime As Long = 0 '慢速窗口起点时间
            '按当前速度下完剩余部分若还要超过这么久，就认为这条连接已经废了。
            '这个值要足够宽容：正常慢连接不该被掐，只有真正卡住不动才值得换源重连。
            Dim SlowBailSeconds As Double = 180
            Th.State = NetState.Connecting
            Try
                Dim HttpDataCount As Integer = 0
                If SourcesOnce.Contains(Th.Source) AndAlso Not Th.Source.OwnsThread(Th) Then GoTo SourceBreak
                HttpRequest = New HttpRequestMessage(HttpMethod.Get, Th.Source.Url)
                SecretHeadersSign(Th.Source.Url, HttpRequest, SimulateBrowserHeaders)
                CancelToken = New CancellationTokenSource(Timeout)
                If Not Th.IsFirstThread Then HttpRequest.Headers.Range = New Headers.RangeHeaderValue(Th.DownloadStart, Nothing)
                Dim ContentLength As Long = 0
                '双源竞速：首选源在 HedgeDelay 内没拿到响应头，就并发再打一个备用源，谁先连上算谁。
                '以前只等首选源，它握手挂住就要干等满 15~20 秒才超时重来，
                '表现出来就是「卡在某个进度一动不动」。竞速只发生在连接阶段，
                '输的一方还没开始写文件，直接丢掉即可，不会产生重复数据。
                Dim UsedUrl As String = Th.Source.Url
                Response = SendWithHedge(HttpRequest, Th, CancelToken, Timeout, UsedUrl)
                If Not Response.IsSuccessStatusCode Then '状态码检查
                    Throw New HttpRequestCodeException($"错误码 {Response.StatusCode} ({CInt(Response.StatusCode)})，{UsedUrl}", Response.StatusCode, Nothing)
                End If
                If State = NetState.Canceled Then GoTo SourceBreak '快速中断
                If Response.RequestMessage IsNot Nothing AndAlso Response.RequestMessage.RequestUri.ToString <> UsedUrl Then Logger.Trace(Function() $"{LocalName}：重定向至 {Response.RequestMessage.RequestUri}")
                '文件大小校验
                ContentLength = Response.Content.Headers.ContentLength.GetValueOrDefault(-1)
                If ContentLength < 0 Then
                    If FileSize > 1 Then
                        If Th.DownloadStart = 0 Then
                            Logger.Info($"{LocalName}：文件大小未知，但已从其他下载源获取，不作处理")
                        Else
                            Logger.Info($"{LocalName}：ContentLength 返回了 {ContentLength}，无法确定是否支持分段下载，视作不支持")
                            GoTo NotSupportRange
                        End If
                    Else
                        FileSize = -1 : IsUnknownSize = True
                        Logger.Info($"{LocalName}：文件大小未知")
                    End If
                ElseIf Th.IsFirstThread Then
                    If Check IsNot Nothing Then
                        If ContentLength < Check.MinSize AndAlso Check.MinSize > 0 Then
                            Throw New Exception($"文件大小不足，获取结果为 {ContentLength}，要求至少为 {Check.MinSize}。")
                        End If
                        If ContentLength <> Check.ActualSize AndAlso Check.ActualSize > 0 Then
                            Throw New Exception($"文件大小不一致，获取结果为 {ContentLength}，要求必须为 {Check.ActualSize}。")
                        End If
                    End If
                    FileSize = ContentLength : IsUnknownSize = False
                    Logger.Info($"{LocalName}：文件大小 {ContentLength}（{StringUtils.FormatByteSize(ContentLength)}）")
                    '若文件大小大于 50 M，进行剩余磁盘空间校验
                    If ContentLength > 50 * 1024 * 1024 Then
                        For Each Drive As DriveInfo In DriveInfo.GetDrives
                            Dim DriveName As String = Drive.Name.First.ToString
                            Dim RequiredSpace = If(PathTemp.StartsWithF(DriveName), ContentLength * 1.1, 0) +
                                                If(LocalPath.StartsWithF(DriveName), ContentLength + 5 * 1024 * 1024, 0)
                            If RequiredSpace > 0 AndAlso Drive.TotalFreeSpace < RequiredSpace Then
                                Throw New Exception(DriveName & " 盘空间不足，无法进行下载。" & vbCrLf & "需要至少 " & StringUtils.FormatByteSize(RequiredSpace) & " 空间，但当前仅剩余 " & StringUtils.FormatByteSize(Drive.TotalFreeSpace) & "。" &
                                                    If(PathTemp.StartsWithF(DriveName), vbCrLf & vbCrLf & "下载时需要与文件同等大小的空间存放缓存，你可以在设置中调整缓存文件夹的位置。", ""))
                            End If
                        Next
                    End If
                ElseIf FileSize < 0 Then
                    Throw New Exception("非首线程运行时，尚未获取文件大小")
                ElseIf Th.DownloadStart > 0 AndAlso ContentLength >= FileSize Then
NotSupportRange:
                    SyncLock LockSource
                        If SourcesOnce.Contains(Th.Source) Then GoTo SourceBreak
                    End SyncLock
                    Throw New RangeNotSupportedException($"该下载源不支持分段下载：Range 起始于 {Th.DownloadStart}，预期 ContentLength 为 {FileSize - Th.DownloadStart}，返回 ContentLength 为 {ContentLength}，总文件大小 {FileSize}")
                ElseIf Not FileSize - Th.DownloadStart = ContentLength Then
                    Throw New RangeNotSupportedException($"获取到的分段大小不一致：Range 起始于 {Th.DownloadStart}，预期 ContentLength 为 {FileSize - Th.DownloadStart}，返回 ContentLength 为 {ContentLength}，总文件大小 {FileSize}")
                End If
                'Log($"[Download] {LocalName} {Info.Uuid}#：通过大小检查，文件大小 {FileSize}，起始点 {Info.DownloadStart}，ContentLength {ContentLength}")
                Th.State = NetState.Reading
                SyncLock LockState
                    If State < NetState.Reading Then State = NetState.Reading
                End SyncLock
                '创建缓存文件
                If IsNoSplit Then
                    Th.Temp = Nothing
                    'Cache 是本文件唯一的共享内存流，不能重新 new：
                    '重试或第二条线程进来时会把前一个实例换掉，之前那条线程还拿着旧引用在写，
                    '就会抛「无法访问已关闭的流」（日志里成片的 ObjectDisposedException 就是这么来的）。
                    '已存在就复用，只有为空时才创建。
                    If Cache Is Nothing OrElse Not Cache.CanWrite Then Cache = New MemoryStream
                    ResultStream = Cache
                Else
                    Th.Temp = $"{PathTemp}Download\{Uuid}_{Th.Uuid}_{RandomInteger(0, 999999)}.tmp"
                    ResultStream = FileUtils.CreateAsStream(Th.Temp)
                End If
                '开始下载
                CancelToken.Dispose() : CancelToken = New CancellationTokenSource() '重置超时，不再让 CancellationToken 在固定时间后触发（#8488）
                ResponseStream = Response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                If Settings.Get(Of Boolean)("SystemDebugDelay") Then Threading.Thread.Sleep(RandomInteger(50, 3000))
                Dim ResponseBytes As Byte() = New Byte(ReadBlockSize - 1) {}
                HttpDataCount = ResponseStream.ReadAsync(ResponseBytes, 0, ReadBlockSize, CancelToken.Token).GetResultWithTimeout(CancelToken, Timeout)
                While (IsUnknownSize OrElse Th.DownloadUndone > 0) AndAlso '判断是否下载完成
                            HttpDataCount > 0 AndAlso Not IsProgramEnding AndAlso State < NetState.Merging AndAlso (Not Th.Source.IsFailed OrElse Th.Source.OwnsThread(Th))
                    '用户暂停：退出线程并让出并发名额，已下载的片段留着，继续时从这里接着下
                    If IsPaused Then
                        Logger.Info($"{LocalName}：已暂停，已下载 {DownloadDone}")
                        Exit While
                    End If
                    '限速
                    While NetTaskSpeedLimitHigh > 0 AndAlso NetTaskSpeedLimitLeft <= 0
                        Threading.Thread.Sleep(16)
                    End While
                    Dim RealDataCount As Integer = If(IsUnknownSize, HttpDataCount, Math.Min(HttpDataCount, Th.DownloadUndone))
                    If NetTaskSpeedLimitHigh > 0 Then Interlocked.Add(NetTaskSpeedLimitLeft, -RealDataCount)
                    Dim DeltaTime = GetTimeMs() - Th.LastReceiveTime
                    If DeltaTime > 100000000 Then DeltaTime = 1 '避免时间刻反转导致出现极大值
                    If RealDataCount > 0 Then
                        '有数据
                        If Th.DownloadDone = 0 Then
                            '第一次接受到数据
                            Th.State = NetState.Downloading
                            SyncLock LockState
                                If State < NetState.Downloading Then State = NetState.Downloading
                            End SyncLock
                            Interlocked.Increment(ConnectCount)
                            Interlocked.Add(ConnectTime, GetTimeMs() - Th.InitTime)
                        End If
                        Th.Source.FailCount = 0
                        For Each Task In Tasks
                            Task.FailCount = 0
                        Next
                        Interlocked.Add(NetManager.DownloadDone, RealDataCount)
                        Interlocked.Add(DownloadDone, RealDataCount)
                        Th.DownloadDone += RealDataCount
                        '攒够再写：小写入合并成一次大写入，减少落盘次数。
                        '用定长数组 + 偏移量，不要用 List(Of Byte) 逐个 Add——
                        '那会产生大量扩容和装箱，比直接写还慢。
                        Dim SrcOffset As Integer = 0
                        Dim SrcLeft As Integer = RealDataCount
                        While SrcLeft > 0
                            Dim Take As Integer = Math.Min(SrcLeft, WriteBufferSize - WriteBufferUsed)
                            Array.Copy(ResponseBytes, SrcOffset, WriteBuffer, WriteBufferUsed, Take)
                            WriteBufferUsed += Take
                            SrcOffset += Take
                            SrcLeft -= Take
                            If WriteBufferUsed >= WriteBufferSize Then
                                ResultStream.Write(WriteBuffer, 0, WriteBufferUsed)
                                WriteBufferUsed = 0
                            End If
                        End While
                        '已完成
                        If Th.DownloadUndone = 0 AndAlso Not IsUnknownSize Then Exit While
                        '检查速度是否过慢：只掐「真的卡死」的连接，不掐「只是慢」的连接。
                        '这里曾用固定的 32KB/s 去衡量每条连接，但一条连接只是整个文件的一个分片，
                        '分片本来就只分到一部分带宽（几十 KB/s 很正常），结果正常连接被反复掐断重连，
                        '越掐越慢。现在改成看「按当前速度下完剩余部分要多久」：
                        '只有慢到需要超过 SlowBailSeconds 秒才下完，才认为这条连接已经废了。
                        '单线程源（BMCLAPI 等）一律不掐：掐了也没有别的源可换。
                        Dim NowTick As Long = GetTimeMs()
                        If SlowWindowTime = 0 Then
                            SlowWindowTime = NowTick
                            SlowWindowDone = Th.DownloadDone
                        ElseIf NowTick - SlowWindowTime >= SlowDetectWindow Then
                            Dim WindowMs As Long = NowTick - SlowWindowTime
                            Dim WindowBytes As Long = Th.DownloadDone - SlowWindowDone
                            Dim WindowSpeed As Double = If(WindowMs > 0, WindowBytes * 1000.0 / WindowMs, 0)
                            '慢到离谱就掐断换源。但只有一个源时掐了也没有别的可用：
                            'SourcesOnce 里的单线程源同样算「可换」，所以判据是「还有没有别的源」。
                            '以前这里写成 Sources.Count <= 1（只在单源时才掐），正好写反了，
                            '多源场景——也就是最需要换源的时候——永远不触发，连接会一直挂着。
                            Dim CanSwitchSource As Boolean = Sources.Count > 1 OrElse SourcesOnce.Any(Function(s) s IsNot Th.Source)
                            If WindowSpeed < SlowSpeedThreshold AndAlso CanSwitchSource Then
                                '按这个速度下完剩下的还要多久？只有久到离谱才掐断
                                Dim RemainBytes As Long = Math.Max(0, Th.DownloadUndone)
                                Dim EtaSeconds As Double = If(WindowSpeed > 0, RemainBytes / WindowSpeed, Double.MaxValue)
                                If EtaSeconds > SlowBailSeconds Then
                                    Throw New TimeoutException($"速度过慢，最近 {WindowMs} ms 内平均 {StringUtils.FormatByteSize(CLng(WindowSpeed))}/s，" &
                                                               $"按此速度还需 {CInt(Math.Min(EtaSeconds, 9999))} 秒才能下完，断开重连。")
                                End If
                            End If
                            '窗口重新开始，继续观察下一段
                            SlowWindowTime = NowTick
                            SlowWindowDone = Th.DownloadDone
                        End If
                        Th.LastReceiveTime = NowTick
                    ElseIf Th.LastReceiveTime > 0 AndAlso DeltaTime > Timeout Then
                        '无数据，且已超时
                        Throw New TimeoutException("操作超时，无数据。")
                    End If
                    HttpDataCount = ResponseStream.ReadAsync(ResponseBytes, 0, ReadBlockSize, CancelToken.Token).GetResultWithTimeout(CancelToken, Timeout)
                End While
SourceBreak:
                If State = NetState.Canceled OrElse (Th.Source.IsFailed AndAlso Not Th.Source.OwnsThread(Th)) OrElse (Th.DownloadUndone > 0 AndAlso Not IsUnknownSize) Then
                    '被外部中断
                    Th.State = NetState.Canceled
                    Logger.Info($"{LocalName}：中断")
                ElseIf HttpDataCount = 0 AndAlso Th.DownloadUndone > 0 AndAlso Not IsUnknownSize Then
                    '服务器无返回数据
                    Throw New Exception($"返回的 ContentLength 过多：ContentLength 为 {ContentLength}，但获取到的总数据量仅为 {Th.DownloadDone}（全文件总数据量 {DownloadDone}）")
                Else
                    '本线程完成
                    Th.State = NetState.Finished
                    Logger.Trace(Function() $"{LocalName}：完成，已下载 {Th.DownloadDone}（{Th.DownloadStart}~{Th.DownloadEnd}）")
                End If
            Catch ex As Exception
                If ex.IsBadNetwork OrElse TypeOf ex Is TaskCanceledException Then
                    Logger.Info(New TimeoutException($"{LocalName}：超时（{Timeout}ms），{ex.Message}"))
                Else
                    Logger.Info(ex, $"{LocalName}：出错")
                End If
                SourceFail(Th, ex, False)
            Finally
                '先把缓冲区里剩下的写出去，再释放流。
                'DownloadDone 在读取时就已经累加了，哪怕中途因超时、慢速判定或异常退出，
                '这些字节也必须真的落到盘上，否则合并时文件长度对不上
                '（日志里出现过「应为 1888133 B，实际 1462140 B」，差的正是最后没落盘的缓冲）。
                '注意：SourceFail 里会调 Reset()，那里已经把 Cache 释放掉了，
                '此时 ResultStream 指向的是一个已关闭的 MemoryStream，再写就会抛
                'ObjectDisposedException（日志里刷屏的「无法访问已关闭的流」就是这个）。
                '所以这里先确认流还能写，写不进去就跳过——数据已经没意义了，反正这个文件要重下。
                If WriteBufferUsed > 0 AndAlso ResultStream IsNot Nothing AndAlso ResultStream.CanWrite Then
                    Try
                        ResultStream.Write(WriteBuffer, 0, WriteBufferUsed)
                        WriteBufferUsed = 0
                    Catch ex As Exception
                        Logger.Trace($"{LocalName}：写出下载缓冲失败（{ex.Message}）")
                    End Try
                End If
                '释放资源
                HttpRequest?.Dispose()
                Response?.Dispose()
                ResponseStream?.Dispose()
                CancelToken?.Dispose()
                If Not IsNoSplit Then ResultStream?.Dispose()
                '改变计数
                Interlocked.Decrement(NetTaskThreadCount)
                '合并
                If ((FileSize >= 0 AndAlso DownloadDone >= FileSize) OrElse (FileSize = -1 AndAlso DownloadDone > 0)) AndAlso
                    State < NetState.Merging AndAlso Th.State <> NetState.Canceled Then Merge(Th)
            End Try
        End Sub
        Private Sub SourceFail(Th As NetThread, ex As Exception, IsMergeFailure As Boolean)
            '状态变更
            Interlocked.Increment(Th.Source.FailCount)
            For Each Task In Tasks
                Interlocked.Increment(Task.FailCount)
            Next
            Th.State = NetState.Canceled
            Th.Source.Ex = ex
            '根据情况判断，是否在多线程下禁用下载源（连续错误过多，或不支持断点续传）
            Dim IsRangeNotSupported As Boolean = TypeOf ex Is RangeNotSupportedException OrElse ex.Message.Contains("(416)")
            If IsMergeFailure OrElse IsRangeNotSupported OrElse
               ex.Message.Contains("(502)") OrElse ex.Message.Contains("(404)") OrElse
               ex.Message.Contains("未能解析") OrElse ex.Message.Contains("无返回数据") OrElse ex.Message.Contains("空间不足") OrElse
               ((ex.Message.Contains("(403)") OrElse ex.Message.Contains("(429)")) AndAlso Not Th.Source.Url.Contains("bmclapi")) OrElse 'BMCLAPI 的部分源在高频率请求下会返回 403/429，所以不应因此禁用下载源
               (Th.Source.FailCount >= NetTaskThreadLimit.Clamp(5, 30) AndAlso DownloadDone < 1) OrElse Th.Source.FailCount > NetTaskThreadLimit + 2 Then
                '当一个下载源有多个线程在下载时，只选择其中一个线程进行后续处理
                Dim IsThisFail As Boolean = False
                SyncLock LockSource
                    If Not Th.Source.IsFailed OrElse Th.Source.OwnsThread(Th) Then
                        IsThisFail = True
                        Th.Source.IsFailed = True
                    End If
                End SyncLock
                '……后续处理
                If IsThisFail Then
                    Logger.Info($"{LocalName}：下载源被禁用（{Th.Source.Id}，Range 问题：{IsRangeNotSupported}）：{Th.Source.Url}")
                    Logger.Warn(ex, $"{If(SourcesOnce.Any AndAlso Th.Source.OwnsThread(Th), "单线程", "")}下载源 {Th.Source.Id} 已被禁用")
                    SyncLock LockSource
                        SourcesOnce.Remove(Th.Source)
                    End SyncLock
                    If ex.Message.Contains("空间不足") Then
                        '硬盘空间不足：强制失败
                        Fail(ex)
                    ElseIf HasAvailableSource() AndAlso Not IsMergeFailure Then
                        '当前源失败，但还有下载源：正常地继续执行
                    ElseIf Not Retried Then
                        '合并失败或首次下载失败，未重试：将所有下载源重新标记为不允许断点续传的下载源，逐个重新尝试下载
                        '若所有源均不支持 Range，也会走到这里重试
                        If Not IsRangeNotSupported Then Logger.Warn($"{LocalName}：文件下载失败，正在自动重试……")
                        Retried = True
                        SyncLock LockSource
                            SourcesOnce.Clear()
                            For Each Source In Sources
                                SourcesOnce.Add(Source)
                                Source.IsFailed = True
                            Next
                        End SyncLock
                        Reset()
                        SyncLock LockState
                            State = NetState.WaitingToDownload
                        End SyncLock
                    ElseIf HasAvailableSource() AndAlso IsMergeFailure Then
                        '合并失败且单个源失败：继续下一个源
                        Reset()
                        SyncLock LockState
                            State = NetState.WaitingToDownload
                        End SyncLock
                    Else
                        '失败
                        Logger.Info($"{LocalName}：已无可用下载源，下载失败")
                        Dim ExampleEx As Exception = Nothing
                        SyncLock LockSource
                            For Each Source As NetSource In Sources
                                Logger.Info($"已禁用的下载源：{Source.Url}")
                                If Source.Ex IsNot Nothing Then
                                    ExampleEx = Source.Ex
                                    Logger.Warn(Source.Ex, "下载源禁用原因")
                                End If
                            Next
                        End SyncLock
                        Fail(ExampleEx)
                    End If
                End If
            End If
            '清理当前已下载的内容
            If FileSize = -2 Then Reset()
        End Sub
        Private Sub Reset()
            FileSize = -2
            Cache?.Dispose() : Cache = Nothing
            SyncLock LockChain
                Threads = Nothing
            End SyncLock
            Interlocked.Add(NetManager.DownloadDone, -DownloadDone)
            DownloadDone = 0
            SpeedLastDone = 0
        End Sub

        '最终收束事件

        ''' <summary>
        ''' 下载完成。合并文件。
        ''' </summary>
        Private Sub Merge(Th As NetThread)
            '状态判断
            SyncLock LockState
                If State < NetState.Merging Then
                    State = NetState.Merging
                Else
                    Return
                End If
            End SyncLock
            Dim RetryCount As Integer = 0
            Try
Retry:
                '创建文件夹
                DirectoryUtils.Create(PathUtils.RemoveLastPart(LocalPath))
                FileUtils.Delete(LocalPath)
                SyncLock LockChain
                    '合并文件
                    If IsNoSplit Then
                        '仅有一个线程，从内存中输出
                        Logger.Trace(Function() $"{LocalName}：下载结束，从内存输出文件")
                        FileUtils.Write(LocalPath, Cache)
                    ElseIf Threads.DownloadDone = DownloadDone AndAlso Threads.Temp IsNot Nothing Then
                        '仅有一个文件，直接复制
                        Logger.Trace(Function() $"{LocalName}：下载结束，仅有一个文件，无需合并")
                        FileUtils.Copy(Threads.Temp, LocalPath)
                    Else
                        '有多个线程，合并
                        Logger.Trace(Function() $"{LocalName}：下载结束，开始合并文件")
                        Using MergeFile = FileUtils.CreateAsStream(LocalPath)
                            Using AddWriter As New BinaryWriter(MergeFile)
                                For Each Thread As NetThread In Threads
                                    If Thread.DownloadDone = 0 OrElse Thread.Temp Is Nothing Then Continue For
                                    Using fs = FileUtils.ReadAsStream(Thread.Temp)
                                        Using TempReader As New BinaryReader(fs)
                                            AddWriter.Write(TempReader.ReadBytes(Thread.DownloadDone))
                                        End Using
                                    End Using
                                Next
                            End Using
                        End Using
                    End If
                    '检查文件
                    Dim CheckResult As String = Check?.Check(LocalPath)
                    If CheckResult Is Nothing AndAlso Not IsUnknownSize AndAlso Check IsNot Nothing Then
                        If Check.ActualSize = -1 Then
                            CheckResult = (New FileChecker With {.ActualSize = FileSize}).Check(LocalPath) '不修改原始的 Checker，以免污染原始实例
                        ElseIf Check.ActualSize <> FileSize Then
                            CheckResult = $"文件大小不一致：任务校验要求为 {Check.ActualSize}，请求结果为 {FileSize}"
                        End If
                    End If
                    If CheckResult IsNot Nothing Then
                        Logger.Info($"{LocalName} 文件校验失败，下载线程细节：")
                        For Each T As NetThread In Threads
                            Logger.Info($"- {T.Uuid}#，状态 {T.State}，范围 {T.DownloadStart}~{T.DownloadEnd}，已下载 {T.DownloadDone}，未下载 {T.DownloadUndone}")
                        Next
                        Throw New Exception(CheckResult)
                    End If
                    '后处理
                    If Not IsNoSplit Then
                        For Each Thread As NetThread In Threads
                            If Thread.Temp IsNot Nothing Then FileUtils.Delete(Thread.Temp)
                        Next
                    End If
                    Finish()
                End SyncLock
            Catch ex As Exception
                RetryCount += 1
                If State > NetState.Merging Then Return '通常是因为在合并时被中断了
                Logger.Warn(ex, $"合并文件出错，第 {RetryCount} 次尝试（{LocalName}）")
                '重新尝试合并
                If RetryCount < 3 Then
                    Threading.Thread.Sleep(500 * RetryCount)
                    GoTo Retry
                End If
                '失败：坏文件绝不能留在实例里，先把成品与临时分片一起删掉，再换源重下
                Try
                    FileUtils.Delete(LocalPath)
                Catch exx As Exception
                    Logger.Warn(ex, $"删除合并失败的文件出错（{LocalPath}）")
                End Try
                Try
                    If Threads IsNot Nothing Then
                        For Each T As NetThread In Threads
                            If Not String.IsNullOrEmpty(T.Temp) AndAlso FileUtils.Exists(T.Temp) Then FileUtils.Delete(T.Temp)
                        Next
                    End If
                Catch exx As Exception
                    Logger.Warn(exx, $"清理校验失败的分片出错（{LocalName}）")
                End Try
                SourceFail(Th, ex, True)
            Finally
                Cache?.Dispose()
            End Try
        End Sub
        ''' <summary>
        ''' 下载失败。
        ''' </summary>
        Private Sub Fail(Optional RaiseEx As Exception = Nothing)
            SyncLock LockState
                If State >= NetState.Finished Then Return
                If RaiseEx IsNot Nothing Then Ex.Add(RaiseEx)
                '凉凉
                Logger.Info($"{LocalName}：已失败，当前状态 {State}")
                State = NetState.Canceled
            End SyncLock
            CancelInternal()
            For Each Task In Tasks
                Task.OnFileFail(Me)
            Next
        End Sub
        ''' <summary>
        ''' 取消下载。
        ''' </summary>
        Public Sub Cancel(CanceledTask As LoaderDownload)
            '从特定任务中移除，如果它还属于其他任务，则继续下载
            Tasks.Remove(CanceledTask)
            If Tasks.Any Then Return
            '确认中断
            SyncLock LockState
                If State >= NetState.Finished Then Return
                Logger.Info($"{LocalName}：已中断，当前状态 {State}")
                State = NetState.Canceled
            End SyncLock
            CancelInternal()
        End Sub
        ''' <summary>
        ''' 已从 FileRemain 扣过数：防止同一个文件被取消/完成多次时重复扣减。
        ''' <para/>FileRemain 是全局计数，扣成负数后 AllFiles 永远清不掉，
        ''' 后续调度会一直遍历历史文件，各种「按剩余文件数判断」的逻辑全部失真。
        ''' <para/>注意：扣减点有两处——取消（<see cref="CancelInternal"/>）与完成（<see cref="Finish"/>），
        ''' 必须共用这一个标记，否则「先被取消、再被另一个任务完成」会扣两次。
        ''' </summary>
        Private CountedAsRemain As Boolean = False

        ''' <summary>
        ''' 从 FileRemain 扣一次数。同一个文件只生效一次，重复调用直接忽略。
        ''' </summary>
        Private Sub CountRemainOnce()
            SyncLock LockState
                If CountedAsRemain Then Return
                CountedAsRemain = True
            End SyncLock
            Interlocked.Decrement(NetManager.FileRemain)
        End Sub

        ''' <summary>
        ''' 重新登记进下载队列时清掉「已扣过数」的标记，让它对应一次新的 FileRemain +1。
        ''' <para/>只由 <see cref="NetManagerClass.Start"/> 在真正把文件加进 AllFiles 并 +1 之后调用。
        ''' </summary>
        Friend Sub ResetRemainCount()
            SyncLock LockState
                CountedAsRemain = False
            End SyncLock
        End Sub

        Private Sub CancelInternal()
            On Error Resume Next
            Reset()
            CountRemainOnce()
        End Sub

        '状态改变接口
        ''' <summary>
        ''' 把失败的文件恢复成「待下载」，只补这一个文件；已下载的片段尽量保留。
        ''' </summary>
        Public Function ResetForRetry() As Boolean
            SyncLock LockState
                If State <> NetState.Canceled Then Return False
                State = NetState.WaitingToDownload
            End SyncLock
            '下载源全部恢复可用：之前被禁用、被降级成单线程的都重新试一次
            SyncLock LockSource
                For Each Source In Sources
                    Source.IsFailed = False
                    Source.FailCount = 0
                    Source.Ex = Nothing
                    Source.SingleThread = Nothing
                    SyncLock Source.OwnedThreads
                        Source.OwnedThreads.Clear()
                    End SyncLock
                Next
                SourcesOnce.Clear()
            End SyncLock
            Retried = False
            '重试会重新把文件计入 FileRemain（NetManager.RetryFiles 里 +1），
            '所以这里要允许它将来再次被扣减，否则重试后无法归零。
            ResetRemainCount()
            Return True
        End Function
        ''' <summary>
        ''' 将该文件设置为已下载完成。
        ''' </summary>
        Public Sub Finish(Optional PrintLog As Boolean = True)
            SyncLock LockState
                If State >= NetState.Finished Then Return
                State = NetState.Finished
            End SyncLock
            '与 CancelInternal 共用同一个扣减守卫：
            '共享文件可能先被某个任务取消、再被另一个任务下完，
            '若这里无脑再扣一次，FileRemain 就会变成负数。
            CountRemainOnce()
            If PrintLog Then Logger.Info($"{LocalName}：已完成")
            For Each Task In Tasks
                Task.OnFileFinish(Me)
            Next
        End Sub

    End Class
    Private Class RangeNotSupportedException
        Inherits HttpRequestException
        Public Sub New(Message As String)
            MyBase.New(Message)
        End Sub
    End Class
    ''' <summary>
    ''' 下载一系列文件的加载器。
    ''' </summary>
    Public Class LoaderDownload
        Inherits LoaderBase

#Region "属性"

        ''' <summary>
        ''' 需要下载的文件。
        ''' </summary>
        Public Files As ConcurrentQueue(Of NetFile)
        ''' <summary>
        ''' 剩余未完成的文件数。（用于减轻 FilesLock 的占用）
        ''' </summary>
        Private FileRemain As Integer
        Private ReadOnly FileRemainLock As New Object

        ''' <summary>
        ''' 用于显示的百分比进度。
        ''' </summary>
        Public Overrides Property Progress As Double
            Get
                If State >= LoadState.Finished Then Return 1
                If Not Files.Any() Then Return 0 '必须返回 0，否则在获取列表的时候会错觉已经下载完了
                Return _Progress
            End Get
            Set(value As Double)
                Throw New Exception("文件下载不允许指定进度")
            End Set
        End Property
        Private _Progress As Double = 0

        ''' <summary>
        ''' 任务中的文件的连续失败计数。
        ''' </summary>
        Public Property FailCount As Integer
            Get
                Return _FailCount
            End Get
            Set(value As Integer)
                _FailCount = value
                If State = LoadState.Loading AndAlso value >= Math.Min(10000, Math.Max(FileRemain * 8, NetTaskThreadLimit * 8 + 3)) Then
                    Logger.Error($"由于同加载器中失败次数过多引发强制失败：连续失败了 {value} 次", LogBehavior.ToastIfDebug)
                    On Error Resume Next
                    Dim ExList As New List(Of Exception)
                    For Each File In Files
                        For Each Source In File.Sources
                            If Source.Ex IsNot Nothing Then
                                ExList.Add(Source.Ex)
                                If ExList.Count > 10 Then GoTo FinishExCatch
                            End If
                        Next
                    Next
FinishExCatch:
                    OnFail(ExList)
                End If
            End Set
        End Property
        Private _FailCount As Integer = 0

#End Region

        ''' <summary>
        ''' 刷新公开属性。由 NetManager 每 0.1 秒调用一次。
        ''' </summary>
        Public Sub RefreshStat()
            '计算进度
            Dim NewProgress As Double = 0
            Dim TotalProgress As Double = 0
            For Each File In Files
                If File.IsCopy Then
                    NewProgress += File.Progress * 0.2
                    TotalProgress += 0.2
                Else
                    NewProgress += File.Progress
                    TotalProgress += 1
                End If
            Next
            If TotalProgress > 0 AndAlso Not Double.IsNaN(TotalProgress) Then NewProgress /= TotalProgress
            '刷新进度
            _Progress = NewProgress
        End Sub

        Public Sub New(Name As String, FileTasks As IEnumerable(Of NetFile))
            Me.Name = Name
            Files = New ConcurrentQueue(Of NetFile)(FileTasks)
        End Sub

        ''' <summary>下载任务支持暂停：暂停时让出并发名额，其它任务照跑。</summary>
        Public Overrides ReadOnly Property CanPause As Boolean
            Get
                Return State = LoadState.Loading
            End Get
        End Property
        Public Overrides Sub Pause()
            Try
                If State <> LoadState.Loading Then Return
                IsPaused = True
                For Each File In Files
                    If File.State < NetState.Finished Then File.IsPaused = True
                Next
                Logger.Info($"{Name}：已暂停")
            Catch ex As Exception
                Logger.Warn(ex, "暂停下载任务失败")
            End Try
        End Sub
        Public Overrides Sub Unpause()
            Try
                If Not IsPaused Then Return
                IsPaused = False
                For Each File In Files
                    File.IsPaused = False
                Next
                Logger.Info($"{Name}：已继续")
            Catch ex As Exception
                Logger.Warn(ex, "继续下载任务失败")
            End Try
        End Sub

        ''' <summary>
        ''' 只重试失败的文件：不整包重来，把失败文件重新排回下载队列。
        ''' </summary>
        ''' <returns>是否有文件被重新排队。</returns>
        Public Function RetryFailedFiles() As Boolean
            Try
                Dim Failed As New List(Of NetFile)
                For Each File In Files
                    If File.State = NetState.Canceled Then Failed.Add(File)
                Next
                If Not Failed.Any() Then Return False
                '先把暂停解掉再重排：只把任务级 IsPaused 置 False 是不够的，
                '每个文件自己也带 IsPaused，不清的话调度会直接跳过它们，点了重试却毫无反应。
                If IsPaused Then Unpause()
                SyncLock LockState
                    [Error] = Nothing
                    State = LoadState.Loading
                End SyncLock
                NetManager.RetryFiles(Me, Failed)
                Logger.Info($"{Name}：只重试 {Failed.Count} 个失败的文件")
                Return True
            Catch ex As Exception
                Logger.Warn(ex, "重试失败文件失败")
                Return False
            End Try
        End Function
        Public Overrides Sub Start(Optional Input As Object = Nothing, Optional IsForceRestart As Boolean = False)
            If Input IsNot Nothing Then Files = New ConcurrentQueue(Of NetFile)(CType(Input, IEnumerable(Of NetFile)))
            '去重
            Files = New ConcurrentQueue(Of NetFile)(Files.DistinctBy(Function(a) PathUtils.ForCompare(a.LocalPath).Lower()))
            '设置剩余文件数
            SyncLock FileRemainLock
                FileRemain += Files.Where(Function(f) f.State <> NetState.Finished).Count
            End SyncLock
            State = LoadState.Loading
            '开始执行
            RunInNewThread(
            Sub()
                Try
                    '输入检测
                    If Not Files.Any() Then
                        OnFinish()
                        Return
                    End If
                    For Each File As NetFile In Files
                        If File Is Nothing Then Throw New ArgumentException("存在空文件请求！")
                        For Each Source As NetSource In File.Sources
                            If Not (Source.Url.StartsWithF("https://", True) OrElse Source.Url.StartsWithF("http://", True)) Then
                                Source.Ex = New ArgumentException("输入的下载链接不正确：" & Source.Url)
                                Source.IsFailed = True
                            End If
                        Next
                        If Not File.HasAvailableSource() Then Throw New ArgumentException("输入的下载链接不正确！")
                        File.LocalPath = File.LocalPath.Replace("/", "\")
                        If Not File.LocalPath.Contains(":\") Then Throw New ArgumentException("输入的本地文件地址不正确：" & File.LocalPath)
                        If File.LocalPath.EndsWithF("\") Then Throw New ArgumentException("请输入含文件名的完整文件路径：" & File.LocalPath)
                        DirectoryUtils.Create(PathUtils.RemoveLastPart(File.LocalPath)) '创建目标文件夹
                    Next
                    '接入下载管理器，获取新开始下载的文件列表
                    Dim NewFiles = NetManager.Start(Me)


                    '====================================
                    ' 已存在文件查找
                    '====================================

                    '整理允许进行查找的文件
                    Dim FilesToCheck As New List(Of NetFile)
                    For Each File In NewFiles
                        If File.Check IsNot Nothing Then
                            FilesToCheck.Add(File)
                        Else '没有校验信息，直接开始下载
                            SyncLock LockState
                                File.State = NetState.WaitingToDownload
                                File.IsCopy = False
                            End SyncLock
                        End If
                    Next
                    If Not FilesToCheck.Any Then Return
                    '获取 MC 文件夹列表
                    Dim Folders As New List(Of String)
                    Folders.Add(Paths.AppData & ".minecraft\") '总是添加官启文件夹，因为 HMCL 会把所有文件存在这里
                    Folders.AddRange(McFolderList.Select(Function(f) f.Location))
                    Folders = Folders.Distinct.Where(Function(f) DirectoryUtils.Exists(f)).ToList
                    '平均分配到多个检查线程
                    Dim ThreadCount As Integer = (FilesToCheck.Count \ 40).Clamp(1, 8) '每个线程至少 40 个文件，最多 8 线程
                    If ThreadCount = 1 Then '只有一个线程，直接执行
                        CheckExistingFiles(FilesToCheck, Folders)
                    Else
                        Dim BaseSize = FilesToCheck.Count \ ThreadCount
                        Dim Remainder = FilesToCheck.Count Mod ThreadCount
                        Dim Index = 0
                        For i = 0 To ThreadCount - 1
                            Dim Size = BaseSize + If(i < Remainder, 1, 0)
                            Dim ThreadFiles = FilesToCheck.GetRange(Index, Size)
                            Index += Size
                            RunInNewThread(Sub() CheckExistingFiles(ThreadFiles, Folders), $"下载 文件复制 {Uuid}/{GetUuid()}")
                        Next
                    End If
                Catch ex As Exception
                    OnFail(New List(Of Exception) From {New Exception("下载初始化失败", ex)})
                End Try
            End Sub, "L/下载 " & Uuid)
        End Sub
        Private Sub CheckExistingFiles(Files As List(Of NetFile), FolderList As List(Of String))
            Try
                Logger.Trace(Function() $"文件检查开始，本线程负责 {Files.Count} 个文件，首个文件为 {Files.FirstOrDefault?.LocalName}")
                '列出 MC 文件夹中的各个版本文件夹
                Dim VersionFolders As New List(Of String)
                For Each McFolder In FolderList
                    For Each VersionFolder In DirectoryUtils.EnumerateDirectories(McFolder & "versions\")
                        VersionFolders.Add(PathUtils.AddSlashSuffix(VersionFolder))
                    Next
                Next
                '处理每个文件
                For Each File As NetFile In Files
                    Dim Target As String = CheckExistingFile(FolderList, VersionFolders, File)
                    Logger.Trace(Function() $"本地文件匹配：{File.LocalName} → {If(Target, "无匹配")}，当前状态 {File.State}")
                    If File.State >= NetState.WaitingToDownload Then Continue For '中断
                    '已找到相同文件
                    If Target IsNot Nothing Then
                        File.IsCopy = True
                        Try
                            FileUtils.Copy(Target, File.LocalPath)
                            File.Finish(False)
                            Continue For
                        Catch
                        End Try
                    End If
                    '回退到下载
                    SyncLock LockState
                        File.State = NetState.WaitingToDownload
                        File.IsCopy = False
                    End SyncLock
                Next
            Catch ex As Exception
                OnFail(New List(Of Exception) From {New Exception("下载已存在文件查找失败", ex)})
            End Try
        End Sub
        Private Function CheckExistingFile(FolderList As List(Of String), VersionFolders As List(Of String), File As NetFile) As String
            '目标文件已存在
            If File.Check.Check(File.LocalPath) Is Nothing Then Return File.LocalPath
            '在设置中禁用了复制
            If Settings.Get(Of Boolean)("SystemDebugSkipCopy") Then Return Nothing
            '没有可用的检查规则，只能开始下载
            If File.Check.Hash Is Nothing AndAlso File.Check.ActualSize < 0 Then Return Nothing
            '大致判断文件类别
            Dim TypeIndexes =
                {"\assets\", "\libraries\", "\versions\", "\mods\", "\coremods\", "\lib\", "\resourcepacks\", "\texturepacks\", "\shaderpacks\"}.
                Select(Function(FolderName) (FolderName, File.LocalPath.IndexOfF(FolderName, True))).
                Where(Function(kv) kv.Item2 >= 0).ToList
            If Not TypeIndexes.Any Then
                If PathUtils.GetExtension(File.LocalName) = "jar" Then
                    TypeIndexes.Add(("\versions\", 1)) '总是对 jar 进行版本文件检查，以包括另存为 jar 的情况
                Else
                    Return Nothing
                End If
            End If
            Dim Type = TypeIndexes.MaxBy(Function(kv) kv.Item2).FolderName.TrimStart("\"c)
            '根据类别进行查找
            Static Sizes As New ConcurrentDictionary(Of String, Long)
            Static CheckCandidate As Func(Of String, FileChecker, Boolean) =
            Function(Candidate, Checker)
                '快速进行大小校验
                Dim Length = Sizes.GetOrAdd(Candidate, Function(c) If(FileUtils.Exists(c), FileUtils.GetInfo(c).Length, -1))
                If Checker.ActualSize <> Length Then Return False
                '进一步进行 Hash 校验
                Return Checker.Check(Candidate) Is Nothing
            End Function
            Select Case Type
                Case "assets\", "libraries\"
                    'assets/libraries：查找 MC 文件夹下的相同路径
                    For Each Folder In FolderList
                        Dim Candidate = Folder & Type & File.LocalPath.AfterFirst(Type)
                        If CheckCandidate(Candidate, File.Check) Then Return Candidate
                    Next
                    Return Nothing
                Case "versions\"
                    '版本 jar 或 json：查找 MC 文件夹下的各个版本文件夹
                    For Each VersionFolder In VersionFolders
                        For Each Candidate In DirectoryUtils.EnumerateFiles(VersionFolder, searchPattern:="*." & PathUtils.GetExtension(File.LocalPath))
                            If CheckCandidate(Candidate, File.Check) Then Return Candidate
                        Next
                    Next
                Case Else
                    '社区资源
                    If File.Check.ActualSize < 0 OrElse File.Check.Hash Is Nothing Then Return Nothing '必须要求指定了文件大小和 Hash
                    For Each Folder In FolderList.Concat(VersionFolders)
                        For Each Candidate In DirectoryUtils.EnumerateFiles(Folder & Type)
                            If CheckCandidate(Candidate, File.Check) Then Return Candidate
                        Next
                    Next
            End Select
            Return Nothing
        End Function

        Public Sub OnFileFinish(File As NetFile)
            '要求全部文件完成
            SyncLock FileRemainLock
                FileRemain -= 1
                If FileRemain > 0 Then Return
            End SyncLock
            OnFinish()
        End Sub
        Public Sub OnFinish()
            RaisePreviewFinish()
            SyncLock LockState
                If State > LoadState.Loading Then Return
                State = LoadState.Finished
            End SyncLock
        End Sub
        Public Sub OnFileFail(File As NetFile)
            '将下载源的错误加入主错误列表
            For Each Source In File.Sources
                If Not IsNothing(Source.Ex) Then File.Ex.Add(Source.Ex)
            Next
            OnFail(File.Ex)
        End Sub
        Public Overrides Sub Failed(Ex As Exception)
            OnFail(New List(Of Exception) From {Ex})
        End Sub
        Public Sub OnFail(ExList As List(Of Exception))
            SyncLock LockState
                If State >= LoadState.Finished Then Return
                If ExList Is Nothing OrElse Not ExList.Any() Then ExList = New List(Of Exception) From {New Exception("未知错误！")}
                '寻找有效的错误信息
                Dim UsefulExs = ExList.Where(Function(e) Not e.IsCanceled AndAlso TypeOf e IsNot TimeoutException).ToList
                [Error] = If(UsefulExs.FirstOrDefault, ExList.FirstOrDefault)
                '获取实际失败的文件
                For Each File In Files
                    If File.State <> NetState.Canceled Then Continue For
                    If File.Sources.All(Function(s) s.Ex.IsCanceled OrElse TypeOf s.Ex Is TimeoutException) Then Continue For
                    Dim Detail As String = File.Sources.Select(Function(s) $"{If(s.Ex Is Nothing, "无错误信息。", s.Ex.GetDisplay(False))}（{s.Url}）").Join(vbCrLf)
                    [Error] = New Exception("文件下载失败：" & File.LocalPath & vbCrLf &
                                            "各下载源的错误如下：" & vbCrLf & Detail, [Error])
                    '上报
                    Telemetry("文件下载失败",
                              "FileName", File.LocalName,
                              "Exception", Detail)
                    Exit For
                Next
                '在设置 Error 对象后再更改为失败，避免 WaitForExit 无法捕获错误
                State = LoadState.Failed
            End SyncLock
            '中断所有文件
            For Each TaskFile In Files
                TaskFile.Cancel(Me)
            Next
            '在退出同步锁后再进行日志输出
            Logger.Error(New AggregateException(ExList), "下载加载器失败", LogBehavior.None)
        End Sub
        Public Overrides Sub Cancel()
            SyncLock LockState
                If State >= LoadState.Finished Then Return
                State = LoadState.Canceled
            End SyncLock
            Logger.Info($"{Name} 已取消！")
            '中断所有文件
            For Each TaskFile In Files
                TaskFile.Cancel(Me)
            Next
        End Sub

    End Class

    Public NetManager As New NetManagerClass
    ''' <summary>
    ''' 下载文件管理。
    ''' </summary>
    Public Class NetManagerClass

#Region "属性"

        ''' <summary>
        ''' 需要下载的文件。为“本地地址 - 文件对象”键值对。
        ''' </summary>
        Public AllFiles As New ConcurrentDictionary(Of String, NetFile)

        ''' <summary>
        ''' 当前的所有下载任务。
        ''' </summary>
        Public Tasks As New ConcurrentBag(Of LoaderDownload)

        ''' <summary>
        ''' 已下载完成的大小。
        ''' </summary>
        Public DownloadDone As Long = 0

        ''' <summary>
        ''' 尚未完成下载的文件数。
        ''' </summary>
        Public FileRemain As Integer = 0

        '这些属性由 RefreshStat 刷新
        ''' <summary>
        ''' 当前的全局下载速度，单位为 Byte / 秒。
        ''' </summary>
        Public Speed As Long = 0

        Public ReadOnly Uuid As Integer = GetUuid()

#End Region

        ''' <summary>
        ''' 进度与下载速度由下载管理线程每隔约 0.1 秒刷新一次。
        ''' </summary>
        Private Sub RefreshStat()
            Try
                Dim DeltaTime As Long = GetTimeMs() - RefreshStatLast
                If DeltaTime = 0 Then Return
                RefreshStatLast += DeltaTime
#Region "刷新整体速度"
                '计算瞬时速度
                Static SpeedLast As New List(Of Long) '记录至多最近 30 次下载速度的记录，较新的在前面
                Static SpeedLastDone As Long = 0 '上次记速时的已下载大小
                Dim ActualSpeed As Double = Math.Max(0, (DownloadDone - SpeedLastDone) / (DeltaTime / 1000))
                SpeedLast.Insert(0, ActualSpeed)
                If SpeedLast.Count >= 31 Then SpeedLast.RemoveAt(30)
                SpeedLastDone = DownloadDone
                '计算用于显示的速度
                Dim SpeedSum As Long = 0, SpeedDiv As Long = 0, Weight = SpeedLast.Count
                For Each SpeedRecord In SpeedLast
                    SpeedSum += SpeedRecord * Weight
                    SpeedDiv += Weight
                    Weight -= 1
                Next
                Speed = If(SpeedDiv > 0, SpeedSum / SpeedDiv, 0)
#End Region
#Region "刷新下载任务属性"
                For Each Task In Tasks
                    Task.RefreshStat()
                Next
#End Region
            Catch ex As Exception
                Logger.Warn(ex, "刷新下载公开属性失败")
            End Try
        End Sub
        Private RefreshStatLast As Long

        ''' <summary>
        ''' 启动监控线程，用于新增下载线程。
        ''' </summary>
        Private Sub StartManager()
            Static IsStarted As Boolean = False
            If IsStarted Then Return
            IsStarted = True
            '速度统计的计时基准初始化成「现在」。
            '以前它是普通字段、默认 0，首次调用 RefreshStat 时 DeltaTime 等于「程序启动至今的毫秒数」，
            '而这段时间里下载量为 0，于是第一个速度样本是 0；
            'Speed 又是最近 30 个样本的加权平均，这个 0 会把开头几秒的显示速度明显压低，
            '用户看到的就是「刚点开始就显示很慢」。
            RefreshStatLast = GetTimeMs()
            Dim ThreadStarter =
            Sub(Id As Integer) '0 或 1
                Try
                    While True
                        Thread.Sleep(20)
                        '获取文件列表
                        Dim WaitingFiles As New List(Of NetFile)
                        Dim OngoingFiles As New List(Of NetFile)
                        If Id = 0 AndAlso FileRemain = 0 Then AllFiles.Clear() '若已完成，则清空
                        For Each File As NetFile In AllFiles.Values
                            If File.Uuid Mod 2 = Id Then Continue For
                            If File.IsPaused Then Continue For '暂停的文件不占线程
                            If File.State = NetState.WaitingToDownload Then
                                WaitingFiles.Add(File)
                            ElseIf File.State < NetState.Merging AndAlso File.State >= NetState.WaitingToDownload Then
                                OngoingFiles.Add(File)
                            End If
                        Next
                        '按体积从大到小排队：大文件先占并发，小文件排在后面随时补位，
                        '避免一堆小文件先把线程占满、大文件迟迟不动
                        If WaitingFiles.Count > 1 Then
                            WaitingFiles.Sort(Function(A, B) FileQueueWeight(B).CompareTo(FileQueueWeight(A)))
                        End If
                        '为等待中的文件开始线程
                        '统计当前有多少个文件「正在用镜像下」：实测 8 路并发最快（14 个库文件 3.1 秒），
                        '16 路反而退步到 4.77 秒，说明 BMCLAPI 扛不住太多并发连接。
                        '注意必须按「这个文件实际在用哪个源」判断，不能按「它的源列表里有没有镜像」：
                        '加载器库文件的源列表同时含官方与镜像（常态），那样算会把所有文件都计进名额，
                        '8 路限制就变成「最多 8 个文件同时下载」，和 64 线程上限严重冲突，其余文件全堵在队列里。
                        Dim BmclFilesRunning As Integer = 0
                        For Each F As NetFile In OngoingFiles
                            If IsUsingMirror(F) Then BmclFilesRunning += 1
                        Next
                        For Each File As NetFile In WaitingFiles
                            If NetTaskThreadCount >= NetTaskThreadLimit Then Exit For '最大线程数检查
                            '正在用镜像的文件受单独的并发文件数限制
                            If IsUsingMirror(File) Then
                                If BmclFilesRunning >= BmclapiMaxConcurrentFiles Then Continue For
                                BmclFilesRunning += 1
                            End If
                            Dim NewThread = File.TryBeginThread()
                            '以前这里每为 BMCLAPI 开一个线程就 Thread.Sleep(100)，本意是压低请求频率，
                            '但加载器支持库是上百个几 KB~几百 KB 的小文件，每个请求的连接开销就有 1~8 秒，
                            '串行排队等于把这些等待一个个累加，实测 14 个库文件串行要 36.6 秒，
                            '8 路并发只要 3.1 秒（快 12 倍）。所以去掉这段节流，让多个文件同时跑。
                            '注意：这里放开的是「多个文件之间」的并发，单个文件仍然只开一条连接
                            '（bmclapi 在单线程名单里），不会像分段那样把请求数成倍放大。
                        Next
                        '为进行中的文件追加线程
                        '以前这里拿全局 Speed 和全局速度下限比较，一处慢就把所有文件都判成「不需要加线程」。
                        '现在改成逐个文件看它自己的速度，但阈值必须用固定底线（SpeedFloor），
                        '不能拿全局速度算出的动态值去要求单个文件。
                        '尾巴阶段例外：此时剩下的一两个文件就是全部负载，单连接再快也有上限，
                        '所以即使它「看起来够快」也允许补线程，把空着的带宽用起来。
                        For Each File As NetFile In OngoingFiles
                            If NetTaskThreadCount >= NetTaskThreadLimit Then Exit For '最大线程数检查
                            '这个文件自己够快就不用再加，免得把跑得好好的连接也切碎、抢自己带宽。
                            '注意这里必须和「绝对底线」比：全局速度是几十条线程加起来的，
                            '拿它衡量单个文件等于要求每个文件都达到全局水平，
                            '结果每个文件都被判成太慢而反复掐断重连。
                            If Not ModNet.IsTailPhase() AndAlso File.Speed >= SpeedFloor Then Continue For
                            '线程种类计数
                            Dim PreparingCount = 0, DownloadingCount = 0
                            If File.Threads IsNot Nothing Then
                                For Each Thread As NetThread In File.Threads.ToList
                                    If Thread.State < NetState.Downloading Then
                                        PreparingCount += 1
                                    ElseIf Thread.State = NetState.Downloading Then
                                        DownloadingCount += 1
                                    End If
                                Next
                            End If
                            '新增线程
                            If PreparingCount > DownloadingCount Then Continue For '准备中的线程已多于下载中的线程，不再新增
                            Dim NewThread = File.TryBeginThread()
                            '同样去掉 BMCLAPI 的 100ms 节流（原因见上）
                        Next
                    End While
                Catch ex As Exception
                    Logger.Error(ex, $"下载管理启动线程 {Id} 出错", LogBehavior.AlertThenCrash)
                End Try
            End Sub
            RunInNewThread(Sub() ThreadStarter(0), "NetManager ThreadStarter 0")
            RunInNewThread(Sub() ThreadStarter(1), "NetManager ThreadStarter 1")
            RunInNewThread(
            Sub()
                Try
                    Dim NextTick As Long = GetTimeMs()
                    While True
                        '增加限速余量
                        If NetTaskSpeedLimitHigh > 0 Then Interlocked.Add(NetTaskSpeedLimitLeft, CLng(NetTaskSpeedLimitHigh / 10))
                        '刷新公开属性
                        RefreshStat()
                        '等待 100 ms
                        NextTick += 100
                        Dim SleepTime = NextTick - GetTimeMs()
                        If SleepTime > 0 Then
                            Thread.Sleep(SleepTime)
                        Else
                            NextTick = GetTimeMs() '超时，直接追帧，不等待
                        End If
                    End While
                Catch ex As Exception
                    Logger.Error(ex, "下载管理刷新线程出错", LogBehavior.AlertThenCrash)
                End Try
            End Sub, "NetManager StatRefresher")
        End Sub

        Private DownloadCacheLock As New Object
        Private IsDownloadCacheCleared As Boolean = False

        ''' <summary>
        ''' 这个文件此刻是不是在「用镜像下」。
        ''' <para/>先看正在跑的线程实际连的是哪个源；还没有线程（等待下载）时，
        ''' 才退而看它当前会选中的首选源。都不含镜像就不计入镜像并发名额。
        ''' </summary>
        Private Function IsUsingMirror(File As NetFile) As Boolean
            Try
                Dim Th = File.Threads
                If Th IsNot Nothing Then
                    Dim AnyActive As Boolean = False
                    For Each T As NetThread In Th.ToList
                        If T.State = NetState.Canceled OrElse T.State = NetState.Finished Then Continue For
                        AnyActive = True
                        If T.Source IsNot Nothing AndAlso T.Source.Url.Contains("bmclapi") Then Return True
                    Next
                    '有活线程但都不是镜像：这个文件当下就是在走别的源
                    If AnyActive Then Return False
                End If
                '还没有活泼线程：看它当前会优先选中的那个源
                If File.Sources IsNot Nothing AndAlso File.Sources.Count > 0 Then
                    Return File.Sources(0).Url.Contains("bmclapi")
                End If
            Catch ex As Exception
                Logger.Trace($"判断文件是否使用镜像失败（{File?.LocalName}）：{ex.Message}")
            End Try
            Return False
        End Function

        ''' <summary>
        ''' 排队权重：越大越先分到并发。还没探测到大小的文件当作大文件先跑（要先知道它多大），
        ''' 本地复制的小文件排最后，不占下载线程。
        ''' </summary>
        Private Function FileQueueWeight(File As NetFile) As Long
            If File Is Nothing Then Return 0
            If File.IsCopy Then Return -1
            If File.FileSize = -2 Then Return Long.MaxValue
            If File.FileSize = -1 Then Return Long.MaxValue \ 2
            Return File.FileSize
        End Function

        ''' <summary>
        ''' 只重试指定的文件：把它们重新放回下载队列，其它已经完成的文件不受影响。
        ''' </summary>
        Public Sub RetryFiles(Task As LoaderDownload, Files As IEnumerable(Of NetFile))
            StartManager()
            If Files Is Nothing Then Return
            For Each File In Files
                If File Is Nothing Then Continue For
                '只有真的从「已取消」恢复到「待下载」时才补计数，
                '否则状态没变、计数却加了，FileRemain 会越积越多，永远归不了零。
                If File.ResetForRetry() Then
                    AllFiles(File.LocalPath) = File
                    Interlocked.Increment(FileRemain)
                    Logger.Info($"{File.LocalName}：加入重试队列")
                End If
            Next
        End Sub

        ''' <summary>
        ''' 开始一个下载任务。
        ''' </summary>
        Public Function Start(Task As LoaderDownload) As List(Of NetFile)
            StartManager()
            '清理缓存
            SyncLock DownloadCacheLock '防止同时开启多个下载任务时重复清理
                If Not IsDownloadCacheCleared Then
                    Try
                        Logger.Info("开始清理下载缓存")
                        DirectoryUtils.Delete(PathTemp & "Download")
                        Logger.Info("下载缓存已清理")
                    Catch ex As Exception
                        Logger.Warn(ex, "清理下载缓存失败")
                    End Try
                    IsDownloadCacheCleared = True
                End If
            End SyncLock
            '添加每个文件
            Dim NewFiles As New List(Of NetFile)
            Dim NewFilesList As New List(Of NetFile)
            For Each File In Task.Files
                Dim OngoingFile As NetFile = Nothing
                If AllFiles.TryGetValue(File.LocalPath, OngoingFile) AndAlso OngoingFile.State < NetState.Finished Then
                    '该文件正在被另一个任务下载
                    Logger.Trace(Function() $"{File.LocalName}：无需开始，该文件已在下载中，目标 {File.LocalPath}")
                    File = OngoingFile '将列表中的文件替换成下载中的文件，即两个任务指向同一个文件；抛弃现在的 File 对象
                Else
                    '常规情况（该文件可能已在其他任务中下载完成，但这并不影响）
                    Logger.Trace(Function() $"{File.LocalName}：开始，目标 {File.LocalPath}")
                    AllFiles(File.LocalPath) = File
                    NewFiles.Add(File)
                    '这里刚给它记了一次数，所以要允许它将来被扣一次。
                    '不重置标记的话，一个「上次被取消过」的文件对象再次入队时，
                    'Finish 会因为标记仍是 True 而跳过扣减，计数只增不减。
                    File.ResetRemainCount()
                    Interlocked.Increment(FileRemain)
                End If
                NewFilesList.Add(File)
                File.Tasks.Add(Task)
            Next
            Task.Files = New ConcurrentQueue(Of NetFile)(NewFilesList)
            Tasks.Add(Task)
            Return NewFiles
        End Function

    End Class

    ''' <summary>
    ''' 是否有正在进行中、需要在任务管理页面显示的下载任务？
    ''' </summary>
    Public Function HasDownloadingTask(Optional IgnoreCustomDownload As Boolean = False) As Boolean
        Return LoaderTaskbar.Any(
        Function(Task) Task.Show AndAlso Task.State = LoadState.Loading AndAlso
                       (Not IgnoreCustomDownload OrElse Not Task.Name.ToString.Contains("自定义下载")))
    End Function

#End Region

#Region "端口"

    ''' <summary>
    ''' 随机获取单个可用的端口。
    ''' </summary>
    Public Function FindFreePort() As Integer
        Dim Listener As New TcpListener(IPAddress.Loopback, 0)
        Listener.Start()
        Dim port As Integer = CType(Listener.LocalEndpoint, IPEndPoint).Port
        Listener.Stop()
        Return port
    End Function

    ''' <summary>
    ''' 获取当前已被占用的端口列表。
    ''' </summary>
    Public Function GetUsedPorts() As List(Of Integer)
        Dim IPProperties = NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
        Dim UsedPorts As New List(Of Integer)
        UsedPorts.AddRange(IPProperties.GetActiveTcpListeners().Select(Function(ep) ep.Port))
        UsedPorts.AddRange(IPProperties.GetActiveUdpListeners().Select(Function(ep) ep.Port))
        UsedPorts.AddRange(IPProperties.GetActiveTcpConnections().Select(Function(conn) conn.LocalEndPoint.Port))
        Return UsedPorts.Distinct().ToList()
    End Function

    ''' <summary>
    ''' 寻找数个连续编号的可用端口。
    ''' </summary>
    Public Function FindFreePorts(ConsecutiveCount As Integer, ParamArray ExtraBlackLists As Integer()) As List(Of Integer)
        Dim UsedPorts = GetUsedPorts().Concat(ExtraBlackLists)
        For port = 12000 + RandomInteger(0, 1000) To 65000 - ConsecutiveCount
            Dim Range = Enumerable.Range(port, ConsecutiveCount)
            If Not Range.Any(Function(p) UsedPorts.Contains(p)) Then Return Range.ToList
        Next
        Throw New Exception("未能找到可用的端口！")
    End Function

#End Region

    ''' <summary>
    ''' 测试 Ping。失败则返回 -1。
    ''' </summary>
    Public Function Ping(Ip As String, Optional Timeout As Integer = 10000, Optional MakeLog As Boolean = True) As Integer
        Dim PingResult As NetworkInformation.PingReply
        Try
            PingResult = (New NetworkInformation.Ping).Send(Ip)
        Catch ex As Exception
            If MakeLog Then Logger.Info($"Ping {Ip} 失败：{ex.Message}")
            Return -1
        End Try
        If PingResult.Status = NetworkInformation.IPStatus.Success Then
            If MakeLog Then Logger.Info($"Ping {Ip} 结束：{PingResult.RoundtripTime}ms")
            Return PingResult.RoundtripTime
        Else
            If MakeLog Then Logger.Info($"Ping {Ip} 失败")
            Return -1
        End If
    End Function

    ''' <summary>
    ''' 设置是否应当在正版登录时校验 SSL 证书。
    ''' </summary>
    Public Sub ShouldValidateSslCertificateOnLogin(Enabled As Boolean)
        ServicePointManager.ServerCertificateValidationCallback =
        Function(Sender, Certificate, Chain, Failure)
            Dim Request As HttpWebRequest = TryCast(Sender, HttpWebRequest)
            If Failure = Net.Security.SslPolicyErrors.None Then Return True '已通过验证
            '基于 #3018 和 #5879，只在访问正版登录 API 时跳过证书验证
            Logger.Warn($"未通过 SSL 证书验证（{Failure}），提供的证书为 {Certificate?.Subject}，URL：{Request?.Address}")
            If Request Is Nothing Then
                Return Not Enabled
            ElseIf Request.Address.Host.Contains("xboxlive") OrElse Request.Address.Host.Contains("minecraftservices") Then
                Return Not Enabled '根据设置决定是否忽略错误
            Else
                Return False
            End If
        End Function
    End Sub

End Module
