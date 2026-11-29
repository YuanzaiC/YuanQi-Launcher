Imports System.Net.Http

''' <summary>
''' 陶瓦联机（Terracotta）的本地客户端。
''' 负责定位（或下载）陶瓦可执行文件、启动与停止进程、调用其本地 HTTP API 并解析房间状态。
''' <para/>接口文档：https://burningtnt.github.io/Terracotta/http-api/
''' </summary>
Public Module ModTerracotta

#Region "路径与常量"

    ''' <summary>
    ''' 默认公共节点（用户没填自定义节点时使用）。
    ''' 陶瓦跨网络联机必须有中转节点，一个都不传时只能直连——两人不在同一局域网就会一直卡在"正在建立连接"。
    ''' </summary>
    ''' 只有 /node1 会返回真实的中转地址（tcp://183.66.27.22:39409）；
    ''' 根路径与 /node2 返回空内容，模块解析不出地址，等于一个节点都没有。
    Public ReadOnly DefaultPublicNodes As String() = {
        "https://etnode.zkitefly.eu.org/node1"
    }

    ''' <summary>拿到的节点列表缓存（一次运行只拉一次）。</summary>
    Private CachedPublicNodes As String() = Nothing

    ''' <summary>
    ''' 联机中转节点列表。与 HMCL 用同一份官方数据（https://terracotta.glavo.site/nodes），
    ''' 官方加节点后不用更新启动器；取不到时退回内置节点。
    ''' </summary>
    Public Function GetNodes() As String()
        If CachedPublicNodes IsNot Nothing Then Return CachedPublicNodes
        Dim Result As String() = Nothing
        Try
            Using Client As New HttpClient()
                Client.Timeout = TimeSpan.FromSeconds(8)
                Dim Json As String = Client.GetStringAsync("https://terracotta.glavo.site/nodes").Result
                Dim Found As New List(Of String)
                '列表很小，只取每个元素的 url 字段
                Dim Parts As String() = Json.Split(New String() {"""url"""}, StringSplitOptions.None)
                For Index As Integer = 1 To Parts.Length - 1
                    Dim Text As String = Parts(Index)
                    Dim OpenQuote As Integer = Text.IndexOf(""""c)
                    If OpenQuote < 0 Then Continue For
                    Dim CloseQuote As Integer = Text.IndexOf(""""c, OpenQuote + 1)
                    If CloseQuote < 0 Then Continue For
                    Dim Url As String = Text.Substring(OpenQuote + 1, CloseQuote - OpenQuote - 1).Trim
                    If Url.Contains("://") Then Found.Add(Url)
                Next
                If Found.Any Then Result = Found.ToArray()
            End Using
        Catch ex As Exception
            Logger.Info($"获取联机节点列表失败，改用内置节点：{ex.Message}")
        End Try
        CachedPublicNodes = If(Result, DefaultPublicNodes)
        Return CachedPublicNodes
    End Function

    ''' <summary>
    ''' 无法联网获取最新版本时使用的陶瓦版本号。
    ''' </summary>
    Public Const FallbackVersion As String = "0.4.2"

    ''' <summary>
    ''' 联机模块唯一的文件目录，以 \ 结尾。
    ''' 随包文件、下载更新和运行状态都放在这里，不再维护 YQL\Terracotta 副本。
    ''' </summary>
    Public ReadOnly DataPath As String = Paths.Base & "Terracotta\"
    ''' <summary>联机模块可执行文件路径。</summary>
    Public ReadOnly CorePath As String = DataPath & "terracotta.exe"
    ''' <summary>
    ''' 当前启动器实例的进程 ID，用于隔离多开时的联机模块。
    ''' </summary>
    Private ReadOnly InstanceId As Integer = Process.GetCurrentProcess().Id
    ''' <summary>
    ''' 端口交换文件路径。按进程区分，避免多开时互相删除对方的握手文件。
    ''' </summary>
    Public ReadOnly Property PortFilePath As String
        Get
            Return DataPath & $"hmcl-port-{InstanceId}.json"
        End Get
    End Property
    ''' <summary>
    ''' 当前实例专属的临时目录。
    ''' 陶瓦把锁文件与内置 EasyTier 解压到 %TEMP%\terracotta，若多个实例共用会导致后启动的实例
    ''' 直接「附着」到前一个实例上（共用同一个房间）。这里为每个实例单独指定 TEMP，使其彼此独立。
    ''' </summary>
    Public ReadOnly Property InstanceTempPath As String
        Get
            Return DataPath & $"Instance-{InstanceId}\"
        End Get
    End Property

    ''' <summary>
    ''' 陶瓦的本地 HTTP 端口。0 表示尚未启动。
    ''' </summary>
    Public Property ApiPort As Integer = 0
    ''' <summary>
    ''' 陶瓦的本地接口地址前缀。
    ''' </summary>
    Public ReadOnly Property ApiBaseUrl As String
        Get
            Return $"http://127.0.0.1:{ApiPort}"
        End Get
    End Property

    ''' <summary>
    ''' 由 --hmcl 参数拉起的引导进程。它会写出端口文件后自行退出，真正的工作进程由其派生。
    ''' </summary>
    Private BootstrapProcess As Process = Nothing

    ''' <summary>保证多个退出入口不会同时操作同一套联机进程和临时目录。</summary>
    Private ReadOnly CoreStopLock As New Object()

    ''' <summary>正在执行或等待执行的退出请求数量；启动模块前必须等它们全部结束。</summary>
    Private PendingStopCount As Integer = 0
    ''' <summary>每次请求退出都会递增，用于让仍在启动中的流程立刻发现取消。</summary>
    Private StopVersion As Integer = 0
    Private ReadOnly StopFinished As New Threading.ManualResetEventSlim(True)

    Private Function BeginCoreStop() As Integer
        Threading.Interlocked.Increment(PendingStopCount)
        StopFinished.Reset()
        Return Threading.Interlocked.Increment(StopVersion)
    End Function

    Private Sub EndCoreStop()
        If Threading.Interlocked.Decrement(PendingStopCount) = 0 Then StopFinished.Set()
    End Sub

    Private Sub WaitForPendingStop()
        Do While Threading.Volatile.Read(PendingStopCount) > 0
            StopFinished.Wait(50)
        Loop
    End Sub

    ''' <summary>等待上一轮退出完成，并记录本次启动对应的退出版本号。</summary>
    Private Function BeginCoreStart() As Integer
        Do
            WaitForPendingStop()
            Dim Version As Integer = Threading.Volatile.Read(StopVersion)
            If Threading.Volatile.Read(PendingStopCount) = 0 Then Return Version
        Loop
    End Function

    Private Sub ThrowIfStartCanceled(StartVersion As Integer)
        If Threading.Volatile.Read(StopVersion) <> StartVersion Then
            Throw New OperationCanceledException("联机模块启动已取消")
        End If
    End Sub

    ''' <summary>
    ''' 找出属于当前启动器实例的陶瓦工作进程。
    ''' --hmcl 引导进程写出端口文件后会退出，真正驻留的是它派生的进程；两者命令行都带有当前实例专属的端口文件名。
    ''' </summary>
    Private Function GetWorkerProcessIds() As List(Of Integer)
        Dim Result As New List(Of Integer)
        Try
            Dim PortFileKey As String = $"hmcl-port-{InstanceId}.json"
            Using Searcher As New Management.ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'terracotta.exe'")
                For Each Item As Management.ManagementObject In Searcher.Get()
                    Dim CommandLine As String = If(Item("CommandLine"), "")
                    If CommandLine.IndexOf(PortFileKey, StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
                    Dim TargetPid As Integer = CInt(Item("ProcessId"))
                    If Not Result.Contains(TargetPid) Then Result.Add(TargetPid)
                Next
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "查询联机模块工作进程失败")
        End Try
        Return Result
    End Function

    ''' <summary>等待指定进程全部退出；超时返回 False。</summary>
    Private Function WaitForWorkerExit(ProcessIds As IEnumerable(Of Integer), TimeoutMs As Integer) As Boolean
        If ProcessIds Is Nothing Then Return True
        Dim Ids As Integer() = ProcessIds.Distinct().ToArray()
        If Ids.Length = 0 Then Return True
        Dim Watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Do
            Dim AnyRunning As Boolean = False
            For Each TargetPid As Integer In Ids
                Try
                    Using Target As Process = Process.GetProcessById(TargetPid)
                        If Not Target.HasExited Then AnyRunning = True
                    End Using
                Catch
                    '取不到说明进程已经退出
                End Try
            Next
            If Not AnyRunning Then Return True
            If Watch.ElapsedMilliseconds >= TimeoutMs Then Return False
            Thread.Sleep(100)
        Loop
    End Function

    ''' <summary>强制结束指定工作进程；调用方已通过专属端口文件名确认它们属于当前实例。</summary>
    Private Sub KillWorkerProcesses(ProcessIds As IEnumerable(Of Integer))
        If ProcessIds Is Nothing Then Return
        For Each TargetPid As Integer In ProcessIds.Distinct()
            Try
                Using Target As Process = Process.GetProcessById(TargetPid)
                    If Target.HasExited Then Continue For
                    Logger.Trace($"强制结束联机模块工作进程，PID：{TargetPid}")
                    Target.Kill()
                    Target.WaitForExit(500)
                End Using
            Catch ex As Exception
                Logger.Warn(ex, $"强制结束联机模块工作进程失败（PID {TargetPid}）")
            End Try
        Next
    End Sub



#End Region

#Region "进程"

    ''' <summary>记录「数据目录里这份核心是哪个版本」，用于判断是否需要更新。</summary>
    Public ReadOnly CoreVersionPath As String = DataPath & "version.txt"

    ''' <summary>读取已下载核心的版本；没有记录返回空串。</summary>
    Public Function GetInstalledVersion() As String
        Try
            If Not FileUtils.Exists(CoreVersionPath) Then Return ""
            Return IO.File.ReadAllText(CoreVersionPath).Trim()
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>记录联机模块版本（下载解压成功后调用）。</summary>
    Public Sub MarkCoreVersion(Version As String)
        Try
            If String.IsNullOrWhiteSpace(Version) Then Return
            DirectoryUtils.Create(DataPath)
            IO.File.WriteAllText(CoreVersionPath, Version.Trim(), New Text.UTF8Encoding(False))
        Catch ex As Exception
            Logger.Warn(ex, "记录联机模块版本失败")
        End Try
    End Sub

    ''' <summary>
    ''' 当前联机模块版本：优先读取 Terracotta\version.txt，没有记录时使用随包版本。
    ''' </summary>
    Public Function GetEffectiveVersion() As String
        Dim Installed As String = GetInstalledVersion()
        If Not String.IsNullOrWhiteSpace(Installed) Then Return Installed
        Return FallbackVersion
    End Function

    ''' <summary>联机模块自身日志文件：只在需要时把内存里的末尾几行落盘，不逐行写。</summary>
    Public ReadOnly ModuleLogPath As String = DataPath & "module.log"

    ''' <summary>模块最近输出的若干行（内存环形缓冲）。逐行写盘会把磁盘和界面一起拖死，所以只留内存。</summary>
    Private ReadOnly ModuleLogBuffer As New Collections.Concurrent.ConcurrentQueue(Of String)
    Private Const ModuleLogKeep As Integer = 300

    Private Sub AppendModuleLog(Line As String)
        Try
            If Line Is Nothing Then Return
            ModuleLogBuffer.Enqueue(Line)
            '只保留最后若干行，避免长时间运行占用内存
            Do While ModuleLogBuffer.Count > ModuleLogKeep
                Dim Dummy As String = Nothing
                If Not ModuleLogBuffer.TryDequeue(Dummy) Then Exit Do
            Loop
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>取模块日志末尾若干行（纯内存读取，不碰磁盘）。</summary>
    Public Function GetModuleLogTail(LineCount As Integer) As String
        Try
            Dim All As String() = ModuleLogBuffer.ToArray()
            If All.Length = 0 Then Return ""
            Dim Start As Integer = Math.Max(0, All.Length - LineCount)
            Return String.Join(vbCrLf, All.Skip(Start)).Trim()
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 读取陶瓦自身 application.log 的末尾若干行。
    ''' 模块在 --hmcl 模式下不输出控制台日志，真正的连接过程只写在
    ''' Instance-*\terracotta\[时间]\application.log 里，所以失败时要把它取出来。
    ''' </summary>
    Public Function GetApplicationLogTail(LineCount As Integer) As String
        Try
            If Not Directory.Exists(DataPath) Then Return ""
            Dim Newest As String = ""
            Dim NewestTime As Date = Date.MinValue
            For Each F As String In Directory.GetFiles(DataPath, "application.log", SearchOption.AllDirectories)
                Dim T As Date = IO.File.GetLastWriteTime(F)
                If T > NewestTime Then
                    NewestTime = T
                    Newest = F
                End If
            Next
            If String.IsNullOrWhiteSpace(Newest) Then Return ""
            '只读最后 64KB，避免大文件拖慢
            Dim All As String() = IO.File.ReadAllLines(Newest)
            If All.Length = 0 Then Return ""
            Dim Start As Integer = Math.Max(0, All.Length - LineCount)
            Return String.Join(vbCrLf, All.Skip(Start)).Trim()
        Catch ex As Exception
            Return ""
        End Try
    End Function
    ''' <summary>
    ''' 让联机模块正常退出，并把它自己的 application.log 抄出来。
    ''' 模块的日志是带缓冲写的，只有进程退出时才真正刷到磁盘；而实例临时目录
    ''' 会在退出后删除，所以必须先复制再清理，否则永远看不到失败原因。
    ''' </summary>
    Public Function ShutdownAndCollectLog(WaitMs As Integer, LineCount As Integer) As String
        Try
            Try
                RequestPort(ApiPort, "/state/ide", 3000)
            Catch ex As Exception
            End Try
            Try
                RequestPort(ApiPort, "/panic?peaceful=true", 3000)
            Catch ex As Exception
            End Try
            Dim StartTick As Integer = Environment.TickCount
            Do While BootstrapProcess IsNot Nothing AndAlso Not BootstrapProcess.HasExited
                If Environment.TickCount - StartTick > WaitMs Then Exit Do
                Thread.Sleep(100)
            Loop
            Thread.Sleep(300)
            PreserveApplicationLog()
            Return GetApplicationLogTail(LineCount)
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>把本次实例的 application.log 复制到数据目录，避免随临时目录一起被删掉。</summary>
    Private Sub PreserveApplicationLog()
        Try
            If Not Directory.Exists(InstanceTempPath) Then Return
            Dim Newest As String = ""
            Dim NewestTime As Date = Date.MinValue
            For Each F As String In Directory.GetFiles(InstanceTempPath, "application.log", SearchOption.AllDirectories)
                Dim T As Date = IO.File.GetLastWriteTime(F)
                If T > NewestTime Then
                    NewestTime = T
                    Newest = F
                End If
            Next
            If String.IsNullOrWhiteSpace(Newest) Then Return
            DirectoryUtils.Create(DataPath)
            IO.File.Copy(Newest, DataPath & "last-application.log", True)
            Logger.Info("已保留联机模块日志：last-application.log")
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 从模块日志里读出"这台机器到底连上了什么"。
    ''' 陶瓦只管报 PingHostFail，不区分是没连上中转节点、还是连上了却没看到对面，
    ''' 这两种情况处理方式完全不同，所以这里自己统计一遍。
    ''' </summary>
    Public Function DescribeNetwork() As String
        Try
            Dim Tail As String = GetApplicationLogTail(600)
            If String.IsNullOrWhiteSpace(Tail) Then Return "拿不到联机模块日志"
            Dim Peers As Integer = 0
            Dim DnsFail As Integer = 0
            Dim TimeoutFail As Integer = 0
            For Each Line As String In Tail.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                If Line.Contains("new peer added") Then Peers += 1
                If Line.Contains("dns lookup_ip failed") Then DnsFail += 1
                If Line.Contains("Err(Timeout") Then TimeoutFail += 1
            Next
            Dim Msg As New Text.StringBuilder
            Select Case Peers
                Case 0
                    Msg.Append("这台机器一个中转节点都没连上")
                Case 1
                    Msg.Append("这台机器只连上了 1 个中转节点，没看到对面那台机器")
                Case Else
                    Msg.Append($"这台机器连上了 {Peers} 个节点")
            End Select
            If DnsFail > 0 Then Msg.Append($"；{DnsFail} 次域名解析失败")
            If TimeoutFail > 0 Then Msg.Append($"；{TimeoutFail} 次连接超时")
            Return Msg.ToString()
        Catch ex As Exception
            Return "读取联机模块日志失败"
        End Try
    End Function

    ''' <summary>把内存里的模块日志落盘一次，供玩家反馈问题时取用。</summary>
    Public Sub DumpModuleLog()
        Try
            Dim All As String() = ModuleLogBuffer.ToArray()
            If All.Length = 0 Then Return
            DirectoryUtils.Create(DataPath)
            IO.File.WriteAllText(ModuleLogPath, String.Join(vbCrLf, All), New Text.UTF8Encoding(False))
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>联机模块可执行文件是否已经存在。</summary>
    Public Function IsCorePresent() As Boolean
        Return FileUtils.Exists(CorePath)
    End Function

    ''' <summary>
    ''' 启动联机模块，并等待其本地接口就绪。
    ''' 若模块已在运行则直接复用，不重复启动。
    ''' 若模块缺失或无法启动则抛出异常。
    ''' </summary>
    Public Sub StartCore()
        Dim StartVersion As Integer = BeginCoreStart()
        '已有可用实例则直接复用（关闭房间后模块会留在待机状态）
        If ApiPort > 0 Then
            Try
                RequestPort(ApiPort, "/meta", 1500)
                '确保回到待机，避免沿用上一次的房间状态
                Try
                    If Not RequestPort(ApiPort, "/state", 1500).Contains("waiting") Then RequestPort(ApiPort, "/state/ide", 3000)
                Catch ex As Exception
                    Logger.Warn(ex, "重置联机模块状态失败")
                End Try
                ThrowIfStartCanceled(StartVersion)
                Logger.Info($"复用已在运行的联机模块，端口 {ApiPort}")
                Return
            Catch ex As Exception
                ThrowIfStartCanceled(StartVersion)
                Logger.Warn(ex, "联机模块无响应，将重新启动")
                ApiPort = 0
            End Try
        End If
        Dim Exe As String = CorePath
        If Not FileUtils.Exists(Exe) Then
            Throw New Exception($"$找不到联机模块，请重新下载 缘启 或手动放置联机模块。{vbCrLf}预期位置：{Exe}")
        End If
        DirectoryUtils.Create(DataPath)
        '清理上一次的端口文件
        Dim PortFile As String = PortFilePath
        FileUtils.Delete(PortFile)
        '每个实例使用独立的临时目录，避免多开时共用同一个 EasyTier 与房间
        DirectoryUtils.Create(InstanceTempPath)
        '启动
        Dim Info As New ProcessStartInfo With {
            .FileName = Exe,
            .Arguments = $"--hmcl ""{PortFile}""",
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .WorkingDirectory = DataPath
        }
        Info.EnvironmentVariables("TEMP") = InstanceTempPath
        Info.EnvironmentVariables("TMP") = InstanceTempPath
        '把子进程输出接到日志文件：陶瓦自己的诊断信息（节点连通性、握手失败原因）都在这里
        Info.RedirectStandardOutput = True
        Info.RedirectStandardError = True
        Logger.Info($"正在启动联机模块：{Info.FileName} {Info.Arguments}")
        FileUtils.Delete(ModuleLogPath)
        BootstrapProcess = Process.Start(Info)
        '启动后的等待、握手解析或接口探测任一步失败，都必须结束已经拉起的陶瓦进程，避免半启动后驻留后台。
        Try
        ThrowIfStartCanceled(StartVersion)
        Try
            AddHandler BootstrapProcess.OutputDataReceived, Sub(Sender As Object, Args As DataReceivedEventArgs) AppendModuleLog(Args.Data)
            AddHandler BootstrapProcess.ErrorDataReceived, Sub(Sender As Object, Args As DataReceivedEventArgs) AppendModuleLog(Args.Data)
            BootstrapProcess.BeginOutputReadLine()
            BootstrapProcess.BeginErrorReadLine()
        Catch ex As Exception
            Logger.Warn(ex, "接管联机模块日志失败")
        End Try
        '等待端口文件出现
        Dim StartTime As Date = Now
        Do
            ThrowIfStartCanceled(StartVersion)
            If FileUtils.Exists(PortFile) Then Exit Do
            If (Now - StartTime).TotalSeconds > 20 Then
                Throw New Exception($"$联机模块启动超时。{vbCrLf}它可能被杀毒软件拦截，请把 缘启 与联机模块加入白名单后重试。")
            End If
            Thread.Sleep(100)
        Loop
        '读取端口
        Dim Raw As String = Nothing
        For i = 1 To 20
            Try
                Raw = FileUtils.ReadAsString(PortFile, Encoding.UTF8)
                If Not String.IsNullOrWhiteSpace(Raw) Then Exit For
            Catch ex As Exception
                Logger.Warn(ex, "读取联机模块端口文件失败")
            End Try
            Thread.Sleep(50)
        Next
        ThrowIfStartCanceled(StartVersion)
        FileUtils.Delete(PortFile)
        Dim PortValue As Integer = 0
        Try
            Dim PortToken = CType(Raw.DeserializeJson(), JObject)?("port")
            If PortToken IsNot Nothing Then Integer.TryParse(PortToken.ToString, PortValue)
        Catch ex As Exception
            Logger.Warn(ex, $"无法解析联机模块的端口信息：{Raw}")
        End Try
        If PortValue <= 0 Then Throw New Exception($"$无法获取联机模块的端口。{vbCrLf}请稍后重试，或重启电脑后重试。")
        ApiPort = PortValue
        Logger.Info($"联机模块已启动，端口 {ApiPort}")
        '等待接口可用
        For i = 1 To 50
            ThrowIfStartCanceled(StartVersion)
            Try
                ApiGet("/meta", 1000)
                Return
            Catch ex As Exception
                If i = 50 Then Throw
                Thread.Sleep(100)
            End Try
        Next
        Catch
            StopCore(Graceful:=False)
            Throw
        End Try
    End Sub

    ''' <summary>
    ''' 只把房间状态重置为待机（关闭房间 / 取消加载时使用），联机模块保持运行以便下次复用。
    ''' 不会阻塞调用线程，失败也不会抛出异常。
    ''' </summary>
    Public Sub ResetRoomAsync()
        Dim Port As Integer = ApiPort
        If Port <= 0 Then Return
        RunInNewThread(
        Sub()
            Try
                RequestPort(Port, "/state/ide", 3000)
                Logger.Info("已把联机模块重置为待机")
            Catch ex As Exception
                Logger.Warn(ex, "重置联机模块状态失败")
            End Try
        End Sub, "Terracotta Reset")
    End Sub

    ''' <summary>
    ''' 彻底停止联机模块。即使失败也不会抛出异常。
    ''' 先请求内嵌 EasyTier 正常断开并让进程自行退出；若超时，则按当前实例专属的端口文件名找到真正的工作进程并强制结束。
    ''' 这是同步方法，调用方需要避免在界面线程直接执行较长等待。
    ''' </summary>
    Public Sub StopCore(Optional Graceful As Boolean = True)
        BeginCoreStop()
        Try
            StopCoreInternal(Graceful)
        Finally
            EndCoreStop()
        End Try
    End Sub

    ''' <summary>异步彻底停止联机模块；入口处就登记退出请求，使仍在启动中的流程能立即发现自己已取消。</summary>
    Public Sub StopCoreAsync(Optional Graceful As Boolean = True)
        BeginCoreStop()
        RunInNewThread(
            Sub()
                Try
                    StopCoreInternal(Graceful)
                Finally
                    EndCoreStop()
                End Try
            End Sub, "Terracotta Exit")
    End Sub

    Private Sub StopCoreInternal(Optional Graceful As Boolean = True)
        SyncLock CoreStopLock
            Dim ExitPort As Integer = ApiPort
            ApiPort = 0 '先清零，避免界面时钟继续查询一个即将关闭的端口

            If Graceful AndAlso ExitPort > 0 Then
                '第一步：回到待机，让 EasyTier 收尾
                Try
                    RequestPort(ExitPort, "/state/ide", 1500)
                Catch ex As Exception
                    Logger.Info($"联机模块已退出或不再响应待机请求（{ex.Message}）")
                End Try
                For i = 1 To 8
                    Try
                        If RequestPort(ExitPort, "/state", 800).Contains("waiting") Then Exit For
                    Catch ex As Exception
                        Exit For '进程已经没了
                    End Try
                    Thread.Sleep(100)
                Next
            End If

            '第二步：请求进程退出
            If ExitPort > 0 Then
                Try
                    RequestPort(ExitPort, "/panic?peaceful=true", 2000)
                    Logger.Info("已请求联机模块退出")
                Catch ex As Exception
                    '陶瓦会先退出再响应，连接被重置属于正常现象
                    Logger.Info($"联机模块已退出（{ex.Message}）")
                End Try
            End If

            '第三步：等真正的陶瓦工作进程退出；引导进程提前退出不能作为清理完成的依据
            Dim Remaining As List(Of Integer) = GetWorkerProcessIds()
            If Remaining.Count > 0 AndAlso Not WaitForWorkerExit(Remaining, 1800) Then
                Remaining = GetWorkerProcessIds()
                KillWorkerProcesses(Remaining)
            End If
            '退出期间可能刚好派生/重启工作进程，再查一次并确保清干净
            Remaining = GetWorkerProcessIds()
            If Remaining.Count > 0 Then
                If Not WaitForWorkerExit(Remaining, 300) Then
                    KillWorkerProcesses(Remaining)
                End If
            End If

            If BootstrapProcess IsNot Nothing Then
                Try
                    If Not BootstrapProcess.HasExited Then
                        BootstrapProcess.Kill()
                        BootstrapProcess.WaitForExit(500)
                    End If
                    BootstrapProcess.Close()
                Catch ex As Exception
                    Logger.Warn(ex, "结束联机模块引导进程失败")
                Finally
                    BootstrapProcess = Nothing
                End Try
            End If

            '清理本实例专属的临时目录（内含内置 EasyTier 与锁文件）
            PreserveApplicationLog()
            Try
                DirectoryUtils.Delete(InstanceTempPath)
            Catch ex As Exception
                Logger.Warn(ex, "清理联机模块临时目录失败")
            End Try
        End SyncLock
    End Sub
#End Region

#Region "本地接口"

    Private HttpClientInstance As HttpClient = Nothing
    Private ReadOnly ClientLock As New Object

    Private Function GetHttpClient() As HttpClient
        SyncLock ClientLock
            If HttpClientInstance Is Nothing Then
                '本地回环请求，不能走系统代理
                Dim Handler As New HttpClientHandler With {.UseProxy = False}
                HttpClientInstance = New HttpClient(Handler) With {
                    .Timeout = System.Threading.Timeout.InfiniteTimeSpan
                }
                HttpClientInstance.DefaultRequestHeaders.Add("Accept", "application/json")
            End If
            Return HttpClientInstance
        End SyncLock
    End Function

    ''' <summary>
    ''' 请求联机模块的本地接口，并返回响应正文。
    ''' 请求失败或返回非 200 状态码时抛出异常。
    ''' </summary>
    Public Function ApiGet(Path As String, Optional Timeout As Integer = 5000) As String
        If ApiPort <= 0 Then Throw New Exception("联机模块尚未启动")
        Return RequestPort(ApiPort, Path, Timeout)
    End Function

    ''' <summary>
    ''' 请求指定端口的联机模块本地接口，并返回响应正文。
    ''' </summary>
    Private Function RequestPort(Port As Integer, Path As String, Optional Timeout As Integer = 5000) As String
        Dim Url As String = $"http://127.0.0.1:{Port}{Path}"
        Using Cts As New CancellationTokenSource(Timeout)
            Dim RequestTask = GetHttpClient().GetAsync(Url, Cts.Token)
            Try
                RequestTask.Wait()
            Catch ex As AggregateException
                Dim Inner As Exception = ex.InnerException
                If TypeOf Inner Is TaskCanceledException OrElse TypeOf Inner Is OperationCanceledException Then
                    Throw New Exception($"请求联机模块接口超时（{Path.BeforeFirst("?")}）", Inner)
                End If
                Throw New Exception($"无法连接联机模块（{Path.BeforeFirst("?")}）：{Inner?.Message}", Inner)
            End Try
            Dim Response = RequestTask.Result
            Dim Body As String = Response.Content.ReadAsStringAsync().Result
            If Not Response.IsSuccessStatusCode Then
                Throw New Exception($"联机模块接口返回 {CInt(Response.StatusCode)}（{Path.BeforeFirst("?")}）：{Body}")
            End If
            Return Body
        End Using
    End Function

    ''' <summary>
    ''' 获取当前房间状态。
    ''' </summary>
    Public Function GetRoomState(Optional Timeout As Integer = 5000) As TerracottaState
        Return New TerracottaState(ApiGet("/state", Timeout).DeserializeJson())
    End Function

    ''' <summary>
    ''' 重置为待机状态，用于「返回主页」等操作。
    ''' </summary>
    Public Function ResetRoomState() As Boolean
        Try
            ApiGet("/state/ide", 3000)
            Return True
        Catch ex As Exception
            Logger.Warn(ex, "重置联机状态失败")
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 以房主身份创建房间（由联机模块自动扫描本机 Minecraft 端口）。
    ''' </summary>
    Public Function CreateRoom(Optional PlayerName As String = Nothing, Optional PublicNodes As IEnumerable(Of String) = Nothing) As Boolean
        ApiGet("/state/scanning" & BuildQuery(PlayerName, PublicNodes), 10000)
        Return True
    End Function

    ''' <summary>
    ''' 以加入方身份加入房间。
    ''' </summary>
    Public Function JoinRoom(Room As String, Optional PlayerName As String = Nothing, Optional PublicNodes As IEnumerable(Of String) = Nothing) As Boolean
        Dim Query As String = BuildQuery(PlayerName, PublicNodes)
        Dim RoomQuery As String = "room=" & Uri.EscapeDataString(Room)
        If String.IsNullOrEmpty(Query) Then Query = "?" & RoomQuery Else Query = "?" & RoomQuery & "&" & Query.TrimStart("?"c)
        ApiGet("/state/guesting" & Query, 10000)
        Return True
    End Function

    Private Function BuildQuery(PlayerName As String, PublicNodes As IEnumerable(Of String)) As String
        Dim Parts As New List(Of String)
        If Not String.IsNullOrWhiteSpace(PlayerName) Then Parts.Add("player=" & Uri.EscapeDataString(PlayerName.Trim))
        If PublicNodes IsNot Nothing Then
            For Each Node As String In PublicNodes
                If Not String.IsNullOrWhiteSpace(Node) Then Parts.Add("public_nodes=" & Uri.EscapeDataString(Node.Trim))
            Next
        End If
        If Not Parts.Any Then Return ""
        Return "?" & Parts.Join("&")
    End Function

    ''' <summary>
    ''' 把联机模块的异常类型转换为给玩家看的标题。
    ''' </summary>
    Public Function GetExceptionBrief(Type As Integer) As String
        Select Case Type
            Case 0 : Return "无法连接房主"
            Case 1 : Return "与房主的连接已中断"
            Case 2 : Return "联机组件崩溃"
            Case 3 : Return "房主的联机组件崩溃"
            Case 4 : Return "房主的游戏端口连不通"
            Case 5 : Return "房主的大厅响应异常"
            Case Else : Return "联机出现未知错误"
        End Select
    End Function

    ''' <summary>
    ''' 把联机模块的异常类型转换为给玩家看的详细说明。
    ''' </summary>
    Public Function GetExceptionDetail(Type As Integer) As String
        Select Case Type
            Case 0 : Return $"连不上房主：邀请码有效说明房主的房间还在，卡住的是「你和房主没接上」。{vbCrLf}中转节点每次分给双方的服务器是随机挑的，两边落到不同服务器就永远找不到对方。{vbCrLf}{vbCrLf}可以这样试：{vbCrLf}- 两边都把 设置 → 工具 → 联机 → 额外节点 填成 -（只走直连，同一局域网/同一路由器最稳）{vbCrLf}- 或两边填同一个节点：https://etnode.zkitefly.eu.org/node1{vbCrLf}- 再点一次重试也有用：每次重试会重新分配中转服务器"
            Case 1 : Return $"房主可能已离开房间，请重新加入。"
            Case 2 : Return $"请重试。若反复出现，请向开发者反馈。"
            Case 3 : Return $"请让房主重试。若反复出现，请向开发者反馈。"
            Case 4 : Return $"房主那边的游戏端口连接被重置：请让房主确认游戏还在运行、没有关闭存档后重试。"
            Case 5 : Return $"房主的大厅响应无效：请让房主重新创建房间后重试。"
            Case Else : Return $"请重试。若反复出现，请向开发者反馈。"
        End Select
    End Function

#End Region

#Region "状态模型"

    ''' <summary>
    ''' 房间中的一名成员。
    ''' </summary>
    Public Class TerracottaProfile
        ''' <summary>
        ''' 设备唯一标识。
        ''' </summary>
        Public MachineID As String = Nothing
        ''' <summary>
        ''' 玩家显示名。
        ''' </summary>
        Public Name As String = Nothing
        ''' <summary>
        ''' 来源标识。
        ''' </summary>
        Public Vendor As String = Nothing
        ''' <summary>
        ''' HOST（房主）/ LOCAL（本机玩家）/ GUEST（其他加入者）。
        ''' </summary>
        Public Kind As String = Nothing

        Public Sub New()
        End Sub
        Public Sub New(Token As JToken)
            If Token Is Nothing Then Return
            If Token("machine_id") IsNot Nothing Then MachineID = Token("machine_id").ToString
            If Token("name") IsNot Nothing Then Name = Token("name").ToString
            If Token("vendor") IsNot Nothing Then Vendor = Token("vendor").ToString
            If Token("kind") IsNot Nothing Then Kind = Token("kind").ToString
        End Sub
    End Class

    ''' <summary>
    ''' GET /state 的响应。
    ''' </summary>
    Public Class TerracottaState
        ''' <summary>
        ''' waiting / host-scanning / host-starting / host-ok / guest-connecting / guest-starting / guest-ok / exception。
        ''' </summary>
        Public State As String = "waiting"
        ''' <summary>
        ''' 状态序号，每次状态变化都会单调递增。
        ''' </summary>
        Public Index As Integer = -1
        ''' <summary>
        ''' 房间邀请码，形如 U/XXXX-XXXX-XXXX-XXXX。
        ''' </summary>
        Public Room As String = Nothing
        ''' <summary>
        ''' 加入成功后可直接连接的地址（多人游戏备用直连地址）。
        ''' </summary>
        Public Url As String = Nothing
        ''' <summary>
        ''' 加入时的 NAT 连接难度：UNKNOWN / EASIEST / SIMPLE / MEDIUM / TOUGH。
        ''' </summary>
        Public Difficulty As String = Nothing
        ''' <summary>
        ''' 异常类型，仅在 State 为 exception 时有效。
        ''' </summary>
        Public ExceptionType As Integer = -1
        ''' <summary>
        ''' 房间成员列表。
        ''' </summary>
        Public Profiles As New List(Of TerracottaProfile)

        Public Sub New()
        End Sub
        Public Sub New(Token As JToken)
            If Token Is Nothing Then Return
            If Token("state") IsNot Nothing Then State = Token("state").ToString
            If Token("index") IsNot Nothing Then Integer.TryParse(Token("index").ToString, Index)
            If Token("room") IsNot Nothing Then Room = Token("room").ToString
            If Token("url") IsNot Nothing Then Url = Token("url").ToString
            If Token("difficulty") IsNot Nothing Then Difficulty = Token("difficulty").ToString
            If Token("type") IsNot Nothing Then Integer.TryParse(Token("type").ToString, ExceptionType)
            Dim ProfileList = Token("profiles")
            If ProfileList IsNot Nothing AndAlso TypeOf ProfileList Is JArray Then
                For Each Item As JToken In CType(ProfileList, JArray)
                    Profiles.Add(New TerracottaProfile(Item))
                Next
            End If
        End Sub

        ''' <summary>
        ''' 房间内人数，至少为 1。
        ''' </summary>
        Public ReadOnly Property PeopleCount As Integer
            Get
                Return Math.Max(Profiles.Count, 1)
            End Get
        End Property

        ''' <summary>
        ''' 成员显示名，以「、」分隔。
        ''' </summary>
        Public ReadOnly Property PlayerNames As String
            Get
                Return Profiles.Select(Function(p) p.Name).
                    Where(Function(n) Not String.IsNullOrWhiteSpace(n)).Join("、")
            End Get
        End Property

        Public ReadOnly Property IsException As Boolean
            Get
                Return State = "exception"
            End Get
        End Property

        ''' <summary>
        ''' NAT 连接难度的中文说明。
        ''' </summary>
        Public ReadOnly Property DifficultyText As String
            Get
                Select Case Difficulty
                    Case "EASIEST" : Return "非常容易"
                    Case "SIMPLE" : Return "较容易"
                    Case "MEDIUM" : Return "一般"
                    Case "TOUGH" : Return "较困难"
                    Case Else : Return "未知"
                End Select
            End Get
        End Property
    End Class

#End Region

#Region "下载与解压"

    ''' <summary>
    ''' 根据 CPU 架构获取应当下载的联机模块地址（按优先级排列）。
    ''' </summary>
    Public Function GetDownloadUrls(Architecture As String, Optional KnownVersion As String = Nothing) As List(Of String)
        Dim Version As String = If(String.IsNullOrWhiteSpace(KnownVersion), GetLatestVersion(), KnownVersion)
        Dim FileName As String = $"terracotta-{Version}-windows-{Architecture}-pkg.tar.gz"
        Return New List(Of String) From {
            $"https://github.com/burningtnt/Terracotta/releases/download/v{Version}/{FileName}",
            $"https://gitee.com/burningtnt/Terracotta/releases/download/v{Version}/{FileName}",
            $"https://cnb.cool/HMCL-Terracotta/Terracotta/-/releases/download/v{Version}/{FileName}"
        }
    End Function

    ''' <summary>
    ''' 获取联机模块的最新版本号。失败时使用内置版本号。
    ''' </summary>
    Public Function GetLatestVersion() As String
        Dim Version As String = ""
        If TryGetLatestVersion(Version) Then Return Version
        Return FallbackVersion
    End Function

    ''' <summary>
    ''' 查询官方最新版本；拿不到（断网、超时）时返回 False，调用方据此决定是否动本地模块。
    ''' 不能把"查询失败"当成"最新版是 FallbackVersion"，否则断网时会把本地更新的模块误降级。
    ''' </summary>
    Public Function TryGetLatestVersion(ByRef Version As String) As Boolean
        Version = ""
        Try
            Dim Raw As String = NetRequestByClient("https://api.github.com/repos/burningtnt/Terracotta/releases/latest",
                RequireJson:=True, Timeout:=8000)
            Dim Tag = CType(Raw.DeserializeJson(), JObject)?("tag_name")
            If Tag IsNot Nothing Then
                Dim Value As String = Tag.ToString.Trim.TrimStart("v"c)
                If Not String.IsNullOrWhiteSpace(Value) Then
                    Version = Value
                    Return True
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "获取联机模块版本失败")
        End Try
        Return False
    End Function

    ''' <summary>判断 Target 是否比 Current 新；两边格式都解析不了时退回"不相等即视为不同"。</summary>
    Public Function IsNewerVersion(Current As String, Target As String) As Boolean
        If String.IsNullOrWhiteSpace(Target) Then Return False
        If String.IsNullOrWhiteSpace(Current) Then Return True
        If String.Equals(Current.Trim(), Target.Trim(), StringComparison.OrdinalIgnoreCase) Then Return False
        Dim Cur As Version = Nothing, Tar As Version = Nothing
        If Version.TryParse(Current.Trim(), Cur) AndAlso Version.TryParse(Target.Trim(), Tar) Then Return Tar > Cur
        Return True
    End Function

    ''' <summary>
    ''' 解压下载得到的联机模块压缩包（.tar.gz），返回可执行文件路径。
    ''' </summary>
    Public Function ExtractPackage(FilePath As String) As String
        Dim ExtractPath As String = DataPath & "Extract\"
        DirectoryUtils.Create(ExtractPath)
        Dim TarPath As String = Environment.SystemDirectory & "\tar.exe"
        If Not FileUtils.Exists(TarPath) Then
            Throw New Exception($"$系统缺少 tar.exe，无法解压联机模块。{vbCrLf}联机模块需要 Windows 10 及以上版本。")
        End If
        Dim Info As New ProcessStartInfo With {
            .FileName = TarPath,
            .Arguments = $"-xzf ""{FilePath}"" -C ""{ExtractPath.TrimEnd(IO.Path.DirectorySeparatorChar)}""",
            .UseShellExecute = False,
            .CreateNoWindow = True
        }
        Logger.Info($"正在解压联机模块：{Info.Arguments}")
        Dim TarProcess = Process.Start(Info)
        TarProcess.WaitForExit(60000)
        If TarProcess.ExitCode <> 0 Then Throw New Exception($"$解压联机模块失败（tar 退出码 {TarProcess.ExitCode}）。")
        '整理文件
        Dim Files As String() = Directory.GetFiles(ExtractPath, "*", SearchOption.AllDirectories)
        Dim ExeFile As String = Files.FirstOrDefault(Function(f) f.ToLower.EndsWith(".exe"))
        If ExeFile Is Nothing Then Throw New Exception("联机模块压缩包内容有误，请稍后重试！")
        FileUtils.Delete(CorePath)
        FileUtils.Move(ExeFile, CorePath)
        For Each Dll As String In Files.Where(Function(f) f.ToLower.EndsWith(".dll"))
            FileUtils.Move(Dll, DataPath & IO.Path.GetFileName(Dll))
        Next
        DirectoryUtils.Delete(ExtractPath)
        FileUtils.Delete(FilePath)
        Return CorePath
    End Function

#End Region

End Module
