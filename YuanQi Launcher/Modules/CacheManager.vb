Imports System.IO

''' <summary>
''' 缓存管理：把散落在程序目录里的各类缓存归类、统计占用、按需清理。
''' 这些内容都在 YQL 下，删掉只会让用到的东西重新生成，不影响存档与游戏本身。
''' </summary>
Public Module CacheManager

#Region "分类定义"

    Public Enum CacheKind
        SeedMap
        NetApi
        HelpPage
        ResourceSearch
        CommandIds
        LocalModInfo
        SkinAvatar
        News
        UpdateNotes
        WebData
        TempFiles
        GameLogs
        CrashReports
        LauncherLogs
    End Enum

    ''' <summary>一类缓存里的一个目标：整个目录（递归），或目录下匹配通配符的文件。</summary>
    Public Class CacheTarget
        Public Path As String
        ''' <summary>为空表示递归处理整个目录；否则只处理该目录下匹配此通配符的文件（VB Like 语法）。</summary>
        Public Pattern As String
        ''' <summary>跳过最近这么多分钟内改过的文件，避免删掉正在下载的临时文件。</summary>
        Public SkipRecentMinutes As Integer
    End Class

    ''' <summary>一类缓存。</summary>
    Public Class CacheCategory
        Public Kind As CacheKind
        Public Name As String
        Public Hint As String
        ''' <summary>清理前的确认正文；Nothing 表示不用确认，直接清理。</summary>
        Public Confirm As String
        Public Targets As New List(Of CacheTarget)
        '以下为统计结果
        Public Bytes As Long
        Public Files As Integer
        ''' <summary>占用的显示文本。</summary>
        Public ReadOnly Property SizeText As String
            Get
                If Files = 0 Then Return "—"
                Return ModArchive.FormatSize(Bytes)
            End Get
        End Property
    End Class

    Private Function T(Path As String, Optional Pattern As String = Nothing, Optional SkipRecentMinutes As Integer = 0) As CacheTarget
        Return New CacheTarget With {.Path = Path, .Pattern = Pattern, .SkipRecentMinutes = SkipRecentMinutes}
    End Function

    Private Function C(Kind As CacheKind, Name As String, Hint As String, Confirm As String, ParamArray Targets As CacheTarget()) As CacheCategory
        Dim Cat As New CacheCategory With {.Kind = Kind, .Name = Name, .Hint = Hint, .Confirm = Confirm}
        Cat.Targets.AddRange(Targets)
        Return Cat
    End Function

    ''' <summary>全部缓存分类（不含统计结果），按占用大小的经验顺序排列。</summary>
    Public Function GetCategories() As List(Of CacheCategory)
        Return New List(Of CacheCategory) From {
            C(CacheKind.SeedMap, "地图瓦片",
              "查看过的种子地图区域。清理后再次查看会重新计算，存档不受影响。", Nothing,
              T(SeedMapCache.RootDir())),
            C(CacheKind.WebData, "内置网页数据",
              "在启动器里打开网页时浏览器留下的数据，通常是最占空间的一项。清理会退出这些网页的登录状态。",
              "清理后会退出所有内置网页的登录状态，相关网站需要重新登录。" & vbCrLf & "确定要清理吗？",
              T(Paths.Base & "YQL\WebView2")),
            C(CacheKind.NetApi, "联网数据",
              "版本列表、接口信息等联网结果。清理后下次用到时重新获取。", Nothing,
              T(PathCache & "Net")),
            C(CacheKind.HelpPage, "帮助页面",
              "打开过的帮助页内容。清理后再次打开会重新下载。", Nothing,
              T(PathCache & "Page")),
            C(CacheKind.CommandIds, "指令数据",
              "游戏指令的候选列表（物品、方块、实体等）。清理后下次打开指令查询时重新读取。", Nothing,
              T(PathCache & "CommandIds")),
            C(CacheKind.ResourceSearch, "资源搜索",
              "资源搜索的第一页结果。清理后重新搜索即可。", Nothing,
              T(PathCache & "ResourceSearch")),
            C(CacheKind.SkinAvatar, "皮肤与头像",
              "下载过的皮肤与账户头像。清理后会重新下载，网络不好时头像可能短时间内显示为默认头像。", Nothing,
              T(PathCache & "Skin"), T(PathCache & "Accounts"), T(PathCache & "Uuid")),
            C(CacheKind.LocalModInfo, "本地 Mod 信息",
              "识别本地 Mod 文件得到的信息。清理后重新进入 Mod 管理页时会重新识别一次。", Nothing,
              T(PathCache & "LocalMod.json"), T(PathCache & "ModHash.ini")),
            C(CacheKind.News, "新闻",
              "主页新闻的最后一版内容。清理后重新获取。", Nothing,
              T(PathCache & "NewsLatest.json")),
            C(CacheKind.UpdateNotes, "更新说明",
              "更新完成后弹窗用过的说明文件，清理没有副作用。", Nothing,
              T(PathCache & "Update")),
            C(CacheKind.TempFiles, "临时文件",
              "下载中转与临时解压的内容。开始新任务时会清理上次遗留的临时目录；手动清理时会保留最近半小时内改动过的文件。", Nothing,
              T(PathTemp, Nothing, 30)),
            C(CacheKind.GameLogs, "游戏日志",
              "当前文件夹里游戏的 logs 目录，每次启动都会重写。清理不影响游戏与存档。", Nothing,
              T(McFolderSelected & "logs")),
            C(CacheKind.CrashReports, "崩溃报告",
              "游戏崩溃后生成的报告，反馈问题时可能要用到。",
              "崩溃报告是排查问题的依据，清理后就没法回溯了。" & vbCrLf & "确定要清理吗？",
              T(McFolderSelected & "crash-reports")),
            C(CacheKind.LauncherLogs, "启动器日志",
              "每次启动写下的 Log1~Log5。反馈问题时要用到，平时可以清理。",
              "清理后以前的启动日志就找不回来了，反馈问题前请不要清理。" & vbCrLf & "确定要清理吗？",
              T(Paths.BaseThenName, "Log*.txt"))
        }
    End Function

#End Region

#Region "统计"

    ''' <summary>统计单类缓存的占用。</summary>
    Public Sub Measure(Cat As CacheCategory)
        Dim Bytes As Long = 0
        Dim Count As Integer = 0
        For Each Target In Cat.Targets
            For Each Info In CollectFiles(Target)
                Bytes += Info.Length
                Count += 1
            Next
        Next
        Cat.Bytes = Bytes
        Cat.Files = Count
    End Sub

    ''' <summary>统计全部缓存分类的占用。可以在后台线程调用。</summary>
    Public Sub MeasureAll(Categories As List(Of CacheCategory))
        If Categories Is Nothing Then Return
        For Each Cat In Categories
            Try
                Measure(Cat)
            Catch ex As Exception
                Cat.Bytes = 0
                Cat.Files = 0
                Logger.Warn(ex, $"统计缓存占用失败：{Cat.Name}")
            End Try
        Next
    End Sub

    Public Function TotalBytes(Categories As List(Of CacheCategory)) As Long
        Dim Total As Long = 0
        If Categories Is Nothing Then Return Total
        For Each Cat In Categories
            Total += Cat.Bytes
        Next
        Return Total
    End Function

    Public Function TotalFiles(Categories As List(Of CacheCategory)) As Integer
        Dim Total As Integer = 0
        If Categories Is Nothing Then Return Total
        For Each Cat In Categories
            Total += Cat.Files
        Next
        Return Total
    End Function

    ''' <summary>列出一个目标下应当清理的文件。</summary>
    Private Function CollectFiles(Target As CacheTarget) As List(Of IO.FileInfo)
        Dim Result As New List(Of IO.FileInfo)
        Try
            If Target Is Nothing OrElse String.IsNullOrWhiteSpace(Target.Path) Then Return Result
            '目标本身就是一个文件（LocalMod.json、NewsLatest.json 这类）
            If IO.File.Exists(Target.Path) Then
                Dim Single_ As New IO.FileInfo(Target.Path)
                If Target.SkipRecentMinutes = 0 OrElse (Date.Now - Single_.LastWriteTime).TotalMinutes >= Target.SkipRecentMinutes Then Result.Add(Single_)
                Return Result
            End If
            Dim Folder As String = Target.Path
            If Not DirectoryUtils.Exists(Folder) Then Return Result
            Dim Recursive As Boolean = Target.Pattern Is Nothing
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Folder, Recursive)
                Try
                    Dim Info As New IO.FileInfo(FilePath)
                    If Not Info.Exists Then Continue For
                    If Target.SkipRecentMinutes > 0 AndAlso (Date.Now - Info.LastWriteTime).TotalMinutes < Target.SkipRecentMinutes Then Continue For
                    If Not Recursive AndAlso Not (IO.Path.GetFileName(FilePath) Like Target.Pattern) Then Continue For
                    Result.Add(Info)
                Catch ex As Exception
                    '单个文件读不到属性就跳过，不影响其它文件
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, $"枚举缓存目录失败：{Target?.Path}")
        End Try
        Return Result
    End Function

