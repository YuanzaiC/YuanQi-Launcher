Imports System.Collections.ObjectModel

Public Class PageDownloadResourceDetail
    Private ResourceItem As MyResourceItem = Nothing
    Private ExpandedCardTitles As New List(Of String)

    ''' <summary>
    ''' 当前页面应展示的内容类别。
    ''' 若当前页面是在查看前置时进入，则为 Any；这也能用于指示当前是否在查看前置。
    ''' </summary>
    Private TargetResourceType As ResourceTypes
    Private Project As ResourceProject
    Private TargetVersion As String
    Private TargetLoaders As ModLoaders
    Public Sub LoadPageArguments() Handles Me.Loaded
        If FrmMain.PageCurrent.Page <> FormMain.PageType.ResourceDetail Then Return
        Dim Additional = TryCast(FrmMain.PageCurrent.Additional, Object())
        If Additional Is Nothing OrElse Additional.Length < 5 Then Return
        Dim PageProject = TryCast(Additional(0), ResourceProject)
        If PageProject Is Nothing Then Return
        Project = PageProject
        ExpandedCardTitles = If(TryCast(Additional(1), List(Of String)), New List(Of String))
        TargetVersion = Additional(2)
        TargetLoaders = CType(Additional(3), ModLoaders)
        If TargetLoaders <> ModLoaders.None AndAlso Not TargetLoaders.Flags.IsSingle Then TargetLoaders = TargetLoaders.Flags.First() '强制取第一个
        TargetResourceType = Additional(4)
    End Sub

#Region "加载器"

    Private ResourceFileLoader As New LoaderTask(Of Integer, List(Of ResourceVersion))(
        "Resource File",
        Sub(Task)
            LoadPageArguments()
            Dim Result = ResourceVersion.FromProjectId(Project.Id, Project.Platform)
            If Task.IsCanceled Then Return
            Task.Output = Result
        End Sub)

    '初始化加载器信息
    Private Sub PageDownloadResourceDetail_Inited(sender As Object, e As EventArgs) Handles Me.Initialized
        LoadPageArguments()
        PageLoaderInit(Load, PanLoad, PanMain, CardIntro, ResourceFileLoader, AddressOf Load_OnFinish)
    End Sub
    '自动重试
    Private Sub Load_State(sender As Object, state As MyLoading.MyLoadingState, oldState As MyLoading.MyLoadingState) Handles Load.StateChanged
        Select Case ResourceFileLoader.State
            Case LoadState.Failed
                Dim ErrorMessage As String = ""
                If ResourceFileLoader.Error IsNot Nothing Then ErrorMessage = ResourceFileLoader.Error.Message
                If ErrorMessage.Contains("不是有效的 json 文件") Then
                    Logger.Warn("下载的文件 json 列表损坏，已自动重试")
                    PageLoaderRestart()
                End If
        End Select
    End Sub
    '结果 UI 化
    Private Class CardSorter
        Implements IComparer(Of String)
        Public Topmost As String = ""
        Public Function Compare(x As String, y As String) As Integer Implements IComparer(Of String).Compare
            '相同
            If x = y Then Return 0
            '置顶
            If x = Topmost Then Return -1
            If y = Topmost Then Return 1
            '特殊版本
            Dim IsXSpecial As Boolean = Not x.Contains(".")
            Dim IsYSpecial As Boolean = Not y.Contains(".")
            If IsXSpecial AndAlso IsYSpecial Then Return x.CompareTo(y)
            If IsXSpecial Then Return 1
            If IsYSpecial Then Return -1
            '比较版本号
            Dim VersionCodeSort = -McUtils.CompareVersion(x.Replace(x.BeforeFirst(" ") & " ", ""), y.Replace(y.BeforeFirst(" ") & " ", ""))
            If VersionCodeSort <> 0 Then Return VersionCodeSort
            '比较全部
            Return -McUtils.CompareVersion(x, y)
        End Function
        Public Sub New(Optional Topmost As String = "")
            Me.Topmost = If(Topmost, "")
        End Sub
    End Class

    Private VersionFilter As String

    Private GroupedDrop As Boolean '是否按 Drop 筛选（1.21 / 1.20 / 1.19 / ...）而非小版本号（1.21.1 / 1.21 / 1.20.4 / ...）
    Private GroupedOld As Boolean '是否折叠远古版本为一个选项
    '筛选类型相同的结果（Modrinth 会返回 Mod、服务端插件、数据包混合的列表）
    Private Function GetResults() As List(Of ResourceVersion)
        Dim Results As List(Of ResourceVersion) = ResourceFileLoader.Output
        Select Case TargetResourceType
            Case ResourceTypes.Any
                Results = Results.Where(Function(r) r.ResourceType <> ResourceTypes.Plugin).ToList
            Case ResourceTypes.Shader, ResourceTypes.ResourcePack
                '不筛选光影和资源包，否则原版光影会因为是资源包格式而被过滤（#6473）
            Case Else
                Results = Results.Where(Function(r) r.ResourceType = TargetResourceType).ToList
        End Select
        Return Results
    End Function
    Private Sub Load_OnFinish()
        Dim Results = GetResults()

        '初始化筛选器
        Dim Filters As List(Of String) = Nothing
        Dim UpdateFilters =
        Sub()
            Filters = Results.SelectMany(Function(v) v.GameVersions).Select(Function(v) GetGroupedVersionName(v, GroupedDrop, GroupedOld)).
                Distinct.OrderByDescending(Function(s) s, Comparer(Of String).Create(Function(x, y) McUtils.CompareVersion(x, y))).ToList
        End Sub

        '确定分组方式
        GroupedDrop = False : GroupedOld = False
        UpdateFilters()
        If Filters.Count < 9 Then GoTo GroupDone
        GroupedDrop = True : GroupedOld = False
        UpdateFilters()
        If Filters.Count < 9 Then GoTo GroupDone
        GroupedDrop = False : GroupedOld = True
        UpdateFilters()
        If Filters.Count < 9 Then GoTo GroupDone
        GroupedDrop = True : GroupedOld = True
        UpdateFilters()
