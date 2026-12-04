''' <summary>指令台里一个参数该补全成什么。</summary>
Public Enum FillKind
    None = 0
    Command
    Literal
    Player
    Item
    Block
    Entity
    Enchant
    Effect
    Attribute
    Biome
    Particle
    Sound
    Struct
    GameRule
    Coord
    ''' <summary>单个坐标轴（x / y / z）：只占一个词。</summary>
    SingleCoord
    Number
    Free
    Gamemode
    Difficulty
    Weather
    TimeValue
    YesNo
    Duration
    Level
    Count
    Nbt
    SelectorKey
    Fixed
    ''' <summary>setblock / fill 的旧方块处理方式。</summary>
    ReplaceMode
    ''' <summary>fill 的填充方式。</summary>
    FillMode
    ''' <summary>clone 的复制方式。</summary>
    MoveMode
    ''' <summary>playsound 的音源分类。</summary>
    SoundSource
    ''' <summary>队伍颜色。</summary>
    TeamColor
    ''' <summary>scoreboard 的准则类型。</summary>
    Criteria
End Enum

''' <summary>NBT / 组件编辑走到哪一步了。</summary>
Public Enum NbtStep
    None = 0
    ''' <summary>该选组件名 / 属性名了。</summary>
    Key
    ''' <summary>该选附魔了。</summary>
    EnchId
    ''' <summary>该选附魔等级了。</summary>
    EnchLevel
    ''' <summary>一个值写完了：可以继续加，或补右括号收尾。</summary>
    More
    ''' <summary>只差一个右括号。</summary>
    Close
End Enum

''' <summary>语法编译后的一个槽位：字面量或参数。</summary>
Public Class FillSlot
    Public Property IsArg As Boolean = False
    Public Property Text As String = ""
End Class

''' <summary>输入串里的一个词及其位置。</summary>
Public Class TokenSpan
    Public Property Start As Integer = 0
    Public Property Length As Integer = 0
    Public Property Text As String = ""
End Class