#End Region

#Region "清理"

    ''' <summary>清理单类缓存，返回实际删掉的文件数。被占用的文件会跳过。</summary>
    Public Function Clear(Cat As CacheCategory) As Integer
        If Cat Is Nothing Then Return 0
        Dim Count As Integer = 0
        For Each Target In Cat.Targets
            For Each Info In CollectFiles(Target)
                Try
                    FileUtils.Delete(Info.FullName)
                    Count += 1
                Catch ex As Exception
                    '被占用（正在写入的日志、正在下载的临时文件等）就留着
                End Try
            Next
        Next
        '整个目录的目标顺手把空文件夹也收掉，免得列表里全是空壳
        For Each Target In Cat.Targets
            If Target IsNot Nothing AndAlso Target.Pattern Is Nothing Then RemoveEmptyFolders(Target.Path)
        Next
        '帮助页有两层内存缓存，磁盘清了内存里还留着旧内容，会看起来「没生效」
        If Cat.Kind = CacheKind.HelpPage Then PageOtherHelpDetail.ClearMemoryCache()
        Logger.Info($"已清理缓存（{Cat.Name}）：{Count} 个文件")
        Return Count
    End Function

    ''' <summary>清理全部缓存，返回实际删掉的文件数。</summary>
    Public Function ClearAll(Categories As List(Of CacheCategory)) As Integer
        Dim Count As Integer = 0
        If Categories Is Nothing Then Return Count
        For Each Cat In Categories
            Try
                Count += Clear(Cat)
            Catch ex As Exception
                Logger.Warn(ex, $"清理缓存失败：{Cat.Name}")
            End Try
        Next
        Return Count
    End Function

    ''' <summary>递归删掉空文件夹（不删根目录本身）。</summary>
    Private Sub RemoveEmptyFolders(Folder As String)
        Try
            If String.IsNullOrWhiteSpace(Folder) OrElse Not DirectoryUtils.Exists(Folder) Then Return
            For Each Sub_ As String In DirectoryUtils.EnumerateDirectories(Folder, True)
                Try
                    If Not IO.Directory.EnumerateFileSystemEntries(Sub_).Any() Then IO.Directory.Delete(Sub_)
                Catch ex As Exception
                End Try
            Next
            '父目录可能因此变空，由深到浅再来一轮
            Dim Folders As New List(Of String)
            For Each Sub_ As String In DirectoryUtils.EnumerateDirectories(Folder, True)
                Folders.Add(Sub_)
            Next
            Folders.Sort(Function(A, B) B.Length.CompareTo(A.Length))
            For Each Sub_ In Folders
                Try
                    If IO.Directory.Exists(Sub_) AndAlso Not IO.Directory.EnumerateFileSystemEntries(Sub_).Any() Then IO.Directory.Delete(Sub_)
                Catch ex As Exception
                End Try
            Next
        Catch ex As Exception
        End Try
    End Sub

#End Region

#Region "自动整理"

    ''' <summary>联网数据缓存的自动上限：超了按最久没用过的清掉，避免无限长大。</summary>
    Private Const NetCacheCapBytes As Long = 50L * 1024 * 1024
    Private NetCacheWriteTick As Integer

    ''' <summary>每写一次接口缓存调用一次：攒够一定次数后检查总量，超限就按最久未使用淘汰。</summary>
    Public Sub NoteNetCacheWrite()
        Try
            If Threading.Interlocked.Increment(NetCacheWriteTick) Mod 40 <> 0 Then Return
            Dim Folder As String = PathCache & "Net"
            If Not DirectoryUtils.Exists(Folder) Then Return
            Dim Files As New List(Of IO.FileInfo)
            Dim Total As Long = 0
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Folder, True)
                Try
                    Dim Info As New IO.FileInfo(FilePath)
                    If Not Info.Exists Then Continue For
                    Files.Add(Info)
                    Total += Info.Length
                Catch ex As Exception
                End Try
            Next
            If Total <= NetCacheCapBytes Then Return
            Dim Target As Long = CLng(NetCacheCapBytes * 0.8)
            For Each Info In Files.OrderBy(Function(F) F.LastWriteTimeUtc)
                If Total <= Target Then Exit For
                Try
                    Total -= Info.Length
                    FileUtils.Delete(Info.FullName)
                Catch ex As Exception
                End Try
            Next
            Logger.Trace($"联网数据缓存已超限，整理到 {ModArchive.FormatSize(Math.Max(Total, 0))}")
        Catch ex As Exception
            Logger.Warn(ex, "整理联网数据缓存失败")
        End Try
    End Sub

#End Region

End Module