GroupDone:

        'UI 化筛选器
        PanFilter.Children.Clear()
        If Filters.Count < 2 Then
            CardFilter.Visibility = Visibility.Collapsed
            VersionFilter = Nothing
        Else
            CardFilter.Visibility = Visibility.Visible
            Filters.Insert(0, "全部")
            '转化为按钮
            For Each Version As String In Filters
                Dim NewButton As New MyRadioButton With {
                    .Text = Version, .Margin = New Thickness(2, 0, 2, 0), .ColorType = MyRadioButton.ColorState.Highlight}
                NewButton.LabText.Margin = New Thickness(-2, 0, 10, 0)
                AddHandler NewButton.Check,
                Sub(sender As MyRadioButton, raiseByMouse As Boolean)
                    VersionFilter = If(sender.Text = "全部", Nothing, sender.Text)
                    UpdateFilterResult()
                End Sub
                PanFilter.Children.Add(NewButton)
            Next
            '自动选择
            Dim ToCheck As MyRadioButton = Nothing
            If TargetVersion <> "" Then
                Dim TargetFile = Results.FirstOrDefault(Function(v) v.GameVersions.Contains(TargetVersion))
                If TargetFile IsNot Nothing Then
                    Dim TargetGroup = GetGroupedVersionName(TargetVersion, GroupedDrop, GroupedOld)
                    For Each Button As MyRadioButton In PanFilter.Children
                        If Button.Text <> TargetGroup Then Continue For
                        ToCheck = Button
                        Exit For
                    Next
                End If
            End If
            If ToCheck Is Nothing Then ToCheck = PanFilter.Children(0)
            ToCheck.Checked = True
        End If


        '更新筛选结果（文件列表 UI 化）
        UpdateFilterResult()
    End Sub
    Private Sub UpdateFilterResult()
        Dim Results = GetResults()

        Dim TargetCardName As String = If(TargetVersion <> "" OrElse TargetLoaders <> ModLoaders.None,
            $"{If(TargetLoaders <> ModLoaders.None, TargetLoaders.ToString + " ", "")}{TargetVersion}（所选版本）", "")
        '归类到卡片下
        Dim Dict As New SortedDictionary(Of String, List(Of ResourceVersion))(New CardSorter(TargetCardName))
        Dict.Add("其他", New List(Of ResourceVersion))
        For Each Version As ResourceVersion In Results
            For Each GameVersion In Version.GameVersions
                '检查是否符合版本筛选器
                If VersionFilter IsNot Nothing AndAlso
                    GetGroupedVersionName(GameVersion, GroupedDrop, GroupedOld) <> VersionFilter Then Continue For
                '决定添加到哪个卡片
                Dim VerName As String = GetGroupedVersionName(GameVersion, False, False)
                '遍历加入的加载器列表
                Dim Loaders As New List(Of String)
                If Project.ModLoaders.Flags.Count > 1 AndAlso '工程至少有两个加载器
                    Version.ResourceType = ResourceTypes.Mod AndAlso '是 Mod
                    McVersion.IsStandardFormat(VerName) Then '不是 “快照版本” 之类的
                    Loaders.AddRange(Version.ModLoaders.Flags.Select(Function(f) f.ToString & " "))
                End If
                If Not Loaders.Any() Then Loaders.Add("") '保底加一个空的，确保它在一张卡片里
                '实际添加
                For Each Loader In Loaders
                    Dim TargetCard As String = Loader & VerName
                    If Not Dict.ContainsKey(TargetCard) Then Dict.Add(TargetCard, New List(Of ResourceVersion))
                    If Not Dict(TargetCard).Contains(Version) Then Dict(TargetCard).Add(Version)
                Next
            Next
        Next
        '添加筛选的版本的卡片
        If TargetCardName <> "" AndAlso (VersionFilter Is Nothing OrElse GetGroupedVersionName(TargetVersion, GroupedDrop, GroupedOld).StartsWithF(VersionFilter)) Then
            Dict.Add(TargetCardName, New List(Of ResourceVersion))
            For Each Version As ResourceVersion In Results
                If Version.GameVersions.Contains(TargetVersion) AndAlso
                   (TargetLoaders = ModLoaders.None OrElse TargetLoaders.Flags.Intersect(Version.ModLoaders.Flags).Any) Then
                    '检查是否符合版本筛选器
                    If VersionFilter IsNot Nothing AndAlso
                        Not Version.GameVersions.Any(Function(v) GetGroupedVersionName(v, GroupedDrop, GroupedOld) = VersionFilter) Then Continue For
                    If Not Dict(TargetCardName).Contains(Version) Then Dict(TargetCardName).Add(Version)
                End If
            Next
        End If
        '转化为 UI
        Try
            PanResults.Children.Clear()
            For Each Pair As KeyValuePair(Of String, List(Of ResourceVersion)) In Dict
                If Not Pair.Value.Any() Then Continue For
                If Pair.Key = TargetCardName.Replace("（所选版本）", "") Then Continue For
                '增加卡片
                '折叠状态只看得到标题，所以把「当前版本」标到标题上
                Dim CardTitle As String = Pair.Key
                If Not CardTitle.Contains("（所选版本）") AndAlso IsCurrentVersionCard(Pair.Key) Then CardTitle &= "（当前版本）"
                Dim NewCard As New MyCard With {.Title = CardTitle, .Margin = New Thickness(0, 0, 0, 15)}
                Dim NewStack As New StackPanel With {.Margin = New Thickness(20, MyCard.SwapedHeight, 18, 0), .VerticalAlignment = VerticalAlignment.Top, .RenderTransform = New TranslateTransform(0, 0), .Tag = Pair.Value}
                NewCard.Children.Add(NewStack)
                NewCard.SwapControl = NewStack
                NewCard.SetContentBuilder(AddressOf InitializeStackResourceVersions)
                PanResults.Children.Add(NewCard)
                '确定卡片是否默认展开
                If Pair.Key = TargetCardName OrElse
                   ExpandedCardTitles.Contains(NewCard.Title) Then
                    NewCard.BuildContent()
                Else
                    NewCard.IsSwapped = True
                End If
                '增加提示
                If Pair.Key = "其他" Then
                    NewStack.Children.Add(New MyHint With {.Text = "由于版本信息更新缓慢，可能无法识别刚更新的 MC 版本。几天后即可正常识别。", .Theme = MyHint.Themes.Yellow, .Margin = New Thickness(5, 0, 0, 8)})
                End If
            Next
            '如果只有一张卡片，展开第一张卡片
            If PanResults.Children.Count = 1 Then
                CType(PanResults.Children(0), MyCard).IsSwapped = False
            End If
            '替代提示
            If Project.Types = ResourceTypes.ModOrDataPack AndAlso (TargetResourceType = ResourceTypes.Mod OrElse TargetResourceType = ResourceTypes.DataPack) Then
                HintAlternative.Visibility = Visibility.Visible
                HintAlternative.Text = If(TargetResourceType = ResourceTypes.Mod,
                    "以下是该项目的 Mod 版本。点击这里查看其数据包版本。", "以下是该项目的数据包版本。点击这里查看其 Mod 版本。")
            Else
                HintAlternative.Visibility = Visibility.Collapsed
            End If
        Catch ex As Exception
            Logger.Error(ex, "可视化工程下载列表出错")
        End Try
    End Sub
    ''' <summary>
    ''' 根据卡片中的 StackPanel.Tag 将资源版本列表数据实例化为 UI。
    ''' </summary>
    Private Sub InitializeStackResourceVersions(Stack As StackPanel)
        'Tag 已经在别的时机被消费时直接跳过，避免把卡片刷成空白
        Dim RawVersions = TryCast(Stack.Tag, List(Of ResourceVersion))
        If RawVersions Is Nothing Then Return
        Dim Versions = RawVersions.SortByComparison(Function(a, b) a.ReleaseDate > b.ReleaseDate)
        Dim HasDuplicates = Versions.DistinctBy(Function(a) a.Display).Count <> Versions.Count

        Dim Dependences As List(Of String)
        '获取并添加前置信息
        If TargetResourceType = ResourceTypes.ModPack Then
            Dependences = New List(Of String) '整合包的前置信息会显示其中包含的一大堆 Mod，不是真正意义的前置
        Else
            Dependences = Versions.SelectMany(Function(f) f.Dependencies).Distinct.Ordered.ToList()
        End If
        If Dependences.Any() Then
            Dependences = Dependences.Where(
            Function(d)
                If Not ResourceProject.Cache.ContainsKey(d) Then Logger.Warn($"未找到 ID {d} 的前置信息")
                Return ResourceProject.Cache.ContainsKey(d)
            End Function).ToList
            '添加开头间隔
            Stack.Children.Add(New TextBlock With {.Text = "前置资源", .FontSize = 14, .HorizontalAlignment = HorizontalAlignment.Left, .Margin = New Thickness(6, 2, 0, 5)})
            '添加前置列表
            For Each Dep In Dependences
                Dim Item = ResourceProject.Cache(Dep).ToResourceItem(False, False)
                Stack.Children.Add(Item)
            Next
            '添加结尾间隔
            Stack.Children.Add(New TextBlock With {.Text = "版本列表", .FontSize = 14, .HorizontalAlignment = HorizontalAlignment.Left, .Margin = New Thickness(6, 12, 0, 5)})
        End If
        '实例化每个元素
        For Each Version In Versions
            If TargetResourceType = ResourceTypes.ModPack Then
                Stack.Children.Add(Version.ToListItem(AddressOf Install_Click, AddressOf Save_Click, IsBadDisplay:=HasDuplicates))
            Else
                Stack.Children.Add(Version.ToListItem(AddressOf Save_Click, IsBadDisplay:=HasDuplicates))
            End If
        Next
        Stack.Children.Add(New FrameworkElement With {.Height = 18})
        Stack.Tag = Nothing
    End Sub
    ''' <summary>这张版本卡片的标题是否就是「主页当前选择的版本」。</summary>
    Private Function IsCurrentVersionCard(CardTitle As String) As Boolean
        Try
            Dim Current As String = PageResource.GetSelectedInstanceVersion()
            If String.IsNullOrWhiteSpace(Current) Then Return False
            Dim Title As String = CardTitle.Replace(PageResource.SelectedVersionSuffix, "").Trim()
            '标题可能带加载器前缀（如 "Fabric 26.3"），取最后一段版本号比较
            If Title.Contains(" ") Then
                '标题形如 "Fabric 26.3"，加载器前缀也要和当前实例对得上
                Dim LoaderText As String = Title.BeforeLast(" ").Trim()
                Title = Title.AfterLast(" ").Trim()
                If McInstanceSelected IsNot Nothing Then
                    Dim CurLoaders = McInstanceSelected.Version.ModLoaders.Flags.Select(Function(f) f.ToString()).ToList
                    If CurLoaders.Any() AndAlso Not CurLoaders.Contains(LoaderText) Then Return False
                End If
            End If

            '卡片标题用的是「精确版本名」（见 UpdateFilterResult 里的 GetGroupedVersionName(GameVersion, False, False)），
            '所以这里必须按同一套规则换算，不能按 Drop 分组比：
            '1.20.1 按 Drop 分组会变成 "1.20"，于是 1.20 那张卡片也被标成当前版本
            Dim Expected As String = GetGroupedVersionName(Current, False, False)
            Return String.Equals(Title, Expected, StringComparison.OrdinalIgnoreCase)
        Catch
            Return False
        End Try
    End Function

    Private Function GetGroupedVersionName(Name As String, GroupedByDrop As Boolean, FoldOld As Boolean) As String
        Dim Drop = McVersion.VersionToDrop(Name)
        If Name Is Nothing Then
            Return "其他"
        ElseIf Name.Contains("w") OrElse Drop = 209 Then
            Return "快照版"
        ElseIf Not McVersion.IsStandardFormat(Name) OrElse (FoldOld AndAlso Drop < 120) Then
            Return "远古版"
        ElseIf GroupedByDrop Then
            Return McVersion.DropToVersion(Drop)
        Else
            Return Name
        End If
    End Function

