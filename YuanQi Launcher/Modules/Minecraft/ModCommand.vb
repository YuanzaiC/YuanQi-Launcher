''' <summary>
''' 一条 Minecraft 指令的说明（用于工具箱「指令查询」）。
''' </summary>
Public Class McCommand

    ''' <summary>指令名，不含斜杠。</summary>
    Public Property Name As String = ""
    ''' <summary>分类：玩家 / 世界 / 物品 / 实体 / 数据 / 服务器 / 其他。</summary>
    Public Property Category As String = "其他"
    ''' <summary>所需权限等级：0 任何玩家、2 管理员、3 服主、4 仅控制台。</summary>
    Public Property Level As Integer = 2
    ''' <summary>功能说明。</summary>
    Public Property Description As String = ""
    ''' <summary>语法行；参数用 {名称} 标记。</summary>
    Public Property Syntaxes As New List(Of String)
    ''' <summary>参数名 → 说明。</summary>
    Public Property Args As New Dictionary(Of String, String)
    ''' <summary>示例。</summary>
    Public Property Example As String = ""
    ''' <summary>额外搜索关键词（别名等）。</summary>
    Public Property Keywords As String = ""
    ''' <summary>
    ''' 预先拼好的「全部可搜索文本」，搜索时只查这一个串。
    ''' <para/>以前每次按键都要遍历 Name / Keywords / Description / Category / Example /
    ''' LegacyExample / 每条语法 / 每个参数名和说明，一个字符一个字符地 IndexOf，
    ''' 几百条指令 × 十几次调用，每敲一个键都要跑一遍。现在只查一个串。
    ''' </summary>
    Public Property SearchBlob As String = ""
    ''' <summary>SearchBlob 的小写版本（搜索统一按小写比较，避免每次 ToLower）。</summary>
    Public Property SearchBlobLower As String = ""
    ''' <summary>名称 / 分类的拼音首字母，用于 zl → 指令 这类拼音搜索。</summary>
    Public Property SearchInitials As String = ""
    ''' <summary>
    ''' 这条指令从哪个版本开始存在。
    ''' <para/>三段都要能表达：1.21.6 的 dialog、1.21.9 的 fetchprofile，
    ''' 只记到 minor 会把它们错算成 1.21 就有。
    ''' </summary>
    Public Property SinceMajor As Integer = 0
    Public Property SinceMinor As Integer = 0
    Public Property SinceBuild As Integer = 0
    ''' <summary>
    ''' 这条指令在某版本之前被移除（例如 1.13 删掉了一大批旧指令）。0 表示仍在。
    ''' </summary>
    Public Property UntilMajor As Integer = 0
    Public Property UntilMinor As Integer = 0
    Public Property UntilBuild As Integer = 0
    ''' <summary>
    ''' 旧版（1.13 之前）的语法行；有值时低版本实例优先用这套。
    ''' <para/>1.13 是「扁平化」分水岭：物品/方块从数字 ID 改成带命名空间的字符串，
    ''' give、setblock 这些指令的写法完全不同，不能一套语法套所有版本。
    ''' </summary>
    Public Property LegacySyntaxes As New List(Of String)
    ''' <summary>旧版示例。</summary>
    Public Property LegacyExample As String = ""

    ''' <summary>
    ''' 拼出搜索用的文本块（由 BuildCommands 结束时统一调用一次）。
    ''' 改完指令表后必须重算，否则搜索不到新内容。
    ''' </summary>
    Public Sub RebuildSearchBlob()
        Dim Sb As New Text.StringBuilder()
        Sb.Append(Name).Append(vbLf)
        Sb.Append(Category).Append(vbLf)
        Sb.Append(Description).Append(vbLf)
        Sb.Append(Keywords).Append(vbLf)
        Sb.Append(Example).Append(vbLf)
        Sb.Append(LegacyExample).Append(vbLf)
        For Each Line In Syntaxes
            Sb.Append(Line).Append(vbLf)
        Next
        For Each Line In LegacySyntaxes
            Sb.Append(Line).Append(vbLf)
        Next
        For Each A As KeyValuePair(Of String, String) In Args
            Sb.Append(A.Key).Append(vbLf)
            Sb.Append(A.Value).Append(vbLf)
        Next
        SearchBlob = Sb.ToString()
        SearchBlobLower = SearchBlob.ToLowerInvariant()
        SearchInitials = (ModPinyin.Initials(Name) & " " & ModPinyin.Initials(Category)).Trim()
    End Sub

    ''' <summary>当前实例能不能用这条指令（取不到版本时一律当作能用）。</summary>
    Public Function AvailableIn(Vanilla As Version) As Boolean
        If Vanilla Is Nothing Then Return True
        If SinceMajor > 0 Then
            If CompareVer(Vanilla, SinceMajor, SinceMinor, SinceBuild) < 0 Then Return False
        End If
        If UntilMajor > 0 Then
            If CompareVer(Vanilla, UntilMajor, UntilMinor, UntilBuild) >= 0 Then Return False
        End If
        Return True
    End Function

    ''' <summary>把「主.次.三段」和 Version 比大小：小于返回 -1，相等 0，大于 1。</summary>
    Private Shared Function CompareVer(V As Version, Major As Integer, Minor As Integer, Build As Integer) As Integer
        If V.Major <> Major Then Return If(V.Major < Major, -1, 1)
        If V.Minor <> Minor Then Return If(V.Minor < Minor, -1, 1)
        If V.Build <> Build Then Return If(V.Build < Build, -1, 1)
        Return 0
    End Function

    ''' <summary>
    ''' 按版本取该用的语法行：1.13 之前有旧写法就用旧写法。
    ''' <para/>注意不能写 <c>Vanilla.Major &lt; 13</c>：<c>Version</c> 把 "1.21" 解析成
    ''' Major=1 / Minor=21，所以对 1.x 全线这个条件都成立，会把新语法也当成旧写法。
    ''' 必须按「主.次」整体比较。
    ''' </summary>
    Public Function SyntaxesFor(Vanilla As Version) As List(Of String)
        If LegacySyntaxes Is Nothing OrElse LegacySyntaxes.Count = 0 Then Return Syntaxes
        If Vanilla Is Nothing Then Return Syntaxes
        '1.13 之前用旧写法
        If CompareVer(Vanilla, 1, 13, 0) < 0 Then Return LegacySyntaxes
        Return Syntaxes
    End Function

    ''' <summary>按版本取示例。</summary>
    Public Function ExampleFor(Vanilla As Version) As String
        If LegacyExample = "" OrElse Vanilla Is Nothing Then Return Example
        If CompareVer(Vanilla, 1, 13, 0) < 0 Then Return LegacyExample
        Return Example
    End Function

