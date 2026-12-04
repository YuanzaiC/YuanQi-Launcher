Imports System.Windows.Media

''' <summary>
''' 工具箱 · 炼药查询：左侧列出全部药水与药水相关物品，右侧工作区展示酿造链、
''' 粗制药水前置、材料主要来源；合成物条目展示 3×3 合成配方。
''' 配方不逐条硬编码，而是由「效果表 + 资产清单 + 派生规则」三层推导，
''' 因此腐化药水（隐身 / 伤害 / 迟缓 / 虚弱）会自动展开前置药水的完整链。
''' </summary>
Public Class PageBrewingGuide

#Region "数据模型"

    Public Class EffectDef
        Public Key As String            ' 效果键，与贴图文件名一致
        Public Name As String           ' 完整药水名，如「迅捷药水」
        Public ShortName As String      ' 短名，用于「迅捷之箭」
        Public Ingredient As String     ' 酿造材料键
        Public DurBase As String
        Public DurExt As String
        Public DurII As String
        Public BaseFrom As String       ' water / awkward
        Public CorruptFrom As String    ' 非空表示由该药水腐化而来（发酵蛛眼）
        Public Desc As String
        Public Accent As Color
    End Class

    Public Class MatDef
        Public Key As String
        Public Name As String
        Public Tag As String            ' 结构 / 生物 / 合成 / 采掘 / 钓鱼 / 环境
        Public Source As String         ' 主要来源说明
        Public Grid As String()         ' 3 行字符；Nothing 表示没有有序合成表
        Public KeyMap As New Dictionary(Of Char, String)
        Public Shapeless As String()    ' 无序合成材料清单
        Public Count As Integer = 1
        Public Note As String
    End Class

    Public Class Entry
        Public Kind As String           ' potion / splash / lingering / arrow / material
        Public Key As String            ' 贴图键（含变体后缀）
        Public Eff As EffectDef
        Public Tier As String           ' "" / "_extended" / "_level_2"
        Public Title As String
        Public Sub2 As String
        Public Icon As String
        Public Mat As MatDef
        ''' <summary>
        ''' 预拼好的小写检索串（标题 + 材料名/分类 + 效果说明 + 酿造材料名）。
        ''' 以前每次按键都要把每条条目的各个字段重新 ToLowerInvariant 一遍。
        ''' </summary>
        Public SearchKey As String
    End Class

    Private Class BrewStep
        Public InSpec As String
        Public InName As String
        Public IngSpec As String
        Public IngName As String
        Public OutSpec As String
        Public OutName As String
        Public Note As String
    End Class

#End Region

#Region "状态"

    ''' <summary>左侧列表的阅读顺序：基础药水 → 增益 → 负面 → 特殊效果。</summary>
    Private Shared ReadOnly EffectOrder As String() = {
        "water", "awkward", "mundane", "thick", "weakness",
        "swiftness", "leaping", "strength", "healing", "regeneration", "fire_resistance",
        "water_breathing", "night_vision", "invisibility", "slow_falling", "turtle_master",
        "harming", "poison", "slowness", "luck",
        "infested", "oozing", "weaving", "wind_charged"}

    Private Effects As New Dictionary(Of String, EffectDef)
    Private Mats As New Dictionary(Of String, MatDef)
    Private AllEntries As New List(Of Entry)
    Private VisibleEntries As New List(Of Entry)
    Private CurEntry As Entry
    Private CurTab As String = "potion"
    Private CurTabIndex As Integer = 0
    Private ReadOnly TabKeys As String() = {"potion", "splash", "lingering", "arrow", "material"}
    Private ReadOnly TabTexts As String() = {"药水", "喷溅", "滞留", "药箭", "合成物"}
    Private ReadOnly TabButtons As New List(Of RadioButton)
    Private _TabSyncing As Boolean = False

    ''' <summary>列表滑动兜底计时器：动画被打断时保证快照与位移一定被清掉。</summary>
    Private ReadOnly SlideGuard As New System.Windows.Threading.DispatcherTimer With {
        .Interval = TimeSpan.FromMilliseconds(380)}

    ''' <summary>药水切换兜底：动画被打断时把卡片高度恢复成 Auto，避免卡死高度。</summary>
    Private ReadOnly PotionGuard As New System.Windows.Threading.DispatcherTimer With {
        .Interval = TimeSpan.FromMilliseconds(420)}
    Private _Loaded As Boolean = False
    ''' <summary>固定九宫格的 9 个图标槽（只建一次，切换时只换图）。</summary>
    Private ReadOnly CraftCellImages As New List(Of Image)

    '---- 左侧列表行控件池 ----
    ''' <summary>
    ''' 行控件只增不减，多余的行隐藏复用。
    ''' <para/>以前每敲一个字符就把整个列表 Clear 再逐行重建（每行一套 Grid + 3 个格子 + 图标解码），
    ''' 这是炼药查询搜索卡顿的主因。
    ''' </summary>
    Private ReadOnly RowPool As New List(Of Border)
    Private ReadOnly RowTitleText As New List(Of TextBlock)
    Private ReadOnly RowSubText As New List(Of TextBlock)
    Private ReadOnly RowIcon As New List(Of Image)
    Private ReadOnly RowAccent As New List(Of Border)
    ''' <summary>「没有匹配的条目」提示（只建一次）。</summary>
    Private EmptyHint As TextBlock
    ''' <summary>搜索输入防抖：连打时只在停下后刷一次列表。</summary>
    Private SearchTimer As Windows.Threading.DispatcherTimer = Nothing
    ''' <summary>行内图标源缓存：同一路径只解码一次。</summary>
    Private Shared ReadOnly IconSourceCache As New Concurrent.ConcurrentDictionary(Of String, ImageSource)

    ''' <summary>作为「输入物」而不是材料参与配方的物品：玻璃瓶 → 水瓶。</summary>
    Private Shared ReadOnly InputUsage As New Dictionary(Of String, String()) From {
        {"glass_bottle", New String() {"water"}}}

#End Region

#Region "进入动画"

    ''' <summary>
    ''' 页面进入动画：左侧清单先浮现，右侧工作区的卡片再一块接一块跟进。
    ''' <para/>本页的卡片都是普通 Border，基类只给 MyCard 做逐个进入动画，
    ''' 直接走基类就只剩「整页一起淡入」，所以这里按块错开时间自己排。
    ''' </summary>
    Public Overrides Sub TriggerEnterAnimation(ParamArray Elements As FrameworkElement())
        For Each El In Elements
            If El IsNot Nothing Then
                El.Visibility = Visibility.Visible
                '整页淡入交给下面按块的动画：否则整页和每块各淡一次，看起来还是「一起出现」
                El.Opacity = 1
            End If
        Next
        '离场时基类把卡片内部的文字 / 小控件逐个淡到透明，收尾只复位了整页，
        '所以再次进入前先复位一遍，否则这些文字会一直是透明的
        For Each El In Elements
            If El Is Nothing Then Continue For
            For Each Ctl As FrameworkElement In GetAllAnimControls(El, True)
                Ctl.Opacity = 1
                Ctl.IsHitTestVisible = True
                If TypeOf Ctl.RenderTransform Is TranslateTransform Then Ctl.RenderTransform = Nothing
            Next
        Next
        Dim Blocks As New List(Of FrameworkElement)
        Try
            '首次建栏时 AnimateWorkEnter 已经起了一组，先收掉，避免两组动画抢同一个透明度
            AniStop("Brewing Work Enter")
            AniStop("Brewing Enter")
            If AniControlEnabled <> 0 Then Return

            If PanLeft IsNot Nothing Then Blocks.Add(PanLeft)
            Dim Host As Panel = PanWork
            If PanMaterialHost IsNot Nothing AndAlso PanMaterialHost.Visibility = Visibility.Visible Then Host = PanMaterialHost
            If Host IsNot Nothing Then
                For Each Item In Host.Children
                    Dim Elem = TryCast(Item, FrameworkElement)
                    If Elem IsNot Nothing AndAlso Elem.Visibility = Visibility.Visible Then Blocks.Add(Elem)
                Next
            End If

            Dim Anims As New List(Of AniData)
            Dim Delay As Integer = 0
            For Each Blk In Blocks
                Blk.Opacity = 0
                Blk.RenderTransform = New TranslateTransform(0, 14)
                Anims.Add(AaOpacity(Blk, 1, 240, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Blk, -14, 300, Delay, New AniEaseOutFluent(AniEasePower.Weak)))
                Delay += 45
            Next
            If Anims.Count > 0 Then AniStart(Anims.ToArray(), "Brewing Enter")
        Catch ex As Exception
            Logger.Warn(ex, "炼药查询进入动画失败")
            For Each Blk In Blocks
                Blk.Opacity = 1
                Blk.RenderTransform = Nothing
            Next
        End Try
    End Sub

#End Region

