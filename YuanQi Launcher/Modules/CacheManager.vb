Imports System.IO

''' <summary>
''' 占用管理：统计整个启动器与当前游戏文件夹的磁盘占用，并把可清理的缓存归类、按需清理。
''' 推荐清理项只包含删掉后会自动重新生成、不影响正常使用的内容。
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
        GameVersions
        GameAssets
        GameLibraries
        GameOther
        LauncherRuntime
        LauncherExtension
        LauncherResources
        LauncherProgram
        LauncherOther
    End Enum

    ''' <summary>占用明细里的分组。</summary>
    Public Enum OccupancyGroup
        Game = 0
        Launcher = 1
        Cleanup = 2
    End Enum

    ''' <summary>一类缓存里的一个目标：整个目录（递归），或目录下匹配通配符的文件。</summary>
    Public Class CacheTarget
        Public Path As String
        ''' <summary>为空表示递归处理整个目录；否则只处理该目录下匹配此通配符的文件（VB Like 语法）。</summary>
        Public Pattern As String
        ''' <summary>跳过最近这么多分钟内改过的文件，避免删掉正在下载的临时文件。</summary>
        Public SkipRecentMinutes As Integer
    End Class

    ''' <summary>一类占用。</summary>
    Public Class CacheCategory
        Public Kind As CacheKind
        Public Group As OccupancyGroup
        Public Name As String
        Public Hint As String
        ''' <summary>清理前的确认正文；Nothing 表示不用确认，直接清理。</summary>
        Public Confirm As String
        ''' <summary>是否属于「清理推荐项」：清理后自动重新生成，不影响启动器正常使用。False 的条目使用红色清理按键。</summary>
        Public Recommended As Boolean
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

    Private Function Build(Kind As CacheKind, Group As OccupancyGroup, Name As String, Hint As String,
                           Confirm As String, Recommended As Boolean, ParamArray Targets As CacheTarget()) As CacheCategory
        Dim Cat As New CacheCategory With {.Kind = Kind, .Group = Group, .Name = Name, .Hint = Hint, .Confirm = Confirm, .Recommended = Recommended}
        If Targets IsNot Nothing Then Cat.Targets.AddRange(Targets)
        Return Cat
    End Function

    ''' <summary>拼接指定游戏文件夹下的子路径。</summary>
    Private Function McSub(GameFolder As String, RelativePath As String) As String
        If String.IsNullOrWhiteSpace(GameFolder) Then Return ""
        Return PathUtils.AddSlashSuffix(GameFolder) & RelativePath
    End Function

    ''' <summary>启动器目录内第一层中，像 Minecraft 文件夹的子目录（.minecraft，或带 versions 文件夹）。</summary>
    Private Function GetInternalGameFolders() As List(Of String)
        Dim Result As New List(Of String)
        Try
            If String.IsNullOrWhiteSpace(Paths.Base) OrElse Not DirectoryUtils.Exists(Paths.Base) Then Return Result
            For Each SubDir As String In DirectoryUtils.EnumerateDirectories(Paths.Base, False)
                Try
                    Dim Name As String = IO.Path.GetFileName(SubDir.TrimEnd("\"c))
                    If String.Equals(Name, ".minecraft", StringComparison.OrdinalIgnoreCase) OrElse
                       DirectoryUtils.Exists(IO.Path.Combine(SubDir, "versions")) Then
                        Result.Add(PathUtils.AddSlashSuffix(PathUtils.ForCompare(SubDir)))
                    End If
                Catch ex As Exception
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, "扫描启动器目录内的游戏文件夹失败")
        End Try
        Return Result
    End Function

    ''' <summary>纳入占用统计的游戏文件夹：当前选择的文件夹，以及启动器目录内的游戏文件夹（去重）。</summary>
    Public Function GetGameFolders() As List(Of String)
        Dim Result As New List(Of String)
        Dim AddFolder As Action(Of String) = Sub(Folder As String)
            Try
                If String.IsNullOrWhiteSpace(Folder) Then Return
                Dim Full As String = PathUtils.AddSlashSuffix(PathUtils.ForCompare(Folder))
                If Not DirectoryUtils.Exists(Full) Then Return
                For Each Existing As String In Result
                    If PathUtils.IsSame(Existing, Full) Then Return
                Next
                Result.Add(Full)
            Catch ex As Exception
            End Try
        End Sub
        AddFolder(McFolderSelected)
        For Each Folder As String In GetInternalGameFolders()
            AddFolder(Folder)
        Next
        Return Result
    End Function

    ''' <summary>为游戏分类生成各游戏文件夹对应的统计目标。</summary>
    Private Function GameSubTargets(GameFolders As List(Of String), SubName As String) As CacheTarget()
        Dim Result As New List(Of CacheTarget)
        If GameFolders IsNot Nothing Then
            For Each Folder As String In GameFolders
                Result.Add(T(Folder & SubName))
            Next
        End If
        Return Result.ToArray()
    End Function

    ''' <summary>全部占用分类（不含统计结果）。推荐清理项排在各分组里，非推荐项带红色清理按键和二次确认。</summary>
    Public Function GetCategories() As List(Of CacheCategory)
        Dim GameFolders As List(Of String) = GetGameFolders()
        Return New List(Of CacheCategory) From {
            Build(CacheKind.GameVersions, OccupancyGroup.Game, "游戏版本",
              "当前游戏文件夹里已安装的各个版本，包含版本隔离的存档、Mod 与配置。",
              "将删除所有已安装的游戏版本（versions 文件夹），版本隔离的存档、Mod 与配置也会一起消失，无法恢复。" & vbCrLf & "确定要清理吗？", False,
              GameSubTargets(GameFolders, "versions")),
            Build(CacheKind.GameAssets, OccupancyGroup.Game, "游戏资源文件",
              "游戏音效、语言等资源文件。",
              "将删除游戏资源文件（assets 文件夹），已安装版本会缺失音效、语言等内容，需要重新下载才能恢复。" & vbCrLf & "确定要清理吗？", False,
              GameSubTargets(GameFolders, "assets")),
            Build(CacheKind.GameLibraries, OccupancyGroup.Game, "游戏运行库",
              "游戏与加载器运行所需的库文件。",
              "将删除游戏运行库（libraries 文件夹），已安装版本将无法启动，需要重新下载才能恢复。" & vbCrLf & "确定要清理吗？", False,
              GameSubTargets(GameFolders, "libraries")),
            Build(CacheKind.GameOther, OccupancyGroup.Game, "其他游戏文件",
              "存档、Mod、资源包、配置等未归入上面几类的游戏文件。",
              "将删除当前游戏文件夹里未归类的其他游戏文件，其中可能包含存档、Mod、资源包与配置，删除后无法恢复。" & vbCrLf & "确定要清理吗？", False),
            Build(CacheKind.WebData, OccupancyGroup.Launcher, "内置网页数据",
              "在启动器里打开网页时浏览器留下的数据，通常很占空间。",
              "清理后会退出所有内置网页的登录状态，相关网站需要重新登录。" & vbCrLf & "确定要清理吗？", False,
              T(Paths.Base & "YQL\WebView2")),
            Build(CacheKind.LauncherRuntime, OccupancyGroup.Launcher, "Java 运行环境",
              "启动器自动下载的 Java 运行环境，用于启动需要该环境的游戏版本。",
              "将删除启动器下载的 Java 运行环境，需要该环境的游戏版本将无法启动，之后再启动时会重新下载。" & vbCrLf & "确定要清理吗？", False,
              T(Paths.Base & "YQL\Runtime")),
            Build(CacheKind.LauncherExtension, OccupancyGroup.Launcher, "浏览器扩展",
              "内置网页翻译扩展解压出的文件，下次打开内置网页时会重新解压。",
              "将删除解压出的浏览器翻译扩展文件，下次打开内置网页时会重新解压恢复。" & vbCrLf & "确定要清理吗？", False,
              T(Paths.Base & "YQL\Extensions")),
            Build(CacheKind.LauncherResources, OccupancyGroup.Launcher, "启动器资源",
              "界面图片、视频、联机组件等随启动器附带的资源。",
              "将删除启动器附带的界面素材与组件资源，部分界面或功能会显示异常，需要重新安装启动器才能恢复。" & vbCrLf & "确定要清理吗？", False,
              T(Paths.Base & "Resources"), T(Paths.Base & "Videos"), T(Paths.BaseThenName & "Videos"), T(Paths.Base & "Terracotta")),
            Build(CacheKind.LauncherProgram, OccupancyGroup.Launcher, "启动器程序",
              "启动器程序本身及其运行所需的组件。",
              "将删除启动器程序文件，删除后启动器可能无法再次启动，需要重新安装才能恢复。" & vbCrLf & "确定要清理吗？", False),
            Build(CacheKind.LauncherOther, OccupancyGroup.Launcher, "其他启动器数据",
              "启动器设置、账号数据与其它未归类的启动器文件。",
              "将删除启动器设置、账号数据与其他未归类的启动器文件，设置与登录状态可能丢失。" & vbCrLf & "确定要清理吗？", False),
            Build(CacheKind.SeedMap, OccupancyGroup.Cleanup, "地图瓦片",
              "查看过的种子地图区域。清理后再次查看会重新计算，存档不受影响。", Nothing, True,
              T(SeedMapCache.RootDir())),
            Build(CacheKind.NetApi, OccupancyGroup.Cleanup, "联网数据",
              "版本列表、接口信息等联网结果。清理后下次用到时重新获取。", Nothing, True,
              T(PathCache & "Net")),
            Build(CacheKind.HelpPage, OccupancyGroup.Cleanup, "帮助页面",
              "打开过的帮助页内容。清理后再次打开会重新下载。", Nothing, True,
              T(PathCache & "Page")),
            Build(CacheKind.CommandIds, OccupancyGroup.Cleanup, "指令数据",
              "游戏指令的候选列表（物品、方块、实体等）。清理后下次打开指令查询时重新读取。", Nothing, True,
              T(PathCache & "CommandIds")),
            Build(CacheKind.ResourceSearch, OccupancyGroup.Cleanup, "资源搜索",
              "资源搜索的第一页结果。清理后重新搜索即可。", Nothing, True,
              T(PathCache & "ResourceSearch")),
            Build(CacheKind.SkinAvatar, OccupancyGroup.Cleanup, "皮肤与头像",
              "下载过的皮肤与账户头像。清理后会重新下载，网络不好时头像可能短时间内显示为默认头像。", Nothing, True,
              T(PathCache & "Skin"), T(PathCache & "Accounts"), T(PathCache & "Uuid")),
            Build(CacheKind.LocalModInfo, OccupancyGroup.Cleanup, "本地 Mod 信息",
              "识别本地 Mod 文件得到的信息。清理后重新进入 Mod 管理页时会重新识别一次。", Nothing, True,
              T(PathCache & "LocalMod.json"), T(PathCache & "ModHash.ini")),
            Build(CacheKind.News, OccupancyGroup.Cleanup, "新闻",
              "主页新闻的最后一版内容。清理后重新获取。", Nothing, True,
              T(PathCache & "NewsLatest.json")),
            Build(CacheKind.UpdateNotes, OccupancyGroup.Cleanup, "更新说明",
              "更新完成后弹窗用过的说明文件，清理没有副作用。", Nothing, True,
              T(PathCache & "Update")),
            Build(CacheKind.TempFiles, OccupancyGroup.Cleanup, "临时文件",
              "下载中转与临时解压的内容。手动清理时会保留最近半小时内改动过的文件。", Nothing, True,
              T(PathTemp, Nothing, 30)),
            Build(CacheKind.GameLogs, OccupancyGroup.Cleanup, "游戏日志",
              "当前文件夹里游戏的 logs 目录，每次启动都会重写。清理不影响游戏与存档。", Nothing, True,
              GameSubTargets(GameFolders, "logs")),
            Build(CacheKind.CrashReports, OccupancyGroup.Cleanup, "崩溃报告",
              "游戏崩溃后生成的报告。",
              "崩溃报告是排查问题的依据，清理后就没法回溯了。" & vbCrLf & "确定要清理吗？", False,
              GameSubTargets(GameFolders, "crash-reports")),
            Build(CacheKind.LauncherLogs, OccupancyGroup.Cleanup, "启动器日志",
              "每次启动写下的 Log1~Log5。",
              "清理后以前的启动日志就找不回来了，反馈问题前请不要清理。" & vbCrLf & "确定要清理吗？", False,
              T(Paths.BaseThenName, "Log*.txt"))
        }
    End Function

#End Region

#Region "统计"

    ''' <summary>统计单类占用的占用。</summary>
    Public Sub Measure(Cat As CacheCategory)
        Dim Bytes As Long = 0
        Dim Count As Integer = 0
        For Each Target In Cat.Targets
            For Each Info In CollectFiles(Target, True)
                Bytes += Info.Length
                Count += 1
            Next
        Next
        Cat.Bytes = Bytes
        Cat.Files = Count
    End Sub

    Private Sub AddFileSize(FilePath As String, ByRef Bytes As Long, ByRef Files As Integer)
        Try
            Dim Info As New IO.FileInfo(FilePath)
            If Info.Exists Then
                Bytes += Info.Length
                Files += 1
            End If
        Catch ex As Exception
            '单个文件读不到属性就跳过
        End Try
    End Sub

    Private Function TryFileInfo(FilePath As String) As IO.FileInfo
        Try
            Dim Info As New IO.FileInfo(FilePath)
            If Info.Exists Then Return Info
        Catch ex As Exception
            '单个文件读不到属性就跳过
        End Try
        Return Nothing
    End Function

    Private Function IsPathUnderOrSame(Path As String, Root As String) As Boolean
        If String.IsNullOrWhiteSpace(Path) OrElse String.IsNullOrWhiteSpace(Root) Then Return False
        Return PathUtils.IsSame(Path, Root) OrElse PathUtils.IsParentOf(Root, Path)
    End Function

    Private Function IsAnyPathUnderOrSame(Path As String, Roots As IEnumerable(Of String)) As Boolean
        If Roots Is Nothing Then Return False
        For Each Root As String In Roots
            If IsPathUnderOrSame(Path, Root) Then Return True
        Next
        Return False
    End Function

    Private Function GameOtherExcludedSubfolders(GameFolder As String) As String()
        Return {McSub(GameFolder, "versions"), McSub(GameFolder, "libraries"), McSub(GameFolder, "assets"), McSub(GameFolder, "logs"), McSub(GameFolder, "crash-reports")}
    End Function

    ''' <summary>收集一个文件夹下除指定直接子文件夹以外的全部文件（含根目录第一层文件）。</summary>
    Private Function CollectFolderExcludingSubfolders(Root As String, ExcludedSubfolders As String()) As List(Of IO.FileInfo)
        Dim Result As New List(Of IO.FileInfo)
        If String.IsNullOrWhiteSpace(Root) OrElse Not DirectoryUtils.Exists(Root) Then Return Result
        Try
            For Each SubDir As String In DirectoryUtils.EnumerateDirectories(Root, False)
                Dim Skip As Boolean = False
                If ExcludedSubfolders IsNot Nothing Then
                    For Each Ex As String In ExcludedSubfolders
                        If Not String.IsNullOrWhiteSpace(Ex) AndAlso PathUtils.IsSame(SubDir, Ex) Then
                            Skip = True
                            Exit For
                        End If
                    Next
                End If
                If Skip Then Continue For
                For Each FilePath As String In DirectoryUtils.EnumerateFiles(SubDir, True)
                    Dim Info As IO.FileInfo = TryFileInfo(FilePath)
                    If Info IsNot Nothing Then Result.Add(Info)
                Next
            Next
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Root, False)
                Dim Info As IO.FileInfo = TryFileInfo(FilePath)
                If Info IsNot Nothing Then Result.Add(Info)
            Next
        Catch ex As Exception
            Logger.Warn(ex, $"统计目录占用失败：{Root}")
        End Try
        Return Result
    End Function

    Private Function CollectTopLevelFiles(Root As String) As List(Of IO.FileInfo)
        Dim Result As New List(Of IO.FileInfo)
        If String.IsNullOrWhiteSpace(Root) OrElse Not DirectoryUtils.Exists(Root) Then Return Result
        Try
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Root, False)
                Dim Info As IO.FileInfo = TryFileInfo(FilePath)
                If Info IsNot Nothing Then Result.Add(Info)
            Next
        Catch ex As Exception
            Logger.Warn(ex, $"枚举目录文件失败：{Root}")
        End Try
        Return Result
    End Function

    ''' <summary>把文件列表汇总到分类的统计结果里。</summary>
    Private Sub ApplyFilesToCategory(Cat As CacheCategory, Files As List(Of IO.FileInfo))
        Dim Bytes As Long = 0
        For Each Info In Files
            Bytes += Info.Length
        Next
        Cat.Bytes = Bytes
        Cat.Files = Files.Count
    End Sub

    ''' <summary>其他游戏文件：所有纳入统计的游戏文件夹里，除版本、运行库、资源、日志、崩溃报告以外的文件。</summary>
    Private Sub MeasureGameOther(Cat As CacheCategory, GameFolders As List(Of String))
        Dim AllFiles As New List(Of IO.FileInfo)
        If GameFolders IsNot Nothing Then
            For Each Folder As String In GameFolders
                AllFiles.AddRange(CollectFolderExcludingSubfolders(Folder, GameOtherExcludedSubfolders(Folder)))
            Next
        End If
        ApplyFilesToCategory(Cat, AllFiles)
    End Sub

    Private Function IsLauncherLogName(FileName As String) As Boolean
        Return FileName Like "Log*.txt"
    End Function

    ''' <summary>启动器程序：程序目录第一层的文件。</summary>
    Private Sub MeasureLauncherProgram(Cat As CacheCategory)
        ApplyFilesToCategory(Cat, CollectTopLevelFiles(Paths.Base))
    End Sub

    ''' <summary>统计程序目录内、但不在任何游戏文件夹里的全部文件（含程序自己与 YQL）。</summary>
    Private Sub MeasureBaseExcludingMc(GameFolders As List(Of String), ByRef Bytes As Long, ByRef Files As Integer)
        Bytes = 0
        Files = 0
        Dim InternalFolders As New List(Of String)
        If GameFolders IsNot Nothing Then
            For Each Folder As String In GameFolders
                If PathUtils.IsParentOf(Paths.Base, Folder) AndAlso Not PathUtils.IsSame(Paths.Base, Folder) Then InternalFolders.Add(Folder)
            Next
        End If
        Try
            If String.IsNullOrWhiteSpace(Paths.Base) OrElse Not DirectoryUtils.Exists(Paths.Base) Then Return
            For Each SubDir As String In DirectoryUtils.EnumerateDirectories(Paths.Base, False)
                Try
                    '启动器目录里的游戏文件夹整个跳过，它由游戏相关的几类单独统计
                    If IsAnyPathUnderOrSame(SubDir, InternalFolders) Then Continue For
                    For Each FilePath As String In DirectoryUtils.EnumerateFiles(SubDir, True)
                        If IsAnyPathUnderOrSame(FilePath, InternalFolders) Then Continue For
                        AddFileSize(FilePath, Bytes, Files)
                    Next
                Catch ex As Exception
                    Logger.Warn(ex, $"统计启动器目录占用失败：{SubDir}")
                End Try
            Next
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Paths.Base, False)
                AddFileSize(FilePath, Bytes, Files)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "统计启动器目录占用失败")
        End Try
    End Sub

    ''' <summary>其他启动器数据：程序目录里除游戏文件夹、根目录文件、已单独分类的启动器内容以外剩下的文件。</summary>
    Private Function CollectLauncherOtherFiles() As List(Of IO.FileInfo)
        Dim Result As New List(Of IO.FileInfo)
        If String.IsNullOrWhiteSpace(Paths.Base) OrElse Not DirectoryUtils.Exists(Paths.Base) Then Return Result
        Try
            Dim McFolder As String = If(McFolderSelected, "").Trim()
            Dim ExcludedRoots As New List(Of String) From {
                McFolder,
                Paths.Base & "YQL\WebView2",
                Paths.Base & "YQL\Runtime",
                Paths.Base & "YQL\Extensions",
                Paths.BaseThenName & "Videos",
                Paths.Base & "Resources",
                Paths.Base & "Videos",
                Paths.Base & "Terracotta",
                PathTemp,
                SeedMapCache.RootDir(),
                PathCache & "Net",
                PathCache & "Page",
                PathCache & "CommandIds",
                PathCache & "ResourceSearch",
                PathCache & "Skin",
                PathCache & "Accounts",
                PathCache & "Uuid",
                PathCache & "Update"
            }
            Dim ExcludedFiles As New List(Of String) From {
                PathCache & "LocalMod.json",
                PathCache & "ModHash.ini",
                PathCache & "NewsLatest.json"
            }
            '启动器目录里的每个游戏文件夹都不能被当成「其他启动器数据」清掉
            For Each Folder As String In GetInternalGameFolders()
                ExcludedRoots.Add(Folder)
            Next
            Dim LogFolder As String = Paths.BaseThenName
            For Each SubDir As String In DirectoryUtils.EnumerateDirectories(Paths.Base, False)
                If IsAnyPathUnderOrSame(SubDir, ExcludedRoots) Then Continue For
                For Each FilePath As String In DirectoryUtils.EnumerateFiles(SubDir, True)
                    If IsAnyPathUnderOrSame(FilePath, ExcludedRoots) Then Continue For
                    Dim IsExcludedFile As Boolean = False
                    For Each ExFile As String In ExcludedFiles
                        If Not String.IsNullOrWhiteSpace(ExFile) AndAlso PathUtils.IsSame(FilePath, ExFile) Then
                            IsExcludedFile = True
                            Exit For
                        End If
                    Next
                    If IsExcludedFile Then Continue For
                    If PathUtils.IsSame(IO.Path.GetDirectoryName(FilePath), LogFolder) AndAlso IsLauncherLogName(IO.Path.GetFileName(FilePath)) Then Continue For
                    Dim Info As IO.FileInfo = TryFileInfo(FilePath)
                    If Info IsNot Nothing Then Result.Add(Info)
                Next
            Next
        Catch ex As Exception
            Logger.Warn(ex, "枚举其他启动器数据失败")
        End Try
        Return Result
    End Function

    ''' <summary>其他启动器数据：程序目录里扣除游戏文件夹与已经单独统计的启动器分类后剩下的部分。</summary>
    Private Sub MeasureLauncherOther(Categories As List(Of CacheCategory))
        If Categories Is Nothing Then Return
        Dim Other As CacheCategory = Nothing
        For Each Cat In Categories
            If Cat.Kind = CacheKind.LauncherOther Then
                Other = Cat
                Exit For
            End If
        Next
        If Other Is Nothing Then Return
        Dim Bytes As Long = 0
        Dim Count As Integer = 0
        MeasureBaseExcludingMc(GetGameFolders(), Bytes, Count)
        For Each Cat In Categories
            Select Case Cat.Kind
                Case CacheKind.LauncherOther, CacheKind.GameVersions, CacheKind.GameAssets, CacheKind.GameLibraries,
                     CacheKind.GameOther, CacheKind.GameLogs, CacheKind.CrashReports
                    Continue For
            End Select
            Bytes -= Cat.Bytes
            Count -= Cat.Files
        Next
        Other.Bytes = Math.Max(0, Bytes)
        Other.Files = Math.Max(0, Count)
    End Sub

    ''' <summary>统计全部占用分类。可以在后台线程调用。</summary>
    Public Sub MeasureAll(Categories As List(Of CacheCategory))
        If Categories Is Nothing Then Return
        Dim GameFolders As List(Of String) = GetGameFolders()
        For Each Cat In Categories
            Try
                Select Case Cat.Kind
                    Case CacheKind.GameOther
                        MeasureGameOther(Cat, GameFolders)
                    Case CacheKind.LauncherProgram
                        MeasureLauncherProgram(Cat)
                    Case CacheKind.LauncherOther
                        Cat.Bytes = 0
                        Cat.Files = 0
                    Case Else
                        Measure(Cat)
                End Select
            Catch ex As Exception
                Cat.Bytes = 0
                Cat.Files = 0
                Logger.Warn(ex, $"统计占用失败：{Cat.Name}")
            End Try
        Next
        Try
            MeasureLauncherOther(Categories)
        Catch ex As Exception
            Logger.Warn(ex, "统计其他启动器文件占用失败")
        End Try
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

    ''' <summary>列出一个目标下的文件。IgnoreSkipRecent 为 True 时用于统计，连最近临时文件也一起计入占用。</summary>
    Private Function CollectFiles(Target As CacheTarget, Optional IgnoreSkipRecent As Boolean = False) As List(Of IO.FileInfo)
        Dim Result As New List(Of IO.FileInfo)
        Try
            If Target Is Nothing OrElse String.IsNullOrWhiteSpace(Target.Path) Then Return Result
            '目标本身就是一个文件（LocalMod.json、NewsLatest.json 这类）
            If IO.File.Exists(Target.Path) Then
                Dim Single_ As New IO.FileInfo(Target.Path)
                If IgnoreSkipRecent OrElse Target.SkipRecentMinutes = 0 OrElse (Date.Now - Single_.LastWriteTime).TotalMinutes >= Target.SkipRecentMinutes Then Result.Add(Single_)
                Return Result
            End If
            Dim Folder As String = Target.Path
            If Not DirectoryUtils.Exists(Folder) Then Return Result
            Dim Recursive As Boolean = Target.Pattern Is Nothing
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Folder, Recursive)
                Try
                    Dim Info As New IO.FileInfo(FilePath)
                    If Not Info.Exists Then Continue For
                    If Not IgnoreSkipRecent AndAlso Target.SkipRecentMinutes > 0 AndAlso (Date.Now - Info.LastWriteTime).TotalMinutes < Target.SkipRecentMinutes Then Continue For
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

    ''' <summary>清理单类内容，返回实际删掉的文件数。被占用的文件会跳过。</summary>
    Public Function Clear(Cat As CacheCategory) As Integer
        If Cat Is Nothing Then Return 0
        Dim FilesToDelete As List(Of IO.FileInfo)
        Dim IsSpecial As Boolean = True
        Select Case Cat.Kind
            Case CacheKind.GameOther
                Dim AllFiles As New List(Of IO.FileInfo)
                For Each Folder As String In GetGameFolders()
                    AllFiles.AddRange(CollectFolderExcludingSubfolders(Folder, GameOtherExcludedSubfolders(Folder)))
                Next
                FilesToDelete = AllFiles
            Case CacheKind.LauncherProgram
                FilesToDelete = CollectTopLevelFiles(Paths.Base)
            Case CacheKind.LauncherOther
                FilesToDelete = CollectLauncherOtherFiles()
            Case Else
                IsSpecial = False
                FilesToDelete = New List(Of IO.FileInfo)
                For Each Target In Cat.Targets
                    FilesToDelete.AddRange(CollectFiles(Target))
                Next
        End Select
        Dim Count As Integer = 0
        For Each Info In FilesToDelete
            Try
                FileUtils.Delete(Info.FullName)
                Count += 1
            Catch ex As Exception
                '被占用（正在写入的日志、正在下载的临时文件等）就留着
            End Try
        Next
        If Not IsSpecial Then
            '整个目录的目标顺手把空文件夹也收掉，免得列表里全是空壳
            For Each Target In Cat.Targets
                If Target IsNot Nothing AndAlso Target.Pattern Is Nothing Then RemoveEmptyFolders(Target.Path)
            Next
        End If
        '帮助页有两层内存缓存，磁盘清了内存里还留着旧内容，会看起来「没生效」
        If Cat.Kind = CacheKind.HelpPage Then PageOtherHelpDetail.ClearMemoryCache()
        Logger.Info($"已清理占用（{Cat.Name}）：{Count} 个文件")
        Return Count
    End Function

    ''' <summary>清理全部内容，返回实际删掉的文件数。</summary>
    Public Function ClearAll(Categories As List(Of CacheCategory)) As Integer
        Dim Count As Integer = 0
        If Categories Is Nothing Then Return Count
        For Each Cat In Categories
            Try
                Count += Clear(Cat)
            Catch ex As Exception
                Logger.Warn(ex, $"清理占用失败：{Cat.Name}")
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