#End Region

    Private IsFirstInit As Boolean = True
    Public Sub Init() Handles Me.PageEnter
        AniControlEnabled += 1
        LoadPageArguments()
        PanBack.ScrollToHome()

        '重启加载器
        If IsFirstInit Then
            '在 Me.Initialized 已经初始化了加载器，不再重复初始化
            IsFirstInit = False
        Else
            PageLoaderRestart(IsForceRestart:=True)
        End If

        '放置当前工程
        If ResourceItem IsNot Nothing Then PanIntro.Children.Remove(ResourceItem)
        ResourceItem = Project.ToResourceItem(True, True).Init()
        ResourceItem.CanInteraction = False
        ResourceItem.Margin = New Thickness(-7, -7, 0, 8)
        PanIntro.Children.Insert(0, ResourceItem)

        '决定按钮显示
        BtnIntroWeb.Text = $"转到 {Project.Platform}"
        BtnIntroWiki.Visibility = If(Project.WikiId = 0, Visibility.Collapsed, Visibility.Visible)

        AniControlEnabled -= 1
    End Sub

    ''' <summary>
    ''' 把地图（世界）解压进存档文件夹：下载的压缩包只当中间文件，解压完立刻删掉，不在 saves 里留 zip。
    ''' </summary>
    ''' <param name="SaveRootOverride">指定的存档文件夹（saves 目录）；留空则用当前版本的 saves。</param>
    Private Sub InstallMap(File As ResourceVersion, Optional SaveRootOverride As String = Nothing)
        Try
            Dim SaveRoot As String
            If Not String.IsNullOrWhiteSpace(SaveRootOverride) Then
                SaveRoot = PathUtils.AddSlashSuffix(SaveRootOverride)
            Else
                Dim Instance As McInstance = McInstanceSelected
                If Instance Is Nothing Then
                    Hint("先在「启动」页选一个版本，再把地图装进它的存档文件夹", HintType.Red)
                    Return
                End If
                SaveRoot = $"{Instance.PathIndie}saves\"
            End If
            DirectoryUtils.Create(SaveRoot)
            '存档文件夹名取地图包名（去扩展名），并把 Windows 不允许的字符换掉：
            '地图名里带 : ? 之类的字符时，原来会直接抛出"文件名、目录名或卷标语法不正确"
            Dim Name As String = SanitizeSaveFolderName(PathUtils.GetFileNameWithoutExtension(File.FileName))
            '压缩包放临时目录：万一解压失败也不会在存档文件夹里留一个几百 MB 的 zip
            Dim ZipPath As String = PathTemp & "MapDownload_" & GetUuid() & ".zip"
            Dim Loader As New LoaderCombo(Of Integer)("地图下载：" & File.Display, {
                New LoaderDownload("下载地图", {File.ToNetFile(ZipPath, ResourceVersion.DownloadReason.Standalone, File.GameVersions.FirstOrDefault, File.ModLoaders)}) With {.ProgressWeight = 10},
                New LoaderTask(Of Integer, Integer)("解压地图",
                Sub(Task)
                    Dim TempExtract As String = PathTemp & "MapExtract_" & GetUuid() & "\"
                    Try
                        '先解到临时目录，找到 level.dat 之后再整块搬进 saves：
                        '不用在存档目录里做"上提一层文件夹"的搬运，少一堆路径拼接的坑
                        DirectoryUtils.Create(TempExtract)
                        FileUtils.ExtractToDirectory(ZipPath, TempExtract, Task.CreateCancellationToken())
                        Dim LevelDat As String = DirectoryUtils.EnumerateFiles(TempExtract, True, "level.dat").FirstOrDefault()
                        If LevelDat Is Nothing Then Throw New Exception("这个压缩包里没有 level.dat，看起来不是地图存档。")
                        Dim WorldRoot As String = PathUtils.RemoveSlashSuffix(PathUtils.RemoveLastPart(LevelDat))
                        Dim Target As String = $"{SaveRoot}{Name}\"
                        Try
                            DirectoryUtils.Create(SaveRoot)
                            '同名存档先清掉再放（Move 内部也会删一次，这里删是为了给出准确的失败位置）
                            If DirectoryUtils.Exists(Target) Then DirectoryUtils.Delete(Target)
                            DirectoryUtils.Move(WorldRoot, PathUtils.RemoveSlashSuffix(Target))
                        Catch ex As Exception
                            Throw New Exception($"把地图放到 {Target} 时出错：{ex.Message}", ex)
                        End Try
                        '装好不弹提示，只写日志：地图是点一下就走完的操作，不需要再确认一次
                        Logger.Info($"地图已装进存档文件夹：{Target}")
                    Finally
                        '临时解压目录与下载的压缩包都清掉：用户要的是解压好的存档，不是 zip
                        Try
                            If DirectoryUtils.Exists(TempExtract) Then DirectoryUtils.Delete(TempExtract)
                        Catch ex As Exception
                            Logger.Warn(ex, $"清理地图临时解压目录失败：{TempExtract}")
                        End Try
                        Try
                            If FileUtils.Exists(ZipPath) Then FileUtils.Delete(ZipPath)
                        Catch ex As Exception
                            Logger.Warn(ex, $"清理地图压缩包失败：{ZipPath}")
                        End Try
                    End Try
                End Sub) With {.ProgressWeight = 1}
            })
            LoaderTaskbarAdd(Loader)
            Loader.Start(1)
        Catch ex As Exception
            Logger.Error(ex, "安装地图失败")
            Hint("安装地图失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    ''' <summary>
    ''' 把地图包名整理成合法的存档文件夹名：去掉非法字符、去掉结尾的点与空格，空的就退回「地图」。
    ''' </summary>
    Private Shared Function SanitizeSaveFolderName(Raw As String) As String
        Dim S As String = If(Raw, "").Trim()
        For Each C As Char In IO.Path.GetInvalidFileNameChars()
            S = S.Replace(C, "_"c)
        Next
        S = S.TrimEnd("."c, " "c)
        If String.IsNullOrWhiteSpace(S) Then S = "地图"
        Return S
    End Function

    '整合包安装
    Public Sub Install_Click(sender As MyListItem, e As EventArgs)
        Try

            '获取基本信息
            Dim File As ResourceVersion = sender.Tag
            '地图（世界）不是整合包：直接下载到当前版本的存档文件夹并解压
            If File.ResourceType = ResourceTypes.Map Then
                InstallMap(File)
                Return
            End If
            Dim LoaderName As String = $"{Project.Platform} 整合包下载：{Project.TranslatedName} "

            '获取版本名
            Dim PackName As String = Project.TranslatedName.Replace(".zip", "").Replace(".rar", "").Replace(".mrpack", "").Replace("\", "＼").Replace("/", "／").Replace("|", "｜").Replace(":", "：").Replace("<", "＜").Replace(">", "＞").Replace("*", "＊").Replace("?", "？").Replace("""", "").Replace("： ", "：")
            Dim Validate As New ValidateFolderName(McFolderSelected & "versions")
            If Validate.Validate(PackName) <> "" Then PackName = ""
            Dim InstanceName As String = MyMsgBoxInput("输入版本名称", "", PackName, New Collection(Of Validate) From {Validate})
            If String.IsNullOrEmpty(InstanceName) Then Return

            '构造步骤加载器
            Dim Loaders As New List(Of LoaderBase)
            Dim Target As String = $"{McFolderSelected}versions\{InstanceName}\原始整合包.{If(Project.Platform = ResourcePlatforms.CurseForge, "zip", "mrpack")}"
            Dim LogoFileAddress As String = ResourceItem.PathLogo.ActualSource
            Loaders.Add(New LoaderDownload("下载整合包文件", {
                File.ToNetFile(Target, ResourceVersion.DownloadReason.Standalone, File.GameVersions.FirstOrDefault, File.ModLoaders)
            }) With {.ProgressWeight = 10, .Block = True})
            Loaders.Add(New LoaderTask(Of Integer, Integer)("准备安装整合包",
            Sub() ModpackInstall(Target, InstanceName, If(FileUtils.Exists(LogoFileAddress), LogoFileAddress, Nothing))) With {.ProgressWeight = 0.1})

            '启动
            Dim Loader As New LoaderCombo(Of String)(LoaderName, Loaders) With {.OnStateChanged =
            Sub(MyLoader)
                Select Case MyLoader.State
                    Case LoadState.Failed
                        Hint(MyLoader.Name & "失败：" & MyLoader.Error.GetDisplay(False), HintType.Red)
                    Case LoadState.Canceled
                        Hint(MyLoader.Name & "已取消！", HintType.Blue)
                    Case LoadState.Loading
                        Return '不重新加载版本列表
                End Select
                McInstallFailedClearFolder(MyLoader)
            End Sub}
            Loader.Start(McFolderSelected & "versions\" & InstanceName & "\")
            LoaderTaskbarAdd(Loader)
            FrmMain.BtnExtraDownload.ShowRefresh()
            FrmMain.PageChange(FormMain.PageType.TaskManager)

        Catch ex As Exception
            Logger.Error(ex, "下载资源整合包失败")
        End Try
    End Sub
    '资源下载；整合包另存为
    Public Shared CachedFolder As New Dictionary(Of ResourceTypes, String) '仅在本次缓存的下载文件夹
    Public Sub Save_Click(sender As Object, e As EventArgs)
        Dim File As ResourceVersion = If(TypeOf sender Is MyListItem, sender, sender.Parent).Tag
        RunInNewThread(
        Sub()
            Try
                Dim Desc As String = Nothing
                Select Case File.ResourceType
                    Case ResourceTypes.ModPack : Desc = "整合包"
                    Case ResourceTypes.Mod : Desc = "Mod "
                    Case ResourceTypes.ResourcePack : Desc = "资源包"
                    Case ResourceTypes.Shader : Desc = "光影包"
                    Case ResourceTypes.DataPack : Desc = "数据包"
                    Case ResourceTypes.Map : Desc = "地图"
                End Select
                '确认默认保存位置
                Dim DefaultFolder As String = Nothing
                If File.ResourceType <> ResourceTypes.ModPack Then
                    Dim SubFolder As String = Nothing
                    Select Case File.ResourceType
                        Case ResourceTypes.Mod : SubFolder = "mods\"
                        Case ResourceTypes.ResourcePack : SubFolder = "resourcepacks\"
                        Case ResourceTypes.Shader : SubFolder = "shaderpacks\"
                        Case ResourceTypes.DataPack : SubFolder = "" '导航到版本根目录
                        Case ResourceTypes.Map : SubFolder = "saves\"
                    End Select
                    Dim IsInstanceSuitable As Func(Of McInstance, Boolean) = Nothing
                    '获取资源所需的加载器
                    Dim AllowedLoaders As ModLoaders = ModLoaders.None
                    If File.ModLoaders <> ModLoaders.None Then
                        AllowedLoaders = File.ModLoaders
                    ElseIf Project.ModLoaders <> ModLoaders.None Then
                        AllowedLoaders = Project.ModLoaders
                    End If
                    Logger.Info($"{Desc}要求的加载器种类：{AllowedLoaders}")
                    '判断某个版本是否符合资源要求
                    IsInstanceSuitable =
                    Function(Instance As McInstance)
                        If Not Instance.IsLoaded Then Instance.Load()
                        '只对 Mod 和数据包进行版本检测
                        If File.ResourceType = ResourceTypes.Mod OrElse File.ResourceType = ResourceTypes.DataPack Then
                            If Not File.GameVersions.Any( '判断是否有任何一个版本匹配
                            Function(FileVersion)
                                Dim FileIsSnapshot As Boolean = FileVersion.Contains("预览版") OrElse Not FileVersion.Contains(".")
                                Dim InstanceIsSnapshot As Boolean = Instance.Version.VanillaName.Contains("snapshot") OrElse Not Instance.Version.VanillaName.Contains(".")
                                If FileIsSnapshot <> InstanceIsSnapshot Then
                                    '只有一种是预览版
                                    Return False
                                ElseIf Not FileIsSnapshot AndAlso Not InstanceIsSnapshot Then
                                    '都不是预览版
                                    Return FileVersion = Instance.Version.VanillaName
                                Else
                                    '都是预览版
                                    Dim FileIsNewFormat As Boolean = FileVersion.Contains(".") AndAlso Val(FileVersion.BeforeFirst(".")) > 1
                                    Dim InstanceIsNewFormat As Boolean = Instance.Version.Drop > 250
                                    If FileIsNewFormat <> InstanceIsNewFormat Then
                                        '只有一种是新格式快照
                                        Return False
                                    ElseIf FileIsNewFormat AndAlso InstanceIsNewFormat Then
                                        '都是新格式快照
                                        Return FileVersion.BeforeFirst(" ") = Instance.Version.VanillaName.BeforeFirst("-")
                                    Else
                                        '都是旧格式快照
                                        If FileVersion.Contains("w") AndAlso Instance.Version.VanillaName.Contains("w") Then
                                            '都是 w 快照
                                            Return FileVersion = Instance.Version.VanillaName
                                        Else
                                            '不全是 w 快照
                                            Return True '只能假定相同，无法判断
                                        End If
                                    End If
                                End If
                            End Function) Then Return False
                        End If
                        '加载器
                        Return AllowedLoaders = ModLoaders.None OrElse AllowedLoaders.Flags.Intersect(Instance.Version.ModLoaders.Flags).Any
                    End Function
                    '获取常规资源默认下载位置
                    If CachedFolder.ContainsKey(File.ResourceType) Then
                        DefaultFolder = CachedFolder(File.ResourceType)
                        Logger.Info($"使用上次下载时的文件夹作为默认下载位置：{DefaultFolder}")
                    ElseIf McInstanceSelected IsNot Nothing AndAlso IsInstanceSuitable(McInstanceSelected) Then
                        DefaultFolder = $"{McInstanceSelected.PathIndie}{SubFolder}"
                        DirectoryUtils.Create(DefaultFolder)
                        Logger.Info($"使用当前版本作为默认下载位置：{DefaultFolder}")
                    Else
                        '查找所有可能的版本
                        Dim NeedLoad As Boolean = McInstanceListLoader.State <> LoadState.Finished
                        If NeedLoad Then
                            Hint("正在查找适合的游戏版本……")
                            LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun, MaxDepth:=1, ExtraPath:="versions\", WaitForExit:=True)
                        End If
                        Dim SuitableInstanceList = McInstanceList.Values.SelectMany(Function(l) l).Where(Function(v) IsInstanceSuitable(v)).
                            Select(Function(v) DirectoryUtils.GetInfo($"{v.PathIndie}{SubFolder}"))
                        If SuitableInstanceList.Any Then
                            Dim SelectedInstance = SuitableInstanceList.
                                OrderByDescending(Function(Dir) If(Dir.Exists, Dir.LastWriteTimeUtc, Date.MinValue)). '先按文件夹更改时间降序
                                ThenByDescending(Function(Dir) If(Dir.Exists, Dir.GetFiles().Length, -1)). '再按文件夹中的文件数量降序
                                First()
                            DefaultFolder = PathUtils.RemoveExtendedPrefix(SelectedInstance.FullName)
                            DirectoryUtils.Create(DefaultFolder)
                            Logger.Info($"使用适合的游戏版本作为默认下载位置：{DefaultFolder}")
                        Else
                            DefaultFolder = McFolderSelected
                            If NeedLoad Then
                                Hint($"当前 MC 文件夹中没有找到合适的版本！")
                            Else
                                Logger.Info("由于当前版本不兼容，使用当前的 MC 文件夹作为默认下载位置")
                            End If
                        End If
                    End If
                End If
                '获取基本信息
                Dim FileName As String
                If Project.TranslatedName = Project.RawName Then
                    FileName = File.FileName
                Else
                    Dim ChineseName As String = Project.TranslatedName.BeforeFirst(" (").BeforeFirst(" - ").
                        Replace("\", "＼").Replace("/", "／").Replace("|", "｜").Replace(":", "：").Replace("<", "＜").Replace(">", "＞").Replace("*", "＊").Replace("?", "？").Replace("""", "").Replace("： ", "：")
                    Select Case Settings.Get(Of Integer)("ToolDownloadTranslateV2")
                        Case 0
                            FileName = $"【{ChineseName}】{File.FileName}"
                        Case 1
                            FileName = $"[{ChineseName}] {File.FileName}"
                        Case 2
                            FileName = $"{ChineseName}-{File.FileName}"
                        Case 3
                            FileName = $"{File.FileName}-{ChineseName}"
                        Case Else
                            FileName = File.FileName
                    End Select
                End If
                If File.ResourceType = ResourceTypes.Mod Then FileName = FileName.Replace("~", "-") '~ 会导致 Mixin 加载失败
                '地图是压缩包：不存 zip，选一个存档文件夹，解压进去之后自动把压缩包删掉
                If File.ResourceType = ResourceTypes.Map Then
                    RunInUi(
                    Sub()
                        Dim SaveFolder As String = Dialogs.SelectFolder("选择要放入的存档文件夹（saves）", False, DefaultFolder).FirstOrDefault()
                        If String.IsNullOrEmpty(SaveFolder) Then Return
                        InstallMap(File, SaveFolder)
                    End Sub)
                    Return
                End If
                '弹窗要求选择保存位置（从后台线程切回 UI 等待用户选择）
                Dim Ext As String = If(File.ResourceType = ResourceTypes.Mod,
                    If(PathUtils.GetExtension(File.FileName) = "litemod", "litemod", "jar"),
                    If(PathUtils.GetExtension(File.FileName) = "mrpack", "mrpack", "zip"))
                Dim Target As String = RunInUiWait(Function() As String
                                                       Return Dialogs.SaveFile("选择保存位置", FileName, DefaultFolder, {(Ext, Desc & "文件")})
                                                   End Function)
                If Target Is Nothing Then Return
                '下载 Mod 时检查前置：整段联网查询放在后台线程，避免卡住界面或超时后悄悄漏掉
                Dim DependencyFiles As New List(Of NetFile)
                If File.ResourceType = ResourceTypes.Mod Then
                    Try
                        '注意：ToNetFile 只有路径以 \ 结尾时才把它当文件夹，否则会当成文件名
                        Dim ModsFolder As String = PathUtils.RemoveLastPart(Target)
                        If Not ModsFolder.EndsWith("\"c) Then ModsFolder &= "\"
                        Dim TargetInstance As McInstance = FindInstanceForModsFolder(ModsFolder)
                        Dim Missing = CollectMissingDependencies(File, ModsFolder, TargetInstance)
                        Logger.Info($"前置检查：{File.Display} 声明 {File.RawDependencyIds.Count} 个，missing {If(Missing, New List(Of ResourceVersion)()).Count} 个，mods 文件夹 {ModsFolder}")
                        If Missing IsNot Nothing AndAlso Missing.Any() Then
                            Dim Lines As New List(Of String)
                            For i = 0 To Math.Min(Missing.Count, 8) - 1
                                Lines.Add("· " & Missing(i).Display)
                            Next
                            If Missing.Count > 8 Then Lines.Add($"…… 另有 {Missing.Count - 8} 个")
                            Dim Answer As Integer = RunInUiWait(
                                Function() As Integer
                                    Return MyMsgBox("当前版本缺少以下前置 Mod：" & vbCrLf & String.Join(vbCrLf, Lines) & vbCrLf & vbCrLf &
                                                    "是否一并下载这些前置？", "前置 Mod", "一起下载", "只下载本体")
                                End Function)
                            If Answer = 1 Then
                                For Each DepFile In Missing
                                    Try
                                        DependencyFiles.Add(DepFile.ToNetFile(ModsFolder, ResourceVersion.DownloadReason.Dependency))
                                    Catch ex As Exception
                                        Logger.Warn(ex, $"准备前置下载失败：{DepFile.FileName}")
                                    End Try
                                Next
                            End If
                        End If
                    Catch ex As Exception
                        Logger.Warn(ex, "检查前置 Mod 失败")
                    End Try
                End If
                '回到 UI 构造步骤加载器并开始下载
                RunInUi(
                Sub()
                    Try
                        '构造步骤加载器
                        Dim LoaderName As String = Desc & "下载：" & PathUtils.GetFileNameWithoutExtension(Target) & " "
                        If Not PathUtils.IsSame(PathUtils.RemoveLastPart(Target), DefaultFolder) Then CachedFolder(File.ResourceType) = PathUtils.RemoveLastPart(Target)
                        Dim Loaders As New List(Of LoaderBase)
                        If DependencyFiles.Any() Then
                            Loaders.Add(New LoaderDownload("下载前置 Mod", DependencyFiles) With {.ProgressWeight = 4, .Block = True})
                        End If
                        Loaders.Add(New LoaderDownload("下载文件", {
                            File.ToNetFile(Target, If(TargetResourceType = ResourceTypes.Any, ResourceVersion.DownloadReason.Dependency, ResourceVersion.DownloadReason.Standalone))
                        }) With {.ProgressWeight = 6, .Block = True})
                        '启动
                        Dim Loader As New LoaderCombo(Of Integer)(LoaderName, Loaders) With {.OnStateChanged =
                        Sub(MyLoader)
                            LoaderStateChangedHintOnly(MyLoader)
                            If MyLoader.State = LoadState.Finished AndAlso File.ResourceType = ResourceTypes.ModPack Then OpenExplorer(Target)
                        End Sub}
                        Loader.Start(1)
                        LoaderTaskbarAdd(Loader)
                        FrmMain.BtnExtraDownload.ShowRefresh()
                        FrmMain.BtnExtraDownload.Ribble()
                    Catch ex As Exception
                        Logger.Error(ex, "启动资源下载失败")
                        Hint("启动下载失败：" & ex.Message, HintType.Red)
                    End Try
                End Sub)
            Catch ex As Exception
                Logger.Error(ex, "保存资源文件失败")
            End Try
        End Sub, "Download Resource Detail Save")
    End Sub

    Private Sub BtnIntroWeb_Click(sender As Object, e As EventArgs) Handles BtnIntroWeb.Click
        OpenWebsite(Project.Website)
    End Sub
    Private Sub BtnIntroWiki_Click(sender As Object, e As EventArgs) Handles BtnIntroWiki.Click
        OpenWebsite("https://www.mcmod.cn/class/" & Project.WikiId & ".html")
    End Sub
    Private Sub BtnIntroCopy_Click(sender As Object, e As EventArgs) Handles BtnIntroCopy.Click
        ClipboardSet(ResourceItem.LabTitle.Text & ResourceItem.LabTitleRaw.Text)
    End Sub

    'Mod / 数据包 互相跳转
    Private Sub HintAlternative_Click() Handles HintAlternative.Click
        TargetResourceType = If(TargetResourceType = ResourceTypes.Mod, ResourceTypes.DataPack, ResourceTypes.Mod)
        FrmMain.PageCurrent.Additional(4) = TargetResourceType '加载器会从这里重新拿数据
        PageLoaderRestart(IsForceRestart:=True)
    End Sub

    ' ==================== 前置 Mod 检查 ====================

    ''' <summary>已经安装的 Mod 条目：文件名归一化键 + 从 jar 元数据里读到的 modId / provides。</summary>
    Private Class InstalledModEntry
        Public FileKey As String = ""
        Public MetaKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    End Class

    ''' <summary>只保留字母与数字并转小写，用来做不受连字符、下划线、空格和翻译前缀影响的比较。</summary>
    Private Shared Function NormalizeModKey(Text As String) As String
        If String.IsNullOrWhiteSpace(Text) Then Return ""
        Dim Sb As New Text.StringBuilder
        For Each C As Char In Text.ToLower
            If Char.IsLetterOrDigit(C) Then Sb.Append(C)
        Next
        Return Sb.ToString()
    End Function

    Private Shared Function IsAsciiLetter(C As Char) As Boolean
        Return (C >= "a"c AndAlso C <= "z"c) OrElse (C >= "A"c AndAlso C <= "Z"c)
    End Function

    ''' <summary>
    ''' 文件名是否就是某个 Mod 本体，而不是名字里恰好带着它的一段的其他 Mod。
    ''' 例如依赖 slug 是 create 时，不能把 create-steam-n-rails 当成已经装了 Create；
    ''' 但 architectury-13.0.8-fabric、puzzleslib-v21、fabric-api-0.92 这类都要能认出来。
    ''' </summary>
    Private Shared Function IsModFileKeyMatch(FileKey As String, Key As String) As Boolean
        If String.IsNullOrWhiteSpace(FileKey) OrElse String.IsNullOrWhiteSpace(Key) OrElse Key.Length < 3 Then Return False
        Dim Pos As Integer = 0
        Do
            Pos = FileKey.IndexOf(Key, Pos, StringComparison.OrdinalIgnoreCase)
            If Pos < 0 Then Return False
            Dim BeforeOk As Boolean = Pos = 0 OrElse Not IsAsciiLetter(FileKey(Pos - 1))
            Dim EndPos As Integer = Pos + Key.Length
            Dim AfterOk As Boolean
            If EndPos >= FileKey.Length Then
                AfterOk = True
            ElseIf Not IsAsciiLetter(FileKey(EndPos)) Then
                AfterOk = True '后面直接接版本号数字或其他分隔符
            ElseIf Char.ToLowerInvariant(FileKey(EndPos)) = "v"c AndAlso EndPos + 1 < FileKey.Length AndAlso Char.IsDigit(FileKey(EndPos + 1)) Then
                AfterOk = True 'puzzleslib-v21 这类 v 开头的版本号
            Else
                AfterOk = False '后面还接着英文字母，说明是另一个名字更长的 Mod
            End If
            If BeforeOk AndAlso AfterOk Then Return True
            Pos += 1
        Loop
    End Function

    ''' <summary>依赖工程的 slug、标题可能带有 API / Lib 之类的通用后缀，生成几组可匹配的键。</summary>
    Private Shared Function GetDependencyKeys(DepProject As ResourceProject) As List(Of String)
        Dim Keys As New List(Of String)
        Dim AddKey As Action(Of String) =
        Sub(S As String)
            Dim K As String = NormalizeModKey(S)
            If K.Length >= 3 AndAlso Not Keys.Contains(K) Then Keys.Add(K)
        End Sub
        Dim AddVariants As Action(Of String) =
        Sub(S As String)
            Dim K As String = NormalizeModKey(S)
            If K.Length < 3 Then Return
            AddKey(K)
            For Each Suffix As String In {"api", "lib", "library"}
                If K.EndsWith(Suffix) AndAlso K.Length - Suffix.Length >= 3 Then AddKey(K.Substring(0, K.Length - Suffix.Length))
            Next
        End Sub
        Try
            AddVariants(DepProject.Slug)
            AddVariants(DepProject.RawName.BeforeFirst(" (").BeforeFirst(" - "))
            If Not String.IsNullOrWhiteSpace(DepProject.TranslatedName) AndAlso DepProject.TranslatedName <> DepProject.RawName Then
                AddVariants(DepProject.TranslatedName.BeforeFirst(" (").BeforeFirst(" - "))
            End If
        Catch ex As Exception
        End Try
        Return Keys
    End Function

    ''' <summary>读取 jar 里的 modId / provides，用于识别文件名与项目 slug 不一致的前置。</summary>
    Private Shared Function ReadModMetadataKeys(FilePath As String) As HashSet(Of String)
        Dim Keys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Try
            Using Zip As IO.Compression.ZipArchive = IO.Compression.ZipFile.OpenRead(FilePath)
                For Each EntryName As String In {"fabric.mod.json", "quilt.mod.json", "META-INF/mods.toml", "META-INF/neoforge.mods.toml"}
                    Dim Entry As IO.Compression.ZipArchiveEntry = Zip.GetEntry(EntryName)
                    If Entry Is Nothing OrElse Entry.Length > 4 * 1024 * 1024 Then Continue For
                    Dim Txt As String
                    Try
                        Using Reader As New IO.StreamReader(Entry.Open())
                            Txt = Reader.ReadToEnd()
                        End Using
                    Catch ex As Exception
                        Continue For
                    End Try
                    ' fabric.mod.json / quilt.mod.json 的 "id" 与 "provides"
                    For Each M As Text.RegularExpressions.Match In Text.RegularExpressions.Regex.Matches(Txt, """id""\s*:\s*""([^""]+)""")
                        Dim K As String = NormalizeModKey(M.Groups(1).Value)
                        If K <> "" Then Keys.Add(K)
                    Next
                    ' Forge / NeoForge 的 mods.toml 与 neoforge.mods.toml
                    For Each M As Text.RegularExpressions.Match In Text.RegularExpressions.Regex.Matches(Txt, "(?i)\bmodId\s*=\s*[""']([^""']+)[""']")
                        Dim K As String = NormalizeModKey(M.Groups(1).Value)
                        If K <> "" Then Keys.Add(K)
                    Next
                    Dim Provides As Text.RegularExpressions.Match = Text.RegularExpressions.Regex.Match(Txt, """provides""\s*:\s*\[([^\]]*)\]")
                    If Provides.Success Then
                        For Each M As Text.RegularExpressions.Match In Text.RegularExpressions.Regex.Matches(Provides.Groups(1).Value, """([^""]+)""")
                            Dim K As String = NormalizeModKey(M.Groups(1).Value)
                            If K <> "" Then Keys.Add(K)
                        Next
                    End If
                Next
            End Using
        Catch ex As Exception
            '损坏的 jar 或不是 zip：忽略元数据，退回到文件名匹配
        End Try
        Return Keys
    End Function

    ''' <summary>扫描 mods 文件夹，建立「已安装 Mod」索引（只扫一次，避免每个前置都重新读盘）。</summary>
    Private Shared Function BuildInstalledModIndex(ModsFolder As String) As List(Of InstalledModEntry)
        Dim Index As New List(Of InstalledModEntry)
        Try
            If String.IsNullOrWhiteSpace(ModsFolder) OrElse Not DirectoryUtils.Exists(ModsFolder) Then Return Index
            For Each FilePath In DirectoryUtils.EnumerateFiles(ModsFolder)
                Try
                    Dim Name As String = IO.Path.GetFileName(FilePath)
                    Dim Ext As String = PathUtils.GetExtension(Name).Lower
                    If Ext <> "jar" AndAlso Ext <> "litemod" Then Continue For
                    Dim FileKey As String = NormalizeModKey(IO.Path.GetFileNameWithoutExtension(Name))
                    If FileKey = "" Then Continue For
                    Index.Add(New InstalledModEntry With {
                        .FileKey = FileKey,
                        .MetaKeys = ReadModMetadataKeys(FilePath)
                    })
                Catch ex As Exception
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, "扫描已安装 Mod 失败")
        End Try
        Return Index
    End Function

    ''' <summary>本地 mods 文件夹里是否已经装了这个前置（按 jar 元数据与文件名边界匹配）。</summary>
    Private Shared Function IsDependencyInstalled(DepProject As ResourceProject, InstalledIndex As List(Of InstalledModEntry)) As Boolean
        Try
            If InstalledIndex Is Nothing OrElse Not InstalledIndex.Any Then Return False
            Dim Keys As List(Of String) = GetDependencyKeys(DepProject)
            If Not Keys.Any Then Return False
            For Each Entry As InstalledModEntry In InstalledIndex
                For Each Key As String In Keys
                    If Entry.MetaKeys.Contains(Key) Then Return True
                    If IsModFileKeyMatch(Entry.FileKey, Key) Then Return True
                Next
            Next
        Catch ex As Exception
            Logger.Warn(ex, "检测本地前置失败")
        End Try
        Return False
    End Function

    ''' <summary>从保存目录反查它属于哪个游戏版本，用来给前置挑选对应游戏版本与加载器的文件。</summary>
    Private Function FindInstanceForModsFolder(ModsFolder As String) As McInstance
        Try
            If String.IsNullOrWhiteSpace(ModsFolder) Then Return Nothing
            Dim Normalized As String = PathUtils.RemoveSlashSuffix(ModsFolder).Replace("/", "\").ToLower
            Dim Candidates As New List(Of McInstance)
            If McInstanceSelected IsNot Nothing Then Candidates.Add(McInstanceSelected)
            Try
                For Each Inst As McInstance In McInstanceList.Values.SelectMany(Function(L) L)
                    If Inst IsNot McInstanceSelected Then Candidates.Add(Inst)
                Next
            Catch ex As Exception
            End Try
            For Each Inst As McInstance In Candidates
                Try
                    Dim PathIndie As String = Inst.PathIndie
                    If String.IsNullOrWhiteSpace(PathIndie) Then Continue For
                    Dim InstanceMods As String = PathUtils.RemoveSlashSuffix($"{PathIndie}mods").Replace("/", "\").ToLower
                    If InstanceMods = Normalized Then
                        If Not Inst.IsLoaded Then Inst.Load()
                        Return Inst
                    End If
                Catch ex As Exception
                End Try
            Next
        Catch ex As Exception
        End Try
        Return Nothing
    End Function

    ''' <summary>收集缺失的前置（会递归处理「前置的前置」），返回需要一起下载的版本列表。</summary>
    Private Function CollectMissingDependencies(File As ResourceVersion, ModsFolder As String, Optional TargetInstance As McInstance = Nothing) As List(Of ResourceVersion)
        Dim Result As New List(Of ResourceVersion)
        Dim Visited As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim InstalledIndex As List(Of InstalledModEntry) = BuildInstalledModIndex(ModsFolder)
        Dim InstanceVersion As String = Nothing
        Dim InstanceLoaders As ModLoaders = ModLoaders.None
        Try
            If TargetInstance IsNot Nothing AndAlso TargetInstance.Version IsNot Nothing Then
                InstanceVersion = TargetInstance.Version.VanillaName
                InstanceLoaders = TargetInstance.Version.ModLoaders
            End If
        Catch ex As Exception
        End Try
        Logger.Info($"前置索引：已安装候选 Mod {InstalledIndex.Count} 个" & If(InstanceVersion <> "", $"，目标实例 {InstanceVersion} / {InstanceLoaders}", "，未匹配到目标实例"))
        CollectMissingDependenciesCore(File, ModsFolder, InstalledIndex, InstanceVersion, InstanceLoaders, Result, Visited, 0)
        Return Result
    End Function

    ''' <summary>按「目标实例的版本与加载器」优先、其次按「本体支持的版本与加载器」挑选前置文件。</summary>
    Private Shared Function PickDependencyVersion(Candidates As List(Of ResourceVersion), WantVersions As List(Of String), WantLoaders As ModLoaders,
                                                 InstanceVersion As String, InstanceLoaders As ModLoaders) As ResourceVersion
        Try
            If Candidates Is Nothing OrElse Not Candidates.Any Then Return Nothing
            Dim MatchLoader As Func(Of ResourceVersion, ModLoaders, Boolean) =
                Function(V As ResourceVersion, L As ModLoaders) L = ModLoaders.None OrElse V.ModLoaders = ModLoaders.None OrElse V.ModLoaders.Flags.Intersect(L.Flags).Any()
            If Not String.IsNullOrWhiteSpace(InstanceVersion) Then
                Dim Exact As ResourceVersion = Candidates.
                    Where(Function(V) V.GameVersions IsNot Nothing AndAlso V.GameVersions.Contains(InstanceVersion)).
                    Where(Function(V) MatchLoader(V, InstanceLoaders) AndAlso MatchLoader(V, WantLoaders)).
                    OrderByDescending(Function(V) V.ReleaseDate).FirstOrDefault()
                If Exact IsNot Nothing Then Return Exact
            End If
            Return Candidates.
                Where(Function(V) WantVersions Is Nothing OrElse Not WantVersions.Any() OrElse V.GameVersions.Intersect(WantVersions).Any()).
                Where(Function(V) MatchLoader(V, WantLoaders)).
                OrderByDescending(Function(V) V.ReleaseDate).FirstOrDefault()
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Private Sub CollectMissingDependenciesCore(File As ResourceVersion, ModsFolder As String, InstalledIndex As List(Of InstalledModEntry),
                                               InstanceVersion As String, InstanceLoaders As ModLoaders,
                                               Result As List(Of ResourceVersion), Visited As HashSet(Of String), Depth As Integer)
        Try
            If File Is Nothing OrElse Depth > 3 Then Return
            '优先用版本 JSON 里原样带的 ID：Dependencies 依赖页面加载时那次额外查询，
            '那次查询失败或被限流时它就是空的，于是"检查前置"什么都不做（时灵时不灵）
            Dim DepIds As New List(Of String)
            Try
                If File.RawDependencyIds IsNot Nothing Then DepIds.AddRange(File.RawDependencyIds)
            Catch ex As Exception
            End Try
            Try
                If File.Dependencies IsNot Nothing Then DepIds.AddRange(File.Dependencies)
            Catch ex As Exception
            End Try
            DepIds = DepIds.Where(Function(X) Not String.IsNullOrWhiteSpace(X)).Distinct().ToList()
            If Not DepIds.Any Then Return
            Dim WantVersions = File.GameVersions
            Dim WantLoaders As ModLoaders = If(File.ModLoaders <> ModLoaders.None, File.ModLoaders, Project.ModLoaders)
            For Each DepId In DepIds
                If String.IsNullOrWhiteSpace(DepId) Then Continue For
                If Not Visited.Add(DepId) Then Continue For
                Dim DepProject As ResourceProject = Nothing
                Try
                    If Not ResourceProject.Cache.TryGetValue(DepId, DepProject) Then
                        DepProject = ResourceProject.FromProjectId(DepId, Project.Platform)
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, $"获取前置工程失败：{DepId}")
                    Continue For
                End Try
                If DepProject Is Nothing Then Continue For
                If IsDependencyInstalled(DepProject, InstalledIndex) Then
                    Logger.Info($"前置已存在，跳过：{DepProject.Slug}")
                    Continue For
                End If
                '挑一个适用于目标实例或当前版本 / 加载器的前置文件
                Dim DepFile As ResourceVersion = Nothing
                Try
                    Dim Candidates As List(Of ResourceVersion) = ResourceVersion.FromProjectId(DepProject.Id, DepProject.Platform, LoadDependencies:=False)
                    DepFile = PickDependencyVersion(Candidates, WantVersions, WantLoaders, InstanceVersion, InstanceLoaders)
                    If DepFile Is Nothing Then
                        Logger.Info($"前置 {DepProject.Slug} 没有匹配 {If(WantVersions Is Nothing, "", WantVersions.Join("/"))} 的版本，跳过")
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, $"获取前置版本失败：{DepProject.Slug}")
                End Try
                If DepFile Is Nothing Then Continue For
                Result.Add(DepFile)
                Logger.Info($"前置缺失，加入下载：{DepProject.Slug} → {DepFile.FileName}")
                '前置自己也可能还有前置
                CollectMissingDependenciesCore(DepFile, ModsFolder, InstalledIndex, InstanceVersion, InstanceLoaders, Result, Visited, Depth + 1)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "收集前置 Mod 失败")
        End Try
    End Sub
End Class