''' <summary>当前输入的补全上下文。</summary>
Public Class FillContext
    Public Property Input As String = ""
    Public Property Command As McCommand = Nothing
    Public Property Slots As List(Of FillSlot) = Nothing
    ''' <summary>当前该填第几个槽位；-1 表示已超出语法或无法定位。</summary>
    Public Property SlotIndex As Integer = -1
    Public Property ArgName As String = ""
    Public Property Kind As FillKind = FillKind.None
    ''' <summary>正在输入的词在输入串里的替换区间。</summary>
    Public Property TokenStart As Integer = 0
    Public Property TokenEnd As Integer = 0
    ''' <summary>正在输入的词（可能是空串，表示刚敲完空格）。</summary>
    Public Property Typed As String = ""
    ''' <summary>NBT / 组件编辑当前处在哪一步。</summary>
    Public Property NbtStep As NbtStep = NbtStep.None
    ''' <summary>NBT 编辑用的是组件写法（[]）还是旧版 NBT（{}）。</summary>
    Public Property NbtComponent As Boolean = True
    ''' <summary>当前这段 NBT 原文（从括号开始），用来算还要补几个右括号。</summary>
    Public Property NbtText As String = ""
    ''' <summary>填的时候要不要顺手吃掉前面那个空格（物品后面新敲的 [ / {）。</summary>
    Public Property MergeSpaceBefore As Boolean = False
    ''' <summary>填完不加空格（NBT 里继续往下写）。</summary>
    Public Property NoSpaceAfter As Boolean = False
    ''' <summary>正在选择器 [] 里面（@e[type=…]）。</summary>
    Public Property InSelector As Boolean = False
    ''' <summary>固定候选（选择器里的 limit、sort 之类）。</summary>
    Public Property FixedValues As List(Of FillCandidate) = Nothing
End Class

''' <summary>一条候选。</summary>
Public Class FillCandidate
    ''' <summary>点选后填进去的文本。</summary>
    Public Property Value As String = ""
    ''' <summary>主标题（中文名 / 说明）。</summary>
    Public Property Title As String = ""
    ''' <summary>副标题（ID / 参数说明）。</summary>
    Public Property SubText As String = ""
    ''' <summary>拼音首字母，用于 zw 这类搜索。</summary>
    Public Property Initials As String = ""
    ''' <summary>不管输入什么都要显示的候选（例如选择器的「结束」「继续加条件」）。</summary>
    Public Property AlwaysShow As Boolean = False
    ''' <summary>只能追加到末尾、不覆盖当前值（结束 / 继续加条件这类结构性候选）。</summary>
    Public Property AppendOnly As Boolean = False
    ''' <summary>同分时的排序权重（小的在前），让条件名、组件名保持固定顺序。</summary>
    Public Property Order As Integer = 0
    ''' <summary>
    ''' 强制排在候选最前面（不参与关键词过滤）。
    ''' <para/>「加入 NBT 内容」这类引导项要一眼看到；用 AlwaysShow 只会排到最后，
    ''' 因为它拿的是保底分数。
    ''' </summary>
    Public Property PinnedTop As Boolean = False
    ''' <summary>
    ''' 填入时把前面那个空格一起吃掉。
    ''' <para/>物品 ID 后面已经敲了空格再点「加入 NBT 内容」，
    ''' 如果补成 <c>diamond_sword [</c>，中间的空格会让 NBT 变成独立参数，补全就接不上了。
    ''' </summary>
    Public Property MergeSpaceBefore As Boolean = False
End Class

''' <summary>
''' 指令台的补全引擎：分词 → 定位当前参数 → 生成候选 → 填充。
''' 纯逻辑，不碰界面，方便单独调试。
''' </summary>
Public Module ModCommandFill

    ''' <summary>
    ''' 指令台当前选定的目标版本（页面右上角的版本下拉）。
    ''' <para/>它决定两件事：用哪套写法（1.13 前数字 ID / 1.20.5 前 {} 旧 NBT / 之后 [] 组件）、
    ''' 以及列出哪些指令。默认取当前实例版本，用户可以在下拉里改成任意版本。
    ''' <para/>设为 Nothing 表示「没选」，此时一律按最新写法、不裁剪任何指令。
    ''' </summary>
    Public Property TargetVersion As Version = Nothing

    ''' <summary>目标版本的显示名，例如 "1.20.5"。</summary>
    Public ReadOnly Property TargetVersionName As String
        Get
            If TargetVersion Is Nothing Then Return "最新"
            If TargetVersion.Build > 0 Then Return $"{TargetVersion.Major}.{TargetVersion.Minor}.{TargetVersion.Build}"
            Return $"{TargetVersion.Major}.{TargetVersion.Minor}"
        End Get
    End Property

    ''' <summary>
    ''' 设置目标版本，并据此定下 NBT 写法。
    ''' <returns>是否有任何东西变了（页面据此决定要不要重刷候选和卡片）。</returns>
    ''' </summary>
    Public Function SetTargetVersion(Ver As Version) As Boolean
        Dim OldName As String = TargetVersionName
        Dim OldComp As Boolean = NbtUseComponents
        TargetVersion = Ver
        Return OldName <> TargetVersionName OrElse OldComp <> NbtUseComponents
    End Function

    ''' <summary>目标版本是否至少是某个版本（未选版本时一律当作「是」）。</summary>
    Public Function VersionAtLeast(Major As Integer, Minor As Integer, Optional Build As Integer = 0) As Boolean
        Dim V As Version = TargetVersion
        If V Is Nothing Then Return True
        If V.Major <> Major Then Return V.Major > Major
        If V.Minor <> Minor Then Return V.Minor > Minor
        Return V.Build >= Build
    End Function

    ''' <summary>目标版本是否早于某个版本（未选版本时一律当作「不是」）。</summary>
    Public Function VersionBefore(Major As Integer, Minor As Integer) As Boolean
        Dim V As Version = TargetVersion
        If V Is Nothing Then Return False
        If V.Major <> Major Then Return V.Major < Major
        Return V.Minor < Minor
    End Function

    ''' <summary>当前实例的原版版本号；取不到时返回 Nothing。用于把页面默认值对上实例。</summary>
    Public Function CurrentVanilla() As Version
        Try
            Dim Inst = McInstanceSelected
            If Inst Is Nothing Then Return Nothing
            Dim Ver = Inst.Version
            If Ver Is Nothing OrElse Not Ver.Valid Then Return Nothing
            Return Ver.Vanilla
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>当前选定的目标版本能不能用这条指令（1.13 删掉的旧指令、1.14 才有的新指令）。</summary>
    Public Function CommandAvailable(C As McCommand) As Boolean
        If C Is Nothing Then Return False
        Return C.AvailableIn(TargetVersion)
    End Function

    ''' <summary>按目标版本取这条指令该用的语法行。</summary>
    Private Function SyntaxesOf(C As McCommand) As List(Of String)
        If C Is Nothing Then Return New List(Of String)
        Return C.SyntaxesFor(TargetVersion)
    End Function

    ''' <summary>按名字或别名找指令（只找目标版本里存在的）。</summary>
    Public Function FindCommand(Name As String) As McCommand
        If String.IsNullOrWhiteSpace(Name) Then Return Nothing
        Dim Key As String = Name.Trim().TrimStart("/"c).ToLowerInvariant()
        If Key.Length = 0 Then Return Nothing
        For Each C In ModCommand.Commands
            If Not CommandAvailable(C) Then Continue For
            If C.Name.Equals(Key, StringComparison.OrdinalIgnoreCase) Then Return C
        Next
        '别名必须是完整的一个词才算命中（以前用 IndexOf，"s" 会误命中 seed 的关键词）
        For Each C In ModCommand.Commands
            If Not CommandAvailable(C) Then Continue For
            For Each Word In C.Keywords.Split(New Char() {" "c, "、"c, ","c}, StringSplitOptions.RemoveEmptyEntries)
                If Word.Equals(Key, StringComparison.OrdinalIgnoreCase) Then Return C
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' 把输入按空格切开。引号内、以及 [] {} 里面（任意深度）的空格都不算分词：
    ''' <c>give @s diamond[custom_name='{"text":"hello world"}']</c> 必须算一个词，
    ''' 以前只数 {} 的深度，组件写法里的空格会把整条指令拆散，后面的参数全部错位。
    ''' </summary>
    Public Function TokenizeSpans(Input As String) As List(Of TokenSpan)
        Dim Out As New List(Of TokenSpan)
        If String.IsNullOrEmpty(Input) Then Return Out
        Dim I As Integer = 0
        While I < Input.Length
            If Input(I) = " "c Then
                I += 1
                Continue While
            End If
            Dim StartIdx As Integer = I
            Dim Depth As Integer = 0
            Dim Quote As Char = Nothing
            While I < Input.Length
                Dim Ch As Char = Input(I)
                If Quote <> Nothing Then
                    If Ch = Quote Then Quote = Nothing
                ElseIf Ch = """"c OrElse Ch = "'"c Then
                    Quote = Ch
                ElseIf Ch = "{"c OrElse Ch = "["c Then
                    Depth += 1
                ElseIf Ch = "}"c OrElse Ch = "]"c Then
                    If Depth > 0 Then Depth -= 1
                ElseIf Ch = " "c AndAlso Depth = 0 Then
                    Exit While
                End If
                I += 1
            End While
            Out.Add(New TokenSpan With {
                .Start = StartIdx,
                .Length = I - StartIdx,
                .Text = Input.Substring(StartIdx, I - StartIdx)
            })
        End While
        Return Out
    End Function

    ''' <summary>把一条语法行编译成槽位（{参数} 是参数，其余按空格切成字面量）。</summary>
    Public Function CompileSyntax(Syntax As String) As List(Of FillSlot)
        Dim Out As New List(Of FillSlot)
        If String.IsNullOrEmpty(Syntax) Then Return Out
        Dim Buf As New StringBuilder()
        Dim I As Integer = 0
        Do While I < Syntax.Length
            Dim Ch As Char = Syntax(I)
            If Ch = "{"c Then
                Dim E As Integer = Syntax.IndexOf("}"c, I + 1)
                If E < 0 Then Exit Do
                FlushLiteral(Out, Buf)
                Out.Add(New FillSlot With {.IsArg = True, .Text = Syntax.Substring(I + 1, E - I - 1)})
                I = E + 1
            ElseIf Ch = " "c Then
                FlushLiteral(Out, Buf)
                I += 1
            Else
                Buf.Append(Ch)
                I += 1
            End If
        Loop
        FlushLiteral(Out, Buf)
        Return Out
    End Function

    Private Sub FlushLiteral(Out As List(Of FillSlot), Buf As StringBuilder)
        If Buf.Length = 0 Then Return
        Out.Add(New FillSlot With {.IsArg = False, .Text = Buf.ToString()})
        Buf.Clear()
    End Sub

    ''' <summary>参数名 → 候选类型。</summary>
    Public Function MapKind(ArgName As String) As FillKind
        Select Case ArgName
            Case "目标玩家", "目标", "目的地", "成员", "骑乘者", "载具", "目标容器"
                Return FillKind.Player
            Case "物品", "物品数字ID"
                '1.13 之前的语法行里这个参数叫「物品数字ID」，以前没登记，
                '于是低版本选到物品槽时候选是空的——这就是低版本没有物品候选的原因
                Return FillKind.Item
            Case "方块", "方块数字ID"
                Return FillKind.Block
            Case "实体", "实体ID"
                Return FillKind.Entity
            Case "附魔", "附魔数字ID"
                Return FillKind.Enchant
            Case "效果"
                Return FillKind.Effect
            Case "属性"
                Return FillKind.Attribute
            Case "生物群系"
                Return FillKind.Biome
            Case "粒子"
                Return FillKind.Particle
            Case "音效"
                Return FillKind.Sound
            Case "结构"
                Return FillKind.Struct
            Case "规则名"
                Return FillKind.GameRule
            Case "模式"
                Return FillKind.Gamemode
            Case "难度"
                Return FillKind.Difficulty
            Case "天气"
                Return FillKind.Weather
            Case "时间"
                Return FillKind.TimeValue
            Case "坐标", "起点", "终点", "中心", "目标位置"
                Return FillKind.Coord
            Case "x", "y", "z"
                '单个轴：只占一个词，给单个数值而不是 "~ ~ ~"
                Return FillKind.SingleCoord
            Case "数量"
                Return FillKind.Count
            Case "等级"
                Return FillKind.Level
            Case "持续时间"
                Return FillKind.Duration
            Case "隐藏粒子", "是否同队", "值"
                Return FillKind.YesNo
            Case "数值", "分数", "直径", "刻数", "每秒刻数", "端口", "分钟", "最大值", "最小值", "范围"
                Return FillKind.Number
            Case "损伤值"
                '1.13 前 give 的第 4 个参数：物品已消耗的耐久，0 表示全新
                Return FillKind.Number

            '—— 下面这些以前全落到 Free（一个候选都没有），现在逐项归类 ——

            Case "玩家名"
                Return FillKind.Player
            Case "名称"
                'scoreboard 目标名 / trigger 名 / bossbar id：都是用户自己起的标识符，
                '给玩家候选是错的，保持无候选
                Return FillKind.Free
            Case "NBT", "NBT数据"
                '显式的 NBT 槽位（entitydata / blockdata / data merge）：直接进 NBT 编辑
                Return FillKind.Nbt
            Case "角度"
                'yaw pitch 两个数：复用坐标补全（ArgTokenCount 里已按 2 个词算）
                Return FillKind.Coord
            Case "槽位"
                Return FillKind.Fixed

            '—— 有固定枚举值的，给出来 ——
            Case "替换方式"
                'setblock / fill 的旧方块处理方式
                Return FillKind.ReplaceMode
            Case "填充方式"
                Return FillKind.FillMode
            Case "复制方式"
                Return FillKind.MoveMode
            Case "音源"
                Return FillKind.SoundSource
            Case "颜色"
                Return FillKind.TeamColor
            Case "准则"
                Return FillKind.Criteria

            '—— 数值类 ——
            Case "扩散", "扩散距离", "最大范围", "最大数量", "伤害值", "速度", "音量", "音调"
                Return FillKind.Number

            '—— 值域太大或不固定，明确不给候选（写在这里是为了让「为什么不给」有据可查）——
            Case "查询项", "地物", "兴趣点", "数据包", "函数名", "进度", "路径", "主机",
                 "标签名", "队伍名", "对话框", "配方", "战利品表", "伤害类型",
                 "动作", "返回值", "原因", "文本", "显示文字", "消息", "JSON文本",
                 "Level", "NoAI:1b", "UUID"
                Return FillKind.Free
            Case "指令", "指令名"
                Return FillKind.Command
            Case "Level", "NoAI:1b", "UUID"
                Return FillKind.Free
            Case Else
                Return FillKind.Free
        End Select
    End Function

    ''' <summary>定位"现在该填哪个参数"。</summary>
    Public Function Locate(Input As String) As FillContext
        Dim Ctx As New FillContext With {.Input = If(Input, "")}
        Dim Toks As List(Of TokenSpan) = TokenizeSpans(Ctx.Input)
        If Toks.Count = 0 Then
            Ctx.Kind = FillKind.Command
            Return Ctx
        End If
        Dim CmdName As String = Toks(0).Text
        Dim Cmd As McCommand = FindCommand(CmdName)
        Ctx.Command = Cmd
        '还没敲完指令名
        If Cmd Is Nothing Then
            Ctx.Kind = FillKind.Command
            Ctx.TokenStart = Toks(0).Start
            Ctx.TokenEnd = Toks(0).Start + Toks(0).Length
            Ctx.Typed = Toks(0).Text.TrimStart("/"c)
            Return Ctx
        End If

        Dim AtNew As Boolean = Ctx.Input.EndsWith(" "c)
        Dim TypingIdx As Integer = If(AtNew, Toks.Count, Toks.Count - 1)
        Dim BestSlots As List(Of FillSlot) = Nothing
        Dim BestSlot As Integer = -1
        '按当前实例版本取语法：1.13 之前 give 是数字 ID 写法，套新语法会全部错位
        For Each Line In SyntaxesOf(Cmd)
            Dim Slots As List(Of FillSlot) = CompileSyntax(Line)
            Dim SlotAt As Integer = -1
            If WalkLine(Slots, Toks, TypingIdx, SlotAt) AndAlso SlotAt > BestSlot Then
                BestSlot = SlotAt
                BestSlots = Slots
            End If
        Next
        If BestSlots Is Nothing Then
            Ctx.Kind = FillKind.Free
            Return Ctx
        End If
        Ctx.Slots = BestSlots
        Ctx.SlotIndex = BestSlot
        Dim Slot As FillSlot = BestSlots(BestSlot)
        If Slot.IsArg Then
            Ctx.ArgName = Slot.Text
            Ctx.Kind = MapKind(Slot.Text)
        Else
            Ctx.ArgName = ""
            Ctx.Kind = FillKind.Literal
        End If
        If TypingIdx < Toks.Count Then
            Ctx.TokenStart = Toks(TypingIdx).Start
            Ctx.TokenEnd = Toks(TypingIdx).Start + Toks(TypingIdx).Length
            Ctx.Typed = Toks(TypingIdx).Text
            '物品 / 方块 / 实体后面接 NBT（{}）或组件（[]）时，切到 NBT 补全
            Dim IsSelectorToken As Boolean = (Ctx.Typed.Length > 0 AndAlso Ctx.Typed(0) = "@"c)
            Dim IsIdSlot As Boolean = (Ctx.Kind = FillKind.Item OrElse Ctx.Kind = FillKind.Block OrElse Ctx.Kind = FillKind.Entity)
            Dim NbtStart As Integer = -1
            Dim NbtText As String = ""
            If IsSelectorToken Then
                '以 @ 开头的是选择器，先按选择器处理（@e[ 里的 [ 不是 NBT 组件）
                ApplySelectorContext(Ctx, Ctx.Typed, Ctx.TokenStart)
            ElseIf IsIdSlot Then
                Dim B1 As Integer = Ctx.Typed.IndexOf("{"c)
                Dim B2 As Integer = Ctx.Typed.IndexOf("["c)
                Dim B As Integer = -1
                If B1 >= 0 AndAlso B2 >= 0 Then
                    B = Math.Min(B1, B2)
                Else
                    B = Math.Max(B1, B2)
                End If
                If B > 0 Then
                    '同一个词里：diamond[enchantments=…
                    NbtStart = Toks(TypingIdx).Start + B
                    NbtText = Ctx.Typed.Substring(B)
                End If
            ElseIf Ctx.SlotIndex > 0 AndAlso Ctx.Slots IsNot Nothing Then
                '上一格刚填完物品，这里又新敲了一个以 { 或 [ 开头的词：把它贴到物品后面
                Dim PrevSlot As FillSlot = Ctx.Slots(Ctx.SlotIndex - 1)
                Dim PrevKind As FillKind = If(PrevSlot.IsArg, MapKind(PrevSlot.Text), FillKind.None)
                If PrevKind = FillKind.Item OrElse PrevKind = FillKind.Block OrElse PrevKind = FillKind.Entity Then
                    If Ctx.Typed.Length > 0 AndAlso (Ctx.Typed(0) = "{"c OrElse Ctx.Typed(0) = "["c) Then
                        NbtStart = Toks(TypingIdx).Start
                        NbtText = Ctx.Typed
                        Ctx.MergeSpaceBefore = (NbtStart > 0 AndAlso Ctx.Input(NbtStart - 1) = " "c)
                    End If
                End If
            End If
            If NbtStart >= 0 Then
                ApplyNbtContext(Ctx, NbtText, NbtStart, Toks(TypingIdx).Start + Toks(TypingIdx).Length)
            ElseIf Not IsSelectorToken AndAlso TypingIdx > 0 AndAlso Ctx.Typed.Length > 0 Then
                '容错：@e[ 和 type= 被空格拆成两个词时，仍然按选择器补全
                Dim PrevTok As String = Toks(TypingIdx - 1).Text
                If PrevTok.StartsWith("@", StringComparison.Ordinal) AndAlso PrevTok.Contains("[") AndAlso Not PrevTok.EndsWith("]") Then
                    ApplySelectorTail(Ctx, Ctx.Typed, Ctx.TokenStart)
                End If
            End If
        Else
            Ctx.TokenStart = Ctx.Input.Length
            Ctx.TokenEnd = Ctx.Input.Length
            Ctx.Typed = ""
        End If
        Return Ctx
    End Function

    ''' <summary>把上下文切成「NBT 编辑」：算出当前步骤、可替换区间和用于过滤的半截词。</summary>
    Private Sub ApplyNbtContext(Ctx As FillContext, NbtText As String, NbtStart As Integer, NbtEnd As Integer)
        Ctx.Kind = FillKind.Nbt
        Ctx.ArgName = "NBT"
        Ctx.NoSpaceAfter = True
        Ctx.NbtComponent = (NbtText.Length > 0 AndAlso NbtText(0) = "["c)
        Ctx.NbtText = NbtText
        '已经写完整了（括号全部闭合）：不再给任何候选，用户自己收尾
        If ParseNbtPath(NbtText).Count = 0 AndAlso NbtText.Length > 1 AndAlso
           (NbtText.EndsWith("]"c) OrElse NbtText.EndsWith("}"c)) Then
            Ctx.NbtStep = NbtStep.None
            Ctx.TokenStart = NbtEnd
            Ctx.TokenEnd = NbtEnd
            Ctx.Typed = ""
            Return
        End If
        '找出最后一个分隔符：它后面是「正在敲的半截词」，前面才是结构。
        '引号内的分隔符不算，否则 '{"text":"a:b"}' 会在引号里被切开
        Dim Cut As Integer = -1
        Dim Quote As Char = Nothing
        For I As Integer = 0 To NbtText.Length - 1
            Dim Ch As Char = NbtText(I)
            If Quote <> Nothing Then
                If Ch = Quote Then Quote = Nothing
            ElseIf Ch = """"c OrElse Ch = "'"c Then
                Quote = Ch
            ElseIf IsNbtDelimiter(Ch) Then
                Cut = I
            End If
        Next
        Dim Half As String = If(Cut >= 0, NbtText.Substring(Cut + 1), NbtText)
        Dim CurStep As NbtStep
        If Half.Length > 0 AndAlso Cut >= 0 Then
            '正在敲某个名字：步骤由前面那个分隔符决定
            CurStep = StepAfterDelimiter(NbtText.Substring(0, Cut + 1), Half)
        Else
            CurStep = DetectNbtStep(NbtText)
        End If
        Ctx.NbtStep = CurStep
        If CurStep = NbtStep.More OrElse CurStep = NbtStep.Close Then
            '这几种情况是「接着往后写」：插在末尾，不替换已有内容
            Ctx.TokenStart = NbtEnd
            Ctx.TokenEnd = NbtEnd
            Ctx.Typed = ""
            Return
        End If
        If CurStep = NbtStep.None Then
            '正在写某个键的值：有半截词就替换它（方便点候选），没有就插在末尾
            If Half.Length > 0 AndAlso Cut >= 0 Then
                Ctx.TokenStart = NbtStart + Cut + 1
                Ctx.TokenEnd = NbtEnd
                Ctx.Typed = Half
            Else
                Ctx.TokenStart = NbtEnd
                Ctx.TokenEnd = NbtEnd
                Ctx.Typed = ""
            End If
            Return
        End If
        '其余步骤：替换最后一个分隔符之后的半截词
        Ctx.TokenStart = NbtStart + Cut + 1
        Ctx.TokenEnd = NbtEnd
        Ctx.Typed = Half
    End Sub

    ''' <summary>NBT 里的一层括号：是 [ 还是 {，以及它是被哪个键名打开的。</summary>
    Public Class NbtFrame
        Public Property Open As Char = "{"c
        ''' <summary>打开这层括号的键名（enchantments / display / levels …）；数组元素为空串。</summary>
        Public Property Key As String = ""
    End Class

    ''' <summary>
    ''' 把文本解析成括号栈，每层记住「被哪个键名打开」。
    ''' 这是判断当前处在什么结构的唯一依据：以前用 Contains("levels:") 猜，
    ''' 只要用户写了别的键就全错；靠层数猜又会把 display:{Name:…} 当成附魔列表。
    ''' </summary>
    Public Function ParseNbtPath(Text As String) As List(Of NbtFrame)
        Dim Stack As New List(Of NbtFrame)
        If String.IsNullOrEmpty(Text) Then Return Stack
        Dim Quote As Char = Nothing
        Dim SegStart As Integer = 0
        Dim Pending As String = ""
        Dim I As Integer = 0
        While I < Text.Length
            Dim C As Char = Text(I)
            If Quote <> Nothing Then
                If C = Quote Then Quote = Nothing
            ElseIf C = """"c OrElse C = "'"c Then
                Quote = C
            ElseIf C = "="c OrElse C = ":"c Then
                '键名就是这一段：enchantments= / "minecraft:sharpness": / lvl:
                Pending = Text.Substring(SegStart, I - SegStart).Trim().Trim(""""c, "'"c)
                SegStart = I + 1
            ElseIf C = ","c Then
                Pending = ""
                SegStart = I + 1
            ElseIf C = "{"c OrElse C = "["c Then
                Stack.Add(New NbtFrame With {.Open = C, .Key = Pending})
                Pending = ""
                SegStart = I + 1
            ElseIf C = "}"c OrElse C = "]"c Then
                If Stack.Count > 0 Then Stack.RemoveAt(Stack.Count - 1)
                Pending = ""
                SegStart = I + 1
            End If
            I += 1
        End While
        Return Stack
    End Function

    ''' <summary>哪些键名算「附魔列表」。</summary>
    Private Function IsEnchantKey(Key As String) As Boolean
        If String.IsNullOrEmpty(Key) Then Return False
        Dim K As String = Key.Trim().ToLowerInvariant()
        Return K = "levels" OrElse K = "enchantments" OrElse K = "stored_enchantments"
    End Function

    ''' <summary>当前括号栈是不是在附魔列表内部（从内往外找，任一层的键名是附魔键就算）。</summary>
    Private Function IsEnchantPath(Stack As List(Of NbtFrame)) As Boolean
        If Stack Is Nothing Then Return False
        For I As Integer = Stack.Count - 1 To 0 Step -1
            If IsEnchantKey(Stack(I).Key) Then Return True
        Next
        Return False
    End Function

    ''' <summary>某个分隔符后面该填什么（按真实结构，不再靠 Contains 猜）。</summary>
    Private Function StepAfterDelimiter(T As String, Half As String) As NbtStep
        If T.Length = 0 Then Return NbtStep.Key
        Dim D As Char = T(T.Length - 1)
        Dim InEnch As Boolean = IsEnchantPath(ParseNbtPath(T.Substring(0, T.Length - 1)))
        Select Case D
            Case "{"c, "["c, ","c
                '刚开一层括号、或刚写完一项：附魔列表里继续选附魔，其余选键名
                If InEnch Then Return NbtStep.EnchId
                Return NbtStep.Key
            Case "="c, ":"c
                '等号/冒号后面是值：附魔路径里给等级，其余让用户自己写值
                If InEnch Then
                    If Half.Length > 0 AndAlso IsAllDigits(Half) Then Return NbtStep.More
                    Return NbtStep.EnchLevel
                End If
                Return NbtStep.None
            Case Else
                Return NbtStep.None
        End Select
    End Function

    Private Function IsAllDigits(Text As String) As Boolean
        If String.IsNullOrEmpty(Text) Then Return False
        For Each C As Char In Text
            If Not Char.IsDigit(C) Then Return False
        Next
        Return True
    End Function

    Private Function IsNbtDelimiter(Ch As Char) As Boolean
        Select Case Ch
            Case "["c, "]"c, "{"c, "}"c, ","c, ":"c, "="c, """"c, "'"c, " "c
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>判断 NBT / 组件编辑现在走到哪一步。</summary>
    Private Function DetectNbtStep(NbtText As String) As NbtStep
        If String.IsNullOrEmpty(NbtText) Then Return NbtStep.None
        Dim Inner As String = If(NbtText.Length > 1, NbtText.Substring(1), "")
        Dim T As String = Inner.TrimEnd()
        If T.Length = 0 Then Return NbtStep.Key
        Dim Last As Char = T(T.Length - 1)
        Dim Stack As List(Of NbtFrame) = ParseNbtPath(T)
        Dim InEnch As Boolean = IsEnchantPath(Stack)
        Select Case Last
            Case ","c, "{"c, "["c
                If InEnch Then Return NbtStep.EnchId
                Return NbtStep.Key
            Case "="c, ":"c
                If InEnch Then Return NbtStep.EnchLevel
                Return NbtStep.None
            Case "}"c, "]"c
                If Stack.Count = 0 Then Return NbtStep.None
                Return NbtStep.More
            Case Else
                If Char.IsDigit(Last) OrElse Last = """"c OrElse Last = "'"c Then Return NbtStep.More
                Return NbtStep.None
        End Select
    End Function

    Private Function IsNbtBalanced(Text As String) As Boolean
        Return ParseNbtPath(Text).Count = 0
    End Function

    ''' <summary>把还没闭合的括号按倒序补出来（[a={b={… → }}]）。</summary>
    Private Function NbtCloseSuffix(Text As String) As String
        Dim Stack As List(Of NbtFrame) = ParseNbtPath(Text)
        Dim Sb As New StringBuilder()
        For I As Integer = Stack.Count - 1 To 0 Step -1
            Sb.Append(If(Stack(I).Open = "["c, "]"c, "}"c))
        Next
        Return Sb.ToString()
    End Function

    ''' <summary>容错：选择器被空格拆开时（@e[ type=…），当前这个词直接按选择器内容解析。</summary>
    Private Sub ApplySelectorTail(Ctx As FillContext, Typed As String, TokStart As Integer)
        Ctx.InSelector = True
        Ctx.NoSpaceAfter = True
        Dim Eq As Integer = Typed.IndexOf("="c)
        If Eq < 0 Then
            Ctx.Kind = FillKind.SelectorKey
            Ctx.TokenStart = TokStart
            Ctx.TokenEnd = TokStart + Typed.Length
            Ctx.Typed = Typed.Trim()
            Return
        End If
        Dim Key As String = Typed.Substring(0, Eq).Trim().ToLowerInvariant()
        Ctx.ArgName = Key
        Ctx.TokenStart = TokStart + Eq + 1
        Ctx.TokenEnd = TokStart + Typed.Length
        Ctx.Typed = Typed.Substring(Eq + 1).Trim()
        SetSelectorValueKind(Ctx, Key)
    End Sub

    ''' <summary>选择器补全：@e[ → 条件名；@e[type= → 实体列表；limit= 之类给固定值。</summary>
    Private Sub ApplySelectorContext(Ctx As FillContext, Typed As String, TokStart As Integer)
        Ctx.InSelector = True
        Ctx.NoSpaceAfter = True
        '已经用 ] 闭合了，就不要再按选择器处理
        If Typed.EndsWith("]", StringComparison.Ordinal) Then
            Ctx.InSelector = False
            Ctx.NoSpaceAfter = False
            Return
        End If
        Dim Open As Integer = Typed.LastIndexOf("["c)
        If Open < 0 Then
            '还没写 [ ：先给选择器本身和「带条件」的入口
            Ctx.Kind = FillKind.Player
            Ctx.TokenStart = TokStart
            Ctx.TokenEnd = TokStart + Typed.Length
            Ctx.Typed = Typed
            Return
        End If
        Dim SegStart As Integer = Open + 1
        Dim LastComma As Integer = Typed.LastIndexOf(","c)
        If LastComma > Open Then SegStart = LastComma + 1
        Dim Segment As String = Typed.Substring(SegStart)
        Dim Eq As Integer = Segment.IndexOf("="c)
        If Eq < 0 Then
            '该选条件名了
            Ctx.Kind = FillKind.SelectorKey
            Ctx.TokenStart = TokStart + SegStart
            Ctx.TokenEnd = TokStart + Typed.Length
            Ctx.Typed = Segment.Trim()
            Return
        End If
        Dim Key As String = Segment.Substring(0, Eq).Trim().ToLowerInvariant()
        Ctx.TokenStart = TokStart + SegStart + Eq + 1
        Ctx.TokenEnd = TokStart + Typed.Length
        Ctx.Typed = Segment.Substring(Eq + 1).Trim()
        Ctx.ArgName = Key
        SetSelectorValueKind(Ctx, Key)
    End Sub

    ''' <summary>选择器里某个条件的值该给什么候选。</summary>
    Private Sub SetSelectorValueKind(Ctx As FillContext, Key As String)
        Select Case Key
            Case "type"
                Ctx.Kind = FillKind.Entity
            Case "gamemode"
                Ctx.Kind = FillKind.Gamemode
            Case "limit"
                Ctx.Kind = FillKind.Fixed
                Ctx.FixedValues = FixedList("1", "2", "3", "4", "5", "10")
            Case "distance"
                Ctx.Kind = FillKind.Fixed
                Ctx.FixedValues = FixedList("..5", "..10", "..16", "..32", "0..10")
            Case "level"
                Ctx.Kind = FillKind.Fixed
                Ctx.FixedValues = FixedList("0..", "5..", "10..", "..30")
            Case "sort"
                Ctx.Kind = FillKind.Fixed
                Ctx.FixedValues = FixedList("nearest", "furthest", "random", "arbitrary")
            Case "x", "y", "z"
                Ctx.Kind = FillKind.Fixed
                Ctx.FixedValues = FixedList("0", "64", "100")
            Case "dx", "dy", "dz"
                Ctx.Kind = FillKind.Fixed
                Ctx.FixedValues = FixedList("1", "5", "10")
            Case Else
                Ctx.Kind = FillKind.Free
        End Select
    End Sub

    Private Function FixedList(ParamArray Values As String()) As List(Of FillCandidate)
        Dim L As New List(Of FillCandidate)
        For Each V In Values
            L.Add(New FillCandidate With {.Value = V, .Title = V, .SubText = ""})
        Next
        Return L
    End Function

    ''' <summary>坐标类参数会占几个词：坐标 3 个、中心/角度 2 个，其余 1 个。</summary>
    Public Function ArgTokenCount(ArgName As String) As Integer
        Select Case ArgName
            Case "坐标", "起点", "终点", "目标位置"
                Return 3
            Case "中心", "角度"
                Return 2
            Case Else
                Return 1
        End Select
    End Function

    Private Function WalkLine(Slots As List(Of FillSlot), Toks As List(Of TokenSpan), TypingIdx As Integer, ByRef SlotAt As Integer) As Boolean
        SlotAt = -1
        Dim Si As Integer = 0
        Dim Ti As Integer = 0
        While Ti < TypingIdx
            If Si >= Slots.Count Then Return False
            If Slots(Si).IsArg Then
                '坐标类参数吃掉多个词，否则后面全部错位
                Dim Take As Integer = Math.Max(1, Math.Min(ArgTokenCount(Slots(Si).Text), TypingIdx - Ti))
                Ti += Take
                Si += 1
            Else
                '比较时忽略开头的斜杠：输入框里的 / 是独立的前缀标签
                If Not Slots(Si).Text.TrimStart("/"c).Equals(Toks(Ti).Text.TrimStart("/"c), StringComparison.OrdinalIgnoreCase) Then Return False
                Ti += 1
                Si += 1
            End If
        End While
        If Si >= Slots.Count Then Return False
        Dim Typed As String = If(TypingIdx < Toks.Count, Toks(TypingIdx).Text, "")
        If Slots(Si).IsArg Then
            SlotAt = Si
            Return True
        End If
        If Slots(Si).Text.TrimStart("/"c).StartsWith(Typed.TrimStart("/"c), StringComparison.OrdinalIgnoreCase) Then
            SlotAt = Si
            Return True
        End If
        Return False
    End Function

    ''' <summary>生成候选列表（已按输入过滤排序）。</summary>
    Public Function GetCandidates(Ctx As FillContext, Query As String) As List(Of FillCandidate)
        Dim Out As New List(Of FillCandidate)
        If Ctx Is Nothing Then Return Out
        Dim Q As String = If(Query, "")
        Select Case Ctx.Kind
            Case FillKind.Command
                For Each C In ModCommand.Commands
                    '当前实例里不存在的指令不列出来（1.13 删掉的旧指令、1.14 才有的新指令）
                    If Not CommandAvailable(C) Then Continue For
                    Out.Add(New FillCandidate With {.Value = C.Name, .Title = "/" & C.Name, .SubText = C.Description})
                Next
            Case FillKind.Literal
                If Ctx.Command IsNot Nothing Then
                    For Each Line In SyntaxesOf(Ctx.Command)
                        Dim Slots As List(Of FillSlot) = CompileSyntax(Line)
                        If Ctx.SlotIndex >= 0 AndAlso Ctx.SlotIndex < Slots.Count AndAlso Not Slots(Ctx.SlotIndex).IsArg Then
                            AddUniqueCandidate(Out, Slots(Ctx.SlotIndex).Text, "", "")
                        End If
                    Next
                End If
            Case FillKind.Player
                Out.Add(New FillCandidate With {.Value = "@s", .Title = "@s", .SubText = "自己"})
                Out.Add(New FillCandidate With {.Value = "@p", .Title = "@p", .SubText = "最近的玩家"})
                Out.Add(New FillCandidate With {.Value = "@a", .Title = "@a", .SubText = "所有玩家"})
                Out.Add(New FillCandidate With {.Value = "@r", .Title = "@r", .SubText = "随机一名玩家"})
                Out.Add(New FillCandidate With {.Value = "@e", .Title = "@e", .SubText = "所有实体"})
                '带条件的写法只给入口，具体条件（type= / distance= …）由后面的分步补全给出
                Out.Add(New FillCandidate With {.Value = "@e[", .Title = "@e[", .SubText = "筛选实体：type= / distance= / limit= …"})
                Out.Add(New FillCandidate With {.Value = "@a[", .Title = "@a[", .SubText = "筛选玩家：distance= / gamemode= / limit= …"})
                Out.Add(New FillCandidate With {.Value = "@p[", .Title = "@p[", .SubText = "筛选最近的玩家"})
            Case FillKind.Item
                FromEntries(ModCommandRegistry.Items, Out, Q)
                AddLegacyIdHint(Out)
            Case FillKind.Block
                FromEntries(ModCommandRegistry.Blocks, Out, Q)
                AddLegacyIdHint(Out)
            Case FillKind.Entity
                FromEntries(ModCommandRegistry.Entities, Out, Q)
            Case FillKind.Enchant
                FromEntries(ModCommandRegistry.Enchantments, Out, Q)
            Case FillKind.Effect
                FromEntries(ModCommandRegistry.Effects, Out, Q)
            Case FillKind.Attribute
                If ModCommandRegistry.Attributes.Count > 0 Then
                    FromEntries(ModCommandRegistry.Attributes, Out, Q)
                Else
                    FromPlain(Out, "minecraft:", {"max_health", "movement_speed", "attack_damage", "attack_speed", "armor", "armor_toughness", "knockback_resistance", "follow_range", "scale", "gravity", "step_height"})
                End If
            Case FillKind.Biome
                FromEntries(ModCommandRegistry.Biomes, Out, Q)
            Case FillKind.Particle
                If ModCommandRegistry.Particles.Count > 0 Then
                    FromEntries(ModCommandRegistry.Particles, Out, Q)
                Else
                    FromPlain(Out, "minecraft:", {"flame", "smoke", "explosion", "happy_villager", "heart", "crit", "enchant", "portal", "cloud", "dust", "snowflake", "lava", "soul", "totem_of_undying", "electric_spark"})
                End If
            Case FillKind.Sound
                If ModCommandRegistry.Sounds.Count > 0 Then
                    FromEntries(ModCommandRegistry.Sounds, Out, Q)
                Else
                    FromPlain(Out, "minecraft:", {"entity.player.levelup", "entity.player.hurt", "entity.generic.explode", "ui.button.click", "block.chest.open", "block.anvil.use", "block.note_block.pling", "ambient.cave", "music.game", "weather.rain"})
                End If
            Case FillKind.Struct
                If ModCommandRegistry.Structures.Count > 0 Then
                    FromEntries(ModCommandRegistry.Structures, Out, Q)
                Else
                    FromPlain(Out, "minecraft:", {"village_plains", "ancient_city", "desert_pyramid", "jungle_temple", "swamp_hut", "igloo", "mansion", "monument", "shipwreck", "pillager_outpost", "stronghold", "mineshaft", "nether_fortress", "bastion_remnant", "end_city", "trial_chambers"})
                End If
            Case FillKind.GameRule
                If ModCommandRegistry.GameRules.Count > 0 Then
                    FromEntries(ModCommandRegistry.GameRules, Out, Q)
                Else
                    FromPlain(Out, "", {"keepInventory", "doDaylightCycle", "doWeatherCycle", "doMobSpawning", "doMobLoot", "mobGriefing", "naturalRegeneration", "doFireTick", "randomTickSpeed", "commandBlockOutput", "sendCommandFeedback", "spawnRadius"})
                End If
            Case FillKind.Gamemode
                AddEnum(Out, "survival", "生存模式（简写 s）")
                AddEnum(Out, "creative", "创造模式（简写 c）")
                AddEnum(Out, "adventure", "冒险模式（简写 a）")
                '旁观模式是 1.8 才有的
                If AtLeast(1, 8) Then AddEnum(Out, "spectator", "旁观模式（简写 sp）")
            Case FillKind.Difficulty
                AddEnum(Out, "peaceful", "和平")
                AddEnum(Out, "easy", "简单")
                AddEnum(Out, "normal", "普通")
                AddEnum(Out, "hard", "困难")
            Case FillKind.Weather
                AddEnum(Out, "clear", "晴天")
                AddEnum(Out, "rain", "下雨")
                AddEnum(Out, "thunder", "雷雨")
            Case FillKind.TimeValue
                AddEnum(Out, "day", "白天（1000）")
                AddEnum(Out, "noon", "正午（6000）")
                AddEnum(Out, "night", "夜晚（13000）")
                AddEnum(Out, "midnight", "午夜（18000）")
                AddEnum(Out, "0", "清晨（0）")
            Case FillKind.Coord
                If Ctx.ArgName = "中心" OrElse Ctx.ArgName = "角度" Then
                    AddEnum(Out, "~ ~", "当前位置")
                    AddEnum(Out, "0 0", "世界原点")
                    AddEnum(Out, "100 100", "坐标 100,100")
                Else
                    AddEnum(Out, "~ ~ ~", "相对当前位置")
                    AddEnum(Out, "~ ~1 ~", "当前位置上方 1 格")
                    AddEnum(Out, "~ ~-1 ~", "当前位置下方 1 格")
                    AddEnum(Out, "^ ^ ^", "相对朝向（本地坐标）")
                    AddEnum(Out, "0 64 0", "世界原点")
                End If
            Case FillKind.SingleCoord
                '单轴：只给一个数（~ 表示相对）
                AddEnum(Out, "~", "相对当前位置")
                AddEnum(Out, "0", "0")
                AddEnum(Out, "64", "64")
                AddEnum(Out, "-64", "-64")
                AddEnum(Out, "100", "100")
            Case FillKind.Number
                AddEnum(Out, "1", "1")
                AddEnum(Out, "2", "2")
                AddEnum(Out, "5", "5")
                AddEnum(Out, "10", "10")
                AddEnum(Out, "16", "16")
                AddEnum(Out, "32", "32")
                AddEnum(Out, "64", "64（一组）")
                AddEnum(Out, "100", "100")
                AddEnum(Out, "1000", "1000")
            Case FillKind.YesNo
                AddEnum(Out, "true", "是 / 开启")
                AddEnum(Out, "false", "否 / 关闭")
            Case FillKind.Duration
                AddEnum(Out, "30", "30 秒")
                AddEnum(Out, "60", "1 分钟")
                AddEnum(Out, "120", "2 分钟")
                AddEnum(Out, "300", "5 分钟")
                AddEnum(Out, "600", "10 分钟")
                AddEnum(Out, "3600", "1 小时")
                AddEnum(Out, "infinite", "永久（不会自然结束）")
            Case FillKind.Level
                AddEnum(Out, "0", "I 级")
                AddEnum(Out, "1", "II 级")
                AddEnum(Out, "2", "III 级")
                AddEnum(Out, "3", "IV 级")
                AddEnum(Out, "4", "V 级")
                AddEnum(Out, "5", "VI 级")
                AddEnum(Out, "9", "X 级")
            Case FillKind.Count
                AddEnum(Out, "1", "1 个")
                AddEnum(Out, "2", "2 个")
                AddEnum(Out, "4", "4 个")
                AddEnum(Out, "8", "8 个")
                AddEnum(Out, "16", "16 个")
                AddEnum(Out, "32", "32 个")
                AddEnum(Out, "64", "64 个（一组）")
            Case FillKind.SelectorKey
                AddSelectorKeys(Out)
            Case FillKind.Fixed
                If Ctx.FixedValues IsNot Nothing Then
                    For Each One In Ctx.FixedValues
                        Out.Add(One)
                    Next
                Else
                    '没有预设值但标成 Fixed 的（例如「槽位」）：按参数名给常用值
                    AddFixedByArgName(Ctx, Out)
                End If
            Case FillKind.Command
                '参数里也要填指令名（execute run / 指令方块之类）
                For Each C In ModCommand.Commands
                    If Not CommandAvailable(C) Then Continue For
                    Out.Add(New FillCandidate With {.Value = C.Name, .Title = "/" & C.Name, .SubText = C.Description})
                Next
            Case FillKind.ReplaceMode
                '1.13 起用 replace / destroy / keep；1.13 之前是数字 0/1/2
                If VersionBefore(1, 13) Then
                    AddEnum(Out, "0", "保留方块实体数据")
                    AddEnum(Out, "1", "不保留")
                    AddEnum(Out, "2", "保留（同 0）")
                Else
                    AddEnum(Out, "replace", "直接替换（默认）")
                    AddEnum(Out, "destroy", "替换并掉落原方块")
                    AddEnum(Out, "keep", "只在目标位置是空气时才放")
                End If
            Case FillKind.FillMode
                AddEnum(Out, "replace", "替换区域内所有方块")
                AddEnum(Out, "destroy", "替换并掉落原方块")
                AddEnum(Out, "hollow", "只填外壳，内部挖空")
                AddEnum(Out, "keep", "只替换空气")
                AddEnum(Out, "outline", "只填外壳，内部不动")
            Case FillKind.MoveMode
                AddEnum(Out, "replace", "复制（保留原结构）")
                AddEnum(Out, "force", "强制复制（可覆盖已有方块）")
                AddEnum(Out, "move", "移动（复制后清除原结构）")
                AddEnum(Out, "normal", "普通复制")
            Case FillKind.SoundSource
                AddEnum(Out, "master", "主音量")
                AddEnum(Out, "player", "玩家")
                AddEnum(Out, "block", "方块")
                AddEnum(Out, "hostile", "敌对生物")
                AddEnum(Out, "neutral", "中立生物")
                AddEnum(Out, "ambient", "环境")
                AddEnum(Out, "weather", "天气")
                AddEnum(Out, "record", "唱片机")
                AddEnum(Out, "voice", "语音")
                AddEnum(Out, "ui", "界面")
            Case FillKind.TeamColor
                For Each C In {"black", "dark_blue", "dark_green", "dark_aqua", "dark_red",
                               "dark_purple", "gold", "gray", "dark_gray", "blue", "green",
                               "aqua", "red", "light_purple", "yellow", "white"}
                    AddEnum(Out, C, C)
                Next
            Case FillKind.Criteria
                AddEnum(Out, "dummy", "手动设置（最常用）")
                AddEnum(Out, "trigger", "由 /trigger 触发")
                AddEnum(Out, "deathCount", "死亡次数")
                AddEnum(Out, "playerKillCount", "击杀玩家数")
                AddEnum(Out, "totalKillCount", "击杀总数")
                AddEnum(Out, "health", "生命值")
                AddEnum(Out, "food", "饥饿值")
                AddEnum(Out, "air", "氧气值")
                AddEnum(Out, "xp", "经验值")
                AddEnum(Out, "level", "经验等级")
                AddEnum(Out, "armor", "护甲值")
            Case FillKind.Nbt
                If String.IsNullOrEmpty(Ctx.NbtText) Then
                    '「NBT」作为普通参数出现（entitydata @e {} / blockdata x y z {} / data merge …）
                    '此时没有括号可解析：直接给一个「加 NBT」的入口，点了就进 NBT 编辑
                    AddNbtSlotEntry(Ctx, Out)
                Else
                    AddNbtCandidates(Ctx, Out)
                End If
            Case Else
                'Free：没有候选
        End Select
        '在选择器里填值时，始终附带「结束」「继续加条件」，方便收尾
        If Ctx.InSelector AndAlso Ctx.Kind <> FillKind.SelectorKey AndAlso Ctx.Kind <> FillKind.Player Then
            Out.Add(New FillCandidate With {.Value = "]", .Title = "结束", .SubText = "闭合这个选择器", .AlwaysShow = True, .AppendOnly = True})
            Out.Add(New FillCandidate With {.Value = ",", .Title = "继续加条件", .SubText = "再加一个参数", .AlwaysShow = True, .AppendOnly = True})
        End If
        '物品 / 方块 / 实体写完 ID 后，先给一个「要不要加 NBT」的候选让用户选，
        '选了才接括号，不选就直接往下填数量之类的参数。
        '以前这里是把括号硬塞进候选表，用户点完才发现指令被改了；
        '而且只看 Ctx.Typed，刚敲完 ID 还没敲空格时反而不给。
        AddNbtEntryCandidate(Ctx, Out)
        Return FilterCandidates(Out, Q)
    End Function

    ''' <summary>
    ''' 在「ID 已经写完、还没接 NBT」的位置给出一个明确的入口候选：
    ''' 「加入 NBT 内容」→ 点了追加 [ 或 { 并立刻转入 NBT 补全；
    ''' 不点就继续正常往下填参数（数量、槽位之类），指令保持干净。
    ''' <para/>只在两种时机出现，绝不提前：
    ''' <para/>① 当前这一格就是物品/方块/实体，且已经敲了内容（<c>give @a diamond_sword▁</c>）；
    ''' <para/>② 上一格刚填完物品/方块/实体，光标已经在下一格（<c>give @a diamond_sword ▁</c>）。
    ''' <para/>刚输入到 <c>give @a ▁</c> 时不该出现——那时该先选物品，NBT 是物品之后的事。
    ''' </summary>
    Private Sub AddNbtEntryCandidate(Ctx As FillContext, Out As List(Of FillCandidate))
        If Ctx Is Nothing Then Return
        '已经在 NBT 里、或正在选择器里，不需要这个入口
        If Ctx.Kind = FillKind.Nbt OrElse Ctx.InSelector Then Return
        '已经带了括号就不要再问
        If Ctx.Typed.Contains("{") OrElse Ctx.Typed.Contains("[") Then Return
        '选择器（@e[type=…]）不是 NBT
        If Ctx.Typed.Length > 0 AndAlso Ctx.Typed(0) = "@"c Then Return

        Dim IsNbtKind As Func(Of FillKind, Boolean) =
            Function(K) K = FillKind.Item OrElse K = FillKind.Block OrElse K = FillKind.Entity

        Dim Show As Boolean = False
        If Ctx.Kind <> FillKind.None AndAlso IsNbtKind(Ctx.Kind) Then
            '① 正在这一格填 ID：必须已经敲了内容，说明 ID 选完了
            Show = (Ctx.Typed.Length > 0)
        ElseIf Ctx.SlotIndex > 0 AndAlso Ctx.Slots IsNot Nothing AndAlso Ctx.SlotIndex <= Ctx.Slots.Count - 1 Then
            '② 上一格是 ID 且已经填完，这一格是它的下一个参数：这时才允许加 NBT
            Dim Prev As FillSlot = Ctx.Slots(Ctx.SlotIndex - 1)
            If Prev IsNot Nothing AndAlso Prev.IsArg AndAlso IsNbtKind(MapKind(Prev.Text)) Then
                Show = True
            End If
        End If
        If Not Show Then Return

        Dim Close As Char = If(NbtUseComponents, "["c, "{"c)
        Dim Hint As String = If(NbtUseComponents,
                                "1.20.5+ 写法：diamond_sword[enchantments={levels:{…}}]",
                                "1.20.4 及更早写法：diamond_sword{Enchantments:[…]}")
        'ID 后面已经敲了空格（Typed 为空）时，点这个候选要把空格吃掉，
        '否则会补成 "diamond_sword ["，NBT 成了独立参数，补全接不上。
        '<para/>注意看的是「插入点前一位」：Typed 为空时 TokenStart/TokenEnd 都指向末尾，
        '查 Input(TokenStart) 会越界（以前就是这么错的，空格永远吃不掉）。
        Dim EatSpace As Boolean = False
        If Ctx.Typed.Length = 0 Then
            Dim InsertAt As Integer = Math.Min(Ctx.TokenEnd, Ctx.Input.Length)
            If InsertAt > 0 AndAlso Ctx.Input(InsertAt - 1) = " "c Then EatSpace = True
        End If
        Out.Add(New FillCandidate With {
            .Value = Close,
            .Title = "加入 NBT 内容",
            .SubText = Hint,
            .Order = -20,
            .PinnedTop = True,
            .AppendOnly = True,
            .MergeSpaceBefore = EatSpace
        })
    End Sub

    ''' <summary>
    ''' 标成 Fixed 但没有预设值的参数，按参数名给常用候选。
    ''' <para/>目前只有「槽位」：<c>item replace … container.0</c>、<c>weapon.mainhand</c> 这类。
    ''' 以前它是 Free，一个候选都没有，用户得自己背名字。
    ''' </summary>
    Private Sub AddFixedByArgName(Ctx As FillContext, Out As List(Of FillCandidate))
        Select Case Ctx.ArgName
            Case "槽位"
                AddEnum(Out, "weapon.mainhand", "主手")
                AddEnum(Out, "weapon.offhand", "副手")
                AddEnum(Out, "armor.head", "头盔")
                AddEnum(Out, "armor.chest", "胸甲")
                AddEnum(Out, "armor.legs", "护腿")
                AddEnum(Out, "armor.feet", "靴子")
                AddEnum(Out, "container.0", "容器第 1 格")
                AddEnum(Out, "container.26", "容器最后一格")
                AddEnum(Out, "hotbar.0", "快捷栏第 1 格")
                AddEnum(Out, "inventory.0", "背包第 1 格")
                AddEnum(Out, "enderchest.0", "末影箱第 1 格")
        End Select
    End Sub

    ''' <summary>
    ''' 目标版本早于 1.13 时，给物品/方块候选补一句「这个版本要写数字 ID」的提示。
    ''' <para/>1.13 之前没有命名空间 ID，写 <c>minecraft:diamond</c> 是错的；
    ''' 但我们手上没有「字符串 ID ↔ 数字 ID」的对照表，所以不伪造数字，
    ''' 只在副标题上把这件事说清楚，用户自己填数字即可。
    ''' </summary>
    Private Sub AddLegacyIdHint(Out As List(Of FillCandidate))
        If Not VersionBefore(1, 13) Then Return
        For Each C In Out
            If C.SubText Is Nothing OrElse C.SubText.Length = 0 Then
                C.SubText = "1.13 前要写数字 ID"
            ElseIf Not C.SubText.Contains("数字 ID") Then
                C.SubText = C.SubText & " · 1.13 前写数字 ID"
            End If
        Next
    End Sub

    ''' <summary>
    ''' 「NBT」作为独立参数出现时的入口（entitydata / blockdata / data merge 这类）。
    ''' <para/>这些指令的 NBT 是自己一个词，不挂在物品后面，所以这里给的是
    ''' 一整个空的 NBT 容器，点了直接进入 NBT 补全。
    ''' </summary>
    Private Sub AddNbtSlotEntry(Ctx As FillContext, Out As List(Of FillCandidate))
        '低版本这些指令用 {} 旧 NBT；1.20.5+ 的物品组件不影响它们，仍然用 {}
        Dim Open As String = "{"
        Out.Add(New FillCandidate With {
            .Value = Open,
            .Title = "加入 NBT 内容",
            .SubText = "实体/方块的 NBT，例如 {NoAI:1b}、{CustomName:'{""text"":""""}'}",
            .Order = -20,
            .PinnedTop = True,
            .AppendOnly = False
        })
        '常见整段 NBT，直接可用
        Out.Add(New FillCandidate With {.Value = "{}", .Title = "空 NBT", .SubText = "清空或占位", .Order = 0})
        Out.Add(New FillCandidate With {.Value = "{NoAI:1b}", .Title = "不会移动", .SubText = "实体不再自己走动", .Order = 1})
        Out.Add(New FillCandidate With {.Value = "{Silent:1b}", .Title = "静音", .SubText = "实体不发出声音", .Order = 2})
        Out.Add(New FillCandidate With {.Value = "{Invulnerable:1b}", .Title = "无敌", .SubText = "实体不受伤害", .Order = 3})
        Out.Add(New FillCandidate With {.Value = "{Glowing:1b}", .Title = "发光", .SubText = "实体带发光轮廓", .Order = 4})
        Out.Add(New FillCandidate With {.Value = "{CustomName:'{""text"":""""}'}", .Title = "自定义名称", .SubText = "实体头顶显示的名字", .Order = 5})
        Out.Add(New FillCandidate With {.Value = "{NoGravity:1b}", .Title = "不受重力", .SubText = "实体悬浮在空中", .Order = 6})
    End Sub

    ''' <summary>选择器里能用的条件名。</summary>
    Private Sub AddSelectorKeys(Out As List(Of FillCandidate))
        AddSelectorKey(Out, 0, "type", "实体类型，例如 minecraft:zombie")
        AddSelectorKey(Out, 1, "distance", "距离范围，例如 ..10")
        AddSelectorKey(Out, 2, "limit", "最多选几个")
        AddSelectorKey(Out, 3, "sort", "多个目标时的排序方式")
        AddSelectorKey(Out, 4, "gamemode", "游戏模式")
        AddSelectorKey(Out, 5, "level", "经验等级范围")
        AddSelectorKey(Out, 6, "name", "玩家名")
        AddSelectorKey(Out, 7, "team", "队伍名")
        AddSelectorKey(Out, 8, "tag", "实体标签")
        AddSelectorKey(Out, 9, "scores", "计分板条件")
        AddSelectorKey(Out, 10, "nbt", "NBT 条件")
        AddSelectorKey(Out, 11, "x", "绝对 X 坐标")
        AddSelectorKey(Out, 12, "y", "绝对 Y 坐标")
        AddSelectorKey(Out, 13, "z", "绝对 Z 坐标")
        AddSelectorKey(Out, 14, "dx", "X 方向范围")
        AddSelectorKey(Out, 15, "dy", "Y 方向范围")
        AddSelectorKey(Out, 16, "dz", "Z 方向范围")
    End Sub

    Private Sub AddSelectorKey(Out As List(Of FillCandidate), Order As Integer, Key As String, Hint As String)
        Out.Add(New FillCandidate With {.Value = Key & "=", .Title = Key & "=", .SubText = Hint, .Order = Order})
    End Sub

    ''' <summary>
    ''' 目标版本下物品 NBT 该用哪种写法：True = [] 组件（1.20.5+），False = {} 旧 NBT。
    ''' <para/>完全由 <see cref="TargetVersion"/> 决定，不再是独立开关——
    ''' 版本一换，写法跟着换，不会出现「版本是 1.16 却在补组件」这种自相矛盾。
    ''' <para/>用户自己敲的括号仍然优先：敲了 [ 按组件补，敲了 { 按旧 NBT 补。
    ''' </summary>
    Public ReadOnly Property NbtUseComponents As Boolean
        Get
            Return VersionAtLeast(1, 20, 5)
        End Get
    End Property

    ''' <summary>
    ''' 目标版本是否至少是某个版本（未选版本时一律当作「是」，宁可多给不漏给）。
    ''' </summary>
    Private Function AtLeast(Major As Integer, Minor As Integer, Optional Build As Integer = 0) As Boolean
        Return VersionAtLeast(Major, Minor, Build)
    End Function

    ''' <summary>
    ''' NBT / 组件编辑的分步候选。
    ''' <para/>输入格式（两种写法都支持，按用户敲的括号自动判断）：
    ''' <para/>高版本 1.20.5+：<c>diamond_sword[enchantments={levels:{"minecraft:sharpness":5}}]</c>
    ''' <para/>低版本 1.20.4-：<c>diamond_sword{Enchantments:[{id:"minecraft:sharpness",lvl:5}]}</c>
    ''' <para/>每个候选都是「可以直接点下去继续写」的完整片段，不会点完出现语法错误。
    ''' <para/>组件是按版本逐个加入的（1.20.5 才有组件系统，1.21.2 才拆出 tool/food），
    ''' 所以候选会按当前实例版本裁剪，不会给这个版本根本没有的键。
    ''' </summary>
    Private Sub AddNbtCandidates(Ctx As FillContext, Out As List(Of FillCandidate))
        Dim Comp As Boolean = Ctx.NbtComponent
        Select Case Ctx.NbtStep
            Case NbtStep.Key
                If Comp Then
                    AddKey(Out, "enchantments={levels:{", "附魔", "选完附魔再选等级，可继续加下一个")
                    AddKey(Out, "stored_enchantments={levels:{", "附魔（附魔书）", "只对附魔书生效")
                    AddKey(Out, "custom_name='{""text"":""""}'", "自定义名称", "可加颜色等 JSON 文本")
                    AddKey(Out, "lore=['{""text"":""""}']", "描述文本", "鼠标悬停显示的说明")
                    AddKey(Out, "unbreakable={}", "无法破坏", "不再掉耐久")
                    AddKey(Out, "damage=100", "耐久损耗", "已消耗的耐久值")
                    AddKey(Out, "max_stack_size=64", "最大堆叠", "1~99")
                    AddKey(Out, "rarity=""epic""", "稀有度", "common / uncommon / rare / epic")
                    AddKey(Out, "custom_model_data=1", "自定义模型数据", "资源包换模型用")
                    AddKey(Out, "dyed_color={rgb:16711680}", "染色", "皮革类物品颜色")
                    'tool / food 是 1.21.2 才拆出来的组件，更早的版本没有
                    If AtLeast(1, 21, 2) Then
                        AddKey(Out, "food={nutrition:4,saturation:2.4}", "食物属性", "回复量与饱和度")
                        AddKey(Out, "tool={damage_per_block:1,default_mining_speed:1}", "工具属性", "挖掘速度与耐久消耗")
                    End If
                    AddKey(Out, "can_break={blocks:""minecraft:stone""}", "可破坏方块", "冒险模式也能挖")
                    AddKey(Out, "can_place_on={blocks:""minecraft:stone""}", "可放置方块", "冒险模式也能放")
                    AddKey(Out, "attribute_modifiers={modifiers:[]}", "属性修饰", "改攻击力、移速等")
                Else
                    AddKey(Out, "Enchantments:[{id:""", "附魔", "选完附魔再选等级，可继续加下一个")
                    AddKey(Out, "display:{Name:'{""text"":""""}'}", "自定义名称", "可加颜色等 JSON 文本")
                    AddKey(Out, "Lore:['{""text"":""""}']", "描述文本", "鼠标悬停显示的说明")
                    AddKey(Out, "Unbreakable:1b", "无法破坏", "不再掉耐久")
                    AddKey(Out, "Damage:100", "耐久损耗", "已消耗的耐久值")
                    AddKey(Out, "CustomModelData:1", "自定义模型数据", "资源包换模型用")
                    AddKey(Out, "AttributeModifiers:[", "属性修饰", "改攻击力、移速等")
                    'HideFlags 在 1.20.5 被移除，更高版本写了会报错
                    If Not AtLeast(1, 20, 5) Then AddKey(Out, "HideFlags:1", "隐藏提示", "隐藏附魔等提示行")
                    AddKey(Out, "NoAI:1b", "不会移动（实体）", "实体 NBT")
                    AddKey(Out, "Silent:1b", "静音（实体）", "实体 NBT")
                    AddKey(Out, "Glowing:1b", "发光（实体）", "实体 NBT")
                    AddKey(Out, "Invulnerable:1b", "无敌（实体）", "实体 NBT")
                    AddKey(Out, "CustomName:'{""text"":""""}'", "自定义名称（实体）", "实体 NBT")
                End If
            Case NbtStep.EnchId
                For Each E In ModCommandRegistry.Enchantments
                    Dim Name As String = If(String.IsNullOrWhiteSpace(E.Name), E.Id.Replace("minecraft:", ""), E.Name)
                    If Comp Then
                        '组件写法：附魔 ID 作为键，值紧跟冒号
                        Out.Add(New FillCandidate With {.Value = """" & FullId(E.Id) & """:", .Title = Name, .SubText = E.Id, .Initials = E.Initials})
                    Else
                        '旧写法：Enchantments:[{id:"" 已经由上一格带出来，这里只补 ID 和等级字段
                        Out.Add(New FillCandidate With {.Value = """" & FullId(E.Id) & """,lvl:", .Title = Name, .SubText = E.Id, .Initials = E.Initials})
                    End If
                Next
            Case NbtStep.EnchLevel
                For I As Integer = 1 To 5
                    AddEnum(Out, I.ToString(), RomanLevel(I) & " 级")
                Next
                '等级写完后可以直接收尾
                Dim CloseLv As String = NbtCloseSuffix(Ctx.NbtText)
                If CloseLv.Length > 0 Then Out.Add(New FillCandidate With {.Value = CloseLv, .Title = "结束", .SubText = "补上 " & CloseLv, .AlwaysShow = True, .AppendOnly = True})
            Case NbtStep.More
                Dim Close As String = NbtCloseSuffix(Ctx.NbtText)
                If Close.Length = 0 Then Close = If(Comp, "]", "}")
                '继续添加下一个组件：先把里层的括号补上，再加逗号，否则新组件会掉进附魔列表里
                Dim MoreValue As String = ","
                If Close.Length > 1 Then MoreValue = Close.Substring(0, Close.Length - 1) & ","
                Out.Add(New FillCandidate With {.Value = MoreValue, .Title = "继续添加", .SubText = If(Comp, "再加一个组件", "再加一个属性"), .AppendOnly = True})
                '正处在附魔列表里时，还能在同一个列表里再加一个附魔
                Dim InEnch As Boolean = IsEnchantPath(ParseNbtPath(Ctx.NbtText))
                If InEnch AndAlso Close.Length > 1 Then
                    Out.Add(New FillCandidate With {.Value = ",", .Title = "再加一个附魔", .SubText = "在同一个附魔列表里继续加", .AppendOnly = True})
                End If
                Out.Add(New FillCandidate With {.Value = Close, .Title = "结束", .SubText = "补上 " & Close, .AppendOnly = True})
            Case NbtStep.Close
                Out.Add(New FillCandidate With {.Value = "}", .Title = "补上 }", .SubText = "结束这个值", .AppendOnly = True})
                Dim Close2 As String = NbtCloseSuffix(Ctx.NbtText)
                If Close2.Length > 0 Then Out.Add(New FillCandidate With {.Value = Close2, .Title = "结束", .SubText = "补上 " & Close2, .AppendOnly = True})
            Case NbtStep.None
                '正在写某个键的值（不是附魔）：按键名给出常用的可选值
                AddNbtValueCandidates(Ctx, Out)
        End Select
    End Sub

    ''' <summary>
    ''' 正在写「某个键的值」时给候选。
    ''' <para/>以前这里一个候选都不给，用户敲到 <c>rarity=</c> 之后只能自己背枚举值。
    ''' 现在按键名把可选值列出来（rarity / unbreakable / damage 之类），
    ''' 认不出的键就不给，避免乱猜。
    ''' </summary>
    Private Sub AddNbtValueCandidates(Ctx As FillContext, Out As List(Of FillCandidate))
        Dim Key As String = LastNbtKey(Ctx.NbtText)
        If Key = "" Then Return
        Dim Comp As Boolean = Ctx.NbtComponent
        Select Case Key
            Case "rarity"
                For Each R In {"common", "uncommon", "rare", "epic"}
                    AddEnum(Out, """" & R & """", R & If(Comp, "", ""))
                Next
            Case "unbreakable", "hide_tooltip", "show_in_tooltip", "glowing", "silent", "no_ai", "invulnerable"
                If Comp Then
                    AddEnum(Out, "{}", "开启（组件写法：空对象即生效）")
                    AddEnum(Out, "true", "true")
                    AddEnum(Out, "false", "false")
                Else
                    AddEnum(Out, "1b", "开启")
                    AddEnum(Out, "0b", "关闭")
                End If
            Case "damage"
                For Each D In {"0", "1", "10", "50", "100", "500"}
                    AddEnum(Out, D, "已消耗耐久 " & D)
                Next
            Case "max_stack_size", "max_damage"
                For Each D In {"1", "16", "32", "64", "99", "100", "1000"}
                    AddEnum(Out, D, D & " 点")
                Next
            Case "custom_model_data"
                For Each D In {"0", "1", "2", "10"}
                    AddEnum(Out, D, "模型编号 " & D)
                Next
            Case "rgb"
                AddEnum(Out, "16711680", "红色")
                AddEnum(Out, "65280", "绿色")
                AddEnum(Out, "255", "蓝色")
                AddEnum(Out, "16777215", "白色")
                AddEnum(Out, "0", "黑色")
            Case "nutrition"
                For Each D In {"1", "2", "4", "6", "8"}
                    AddEnum(Out, D, "回复 " & D & " 点饥饿值")
                Next
            Case "saturation"
                AddEnum(Out, "0.6", "低")
                AddEnum(Out, "1.2", "中")
                AddEnum(Out, "2.4", "高")
            Case "id"
                '旧写法附魔：Enchantments:[{id:"…"
                For Each E In ModCommandRegistry.Enchantments
                    Dim Name As String = If(String.IsNullOrWhiteSpace(E.Name), E.Id.Replace("minecraft:", ""), E.Name)
                    Out.Add(New FillCandidate With {.Value = """" & FullId(E.Id) & """", .Title = Name, .SubText = E.Id, .Initials = E.Initials})
                Next
            Case "lvl"
                For I As Integer = 1 To 5
                    AddEnum(Out, I.ToString(), RomanLevel(I) & " 级")
                Next
            Case "blocks"
                AddEnum(Out, """minecraft:stone""", "石头")
                AddEnum(Out, """minecraft:dirt""", "泥土")
                AddEnum(Out, """minecraft:oak_planks""", "橡木木板")
                AddEnum(Out, "#minecraft:logs", "所有原木（标签）")
            Case "text"
                AddEnum(Out, """""", "空文本，自己填")
        End Select
    End Sub

    ''' <summary>取出 NBT 里「当前正在写值」的那个键名（最后一个 = 或 : 前面的那段）。</summary>
    Private Function LastNbtKey(Text As String) As String
        If String.IsNullOrEmpty(Text) Then Return ""
        Dim Quote As Char = Nothing
        Dim Cut As Integer = -1
        Dim Sep As Char = Nothing
        For I As Integer = 0 To Text.Length - 1
            Dim C As Char = Text(I)
            If Quote <> Nothing Then
                If C = Quote Then Quote = Nothing
            ElseIf C = """"c OrElse C = "'"c Then
                Quote = C
            ElseIf C = "="c OrElse C = ":"c Then
                Cut = I
                Sep = C
            End If
        Next
        If Cut < 0 Then Return ""
        '往回找到上一个分隔符，中间那段就是键名
        Dim StartIdx As Integer = 0
        Quote = Nothing
        For I As Integer = Cut - 1 To 0 Step -1
            Dim C As Char = Text(I)
            If C = ","c OrElse C = "{"c OrElse C = "["c Then
                StartIdx = I + 1
                Exit For
            End If
        Next
        Return Text.Substring(StartIdx, Cut - StartIdx).Trim().Trim(""""c, "'"c).ToLowerInvariant()
    End Function

    ''' <summary>补上 minecraft: 命名空间。</summary>
    Private Function FullId(Id As String) As String
        If String.IsNullOrEmpty(Id) Then Return Id
        If Id.Contains(":") Then Return Id
        Return "minecraft:" & Id
    End Function

    Private Sub AddKey(Out As List(Of FillCandidate), Value As String, Title As String, Hint As String)
        Out.Add(New FillCandidate With {.Value = Value, .Title = Title, .SubText = Hint, .Order = Out.Count})
    End Sub

    Private Function RomanLevel(N As Integer) As String
        Select Case N
            Case 1
                Return "I"
            Case 2
                Return "II"
            Case 3
                Return "III"
            Case 4
                Return "IV"
            Case 5
                Return "V"
            Case Else
                Return N.ToString()
        End Select
    End Function

    Private Sub AddEnum(Out As List(Of FillCandidate), Value As String, Hint As String)
        Out.Add(New FillCandidate With {.Value = Value, .Title = Value, .SubText = Hint})
    End Sub

    Private Sub AddUniqueCandidate(Out As List(Of FillCandidate), Value As String, Title As String, SubText As String)
        For Each C In Out
            If C.Value = Value Then Return
        Next
        Out.Add(New FillCandidate With {.Value = Value, .Title = If(Title.Length > 0, Title, Value), .SubText = SubText})
    End Sub

    Private Sub FromPlain(Out As List(Of FillCandidate), Prefix As String, Ids As String())
        For Each Id In Ids
            Out.Add(New FillCandidate With {.Value = Prefix & Id, .Title = Prefix & Id, .SubText = ""})
        Next
    End Sub

    ''' <summary>
    ''' 注册表条目 → 候选。
    ''' <para/>带查询时先在「预计算的小写串」上粗筛，只有可能命中的才创建候选对象：
    ''' 物品表有上千条，以前每次按键都要把整张表变成候选对象、再逐条 <c>ToLowerInvariant</c>
    ''' 三遍，然后整体排序 —— 这就是指令台打字时掉帧的主因。
    ''' </summary>
    Private Sub FromEntries(Source As List(Of McIdEntry), Out As List(Of FillCandidate), Optional Query As String = Nothing)
        If Source Is Nothing Then Return
        Dim Q As String = If(Query, "").Trim().ToLowerInvariant()
        If Q.Length = 0 Then
            For Each E In Source
                Out.Add(New FillCandidate With {
                    .Value = E.Id,
                    .Title = If(String.IsNullOrWhiteSpace(E.Name), E.Id, E.Name),
                    .SubText = E.Id,
                    .Initials = E.Initials
                })
            Next
            Return
        End If
        For Each E In Source
            If Not EntryMayMatch(E, Q) Then Continue For
            Out.Add(New FillCandidate With {
                .Value = E.Id,
                .Title = If(String.IsNullOrWhiteSpace(E.Name), E.Id, E.Name),
                .SubText = E.Id,
                .Initials = E.Initials
            })
        Next
    End Sub

    ''' <summary>
    ''' 条目是否「有可能」被这个查询命中（ID / 中文名 / 拼音首字母）。
    ''' <para/>判定与 <see cref="ScoreCandidate"/> 的命中面完全一致，只是用预计算的小写串，
    ''' 所以前置筛掉的一定不会出现在结果里，不会漏候选。
    ''' </summary>
    Private Function EntryMayMatch(E As McIdEntry, Q As String) As Boolean
        If E Is Nothing Then Return False
        If String.IsNullOrEmpty(E.IdLower) AndAlso String.IsNullOrEmpty(E.NameLower) Then Return True '没有预计算就不敢跳，交给统一过滤
        If E.IdLower.IndexOf(Q, StringComparison.Ordinal) >= 0 Then Return True
        If E.NameLower.IndexOf(Q, StringComparison.Ordinal) >= 0 Then Return True
        If Not String.IsNullOrEmpty(E.Initials) AndAlso E.Initials.IndexOf(Q, StringComparison.Ordinal) >= 0 Then Return True
        Return False
    End Function

    ''' <summary>候选结果的条数上限（界面一次只显示几十条，多出来的只是白排白存）。</summary>
    Public Const MaxCandidateHits As Integer = 400

    ''' <summary>按关键词过滤并排序：置顶项 → 前缀命中 → 包含命中 → 结构性候选。</summary>
    Public Function FilterCandidates(Source As List(Of FillCandidate), Query As String) As List(Of FillCandidate)
        '候选面板一次最多也只显示几十条，结果封顶避免「打一个字母」时把上千条全部排完再交给界面
        Dim Q As String = If(Query, "").Trim().ToLowerInvariant()
        Dim Hits As New List(Of KeyValuePair(Of Integer, FillCandidate))
        For Each C In Source
            If C.PinnedTop Then
                '引导项（加入 NBT 内容）永远在最前，且不参与关键词过滤
                Hits.Add(New KeyValuePair(Of Integer, FillCandidate)(-100, C))
            ElseIf C.AlwaysShow Then
                '「结束」「继续加条件」这类结构性候选不参与过滤，固定排在后面
                Hits.Add(New KeyValuePair(Of Integer, FillCandidate)(90, C))
            Else
                Dim Score As Integer = ScoreCandidate(C, Q)
                If Score >= 0 Then Hits.Add(New KeyValuePair(Of Integer, FillCandidate)(Score, C))
            End If
        Next
        Hits.Sort(AddressOf CompareCandidateHit)
        Dim Count As Integer = Math.Min(Hits.Count, MaxCandidateHits)
        Dim Out As New List(Of FillCandidate)(Count)
        For I As Integer = 0 To Count - 1
            Out.Add(Hits(I).Value)
        Next
        Return Out
    End Function
    Private Function CompareCandidateHit(A As KeyValuePair(Of Integer, FillCandidate), B As KeyValuePair(Of Integer, FillCandidate)) As Integer
        If A.Key <> B.Key Then Return A.Key.CompareTo(B.Key)
        '同分时按候选自带的顺序（条件名、组件名保持固定次序）
        If A.Value.Order <> B.Value.Order Then Return A.Value.Order.CompareTo(B.Value.Order)
        '再同分时短名字优先（钻石 排在 钻石剑 前面）
        Dim LenA As Integer = If(A.Value.Title, "").Length
        Dim LenB As Integer = If(B.Value.Title, "").Length
        If LenA <> LenB Then Return LenA.CompareTo(LenB)
        Return String.Compare(A.Value.Title, B.Value.Title, StringComparison.Ordinal)
    End Function

    ''' <summary>
    ''' 0 前缀命中 / 1 包含命中 / 2 拼音首字母命中 / -1 不命中。
    ''' <para/>全部改成原位忽略大小写比较：以前每条候选都要生成三个小写副本（Title / Value / SubText），
    ''' 候选上千时就是一次按键几千个小字符串，全压在 UI 线程上。
    ''' </summary>
    Private Function ScoreCandidate(C As FillCandidate, Q As String) As Integer
        If Q.Length = 0 Then Return 1
        Dim Title As String = If(C.Title, "")
        Dim Value As String = If(C.Value, "")
        If Title.StartsWith(Q, StringComparison.OrdinalIgnoreCase) OrElse Value.StartsWith(Q, StringComparison.OrdinalIgnoreCase) Then Return 0
        '忽略命名空间再比一次前缀，输入 dia 时 minecraft:diamond 排在前面
        Dim Bare As String = Value
        If Bare.StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase) Then Bare = Bare.Substring(10)
        If Bare.StartsWith(Q, StringComparison.OrdinalIgnoreCase) Then Return 0
        If Title.IndexOf(Q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return 1
        If Value.IndexOf(Q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return 1
        If Not String.IsNullOrEmpty(C.Initials) Then
            '拼音首字母：完全相同 → 前缀命中 → 包含命中（zs 时「钻石」最靠前）
            If C.Initials.Equals(Q, StringComparison.Ordinal) Then Return 2
            If C.Initials.StartsWith(Q, StringComparison.Ordinal) Then Return 3
            If C.Initials.IndexOf(Q, StringComparison.Ordinal) >= 0 Then Return 4
        End If
        If C.SubText IsNot Nothing AndAlso C.SubText.IndexOf(Q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return 5
        Return -1
    End Function

    ''' <summary>候选是不是「还没写完」：以 [ { = , : 结尾时不补空格，方便接着输入。</summary>
    Private Function EndsOpen(Value As String) As Boolean
        If String.IsNullOrEmpty(Value) Then Return False
        Select Case Value(Value.Length - 1)
            Case "["c, "{"c, "="c, ","c, ":"c
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>
    ''' 把候选填进输入串。
    ''' <paramref name="MergeSpaceBefore"/> 为 True 时把光标前那个空格吃掉
    ''' （「加入 NBT 内容」贴在物品 ID 后面用，避免 NBT 变成独立参数）。
    ''' </summary>
    Public Function ApplyCandidate(Ctx As FillContext, Value As String, Optional InsertOnly As Boolean = False,
                                   Optional MergeSpaceBefore As Boolean = False) As String
        If Ctx Is Nothing Then Return Value
        Dim Text As String = If(Ctx.Input, "")
        Dim Start As Integer
        Dim EndIdx As Integer
        If InsertOnly Then
            '结构性候选只往末尾追加，不覆盖已经填好的值
            Start = Math.Min(Ctx.TokenEnd, Text.Length)
            EndIdx = Start
        Else
            Start = Math.Min(Ctx.TokenStart, Text.Length)
            EndIdx = Math.Min(Ctx.TokenEnd, Text.Length)
        End If
        '顺手把前面那个空格吃掉，贴完就是 diamond_sword[
        If (Ctx.MergeSpaceBefore OrElse MergeSpaceBefore) AndAlso Start > 0 AndAlso Text(Start - 1) = " "c Then
            Start -= 1
        End If
        '追加型候选如果起点后面本来就有空格，跳过它，避免出现两个空格
        If InsertOnly Then
            While EndIdx < Text.Length AndAlso Text(EndIdx) = " "c
                EndIdx += 1
            End While
        End If
        Dim After As String = Text.Substring(EndIdx)
        Dim Result As String = Text.Substring(0, Start) & Value & After
        'NBT 里是继续往下写，不补空格
        If Ctx.NoSpaceAfter Then Return Result
        '以 [ { = , : 结尾的候选后面不能补空格，否则会把这个词截断（@e[ + 空格 → type= 就成了新词）
        If EndsOpen(Value) Then Return Result
        '后面紧跟的如果不是空格，就补一个，方便直接接着敲下一个参数
        Dim TailStart As Integer = Start + Value.Length
        If TailStart >= Result.Length Then
            Result &= " "
        ElseIf Result(TailStart) <> " "c Then
            Result = Result.Substring(0, TailStart) & " " & Result.Substring(TailStart)
        End If
        Return Result
    End Function

    ''' <summary>轻量校验：参数个数、坐标格式之类，返回提示文字（空串表示没问题）。</summary>
    Public Function Validate(Input As String, Ctx As FillContext) As String
        If String.IsNullOrWhiteSpace(Input) Then Return ""
        If Ctx Is Nothing OrElse Ctx.Command Is Nothing Then Return ""
        Dim Toks As List(Of TokenSpan) = TokenizeSpans(Input)
        If Toks.Count <= 1 Then Return ""
        '算出这条指令最多能写多少个词（坐标类参数按占多个词计算）
        Dim MaxTokens As Integer = 0
        For Each Line In SyntaxesOf(Ctx.Command)
            Dim Slots As List(Of FillSlot) = CompileSyntax(Line)
            Dim N As Integer = 0
            For Each S In Slots
                N += If(S.IsArg, ArgTokenCount(S.Text), 1)
            Next
            MaxTokens = Math.Max(MaxTokens, N)
        Next
        If MaxTokens > 0 AndAlso Toks.Count > MaxTokens Then
            Return $"参数比语法多（{Ctx.Command.Name} 最多 {MaxTokens} 个词）"
        End If
        Return ""
    End Function

End Module