End Class

''' <summary>
''' 内置的 Minecraft 指令表（Java 版 1.21 前后的常用指令）。
''' </summary>
Public Module ModCommand

    ''' <summary>全部指令，按分类与常用程度排序。</summary>
    Public ReadOnly Commands As List(Of McCommand) = BuildCommands()

    ''' <summary>所有出现过的分类（保持表内顺序）。</summary>
    Public ReadOnly Categories As List(Of String) = GetCategories()

    ''' <summary>
    ''' 指令查询页可选的目标版本（新 → 旧）。
    ''' <para/>只列「指令写法真的变过」的版本，不是所有 MC 版本：1.13 扁平化、
    ''' 1.14 loot、1.17 item、1.20.5 物品组件、1.21.2 拆分 tool/food ——
    ''' 这些才是分水岭，中间的补丁版写法完全一样，列出来只会让列表变长。
    ''' <para/>26.x 是 2026 年起的新版本号规则（与种子地图页保持一致）。
    ''' </summary>
    Public ReadOnly VersionNames As New List(Of String) From {
        "26.4", "26.3", "26.2", "26.1", "26.0",
        "1.21.9", "1.21.6", "1.21.5", "1.21.4", "1.21.2", "1.21", "1.20.5", "1.20",
        "1.19", "1.18", "1.17", "1.16", "1.15", "1.14", "1.13", "1.12",
        "1.11", "1.10", "1.9", "1.8", "1.7", "1.6", "1.5", "1.4", "1.3", "1.2", "1.1", "1.0"}

    ''' <summary>把 "1.20.5" 这样的显示名解析成可比较的 Version；失败返回 Nothing。</summary>
    Public Function ParseVersion(Name As String) As Version
        If String.IsNullOrWhiteSpace(Name) Then Return Nothing
        Dim Text As String = Name.Trim()
        If Text.StartsWith("Java", StringComparison.OrdinalIgnoreCase) Then Text = Text.Substring(4).Trim()
        If Text.StartsWith("版", StringComparison.Ordinal) Then Text = Text.Substring(1).Trim()
        Dim Parts() As String = Text.Split("."c)
        If Parts.Length < 2 Then Return Nothing
        Dim Major As Integer, Minor As Integer
        If Not Integer.TryParse(Parts(0), Major) Then Return Nothing
        If Not Integer.TryParse(Parts(1), Minor) Then Return Nothing
        Dim Build As Integer = 0
        If Parts.Length >= 3 Then Integer.TryParse(Parts(2), Build)
        Return New Version(Major, Minor, Build)
    End Function

    ''' <summary>按显示名找下标，找不到返回 -1。</summary>
    Public Function IndexOfVersionName(Name As String) As Integer
        For I As Integer = 0 To VersionNames.Count - 1
            If String.Equals(VersionNames(I), Name, StringComparison.OrdinalIgnoreCase) Then Return I
        Next
        Return -1
    End Function

    ''' <summary>
    ''' 找一个和给定版本最接近的列表项下标：优先「不大于它的最新一项」。
    ''' 实例是 1.20.1 时定位到 1.20；实例是 1.21.4 时定位到 1.21.4；
    ''' 实例比列表里最新的还新（例如 26.9）时用第一项。
    ''' <para/>解析不出数字的（快照 25w14a 之类）返回 0，落到最新写法上——
    ''' 快照基本都在跟最新版，比落回 1.0 合理得多。
    ''' </summary>
    Public Function NearestVersionIndex(Target As Version) As Integer
        If VersionNames.Count = 0 Then Return -1
        If Target Is Nothing Then Return 0
        Dim Parsed As Integer = 0
        For I As Integer = 0 To VersionNames.Count - 1
            Dim V As Version = ParseVersion(VersionNames(I))
            If V Is Nothing Then Continue For
            Parsed += 1
            If V <= Target Then Return I
        Next
        If Parsed = 0 Then Return 0
        '比列表里最旧的还旧：用最后一项
        Return VersionNames.Count - 1
    End Function

    Private Function GetCategories() As List(Of String)
        Dim Out As New List(Of String) From {"全部"}
        For Each C In Commands
            If Not Out.Contains(C.Category) Then Out.Add(C.Category)
        Next
        Return Out
    End Function

    ''' <summary>权限等级的显示文字。</summary>
    Public Function LevelText(Level As Integer) As String
        Select Case Level
            Case 0
                Return "任何玩家"
            Case 2
                Return "需要管理员"
            Case 3
                Return "需要服主"
            Case 4
                Return "仅控制台"
            Case Else
                Return $"权限等级 {Level}"
        End Select
    End Function

    Private Function Cmd(Name As String, Category As String, Level As Integer, Description As String,
                         Syntaxes As String(), Args As String(),
                         Optional Example As String = "", Optional Keywords As String = "") As McCommand
        Dim C As New McCommand With {
            .Name = Name,
            .Category = Category,
            .Level = Level,
            .Description = Description,
            .Example = Example,
            .Keywords = Keywords
        }
        If Syntaxes IsNot Nothing Then
            For Each Line In Syntaxes
                C.Syntaxes.Add(Line)
            Next
        End If
        If Args IsNot Nothing Then
            For I = 0 To Args.Length - 2 Step 2
                C.Args(Args(I)) = Args(I + 1)
            Next
        End If
        Return C
    End Function

    ''' <summary>
    ''' 给一条指令补上版本信息与旧版语法。
    ''' <para/><paramref name="SinceMajor"/>/<paramref name="SinceMinor"/>/<paramref name="SinceBuild"/>
    ''' 表示从哪个版本起存在；<paramref name="LegacySyntax"/> 是 1.13 之前那套写法（数字 ID 时代）。
    ''' </summary>
    Private Sub Ver(C As McCommand, SinceMajor As Integer, SinceMinor As Integer,
                    Optional SinceBuild As Integer = 0,
                    Optional UntilMajor As Integer = 0, Optional UntilMinor As Integer = 0,
                    Optional LegacySyntax As String() = Nothing, Optional LegacyExample As String = "")
        C.SinceMajor = SinceMajor
        C.SinceMinor = SinceMinor
        C.SinceBuild = SinceBuild
        C.UntilMajor = UntilMajor
        C.UntilMinor = UntilMinor
        If LegacySyntax IsNot Nothing Then
            For Each Line In LegacySyntax
                C.LegacySyntaxes.Add(Line)
            Next
        End If
        C.LegacyExample = LegacyExample
    End Sub

    Private Function BuildCommands() As List(Of McCommand)
        Dim L As New List(Of McCommand)

        '================ 物品 ================

        L.Add(Cmd("give", "物品", 2, "把指定物品直接放进玩家背包。",
                  {"/give {目标玩家} {物品} {数量}"},
                  {"目标玩家", "给予对象。可用 @s 自己、@a 全部玩家、@p 最近的玩家、@r 随机玩家，也可以写玩家名。",
                   "物品", "物品 ID，例如 minecraft:diamond_sword、minecraft:apple，后面可以跟 NBT 数据。",
                   "数量", "要给予的数量，省略时为 1。"},
                  "/give @s minecraft:diamond 64"))
        '1.13 之前是数字 ID + 损伤值的老写法
        Ver(L(L.Count - 1), 0, 0,
            LegacySyntax:={"/give {目标玩家} {物品数字ID} {数量} {损伤值} {NBT}"},
            LegacyExample:="/give @s 264 64 0 {display:{Name:""钻石""}}")

        L.Add(Cmd("clear", "物品", 2, "清空玩家背包，或只清掉指定物品。",
                  {"/clear {目标玩家} {物品} {最大数量}"},
                  {"目标玩家", "要清理的玩家，@a 表示所有玩家。",
                   "物品", "只清理这一种物品，省略时清空整个背包。",
                   "最大数量", "最多清理多少个，省略时全部清掉。"},
                  "/clear @s minecraft:stone"))
        Ver(L(L.Count - 1), 0, 0,
            LegacySyntax:={"/clear {目标玩家} {物品数字ID} {最大数量}"},
            LegacyExample:="/clear @s 1 10")

        L.Add(Cmd("enchant", "物品", 2, "给手持物品附加附魔。",
                  {"/enchant {目标玩家} {附魔} {等级}"},
                  {"目标玩家", "手持物品的玩家，通常写 @s。",
                   "附魔", "附魔 ID，例如 sharpness 锋利、protection 保护、mending 经验修补。",
                   "等级", "附魔等级，不能超过该附魔自身的上限。"},
                  "/enchant @s minecraft:sharpness 5"))
        Ver(L(L.Count - 1), 0, 0,
            LegacySyntax:={"/enchant {目标玩家} {附魔数字ID} {等级}"},
            LegacyExample:="/enchant @s 16 5")

        L.Add(Cmd("item", "物品", 2, "替换或修改容器方块、实体背包里的物品（1.17+）。",
                  {"/item replace block {x} {y} {z} {槽位} with {物品} {数量}",
                   "/item replace entity {目标} {槽位} with {物品} {数量}"},
                  {"x", "方块容器的 X 坐标，可用 ~ 表示相对位置。",
                   "y", "方块容器的 Y 坐标。",
                   "z", "方块容器的 Z 坐标。",
                   "目标", "拥有背包的实体，通常写 @s。",
                   "槽位", "容器中的槽位名，例如 container.0 ~ container.26、weapon.mainhand、armor.head。",
                   "物品", "要放入的物品 ID。",
                   "数量", "放入的数量，省略时为 1。"},
                  "/item replace entity @s weapon.mainhand with minecraft:netherite_sword"))
        '1.17 才加入
        Ver(L(L.Count - 1), 1, 17)

        L.Add(Cmd("loot", "物品", 2, "把战利品表抽出来的结果给玩家、放进容器或丢在地上。",
                  {"/loot give {目标玩家} loot {战利品表}"},
                  {"目标玩家", "接收物品的玩家。",
                   "战利品表", "战利品表 ID，例如 minecraft:chests/simple_dungeon。"},
                  "/loot give @s loot minecraft:chests/simple_dungeon"))
        '1.14 才加入
        Ver(L(L.Count - 1), 1, 14)

        L.Add(Cmd("recipe", "物品", 2, "给予或收回玩家的合成配方。",
                  {"/recipe give {目标玩家} {配方}"},
                  {"目标玩家", "目标玩家，@a 表示所有玩家。",
                   "配方", "配方 ID，或 * 表示全部配方。"},
                  "/recipe give @s *"))
        '1.12 才加入
        Ver(L(L.Count - 1), 1, 12)

        '================ 玩家 ================

        L.Add(Cmd("tp", "玩家", 2, "把实体传送到某个坐标，或传送到另一个实体身边。",
                  {"/tp {目标} {x} {y} {z}", "/tp {目标} {目的地}"},
                  {"目标", "被传送的实体，可以写玩家名，也可以用 @s、@p、@a、@e[type=…] 这类选择器。",
                   "目的地", "要传送到的实体，例如另一名玩家或 @e[type=villager,limit=1]。",
                   "x", "目标 X 坐标，用 ~ 表示相对当前位置，^ 表示相对朝向。",
                   "y", "目标 Y 坐标（高度）。",
                   "z", "目标 Z 坐标。"},
                  "/tp @s 100 64 -200", "teleport 传送"))

        L.Add(Cmd("gamemode", "玩家", 2, "切换游戏模式。",
                  {"/gamemode {模式} {目标玩家}"},
                  {"模式", "survival 生存、creative 创造、adventure 冒险、spectator 旁观，也可用简写 s / c / a / sp。",
                   "目标玩家", "要切换的玩家，省略时为自己。"},
                  "/gamemode creative @a"))

        L.Add(Cmd("defaultgamemode", "玩家", 2, "设置新玩家进入世界时的默认游戏模式。",
                  {"/defaultgamemode {模式}"},
                  {"模式", "survival / creative / adventure / spectator。"},
                  "/defaultgamemode survival"))

        L.Add(Cmd("spawnpoint", "玩家", 2, "设置玩家的重生点。",
                  {"/spawnpoint {目标玩家} {坐标} {角度}"},
                  {"目标玩家", "要设置重生点的玩家。",
                   "坐标", "重生位置，省略时为玩家当前位置。",
                   "角度", "重生时面朝的方向，例如 0 0。"},
                  "/spawnpoint @s 0 64 0"))

        L.Add(Cmd("spectate", "玩家", 2, "以旁观者视角观察某个实体。",
                  {"/spectate {目标}"},
                  {"目标", "要观察的实体，省略时退出观察。"},
                  "/spectate Steve"))
        '1.15 才加入
        Ver(L(L.Count - 1), 1, 15)

        L.Add(Cmd("xp", "玩家", 2, "给予、设置或查询经验值与等级。",
                  {"/xp add {目标玩家} {数量}", "/xp set {目标玩家} {数量}", "/xp query {目标玩家} {查询项}"},
                  {"目标玩家", "目标玩家，@a 表示所有玩家。",
                   "数量", "经验点数；加 L 后缀表示等级，例如 30L。",
                   "查询项", "level 等级 或 points 点数。"},
                  "/xp add @s 30L", "experience 经验"))

        L.Add(Cmd("spreadplayers", "玩家", 2, "把玩家随机分散到一片区域里。",
                  {"/spreadplayers {中心} {扩散距离} {最大范围} {是否同队} {目标}"},
                  {"中心", "区域中心坐标，例如 0 0。",
                   "扩散距离", "玩家之间的最小间隔（格）。",
                   "最大范围", "从中心向外扩散的最大半径。",
                   "是否同队", "true 时同队玩家会被分到一起。",
                   "目标", "要被分散的玩家。"},
                  "/spreadplayers 0 0 10 100 false @a"))

        '================ 世界 ================

        L.Add(Cmd("time", "世界", 2, "查询或修改世界时间。",
                  {"/time set {时间}", "/time add {时间}", "/time query {查询项}"},
                  {"时间", "day 白天、noon 正午、night 夜晚、midnight 午夜，也可以写 0~24000 的刻度值。",
                   "查询项", "daytime 当天时间、day 已过天数、gametime 世界总时间。"},
                  "/time set day"))

        L.Add(Cmd("weather", "世界", 2, "设置当前天气。",
                  {"/weather {天气} {持续时间}"},
                  {"天气", "clear 晴天、rain 下雨、thunder 雷雨。",
                   "持续时间", "持续多少秒，省略时随机（大约 5~15 分钟）。"},
                  "/weather clear 600"))

        L.Add(Cmd("gamerule", "世界", 2, "查看或修改游戏规则。",
                  {"/gamerule {规则名}", "/gamerule {规则名} {值}"},
                  {"规则名", "例如 keepInventory 死亡不掉落、doDaylightCycle 昼夜循环、mobGriefing 生物破坏。",
                   "值", "true / false，或具体数字（视规则而定）。"},
                  "/gamerule keepInventory true"))

        L.Add(Cmd("difficulty", "世界", 2, "设置游戏难度。",
                  {"/difficulty {难度}"},
                  {"难度", "peaceful 和平、easy 简单、normal 普通、hard 困难。"},
                  "/difficulty hard"))

        L.Add(Cmd("seed", "世界", 2, "显示当前世界的种子。",
                  {"/seed"}, Nothing, "/seed", "种子 world seed"))

        L.Add(Cmd("setworldspawn", "世界", 2, "设置世界出生点。",
                  {"/setworldspawn {坐标} {角度}"},
                  {"坐标", "新的出生点坐标，省略时为当前位置。",
                   "角度", "出生时面朝的方向。"},
                  "/setworldspawn 0 64 0"))

        L.Add(Cmd("locate", "世界", 2, "定位最近的指定结构、生物群系或兴趣点。",
                  {"/locate structure {结构}", "/locate biome {生物群系}", "/locate poi {兴趣点}"},
                  {"结构", "结构 ID，例如 minecraft:village_plains、minecraft:ancient_city。",
                   "生物群系", "生物群系 ID，例如 minecraft:cherry_grove。",
                   "兴趣点", "兴趣点类型，例如 minecraft:armorer。"},
                  "/locate structure minecraft:ancient_city"))

        L.Add(Cmd("forceload", "世界", 2, "强制加载或取消加载区块，让远处机器继续运行。",
                  {"/forceload add {起点} {终点}", "/forceload remove {起点} {终点}", "/forceload query"},
                  {"起点", "区块范围的起点（方块坐标）。",
                   "终点", "区块范围的终点（方块坐标）。"},
                  "/forceload add 0 0 512 512"))

        L.Add(Cmd("worldborder", "世界", 2, "设置世界边界的大小与位置。",
                  {"/worldborder set {直径} {时间}"},
                  {"直径", "边界的边长（格）。",
                   "时间", "用多少秒平滑变化到目标大小。"},
                  "/worldborder set 2000 30"))

        L.Add(Cmd("fill", "世界", 2, "用方块填充一块长方体区域。",
                  {"/fill {起点} {终点} {方块} {填充方式}"},
                  {"起点", "区域的一个对角坐标。",
                   "终点", "区域的对角坐标。",
                   "方块", "要填充的方块 ID，例如 minecraft:stone。",
                   "填充方式", "replace 全部替换、keep 只填空气、hollow 挖空内部、outline 只填外壳。"},
                  "/fill ~-5 ~-1 ~-5 ~5 ~-1 ~5 minecraft:stone"))

        L.Add(Cmd("fillbiome", "世界", 2, "修改一块区域的生物群系（1.19.4+）。",
                  {"/fillbiome {起点} {终点} {生物群系}"},
                  {"起点", "区域的一个对角坐标。",
                   "终点", "区域的对角坐标。",
                   "生物群系", "目标生物群系 ID。"},
                  "/fillbiome ~-10 ~-2 ~-10 ~10 ~2 ~10 minecraft:cherry_grove"))

        L.Add(Cmd("setblock", "世界", 2, "在指定位置放置一个方块。",
                  {"/setblock {坐标} {方块} {替换方式}"},
                  {"坐标", "放置位置。",
                   "方块", "方块 ID，可以带方块状态或 NBT。",
                   "替换方式", "replace 覆盖、keep 只在空气处放置、destroy 先破坏再放置。"},
                  "/setblock ~ ~ ~ minecraft:chest"))

        L.Add(Cmd("clone", "世界", 2, "把一块区域整体复制到另一个位置。",
                  {"/clone {起点} {终点} {目标位置} {复制方式}"},
                  {"起点", "源区域的一个对角坐标。",
                   "终点", "源区域的对角坐标。",
                   "目标位置", "目标区域的下角坐标。",
                   "复制方式", "replace 覆盖、masked 只复制非空气、filtered 只复制指定方块。"},
                  "/clone ~-5 ~ ~-5 ~5 ~5 ~5 ~10 ~ ~"))

        L.Add(Cmd("place", "世界", 2, "放置结构、地物或拼图模板。",
                  {"/place structure {结构} {坐标}", "/place feature {地物} {坐标}"},
                  {"结构", "结构 ID，例如 minecraft:village_plains。",
                   "地物", "地物 ID，例如 minecraft:oak_tree。",
                   "坐标", "放置位置。"},
                  "/place structure minecraft:village_plains ~ ~ ~"))

        L.Add(Cmd("particle", "世界", 2, "在指定位置生成粒子效果。",
                  {"/particle {粒子} {坐标} {扩散} {速度} {数量}"},
                  {"粒子", "粒子 ID，例如 minecraft:flame、minecraft:happy_villager。",
                   "坐标", "生成位置。",
                   "扩散", "粒子的散布范围（三个方向）。",
                   "速度", "粒子速度，0 表示静止。",
                   "数量", "生成多少个粒子。"},
                  "/particle minecraft:flame ~ ~1 ~ 0.2 0.2 0.2 0 20"))

        L.Add(Cmd("playsound", "世界", 2, "在指定位置播放音效。",
                  {"/playsound {音效} {音源} {目标玩家} {坐标} {音量} {音调}"},
                  {"音效", "音效 ID，例如 minecraft:entity.player.levelup。",
                   "音源", "master / music / record / weather / block / hostile / neutral / player / ambient / voice。",
                   "目标玩家", "能听到这个音效的玩家。",
                   "坐标", "声音来源位置。",
                   "音量", "音量，超过 1 会扩大可听范围。",
                   "音调", "音调，1 为原调。"},
                  "/playsound minecraft:entity.player.levelup master @a ~ ~ ~ 1 1"))

        L.Add(Cmd("stopsound", "世界", 2, "停止正在播放的音效。",
                  {"/stopsound {目标玩家} {音源} {音效}"},
                  {"目标玩家", "要停止声音的玩家。",
                   "音源", "同上，* 表示全部音源。",
                   "音效", "要停止的音效 ID，省略时停止该音源下所有声音。"},
                  "/stopsound @a master"))

        '================ 实体 ================

        L.Add(Cmd("summon", "实体", 2, "在指定位置生成一个实体。",
                  {"/summon {实体} {坐标} {NBT数据}"},
                  {"实体", "实体 ID，例如 minecraft:zombie、minecraft:armor_stand、minecraft:item。",
                   "坐标", "生成位置，用 ~ 表示相对坐标。",
                   "NBT数据", "可选，实体的 NBT 标签，例如 {NoAI:1b}。"},
                  "/summon minecraft:zombie ~ ~ ~ {NoAI:1b}"))

        L.Add(Cmd("kill", "实体", 2, "清除（杀死）指定实体。",
                  {"/kill {目标}"},
                  {"目标", "要清除的实体，例如 @e[type=zombie]、@a；省略时是自己。"},
                  "/kill @e[type=item]"))

        L.Add(Cmd("effect", "实体", 2, "给予或移除状态效果。",
                  {"/effect give {目标} {效果} {持续时间} {等级} {隐藏粒子}", "/effect clear {目标} {效果}"},
                  {"目标", "接受效果的实体。",
                   "效果", "效果 ID，例如 speed 速度、regeneration 生命恢复、minecraft:night_vision 夜视。",
                   "持续时间", "持续秒数，可以写 30、30s 或 1d，infinite 为永久。",
                   "等级", "效果等级，0 表示 I 级，1 表示 II 级，依次类推。",
                   "隐藏粒子", "true 时不在实体身上显示粒子。"},
                  "/effect give @s minecraft:night_vision 999 0 true"))

        L.Add(Cmd("damage", "实体", 2, "对实体造成指定类型的伤害（1.19.4+）。",
                  {"/damage {目标} {伤害值} {伤害类型}"},
                  {"目标", "受到伤害的实体。",
                   "伤害值", "伤害点数，1 点等于半颗心。",
                   "伤害类型", "例如 minecraft:generic、minecraft:fall、minecraft:on_fire。"},
                  "/damage @s 4 minecraft:fall"))

        L.Add(Cmd("ride", "实体", 2, "让实体骑上载具或离开载具。",
                  {"/ride {骑乘者} mount {载具}", "/ride {骑乘者} dismount"},
                  {"骑乘者", "要骑上去的实体。",
                   "载具", "被骑乘的实体，例如 @e[type=boat,limit=1]。"},
                  "/ride @s mount @e[type=minecraft:boat,limit=1]"))

        L.Add(Cmd("attribute", "实体", 2, "查看或修改实体属性（最大生命值、移动速度等）。",
                  {"/attribute {目标} {属性} get", "/attribute {目标} {属性} base set {数值}"},
                  {"目标", "目标实体，例如 @s、@e[type=zombie,limit=1]。",
                   "属性", "属性 ID，例如 minecraft:generic.max_health、minecraft:generic.movement_speed。",
                   "数值", "要设置的属性数值。"},
                  "/attribute @s minecraft:generic.max_health base set 40"))

        L.Add(Cmd("tag", "实体", 2, "给实体添加或移除标签，方便用选择器批量筛选。",
                  {"/tag {目标} add {标签名}", "/tag {目标} remove {标签名}", "/tag {目标} list"},
                  {"目标", "要操作的实体。",
                   "标签名", "自定义标签名，之后可以用 @e[tag=标签名] 选中它们。"},
                  "/tag @e[type=zombie] add boss"))

        '================ 数据 ================

        L.Add(Cmd("execute", "数据", 2, "以指定身份、位置或条件执行另一条指令，是命令方块和数据包的核心。",
                  {"/execute as {目标} at @s run {指令}", "/execute if block {坐标} {方块} run {指令}"},
                  {"目标", "改变执行者身份的实体，@s 指代它。",
                   "指令", "真正要执行的指令，不含斜杠。",
                   "坐标", "条件判断的方块位置。",
                   "方块", "要判断的方块 ID。"},
                  "/execute as @a at @s run summon minecraft:lightning_bolt ~ ~ ~"))

        L.Add(Cmd("data", "数据", 2, "读取、合并或修改方块、实体、存储中的 NBT 数据（1.13+）。",
                  {"/data get {目标} {路径}", "/data merge {目标} {NBT数据}"},
                  {"目标", "block 坐标 / entity 选择器 / storage 命名空间:名称。",
                   "路径", "NBT 路径，例如 Pos、Inventory[0]。",
                   "NBT数据", "要写入的 NBT 复合标签。"},
                  "/data get entity @s Inventory"))
        '1.13 才把 entitydata / blockdata / tileentitydata 合并成 data
        Ver(L(L.Count - 1), 1, 13)

        '—— 1.13 之前的老指令：被 data 取代，只在旧版本里存在 ——
        L.Add(Cmd("entitydata", "数据", 2, "修改实体的 NBT 数据（1.13 前；之后改用 /data）。",
                  {"/entitydata {目标} {NBT数据}"},
                  {"目标", "要修改的实体，用选择器指定。",
                   "NBT数据", "要合并进去的 NBT，例如 {NoAI:1b}。"},
                  "/entitydata @e[type=zombie,limit=1] {NoAI:1b}"))
        '1.13 起被移除
        Ver(L(L.Count - 1), 1, 8, UntilMajor:=1, UntilMinor:=13)

        L.Add(Cmd("blockdata", "数据", 2, "修改方块实体的 NBT 数据（1.13 前；之后改用 /data）。",
                  {"/blockdata {x} {y} {z} {NBT数据}"},
                  {"x", "方块 X 坐标。",
                   "y", "方块 Y 坐标。",
                   "z", "方块 Z 坐标。",
                   "NBT数据", "要合并进去的 NBT，例如 {Lock:""""}。"},
                  "/blockdata 100 64 0 {Lock:""""}"))
        '1.13 起被移除
        Ver(L(L.Count - 1), 1, 8, UntilMajor:=1, UntilMinor:=13)

        L.Add(Cmd("function", "数据", 2, "运行数据包中的函数。",
                  {"/function {函数名}"},
                  {"函数名", "函数 ID，例如 mypack:start，对应 data/mypack/function/start.mcfunction。"},
                  "/function mypack:start"))

        L.Add(Cmd("return", "数据", 2, "从函数中提前返回，并可以带回一个结果值（1.20.2+）。",
                  {"/return {返回值}"},
                  {"返回值", "返回的整数结果，或 fail 表示失败。"},
                  "/return 1"))

        L.Add(Cmd("advancement", "数据", 2, "授予或收回玩家的进度（成就）。",
                  {"/advancement grant {目标玩家} only {进度}"},
                  {"目标玩家", "目标玩家。",
                   "进度", "进度 ID，例如 minecraft:story/mine_stone，* 表示全部。"},
                  "/advancement grant @s only minecraft:story/mine_stone"))

        '================ 计分板 / 聊天 ================

        L.Add(Cmd("scoreboard", "计分板", 2, "创建计分项、修改分数、设置显示位置。",
                  {"/scoreboard objectives add {名称} {准则}", "/scoreboard players set {目标} {名称} {分数}"},
                  {"名称", "计分项名字，例如 kills。",
                   "准则", "计分准则，例如 dummy（只由指令修改）、deathCount、health。",
                   "目标", "要修改分数的实体或虚拟名字。",
                   "分数", "要设置的分数值。"},
                  "/scoreboard objectives add kills deathCount"))

        L.Add(Cmd("trigger", "计分板", 0, "让普通玩家通过指令修改自己的 trigger 计分项。",
                  {"/trigger {名称} {数值}"},
                  {"名称", "用 /scoreboard objectives add 名称 trigger 创建的计分项。",
                   "数值", "要写入的数值。"},
                  "/trigger menu set 1"))

        L.Add(Cmd("team", "计分板", 2, "创建队伍、管理成员与队伍属性。",
                  {"/team add {队伍名}", "/team join {队伍名} {成员}"},
                  {"队伍名", "队伍名称。",
                   "成员", "要加入队伍的实体。"},
                  "/team join red @s"))

        L.Add(Cmd("title", "聊天", 2, "在屏幕中央显示标题、副标题或动作栏文字。",
                  {"/title {目标玩家} title {文本}", "/title {目标玩家} subtitle {文本}", "/title {目标玩家} actionbar {文本}"},
                  {"目标玩家", "看到文字的玩家。",
                   "文本", "要显示的文字，可以是 JSON 文本组件。"},
                  "/title @a title {""text"":""欢迎！""}"))

        L.Add(Cmd("tellraw", "聊天", 2, "向玩家发送一段 JSON 格式的富文本。",
                  {"/tellraw {目标玩家} {JSON文本}"},
                  {"目标玩家", "接收消息的玩家。",
                   "JSON文本", "文本组件 JSON，例如 {""text"":""你好"",""color"":""gold""}。"},
                  "/tellraw @a {""text"":""开服啦"",""color"":""green""}"))

        L.Add(Cmd("say", "聊天", 2, "以 [Server] 的身份向所有玩家广播一句话。",
                  {"/say {消息}"},
                  {"消息", "要广播的内容。"},
                  "/say 服务器将在 5 分钟后重启"))

        L.Add(Cmd("msg", "聊天", 0, "私聊某个玩家。",
                  {"/msg {目标玩家} {消息}"},
                  {"目标玩家", "接收私聊的玩家名。",
                   "消息", "要发送的内容。"},
                  "/msg Steve 你好", "tell w 私聊"))

        L.Add(Cmd("me", "聊天", 0, "以第三人称动作的形式广播一句话。",
                  {"/me {动作}"},
                  {"动作", "描述动作的文字。"},
                  "/me 正在挖矿", "action 动作"))

        L.Add(Cmd("teammsg", "聊天", 0, "只给同队伍的玩家发消息。",
                  {"/teammsg {消息}"},
                  {"消息", "要发送给队友的内容。"},
                  "/teammsg 集合！", "tm"))

        '================ 服务器 ================

        L.Add(Cmd("list", "服务器", 0, "列出当前在线的玩家。",
                  {"/list"}, Nothing, "/list", "在线玩家"))

        L.Add(Cmd("reload", "服务器", 2, "重新加载数据包、战利品表等资源。",
                  {"/reload"}, Nothing, "/reload", "重载"))

        L.Add(Cmd("datapack", "服务器", 3, "启用或禁用数据包。",
                  {"/datapack list", "/datapack enable {数据包}"},
                  {"数据包", "数据包名称，例如 file/mypack.zip。"},
                  "/datapack list"))

        L.Add(Cmd("op", "服务器", 3, "把玩家设为管理员。",
                  {"/op {目标玩家}"},
                  {"目标玩家", "要授权的玩家名。"},
                  "/op Steve", "管理员"))

        L.Add(Cmd("deop", "服务器", 3, "取消玩家的管理员权限。",
                  {"/deop {目标玩家}"},
                  {"目标玩家", "要取消权限的玩家名。"},
                  "/deop Steve"))

        L.Add(Cmd("whitelist", "服务器", 3, "管理服务器白名单。",
                  {"/whitelist add {目标玩家}", "/whitelist remove {目标玩家}", "/whitelist list"},
                  {"目标玩家", "要加入或移出白名单的玩家名。"},
                  "/whitelist add Steve", "白名单"))

        L.Add(Cmd("kick", "服务器", 3, "把玩家踢出服务器。",
                  {"/kick {目标玩家} {原因}"},
                  {"目标玩家", "要被踢出的玩家。",
                   "原因", "显示给玩家的原因，可省略。"},
                  "/kick Steve 挂机太久"))

        L.Add(Cmd("ban", "服务器", 3, "封禁玩家，使其无法再进入服务器。",
                  {"/ban {目标玩家} {原因}"},
                  {"目标玩家", "要封禁的玩家名。",
                   "原因", "封禁原因，可省略。"},
                  "/ban Steve 使用外挂", "封禁"))

        L.Add(Cmd("pardon", "服务器", 3, "解除对某个玩家的封禁。",
                  {"/pardon {目标玩家}"},
                  {"目标玩家", "要解封的玩家名。"},
                  "/pardon Steve", "解封"))

        L.Add(Cmd("banlist", "服务器", 3, "查看封禁列表。",
                  {"/banlist"}, Nothing, "/banlist", "封禁列表"))

        L.Add(Cmd("save-all", "服务器", 4, "立刻把世界写入磁盘。",
                  {"/save-all"}, Nothing, "/save-all", "保存"))

        L.Add(Cmd("stop", "服务器", 4, "保存并关闭服务器。",
                  {"/stop"}, Nothing, "/stop", "关服 关闭服务器"))

        L.Add(Cmd("publish", "服务器", 4, "把单人世界开放到局域网。",
                  {"/publish {端口}"},
                  {"端口", "监听的端口，省略时自动选择。"},
                  "/publish 25565", "局域网"))

        L.Add(Cmd("transfer", "服务器", 3, "把玩家转移到另一台服务器（1.20.5+）。",
                  {"/transfer {主机} {端口}"},
                  {"主机", "目标服务器地址。",
                   "端口", "目标服务器端口。"},
                  "/transfer play.example.com 25565"))

        L.Add(Cmd("tick", "服务器", 3, "冻结、单步或加速游戏刻（1.20.5+）。",
                  {"/tick freeze", "/tick step {刻数}", "/tick rate {每秒刻数}"},
                  {"刻数", "要前进的游戏刻数量。",
                   "每秒刻数", "每秒执行的游戏刻数，默认 20。"},
                  "/tick freeze"))

        L.Add(Cmd("debug", "服务器", 3, "开始或结束性能调试记录。",
                  {"/debug start", "/debug stop"}, Nothing, "/debug start", "性能 调试"))

        '================ 其他 ================

        L.Add(Cmd("help", "其他", 0, "列出所有可用指令，或查看某条指令的用法。",
                  {"/help", "/help {指令名}"},
                  {"指令名", "要查看用法的指令名，例如 give。"},
                  "/help give", "? 帮助"))

        L.Add(Cmd("bossbar", "其他", 2, "创建和管理屏幕顶部的 Boss 血条。",
                  {"/bossbar add {名称} {显示文字}", "/bossbar set {名称} value {数值}"},
                  {"名称", "血条 ID，例如 mypack:boss。",
                   "显示文字", "血条上显示的文字，可省略。",
                   "数值", "当前值（0~最大值）。"},
                  "/bossbar add mypack:boss {""text"":""世界 Boss""}"))

        L.Add(Cmd("random", "其他", 2, "生成随机数，或从一组值里随机抽取。",
                  {"/random value {最小值}..{最大值}"},
                  {"最小值", "随机范围的下界。",
                   "最大值", "随机范围的上界。"},
                  "/random value 1..100"))
        '1.20.2 才加入
        Ver(L(L.Count - 1), 1, 20, 2)

        L.Add(Cmd("setidletimeout", "其他", 3, "设置挂机多久后踢出玩家。",
                  {"/setidletimeout {分钟}"},
                  {"分钟", "允许的挂机分钟数，0 表示从不踢出。"},
                  "/setidletimeout 30"))

        '================ 新版本（1.21.5 / 26.x） ================

        L.Add(Cmd("dialog", "其他", 2, "向玩家弹出一个对话框（1.21.6+）。",
                  {"/dialog show {目标玩家} {对话框}"},
                  {"目标玩家", "接收对话框的玩家，@a 表示所有玩家。",
                   "对话框", "对话框 ID，例如 minecraft:server_links；也可以直接写内联的对话框定义。"},
                  "/dialog show @s minecraft:server_links"))
        '对话框是 1.21.6 引入的
        Ver(L(L.Count - 1), 1, 21, 6)

        L.Add(Cmd("waypoint", "其他", 2, "管理定位栏上的路径点（1.21.6+）。",
                  {"/waypoint modify {目标玩家} color {颜色}", "/waypoint list"},
                  {"目标玩家", "路径点所属的玩家。",
                   "颜色", "路径点颜色，例如 red、blue、#FF8800。"},
                  "/waypoint modify @s color red"))
        Ver(L(L.Count - 1), 1, 21, 6)

        L.Add(Cmd("fetchprofile", "其他", 2, "按名称或 UUID 拉取玩家档案（1.21.9+）。",
                  {"/fetchprofile name {玩家名}", "/fetchprofile id {UUID}"},
                  {"玩家名", "要查询的玩家名。",
                   "UUID", "要查询的玩家 UUID。"},
                  "/fetchprofile name Notch"))
        Ver(L(L.Count - 1), 1, 21, 9)

        L.Add(Cmd("swing", "其他", 2, "让实体播放挥手动画（1.21.5+）。",
                  {"/swing {目标}"},
                  {"目标", "要挥手的目标，可以用选择器。"},
                  "/swing @a"))
        Ver(L(L.Count - 1), 1, 21, 5)

        L.Add(Cmd("rotate", "其他", 2, "旋转实体朝向（1.21.2+）。",
                  {"/rotate {目标} {角度}"},
                  {"目标", "要旋转的实体，可以用选择器。",
                   "角度", "朝向角度，写法同 tp 的朝向参数。"},
                  "/rotate @s ~ 0"))
        Ver(L(L.Count - 1), 1, 21, 2)

        '建完就把搜索文本拼好：以后每次按键只查这一个串，不再逐字段遍历
        For Each C In L
            C.RebuildSearchBlob()
        Next
        Return L
    End Function

End Module
