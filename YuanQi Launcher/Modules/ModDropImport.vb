Imports System.IO.Compression
Imports System.IO.Compression.FileSystem

''' <summary>
''' 主页拖入导入：判断拖进来的文件夹/压缩包是什么，然后放进当前版本的对应目录。
''' <para/>识别只做「猜一个默认值」，最终以用户在弹窗里选的为准。
''' </summary>
Public Module ModDropImport

    ''' <summary>拖进来的东西属于哪一类。</summary>
    Public Enum DropKind
        Unknown = 0
        Map = 1
        ResourcePack = 2
        ShaderPack = 3
        ModFile = 4
        Modpack = 5
    End Enum

    ''' <summary>选项在弹窗里的显示顺序，索引与返回的选项号对应。</summary>
    Public ReadOnly DropChoices As String() = {"存档（地图）", "资源包", "光影包", "模组"}

    Public Function KindName(Kind As DropKind) As String
        Select Case Kind
            Case DropKind.Map : Return "存档"
            Case DropKind.ResourcePack : Return "资源包"
            Case DropKind.ShaderPack : Return "光影包"
            Case DropKind.ModFile : Return "模组"
            Case DropKind.Modpack : Return "整合包"
            Case Else : Return "未知内容"
        End Select
    End Function

#Region "识别"

    ''' <summary>猜这条路径是什么。识别不出来返回 Unknown，交给用户选。</summary>
    Public Function DetectKind(Path As String) As DropKind
        Try
            If String.IsNullOrWhiteSpace(Path) Then Return DropKind.Unknown
            If DirectoryUtils.Exists(Path) Then Return DetectFolder(Path)
            If Not FileUtils.Exists(Path) Then Return DropKind.Unknown

            Dim Ext As String = IO.Path.GetExtension(Path).ToLowerInvariant()
            If Ext = ".jar" Then Return DropKind.ModFile
            If Ext = ".mrpack" Then Return DropKind.Modpack
            If Ext <> ".zip" AndAlso Ext <> ".mcworld" Then Return DropKind.Unknown

            Using Zip As ZipArchive = ZipFile.OpenRead(Path)
                Dim Names As New List(Of String)
                For Each Entry As ZipArchiveEntry In Zip.Entries
                    Names.Add(Entry.FullName.Replace("/"c, "\"c))
                Next
                Return DetectFromNames(Names)
            End Using
        Catch ex As Exception
            Logger.Warn(ex, $"识别拖入内容失败：{Path}")
            Return DropKind.Unknown
        End Try
    End Function

    ''' <summary>
    ''' 判断拖入的路径是不是整合包：.mrpack、带整合包清单的 .zip/.文件夹，.rar 交给安装器给出格式提示。
    ''' 只检查根目录或一层目录里的清单文件，和 ModpackInstall 的识别范围保持一致。
    ''' </summary>
    Public Function IsModpackFile(Path As String) As Boolean
        Try
            If String.IsNullOrWhiteSpace(Path) Then Return False
            If DirectoryUtils.Exists(Path) Then
                Return FileUtils.Exists(IO.Path.Combine(Path, "manifest.json")) OrElse
                       FileUtils.Exists(IO.Path.Combine(Path, "modrinth.index.json"))
            End If
            If Not FileUtils.Exists(Path) Then Return False
            Dim Ext As String = IO.Path.GetExtension(Path).ToLowerInvariant()
            If Ext = ".mrpack" OrElse Ext = ".rar" Then Return True
            If Ext <> ".zip" Then Return False
            Using Zip As ZipArchive = ZipFile.OpenRead(Path)
                For Each Entry As ZipArchiveEntry In Zip.Entries
                    Dim Full As String = Entry.FullName.Replace("\"c, "/"c)
                    Dim Parts As String() = Full.Split("/"c)
                    Dim Leaf As String = If(Parts.Length = 1, Parts(0), If(Parts.Length = 2, Parts(1), ""))
                    If Leaf = "" Then Continue For
                    Select Case Leaf.ToLowerInvariant()
                        Case "mcbbs.packmeta", "mmc-pack.json", "modrinth.index.json", "manifest.json", "modpack.json", "modpack.zip", "modpack.mrpack"
                            Return True
                    End Select
                Next
            End Using
        Catch ex As Exception
            Logger.Warn(ex, $"判断整合包文件失败：{Path}")
        End Try
        Return False
    End Function

    Private Function DetectFolder(Path As String) As DropKind
        Try
            If FileUtils.Exists(IO.Path.Combine(Path, "level.dat")) Then Return DropKind.Map
            '整合包清单也认一下，虽然主页不直接装，但至少能提示用户去下载页
            If FileUtils.Exists(IO.Path.Combine(Path, "manifest.json")) OrElse
               FileUtils.Exists(IO.Path.Combine(Path, "modrinth.index.json")) Then Return DropKind.Modpack

            Dim HasMcMeta As Boolean = FileUtils.Exists(IO.Path.Combine(Path, "pack.mcmeta"))
            Dim HasShaders As Boolean = DirectoryUtils.Exists(IO.Path.Combine(Path, "shaders"))
            Dim HasAssets As Boolean = DirectoryUtils.Exists(IO.Path.Combine(Path, "assets"))
            If HasMcMeta Then
                '两者都有的（少见）按资源包算：光影一般不会带 assets
                If HasShaders AndAlso Not HasAssets Then Return DropKind.ShaderPack
                Return DropKind.ResourcePack
            End If
            If HasShaders Then Return DropKind.ShaderPack

            '整个 mods 文件夹：要求「除了 jar 没有别的东西」，而且子目录里也没装着存档或资源包，
            '否则多半是个混合内容的文件夹，该交给上层拆开逐个识别
            Dim Files As List(Of String) = DirectoryUtils.EnumerateFiles(Path, False).ToList()
            If Files.Count > 0 AndAlso Files.All(Function(F) IO.Path.GetExtension(F).ToLowerInvariant() = ".jar") Then
                If Not HasNestedContent(Path) Then Return DropKind.ModFile
            End If
            Return DropKind.Unknown
        Catch ex As Exception
            Logger.Warn(ex, $"识别文件夹失败：{Path}")
            Return DropKind.Unknown
        End Try
    End Function

    Private Function DetectFromNames(Names As List(Of String)) As DropKind
        If Names Is Nothing OrElse Names.Count = 0 Then Return DropKind.Unknown
        '整合包清单在最外层
        If Names.Any(Function(N) N = "manifest.json" OrElse N = "modrinth.index.json") Then Return DropKind.Modpack
        '任意层级有 level.dat 就是存档
        If Names.Any(Function(N) String.Equals(N, "level.dat", StringComparison.OrdinalIgnoreCase) OrElse
                                N.EndsWith("\level.dat", StringComparison.OrdinalIgnoreCase)) Then Return DropKind.Map

        Dim HasMcMeta As Boolean = Names.Any(Function(N) String.Equals(N, "pack.mcmeta", StringComparison.OrdinalIgnoreCase) OrElse
                                                         N.EndsWith("\pack.mcmeta", StringComparison.OrdinalIgnoreCase))
        Dim HasShaders As Boolean = Names.Any(Function(N) N.StartsWith("shaders\", StringComparison.OrdinalIgnoreCase))
        Dim HasAssets As Boolean = Names.Any(Function(N) N.StartsWith("assets\", StringComparison.OrdinalIgnoreCase))
        If HasMcMeta Then
            If HasShaders AndAlso Not HasAssets Then Return DropKind.ShaderPack
            Return DropKind.ResourcePack
        End If
        If HasShaders Then Return DropKind.ShaderPack
        '有些光影包不带 pack.mcmeta，靠 shaders 目录里这几个文件认
        If Names.Any(Function(N) N.EndsWith("\shaders.properties", StringComparison.OrdinalIgnoreCase)) Then Return DropKind.ShaderPack
        Return DropKind.Unknown
    End Function

#End Region

#Region "收集候选"

    ''' <summary>一个待导入项：拖进来的路径 + 认出来的类型。</summary>
    Public Class DropCandidate
        Public Path As String
        Public Kind As DropKind
    End Class

    ''' <summary>一次导入的结果，用于给用户看汇总与撤销。</summary>
    Public Class DropOutcome
        Public SourcePath As String
        Public TargetPath As String
        Public Kind As DropKind
        Public Ok As Boolean = False
        Public ErrorMessage As String = ""
    End Class

    ''' <summary>一次拖入最多处理这么多项，防止拖进一个巨型目录时卡死。</summary>
    Private Const MaxCandidates As Integer = 200
    ''' <summary>给界面提示用（数量上限的文字形式）。</summary>
    Public Const MaxCandidatesText As String = "200"
    ''' <summary>往下拆混合文件夹最多拆这么深。</summary>
    Private Const MaxScanDepth As Integer = 3

    ''' <summary>
    ''' 把拖进来的路径展开成一串待导入项：
    ''' 本身认得出来就整体算一项；认不出来又是个文件夹，就往下拆（存档、资源包各归各的）。
    ''' </summary>
    ''' <param name="Truncated">展开出的项数超过上限、被截断时为 True。</param>
    Public Function CollectCandidates(Paths As IEnumerable(Of String), Optional ByRef Truncated As Boolean = False) As List(Of DropCandidate)
        Truncated = False
        Dim Result As New List(Of DropCandidate)
        Dim Seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each Path As String In Paths
            If Result.Count >= MaxCandidates Then
                Truncated = True
                Exit For
            End If
            CollectOne(Path, 0, Result, Seen)
        Next
        If Result.Count >= MaxCandidates Then Truncated = True
        Return Result
    End Function

    Private Sub CollectOne(Path As String, Depth As Integer, Result As List(Of DropCandidate), Seen As HashSet(Of String))
        Try
            If Result.Count >= MaxCandidates Then Return
            If String.IsNullOrWhiteSpace(Path) Then Return
            Dim Key As String = PathUtils.RemoveSlashSuffix(Path)
            If Not Seen.Add(Key) Then Return

            Dim Kind As DropKind = DetectKind(Path)
            If Kind <> DropKind.Unknown Then
                Result.Add(New DropCandidate With {.Path = Path, .Kind = Kind})
                Return
            End If

            '认不出来又不是文件夹：留给用户自己选
            If Not DirectoryUtils.Exists(Path) Then
                Result.Add(New DropCandidate With {.Path = Path, .Kind = DropKind.Unknown})
                Return
            End If

            '认不出来的文件夹：多半是把几种东西放在了一起，往下拆
            If Depth >= MaxScanDepth Then Return
            For Each Child As String In EnumerateChildren(Path)
                CollectOne(Child, Depth + 1, Result, Seen)
                If Result.Count >= MaxCandidates Then Return
            Next
        Catch ex As Exception
            Logger.Warn(ex, $"展开拖入项失败：{Path}")
        End Try
    End Sub

    ''' <summary>列出值得看一眼的子项：子文件夹 + 常见资源的压缩包；跳过隐藏目录与 Mac 垃圾。</summary>
    Private Iterator Function EnumerateChildren(Folder As String) As IEnumerable(Of String)
        Dim Dirs As String() = {}
        Try
            Dirs = IO.Directory.GetDirectories(Folder)
        Catch ex As Exception
        End Try
        For Each Dir As String In Dirs
            Dim Name As String = IO.Path.GetFileName(Dir)
            If Name.StartsWith(".", StringComparison.Ordinal) Then Continue For
            If Name.StartsWith("__MACOSX", StringComparison.OrdinalIgnoreCase) Then Continue For
            Yield Dir
        Next

        Dim Files As String() = {}
        Try
            Files = IO.Directory.GetFiles(Folder)
        Catch ex As Exception
        End Try
        For Each File As String In Files
            Select Case IO.Path.GetExtension(File).ToLowerInvariant()
                Case ".zip", ".jar", ".mcworld", ".mrpack"
                    Yield File
            End Select
        Next
    End Function

