Imports System.Windows.Controls.Primitives
Imports System.Windows.Media.Animation

''' <summary>
''' 工具箱 · 指令查询：上半部分是「指令台」（输入指令、按参数逐步补全，候选来自当前实例的完整 ID 表），
''' 下半部分是指令列表（可搜索、按分类筛选，点一条就把它的固定前缀填进指令台）。
''' </summary>
Public Class PageCommandQuery

    ''' <summary>「全部」分类的显示名。</summary>
    Private Const CatAll As String = "全部"
    ''' <summary>候选面板一次最多渲染多少行（剩下的靠继续输入缩小范围）。</summary>
    Private Const CandLimit As Integer = 40
    ''' <summary>最近使用最多保留多少条。</summary>
    Private Const HistoryLimit As Integer = 40

    Private ReadOnly MonoFont As New FontFamily("Consolas")

    '=== 列表 ===
    Private CurCat As String = CatAll
    Private CurQuery As String = ""
    Private IsBuilt As Boolean = False
    Private ReadOnly Cards As New List(Of Border)
    Private ReadOnly CardCommand As New Dictionary(Of Border, McCommand)
    Private ReadOnly CatButtons As New List(Of Button)
    Private FilterTimer As Windows.Threading.DispatcherTimer = Nothing

    '=== 卡片分批构建 ===
    ''' <summary>首屏先建多少张：建得够铺满第一屏就行，剩下的等界面空闲再补。</summary>
    Private Const FirstCardChunk As Integer = 12
    ''' <summary>之后每次空闲补多少张。</summary>
    Private Const CardChunkSize As Integer = 10
    ''' <summary>还没做成卡片的指令（按原始顺序）。</summary>
    Private ReadOnly PendingCards As New List(Of McCommand)
    Private PendingCursor As Integer = 0
    Private CardBuildQueued As Boolean = False
    ''' <summary>这批卡片是按哪个版本建的语法：中途切版本也不会出现「一半新写法一半老写法」。</summary>
    Private CardBuildVersionName As String = ""

    Private ReadOnly Property HasPendingCards As Boolean
        Get
            Return PendingCursor < PendingCards.Count
        End Get
    End Property

    '=== 画刷缓存 ===
    ''' <summary>FindResource 会顺着资源树找，建几百张卡片时是几千次调用；这里按 key 缓存一份。</summary>
    Private ReadOnly BrushCache As New Dictionary(Of String, Brush)

    '=== 指令台 ===
    Private Ctx As FillContext = Nothing
    Private Cands As New List(Of FillCandidate)
    Private CandIndex As Integer = 0
    Private ReadOnly CandRows As New List(Of Border)
    Private SuppressConsole As Boolean = False
    Private ConsoleTimer As Windows.Threading.DispatcherTimer = Nothing
    Private ReadOnly History As New List(Of String)

    Private ReadOnly Property HistoryFile As String
        Get
            Return Paths.Base & "YQL\Cache\CommandHistory.json"
        End Get
    End Property

    Private Sub PageCommandQuery_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        If Not IsBuilt Then
            IsBuilt = True
            BrushCache.Clear()
            '顺序有讲究：先把版本定下来（它决定列出哪些指令、用哪套写法），
            '再建卡片，最后建候选池——否则池子建的时候卡片还不存在，会筛出空列表。
            LoadVersion()
            BuildChips()
            BuildCards()
            RebuildPool()
            AddHandler PanSearch.TextChanged, Sub() QueueFilter()
            AddHandler TxtCmd.TextChanged, Sub() QueueConsole()
            AddHandler TxtCmd.PreviewKeyDown, AddressOf TxtCmd_PreviewKeyDown
            AddHandler BtnCopyCmd.Click, Sub() CopyCommand()
            AddHandler BtnClearCmd.Click, Sub() ClearConsole()
            ApplyChipVisual()
            LoadHistory()
            RenderRecent()
            UpdateArgHint()
            ModCommandRegistry.EnsureLoadedAsync(
                Sub()
                    Try
                        LabConsoleState.Text = $"输入指令，↑↓ 选候选，Tab / Enter 填入 · 候选表：{ModCommandRegistry.SourceText}"
                    Catch
                    End Try
                    UpdateArgHint()
                    '候选表就绪后，若用户已经在输入，补一次候选
                    If Not String.IsNullOrWhiteSpace(TxtCmd.Text) Then RefreshConsole()
                End Sub)
        End If
        ApplyFilter(False)
        RefreshConsole()
    End Sub

    '===============================
    '  进入动画
    '===============================

    ''' <summary>
    ''' 进入动画：指令台先浮现，随后搜索框、分类、前几张指令卡依次进场。
    ''' </summary>
    Public Overrides Sub TriggerEnterAnimation(ParamArray Elements As FrameworkElement())
        For Each El In Elements
            If El IsNot Nothing Then El.Visibility = Visibility.Visible
        Next
        Dim Anims As New List(Of AniData)
        Dim Delay As Integer = 0
        For Each Blk In {PanConsole, PanSearch, PanCats}
            If Blk Is Nothing Then Continue For
            Blk.Opacity = 0
            Blk.RenderTransform = New TranslateTransform(0, 14)
            Anims.Add(AaOpacity(Blk, 1, 220, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
            Anims.Add(AaTranslateY(Blk, -14, 320, Delay, New AniEaseOutFluent(AniEasePower.Middle)))
            Delay += 50
        Next
        Dim Idx As Integer = 0
        For Each Card In Cards
            If Card Is Nothing OrElse Card.Visibility <> Visibility.Visible Then Continue For
            If Idx < 8 Then
                Card.Opacity = 0
                Card.RenderTransform = New TranslateTransform(0, 14)
                Anims.Add(AaOpacity(Card, 1, 220, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Card, -14, 320, Delay, New AniEaseOutFluent(AniEasePower.Middle)))
                Delay += 26
            Else
                Card.Opacity = 1
                Card.RenderTransform = Nothing
            End If
            Idx += 1
        Next
        AniStart(Anims.ToArray(), "CommandQuery Enter")
    End Sub

    '===============================
    '  目标版本（写法与可用指令都由它决定）
    '===============================

    ''' <summary>版本下拉里每个按钮对应的下标，用来做高亮。</summary>
    Private ReadOnly VersionButtons As New List(Of Button)
    ''' <summary>当前选中的版本在 ModCommand.VersionNames 里的下标。</summary>
    Private VersionIndex As Integer = 0

    ''' <summary>
    ''' 初始化版本下拉。
    ''' <para/>优先级：上次手动选的版本 → 当前实例版本 → 列表第一项。
    ''' 用户选过就记住，下次进页面还是那个版本（指令查询是查资料的地方，
    ''' 用户可能一直在给某个固定版本写指令，不该被实例切来切去）。
    ''' </summary>
    Private Sub LoadVersion()
        BuildVersionList()
        Dim DefaultIndex As Integer = 0
        Try
            Dim Saved As String = Settings.Get(Of String)("CommandTargetVersion")
            Dim SavedIndex As Integer = ModCommand.IndexOfVersionName(Saved)
            If SavedIndex >= 0 Then
                DefaultIndex = SavedIndex
            Else
                Dim V As Version = ModCommandFill.CurrentVanilla()
                If V IsNot Nothing Then
                    Dim Hit As Integer = ModCommand.NearestVersionIndex(V)
                    If Hit >= 0 Then DefaultIndex = Hit
                End If
            End If
        Catch ex As Exception
            DefaultIndex = 0
        End Try
        ApplyVersion(DefaultIndex, False)
    End Sub

    ''' <summary>生成版本按钮（新 → 旧，与 ModCommand.VersionNames 同序）。</summary>
    Private Sub BuildVersionList()
        If PanVerList Is Nothing Then Return
        PanVerList.Children.Clear()
        VersionButtons.Clear()
        For I As Integer = 0 To ModCommand.VersionNames.Count - 1
            Dim Index As Integer = I
            Dim Btn As New Button With {
                .Style = TryCast(FindResource("BtnGhost"), Style),
                .Height = 30,
                .Content = "Java 版 " & ModCommand.VersionNames(I),
                .FontSize = 12.5,
                .HorizontalContentAlignment = HorizontalAlignment.Left,
                .Padding = New Thickness(10, 0, 10, 0)
            }
            AddHandler Btn.Click, Sub(Sender As Object, E As RoutedEventArgs) SelectVersion(Index)
            PanVerList.Children.Add(Btn)
            VersionButtons.Add(Btn)
        Next
        HighlightVersion()
    End Sub

    Private Sub HighlightVersion()
        For I As Integer = 0 To VersionButtons.Count - 1
            If I = VersionIndex Then
                VersionButtons(I).FontWeight = FontWeights.SemiBold
                VersionButtons(I).Foreground = TryCast(FindResource("ColorBrush3"), Brush)
            Else
                VersionButtons(I).FontWeight = FontWeights.Normal
                VersionButtons(I).Foreground = TryCast(FindResource("BrushText1"), Brush)
            End If
        Next
    End Sub

    Private Sub SelectVersion(Index As Integer)
        If Index < 0 OrElse Index >= ModCommand.VersionNames.Count Then Return
        PopVersion.IsOpen = False
        If Index = VersionIndex Then Return
        ApplyVersion(Index, True)
    End Sub

    ''' <summary>
    ''' 切到某个版本：更新标签、把目标版本交给补全引擎、重刷指令卡片与候选。
    ''' <paramref name="Rebuild"/> 为 False 时只做初始化（页面还没建完，不重刷界面）。
    ''' </summary>
    Private Sub ApplyVersion(Index As Integer, Rebuild As Boolean)
        If Index < 0 OrElse Index >= ModCommand.VersionNames.Count Then Return
        VersionIndex = Index
        Dim Name As String = ModCommand.VersionNames(Index)
        Dim Ver As Version = ModCommand.ParseVersion(Name)
        ModCommandFill.SetTargetVersion(Ver)
        If LabVersion IsNot Nothing Then LabVersion.Text = "Java 版 " & Name
        HighlightVersion()
        Settings.Set("CommandTargetVersion", Name)
        If Not Rebuild Then Return
        '版本变了：可用的指令、语法、NBT 写法全变了，卡片和候选都要重来
        ApplyCommandVersionFilter()
        RefreshConsole()
        UpdateArgHint()
    End Sub

    Private Sub BtnVersion_Click(sender As Object, e As RoutedEventArgs) Handles BtnVersion.Click
        TogglePopup(PopVersion)
    End Sub

    '版本下拉入场：轻缩放 + 上浮淡入（与种子地图页一致）
    Private Sub PopVersion_Opened(sender As Object, e As EventArgs) Handles PopVersion.Opened
        If PanVersionCard Is Nothing Then Return
        PanVersionCard.RenderTransformOrigin = New Point(0.5, 0)
        PanVersionCard.RenderTransform = New ScaleTransform(0.96, 0.96)
        PanVersionCard.Opacity = 0
        AniStart({
            AaOpacity(PanVersionCard, 1, 110),
            AaScaleTransform(PanVersionCard, 0.04, 200, , New AniEaseOutBack(AniEasePower.Weak))
        }, "CommandQuery VersionPop", True)
    End Sub

    ''' <summary>开关弹出菜单：已展开则收起；刚刚因为这次点击被关掉的，不再重新展开。</summary>
    Private Sub TogglePopup(P As Popup)
        If P Is Nothing Then Return
        Dim T As Long = 0
        If PopClosedTick.TryGetValue(P, T) AndAlso CLng(Environment.TickCount) - T < 250 Then Return
        If P.IsOpen Then
            P.IsOpen = False
            Return
        End If
        P.IsOpen = True
        PopClosedTick(P) = 0
    End Sub

    Private ReadOnly PopClosedTick As New Dictionary(Of Popup, Long)

    Private Sub PopVersion_Closed(sender As Object, e As EventArgs) Handles PopVersion.Closed
        PopClosedTick(PopVersion) = CLng(Environment.TickCount)
    End Sub

    '===============================
    '  指令台：输入与候选
    '===============================

    Private Sub QueueConsole()
        If SuppressConsole Then Return
        If ConsoleTimer Is Nothing Then
            ConsoleTimer = New Windows.Threading.DispatcherTimer With {.Interval = New TimeSpan(0, 0, 0, 0, 90)}
            AddHandler ConsoleTimer.Tick,
                Sub(Sender As Object, E As EventArgs)
                    ConsoleTimer.Stop()
                    RefreshConsole()
                End Sub
        End If
        ConsoleTimer.Stop()
        ConsoleTimer.Start()
    End Sub

    Private Sub RefreshConsole()
        Try
            Ctx = ModCommandFill.Locate(TxtCmd.Text)
            Dim Typed As String = If(Ctx Is Nothing, "", If(Ctx.Typed, ""))
            '空输入时不弹候选，避免一进页面就铺满一大片列表
            If String.IsNullOrWhiteSpace(TxtCmd.Text) Then
                Cands.Clear()
            Else
                Cands = ModCommandFill.GetCandidates(Ctx, Typed)
            End If
            If CandIndex >= Cands.Count Then CandIndex = Math.Max(0, Cands.Count - 1)
            If CandIndex < 0 Then CandIndex = 0
            RenderCandidates()
            UpdateArgHint()
        Catch ex As Exception
            Logger.Warn(ex, "刷新指令台候选失败")
        End Try
    End Sub

    Private Sub UpdateArgHint()
        If String.IsNullOrWhiteSpace(TxtCmd.Text) Then
            LabArgHint.Text = "先输入指令名，例如 give、tp、time；也可以点下面任意一条指令把前缀填进来。"
            Return
        End If
        If Ctx Is Nothing OrElse Ctx.Command Is Nothing Then
            LabArgHint.Text = "还没有匹配到指令，继续输入，或从下面列表里点一条。"
            Return
        End If
        Dim Warn As String = ModCommandFill.Validate(TxtCmd.Text, Ctx)
        Dim Head As String
        If Ctx.SlotIndex < 0 Then
            Head = $"「{Ctx.Command.Name}」的参数已经填完了，可以直接复制。"
        ElseIf Ctx.InSelector AndAlso Ctx.Kind = FillKind.SelectorKey Then
            Head = "选择要加的选择器条件（type= / distance= / limit= / gamemode= …）"
        ElseIf Ctx.InSelector Then
            Head = $"正在填选择器条件「{Ctx.ArgName}」的值；填完可以选「结束」闭合，或选「继续加条件」"
        ElseIf Ctx.Kind = FillKind.Nbt Then
            Select Case Ctx.NbtStep
                Case NbtStep.Key
                    Head = If(Ctx.NbtComponent,
                              "选择要添加的组件（[] 组件写法 · 1.20.5+）",
                              "选择要添加的属性（{} 旧版写法 · 1.20.4 及更早）") &
                           $"　当前按 Java 版 {ModCommandFill.TargetVersionName} 补全"
                Case NbtStep.EnchId
                    Head = "选择附魔 —— 选完还能接着选等级"
                Case NbtStep.EnchLevel
                    Head = "选择附魔等级（1 = I 级，2 = II 级…）"
                Case NbtStep.More
                    Head = "选「继续添加」接着加下一个，或选「结束」把括号补齐"
                Case NbtStep.Close
                    Head = "补上右花括号收尾"
                Case Else
                    Head = "NBT：也可以自己接着写"
            End Select
        ElseIf Ctx.Kind = FillKind.Literal Then
            Dim Options As String = ""
            For Each Cand In Cands
                If Options.Length < 60 Then Options &= If(Options.Length = 0, "", " / ") & Cand.Value
            Next
            Head = $"「{Ctx.Command.Name}」下一步要选：{Options}"
        Else
            Dim Desc As String = ""
            Ctx.Command.Args.TryGetValue(Ctx.ArgName, Desc)
            If String.IsNullOrWhiteSpace(Desc) Then Desc = "没有更多说明"
            Head = $"现在该填：{Ctx.ArgName} —— {Desc}"
        End If
        If Warn.Length > 0 Then Head = "⚠ " & Warn & "　" & Head
        LabArgHint.Text = Head
    End Sub

    ''' <summary>
    ''' 候选行控件池：行数变化时只增不减，多余的行隐藏起来复用。
    ''' <para/>以前候选条数一变就把整个候选面板清空重建（最多 40 行 × 一套 Grid + 两个 TextBlock），
    ''' 打字时几乎每个按键都会触发一次重建，这是指令台输入卡顿的另一半原因。
    ''' </summary>
    Private ReadOnly CandRowTitle As New List(Of TextBlock)
    Private ReadOnly CandRowSub As New List(Of TextBlock)

    ''' <summary>把候选行控件补齐到 <paramref name="Count"/> 行（只建一次）。</summary>
    Private Sub EnsureCandidateRows(Count As Integer)
        If CandRows.Count >= Count Then Return
        For I As Integer = CandRows.Count To Count - 1
            Dim Row As New Border With {.Style = TryCast(FindResource("CandRow"), Style), .Visibility = Visibility.Collapsed}
            Dim G As New Grid()
            G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            Dim Title As New TextBlock With {
                .FontSize = 12.5,
                .Foreground = GetBrush("BrushText1"),
                .TextTrimming = TextTrimming.CharacterEllipsis,
                .VerticalAlignment = VerticalAlignment.Center
            }
            G.Children.Add(Title)
            Dim SubText As New TextBlock With {
                .FontSize = 11,
                .Foreground = GetBrush("BrushText3"),
                .Margin = New Thickness(14, 0, 0, 0),
                .TextTrimming = TextTrimming.CharacterEllipsis,
                .VerticalAlignment = VerticalAlignment.Center,
                .Visibility = Visibility.Collapsed
            }
            Grid.SetColumn(SubText, 1)
            G.Children.Add(SubText)
            Row.Child = G
            Dim Idx As Integer = I
            AddHandler Row.MouseLeftButtonUp,
                Sub(Sender As Object, E As MouseButtonEventArgs)
                    CandIndex = Idx
                    ApplyCandidate(Idx)
                End Sub
            AddHandler Row.MouseEnter,
                Sub()
                    CandIndex = Idx
                    HighlightCandidates()
                End Sub
            CandRows.Add(Row)
            CandRowTitle.Add(Title)
            CandRowSub.Add(SubText)
            PanCandList.Children.Add(Row)
        Next
    End Sub

    Private Sub RenderCandidates()
        Dim WasOpen As Boolean = PanCand.Visibility = Visibility.Visible
        If Cands.Count = 0 Then
            For Each Row In CandRows
                Row.Visibility = Visibility.Collapsed
            Next
            PanCand.Visibility = Visibility.Collapsed
            Return
        End If
        Dim Show As Integer = Math.Min(Cands.Count, CandLimit)
        EnsureCandidateRows(CandLimit)
        '刷新文字并摆好可见行：行控件全部复用，不再随条数变化反复重建
        For I As Integer = 0 To CandRows.Count - 1
            Dim Row As Border = CandRows(I)
            If I >= Show Then
                If Row.Visibility <> Visibility.Collapsed Then Row.Visibility = Visibility.Collapsed
                Continue For
            End If
            Dim Cand As FillCandidate = Cands(I)
            If CandRowTitle(I).Text <> Cand.Title Then CandRowTitle(I).Text = Cand.Title
            If String.IsNullOrEmpty(Cand.SubText) Then
                CandRowSub(I).Visibility = Visibility.Collapsed
                If CandRowSub(I).Text.Length > 0 Then CandRowSub(I).Text = ""
            Else
                If CandRowSub(I).Text <> Cand.SubText Then CandRowSub(I).Text = Cand.SubText
                CandRowSub(I).Visibility = Visibility.Visible
            End If
            If Row.Visibility <> Visibility.Visible Then Row.Visibility = Visibility.Visible
        Next
        If Cands.Count >= ModCommandFill.MaxCandidateHits Then
            '结果被引擎封顶了，说明还有很多没列出来的，提示别让用户以为只有这么多
            LabCandHead.Text = $"候选 {Cands.Count}+ 项 · 显示前 {Show} 项，继续输入可缩小范围"
        ElseIf Cands.Count > Show Then
            LabCandHead.Text = $"候选 {Cands.Count} 项 · 显示前 {Show} 项，继续输入可缩小范围"
        Else
            LabCandHead.Text = $"候选 {Cands.Count} 项"
        End If
        PanCand.Visibility = Visibility.Visible
        HighlightCandidates()
        If Not WasOpen Then
            PanCand.Opacity = 0
            PanCand.RenderTransform = New TranslateTransform(0, -6)
            AniStart({
                AaOpacity(PanCand, 1, 150, , New AniEaseOutFluent(AniEasePower.Weak)),
                AaTranslateY(PanCand, 6, 190, , New AniEaseOutFluent(AniEasePower.Middle))
            }, "CommandQuery Cand")
        Else
            PanCand.Opacity = 1
            PanCand.RenderTransform = Nothing
        End If
    End Sub

    Private Sub HighlightCandidates()
        For I As Integer = 0 To CandRows.Count - 1
            Dim Row As Border = CandRows(I)
            If Row.Visibility <> Visibility.Visible Then Continue For
            If I = CandIndex Then
                If Not Row.Background Is BrushAccentSoftValue Then Row.Background = GetBrush("BrushAccentSoft")
            Else
                If Not Row.Background Is Brushes.Transparent Then Row.Background = Brushes.Transparent
            End If
        Next
    End Sub

    ''' <summary>键盘选择时把选中行滚进可见范围。</summary>
    Private Sub EnsureCandidateVisible()
        If CandIndex < 0 OrElse CandIndex >= CandRows.Count Then Return
        Try
            Dim Row As Border = CandRows(CandIndex)
            Dim Y As Double = Row.TransformToAncestor(PanCandList).Transform(New Point(0, 0)).Y
            Dim H As Double = Row.ActualHeight
            Dim Top As Double = PanCandScroll.VerticalOffset
            Dim ViewH As Double = PanCandScroll.ViewportHeight
            If Y < Top Then
                PanCandScroll.ScrollToVerticalOffset(Math.Max(0, Y - 4))
            ElseIf Y + H > Top + ViewH Then
                PanCandScroll.ScrollToVerticalOffset(Y + H - ViewH + 4)
            End If
        Catch
        End Try
    End Sub

    Private Sub ApplyCandidate(Idx As Integer)
        If Ctx Is Nothing OrElse Idx < 0 OrElse Idx >= Cands.Count Then Return
        Dim Cand As FillCandidate = Cands(Idx)
        '「结束」「继续加条件」「加入 NBT 内容」这类结构性候选只追加，不能覆盖已经填好的值
        Dim NewText As String = ModCommandFill.ApplyCandidate(Ctx, Cand.Value, Cand.AppendOnly, Cand.MergeSpaceBefore)
        SuppressConsole = True
        TxtCmd.Text = NewText
        SuppressConsole = False
        TxtCmd.CaretIndex = TxtCmd.Text.Length
        TxtCmd.Focus()
        CandIndex = 0
        RefreshConsole()
    End Sub

    Private Sub TxtCmd_PreviewKeyDown(Sender As Object, E As KeyEventArgs)
        Try
            If PanCand.Visibility = Visibility.Visible AndAlso Cands.Count > 0 Then
                Select Case E.Key
                    Case Key.Down
                        CandIndex = Math.Min(Cands.Count - 1, CandIndex + 1)
                        HighlightCandidates()
                        EnsureCandidateVisible()
                        E.Handled = True
                        Return
                    Case Key.Up
                        CandIndex = Math.Max(0, CandIndex - 1)
                        HighlightCandidates()
                        EnsureCandidateVisible()
                        E.Handled = True
                        Return
                    Case Key.Tab, Key.Enter
                        ApplyCandidate(CandIndex)
                        E.Handled = True
                        Return
                    Case Key.Escape
                        PanCand.Visibility = Visibility.Collapsed
                        E.Handled = True
                        Return
                End Select
            End If
            If E.Key = Key.Enter Then
                '没有候选可填时，回车表示「这条写完了」：记进最近使用
                Dim Text As String = GetFullCommand()
                If Text.Length > 1 Then
                    PushHistory(Text)
                    LabConsoleState.Text = "已记入最近使用"
                End If
                E.Handled = True
            End If
        Catch ex As Exception
            Logger.Warn(ex, "指令台按键处理失败")
        End Try
    End Sub

    Private Function GetFullCommand() As String
        Dim Text As String = If(TxtCmd.Text, "").Trim()
        If Text.Length = 0 Then Return ""
        Return "/" & Text
    End Function

    Private Sub CopyCommand()
        Dim Text As String = GetFullCommand()
        If Text.Length = 0 Then Return
        ClipboardSet(Text)
        PushHistory(Text)
    End Sub

    Private Sub ClearConsole()
        SuppressConsole = True
        TxtCmd.Text = ""
        SuppressConsole = False
        TxtCmd.Focus()
        CandIndex = 0
        Cands.Clear()
        PanCand.Visibility = Visibility.Collapsed
        Ctx = Nothing
        UpdateArgHint()
    End Sub

    ''' <summary>点指令卡片：把它的固定前缀填进指令台，并立刻给出第一个参数的候选。</summary>
    Private Sub FillConsoleFromCommand(Cmd As McCommand)
        If Cmd Is Nothing Then Return
        SuppressConsole = True
        TxtCmd.Text = Cmd.Name & " "
        SuppressConsole = False
        TxtCmd.CaretIndex = TxtCmd.Text.Length
        TxtCmd.Focus()
        CandIndex = 0
        RefreshConsole()
        '指令台卡片闪一下，提示内容填到哪儿了
        PanInput.BorderBrush = GetBrush("ColorBrush4")
        AniStart(AaCode(Sub()
                            Try
                                PanInput.ClearValue(Border.BorderBrushProperty)
                            Catch
                            End Try
                        End Sub, 420), "CommandQuery Fill Flash")
    End Sub

    '===============================
    '  最近使用
    '===============================

    Private Sub LoadHistory()
        Try
            RunInNewThread(
            Sub()
                Try
                    If Not FileUtils.Exists(HistoryFile) Then Return
                    Dim Json = FileUtils.ReadAsString(HistoryFile).DeserializeJson()
                    If Json Is Nothing Then Return
                    Dim Arr = Json("Commands")
                    If Arr Is Nothing Then Return
                    Dim Loaded As New List(Of String)
                    For Each Node In Arr
                        Dim S As String = Node.ToString()
                        If Not String.IsNullOrWhiteSpace(S) Then Loaded.Add(S)
                    Next
                    RunInUi(
                    Sub()
                        History.Clear()
                        For Each S In Loaded
                            If History.Count >= HistoryLimit Then Exit For
                            '去重不区分大小写，和 PushHistory 保持一致
                            Dim Dup As Boolean = False
                            For Each Old In History
                                If String.Equals(Old, S, StringComparison.OrdinalIgnoreCase) Then Dup = True : Exit For
                            Next
                            If Not Dup Then History.Add(S)
                        Next
                        RenderRecent()
                    End Sub)
                Catch ex As Exception
                    Logger.Warn(ex, "读取指令历史失败")
                End Try
            End Sub, "Command History Load")
        Catch ex As Exception
            Logger.Warn(ex, "读取指令历史失败")
        End Try
    End Sub

    ''' <summary>
    ''' 保存历史。连续快速操作（连着复制几条）会启动多个后台写线程，
    ''' 它们可能同时写同一个文件，把 JSON 写坏；这里用一把锁串起来。
    ''' </summary>
    Private Shared ReadOnly HistorySaveLock As New Object

    Private Sub SaveHistory()
        Try
            Dim Snapshot As New List(Of String)(History)
            RunInNewThread(
            Sub()
                SyncLock HistorySaveLock
                    Try
                        DirectoryUtils.Create(IO.Path.GetDirectoryName(HistoryFile))
                        Dim Arr As New JArray()
                        For Each S In Snapshot
                            Arr.Add(S)
                        Next
                        Dim Json As New JObject From {{"Commands", Arr}}
                        '先写临时文件再替换，避免写到一半被读到半截 JSON
                        Dim Temp As String = HistoryFile & ".tmp"
                        FileUtils.Write(Temp, Json.ToString(Newtonsoft.Json.Formatting.None))
                        If FileUtils.Exists(HistoryFile) Then IO.File.Delete(HistoryFile)
                        IO.File.Move(Temp, HistoryFile)
                    Catch ex As Exception
                        Logger.Warn(ex, "保存指令历史失败")
                    End Try
                End SyncLock
            End Sub, "Command History Save")
        Catch ex As Exception
            Logger.Warn(ex, "保存指令历史失败")
        End Try
    End Sub

    Private Sub PushHistory(Text As String)
        If String.IsNullOrWhiteSpace(Text) Then Return
        '去重时不区分大小写：/Give 和 /give 是同一条，不该各占一格
        For I As Integer = History.Count - 1 To 0 Step -1
            If String.Equals(History(I), Text, StringComparison.OrdinalIgnoreCase) Then History.RemoveAt(I)
        Next
        History.Insert(0, Text)
        While History.Count > HistoryLimit
            History.RemoveAt(History.Count - 1)
        End While
        RenderRecent()
        SaveHistory()
    End Sub

    Private Sub RenderRecent()
        If PanRecent Is Nothing Then Return
        PanRecent.Children.Clear()
        If History.Count = 0 Then
            PanRecent.Children.Add(New TextBlock With {
                .Text = "最近使用：还没有记录",
                .FontSize = 11,
                .Foreground = GetBrush("BrushText3"),
                .VerticalAlignment = VerticalAlignment.Center
            })
            Return
        End If
        PanRecent.Children.Add(New TextBlock With {
            .Text = "最近使用",
            .FontSize = 11,
            .Foreground = GetBrush("BrushText3"),
            .Margin = New Thickness(0, 0, 8, 0),
            .VerticalAlignment = VerticalAlignment.Center
        })
        Dim Count As Integer = 0
        For Each S In History
            If Count >= 6 Then Exit For
            Dim Btn As New MyTextButton With {
                .Content = TrimCommandForChip(S),
                .FontSize = 11,
                .Margin = New Thickness(0, 0, 12, 0),
                .VerticalAlignment = VerticalAlignment.Center,
                .Cursor = Cursors.Hand
            }
            ToolTipService.SetToolTip(Btn, S)
            Dim Text As String = S
            AddHandler Btn.Click,
                Sub()
                    SuppressConsole = True
                    TxtCmd.Text = Text.TrimStart("/"c)
                    SuppressConsole = False
                    TxtCmd.CaretIndex = TxtCmd.Text.Length
                    TxtCmd.Focus()
                    CandIndex = 0
                    RefreshConsole()
                End Sub
            PanRecent.Children.Add(Btn)
            Count += 1
        Next
    End Sub

    Private Shared Function TrimCommandForChip(Text As String) As String
        If Text.Length <= 26 Then Return Text
        Return Text.Substring(0, 24) & "…"
    End Function

    '===============================
    '  分类胶囊
    '===============================

    Private Sub BuildChips()
        For Each Cat In ModCommand.Categories
            Dim B As New Button With {
                .Style = TryCast(FindResource("CatChip"), Style),
                .Content = Cat,
                .Tag = Cat
            }
            If CatButtons.Count = 0 Then B.Margin = New Thickness(0, 6, 0, 0)
            AddHandler B.Click,
                Sub(Sender As Object, E As RoutedEventArgs)
                    If CurCat = Cat Then Return
                    CurCat = Cat
                    ApplyChipVisual()
                    ApplyFilter(True)
                End Sub
            CatButtons.Add(B)
            PanCats.Children.Add(B)
        Next
    End Sub

    Private Sub ApplyChipVisual()
        For I As Integer = 0 To CatButtons.Count - 1
            Dim B As Button = CatButtons(I)
            If CStr(B.Tag) = CurCat Then
                B.Background = GetBrush("BrushAccentSoft")
                B.Foreground = GetBrush("ColorBrush3")
            Else
                B.Background = Brushes.Transparent
                B.Foreground = GetBrush("BrushText2")
            End If
        Next
    End Sub

    '===============================
    '  指令卡片
    '===============================

    ''' <summary>
    ''' 建指令卡片。整个启动器生命周期只做一次，但分两段：
    ''' <para/>① 先建首屏够用的一小批，页面立刻能用；
    ''' <para/>② 剩下的在 Dispatcher 空闲优先级里每批十来张补齐。
    ''' <para/>以前是在 Loaded 里把两百多张（每张十几个控件、还有语法胶囊和悬浮说明）
    ''' 一次建完，进页面会明显卡住一下——这也是「工具箱点开先顿一下」的来源。
    ''' </summary>
    Private Sub BuildCards()
        PendingCards.Clear()
        PendingCursor = 0
        For Each C In ModCommand.Commands
            PendingCards.Add(C)
        Next
        '语法按首次建卡时的版本定下来，避免分批构建期间切版本导致写法混用
        CardBuildVersionName = ModCommandFill.TargetVersionName
        BuildCardChunk(FirstCardChunk)
        '按当前版本筛出可用指令（1.13 删掉的旧指令、1.14 才有的新指令）
        ApplyCommandVersionFilter()
        QueuePendingCardBuild()
    End Sub

    ''' <summary>把剩下的卡片排到空闲时候补，一次补一小批，中间让渲染和动画插进来。</summary>
    Private Sub QueuePendingCardBuild()
        If Not HasPendingCards OrElse CardBuildQueued Then Return
        CardBuildQueued = True
        Dispatcher.BeginInvoke(New Action(AddressOf BuildPendingCardBatch), Windows.Threading.DispatcherPriority.Background)
    End Sub

    Private Sub BuildPendingCardBatch()
        CardBuildQueued = False
        If Not HasPendingCards Then Return
        Try
            BuildCardChunk(CardChunkSize)
        Catch ex As Exception
            Logger.Warn(ex, "补齐指令卡片失败")
        End Try
        QueuePendingCardBuild()
    End Sub

    ''' <summary>按原始顺序把下一批指令做成卡片（顺序不变，列表次序才不会乱）。</summary>
    Private Sub BuildCardChunk(Count As Integer)
        Dim Built As Integer = 0
        Do While HasPendingCards AndAlso Built < Count
            Dim C As McCommand = PendingCards(PendingCursor)
            PendingCursor += 1
            Dim Card As Border = BuildCard(C)
            If Card Is Nothing Then Continue Do
            CardCommand(Card) = C
            Cards.Add(Card)
            PanList.Children.Add(Card)
            '刚建出来就按当前筛选状态摆好，否则会先闪一下再被藏起来
            Card.Visibility = If(CardShouldShow(C), Visibility.Visible, Visibility.Collapsed)
            PoolAdd(Card, C)
            Built += 1
        Loop
    End Sub

    ''' <summary>
    ''' 版本变化后重建候选池并重刷列表。
    ''' <para/>以前这里单独遍历一遍卡片改 Visibility，和 ApplyFilter 各管一套，
    ''' 两处逻辑容易不一致；现在统一走候选池，版本过滤只在 RebuildPool 里做一次。
    ''' </summary>
    Private Sub ApplyCommandVersionFilter()
        Try
            '卡片还没建好时只记下版本，等 BuildCards 之后再建池
            If Cards.Count = 0 Then Return
            RebuildPool()
            ApplyFilter(False)
        Catch ex As Exception
            Logger.Warn(ex, "按版本过滤指令卡片失败")
        End Try
    End Sub

    ''' <summary>一条指令在当前「版本 + 分类 + 搜索词」下是否应该显示。</summary>
    Private Function CardShouldShow(C As McCommand) As Boolean
        If C Is Nothing Then Return False
        If Not ModCommandFill.CommandAvailable(C) Then Return False
        If CurCat <> CatAll AndAlso Not String.Equals(C.Category, CurCat, StringComparison.Ordinal) Then Return False
        Return MatchCommand(C, Normalize(CurQuery))
    End Function

    ''' <summary>
    ''' 建卡用的版本：首次构建时的快照。
    ''' <para/>卡片是分批建的，中途切版本不能让前半段用旧写法、后半段用新写法。
    ''' </summary>
    Private ReadOnly Property CardBuildVersion As Version
        Get
            Dim V As Version = Nothing
            If Not String.IsNullOrWhiteSpace(CardBuildVersionName) Then V = ModCommand.ParseVersion(CardBuildVersionName)
            If V Is Nothing Then V = ModCommandFill.TargetVersion
            Return V
        End Get
    End Property

    Private Function BuildCard(C As McCommand) As Border
        Dim Card As New Border With {.Style = TryCast(FindResource("CmdCard"), Style), .Cursor = Cursors.Hand}
        Dim Pan As New StackPanel()

        Dim Head As New Grid()
        Dim PanName As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
        PanName.Children.Add(New TextBlock With {
            .Text = "/" & C.Name,
            .FontFamily = MonoFont,
            .FontSize = 14.5,
            .FontWeight = FontWeights.SemiBold,
            .Foreground = GetBrush("BrushText1"),
            .VerticalAlignment = VerticalAlignment.Center
        })
        Dim CatTag As New Border With {
            .Background = GetBrush("BrushSurface2"),
            .BorderBrush = GetBrush("BrushBorder"),
            .BorderThickness = New Thickness(1),
            .CornerRadius = New CornerRadius(4),
            .Padding = New Thickness(6, 1, 6, 2),
            .Margin = New Thickness(9, 0, 0, 0),
            .VerticalAlignment = VerticalAlignment.Center
        }
        CatTag.Child = New TextBlock With {
            .Text = C.Category,
            .FontSize = 10.5,
            .Foreground = GetBrush("BrushText3"),
            .VerticalAlignment = VerticalAlignment.Center
        }
        PanName.Children.Add(CatTag)
        '版本标注：让用户一眼看出这条指令从哪个版本才有
        Dim VerText As String = ""
        If C.SinceMajor > 0 Then
            '三段都要显示：dialog 是 1.21.6，fetchprofile 是 1.21.9
            VerText = If(C.SinceBuild > 0,
                         $"{C.SinceMajor}.{C.SinceMinor}.{C.SinceBuild}+",
                         $"{C.SinceMajor}.{C.SinceMinor}+")
        End If
        If VerText <> "" Then
            Dim VerTag As New Border With {
                .Background = GetBrush("BrushSurface2"),
                .BorderBrush = GetBrush("BrushBorder"),
                .BorderThickness = New Thickness(1),
                .CornerRadius = New CornerRadius(4),
                .Padding = New Thickness(6, 1, 6, 2),
                .Margin = New Thickness(6, 0, 0, 0),
                .VerticalAlignment = VerticalAlignment.Center
            }
            VerTag.Child = New TextBlock With {
                .Text = VerText,
                .FontSize = 10.5,
                .Foreground = GetBrush("BrushText3"),
                .VerticalAlignment = VerticalAlignment.Center
            }
            PanName.Children.Add(VerTag)
        End If
        Head.Children.Add(PanName)
        Head.Children.Add(New TextBlock With {
            .Text = ModCommand.LevelText(C.Level),
            .FontSize = 11,
            .Foreground = GetBrush("BrushText3"),
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Center
        })
        Pan.Children.Add(Head)

        '按目标版本取语法与示例：1.13 之前 give 是数字 ID 写法，不能套新语法
        Dim Vanilla As Version = CardBuildVersion
        Dim SyntaxLines As List(Of String) = C.SyntaxesFor(Vanilla)
        Dim ExampleText As String = C.ExampleFor(Vanilla)
        For Each Line In SyntaxLines
            Pan.Children.Add(BuildSyntaxLine(Line, C))
        Next

        Pan.Children.Add(New TextBlock With {
            .Text = C.Description,
            .FontSize = 12.5,
            .Foreground = GetBrush("BrushText2"),
            .TextWrapping = TextWrapping.Wrap,
            .Margin = New Thickness(0, 9, 0, 0)
        })

        If Not String.IsNullOrWhiteSpace(ExampleText) Then
            Dim Foot As New Grid With {.Margin = New Thickness(0, 8, 0, 0)}
            Foot.Children.Add(New TextBlock With {
                .Text = "示例  " & ExampleText,
                .FontFamily = MonoFont,
                .FontSize = 11.5,
                .Foreground = GetBrush("BrushText3"),
                .TextTrimming = TextTrimming.CharacterEllipsis,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, 64, 0)
            })
            Dim BtnCopy As New MyTextButton With {
                .Content = "复制",
                .FontSize = 11.5,
                .HorizontalAlignment = HorizontalAlignment.Right,
                .VerticalAlignment = VerticalAlignment.Center,
                .Cursor = Cursors.Hand
            }
            ToolTipService.SetToolTip(BtnCopy, "把示例复制到剪贴板")
            Dim CopyText As String = ExampleText
            AddHandler BtnCopy.Click, Sub() ClipboardSet(CopyText, False)
            Foot.Children.Add(BtnCopy)
            Pan.Children.Add(Foot)
        End If

        Card.Child = Pan
        AddHandler Card.MouseLeftButtonUp,
            Sub(Sender As Object, E As MouseButtonEventArgs)
                '点卡片 = 把固定前缀填进指令台
                FillConsoleFromCommand(C)
            End Sub
        Return Card
    End Function

    ''' <summary>语法行：字面量用等宽字体，参数是灰色小框 + 悬停说明。</summary>
    Private Function BuildSyntaxLine(Syntax As String, C As McCommand) As WrapPanel
        Dim Wrap As New WrapPanel With {
            .Margin = New Thickness(0, 7, 0, 0),
            .VerticalAlignment = VerticalAlignment.Center
        }
        For Each Slot In ModCommandFill.CompileSyntax(Syntax)
            If Slot.IsArg Then
                Dim Desc As String = ""
                C.Args.TryGetValue(Slot.Text, Desc)
                If String.IsNullOrWhiteSpace(Desc) Then Desc = Slot.Text
                Dim Box As New Border With {
                    .Background = GetBrush("BrushHover"),
                    .CornerRadius = New CornerRadius(4),
                    .Padding = New Thickness(6, 2, 6, 3),
                    .Margin = New Thickness(0, 0, 4, 2),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                Box.Child = New TextBlock With {
                    .Text = Slot.Text,
                    .FontSize = 11.5,
                    .Foreground = GetBrush("BrushText2"),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                ToolTipService.SetToolTip(Box, Slot.Text & "：" & Desc)
                Wrap.Children.Add(Box)
            Else
                Wrap.Children.Add(New TextBlock With {
                    .Text = Slot.Text,
                    .FontFamily = MonoFont,
                    .FontSize = 12.5,
                    .Foreground = GetBrush("BrushText2"),
                    .Margin = New Thickness(0, 0, 4, 0),
                    .VerticalAlignment = VerticalAlignment.Center
                })
            End If
        Next
        Return Wrap
    End Function

    '===============================
    '  列表搜索与过滤
    '===============================

    Private Sub QueueFilter()
        If FilterTimer Is Nothing Then
            FilterTimer = New Windows.Threading.DispatcherTimer With {.Interval = New TimeSpan(0, 0, 0, 0, 120)}
            AddHandler FilterTimer.Tick,
                Sub(Sender As Object, E As EventArgs)
                    FilterTimer.Stop()
                    CurQuery = If(PanSearch.Text, "").Trim()
                    ApplyFilter(True)
                End Sub
        End If
        FilterTimer.Stop()
        FilterTimer.Start()
    End Sub

    ''' <summary>
    ''' 当前版本 + 当前分类下「可能存在」的卡片，按分类再分一层。
    ''' <para/>以前每次按键都要把全部卡片连同一整套字符串匹配跑一遍；
    ''' 现在先在版本/分类层面筛掉不可能命中的，再对剩下的做关键词匹配。
    ''' 切换版本或分类时重建这个索引。
    ''' </summary>
    Private ReadOnly PoolByCategory As New Dictionary(Of String, List(Of Border))
    Private PoolBuilt As Boolean = False

    ''' <summary>按当前版本与分类重建候选池（版本切换、分类切换、首次加载时调用）。</summary>
    Private Sub RebuildPool()
        PoolByCategory.Clear()
        PoolByCategory(CatAll) = New List(Of Border)
        For Each Cat In ModCommand.Categories
            If Not PoolByCategory.ContainsKey(Cat) Then PoolByCategory(Cat) = New List(Of Border)
        Next
        For Each Card In Cards
            Dim C As McCommand = Nothing
            If Not CardCommand.TryGetValue(Card, C) Then Continue For
            '版本里没有的指令直接不进池子：后面搜索就不用再判断一次
            If Not ModCommandFill.CommandAvailable(C) Then Continue For
            PoolAdd(Card, C)
        Next
        PoolBuilt = True
    End Sub

    ''' <summary>把一张卡片加进「全部」与它所属分类两个池子。</summary>
    Private Sub PoolAdd(Card As Border, C As McCommand)
        If Card Is Nothing OrElse C Is Nothing Then Return
        Dim All As List(Of Border) = Nothing
        If Not PoolByCategory.TryGetValue(CatAll, All) Then
            All = New List(Of Border)
            PoolByCategory(CatAll) = All
        End If
        All.Add(Card)
        Dim L As List(Of Border) = Nothing
        If PoolByCategory.TryGetValue(C.Category, L) Then L.Add(Card)
    End Sub

    Private Sub ApplyFilter(Animate As Boolean)
        If Not PoolBuilt Then RebuildPool()
        Dim Q As String = Normalize(CurQuery)
        Dim Source As List(Of Border) = Nothing
        If Not PoolByCategory.TryGetValue(CurCat, Source) Then Source = PoolByCategory(CatAll)
        Dim Shown As Integer = 0
        Dim Newly As New List(Of Border)
        '先把池子里的判一遍，再把不在池子里的（版本不支持 / 别的分类）统一藏起来
        Dim Keep As New HashSet(Of Border)
        For Each Card In Source
            Dim C As McCommand = Nothing
            If Not CardCommand.TryGetValue(Card, C) Then Continue For
            If MatchCommand(C, Q) Then
                Keep.Add(Card)
                Shown += 1
            End If
        Next
        '还有没建出来的卡片时，空态判断不能只看已建的，否则会误报「没有找到」
        If Shown = 0 AndAlso HasPendingCards Then
            For I As Integer = PendingCursor To PendingCards.Count - 1
                If CardShouldShow(PendingCards(I)) Then
                    Shown += 1
                    Exit For
                End If
            Next
        End If
        For Each Card In Cards
            Dim Want As Visibility = If(Keep.Contains(Card), Visibility.Visible, Visibility.Collapsed)
            If Card.Visibility <> Want Then
                Card.Visibility = Want
                If Want = Visibility.Visible Then Newly.Add(Card)
            End If
        Next
        If Animate AndAlso Newly.Count > 0 Then
            Dim Anims As New List(Of AniData)
            Dim Delay As Integer = 0
            For I As Integer = 0 To Newly.Count - 1
                Dim Card As Border = Newly(I)
                If I < 8 Then
                    Card.Opacity = 0
                    Card.RenderTransform = New TranslateTransform(0, 10)
                    Anims.Add(AaOpacity(Card, 1, 190, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                    Anims.Add(AaTranslateY(Card, -10, 280, Delay, New AniEaseOutFluent(AniEasePower.Middle)))
                    Delay += 22
                Else
                    Card.Opacity = 1
                    Card.RenderTransform = Nothing
                End If
            Next
            If Anims.Count > 0 Then AniStart(Anims.ToArray(), "CommandQuery Filter")
        End If
        LabEmpty.Visibility = If(Shown = 0, Visibility.Visible, Visibility.Collapsed)
        If Animate Then PanBack.ScrollToTop()
    End Sub

    Private Shared Function Normalize(Text As String) As String
        If String.IsNullOrWhiteSpace(Text) Then Return ""
        Dim S As String = Text.Trim()
        If S.StartsWith("/"c) Then S = S.Substring(1)
        Return S.ToLowerInvariant()
    End Function

    ''' <summary>
    ''' 一条指令是否命中搜索词。
    ''' <para/>分类与版本已在 RebuildPool 里筛过，这里只做关键词匹配，
    ''' 而且只查预先拼好的 SearchBlobLower 一个串——不再逐字段遍历。
    ''' </summary>
    Private Function MatchCommand(C As McCommand, Q As String) As Boolean
        If Q.Length = 0 Then Return True
        Dim Blob As String = If(C.SearchBlobLower, "")
        If Blob.Length > 0 AndAlso Blob.IndexOf(Q, StringComparison.Ordinal) >= 0 Then Return True
        '拼音首字母：输入 zl 命中「指令」这类中文名
        If C.SearchInitials IsNot Nothing AndAlso C.SearchInitials.Length > 0 Then
            If C.SearchInitials.IndexOf(Q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
        End If
        If Blob.Length = 0 Then Return MatchCommandFallback(C, Q)
        Return False
    End Function

    ''' <summary>SearchBlob 缺失时的兜底匹配（正常不会走到）。</summary>
    Private Function MatchCommandFallback(C As McCommand, Q As String) As Boolean
        If Contains(C.Name, Q) Then Return True
        If Contains(C.Keywords, Q) Then Return True
        If Contains(C.Description, Q) Then Return True
        If Contains(C.Category, Q) Then Return True
        If Contains(C.Example, Q) Then Return True
        If Contains(C.LegacyExample, Q) Then Return True
        For Each Line In C.LegacySyntaxes
            If Contains(Line, Q) Then Return True
        Next
        For Each Line In C.Syntaxes
            If Contains(Line, Q) Then Return True
        Next
        For Each A As KeyValuePair(Of String, String) In C.Args
            If Contains(A.Key, Q) Then Return True
            If Contains(A.Value, Q) Then Return True
        Next
        Return False
    End Function

    Private Shared Function Contains(Source As String, Q As String) As Boolean
        If String.IsNullOrEmpty(Source) Then Return False
        Return Source.IndexOf(Q, StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    Private Function GetBrush(Key As String) As Brush
        Dim B As Brush = Nothing
        If BrushCache.TryGetValue(Key, B) Then Return B
        B = TryCast(FindResource(Key), Brush)
        BrushCache(Key) = B
        Return B
    End Function

    ''' <summary>选中候选行的底色（避免每次高亮都查一遍资源）。</summary>
    Private ReadOnly Property BrushAccentSoftValue As Brush
        Get
            Return GetBrush("BrushAccentSoft")
        End Get
    End Property

End Class
