Imports System.Windows.Markup

<ContentProperty("SearchTags")>
Public Class PageResource

#Region "属性"

    ''' <summary>
    ''' 用于 XAML 快速设置的 Tag 下拉框列表。
    ''' </summary>
    Public ReadOnly Property SearchTags As ItemCollection
        Get
            Return ComboSearchTag.Items
        End Get
    End Property

    ''' <summary>
    ''' 英文前后不含空格的可读资源类型名，例如 "Mod"、"整合包"。
    ''' </summary>
    Public Property TypeName As String
        Get
            Return _TypeName
        End Get
        Set(Value As String)
            If _TypeName = Value Then Return
            _TypeName = Value
            Loader.Name = $"社区资源获取：{Value}"
        End Set
    End Property
    Private _TypeName As String = ""

    ''' <summary>
    ''' 英文前后含一个空格的可读资源类型名，例如 " Mod "、"整合包"。
    ''' </summary>
    Public Property TypeNameSpaced As String
        Get
            Return _TypeNameSpaced
        End Get
        Set(Value As String)
            If _TypeNameSpaced = Value Then Return
            _TypeNameSpaced = Value
            PanAlways.Title = $"搜索{Value}"
            Load.Text = $"正在获取{Value}列表"
        End Set
    End Property
    Private _TypeNameSpaced As String = ""

    ''' <summary>
    ''' 该页面对应的资源类型。
    ''' </summary>
    Public Property PageType As ResourceTypes
        Get
            Return _Type
        End Get
        Set(Value As ResourceTypes)
            If _Type = Value Then Return
            _Type = Value
            BtnSearchInstallModPack.Visibility = If(Value = ResourceTypes.ModPack, Visibility.Visible, Visibility.Collapsed)
        End Set
    End Property
    Private _Type As ResourceTypes = -1

    ''' <summary>
    ''' 是否显示「来源」筛选。只有单一来源的资源类型（例如地图只有 CurseForge）才把它设成 False。
    ''' 隐藏时来源固定按 CurseForge 搜索，名称输入框会占满整行。
    ''' </summary>
    Public Property ShowSource As Boolean
        Get
            Return _ShowSource
        End Get
        Set(Value As Boolean)
            _ShowSource = Value
            ApplySourceVisibility()
        End Set
    End Property
    Private _ShowSource As Boolean = True

    ''' <summary>按 <see cref="ShowSource"/> 调整「来源」标签、下拉框与名称输入框的布局。</summary>
    Private Sub ApplySourceVisibility()
        Try
            If LabSource IsNot Nothing Then
                LabSource.Visibility = If(_ShowSource, Visibility.Visible, Visibility.Collapsed)
            End If
            If ComboSearchSource IsNot Nothing Then
                ComboSearchSource.Visibility = If(_ShowSource, Visibility.Visible, Visibility.Collapsed)
            End If
            If TextSearchName IsNot Nothing Then
                Grid.SetColumnSpan(TextSearchName, If(_ShowSource, 2, 5))
            End If
        Catch ex As Exception
            Logger.Warn(ex, "调整来源筛选显示失败")
        End Try
    End Sub

#End Region

#Region "加载"

    ''' <summary>
    ''' 在切换到页面时，应自动将筛选项设置为与该目标 MC 版本和加载器相同。
    ''' </summary>
    Public Shared TargetInstance As McInstance = Nothing
    ''' <summary>
    ''' 在切换到该页面时自动设置的搜索框内的内容。
    ''' </summary>
    Public Shared TargetName As String = Nothing

    '在点击 MyResourceItem 时会获取 Loader 的输入，以使资源详情页面可以应用相同的筛选项
    Public Loader As LoaderTask(Of ResourceSearcher.SearchRequest, Integer) = ResourceSearcher.GetLoader(AddressOf LoaderInput)

    Private Sub PageResource_Loaded(sender As Object, e As EventArgs) Handles Me.Loaded
        Static IsFirstLoaded As Boolean = False
        'ShowSource 是 XAML 属性，可能在控件还没建出来时就被赋值了，这里补一次
        ApplySourceVisibility()
        '不知道从 Initialized 改成 Loaded 会不会有问题，但用 Initialized 会导致初始的筛选器修改被覆盖回默认值
        If TargetInstance IsNot Nothing Then
            '设置目标
            Dim TargetVersion As String = TargetInstance.Version.VanillaName
            ResetFilter() '重置筛选器
            Dim GetTargetItemByName =
            Function(Name As String) As MyComboBoxItem
                For Each Item As MyComboBoxItem In ComboSearchLoader.Items
                    If Item.Content = Name Then Return Item
                Next
                Return ComboSearchLoader.Items(0)
            End Function
            If TargetInstance.Version.ModLoaders.HasFlagF(ModLoaders.Forge) Then
                ComboSearchLoader.SelectedItem = GetTargetItemByName("Forge")
            ElseIf TargetInstance.Version.ModLoaders.HasFlagF(ModLoaders.Fabric) Then
                ComboSearchLoader.SelectedItem = GetTargetItemByName("Fabric")
            ElseIf TargetInstance.Version.ModLoaders.HasFlagF(ModLoaders.NeoForge) Then
                ComboSearchLoader.SelectedItem = GetTargetItemByName("NeoForge")
            End If
            TargetInstance = Nothing
            If TargetName IsNot Nothing Then
                TextSearchName.Text = TargetName
                TargetName = Nothing
            End If
            '标注并优先选中「所选版本」
            UpdateSelectedVersionFilter(TargetVersion)
            '如果已经完成请求，则重新开始
            If IsFirstLoaded Then StartNewSearch()
            ScrollToHome()
        End If
        '加载器初始化
        If IsFirstLoaded Then Return
        IsFirstLoaded = True
        CType(Parent, MyPageRight).PageLoaderInit(Load, PanLoad, PanContent, PanAlways, Loader, AddressOf Load_OnFinish, AddressOf LoaderInput)
        '将最高 Drop 加入筛选
        If AllDrops IsNot Nothing AndAlso AllDrops.First > 250 Then
            Dim HighestVersion As String = McVersion.DropToVersion(AllDrops.First)
            If CType(TextSearchVersion.Items(1), MyComboBoxItem).Content.ToString <> HighestVersion Then '0 是全部
                TextSearchVersion.Items.Insert(1, New MyComboBoxItem With {.Content = HighestVersion})
            End If
        End If
    End Sub
    ''' <summary>版本筛选里「所选版本」的后缀。</summary>
    Public Const SelectedVersionSuffix As String = "（所选版本）"
    ''' <summary>版本筛选里「不限版本」的显示文本。</summary>
    Public Const AllVersionText As String = "全部"
    ''' <summary>手动输入的临时版本项标记。</summary>
    Private Const ManualVersionTag As String = "ManualVersion"

    ''' <summary>主页当前选择的实例版本（没有实例时返回空串）。</summary>
    Public Shared Function GetSelectedInstanceVersion() As String
        Try
            If McInstanceSelected Is Nothing Then Return ""
            Return McInstanceSelected.Version.VanillaName
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 把「主页当前选择的版本」加进版本筛选下拉，并标注（所选版本）后优先选中；
    ''' 比列表里原有的「当前版本」项优先级更高。
    ''' </summary>
    Private Sub UpdateSelectedVersionFilter(Optional VersionOverride As String = Nothing)
        Try
            If TextSearchVersion Is Nothing Then Return
            Dim Ver As String = If(String.IsNullOrWhiteSpace(VersionOverride), GetSelectedInstanceVersion(), VersionOverride)
            Ver = If(Ver, "").Trim()
            If Ver = "" Then Return
            '先移除旧的（所选版本）项，避免重复
            For i = TextSearchVersion.Items.Count - 1 To 1 Step -1
                Dim Old = TryCast(TextSearchVersion.Items(i), MyComboBoxItem)
                If Old IsNot Nothing AndAlso Old.Content IsNot Nothing AndAlso
                   Old.Content.ToString().EndsWithF(SelectedVersionSuffix, True) Then TextSearchVersion.Items.RemoveAt(i)
            Next
            '插到「全部」后面并选中
            Dim Selected As New MyComboBoxItem With {.Content = Ver & SelectedVersionSuffix}
            TextSearchVersion.Items.Insert(1, Selected)
            TextSearchVersion.SelectedItem = Selected
            UpdateSearchLoaderVisibility()
        Catch ex As Exception
            Logger.Warn(ex, "更新所选版本筛选项失败")
        End Try
    End Sub

    ''' <summary>移除手动输入版本时插入的临时下拉项。</summary>
    Private Sub RemoveManualVersionItem()
        If TextSearchVersion Is Nothing Then Return
        For i = TextSearchVersion.Items.Count - 1 To 0 Step -1
            Dim Item = TryCast(TextSearchVersion.Items(i), MyComboBoxItem)
            If Item IsNot Nothing AndAlso String.Equals(Item.Tag?.ToString(), ManualVersionTag) Then
                TextSearchVersion.Items.RemoveAt(i)
            End If
        Next
    End Sub

    ''' <summary>按文本选中版本筛选项；找不到对应项时插入临时项，留空或「全部」表示不限版本。</summary>
    Private Sub SelectVersionFilter(VersionText As String)
        If TextSearchVersion Is Nothing Then Return
        Dim Target As String = If(VersionText, "").Trim()
        RemoveManualVersionItem()
        If Target = "" OrElse Target = AllVersionText OrElse Target.StartsWith("全部", StringComparison.Ordinal) Then
            TextSearchVersion.SelectedIndex = 0
        Else
            Dim Matched As MyComboBoxItem = Nothing
            Dim MatchByStripped As MyComboBoxItem = Nothing
            For i = 1 To TextSearchVersion.Items.Count - 1
                Dim Item = TryCast(TextSearchVersion.Items(i), MyComboBoxItem)
                If Item Is Nothing OrElse Item.Content Is Nothing Then Continue For
                Dim ItemText As String = Item.Content.ToString()
                If String.Equals(ItemText, Target, StringComparison.OrdinalIgnoreCase) Then
                    Matched = Item
                    Exit For
                End If
                If MatchByStripped Is Nothing AndAlso
                   String.Equals(ItemText.Replace(SelectedVersionSuffix, "").Trim(), Target, StringComparison.OrdinalIgnoreCase) Then
                    MatchByStripped = Item
                End If
            Next
            If Matched Is Nothing Then Matched = MatchByStripped
            If Matched Is Nothing Then
                Matched = New MyComboBoxItem With {.Content = Target, .Tag = ManualVersionTag}
                TextSearchVersion.Items.Insert(1, Matched)
            End If
            TextSearchVersion.SelectedItem = Matched
        End If
        UpdateSearchLoaderVisibility()
    End Sub

    Private Function LoaderInput() As ResourceSearcher.SearchRequest
        Dim Request As New ResourceSearcher.SearchRequest(PageType, Storage, (Page + 1) * PAGE_SIZE)
        '去掉（所选版本）标注后再当作版本号使用
        Dim VersionText As String = If(TextSearchVersion.Text, "").Replace(SelectedVersionSuffix, "").Trim()
        Dim IsAllVersion As Boolean = VersionText = "" OrElse VersionText = AllVersionText OrElse VersionText.StartsWith("全部", StringComparison.Ordinal)
        Dim GameVersion As String = If(IsAllVersion, Nothing,
            If(VersionText.Contains(".") OrElse VersionText.Contains("w"), VersionText, Nothing))
        With Request
            .SearchText = TextSearchName.Text
            .GameVersion = GameVersion
            .Tag = ComboSearchTag.SelectedItem.Tag
            .ModLoaders = If(PageType = ResourceTypes.Mod, Val(ComboSearchLoader.SelectedItem.Tag), ModLoaders.None)
            '隐藏来源筛选的页面（地图）只有一个来源，直接按 CurseForge 搜
            .Sources = If(_ShowSource, CType(Val(ComboSearchSource.SelectedItem.Tag), ResourcePlatforms), ResourcePlatforms.CurseForge)
            .IgnoreCache = _IgnoreSearchCacheOnce
        End With
        _IgnoreSearchCacheOnce = False
        _LastRequest = Request
        Return Request
    End Function

#End Region

    ''' <summary>下一次搜索是否跳过磁盘缓存（手动刷新时置 True）。</summary>
    Private _IgnoreSearchCacheOnce As Boolean = False

    ''' <summary>手动刷新：让下一次搜索跳过磁盘缓存，真正联网拿新结果。</summary>
    Public Sub InvalidateSearchCache()
        _IgnoreSearchCacheOnce = True
    End Sub

    ''' <summary>最近一次的搜索请求（过滤条件），用于界面渲染与磁盘缓存键。</summary>
    Private _LastRequest As ResourceSearcher.SearchRequest

    Public Storage As New ResourceSearcher.SearchResult
    ''' <summary>
    ''' 每页展示的结果数量。
    ''' </summary>
    Public Const PAGE_SIZE = 40
    Public Page As Integer = 0

    '结果 UI 化
    Private Sub Load_OnFinish()
        Try
            Logger.Info($"开始可视化{TypeNameSpaced}列表，已储藏 {Storage.Results.Count} 个结果，当前在第 {Page + 1} 页")
            If _LastRequest Is Nothing Then _LastRequest = Loader.Input
            '列表项
            PanProjects.Children.Clear()
            Dim Index As Integer = Math.Min(Page * PAGE_SIZE, Storage.Results.Count - 1)
            For Each Result In Storage.Results.GetRange(Index, Math.Min(Storage.Results.Count - Index, PAGE_SIZE))
                PanProjects.Children.Add(Result.ToResourceItem(
                    ShowMcVersionDesc:=_LastRequest Is Nothing OrElse _LastRequest.GameVersion Is Nothing,
                    ShowLoaderDesc:=(_LastRequest Is Nothing OrElse _LastRequest.ModLoaders = ModLoaders.None) AndAlso (PageType = ResourceTypes.Mod OrElse PageType = ResourceTypes.ModPack)))
            Next
            '页码
            CardPages.Visibility = If(Storage.Results.Count > 40 OrElse
                                      Storage.CurseForgeOffset < Storage.CurseForgeTotal OrElse Storage.ModrinthOffset < Storage.ModrinthTotal,
                                      Visibility.Visible, Visibility.Collapsed)
            LabPage.Text = Page + 1
            BtnPageFirst.IsEnabled = Page > 1
            BtnPageFirst.Opacity = If(Page > 1, 1, 0.2)
            BtnPageLeft.IsEnabled = Page > 0
            BtnPageLeft.Opacity = If(Page > 0, 1, 0.2)
            Dim IsRightEnabled As Boolean = '由于 WPF 的未知 bug，读取到的 IsEnabled 可能是错误的值（#3319）
                Storage.Results.Count > PAGE_SIZE * (Page + 1) OrElse
                Storage.CurseForgeOffset < Storage.CurseForgeTotal OrElse Storage.ModrinthOffset < Storage.ModrinthTotal
            BtnPageRight.IsEnabled = IsRightEnabled
            BtnPageRight.Opacity = If(IsRightEnabled, 1, 0.2)
            '错误信息
            If Storage.ErrorMessage Is Nothing Then
                HintError.Visibility = Visibility.Collapsed
            Else
                HintError.Visibility = Visibility.Visible
                HintError.Text = Storage.ErrorMessage
            End If
            '强制返回顶部
            ScrollToTop()
            '把第一页结果存盘，下次启动直接铺出来
            ResourceSearcher.SaveSearchCache(_LastRequest)
        Catch ex As Exception
            Logger.Error(ex, $"可视化{TypeNameSpaced}列表出错")
        End Try
    End Sub

    '自动重试
    Private Sub Load_State(sender As Object, state As MyLoading.MyLoadingState, oldState As MyLoading.MyLoadingState) Handles Load.StateChanged
        Select Case Loader.State
            Case LoadState.Failed
                Dim ErrorMessage As String = ""
                If Loader.Error IsNot Nothing Then ErrorMessage = Loader.Error.Message
                If ErrorMessage.Contains("不是有效的 json 文件") Then
                    Logger.Warn($"下载的{TypeNameSpaced}列表 json 文件损坏，已自动重试")
                    CType(Parent, MyPageRight).PageLoaderRestart()
                End If
        End Select
    End Sub

    '切换页码
    Private Sub BtnPageFirst_Click(sender As Object, e As RoutedEventArgs) Handles BtnPageFirst.Click
        ChangePage(0)
    End Sub
    Private Sub BtnPageLeft_Click(sender As Object, e As RoutedEventArgs) Handles BtnPageLeft.Click
        ChangePage(Page - 1)
    End Sub
    Private Sub BtnPageRight_Click(sender As Object, e As RoutedEventArgs) Handles BtnPageRight.Click
        ChangePage(Page + 1)
    End Sub
    Private Sub ChangePage(NewPage As Integer)
        CardPages.IsEnabled = False
        Page = NewPage
        FrmMain.BackToTop()
        Logger.Info($"{TypeName}：切换到第 {Page + 1} 页")
        RunInThread(
        Sub()
            Thread.Sleep(100) '等待向上滚的动画结束
            RunInUi(Sub() CardPages.IsEnabled = True)
            Loader.Start()
        End Sub)
    End Sub

#Region "搜索"

    '搜索按钮
    Private Sub StartNewSearch() Handles BtnSearchRun.Click
        Page = 0
        If Loader.ShouldStart(LoaderInput()) Then Storage = New ResourceSearcher.SearchResult '避免连续搜索两次导致 ProjectStorage 引用丢失（#1311）
        Loader.Start()
    End Sub
    Private Sub EnterTrigger(sender As Object, e As KeyEventArgs) Handles TextSearchName.KeyDown, TextSearchVersion.KeyDown
        If e.Key = Key.Enter Then StartNewSearch()
    End Sub

    '重置按钮
    Private Sub ResetFilter() Handles BtnSearchReset.Click
        TextSearchName.Text = ""
        RemoveManualVersionItem()
        TextSearchVersion.SelectedIndex = 0
        ComboSearchSource.SelectedIndex = 0
        ComboSearchTag.SelectedIndex = 0
        ComboSearchLoader.SelectedIndex = 0
        UpdateSearchLoaderVisibility()
        UpdateSelectedVersionFilter()
        Loader.LastFinishedTime = 0 '要求强制重新开始
    End Sub

    '手动输入版本按键
    Private Sub BtnSearchVersionInput_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSearchVersionInput.Click
        Try
            Dim CurrentVersion As String = If(TextSearchVersion.Text, "").Replace(SelectedVersionSuffix, "").Trim()
            If CurrentVersion.StartsWith("全部", StringComparison.Ordinal) Then CurrentVersion = ""
            Dim InputVersion As String = MyMsgBoxInput("手动输入版本", "输入要筛选的游戏版本号，留空表示全部版本。", CurrentVersion,
                                                       HintText:="例如：1.20.1", Button1:="确定", Button2:="取消")
            If InputVersion Is Nothing Then Return
            SelectVersionFilter(InputVersion.Trim())
        Catch ex As Exception
            Logger.Warn(ex, "手动输入版本筛选失败")
        End Try
    End Sub

    '版本选择
    '#3067：当下拉菜单展开时，程序会被 WPF 挂起，因而无法更新 Grid 布局，所以必须延迟到下拉菜单收起后才能更新
    Private Sub TextSearchVersion_TextChanged() Handles TextSearchVersion.TextChanged
        If Not TextSearchVersion.IsDropDownOpen Then UpdateSearchLoaderVisibility()
    End Sub
    Private Sub UpdateSearchLoaderVisibility() Handles TextSearchVersion.DropDownClosed, TextSearchVersion.SelectionChanged
        If ComboSearchLoader Is Nothing OrElse TextSearchVersion Is Nothing Then Return
        If TextSearchVersion.IsDropDownOpen Then Return
        Dim VersionText As String = TextSearchVersion.Text
        If PageType = ResourceTypes.Mod AndAlso (VersionText.Contains(".") OrElse VersionText.Contains("w")) Then
            ComboSearchLoader.Visibility = Visibility.Visible
            Grid.SetColumnSpan(TextSearchVersion, 1)
        Else
            ComboSearchLoader.Visibility = Visibility.Collapsed
            Grid.SetColumnSpan(TextSearchVersion, 2)
            ComboSearchLoader.SelectedIndex = 0
        End If
    End Sub

#End Region

    '安装已有整合包按钮
    Private Sub BtnSearchInstallModPack_Click(sender As Object, e As EventArgs) Handles BtnSearchInstallModPack.Click
        ModpackInstall()
    End Sub

End Class