#End Region

#Region "导入"

    ''' <summary>
    ''' 把拖进来的东西放进 <paramref name="Instance"/> 的对应目录，返回落地路径。
    ''' 失败时抛异常，由调用方提示。
    ''' </summary>
    ''' <param name="OnProgress">细分进度回调（0–1）；解压这类慢操作会上报，传 Nothing 表示不关心。</param>
    Public Function Import(Path As String, Kind As DropKind, Instance As McInstance, Optional OnProgress As Action(Of Double) = Nothing) As String
        If Instance Is Nothing Then Throw New Exception("还没有选择版本")
        Select Case Kind
            Case DropKind.Map : Return ImportMap(Path, Instance.PathIndie, OnProgress)
            Case DropKind.ResourcePack : Return ImportPack(Path, Instance.PathIndie & "resourcepacks\", "pack.mcmeta", OnProgress)
            Case DropKind.ShaderPack : Return ImportPack(Path, Instance.PathIndie & "shaderpacks\", "shaders", OnProgress)
            Case DropKind.ModFile : Return ImportMod(Path, Instance.PathIndie)
            Case DropKind.Modpack : Throw New Exception("整合包请到「下载」页安装，那里会处理依赖与版本配置")
            Case Else : Throw New Exception("没有指定要导入的类型")
        End Select
    End Function

    ''' <summary>把解压进度接到界面回调上；没给回调就直接传 Nothing。</summary>
    Private Function MakeProgress(OnProgress As Action(Of Double)) As ProgressProvider
        If OnProgress Is Nothing Then Return Nothing
        Dim Provider As New ProgressProvider
        AddHandler Provider.ProgressChanged,
            Sub(State As (Actual As Double, Skiped As Double))
                Try
                    OnProgress(State.Actual + State.Skiped)
                Catch ex As Exception
                End Try
            End Sub
        Return Provider
    End Function

    ''' <summary>存档：压缩包解到临时目录、找到 level.dat 之后整块搬进 saves；文件夹直接复制。</summary>
    Private Function ImportMap(Path As String, Indie As String, OnProgress As Action(Of Double)) As String
        Dim SaveRoot As String = Indie & "saves\"
        DirectoryUtils.Create(SaveRoot)
        Dim Name As String = SanitizeName(GetBaseName(Path))

        If DirectoryUtils.Exists(Path) Then
            '拖进来的文件夹本身可能是世界根，也可能包了一层
            Dim WorldRoot As String = FindWorldRoot(Path)
            If WorldRoot Is Nothing Then Throw New Exception("这个文件夹里没有 level.dat，看起来不是存档")
            Dim Target As String = UniqueFolder(SaveRoot, Name)
            '复制而不是移动：拖进来的可能是用户桌面上的原文件夹，不能从原地搬走
            DirectoryUtils.Copy(PathUtils.RemoveSlashSuffix(WorldRoot), PathUtils.RemoveSlashSuffix(Target))
            Logger.Info($"拖入导入：存档 → {Target}")
            Return Target
        End If

        Dim TempExtract As String = PathTemp & "DropImport_" & GetUuid() & "\"
        Try
            DirectoryUtils.Create(TempExtract)
            FileUtils.ExtractToDirectory(Path, TempExtract, Nothing, MakeProgress(OnProgress))
            Dim LevelDat As String = DirectoryUtils.EnumerateFiles(TempExtract, True, "level.dat").FirstOrDefault()
            If LevelDat Is Nothing Then Throw New Exception("这个压缩包里没有 level.dat，看起来不是存档")
            Dim WorldRoot As String = PathUtils.RemoveLastPart(LevelDat)
            Dim Target As String = UniqueFolder(SaveRoot, Name)
            DirectoryUtils.Move(PathUtils.RemoveSlashSuffix(WorldRoot), PathUtils.RemoveSlashSuffix(Target))
            Logger.Info($"拖入导入：存档 → {Target}")
            Return Target
        Finally
            Try
                If DirectoryUtils.Exists(TempExtract) Then DirectoryUtils.Delete(TempExtract)
            Catch ex As Exception
                Logger.Warn(ex, "清理拖入导入的临时目录失败")
            End Try
        End Try
    End Function

    ''' <summary>找到 level.dat 所在的那一层。</summary>
    Private Function FindWorldRoot(Folder As String) As String
        Try
            If FileUtils.Exists(IO.Path.Combine(Folder, "level.dat")) Then Return Folder
            Dim LevelDat As String = DirectoryUtils.EnumerateFiles(Folder, True, "level.dat").FirstOrDefault()
            If LevelDat Is Nothing Then Return Nothing
            Return PathUtils.RemoveLastPart(LevelDat)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 资源包 / 光影：标识（pack.mcmeta 或 shaders 目录）必须落在包的根上，游戏才认。
    ''' <para/>很多下载包里还套着一层文件夹，直接整包放进去游戏是读不到的，
    ''' 所以要先把真正的那一层找出来：文件夹取那一层复制，压缩包取那一层重新打包。
    ''' </summary>
    Private Function ImportPack(Path As String, TargetFolder As String, Marker As String, OnProgress As Action(Of Double)) As String
        DirectoryUtils.Create(TargetFolder)
        Dim BaseName As String = SanitizeName(GetBaseName(Path))
        Dim KindText As String = If(Marker = "shaders", "光影包", "资源包")

        If DirectoryUtils.Exists(Path) Then
            Dim Root As String = FindPackRoot(Path, Marker)
            If Root Is Nothing Then
                Throw New Exception($"这个文件夹里找不到 {Marker}，看起来不是有效的{KindText}" &
                                    NestedZipHint(Path))
            End If
            Dim Target As String = UniqueFolder(TargetFolder, BaseName)
            '复制真正的那一层，而不是外面套的壳
            DirectoryUtils.Copy(PathUtils.RemoveSlashSuffix(Root), PathUtils.RemoveSlashSuffix(Target))
            Logger.Info($"拖入导入：文件夹 → {Target}")
            Return Target
        End If

        '压缩包：标识本来就在根上，原样放进去就行
        If ZipHasMarkerAtRoot(Path, Marker) Then
            Dim FileTarget As String = UniqueFile(TargetFolder, BaseName, ".zip")
            FileUtils.Copy(Path, FileTarget)
            Logger.Info($"拖入导入：压缩包 → {FileTarget}")
            Return FileTarget
        End If

        '多套了一层：解到临时目录，找到真正的那一层再打回去
        Dim TempExtract As String = PathTemp & "DropPack_" & GetUuid() & "\"
        Try
            DirectoryUtils.Create(TempExtract)
            FileUtils.ExtractToDirectory(Path, TempExtract, Nothing, MakeProgress(OnProgress))
            Dim Root As String = FindPackRoot(TempExtract, Marker)
            If Root Is Nothing Then
                Throw New Exception($"这个压缩包里找不到 {Marker}，看起来不是有效的{KindText}" &
                                    NestedZipHint(TempExtract))
            End If
            Dim FileTarget As String = UniqueFile(TargetFolder, BaseName, ".zip")
            ZipFile.CreateFromDirectory(PathUtils.RemoveSlashSuffix(Root), FileTarget, CompressionLevel.Optimal, False)
            Logger.Info($"拖入导入：压平外层后重新打包 → {FileTarget}")
            Return FileTarget
        Finally
            Try
                If DirectoryUtils.Exists(TempExtract) Then DirectoryUtils.Delete(TempExtract)
            Catch ex As Exception
                Logger.Warn(ex, "清理资源包临时目录失败")
            End Try
        End Try
    End Function

    ''' <summary>压缩包里的标识是不是直接在根上（不在某一层子文件夹里）。</summary>
    Private Function ZipHasMarkerAtRoot(ZipPath As String, Marker As String) As Boolean
        Try
            Using Zip As ZipArchive = ZipFile.OpenRead(ZipPath)
                For Each Entry As ZipArchiveEntry In Zip.Entries
                    Dim Name As String = Entry.FullName.Replace("/"c, "\"c)
                    If Marker = "shaders" Then
                        If Name.StartsWith("shaders\", StringComparison.OrdinalIgnoreCase) Then Return True
                    Else
                        If String.Equals(Name, Marker, StringComparison.OrdinalIgnoreCase) Then Return True
                    End If
                Next
            End Using
        Catch ex As Exception
            Logger.Warn(ex, $"检查压缩包结构失败：{ZipPath}")
        End Try
        Return False
    End Function

    ''' <summary>
    ''' 找出包真正的那一层：自身带标识，或者沿「唯一的子文件夹」一层层往下找。
    ''' <para/>只沿唯一子目录下钻，避免误进 assets、textures 这种内部目录。
    ''' </summary>
    Private Function FindPackRoot(Folder As String, Marker As String) As String
        Try
            Dim Current As String = Folder
            For Level As Integer = 0 To 5
                If PackMarkerExists(Current, Marker) Then Return Current
                Dim Children As New List(Of String)
                For Each Child As String In IO.Directory.GetDirectories(Current)
                    Dim Name As String = IO.Path.GetFileName(Child)
                    If Name.StartsWith("__MACOSX", StringComparison.OrdinalIgnoreCase) Then Continue For
                    If Name.StartsWith(".", StringComparison.Ordinal) Then Continue For
                    Children.Add(Child)
                Next
                If Children.Count <> 1 Then Return Nothing
                Current = Children(0)
            Next
            Return Nothing
        Catch ex As Exception
            Logger.Warn(ex, $"查找包根目录失败：{Folder}")
            Return Nothing
        End Try
    End Function

    ''' <summary>子目录里是不是装着存档或资源包（用来判断「这到底是不是一个纯 mods 目录」）。</summary>
    Private Function HasNestedContent(Folder As String) As Boolean
        Try
            For Each Child As String In IO.Directory.GetDirectories(Folder)
                If FileUtils.Exists(IO.Path.Combine(Child, "level.dat")) OrElse
                   FileUtils.Exists(IO.Path.Combine(Child, "pack.mcmeta")) OrElse
                   DirectoryUtils.Exists(IO.Path.Combine(Child, "shaders")) Then
                    Return True
                End If
            Next
        Catch ex As Exception
        End Try
        Return False
    End Function

    Private Function PackMarkerExists(Folder As String, Marker As String) As Boolean
        Try
            If Marker = "shaders" Then Return DirectoryUtils.Exists(IO.Path.Combine(Folder, "shaders"))
            Return FileUtils.Exists(IO.Path.Combine(Folder, Marker))
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>找不到标识时补半句提示：里面还套着压缩包的话，用户才知道该先解压。</summary>
    Private Function NestedZipHint(Folder As String) As String
        Try
            If DirectoryUtils.EnumerateFiles(Folder, True, "*.zip").Any() OrElse
               DirectoryUtils.EnumerateFiles(Folder, True, "*.rar").Any() Then
                Return "；里面还套着压缩包，请先解压出里面那个再拖进来"
            End If
        Catch ex As Exception
        End Try
        Return ""
    End Function

    ''' <summary>模组：.jar 直接进 mods。</summary>
    Private Function ImportMod(Path As String, Indie As String) As String
        Dim ModFolder As String = Indie & "mods\"
        DirectoryUtils.Create(ModFolder)
        If DirectoryUtils.Exists(Path) Then
            '拖的是整个 mods 文件夹：把里面的 jar 逐个搬进去
            Dim Count As Integer = 0
            For Each Jar As String In DirectoryUtils.EnumerateFiles(Path, True, "*.jar")
                FileUtils.Copy(Jar, UniqueFile(ModFolder, IO.Path.GetFileNameWithoutExtension(Jar), ".jar"))
                Count += 1
            Next
            If Count = 0 Then Throw New Exception("这个文件夹里没有 .jar 模组文件")
            Logger.Info($"拖入导入：{Count} 个模组 → {ModFolder}")
            Return ModFolder
        End If
        If Not IO.Path.GetExtension(Path).ToLowerInvariant().Equals(".jar") Then
            Throw New Exception("模组需要是 .jar 文件")
        End If
        Dim Target As String = UniqueFile(ModFolder, IO.Path.GetFileNameWithoutExtension(Path), ".jar")
        FileUtils.Copy(Path, Target)
        Logger.Info($"拖入导入：模组 → {Target}")
        Return Target
    End Function

    ''' <summary>
    ''' 同名时自动加序号，不覆盖已有内容：批量导入时同名很常见，直接覆盖会悄悄吃掉上一次的东西。
    ''' </summary>
    Private Function UniqueFolder(TargetFolder As String, Name As String) As String
        Dim Candidate As String = TargetFolder & Name & "\"
        Dim Index As Integer = 2
        Do While DirectoryUtils.Exists(Candidate) AndAlso Index <= 999
            Candidate = TargetFolder & Name & "(" & Index & ")\"
            Index += 1
        Loop
        Return Candidate
    End Function

    Private Function UniqueFile(TargetFolder As String, BaseName As String, Ext As String) As String
        Dim SafeBase As String = If(String.IsNullOrWhiteSpace(BaseName), "导入", BaseName)
        Dim Candidate As String = TargetFolder & SafeBase & Ext
        Dim Index As Integer = 2
        Do While (FileUtils.Exists(Candidate) OrElse DirectoryUtils.Exists(Candidate)) AndAlso Index <= 999
            Candidate = TargetFolder & SafeBase & "(" & Index & ")" & Ext
            Index += 1
        Loop
        Return Candidate
    End Function

#End Region

#Region "杂项"

    ''' <summary>去掉扩展名的名字，压缩包和文件夹都用它当目标名。</summary>
    Private Function GetBaseName(Path As String) As String
        If DirectoryUtils.Exists(Path) Then Return IO.Path.GetFileName(PathUtils.RemoveSlashSuffix(Path))
        Return IO.Path.GetFileNameWithoutExtension(Path)
    End Function

    ''' <summary>整理成合法的文件夹名：去非法字符、去结尾的点与空格，空的退回「导入」。</summary>
    Private Function SanitizeName(Raw As String) As String
        Dim S As String = If(Raw, "").Trim()
        For Each C As Char In IO.Path.GetInvalidFileNameChars()
            S = S.Replace(C, "_"c)
        Next
        S = S.TrimEnd("."c, " "c)
        If String.IsNullOrWhiteSpace(S) Then S = "导入"
        Return S
    End Function

#End Region

End Module