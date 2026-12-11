Imports System.IO.Compression
Imports System.Net
Imports System.Net.Sockets
Imports System.Text

''' <summary>
''' 局域网文件传输：发送端开一个极小的 TCP 服务并持续广播，接收端凭四位码在局域网里找到它。
''' <para/>协议刻意做得极简，只在本模块内自用：
''' 广播包 <c>YQLTR|码|端口|Base64(名称)|字节数|是否文件夹</c>，
''' 连接后发一行 <c>GET</c>，服务端回一行 <c>OK 字节数</c> 再吐原始数据。
''' <para/>不走 HTTP：不需要管理员权限注册 URL 前缀，也不依赖任何外部组件。
''' </summary>
Public Module ModLanTransfer

    ''' <summary>发现用的 UDP 端口，接收端监听它等广播。</summary>
    Private Const DiscoveryPort As Integer = 52847
    Private Const Magic As String = "YQLTR"

    ''' <summary>一次发送会话。</summary>
    Public Class TransferSession
        ''' <summary>四位数字码。</summary>
        Public Code As String = ""
        Public Port As Integer = 0
        Public PackageName As String = ""
        Public PackageSize As Long = 0
        ''' <summary>本次发的是文件夹或多项（对方收到后按压缩包处理）。</summary>
        Public IsFolder As Boolean = False
        Public PackagePath As String = ""

        Friend Stopping As Boolean = False
        Friend Listener As TcpListener
        Friend TempZip As String = ""
        Friend BroadcastThread As Thread
        Friend ServeThread As Thread
        ''' <summary>已经有人连上来取过文件。</summary>
        Public Downloads As Integer = 0
    End Class

    ''' <summary>接收端找到的发送方信息。</summary>
    Public Class TransferInfo
        Public IP As String = ""
        Public Port As Integer = 0
        Public Name As String = ""
        Public Size As Long = 0
        Public IsFolder As Boolean = False
    End Class

#Region "发送端"

    ''' <summary>开始一次发送：打包 → 监听 → 广播。失败时抛异常。</summary>
    Public Function StartSession(Paths As List(Of String)) As TransferSession
        If Paths Is Nothing OrElse Paths.Count = 0 Then Throw New Exception("没有选择要发送的内容")
        Dim Session As New TransferSession
        '四位码：1000–9999，避开 0000 这种一眼看不出是码的
        Session.Code = New Random(GetUuid() * 7 + Environment.TickCount).Next(1000, 9999).ToString()

        '打包：单个普通文件直接发原件，其余压成一个 zip
        Dim Packed As (Path As String, Name As String, IsFolder As Boolean) = PackPaths(Paths)
        Session.PackagePath = Packed.Path
        Session.PackageName = Packed.Name
        Session.IsFolder = Packed.IsFolder
        Session.TempZip = If(Packed.Path = Paths(0), "", Packed.Path)
        Session.PackageSize = New IO.FileInfo(Session.PackagePath).Length

        '监听任意可用端口
        Session.Listener = New TcpListener(IPAddress.Any, 0)
        Session.Listener.Start()
        Session.Port = CType(Session.Listener.LocalEndpoint, IPEndPoint).Port

        Session.Stopping = False
        Session.BroadcastThread = New Thread(Sub() BroadcastLoop(Session)) With {
            .IsBackground = True, .Name = "LanSend Broadcast"}
        Session.BroadcastThread.Start()
        Session.ServeThread = New Thread(Sub() AcceptLoop(Session)) With {
            .IsBackground = True, .Name = "LanSend Accept"}
        Session.ServeThread.Start()

        Logger.Info($"局域网发送已启动：码 {Session.Code}，端口 {Session.Port}，文件 {Session.PackageName}")
        Return Session
    End Function

    ''' <summary>停止发送并清理临时包。</summary>
    Public Sub StopSession(Session As TransferSession)
        If Session Is Nothing Then Return
        Try
            Session.Stopping = True
            Try
                Session.Listener?.Stop()
            Catch ex As Exception
            End Try
            Try
                If Not String.IsNullOrWhiteSpace(Session.TempZip) AndAlso FileUtils.Exists(Session.TempZip) Then
                    FileUtils.Delete(Session.TempZip)
                End If
            Catch ex As Exception
                Logger.Warn(ex, "清理局域网发送的临时包失败")
            End Try
            Logger.Info($"局域网发送已停止：码 {Session.Code}")
        Catch ex As Exception
            Logger.Warn(ex, "停止局域网发送失败")
        End Try
    End Sub

    ''' <summary>单个普通文件直接可用；文件夹或多项压成一个 zip。</summary>
    Private Function PackPaths(Paths As List(Of String)) As (Path As String, Name As String, IsFolder As Boolean)
        '只选了一个文件：原样发，对方收到的就是原文件名
        If Paths.Count = 1 AndAlso Not DirectoryUtils.Exists(Paths(0)) Then
            Dim Only As String = Paths(0)
            If Not FileUtils.Exists(Only) Then Throw New Exception("找不到要发送的文件：" & Only)
            Return (Only, IO.Path.GetFileName(Only), False)
        End If

        '文件夹 / 多项：压到临时目录
        DirectoryUtils.Create(PathTemp)
        Dim ZipPath As String = PathTemp & "LanSend_" & GetUuid() & ".zip"
        If FileUtils.Exists(ZipPath) Then FileUtils.Delete(ZipPath)
        Dim Name As String = If(Paths.Count = 1,
                                IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Paths(0))),
                                "文件传输_" & Now.ToString("HHmmss"))
        Using Archive As ZipArchive = ZipFile.Open(ZipPath, ZipArchiveMode.Create)
            For Each Item As String In Paths
                If DirectoryUtils.Exists(Item) Then
                    AddFolderToArchive(Archive, Item, IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Item)))
                ElseIf FileUtils.Exists(Item) Then
                    Archive.CreateEntryFromFile(Item, IO.Path.GetFileName(Item), CompressionLevel.Optimal)
                End If
            Next
        End Using
        Return (ZipPath, Name & ".zip", True)
    End Function

    ''' <summary>把一个文件夹里的内容按「文件夹名/相对路径」塞进压缩包。</summary>
    Private Sub AddFolderToArchive(Archive As ZipArchive, Folder As String, EntryPrefix As String)
        Dim Root As String = PathUtils.AddSlashSuffix(PathUtils.RemoveSlashSuffix(Folder))
        For Each FilePath As String In DirectoryUtils.EnumerateFiles(Folder, True)
            Try
                Dim Relative As String = FilePath.Substring(Root.Length).Replace("\"c, "/"c)
                If String.IsNullOrWhiteSpace(Relative) Then Continue For
                Archive.CreateEntryFromFile(FilePath, EntryPrefix & "/" & Relative, CompressionLevel.Optimal)
            Catch ex As Exception
                '单个文件读不到不该让整包失败
                Logger.Warn(ex, "打包时跳过文件：" & FilePath)
            End Try
        Next
    End Sub

    ''' <summary>持续把「码 + 端口 + 文件名」广播到局域网。</summary>
    Private Sub BroadcastLoop(Session As TransferSession)
        Try
            Using Udp As New UdpClient()
                Udp.EnableBroadcast = True
                Dim Name64 As String = Convert.ToBase64String(Encoding.UTF8.GetBytes(Session.PackageName))
                Dim Payload As String = $"{Magic}|{Session.Code}|{Session.Port}|{Name64}|{Session.PackageSize}|{If(Session.IsFolder, "1", "0")}"
                Dim Bytes As Byte() = Encoding.UTF8.GetBytes(Payload)
                Dim Target As New IPEndPoint(IPAddress.Broadcast, DiscoveryPort)
                '再发一份到本机回环：同一台电脑上开两个启动器自测时，
                '广播包不一定回得到本机监听端，回环这一份能保证收得到
                Dim Loopback As New IPEndPoint(IPAddress.Loopback, DiscoveryPort)
                While Not Session.Stopping
                    Try
                        Udp.Send(Bytes, Bytes.Length, Target)
                    Catch ex As Exception
                        '网卡切换、临时断网都会抛，继续下一轮就行
                    End Try
                    Try
                        Udp.Send(Bytes, Bytes.Length, Loopback)
                    Catch ex As Exception
                    End Try
                    Thread.Sleep(800)
                End While
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "局域网发送：广播线程退出")
        End Try
    End Sub

    Private Sub AcceptLoop(Session As TransferSession)
        While Not Session.Stopping
            Try
                Dim Client As TcpClient = Session.Listener.AcceptTcpClient()
                ThreadPool.QueueUserWorkItem(
                    Sub()
                        ServeClient(Session, Client)
                    End Sub)
            Catch ex As Exception
                If Not Session.Stopping Then Logger.Warn(ex, "局域网发送：接受连接失败")
                Exit While
            End Try
        End While
    End Sub

    ''' <summary>一次取件请求：读一行 GET，回一行 OK + 长度，然后吐数据。</summary>
    Private Sub ServeClient(Session As TransferSession, Client As TcpClient)
        Try
            Using Client
                Client.ReceiveTimeout = 15000
                Client.SendTimeout = 15000
                Dim Stream As IO.Stream = Client.GetStream()
                Dim Command As String = ReadLine(Stream)
                If Command Is Nothing OrElse Not Command.StartsWith("GET", StringComparison.OrdinalIgnoreCase) Then Return

                Dim Source As New IO.FileStream(Session.PackagePath, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.Read)
                Using Source
                    Dim Header As Byte() = Encoding.UTF8.GetBytes($"OK {Source.Length}" & vbLf)
                    Stream.Write(Header, 0, Header.Length)
                    Dim Buffer(65535) As Byte
                    Dim Sent As Long = 0
                    While Sent < Source.Length
                        Dim N As Integer = Source.Read(Buffer, 0, Buffer.Length)
                        If N <= 0 Then Exit While
                        Stream.Write(Buffer, 0, N)
                        Sent += N
                    End While
                    Stream.Flush()
                End Using
                Session.Downloads += 1
                Logger.Info($"局域网发送：已送出 {Session.PackageName}")
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "局域网发送：单次请求失败")
        End Try
    End Sub

#End Region

#Region "接收端"

    ''' <summary>
    ''' 在局域网里按四位码找发送方。找不到返回 False。
    ''' <para/>广播每 800ms 一次，这里按 200ms 轮询，超时由调用方给。
    ''' </summary>
    Public Function FindSender(Code As String, TimeoutMs As Integer, ByRef Info As TransferInfo) As Boolean
        Info = Nothing
        If String.IsNullOrWhiteSpace(Code) Then Return False
        Dim Deadline As Long = GetTimeMs() + TimeoutMs
        Try
            Using Udp As New UdpClient()
                '别的接收端或发送端可能也占着这个端口，允许复用
                Try
                    Udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, True)
                Catch ex As Exception
                End Try
                Udp.Client.Bind(New IPEndPoint(IPAddress.Any, DiscoveryPort))
                Udp.Client.ReceiveTimeout = 200
                While GetTimeMs() < Deadline
                    Try
                        Dim Remote As New IPEndPoint(IPAddress.Any, 0)
                        Dim Bytes As Byte() = Udp.Receive(Remote)
                        Dim Text As String = Encoding.UTF8.GetString(Bytes)
                        Dim Parts As String() = Text.Split("|"c)
                        If Parts.Length >= 6 AndAlso Parts(0) = Magic AndAlso Parts(1) = Code Then
                            Dim Found As New TransferInfo With {
                                .IP = Remote.Address.ToString(),
                                .Port = CInt(Parts(2)),
                                .Name = Encoding.UTF8.GetString(Convert.FromBase64String(Parts(3))),
                                .Size = CLng(Parts(4)),
                                .IsFolder = Parts(5) = "1"}
                            Info = Found
                            Return True
                        End If
                    Catch ex As SocketException
                        '超时是正常的：继续等下一个广播
                    End Try
                End While
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "局域网接收：搜索发送方失败")
        End Try
        Return False
    End Function

    ''' <summary>
    ''' 从发送方取回文件并落到 <paramref name="TargetFolder"/>，返回落地路径。
    ''' 文件夹包会解压成同名目录后删掉 zip。
    ''' </summary>
    ''' <param name="IsCanceled">返回 True 表示用户要求中断。</param>
    Public Function Download(Info As TransferInfo, TargetFolder As String,
                             Optional OnProgress As Action(Of Double) = Nothing,
                             Optional IsCanceled As Func(Of Boolean) = Nothing) As String
        If Info Is Nothing Then Throw New Exception("没有可用的发送方信息")
        DirectoryUtils.Create(TargetFolder)
        Dim Received As String = UniqueTarget(TargetFolder, Info.Name)

        Using Client As New TcpClient()
            Client.Connect(Info.IP, Info.Port)
            Client.ReceiveTimeout = 20000
            Dim Stream As IO.Stream = Client.GetStream()
            Dim Command As Byte() = Encoding.UTF8.GetBytes("GET" & vbLf)
            Stream.Write(Command, 0, Command.Length)

            Dim Header As String = ReadLine(Stream)
            If Header Is Nothing OrElse Not Header.StartsWith("OK ", StringComparison.Ordinal) Then
                Throw New Exception("对方的响应无法识别")
            End If
            Dim Total As Long = CLng(Header.Substring(3))

            Using Output As New IO.FileStream(Received, IO.FileMode.Create, IO.FileAccess.Write)
                Dim Buffer(65535) As Byte
                Dim Read As Long = 0
                While Read < Total
                    If IsCanceled IsNot Nothing AndAlso IsCanceled() Then
                        Throw New OperationCanceledException("接收已取消")
                    End If
                    Dim Want As Integer = CInt(Math.Min(Buffer.Length, Total - Read))
                    Dim N As Integer = Stream.Read(Buffer, 0, Want)
                    If N <= 0 Then Exit While
                    Output.Write(Buffer, 0, N)
                    Read += N
                    OnProgress?.Invoke(If(Total <= 0, 0, Read / Total))
                End While
                If Read < Total Then Throw New Exception("传输中断，只收到一部分")
            End Using
        End Using

        '文件夹包：解压成目录，再删掉中间的 zip
        If Info.IsFolder AndAlso Received.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then
            Try
                Dim ExtractDir As String = UniqueFolder(TargetFolder, IO.Path.GetFileNameWithoutExtension(Received))
                DirectoryUtils.Create(ExtractDir)
                FileUtils.ExtractToDirectory(Received, ExtractDir)
                Try
                    FileUtils.Delete(Received, True)
                Catch ex As Exception
                    Logger.Warn(ex, "删除已解压的临时 zip 失败")
                End Try
                Logger.Info($"局域网接收完成：{ExtractDir}")
                Return ExtractDir
            Catch ex As Exception
                Logger.Warn(ex, "解压接收到的压缩包失败，保留原件")
                Return Received
            End Try
        End If

        Logger.Info($"局域网接收完成：{Received}")
        Return Received
    End Function

    ''' <summary>同名时加序号，不覆盖已有内容。</summary>
    Private Function UniqueTarget(Folder As String, Name As String) As String
        Dim SafeName As String = SanitizeFileName(Name)
        Dim Candidate As String = PathUtils.AddSlashSuffix(Folder) & SafeName
        Dim Index As Integer = 2
        Do While (FileUtils.Exists(Candidate) OrElse DirectoryUtils.Exists(Candidate)) AndAlso Index <= 999
            Candidate = PathUtils.AddSlashSuffix(Folder) &
                        IO.Path.GetFileNameWithoutExtension(SafeName) & "(" & Index & ")" & IO.Path.GetExtension(SafeName)
            Index += 1
        Loop
        Return Candidate
    End Function

    Private Function UniqueFolder(Folder As String, Name As String) As String
        Dim SafeName As String = SanitizeFileName(Name)
        Dim Candidate As String = PathUtils.AddSlashSuffix(Folder) & SafeName
        Dim Index As Integer = 2
        Do While DirectoryUtils.Exists(Candidate) AndAlso Index <= 999
            Candidate = PathUtils.AddSlashSuffix(Folder) & SafeName & "(" & Index & ")"
            Index += 1
        Loop
        Return Candidate
    End Function

    Private Function SanitizeFileName(Name As String) As String
        Dim S As String = If(Name, "").Trim()
        If S = "" Then S = "接收的文件"
        For Each C As Char In IO.Path.GetInvalidFileNameChars()
            S = S.Replace(C, "_"c)
        Next
        S = S.TrimEnd("."c, " "c)
        If String.IsNullOrWhiteSpace(S) Then S = "接收的文件"
        Return S
    End Function

#End Region

#Region "杂项"

    ''' <summary>逐字节读一行（到 \n 为止），避免 StreamReader 把后面的二进制数据一起吞掉。</summary>
    Private Function ReadLine(Stream As IO.Stream) As String
        Dim Sb As New StringBuilder()
        While True
            Dim B As Integer = Stream.ReadByte()
            If B < 0 Then Exit While
            If B = 10 Then Exit While
            If B <> 13 Then Sb.Append(ChrW(B))
            If Sb.Length > 4096 Then Exit While
        End While
        Return Sb.ToString()
    End Function

    ''' <summary>本机在局域网里的地址，用于给用户看「对方可以连这个地址」。</summary>
    Public Function GetLocalAddress() As String
        Try
            For Each Address As IPAddress In Dns.GetHostAddresses(Dns.GetHostName())
                If Address.AddressFamily = AddressFamily.InterNetwork AndAlso
                   Not Address.ToString().StartsWith("127.", StringComparison.Ordinal) AndAlso
                   Not Address.ToString().StartsWith("169.254.", StringComparison.Ordinal) Then
                    Return Address.ToString()
                End If
            Next
        Catch ex As Exception
        End Try
        Return ""
    End Function

#End Region

End Module