#Region "初始化"

    Private Sub PageBrewingGuide_Loaded() Handles Me.Loaded
        Try
            If Not _Loaded Then
                _Loaded = True
                BuildData()
                BuildTabs()
                BuildCraftGridOnce()
                RefreshList()
                Dim First = VisibleEntries.FirstOrDefault(Function(x) x.Key = "swiftness")
                If First Is Nothing AndAlso VisibleEntries.Count > 0 Then First = VisibleEntries(0)
                If First IsNot Nothing Then SelectEntry(First, False)
                ' 首次布局完成后把选中滑块摆到当前标签下（尺寸要等 Arrange 才有）
                AddHandler PanTabs.SizeChanged, Sub() MoveTabSlider(False)
                AddHandler SlideGuard.Tick, Sub() ResetListSlide()
                AddHandler PanWork.SizeChanged, AddressOf PanWork_SizeChanged
                AddHandler PotionGuard.Tick, Sub()
                                                 PotionGuard.Stop()
                                                 ResetCardHeights()
                                             End Sub
                AniStart(AaCode(Sub() MoveTabSlider(False), 40, True), "BrewTab Init")
            End If
            AniStart(AaCode(Sub() AnimateListEnter(), 30, True), "Brewing Enter Trigger")
        Catch ex As Exception
            Logger.Error(ex, "炼药查询页面初始化失败")
            PanWork.Children.Clear()
            PanWork.Children.Add(New TextBlock With {
                .Text = "炼药查询加载失败：" & ex.Message, .FontSize = 12, .Margin = New Thickness(4, 10, 4, 10),
                .TextWrapping = TextWrapping.Wrap,
                .Foreground = TryCast(FindResource("BrushText2"), Brush)})
        End Try
    End Sub

    Private Function HexColor(Hex As String) As Color
        Return DirectCast(ColorConverter.ConvertFromString(Hex), Color)
    End Function

    ' ---------------- 效果表 ----------------
    Private Sub BuildData()
        ' key|完整名|短名|材料|普通|延长|II|基底|腐化来源|说明|主色
        Dim Lines As String() = {
            "water|水瓶|水瓶||—|—|—|water||所有药水的起点，装水即可获得|#3F76E4",
            "awkward|粗制的药水|粗制|nether_wart|—|—|—|water||绝大多数效果药水的基底|#5B7BD5",
            "thick|浓稠的药水|浓稠|glowstone_dust|—|—|—|water||没有效果，可加发酵蛛眼转为虚弱|#6B4E2E",
            "mundane|平凡的药水|平凡|redstone|—|—|—|water||没有效果，通常没有用途|#6A6A6A",
            "weakness|虚弱药水|虚弱|fermented_spider_eye|1:30|4:00|—|water||降低 4 点攻击伤害，可配合金苹果治疗僵尸村民|#6A6A6A",
            "swiftness|迅捷药水|迅捷|sugar|3:00|8:00|1:30|awkward||移动速度提升约 20%|#5F9FC4",
            "leaping|跳跃提升药水|跳跃提升|rabbit_foot|3:00|8:00|1:30|awkward||跳跃高度提升，同时减免摔落伤害|#5CA83A",
            "strength|力量药水|力量|blaze_powder|3:00|8:00|1:30|awkward||近战伤害提升 3 点|#BB4335",
            "healing|治疗药水|治疗|glistering_melon_slice|即时|—|即时|awkward||立即恢复 4 点生命值|#E0504B",
            "harming|伤害药水|伤害|fermented_spider_eye|即时|—|即时||healing|立即造成 6 点伤害，只能由治疗或剧毒药水腐化|#A62B2B",
            "poison|剧毒药水|剧毒|spider_eye|0:45|1:30|0:21|awkward||持续造成伤害，不会致死|#4E9331",
            "regeneration|生命恢复药水|生命恢复|ghast_tear|0:45|1:30|0:22|awkward||持续恢复生命值|#C05A9E",
            "fire_resistance|抗火药水|抗火|magma_cream|3:00|8:00|—|awkward||完全免疫火焰与岩浆伤害|#E0961F",
            "water_breathing|水下呼吸药水|水下呼吸|pufferfish|3:00|8:00|—|awkward||水下不再消耗氧气|#2E5299",
            "night_vision|夜视药水|夜视|golden_carrot|3:00|8:00|—|awkward||在黑暗中视物如白昼|#2B2BA6",
            "invisibility|隐身药水|隐身|fermented_spider_eye|3:00|8:00|—||night_vision|模型完全透明，只能由夜视药水腐化|#7F8392",
            "slow_falling|缓降药水|缓降|phantom_membrane|1:30|4:00|—|awkward||下落速度大幅降低，且免疫摔落伤害|#8C8C6E",
            "turtle_master|神龟药水|神龟|turtle_helmet|0:20|0:40|0:20|awkward||抗性提升与缓慢同时生效|#5F8A76",
            "slowness|迟缓药水|迟缓|fermented_spider_eye|1:30|4:00|0:20||swiftness|移动速度下降，只能由迅捷或跳跃药水腐化|#6A7496",
            "luck|幸运药水|幸运||5:00|—|—|none||只能通过创造模式或命令获得，无法酿造|#4CC24C",
            "infested|寄生药水|寄生|stone|3:00|—|—|awkward||死亡时生成蠹虫|#8C8C8C",
            "oozing|渗浆药水|渗浆|slime_block|3:00|—|—|awkward||死亡时生成史莱姆|#6FAE6F",
            "weaving|盘丝药水|盘丝|cobweb|3:00|—|—|awkward||死亡时在周围生成蛛网|#8F8F8F",
            "wind_charged|蓄风药水|蓄风|breeze_rod|3:00|—|—|awkward||死亡时产生风爆|#8494CC"
        }
        For Each L In Lines
            Dim P = L.Split("|"c)
            Dim E As New EffectDef With {
                .Key = P(0), .Name = P(1), .ShortName = P(2), .Ingredient = P(3),
                .DurBase = P(4), .DurExt = P(5), .DurII = P(6), .BaseFrom = P(7),
                .CorruptFrom = P(8), .Desc = P(9), .Accent = HexColor(P(10))}
            Effects(E.Key) = E
        Next

        BuildMaterials()
        BuildEntries()
    End Sub

    ' ---------------- 材料表 ----------------
    Private Sub BuildMaterials()
        AddMat("nether_wart", "下界疣", "结构", "下界要塞的走廊与楼梯间里，长在灵魂沙上的天然农场；也可自行种植")
        AddMat("sugar", "糖", "合成", "甘蔗合成，1 根甘蔗 → 1 份糖；甘蔗生长在河流与海滩边的沙地上")
        AddMat("spider_eye", "蜘蛛眼", "生物", "蜘蛛、洞穴蜘蛛与女巫掉落")
        AddMat("fermented_spider_eye", "发酵蛛眼", "合成", "蜘蛛眼 + 糖 + 棕色蘑菇合成，也是把药水「腐化」成相反效果的关键")
        AddMat("glistering_melon_slice", "闪烁的西瓜片", "合成", "西瓜片 + 8 个金粒合成")
        AddMat("ghast_tear", "恶魂之泪", "生物", "下界的恶魂掉落；眼泪落地消失，务必及时拾取")
        AddMat("magma_cream", "岩浆膏", "生物", "岩浆怪掉落；也可用烈焰粉 + 黏液球合成")
        AddMat("blaze_powder", "烈焰粉", "合成", "1 根烈焰棒磨成 2 份；烈焰棒来自下界要塞的烈焰人")
        AddMat("blaze_rod", "烈焰棒", "生物", "下界要塞的烈焰人掉落，也可用于合成酿造台")
        AddMat("rabbit_foot", "兔子脚", "生物", "兔子掉落；抢夺附魔可提高概率")
        AddMat("pufferfish", "河豚", "钓鱼", "在海洋生物群系钓鱼获得")
        AddMat("golden_carrot", "金胡萝卜", "合成", "胡萝卜 + 8 个金粒合成")
        AddMat("carrot", "胡萝卜", "采掘", "村庄农田、自然生成或僵尸稀有掉落")
        AddMat("melon_slice", "西瓜片", "采掘", "丛林的西瓜方块，破坏后掉落 3~7 片")
        AddMat("gold_nugget", "金粒", "采掘", "金锭分解，或下界金矿石、僵尸猪灵掉落")
        AddMat("phantom_membrane", "幻翼膜", "生物", "幻翼掉落；连续 3 个游戏日不睡觉才会出现")
        AddMat("turtle_helmet", "海龟壳", "合成", "5 块海龟鳞甲合成；鳞甲来自幼年海龟成长")
        AddMat("turtle_scute", "海龟鳞甲", "生物", "幼年海龟成长时掉落")
        AddMat("stone", "石头", "采掘", "地下大量生成，用任意镐采集（精准采集保留石头形态）")
        AddMat("slime_block", "黏液块", "合成", "9 个黏液球合成；黏液球来自史莱姆")
        AddMat("cobweb", "蜘蛛网", "结构", "废弃矿井、要塞与林地府邸里大量生成")
        AddMat("breeze_rod", "旋风棒", "生物", "试炼密室的旋风人掉落")
        AddMat("dragon_breath", "龙息", "生物", "末地 · 用玻璃瓶收集末影龙吐出的龙息")
        AddMat("gunpowder", "火药", "生物", "苦力怕、恶魂与女巫掉落")
        AddMat("glowstone_dust", "荧石粉", "采掘", "下界顶部的荧石簇，破坏掉落 2~4 份")
        AddMat("redstone", "红石粉", "采掘", "主世界 Y≤15 的红石矿石，深层变种同样掉落")
        AddMat("glass_bottle", "玻璃瓶", "合成", "3 块玻璃摆成 V 形合成 3 个，玻璃由沙子熔炼")
        AddMat("brewing_stand", "酿造台", "合成", "烈焰棒 + 3 块石制方块合成，药水必须在它里面酿造")
        AddMat("cauldron", "炼药锅", "合成", "7 个铁锭合成，可存水用来装满玻璃瓶")
        AddMat("glass", "玻璃", "合成", "沙子放进熔炉烧制")
        AddMat("arrow", "箭", "合成", "燧石 + 木棍 + 羽毛，一次合成 4 支")
        AddMat("flint", "燧石", "采掘", "挖掘砂砾有概率获得")
        AddMat("stick", "木棍", "合成", "两块木板竖排合成")
        AddMat("feather", "羽毛", "生物", "鸡掉落")
        AddMat("brown_mushroom", "棕色蘑菇", "采掘", "阴暗处、蘑菇岛与下界自然生成")
        AddMat("sugar_cane", "甘蔗", "采掘", "水边沙地或草方块上自然生成")
        AddMat("iron_ingot", "铁锭", "采掘", "铁矿石熔炼，或铁傀儡掉落")
        AddMat("slime_ball", "黏液球", "生物", "史莱姆掉落")
        AddMat("water_bucket", "水源", "环境", "水源方块，或用玻璃瓶从炼药锅取水")

        ' —— 有序合成表 ——
        SetGrid("glass_bottle", {"# #", " # "}, "glass", 3, "摆成 V 形，一次得到 3 个空瓶")
        SetGrid("brewing_stand", {" B ", "###"}, "stone", 1, "烈焰棒放在正上方，下方三个石制方块")
        KeyMapSet("brewing_stand", "B"c, "blaze_rod")
        SetGrid("cauldron", {"# #", "# #", "###"}, "iron_ingot", 1, "用 7 个铁锭摆成「U」形")
        SetGrid("arrow", {"X", "#", "Y"}, "stick", 4, "燧石在上，羽毛在下，木棍居中；一次 4 支")
        KeyMapSet("arrow", "X"c, "flint")
        KeyMapSet("arrow", "Y"c, "feather")
        SetGrid("golden_carrot", {"###", "#X#", "###"}, "gold_nugget", 1, "8 个金粒围住 1 根胡萝卜")
        KeyMapSet("golden_carrot", "X"c, "carrot")
        SetGrid("glistering_melon_slice", {"###", "#X#", "###"}, "gold_nugget", 1, "8 个金粒围住 1 片西瓜")
        KeyMapSet("glistering_melon_slice", "X"c, "melon_slice")
        SetGrid("slime_block", {"###", "###", "###"}, "slime_ball", 1, "9 个黏液球")
        SetGrid("turtle_helmet", {"###", "# #"}, "turtle_scute", 1, "5 块海龟鳞甲")

        ' —— 无序合成 ——
        SetShapeless("fermented_spider_eye", {"spider_eye", "brown_mushroom", "sugar"}, 1, "发酵蛛眼")
        SetShapeless("magma_cream", {"blaze_powder", "slime_ball"}, 1, "岩浆膏")
        SetShapeless("blaze_powder", {"blaze_rod"}, 2, "烈焰粉")
        SetShapeless("sugar", {"sugar_cane"}, 1, "糖")
    End Sub

    Private Sub AddMat(Key As String, Name As String, Tag As String, Source As String)
        Mats(Key) = New MatDef With {.Key = Key, .Name = Name, .Tag = Tag, .Source = Source}
    End Sub

    Private Sub SetGrid(Key As String, Rows As String(), Main As String, Count As Integer, Note As String)
        Dim M = Mats(Key)
        M.Grid = Rows
        M.KeyMap("#"c) = Main
        M.Count = Count
        M.Note = Note
    End Sub

    Private Sub KeyMapSet(Key As String, Ch As Char, ItemKey As String)
        Mats(Key).KeyMap(Ch) = ItemKey
    End Sub

    Private Sub SetShapeless(Key As String, Items As String(), Count As Integer, Note As String)
        Dim M = Mats(Key)
        M.Shapeless = Items
        M.Count = Count
        M.Note = Note
    End Sub

    ' ---------------- 条目清单 ----------------
    Private Sub BuildEntries()
        ' 资产清单（与 Images/Potions 下的真实文件名一致），决定左侧存在哪些条目
        Dim PotionSet = AssetSet("awkward,fire_resistance,fire_resistance_extended,harming,harming_level_2,healing,healing_level_2,infested,invisibility,invisibility_extended,leaping,leaping_extended,leaping_level_2,luck,mundane,night_vision,night_vision_extended,oozing,poison,poison_extended,poison_level_2,regeneration,regeneration_extended,regeneration_level_2,slow_falling,slow_falling_extended,slowness,slowness_extended,slowness_level_2,strength,strength_extended,strength_level_2,swiftness,swiftness_extended,swiftness_level_2,thick,turtle_master,turtle_master_extended,turtle_master_level_2,water,water_breathing,water_breathing_extended,weakness,weakness_extended,weaving,wind_charged")
        Dim LingeringSet = AssetSet("fire_resistance,fire_resistance_extended,harming,harming_level_2,healing,healing_level_2,infested,invisibility,invisibility_extended,leaping,leaping_extended,leaping_level_2,luck,mundane,night_vision,night_vision_extended,oozing,poison,poison_extended,poison_level_2,regeneration,regeneration_extended,regeneration_level_2,slow_falling,slow_falling_extended,slowness,slowness_extended,slowness_level_2,strength,strength_extended,strength_level_2,swiftness,swiftness_extended,swiftness_level_2,thick,turtle_master,turtle_master_extended,turtle_master_level_2,water,water_breathing,water_breathing_extended,weakness,weakness_extended,weaving,wind_charged")
        Dim ArrowSet = AssetSet("fire_resistance,fire_resistance_extended,harming,harming_level_2,healing,healing_level_2,infested,invisibility,invisibility_extended,leaping,leaping_extended,leaping_level_2,luck,night_vision,night_vision_extended,oozing,poison,poison_extended,poison_level_2,regeneration,regeneration_extended,regeneration_level_2,slow_falling,slow_falling_extended,slowness,slowness_extended,slowness_level_2,strength,strength_extended,strength_level_2,swiftness,swiftness_extended,swiftness_level_2,turtle_master,turtle_master_extended,turtle_master_level_2,water_breathing,water_breathing_extended,weakness,weakness_extended,weaving,wind_charged")

        AddEntries("potion", PotionSet)
        AddEntries("splash", PotionSet)
        AddEntries("lingering", LingeringSet)
        AddEntries("arrow", ArrowSet)

        ' 合成物条目
        For Each M In Mats.Values.Where(Function(x) x.Grid IsNot Nothing OrElse x.Shapeless IsNot Nothing).OrderBy(Function(x) x.Name)
            Dim E As New Entry With {
                .Kind = "material", .Key = M.Key, .Mat = M,
                .Title = M.Name, .Sub2 = "主要来源 · " & M.Tag,
                .Icon = IconUrl("item:" & M.Key)}
            BuildSearchKey(E)
            AllEntries.Add(E)
        Next
    End Sub

    ''' <summary>资产清单 → 集合，用于判断某个变体是否真的有贴图。</summary>
    Private Function AssetSet(Source As String) As HashSet(Of String)
        Dim S As New HashSet(Of String)
        For Each Item In Source.Split(","c)
            S.Add(Item.Trim())
        Next
        Return S
    End Function

    ''' <summary>按「基础药水 → 增益 → 负面 → 特殊」的阅读顺序生成条目，同一效果内按 普通 / 延长 / 增强 排列。</summary>
    Private Sub AddEntries(Kind As String, Assets As HashSet(Of String))
        Dim Tiers As String() = {"", "_extended", "_level_2"}
        For Each BaseKey In EffectOrder
            If Not Effects.ContainsKey(BaseKey) Then Continue For
            Dim E = Effects(BaseKey)
            For Each Tier In Tiers
                Dim K = BaseKey & Tier
                If Not Assets.Contains(K) Then Continue For
                Dim Suffix As String = If(Tier = "_extended", "（延长）", If(Tier = "_level_2", " II", ""))
                Dim Title As String
                Select Case Kind
                    Case "potion" : Title = E.Name & Suffix
                    Case "splash" : Title = "喷溅型" & E.Name & Suffix
                    Case "lingering" : Title = "滞留型" & E.Name & Suffix
                    Case Else : Title = E.ShortName & "之箭" & Suffix
                End Select
                Dim Dur As String = If(Tier = "_extended", E.DurExt, If(Tier = "_level_2", E.DurII, E.DurBase))
                Dim NewEntry As New Entry With {
                    .Kind = Kind, .Key = K, .Eff = E, .Tier = Tier,
                    .Title = Title, .Sub2 = If(Dur = "" OrElse Dur = "—", "无固定时长", Dur),
                    .Icon = IconUrl(Kind & ":" & K)}
                BuildSearchKey(NewEntry)
                AllEntries.Add(NewEntry)
            Next
        Next
    End Sub

    Private Function IconUrl(Spec As String) As String
        Dim i = Spec.IndexOf(":"c)
        If i < 0 Then Return PathImage & "PotionItems/" & Spec & ".png"
        Dim Kind = Spec.Substring(0, i), Key = Spec.Substring(i + 1)
        Select Case Kind
            Case "potion" : Return PathImage & "Potions/potion/" & Key & ".png"
            Case "splash" : Return PathImage & "Potions/splash_potion/" & Key & ".png"
            Case "lingering" : Return PathImage & "Potions/lingering_potion/" & Key & ".png"
            Case "arrow" : Return PathImage & "Potions/tipped_arrow/" & Key & ".png"
            Case Else : Return PathImage & "PotionItems/" & Key & ".png"
        End Select
    End Function

#End Region

#Region "左侧清单"

    Private Sub BuildTabs()
        PanTabButtons.Children.Clear()
        TabButtons.Clear()
        For i = 0 To TabKeys.Length - 1
            Dim Idx As Integer = i
            Dim R As New RadioButton With {
                .Style = TryCast(FindResource("BrewTab"), Style),
                .Content = TabTexts(i), .GroupName = "BrewTab", .Tag = TabKeys(i),
                .IsChecked = (TabKeys(i) = CurTab)}
            AddHandler R.Checked, Sub(s, e)
                                      If _TabSyncing Then Return
                                      SwitchTab(Idx)
                                  End Sub
            PanTabButtons.Children.Add(R)
            TabButtons.Add(R)
        Next
    End Sub

    ''' <summary>切换分类：滑块滑到新标签，列表按方向左右滑动；右侧内容保持不变。</summary>
    Private Sub SwitchTab(Index As Integer)
        If Index < 0 OrElse Index >= TabKeys.Length Then Return
        If Index = CurTabIndex Then Return
        Dim Dir As Integer = If(Index > CurTabIndex, 1, -1)
        CurTabIndex = Index
        CurTab = TabKeys(Index)
        MoveTabSlider(True)
        SwitchList(Dir, True)
    End Sub

    ''' <summary>把选中底色移到当前标签下面（位置、宽度同时动画）。</summary>
    Private Sub MoveTabSlider(Animate As Boolean)
        If CurTabIndex < 0 OrElse CurTabIndex >= TabButtons.Count Then Return
        Dim Btn = TabButtons(CurTabIndex)
        If Btn Is Nothing OrElse Btn.ActualWidth < 1 Then Return
        Dim TargetX As Double
        Try
            TargetX = Btn.TransformToAncestor(PanTabs).Transform(New Point(0, 0)).X
        Catch
            Return
        End Try
        Dim Tr = TryCast(PanTabSlider.RenderTransform, TranslateTransform)
        If Tr Is Nothing Then
            Tr = New TranslateTransform(0, 0)
            PanTabSlider.RenderTransform = Tr
        End If
        If Not Animate OrElse AniControlEnabled <> 0 Then
            AniStop("BrewTab Slide")
            Tr.X = TargetX
            PanTabSlider.Width = Btn.ActualWidth
            Return
        End If
        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
        AniStart({AaTranslateX(PanTabSlider, TargetX - Tr.X, 230, 0, Ease),
                  AaWidth(PanTabSlider, Btn.ActualWidth - PanTabSlider.Width, 230, 0, Ease)}, "BrewTab Slide")
    End Sub

    ''' <summary>列表整体左右滑动换内容：旧内容按快照滑出，新内容从另一侧滑入。</summary>
    Private Sub SwitchList(Dir As Integer, Animate As Boolean)
        If Not Animate OrElse AniControlEnabled <> 0 OrElse PanListClip.ActualWidth < 20 Then
            ResetListSlide()
            RefreshList()
            PanListScroll.ScrollToTop()
            Return
        End If

        ' 上一次滑动可能被打断（连点分类）：先把残留的快照与位移清干净
        ResetListSlide()

        Dim Snap = FreezeListSnapshot()
        RefreshList()
        PanListScroll.ScrollToTop()

        ' 位移必须覆盖整个可视宽度，否则旧内容还没滑出视野就被移除，看起来是「停住后瞬间消失」
        Dim Off As Double = (PanListClip.ActualWidth + 24) * Dir
        Dim Tr = TryCast(PanList.RenderTransform, TranslateTransform)
        If Tr Is Nothing Then
            Tr = New TranslateTransform(0, 0)
            PanList.RenderTransform = Tr
        End If
        Tr.X = Off

        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
        Dim Anims As New List(Of AniData)
        If Snap IsNot Nothing Then Anims.Add(AaTranslateX(Snap, -Off, 280, 0, Ease))
        Anims.Add(AaTranslateX(PanList, -Off, 300, 0, Ease))
        Anims.Add(AaCode(Sub()
                             Dim T2 = TryCast(PanList.RenderTransform, TranslateTransform)
                             If T2 IsNot Nothing Then T2.X = 0
                             DropListSnapshot()
                         End Sub, 310))
        AniStart(Anims.ToArray(), "Brew List Slide")
        ' 兜底：动画被 AniStop 掐掉时回调不会执行，用定时器把残留清掉
        SlideGuard.Stop()
        SlideGuard.Start()
    End Sub

    ''' <summary>把滑动的中间状态复位：位移归零、快照移除。可重复调用。</summary>
    Private Sub ResetListSlide()
        AniStop("Brew List Slide")
        SlideGuard.Stop()
        Dim Tr = TryCast(PanList.RenderTransform, TranslateTransform)
        If Tr IsNot Nothing Then Tr.X = 0
        DropListSnapshot()
    End Sub

    Private Sub DropListSnapshot()
        Try
            Dim Extra = PanListClip.Children.OfType(Of FrameworkElement)().Where(Function(cc) Not TypeOf cc Is ScrollViewer).ToList()
            For Each One In Extra
                PanListClip.Children.Remove(One)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "清理炼药查询列表快照失败")
        End Try
    End Sub

    ''' <summary>把当前可见列表截图，作为滑动出去的旧内容。</summary>
    Private Function FreezeListSnapshot() As FrameworkElement
        Try
            Dim W As Double = PanListScroll.ActualWidth
            Dim H As Double = PanListScroll.ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
            Dim Bmp As New RenderTargetBitmap(CInt(W), CInt(H), 96, 96, PixelFormats.Pbgra32)
            Bmp.Render(PanListScroll)
            Bmp.Freeze()
            Dim Overlay As New Border With {
                .Width = W, .Height = H,
                .HorizontalAlignment = HorizontalAlignment.Left,
                .VerticalAlignment = VerticalAlignment.Top,
                .IsHitTestVisible = False,
                .RenderTransform = New TranslateTransform(0, 0),
                .Background = New ImageBrush(Bmp) With {
                    .Stretch = Stretch.None, .AlignmentX = AlignmentX.Left, .AlignmentY = AlignmentY.Top}}
            PanListClip.Children.Add(Overlay)
            Return Overlay
        Catch ex As Exception
            Logger.Warn(ex, "创建炼药查询列表快照失败")
            Return Nothing
        End Try
    End Function

    ''' <summary>上一次刷新用的分类与查询词：切分类的滑动动画与搜索防抖定时器会连着触发两次，这里跳过重复的那次。</summary>
    Private LastListTab As String = Nothing
    Private LastListQuery As String = Nothing

    Private Sub RefreshList()
        Dim Q = If(TextSearch.Text, "").Trim().ToLowerInvariant()
        If Q = LastListQuery AndAlso String.Equals(CurTab, LastListTab, StringComparison.Ordinal) AndAlso RowPool.Count >= VisibleEntries.Count Then
            UpdateRowSelection()
            Return
        End If
        LastListTab = CurTab
        LastListQuery = Q
        VisibleEntries.Clear()
        For Each E In AllEntries
            If E.Kind <> CurTab Then Continue For
            If Q <> "" AndAlso Not MatchEntry(E, Q) Then Continue For
            VisibleEntries.Add(E)
        Next

        '行控件全部复用：只改文字与图标，多余的行隐藏
        EnsureRows(VisibleEntries.Count)
        For I As Integer = 0 To RowPool.Count - 1
            If I < VisibleEntries.Count Then
                BindRow(I, VisibleEntries(I))
            ElseIf RowPool(I).Visibility <> Visibility.Collapsed Then
                RowPool(I).Visibility = Visibility.Collapsed
            End If
        Next
        EnsureEmptyHint()
        EmptyHint.Visibility = If(VisibleEntries.Count = 0, Visibility.Visible, Visibility.Collapsed)
        UpdateRowSelection()
    End Sub

    Private Function MatchEntry(E As Entry, Q As String) As Boolean
        If Q Is Nothing OrElse Q.Length = 0 Then Return True
        Dim Key As String = E.SearchKey
        If String.IsNullOrEmpty(Key) Then Return MatchEntrySlow(E, Q)
        Return Key.IndexOf(Q, StringComparison.Ordinal) >= 0
    End Function

    ''' <summary>检索串缺失时的兜底匹配（正常不会走到）。</summary>
    Private Function MatchEntrySlow(E As Entry, Q As String) As Boolean
        If If(E.Title, "").ToLowerInvariant().Contains(Q) Then Return True
        If E.Kind = "material" Then
            Return E.Mat.Name.ToLowerInvariant().Contains(Q) OrElse E.Mat.Tag.Contains(Q)
        End If
        If E.Eff IsNot Nothing Then
            If E.Eff.Desc.Contains(Q) Then Return True
            If E.Eff.Ingredient <> "" AndAlso Mats.ContainsKey(E.Eff.Ingredient) Then
                If Mats(E.Eff.Ingredient).Name.Contains(Q) Then Return True
            End If
        End If
        Return False
    End Function

    ''' <summary>
    ''' 拼出条目的检索串（小写）。
    ''' <para/>命中面与原来看字段的判断保持一致：标题 / 材料名 / 材料分类 / 效果说明 / 酿造材料名。
    ''' </summary>
    Private Sub BuildSearchKey(E As Entry)
        If E Is Nothing Then Return
        Dim Sb As New Text.StringBuilder()
        Sb.Append(If(E.Title, "")).Append(ChrW(1))
        '拼音首字母：输入 xj 命中「迅捷药水」
        Sb.Append(ModPinyin.Initials(If(E.Title, ""))).Append(ChrW(1))
        If E.Mat IsNot Nothing Then
            Sb.Append(If(E.Mat.Name, "")).Append(ChrW(1))
            Sb.Append(ModPinyin.Initials(If(E.Mat.Name, ""))).Append(ChrW(1))
            Sb.Append(If(E.Mat.Tag, "")).Append(ChrW(1))
        End If
        If E.Eff IsNot Nothing Then
            Sb.Append(If(E.Eff.Desc, "")).Append(ChrW(1))
            If Not String.IsNullOrEmpty(E.Eff.Ingredient) Then
                Dim M As MatDef = Nothing
                If Mats.TryGetValue(E.Eff.Ingredient, M) AndAlso M IsNot Nothing Then
                    Sb.Append(M.Name).Append(ChrW(1))
                    Sb.Append(ModPinyin.Initials(M.Name)).Append(ChrW(1))
                End If
            End If
        End If
        E.SearchKey = Sb.ToString().ToLowerInvariant()
    End Sub

    ''' <summary>把行控件补齐到指定行数（只建一次）。</summary>
    Private Sub EnsureRows(Count As Integer)
        If RowPool.Count >= Count Then Return
        Dim T1Brush = TryCast(FindResource("BrushText1"), Brush)
        Dim T3Brush = TryCast(FindResource("BrushText3"), Brush)
        For I As Integer = RowPool.Count To Count - 1
            Dim Idx As Integer = I
            Dim Row As New Border With {.Height = 40, .RenderTransform = New TranslateTransform(0, 0), .Visibility = Visibility.Collapsed}
            Row.Style = TryCast(FindResource("BrewRow"), Style)

            Dim G As New Grid
            G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(3)})
            G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

            Dim Bar As New Border With {
                .Width = 3, .Height = 18, .CornerRadius = New CornerRadius(2),
                .HorizontalAlignment = HorizontalAlignment.Left, .VerticalAlignment = VerticalAlignment.Center,
                .Background = Brushes.Transparent, .Opacity = 0}
            G.Children.Add(Bar)

            Dim Img As New Image With {
                .Width = 24, .Height = 24,
                .Margin = New Thickness(7, 0, 9, 0), .VerticalAlignment = VerticalAlignment.Center,
                .RenderTransformOrigin = New Point(0.5, 0.5),
                .RenderTransform = New ScaleTransform(1, 1)}
            RenderOptions.SetBitmapScalingMode(Img, BitmapScalingMode.NearestNeighbor)
            Grid.SetColumn(Img, 1)
            G.Children.Add(Img)

            Dim Sp As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center}
            Dim Title As New TextBlock With {
                .FontSize = 12.5, .TextTrimming = TextTrimming.CharacterEllipsis, .Foreground = T1Brush}
            Sp.Children.Add(Title)
            Dim SubLine As New TextBlock With {
                .FontSize = 10, .Margin = New Thickness(0, 1, 0, 0),
                .Foreground = T3Brush, .TextTrimming = TextTrimming.CharacterEllipsis}
            Sp.Children.Add(SubLine)
            Grid.SetColumn(Sp, 2)
            G.Children.Add(Sp)

            Row.Child = G

            AddHandler Row.MouseLeftButtonDown,
                Sub()
                    Dim E = TryCast(Row.Tag, Entry)
                    If E IsNot Nothing Then SelectEntry(E, True)
                End Sub
            AddHandler Row.MouseEnter,
                Sub()
                    If AniControlEnabled <> 0 Then Return
                    AniStart({AaTranslateX(Row, 2 - CType(Row.RenderTransform, TranslateTransform).X, 160, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                              AaScaleTransform(Img, 1.12 - CType(Img.RenderTransform, ScaleTransform).ScaleX, 200, 0, New AniEaseOutFluent(AniEasePower.Weak))},
                             "BrewRow Hover " & Idx)
                End Sub
            AddHandler Row.MouseLeave,
                Sub()
                    If AniControlEnabled <> 0 Then Return
                    AniStart({AaTranslateX(Row, -CType(Row.RenderTransform, TranslateTransform).X, 180, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                              AaScaleTransform(Img, 1 - CType(Img.RenderTransform, ScaleTransform).ScaleX, 200, 0, New AniEaseOutFluent(AniEasePower.Weak))},
                             "BrewRow Hover " & Idx)
                End Sub

            RowPool.Add(Row)
            RowTitleText.Add(Title)
            RowSubText.Add(SubLine)
            RowIcon.Add(Img)
            RowAccent.Add(Bar)
            PanList.Children.Add(Row)
        Next
    End Sub

    ''' <summary>把第 Index 行绑到条目上（只改内容，不动控件树）。</summary>
    Private Sub BindRow(Index As Integer, E As Entry)
        If Index < 0 OrElse Index >= RowPool.Count Then Return
        Dim Row As Border = RowPool(Index)
        Row.Tag = E
        If RowTitleText(Index).Text <> E.Title Then RowTitleText(Index).Text = E.Title
        If RowSubText(Index).Text <> E.Sub2 Then RowSubText(Index).Text = E.Sub2
        Dim AccentColor As Color = If(E.Eff IsNot Nothing, E.Eff.Accent, HexColor("#5B7BD5"))
        Dim Br As SolidColorBrush = TryCast(RowAccent(Index).Background, SolidColorBrush)
        If Br Is Nothing OrElse Br.Color <> AccentColor Then
            Br = New SolidColorBrush(AccentColor)
            Br.Freeze()
            RowAccent(Index).Background = Br
        End If
        If Not String.Equals(TryCast(RowIcon(Index).Tag, String), E.Icon, StringComparison.Ordinal) Then
            RowIcon(Index).Tag = E.Icon
            RowIcon(Index).Source = GetIconSource(E.Icon)
        End If
        If Not String.Equals(TryCast(Row.ToolTip, String), E.Title, StringComparison.Ordinal) Then Row.ToolTip = E.Title
        If Row.Visibility <> Visibility.Visible Then
            Row.Visibility = Visibility.Visible
            Row.Opacity = 1
        End If
    End Sub

    ''' <summary>图标源缓存：同一张贴图在列表里反复出现时只解码一次。</summary>
    Private Shared Function GetIconSource(Path As String) As ImageSource
        If String.IsNullOrEmpty(Path) Then Return Nothing
        Dim Src As ImageSource = Nothing
        If IconSourceCache.TryGetValue(Path, Src) Then Return Src
        Try
            Src = CType(New MyBitmap(Path), ImageSource)
        Catch ex As Exception
            Src = Nothing
        End Try
        If Src IsNot Nothing Then
            If IconSourceCache.Count < 800 Then IconSourceCache(Path) = Src
        End If
        Return Src
    End Function

    Private Sub EnsureEmptyHint()
        If EmptyHint IsNot Nothing Then Return
        EmptyHint = New TextBlock With {
            .Text = "没有匹配的条目", .FontSize = 12, .Margin = New Thickness(10, 16, 10, 10),
            .Foreground = TryCast(FindResource("BrushText3"), Brush)}
        PanList.Children.Add(EmptyHint)
    End Sub

    Private Sub UpdateRowSelection()
        Dim SelBrush = TryCast(FindResource("BrushAccentSoft2"), Brush)
        For I As Integer = 0 To RowPool.Count - 1
            Dim Row As Border = RowPool(I)
            Dim E = TryCast(Row.Tag, Entry)
            If E Is Nothing Then Continue For
            Dim Sel = (CurEntry IsNot Nothing AndAlso CurEntry Is E)
            RowAccent(I).Opacity = If(Sel, 1, 0)
            Dim Target As Brush = If(Sel, SelBrush, Brushes.Transparent)
            If Not Row.Background Is Target Then Row.Background = Target
        Next
    End Sub

    Private Sub AnimateListEnter()
        Try
            If AniControlEnabled <> 0 Then Return
            Dim i = 0
            Dim Anims As New List(Of AniData)
            For Each Elem In PanList.Children.OfType(Of FrameworkElement)
                '行控件是复用的：被隐藏的行不能留在半透明状态，否则下次显示出来是看不见的
                If Elem.Visibility <> Visibility.Visible Then
                    Elem.Opacity = 1
                    Continue For
                End If
                If i > 16 Then Exit For
                Elem.Opacity = 0
                Dim Tr = TryCast(Elem.RenderTransform, TranslateTransform)
                If Tr Is Nothing Then
                    Tr = New TranslateTransform(0, 0)
                    Elem.RenderTransform = Tr
                End If
                Tr.Y = 8
                Anims.Add(AaOpacity(Elem, 1, 200, i * 18, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Elem, -8, 240, i * 18, New AniEaseOutFluent(AniEasePower.Weak)))
                i += 1
            Next
            If Anims.Count > 0 Then AniStart(Anims.ToArray(), "Brewing List Enter")
        Catch ex As Exception
            Logger.Warn(ex, "炼药查询列表入场动画失败")
        End Try
    End Sub

    ''' <summary>搜索输入防抖：连续输入时只在停手后刷一次列表。</summary>
    Private Sub QueueSearch()
        If SearchTimer Is Nothing Then
            SearchTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(110)}
            AddHandler SearchTimer.Tick,
                Sub()
                    SearchTimer.Stop()
                    RefreshList()
                End Sub
        End If
        SearchTimer.Stop()
        SearchTimer.Start()
    End Sub

    Private Sub TextSearch_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TextSearch.TextChanged
        If Not _Loaded Then Return
        QueueSearch()
    End Sub

#End Region

#Region "右侧工作区"

    Private Sub SelectEntry(E As Entry, Animate As Boolean)
        If E Is Nothing Then Return
        If CurEntry Is E Then Return
        CurEntry = E
        UpdateRowSelection()

        If E.Kind = "material" Then
            ShowMaterial(E, Animate)
        Else
            ShowPotion(E, Animate)
        End If
    End Sub

    ' ---------- 药水：固定四块，切换时做高度与内容过渡 ----------
    Private CardHero As Border
    Private CardFlow As Border
    Private CardVariant As Border
    Private CardSource As Border
    Private HeroBody As FrameworkElement
    Private FlowBody As StackPanel
    Private FlowRowsPanel As StackPanel
    Private VariantBody As FrameworkElement
    Private SourceBody As FrameworkElement
    Private FlowKeys As New List(Of String)
    Private _LastShownKind As String = ""
    ''' <summary>高度是否被钉住（切换动画收尾后），宽度一变就恢复 Auto。</summary>
    Private _PotionHeightsPinned As Boolean = False
    Private _PotionPinnedWidth As Double = 0

    Private Class FlowRow
        Public Key As String
        Public Ctrl As Border
        Public IsNew As Boolean
    End Class

    Private Sub ShowPotion(E As Entry, Animate As Boolean)
        Dim FromMaterial = (PanMaterialHost.Visibility = Visibility.Visible)
        Dim FromPotion = (_LastShownKind = "potion" AndAlso CardHero IsNot Nothing AndAlso PanWork.Children.Count = 4)
        _LastShownKind = "potion"

        If Animate AndAlso FromPotion AndAlso Not FromMaterial AndAlso AniControlEnabled = 0 Then
            PanMaterialHost.Visibility = Visibility.Collapsed
            PanWork.Visibility = Visibility.Visible
            Try
                SwitchPotionContent(E)
                Return
            Catch ex As Exception
                Logger.Error(ex, "炼药查询过渡动画失败：" & E.Title)
            End Try
        End If

        If Animate AndAlso FromMaterial AndAlso AniControlEnabled = 0 Then
            ' 合成物 → 药水：交叉淡入淡出
            Try
                CrossToPotion(E)
                Return
            Catch ex As Exception
                Logger.Error(ex, "炼药查询交叉切换失败：" & E.Title)
            End Try
        End If

        ' 首次进入：整栏重建，配合原有的逐块上浮淡入
        PanMaterialHost.Visibility = Visibility.Collapsed
        PanWork.Visibility = Visibility.Visible
        Try
            RebuildPotion(E)
        Catch ex As Exception
            Logger.Error(ex, "炼药查询构建配方失败：" & E.Title)
            PanWork.Children.Clear()
            PanWork.Children.Add(New TextBlock With {
                .Text = "这条配方暂时无法展示：" & ex.Message, .FontSize = 12, .Margin = New Thickness(4, 10, 4, 10),
                .TextWrapping = TextWrapping.Wrap,
                .Foreground = TryCast(FindResource("BrushText2"), Brush)})
            Return
        End Try
        If Animate Then
            AniStart(AaCode(Sub() AnimateWorkEnter(), 20, True), "Brewing Work Anim")
        Else
            AnimateWorkEnter()
        End If
    End Sub

    ''' <summary>合成物 → 药水：旧内容淡出，新内容淡入并轻微上浮，整体高度同步过渡。</summary>
    Private Sub CrossToPotion(E As Entry)
        AniStop("BrewCross")
        Dim OldH = Math.Max(1.0, PanRightHost.ActualHeight)
        Dim Old = PanMaterialHost
        AniStart({AaOpacity(Old, -Old.Opacity, 100),
                  AaCode(Sub()
                             Old.Visibility = Visibility.Collapsed
                             Old.Opacity = 1
                             RebuildPotion(E)
                             PanWork.Visibility = Visibility.Visible
                             AnimateCrossIn(PanWork, OldH)
                         End Sub, 0, True)}, "BrewCross")
    End Sub

    ''' <summary>药水 → 合成物：同样的交叉过渡。</summary>
    Private Sub CrossToMaterial(E As Entry)
        AniStop("BrewCross")
        Dim OldH = Math.Max(1.0, PanRightHost.ActualHeight)
        Dim Old = PanWork
        AniStart({AaOpacity(Old, -Old.Opacity, 100),
                  AaCode(Sub()
                             Old.Visibility = Visibility.Collapsed
                             Old.Opacity = 1
                             PanMaterialHost.Visibility = Visibility.Visible
                             ' 交叉过渡由整块容器淡入负责，格子内容保持可见（否则九宫格会是空的）
                             ApplyMaterial(E, False)
                             AnimateCrossIn(PanMaterialHost, OldH)
                         End Sub, 0, True)}, "BrewCross")
    End Sub

    ''' <summary>新容器淡入上浮，同时把外层容器高度从旧值滑到新值。</summary>
    Private Sub AnimateCrossIn(Target As FrameworkElement, OldHeight As Double)
        Target.Opacity = 0
        Target.RenderTransform = New TranslateTransform(0, 10)
        PanRightHost.ClearValue(FrameworkElement.HeightProperty)
        PanRightHost.UpdateLayout()
        Dim NewH = Math.Max(1.0, PanRightHost.ActualHeight)
        PanRightHost.Height = OldHeight
        PanRightHost.UpdateLayout()

        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
        Dim Anims As New List(Of AniData)
        Anims.Add(AaOpacity(Target, 1, 190, 0, Ease))
        Anims.Add(AaTranslateY(Target, -10, 210, 0, Ease))
        If Math.Abs(NewH - OldHeight) > 0.5 Then Anims.Add(AaHeight(PanRightHost, NewH - OldHeight, 220, 0, Ease))
        Anims.Add(AaCode(Sub() PanRightHost.ClearValue(FrameworkElement.HeightProperty), 240))
        AniStart(Anims.ToArray(), "BrewCross In")
    End Sub

    ''' <summary>四张卡片只建一次，之后复用，才能做高度过渡。</summary>
    Private Sub EnsurePotionSkeleton()
        If CardHero IsNot Nothing Then Return
        CardHero = MakeCard()
        CardFlow = MakeCard()
        CardVariant = MakeCard()
        CardSource = MakeCard()

        FlowBody = New StackPanel
        FlowRowsPanel = New StackPanel
        FlowBody.Children.Add(MakeSectionTitle("酿造流程", "酿造台每 20 秒完成一步，1 份烈焰粉可供 20 次酿造"))
        FlowBody.Children.Add(FlowRowsPanel)
        CardFlow.Child = FlowBody

        PanWork.Children.Clear()
        PanWork.Children.Add(CardHero)
        PanWork.Children.Add(CardFlow)
        PanWork.Children.Add(CardVariant)
        PanWork.Children.Add(CardSource)
    End Sub

    ''' <summary>把四块高度恢复成「跟随内容」，避免被动画写死。</summary>
    Private Sub ResetCardHeights()
        For Each Card In {CardHero, CardFlow, CardVariant, CardSource}
            If Card Is Nothing Then Continue For
            Card.ClearValue(FrameworkElement.HeightProperty)
        Next
        _PotionHeightsPinned = False
    End Sub

    ''' <summary>把四块高度钉成精确值；等宽度变化时再恢复 Auto。</summary>
    Private Sub PinCardHeights(H1 As Double, H2 As Double, H3 As Double, H4 As Double)
        If CardHero IsNot Nothing Then CardHero.Height = Math.Max(1.0, H1)
        If CardFlow IsNot Nothing Then CardFlow.Height = Math.Max(1.0, H2)
        If CardVariant IsNot Nothing Then CardVariant.Height = Math.Max(1.0, H3)
        If CardSource IsNot Nothing Then CardSource.Height = Math.Max(1.0, H4)
        _PotionHeightsPinned = True
        _PotionPinnedWidth = If(CardHero IsNot Nothing, CardHero.ActualWidth, 0)
    End Sub

    ''' <summary>宽度变化（窗口缩放）时，把钉住的高度交还给内容自适应。</summary>
    Private Sub PanWork_SizeChanged(sender As Object, e As SizeChangedEventArgs)
        If Not _PotionHeightsPinned Then Return
        If Math.Abs(e.NewSize.Width - _PotionPinnedWidth) < 0.5 Then Return
        ResetCardHeights()
    End Sub

    ''' <summary>整栏重建（首次进入 / 从合成物切回）。</summary>
    Private Sub RebuildPotion(E As Entry)
        EnsurePotionSkeleton()
        AniStop("BrewPot Switch")
        PotionGuard.Stop()
        ResetCardHeights()

        HeroBody = BuildHeroBody(E)
        CardHero.Child = HeroBody

        Dim Rows = BuildFlowRows(E, Nothing, Nothing)
        FlowRowsPanel.Children.Clear()
        FlowKeys.Clear()
        For Each R In Rows
            FlowRowsPanel.Children.Add(R.Ctrl)
            FlowKeys.Add(R.Key)
        Next

        VariantBody = BuildVariantBody(E)
        CardVariant.Child = VariantBody

        SourceBody = BuildSourceBody(E)
        CardSource.Child = SourceBody
    End Sub

    ''' <summary>
    ''' 药水 → 药水：四块高度顺滑过渡（下方卡片随之补齐），
    ''' 流程逐行比对（相同的行原地不动，不同的行右出左进），其余板块内容淡出淡入。
    ''' </summary>
    Private Sub SwitchPotionContent(E As Entry)
        EnsurePotionSkeleton()
        AniStop("BrewPot Switch")
        ResetCardHeights()
        ResetTileOpacity()

        Dim NewHero = BuildHeroBody(E)
        Dim NewVar = BuildVariantBody(E)
        Dim NewSrc = BuildSourceBody(E)

        ' 旧行快照
        Dim OldKeys = FlowKeys.ToList()
        Dim OldRows As New List(Of Border)
        For Each Ctrl In FlowRowsPanel.Children.OfType(Of Border)
            OldRows.Add(Ctrl)
        Next

        ' 新行：键相同则复用旧控件
        Dim NewRows = BuildFlowRows(E, OldRows, OldKeys)

        ' 高度先钉住当前值：Height 是 NaN 时做不了增量动画
        Dim H0Hero = Math.Max(1.0, CardHero.ActualHeight)
        Dim H0Flow = Math.Max(1.0, CardFlow.ActualHeight)
        Dim H0Var = Math.Max(1.0, CardVariant.ActualHeight)
        Dim H0Src = Math.Max(1.0, CardSource.ActualHeight)
        CardHero.Height = H0Hero
        CardFlow.Height = H0Flow
        CardVariant.Height = H0Var
        CardSource.Height = H0Src

        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
        Dim Anims As New List(Of AniData)

        ' 其余三块：旧内容淡出
        If HeroBody IsNot Nothing Then Anims.Add(AaOpacity(HeroBody, -HeroBody.Opacity, 110))
        If VariantBody IsNot Nothing Then Anims.Add(AaOpacity(VariantBody, -VariantBody.Opacity, 110))
        If SourceBody IsNot Nothing Then Anims.Add(AaOpacity(SourceBody, -SourceBody.Opacity, 110))

        ' 流程：被替换的旧行向右移出
        Dim ExitRows As New List(Of Border)
        For i = 0 To OldRows.Count - 1
            Dim Same = (i < NewRows.Count AndAlso i < OldKeys.Count AndAlso OldKeys(i) = NewRows(i).Key)
            If Same Then Continue For
            Dim Row = OldRows(i)
            ExitRows.Add(Row)
            Anims.Add(AaTranslateX(Row, 44, 110, 0, Ease))
            Anims.Add(AaOpacity(Row, -Row.Opacity, 110))
        Next

        ' 110ms：换内容 → 让布局给出真实高度 → 高度过渡 + 新内容逐格出现
        Anims.Add(AaCode(Sub()
                             CardHero.Child = NewHero
                             CardVariant.Child = NewVar
                             CardSource.Child = NewSrc
                             SwapFlowRows(NewRows, ExitRows)
                             HeroBody = NewHero
                             VariantBody = NewVar
                             SourceBody = NewSrc

                             ' 用「Auto 真实高度」当动画目标：动画终值就等于自然高度，收尾恢复 Auto 时零跳动
                             Dim Cards As Border() = {CardHero, CardFlow, CardVariant, CardSource}
                             Dim Cur(3) As Double
                             For i2 = 0 To 3
                                 Cur(i2) = Math.Max(1.0, Cards(i2).Height)
                                 Cards(i2).ClearValue(FrameworkElement.HeightProperty)
                             Next
                             PanWork.UpdateLayout()
                             Dim Nat(3) As Double
                             For i2 = 0 To 3
                                 Nat(i2) = Math.Max(1.0, Cards(i2).ActualHeight)
                                 Cards(i2).Height = Cur(i2)
                             Next
                             PanWork.UpdateLayout()

                             Dim In1 As New List(Of AniData)
                             For i2 = 0 To 3
                                 In1.Add(AaHeight(Cards(i2), Nat(i2) - Cur(i2), 190, 0, Ease))
                             Next
                             ' 目标卡整体淡入
                             NewHero.Opacity = 0
                             NewHero.RenderTransform = New TranslateTransform(0, -6)
                             In1.Add(AaOpacity(NewHero, 1, 170, 0, New AniEaseOutFluent(AniEasePower.Weak)))
                             In1.Add(AaTranslateY(NewHero, 6, 190, 0, New AniEaseOutFluent(AniEasePower.Weak)))
                             ' 形态 / 来源的方格逐个出现
                             In1.AddRange(TileStaggerAnims(NewVar, 60))
                             In1.AddRange(TileStaggerAnims(NewSrc, 110))
                             ' 新行从左移入
                             Dim k = 0
                             For Each R In NewRows
                                 If Not R.IsNew Then Continue For
                                 In1.Add(AaTranslateX(R.Ctrl, 44, 210, k * 20, Ease))
                                 In1.Add(AaOpacity(R.Ctrl, 1, 210, k * 20, Ease))
                                 k += 1
                             Next
                             ' 高度动画结束即恢复 Auto（此时 Auto 与终值一致）
                             In1.Add(AaCode(Sub() ResetCardHeights(), 200))
                             AniStart(In1.ToArray(), "BrewPot In")
                         End Sub, 110))

        AniStart(Anims.ToArray(), "BrewPot Switch")
        ' 兜底：动画被打断时高度也要复位
        PotionGuard.Stop()
        PotionGuard.Start()
    End Sub

    ''' <summary>把板块里的物品方格排成逐个淡入（返回动画数据，由调用方统一启动）。</summary>
    Private Function TileStaggerAnims(Body As FrameworkElement, BaseDelay As Integer) As List(Of AniData)
        Dim L As New List(Of AniData)
        If Body Is Nothing Then Return L
        Body.Opacity = 1
        Dim Sp = TryCast(Body, StackPanel)
        If Sp Is Nothing Then Return L
        Dim Wrap = Sp.Children.OfType(Of WrapPanel)().FirstOrDefault()
        If Wrap Is Nothing Then Return L
        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Weak)
        Dim i = 0
        For Each C In Wrap.Children.OfType(Of FrameworkElement)()
            C.Opacity = 0
            L.Add(AaOpacity(C, 1, 150, BaseDelay + i * 26, Ease))
            i += 1
        Next
        Return L
    End Function

    ''' <summary>被标记为隐藏的方格复位，避免动画被打断后一直不显示。</summary>
    Private Sub ResetTileOpacity()
        For Each Body In {VariantBody, SourceBody}
            If Body Is Nothing Then Continue For
            Body.Opacity = 1
            Dim Sp = TryCast(Body, StackPanel)
            If Sp Is Nothing Then Continue For
            Dim Wrap = Sp.Children.OfType(Of WrapPanel)().FirstOrDefault()
            If Wrap Is Nothing Then Continue For
            For Each C In Wrap.Children.OfType(Of FrameworkElement)()
                C.Opacity = 1
            Next
        Next
    End Sub

    ''' <summary>把流程行换成新列表；被替换的旧行在动画结束后从树上摘掉。</summary>
    Private Sub SwapFlowRows(NewRows As List(Of FlowRow), ExitRows As List(Of Border))
        For Each Old In ExitRows
            FlowRowsPanel.Children.Remove(Old)
        Next
        FlowRowsPanel.Children.Clear()
        FlowKeys.Clear()
        For Each R In NewRows
            If R.IsNew Then
                R.Ctrl.RenderTransform = New TranslateTransform(-44, 0)
                R.Ctrl.Opacity = 0
            Else
                R.Ctrl.RenderTransform = New TranslateTransform(0, 0)
                R.Ctrl.Opacity = 1
            End If
            FlowRowsPanel.Children.Add(R.Ctrl)
            FlowKeys.Add(R.Key)
        Next
    End Sub

    ''' <summary>估一张卡片容纳某内容时的高度（内容未挂载也能量）。</summary>
    Private Function MeasureCardHeight(Card As Border, Body As FrameworkElement) As Double
        If Card Is Nothing OrElse Body Is Nothing Then Return 0
        Dim Pad = Card.Padding
        Dim Bd = Card.BorderThickness
        Dim W As Double = Card.ActualWidth - Pad.Left - Pad.Right - Bd.Left - Bd.Right
        If W < 120 Then W = 640
        Body.Measure(New Size(W, Double.PositiveInfinity))
        Return Body.DesiredSize.Height + Pad.Top + Pad.Bottom + Bd.Top + Bd.Bottom
    End Function

    ''' <summary>构建酿造步骤行；与旧行同键则直接复用旧控件。</summary>
    Private Function BuildFlowRows(E As Entry, OldRows As List(Of Border), OldKeys As List(Of String)) As List(Of FlowRow)
        Dim Result As New List(Of FlowRow)
        Dim Steps = BuildChain(E)
        Dim i = 0
        For Each S In Steps
            Dim Key = S.InSpec & "|" & S.IngSpec & "|" & S.OutSpec
            Dim Row As New FlowRow With {.Key = Key}
            Dim Reused = (OldRows IsNot Nothing AndAlso i < OldRows.Count AndAlso i < OldKeys.Count AndAlso OldKeys(i) = Key)
            If Reused Then
                Row.Ctrl = OldRows(i)
                Row.Ctrl.Opacity = 1
                Row.Ctrl.RenderTransform = New TranslateTransform(0, 0)
                Row.IsNew = False
            Else
                Row.Ctrl = BuildStepRow(S, i + 1)
                Row.IsNew = True
            End If
            Result.Add(Row)
            i += 1
        Next
        Return Result
    End Function

    ' ---------- 合成物：固定骨架，只淡换内容 ----------
    Private Sub ShowMaterial(E As Entry, Animate As Boolean)
        Dim JustShown = (PanMaterialHost.Visibility <> Visibility.Visible)
        Dim FromPotion = (PanWork.Visibility = Visibility.Visible)
        _LastShownKind = "material"

        If Not Animate Then
            PanWork.Visibility = Visibility.Collapsed
            PanMaterialHost.Visibility = Visibility.Visible
            ApplyMaterial(E, False)
            Return
        End If

        If JustShown AndAlso FromPotion AndAlso AniControlEnabled = 0 Then
            ' 药水 → 合成物：交叉淡入淡出
            Try
                CrossToMaterial(E)
                Return
            Catch ex As Exception
                Logger.Error(ex, "炼药查询交叉切换失败：" & E.Title)
            End Try
        End If

        PanWork.Visibility = Visibility.Collapsed
        PanMaterialHost.Visibility = Visibility.Visible

        AniStop("BrewMat Fade")
        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Weak)

        If JustShown Then
            ' 从药水页切过来：整块内容（含格子里的物品）一起淡入
            ApplyMaterial(E, True)
            Dim InAnims As New List(Of AniData)
            InAnims.Add(AaOpacity(PanCraftBody, 1, 200, 0, Ease))
            InAnims.Add(AaOpacity(PanUsageBody, 1, 200, 60, Ease))
            Dim k = 0
            For Each Img In VisibleCraftIcons()
                InAnims.Add(AaOpacity(Img, 1, 170, 40 + k * 12, Ease))
                k += 1
            Next
            InAnims.Add(AaOpacity(ImgMatResult, 1, 170, 90, Ease))
            AniStart(InAnims.ToArray(), "BrewMat Fade")
            Return
        End If

        ' 合成物之间切换：文字淡出、格子里的物品淡出 → 换数据 → 一起淡入（网格框体始终不动）
        Dim OutAnims As New List(Of AniData)
        OutAnims.Add(AaOpacity(PanCraftBody, -PanCraftBody.Opacity, 90))
        OutAnims.Add(AaOpacity(PanUsageBody, -PanUsageBody.Opacity, 90))
        Dim i = 0
        For Each Img In VisibleCraftIcons()
            OutAnims.Add(AaOpacity(Img, -Img.Opacity, 80, i * 10))
            i += 1
        Next
        OutAnims.Add(AaOpacity(ImgMatResult, -ImgMatResult.Opacity, 80, 30))
        OutAnims.Add(AaCode(Sub()
                                ApplyMaterial(E, True)
                                Dim InAnims As New List(Of AniData)
                                InAnims.Add(AaOpacity(PanCraftBody, 1, 190, 0, Ease))
                                InAnims.Add(AaOpacity(PanUsageBody, 1, 190, 55, Ease))
                                Dim j = 0
                                For Each Img2 In VisibleCraftIcons()
                                    InAnims.Add(AaOpacity(Img2, 1, 160, j * 12, Ease))
                                    j += 1
                                Next
                                InAnims.Add(AaOpacity(ImgMatResult, 1, 160, 70, Ease))
                                AniStart(InAnims.ToArray(), "BrewMat Fade")
                            End Sub, 0, True))
        AniStart(OutAnims.ToArray(), "BrewMat Fade")
    End Sub

    Private Function VisibleCraftIcons() As List(Of Image)
        Dim L As New List(Of Image)
        For Each Img In CraftCellImages
            If Img.Visibility = Visibility.Visible Then L.Add(Img)
        Next
        Return L
    End Function

    ''' <summary>把材料数据填进固定骨架（不重建控件）。StartHidden 用于先隐藏再由动画淡入。</summary>
    Private Sub ApplyMaterial(E As Entry, StartHidden As Boolean)
        Dim M = E.Mat
        ImgMatIcon.Source = New MyBitmap(IconUrl("item:" & M.Key))
        LabMatName.Text = M.Name

        PanMatChips.Children.Clear()
        PanMatChips.Children.Add(MakeChip("合成物", HexColor("#5B7BD5")))
        PanMatChips.Children.Add(MakeChip("产出 " & M.Count & " 个", HexColor("#4E9331")))
        If M.Shapeless IsNot Nothing Then PanMatChips.Children.Add(MakeChip("无序合成", HexColor("#8A6D3B")))

        LabMatSource.Text = "主要来源 · " & M.Source

        ' 九宫格：有序配方按图案填，无序配方从左上角依次排开
        Dim Slots(8) As String
        If M.Grid IsNot Nothing Then
            For r = 0 To 2
                For col = 0 To 2
                    Dim Ch As Char = " "c
                    If r < M.Grid.Length AndAlso col < M.Grid(r).Length Then Ch = M.Grid(r)(col)
                    Dim ItemKey = ""
                    If Ch <> " "c AndAlso M.KeyMap.ContainsKey(Ch) Then ItemKey = M.KeyMap(Ch)
                    Slots(r * 3 + col) = ItemKey
                Next
            Next
        Else
            Dim i = 0
            For Each K In M.Shapeless
                If i > 8 Then Exit For
                Slots(i) = K
                i += 1
            Next
        End If
        For i = 0 To 8
            Dim Img = CraftCellImages(i)
            If Slots(i) = "" Then
                Img.Visibility = Visibility.Collapsed
            Else
                Img.Source = New MyBitmap(IconUrl("item:" & Slots(i)))
                Img.Visibility = Visibility.Visible
            End If
            Img.Opacity = If(StartHidden, 0, 1)
        Next

        ImgMatResult.Source = New MyBitmap(IconUrl("item:" & M.Key))
        ImgMatResult.Opacity = If(StartHidden, 0, 1)
        LabMatCount.Text = If(M.Count > 1, "×" & M.Count, "")

        ' 用于
        PanUsageList.Children.Clear()
        Dim Count = 0
        For Each Target In AllEntries
            If Target.Eff Is Nothing Then Continue For
            If Target.Eff.Ingredient <> M.Key Then Continue For
            Count += 1
            If Count > 24 Then Exit For
            Dim Tgt = Target
            PanUsageList.Children.Add(MakeItemTile(Tgt.Icon, Tgt.Title, Tgt.Sub2 & " · 点击切换",
                                                   Sub() JumpTo(Tgt.Kind, Tgt.Key),
                                                   If(Tgt.Tier = "_extended", "延", If(Tgt.Tier = "_level_2", "II", ""))))
        Next
        If Count = 0 Then
            ' 有些物品不是材料而是「输入物」（如玻璃瓶 → 水瓶）
            Dim Direct As String() = Nothing
            If InputUsage.TryGetValue(M.Key, Direct) Then
                For Each TargetKey In Direct
                    Dim Tgt = AllEntries.FirstOrDefault(Function(x) x.Kind = "potion" AndAlso x.Key = TargetKey)
                    If Tgt Is Nothing Then Continue For
                    Count += 1
                    Dim EntryRef = Tgt
                    PanUsageList.Children.Add(MakeItemTile(EntryRef.Icon, EntryRef.Title, EntryRef.Sub2 & " · 点击切换",
                                                           Sub() JumpTo(EntryRef.Kind, EntryRef.Key)))
                Next
            End If
        End If
        If Count = 0 Then
            PanUsageList.Children.Add(New TextBlock With {
                .Text = "没有直接使用该材料的药水", .FontSize = 11.5,
                .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        End If
    End Sub

    ''' <summary>九宫格骨架只建一次，之后只换图标。</summary>
    Private Sub BuildCraftGridOnce()
        If CraftCellImages.Count > 0 Then Return
        PanCraftGrid.Children.Clear()
        For r = 0 To 2
            PanCraftGrid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
            PanCraftGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Next
        For r = 0 To 2
            For col = 0 To 2
                Dim Cell As New Border With {
                    .Background = TryCast(FindResource("BrushSurface2"), Brush),
                    .BorderBrush = TryCast(FindResource("BrushBorder"), Brush),
                    .BorderThickness = New Thickness(1),
                    .CornerRadius = New CornerRadius(7),
                    .Margin = New Thickness(3),
                    .SnapsToDevicePixels = True}
                Dim Im As New Image With {
                    .Width = 40, .Height = 40, .Stretch = Stretch.Uniform,
                    .Visibility = Visibility.Collapsed}
                RenderOptions.SetBitmapScalingMode(Im, BitmapScalingMode.NearestNeighbor)
                Cell.Child = Im
                Grid.SetRow(Cell, r)
                Grid.SetColumn(Cell, col)
                PanCraftGrid.Children.Add(Cell)
                CraftCellImages.Add(Im)
            Next
        Next
    End Sub

    Private Sub AnimateWorkEnter()
        Try
            If AniControlEnabled <> 0 Then Return
            Dim i = 0
            Dim Anims As New List(Of AniData)
            For Each Elem As FrameworkElement In PanWork.Children
                Elem.Opacity = 0
                Elem.RenderTransform = New TranslateTransform(0, 14)
                Anims.Add(AaOpacity(Elem, 1, 240, i * 45, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Elem, -14, 300, i * 45, New AniEaseOutFluent(AniEasePower.Weak)))
                i += 1
            Next
            If Anims.Count > 0 Then AniStart(Anims.ToArray(), "Brewing Work Enter")
        Catch ex As Exception
            Logger.Warn(ex, "炼药查询工作区动画失败")
        End Try
    End Sub

    ' ---------- 药水 ----------
    Private Function BuildHeroBody(E As Entry) As FrameworkElement
        Dim G As New Grid

        Dim Row As New Grid
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

        Dim Accent As Color = If(E.Eff IsNot Nothing, E.Eff.Accent, HexColor("#5B7BD5"))
        Dim Icon = MakeSlot(E.Icon, 56, Accent)
        Icon.Margin = New Thickness(0, 0, 16, 0)
        Icon.VerticalAlignment = VerticalAlignment.Top
        Row.Children.Add(Icon)

        Dim Sp As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center}
        Dim TitleRow As New StackPanel With {.Orientation = Orientation.Horizontal}
        TitleRow.Children.Add(New TextBlock With {
            .Text = E.Title, .FontSize = 19, .FontWeight = FontWeights.SemiBold,
            .Foreground = TryCast(FindResource("BrushText1"), Brush), .VerticalAlignment = VerticalAlignment.Center})
        Sp.Children.Add(TitleRow)

        Dim InfoSp As New StackPanel With {.Orientation = Orientation.Horizontal, .Margin = New Thickness(0, 7, 0, 0)}
        If E.Eff IsNot Nothing Then
            InfoSp.Children.Add(MakeChip(KindName(E.Kind), HexColor("#5B7BD5")))
            Dim Dur = If(E.Tier = "_extended", E.Eff.DurExt, If(E.Tier = "_level_2", E.Eff.DurII, E.Eff.DurBase))
            If Dur <> "" AndAlso Dur <> "—" Then InfoSp.Children.Add(MakeChip("时长 " & Dur, HexColor("#4E9331")))
            If E.Eff.Ingredient <> "" AndAlso Mats.ContainsKey(E.Eff.Ingredient) Then
                InfoSp.Children.Add(MakeChip("关键材料 " & Mats(E.Eff.Ingredient).Name, HexColor("#8A6D3B")))
            End If
        Else
            InfoSp.Children.Add(MakeChip("合成物", HexColor("#5B7BD5")))
            InfoSp.Children.Add(MakeChip("产出 " & E.Mat.Count & " 个", HexColor("#4E9331")))
        End If
        Sp.Children.Add(InfoSp)

        Dim Desc As String = If(E.Eff IsNot Nothing, E.Eff.Desc, E.Mat.Source)
        Sp.Children.Add(New TextBlock With {
            .Text = Desc, .FontSize = 12, .Margin = New Thickness(0, 9, 0, 0),
            .TextWrapping = TextWrapping.Wrap, .LineHeight = 19,
            .Foreground = TryCast(FindResource("BrushText2"), Brush)})

        Grid.SetColumn(Sp, 1)
        Row.Children.Add(Sp)
        G.Children.Add(Row)
        Return G
    End Function

    ' ---------- 酿造链 ----------
    Private Function BuildChain(E As Entry) As List(Of BrewStep)
        Dim L As New List(Of BrewStep)
        If E.Eff Is Nothing Then Return L
        Dim EffKey = E.Eff.Key

        If EffKey = "luck" Then
            L.Add(New BrewStep With {.InSpec = "", .InName = "", .IngSpec = "", .IngName = "",
                                     .OutSpec = "potion:luck", .OutName = "幸运药水",
                                     .Note = "无法通过酿造获得，只能用命令或创造模式取得"})
            Return L
        End If

        AddChainTo(L, EffKey)
        If E.Tier = "_extended" Then
            L.Add(MakeStep("potion:" & EffKey, E.Eff.Name, "item:redstone", "红石粉",
                           "potion:" & EffKey & "_extended", E.Eff.Name & "（延长）",
                           "红石粉把时长拉长，但不会提高等级"))
        ElseIf E.Tier = "_level_2" Then
            L.Add(MakeStep("potion:" & EffKey, E.Eff.Name, "item:glowstone_dust", "荧石粉",
                           "potion:" & EffKey & "_level_2", E.Eff.Name & " II",
                           "荧石粉提升强度，但会缩短时长"))
        End If

        Dim Cur = "potion:" & E.Key
        Dim CurName = E.Eff.Name & If(E.Tier = "_extended", "（延长）", If(E.Tier = "_level_2", " II", ""))
        If E.Kind = "splash" OrElse E.Kind = "lingering" OrElse E.Kind = "arrow" Then
            L.Add(MakeStep(Cur, CurName, "item:gunpowder", "火药", "splash:" & E.Key, "喷溅型" & CurName,
                           "火药把药水变成可投掷的喷溅型"))
            Cur = "splash:" & E.Key
            CurName = "喷溅型" & CurName
        End If
        If E.Kind = "lingering" OrElse E.Kind = "arrow" Then
            L.Add(MakeStep(Cur, CurName, "item:dragon_breath", "龙息", "lingering:" & E.Key, "滞留型" & CurName,
                           "龙息让喷溅药水滞留在地面，形成效果云"))
            Cur = "lingering:" & E.Key
            CurName = "滞留型" & CurName
        End If
        If E.Kind = "arrow" Then
            L.Add(MakeStep(Cur, CurName, "item:arrow", "箭 ×8", "arrow:" & E.Key, CurName & "之箭 ×8",
                           "1 瓶滞留药水可浸制 8 支药箭"))
        End If
        Return L
    End Function

    ''' <summary>递归展开「到达某个基础药水」所需的全部步骤。</summary>
    Private Sub AddChainTo(L As List(Of BrewStep), EffKey As String)
        Dim E = Effects(EffKey)
        If E.CorruptFrom <> "" Then
            AddChainTo(L, E.CorruptFrom)
            Dim Src = Effects(E.CorruptFrom)
            L.Add(MakeStep("potion:" & Src.Key, Src.Name, "item:fermented_spider_eye", "发酵蛛眼",
                           "potion:" & E.Key, E.Name, "发酵蛛眼把效果「腐化」成相反的效果"))
            Return
        End If
        If EffKey = "water" Then
            L.Add(MakeStep("item:glass_bottle", "玻璃瓶", "item:water_bucket", "水源", "potion:water", "水瓶",
                           "把玻璃瓶对准水源或装满水的炼药锅右键"))
            Return
        End If
        Dim BaseKey = If(E.BaseFrom = "" OrElse E.BaseFrom = "none", "water", E.BaseFrom)
        AddChainTo(L, BaseKey)
        Dim Base = Effects(BaseKey)
        L.Add(MakeStep("potion:" & BaseKey, Base.Name, "item:" & E.Ingredient, MatName(E.Ingredient),
                       "potion:" & E.Key, E.Name, ""))
    End Sub

    Private Function MakeStep(InSpec As String, InName As String, IngSpec As String, IngName As String,
                              OutSpec As String, OutName As String, Note As String) As BrewStep
        Return New BrewStep With {.InSpec = InSpec, .InName = InName, .IngSpec = IngSpec,
                                  .IngName = IngName, .OutSpec = OutSpec, .OutName = OutName, .Note = Note}
    End Function

    Private Function MatName(Key As String) As String
        If Key = "" Then Return ""
        If Mats.ContainsKey(Key) Then Return Mats(Key).Name
        Return Key
    End Function

    Private Function NeedsAwkward(E As Entry) As Boolean
        If E.Eff Is Nothing Then Return False
        If E.Eff.Key = "awkward" Then Return False
        Return HasBase(E.Eff, "awkward")
    End Function

    Private Function HasBase(E As EffectDef, Target As String) As Boolean
        If E.Key = Target Then Return True
        If E.CorruptFrom <> "" Then Return HasBase(Effects(E.CorruptFrom), Target)
        If E.BaseFrom = "" OrElse E.BaseFrom = "none" Then Return False
        If E.BaseFrom = Target Then Return True
        If E.BaseFrom = E.Key Then Return False   ' 水瓶这类自引用，避免无限递归
        If Not Effects.ContainsKey(E.BaseFrom) Then Return False
        Return HasBase(Effects(E.BaseFrom), Target)
    End Function


    Private Function BuildStepRow(S As BrewStep, Index As Integer) As Border
        Dim Row As New Border With {
            .Background = TryCast(FindResource("BrushSurface2"), Brush),
            .BorderBrush = TryCast(FindResource("BrushBorder"), Brush),
            .BorderThickness = New Thickness(1), .CornerRadius = New CornerRadius(7),
            .Padding = New Thickness(11, 9, 13, 9), .Margin = New Thickness(0, 0, 0, 8)}
        Dim G As New Grid
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(26)})
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

        Dim Badge As New Border With {
            .Width = 20, .Height = 20, .CornerRadius = New CornerRadius(10),
            .Background = New SolidColorBrush(Color.FromArgb(46, 91, 123, 213)),
            .VerticalAlignment = VerticalAlignment.Center}
        Badge.Child = New TextBlock With {
            .Text = Index.ToString(), .FontSize = 10.5, .FontWeight = FontWeights.SemiBold,
            .HorizontalAlignment = HorizontalAlignment.Center, .VerticalAlignment = VerticalAlignment.Center,
            .Foreground = New SolidColorBrush(HexColor("#41559B"))}
        G.Children.Add(Badge)

        Dim Flow As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
        If S.InSpec <> "" Then
            Flow.Children.Add(MakeMiniSlot(S.InSpec))
            Flow.Children.Add(New TextBlock With {
                .Text = "＋", .FontSize = 12, .Margin = New Thickness(6, 0, 6, 0),
                .VerticalAlignment = VerticalAlignment.Center,
                .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        End If
        Flow.Children.Add(MakeMiniSlot(S.IngSpec))
        Flow.Children.Add(New TextBlock With {
            .Text = "→", .FontSize = 13, .Margin = New Thickness(8, 0, 8, 0),
            .VerticalAlignment = VerticalAlignment.Center,
            .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        Flow.Children.Add(MakeMiniSlot(S.OutSpec))
        Grid.SetColumn(Flow, 1)
        G.Children.Add(Flow)

        Dim TextSp As New StackPanel With {.Margin = New Thickness(12, 0, 0, 0), .VerticalAlignment = VerticalAlignment.Center}
        TextSp.Children.Add(New TextBlock With {
            .Text = S.OutName, .FontSize = 12.5, .FontWeight = FontWeights.SemiBold,
            .Foreground = TryCast(FindResource("BrushText1"), Brush)})
        Dim SubText As String = If(S.InSpec <> "", S.InName & " ＋ " & S.IngName, S.IngName)
        If S.Note <> "" Then SubText &= " · " & S.Note
        TextSp.Children.Add(New TextBlock With {
            .Text = SubText, .FontSize = 10.5, .Margin = New Thickness(0, 2, 0, 0),
            .TextWrapping = TextWrapping.Wrap, .LineHeight = 16,
            .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        Grid.SetColumn(TextSp, 2)
        G.Children.Add(TextSp)

        Row.Child = G
        Return Row
    End Function


    ' ---------- 变体快跳 ----------
    Private Function BuildVariantBody(E As Entry) As FrameworkElement
        Dim Sp As New StackPanel
        Sp.Children.Add(MakeSectionTitle("同种药水的其他形态", "点击方格切换，配方会自动更新"))

        Dim Flow As New WrapPanel
        Dim Found = False
        If E.Eff IsNot Nothing Then
            Dim Kinds As String() = {"potion", "splash", "lingering", "arrow"}
            Dim Tiers As String() = {"", "_extended", "_level_2"}
            For Each Kind In Kinds
                For Each Vr In Tiers
                    If E.Kind = Kind AndAlso E.Tier = Vr Then Continue For
                    Dim Tgt = AllEntries.FirstOrDefault(Function(x) x.Kind = Kind AndAlso x.Key = E.Eff.Key & Vr)
                    If Tgt Is Nothing Then Continue For
                    Found = True
                    Dim TargetEntry = Tgt
                    Flow.Children.Add(MakeItemTile(TargetEntry.Icon, TargetEntry.Title, KindName(TargetEntry.Kind) & If(TargetEntry.Sub2 <> "", " · " & TargetEntry.Sub2, ""),
                                                   Sub() JumpTo(TargetEntry.Kind, TargetEntry.Key),
                                                   If(TargetEntry.Tier = "_extended", "延", If(TargetEntry.Tier = "_level_2", "II", ""))))
                Next
            Next
        End If
        If Not Found Then
            Flow.Children.Add(New TextBlock With {
                .Text = "没有其他形态", .FontSize = 11.5,
                .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        End If
        Sp.Children.Add(Flow)
        Return Sp
    End Function

    ' ---------- 材料来源 ----------
    Private Function BuildSourceBody(E As Entry) As FrameworkElement
        Dim Sp As New StackPanel
        Sp.Children.Add(MakeSectionTitle("材料与主要来源", "悬浮查看该物品的主要来源，点击查看它的合成配方"))

        Dim Flow As New WrapPanel
        Dim Seen As New HashSet(Of String)
        Dim Steps = BuildChain(E)
        For Each S In Steps
            ' 输入物（如玻璃瓶）与材料都算「本配方需要的物品」
            If S.InSpec.StartsWithF("item:") Then
                Dim InK = S.InSpec.Substring(5)
                If Seen.Add(InK) Then Flow.Children.Add(MakeSourceTile(InK, S.InName))
            End If
            If Not S.IngSpec.StartsWithF("item:") Then Continue For
            Dim K = S.IngSpec.Substring(5)
            If K = "water_bucket" Then Continue For
            If Not Seen.Add(K) Then Continue For
            Flow.Children.Add(MakeSourceTile(K, S.IngName))
        Next

        If Flow.Children.Count = 0 Then
            Flow.Children.Add(New TextBlock With {
                .Text = "该药水不需要额外材料", .FontSize = 11.5,
                .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        End If
        Sp.Children.Add(Flow)
        Return Sp
    End Function

    ''' <summary>材料方格：悬浮显示「名称 + 主要来源 + 获取方式」，有合成条目时点击跳转。</summary>
    Private Function MakeSourceTile(Key As String, DisplayName As String) As Border
        Dim M As MatDef = Nothing
        Mats.TryGetValue(Key, M)
        Dim Name = If(M IsNot Nothing, M.Name, DisplayName)
        Dim Detail As String
        If M IsNot Nothing Then
            Detail = "主要来源 · " & M.Tag & Environment.NewLine & M.Source
        Else
            Detail = "无额外来源信息"
        End If
        Dim HasCraft = AllEntries.Any(Function(x) x.Kind = "material" AndAlso x.Key = Key)
        Dim Click As Action = Nothing
        If HasCraft Then
            Detail &= Environment.NewLine & "点击查看合成配方"
            Click = Sub() JumpTo("material", Key)
        End If
        Return MakeItemTile(IconUrl("item:" & Key), Name, Detail, Click)
    End Function


    ''' <summary>跳到某条目：只换右侧内容，左侧列表保持当前分类不动。</summary>
    Private Sub JumpTo(Kind As String, Key As String)
        Dim Tgt = AllEntries.FirstOrDefault(Function(x) x.Kind = Kind AndAlso x.Key = Key)
        If Tgt IsNot Nothing Then SelectEntry(Tgt, True)
    End Sub

#End Region

#Region "通用组件"

    ''' <summary>
    ''' 物品方格：图标 + 悬浮上浮/描边渐显/图标微放大，悬浮显示名称小卡，点击跳转。
    ''' OnClick 为 Nothing 时不可点击，只做展示。
    ''' </summary>
    Private Function MakeItemTile(IconUrl As String, Title As String, Detail As String,
                                  OnClick As Action, Optional Badge As String = "") As Border
        Dim Tile As New Border With {
            .Width = 48, .Height = 48, .CornerRadius = New CornerRadius(10),
            .Margin = New Thickness(0, 0, 8, 8),
            .Background = TryCast(FindResource("BrushSurface2"), Brush),
            .BorderBrush = TryCast(FindResource("BrushBorder"), Brush),
            .BorderThickness = New Thickness(1),
            .SnapsToDevicePixels = True,
            .RenderTransform = New TranslateTransform(0, 0),
            .RenderTransformOrigin = New Point(0.5, 0.5)}
        If OnClick IsNot Nothing Then Tile.Cursor = Cursors.Hand

        Dim Im As New Image With {
            .Source = New MyBitmap(IconUrl),
            .Width = 30, .Height = 30, .Stretch = Stretch.Uniform,
            .HorizontalAlignment = HorizontalAlignment.Center,
            .VerticalAlignment = VerticalAlignment.Center,
            .RenderTransformOrigin = New Point(0.5, 0.5),
            .RenderTransform = New ScaleTransform(1, 1)}
        RenderOptions.SetBitmapScalingMode(Im, BitmapScalingMode.NearestNeighbor)

        If Badge = "" Then
            Tile.Child = Im
        Else
            ' 右下角小角标：延 / II，用来区分图标几乎一样的选择性变体
            Dim Host As New Grid
            Host.Children.Add(Im)
            Dim Tag As New Border With {
                .Background = New SolidColorBrush(Color.FromArgb(38, 91, 123, 213)),
                .CornerRadius = New CornerRadius(3),
                .Padding = New Thickness(3, 0, 3, 1),
                .Margin = New Thickness(0, 0, 3, 3),
                .HorizontalAlignment = HorizontalAlignment.Right,
                .VerticalAlignment = VerticalAlignment.Bottom,
                .IsHitTestVisible = False}
            Tag.Child = New TextBlock With {
                .Text = Badge, .FontSize = 8.5, .FontWeight = FontWeights.SemiBold,
                .Foreground = New SolidColorBrush(HexColor("#3E5390"))}
            Host.Children.Add(Tag)
            Tile.Child = Host
        End If

        ' 悬浮名称卡
        Dim Tip As New StackPanel
        Tip.Children.Add(New TextBlock With {
            .Text = Title, .FontSize = 12.5, .FontWeight = FontWeights.SemiBold,
            .Foreground = TryCast(FindResource("BrushText1"), Brush), .TextWrapping = TextWrapping.Wrap})
        If Detail <> "" Then
            Tip.Children.Add(New TextBlock With {
                .Text = Detail, .FontSize = 10.5, .Margin = New Thickness(0, 3, 0, 0),
                .TextWrapping = TextWrapping.Wrap, .LineHeight = 16,
                .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        End If
        Dim TipObj As New ToolTip With {
            .Style = TryCast(FindResource("BrewTileTip"), Style),
            .Content = Tip, .Placement = Primitives.PlacementMode.Top}
        Tile.ToolTip = TipObj
        ToolTipService.SetInitialShowDelay(Tile, 220)
        ToolTipService.SetBetweenShowDelay(Tile, 60)
        ToolTipService.SetShowDuration(Tile, 12000)

        Dim Gone As String = "BrewTile " & GetUuid()
        AddHandler Tile.MouseEnter, Sub()
                                        AniStart({AaTranslateY(Tile, -3, 150, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                                                  AaScaleTransform(Im, 0.08, 170, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                                                  AaColor(Tile, Border.BorderBrushProperty, "BrushBorderHover", 150),
                                                  AaColor(Tile, Border.BackgroundProperty, "BrushSurface", 150)}, Gone)
                                    End Sub
        AddHandler Tile.MouseLeave, Sub()
                                        AniStart({AaTranslateY(Tile, 3, 190, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                                                  AaScaleTransform(Im, -0.08, 170, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                                                  AaColor(Tile, Border.BorderBrushProperty, "BrushBorder", 190),
                                                  AaColor(Tile, Border.BackgroundProperty, "BrushSurface2", 190)}, Gone)
                                    End Sub
        If OnClick IsNot Nothing Then
            AddHandler Tile.MouseLeftButtonUp, Sub() OnClick()
        End If
        Return Tile
    End Function

    Private Function MakeCard() As Border
        Dim B As New Border With {.Margin = New Thickness(0, 0, 0, 12), .ClipToBounds = True}
        B.Style = TryCast(FindResource("Card"), Style)
        B.Padding = New Thickness(16, 14, 16, 14)
        Return B
    End Function

    Private Function MakeSectionTitle(Text As String, SubText As String) As FrameworkElement
        Dim Sp As New StackPanel With {.Margin = New Thickness(0, 0, 0, 11)}
        Sp.Children.Add(New TextBlock With {
            .Text = Text, .FontSize = 13, .FontWeight = FontWeights.SemiBold,
            .Foreground = TryCast(FindResource("BrushText1"), Brush)})
        If SubText <> "" Then
            Sp.Children.Add(New TextBlock With {
                .Text = SubText, .FontSize = 10.5, .Margin = New Thickness(0, 3, 0, 0),
                .TextWrapping = TextWrapping.Wrap, .LineHeight = 16,
                .Foreground = TryCast(FindResource("BrushText3"), Brush)})
        End If
        Return Sp
    End Function

    Private Function MakeChip(Text As String, Accent As Color) As Border
        Dim B As New Border With {
            .CornerRadius = New CornerRadius(5), .Padding = New Thickness(8, 2, 8, 2),
            .Margin = New Thickness(0, 0, 6, 0),
            .Background = New SolidColorBrush(Color.FromArgb(30, Accent.R, Accent.G, Accent.B))}
        B.Child = New TextBlock With {
            .Text = Text, .FontSize = 10.5,
            .Foreground = New SolidColorBrush(Color.FromRgb(
                CByte(Accent.R * 0.72), CByte(Accent.G * 0.72), CByte(Accent.B * 0.72)))}
        Return B
    End Function

    ''' <summary>大图标槽位：浅色底 + 细边，图标按像素风格放大。Spec 可传「potion:x」这类键，也可传完整图片路径。</summary>
    Private Function MakeSlot(Spec As String, Size As Double, Optional Accent As Color? = Nothing) As Border
        Dim B As New Border With {
            .Width = Size, .Height = Size, .CornerRadius = New CornerRadius(Size * 0.22),
            .Background = TryCast(FindResource("BrushSurface2"), Brush),
            .BorderBrush = TryCast(FindResource("BrushBorder"), Brush),
            .BorderThickness = New Thickness(1)}
        If Accent.HasValue Then
            Dim A = Accent.Value
            B.Background = New SolidColorBrush(Color.FromArgb(26, A.R, A.G, A.B))
            B.BorderBrush = New SolidColorBrush(Color.FromArgb(70, A.R, A.G, A.B))
        End If
        Dim Url As String = If(Spec.StartsWithF("pack:") OrElse Spec.Contains("/"), Spec, IconUrl(Spec))
        Dim Im As New Image With {
            .Source = New MyBitmap(Url),
            .Width = Size - 12, .Height = Size - 12, .Stretch = Stretch.Uniform}
        RenderOptions.SetBitmapScalingMode(Im, BitmapScalingMode.NearestNeighbor)
        B.Child = Im
        Return B
    End Function

    Private Function MakeMiniSlot(Spec As String) As Border
        If Spec = "" Then Return New Border With {.Width = 0, .Height = 0}
        Dim B As New Border With {
            .Width = 30, .Height = 30, .CornerRadius = New CornerRadius(6),
            .Background = TryCast(FindResource("BrushSurface"), Brush),
            .BorderBrush = TryCast(FindResource("BrushBorderStrong"), Brush),
            .BorderThickness = New Thickness(1)}
        Dim Im As New Image With {
            .Source = New MyBitmap(IconUrl(Spec)), .Width = 22, .Height = 22, .Stretch = Stretch.Uniform}
        RenderOptions.SetBitmapScalingMode(Im, BitmapScalingMode.NearestNeighbor)
        B.Child = Im
        Return B
    End Function

    Private Function KindName(Kind As String) As String
        Select Case Kind
            Case "potion" : Return "可饮用"
            Case "splash" : Return "喷溅型"
            Case "lingering" : Return "滞留型"
            Case "arrow" : Return "药箭"
            Case Else : Return "合成物"
        End Select
    End Function

#End Region

End Class
