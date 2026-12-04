Imports System.Windows.Media

''' <summary>
''' 工具箱 · 矿石分布：按维度展示各矿石的生成范围 / 峰值 / 生成规则，
''' 提供 Y 层检查器（滑块 / 精确输入）与逐矿石的相对分布色带图。
''' 数据为 Java 1.18+ 生成规则的简化模型（三角 / 均匀分布叠加）。
''' </summary>
Public Class PageOreGuide

    Public Class OrePlacement
        Public Label As String
        Public Count As String
        Public MinY As Integer
        Public MaxY As Integer
    End Class

    Public Class OreTri
        Public C As Integer
        Public W As Integer
        Public K As Double
    End Class

    Public Class OreZone
        Public MinY As Integer
        Public MaxY As Integer
        Public K As Double
    End Class

    Public Class OreInfo
        Public Name As String
        Public Accent As Color
        Public ImageUrl As String
        Public ImageUrlFallback As String
        Public BestY As Integer
        Public BestText As String
        Public BestLabel As String
        Public RangeText As String
        Public PeakText As String
        Public MaxVein As String
        Public AirDiscard As String
        Public Note As String
        Public Desc As String
        Public Placements As New List(Of OrePlacement)
        Public Tris As New List(Of OreTri)
        Public Zones As New List(Of OreZone)
    End Class

    Public Class OreDimension
        Public Name As String
        Public MinY As Integer
        Public MaxY As Integer
        Public LayersPerBin As Integer
        Public Ores As New List(Of OreInfo)
    End Class

    Private Dims As List(Of OreDimension)
    Private CurDim As OreDimension
    Private CurOre As OreInfo
    Private CurY As Integer = -58
    Private _SyncingSlider As Boolean = False
    Private _Loaded As Boolean = False

    '图表行缓存：矿石 → 色带格 / 徽标 / 峰值权重
    Private ChartBins As New Dictionary(Of String, List(Of Border))
    Private ChartBadges As New Dictionary(Of String, TextBlock)
    Private ChartMaxWeight As New Dictionary(Of String, Double)
    Private ChartPrevIdx As New Dictionary(Of String, Integer)

    '维度滑块 / 左右翻页
    Private _DimIndex As Integer = 0
    Private _LastDimRadio As RadioButton = Nothing

    Private Sub PageOreGuide_Loaded() Handles Me.Loaded
        If Not _Loaded Then
            _Loaded = True
            LoadData()
        End If
        '拖动的后续动作挂在页面级别：起拖后鼠标被页面捕获，移动与抬起都走这里
        If Not _DragHooked Then
            _DragHooked = True
            AddHandler PreviewMouseMove, AddressOf ChartDragMove
            AddHandler PreviewMouseLeftButtonUp, AddressOf ChartDragEnd
        End If
        '维度滑块不再挂 PanDimRail.SizeChanged：那个回调会调 MoveDimSlider(False)，
        '而 False 分支第一件事就是 AniStop("OreGuide DimSlider")——
        '滑块宽度动画每帧都在改 Width，一旦触发尺寸回调，正在滑的动画当场被掐断并跳位，
        '看起来就是"点了没反应"。首次就位改用延迟回调（等 Arrange 完成），
        '窗口尺寸变化时也只校正不掐动画。
        If _LastDimRadio Is Nothing Then
            _LastDimRadio = If(RadioNether IsNot Nothing AndAlso RadioNether.IsChecked = True, RadioNether, RadioOverworld)
        End If
        '翻页方向依赖"上一次在哪个维度"，重进页面时先对齐，否则第一次切换会翻错方向
        _DimIndex = If(RadioNether IsNot Nothing AndAlso RadioNether.IsChecked = True, 1, 0)
        '上一次可能是滑到一半就离开页面的：把两套翻页的位移与残留快照一起清掉，别带着偏移回来
        ResetAllSlides()
        '首次进入：只同步建内容，绝不在这里播翻页动画。
        '原因：Loaded 在「加入可视树」时同步触发，而框架的 TriggerEnterAnimation 要等到
        'PageOnEnter（约 30ms 后）才跑。这段空档里若已经开始翻页（会把 PanSlideBody 摆到屏幕外、
        '并把快照挂到 ZIndex=10 的叠层上），内容会先以正常状态画上两帧，随后框架把整页压成透明
        '再逐个淡入——观感就是"某个模块先出现、然后瞬间消失"。
        If CurDim Is Nothing Then
            '第一次：直接同步建好，不经过 SlidePage
            BuildDimensionContent(If(RadioOverworld.IsChecked = True, RadioOverworld, RadioNether))
        Else
            '重复进入：内容已存在，只对齐维度状态（此时同样不播动画）
            SyncDimensionNoAnimate(If(RadioOverworld.IsChecked = True, RadioOverworld, RadioNether))
        End If
        '滑块就位：尺寸要等 Arrange 才有，这里延迟一拍直接摆好（不播动画）
        If Not _DimSliderInitQueued Then
            _DimSliderInitQueued = True
            AniStart(AaCode(Sub() MoveDimSlider(False), 40, True), "OreGuide DimSlider Init")
        End If
        '框架入场动画结束前，任何"翻页"都不许播（见 SwitchDimension 里的 _PageSettled 判断）。
        '这里按框架动画的实际时长排一个解锁点：整页淡入 180ms + 逐控件延迟，留足余量。
        _PageSettled = False
        AniStop("OreGuide Settle")
        AniStart(AaCode(
            Sub()
                _PageSettled = True
                '解锁时把滑块与文字色对齐到当前选中项（入场期间它们可能是直接落位的）
                MoveDimSlider(False)
                Dim Btn As RadioButton = If(RadioNether IsNot Nothing AndAlso RadioNether.IsChecked = True, RadioNether, RadioOverworld)
                _LastDimRadio = Btn
            End Sub, 520, True), "OreGuide Settle")
        '本页自己的入场：卡片是 Border，框架的逐个入场覆盖不到（见 PlayEnterAnimation 注释）。
        '起始状态必须在这里同步压成透明，等 60ms 后再起动画——否则那 60ms 内卡片已经按
        '不透明状态上屏，随后被压回 0，就是"先出现、再瞬间消失"。
        For Each Elem As FrameworkElement In {PanDimTabs, PanOreChips, PanTargetCard, PanInspectorCard, PanChartCard}
            If Elem Is Nothing Then Continue For
            Elem.Opacity = 0
            Dim T = TryCast(Elem.RenderTransform, TranslateTransform)
            If T Is Nothing Then
                Elem.RenderTransform = New TranslateTransform(0, 14)
            Else
                T.Y = 14
            End If
        Next
        AniStart(AaCode(Sub() PlayEnterAnimation(), 30, True), "OreGuide Enter Trigger")
    End Sub

    ''' <summary>框架入场动画是否已结束。为 False 时禁止播翻页动画。</summary>
    Private _PageSettled As Boolean = False

    ''' <summary>
    ''' 首次进入时同步构建某一维度的全部内容（矿石选择、两张卡、分布图、滑杆）。
    ''' <para/>与 SlidePage 的 Rebuild 回调内容一致，但不碰任何透明度/位移，也不建快照。
    ''' </summary>
    Private Sub BuildDimensionContent(Radio As RadioButton)
        Dim Target = If(Radio Is RadioOverworld, Dims(0), Dims(1))
        _DimIndex = If(Radio Is RadioOverworld, 0, 1)
        _LastDimRadio = Radio
        CurDim = Target
        CurOre = Target.Ores(0)
        CurY = Math.Max(CurDim.MinY, Math.Min(CurDim.MaxY, CurOre.BestY))
        HookYSlide(False)
        YSlideTarget = CurY
        YSlideCurrent = CurY
        RebuildOreChips()
        UpdateTarget()
        RebuildChart()
        _SyncingSlider = True
        SliderY.MaxValue = CurDim.MaxY - CurDim.MinY
        SliderY.Value = CurY - CurDim.MinY
        _SyncingSlider = False
        LabSliderMin.Text = CurDim.MinY
        LabSliderMax.Text = CurDim.MaxY
        TextYInput.Text = CurY
        UpdateInspector()
    End Sub

    ''' <summary>重复进入页面时对齐维度状态：内容已经建好，只校正选中项与滑块，不播翻页。</summary>
    Private Sub SyncDimensionNoAnimate(Radio As RadioButton)
        Dim Target = If(Radio Is RadioOverworld, Dims(0), Dims(1))
        _DimIndex = If(Radio Is RadioOverworld, 0, 1)
        If CurDim Is Target Then
            _LastDimRadio = Radio
            Return
        End If
        BuildDimensionContent(Radio)
    End Sub

    Private _DimSliderInitQueued As Boolean = False

    ' ==================== 数据 ====================

    Private Sub LoadData()
        Dims = New List(Of OreDimension)

        Dim OW As New OreDimension With {.Name = "主世界", .MinY = -64, .MaxY = 319, .LayersPerBin = 4}
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-diamond-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-diamond-ore.png",
            .Name = "钻石", .Accent = Color.FromRgb(72, 199, 190),
            .BestY = -58, .BestText = "Y -58", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y -64~16", .PeakText = "Y -64",
            .MaxVein = "12 方块（大型稀有矿脉）", .AirDiscard = "50% / 70% / 100%",
            .Note = "深板岩鱼骨矿道效率最高",
            .Desc = "四组生成规则叠加，生成位置权重向世界底部持续升高。Y -64 是规则峰值；实际开采通常上移到 Y -58，减少底部基岩干扰。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "小型矿脉", .Count = "7 次/区块", .MinY = -64, .MaxY = 16},
                New OrePlacement With {.Label = "完全埋藏矿脉", .Count = "4 次/区块", .MinY = -64, .MaxY = 16},
                New OrePlacement With {.Label = "大型稀有矿脉", .Count = "平均 1/9 次/区块", .MinY = -64, .MaxY = 16},
                New OrePlacement With {.Label = "中型矿脉", .Count = "2 次/区块", .MinY = -64, .MaxY = 16}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = -64, .W = 80, .K = 1}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-iron-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-iron-ore.png",
            .Name = "铁矿", .Accent = Color.FromRgb(186, 173, 152),
            .BestY = 16, .BestText = "Y 16 / 232", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y -64~256", .PeakText = "Y 16 · 232",
            .MaxVein = "9 方块", .AirDiscard = "—",
            .Note = "Y 232 峰值仅在高山的三角分布中生效",
            .Desc = "三组生成规则叠加：Y 16 与 Y 232（高山）各有一个三角峰值，低海拔另有均匀分布。选矿目标建议 Y 16；高山地形可挖 Y 232。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 16", .Count = "1 次/区块", .MinY = -24, .MaxY = 256},
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 232（高山）", .Count = "1 次/区块", .MinY = 80, .MaxY = 256},
                New OrePlacement With {.Label = "均匀分布", .Count = "3 次/区块", .MinY = -64, .MaxY = 72}},
            .Tris = New List(Of OreTri) From {
                New OreTri With {.C = 16, .W = 96, .K = 1},
                New OreTri With {.C = 232, .W = 96, .K = 1}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = -64, .MaxY = 72, .K = 0.45}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-copper-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-copper-ore.png",
            .Name = "铜矿", .Accent = Color.FromRgb(224, 118, 60),
            .BestY = 48, .BestText = "Y 48", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y -16~112", .PeakText = "Y 48",
            .MaxVein = "20 方块（溶洞大型矿脉）", .AirDiscard = "—",
            .Note = "溶洞生物群系内会出现大型铜矿脉",
            .Desc = "生成于 Y -16~112，峰值在 Y 48 附近；溶洞生物群系中额外生成大型铜矿脉，矿脉规模显著更大。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 48", .Count = "16 次/区块", .MinY = -16, .MaxY = 112},
                New OrePlacement With {.Label = "溶洞大型矿脉", .Count = "16 次/区块", .MinY = 0, .MaxY = 112}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = 48, .W = 64, .K = 1}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = 0, .MaxY = 112, .K = 0.4}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-gold-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-gold-ore.png",
            .Name = "金矿", .Accent = Color.FromRgb(232, 195, 60),
            .BestY = -16, .BestText = "Y -16", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y -64~32", .PeakText = "Y -16",
            .MaxVein = "9 方块", .AirDiscard = "—",
            .Note = "恶地生物群系在 Y 32~256 额外大量生成",
            .Desc = "主世界生成于 Y -64~32，峰值在 Y -16；恶地生物群系额外在 Y 32~256 高频生成金矿。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y -16", .Count = "4 次/区块", .MinY = -64, .MaxY = 32},
                New OrePlacement With {.Label = "恶地额外矿脉", .Count = "20 次/区块", .MinY = 32, .MaxY = 256}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = -16, .W = 48, .K = 1}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = 32, .MaxY = 256, .K = 0.55}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-redstone-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-redstone-ore.png",
            .Name = "红石", .Accent = Color.FromRgb(224, 75, 75),
            .BestY = -58, .BestText = "Y -58", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y -64~15", .PeakText = "Y -64",
            .MaxVein = "8 方块", .AirDiscard = "—",
            .Note = "与钻石同层位，挖钻时顺路收集",
            .Desc = "生成于 Y -64~15，权重随深度增加，Y -64 附近为峰值。与钻石层位高度重合，可同层开采。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y -64", .Count = "4 次/区块", .MinY = -64, .MaxY = 15},
                New OrePlacement With {.Label = "均匀分布", .Count = "4 次/区块", .MinY = -64, .MaxY = 15}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = -64, .W = 44, .K = 1}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = -64, .MaxY = 15, .K = 0.4}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-lapis-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-lapis-ore.png",
            .Name = "青金石", .Accent = Color.FromRgb(96, 122, 216),
            .BestY = 0, .BestText = "Y 0", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y -64~64", .PeakText = "Y 0",
            .MaxVein = "7 方块", .AirDiscard = "—",
            .Note = "",
            .Desc = "生成于 Y -64~64，以 Y 0 为峰值的三角分布为主，另有埋藏形态的三角分布叠加。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 0", .Count = "2 次/区块", .MinY = -64, .MaxY = 64},
                New OrePlacement With {.Label = "埋藏三角分布 · 峰值 Y 0", .Count = "4 次/区块", .MinY = -64, .MaxY = 64}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = 0, .W = 56, .K = 1}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-coal-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-coal-ore.png",
            .Name = "煤炭", .Accent = Color.FromRgb(122, 122, 126),
            .BestY = 96, .BestText = "Y 96 / 136", .BestLabel = "所有主世界生物群系",
            .RangeText = "Y 0~320", .PeakText = "Y 96 · 136",
            .MaxVein = "16 方块", .AirDiscard = "—",
            .Note = "露天山体表面也常直接暴露",
            .Desc = "生成于 Y 0~320，在 Y 96 附近与 Y 136（高山）有两个三角峰值，是分布最广的矿石。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 96", .Count = "20 次/区块", .MinY = 0, .MaxY = 192},
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 136", .Count = "20 次/区块", .MinY = 80, .MaxY = 320}},
            .Tris = New List(Of OreTri) From {
                New OreTri With {.C = 96, .W = 96, .K = 1},
                New OreTri With {.C = 136, .W = 92, .K = 0.9}}})
        OW.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-deepslate-emerald-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-emerald-ore.png",
            .Name = "绿宝石", .Accent = Color.FromRgb(61, 200, 90),
            .BestY = 232, .BestText = "Y 232", .BestLabel = "仅山地类生物群系",
            .RangeText = "Y -16~320", .PeakText = "Y 232",
            .MaxVein = "3 方块", .AirDiscard = "—",
            .Note = "仅生成于山地类生物群系，露天矿表常见",
            .Desc = "只生成于山地类生物群系，权重随高度上升，Y 232 附近为峰值；高山露天表面常直接可见。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "三角分布 · 峰值 Y 232（仅山地）", .Count = "6 次/区块", .MinY = -16, .MaxY = 320}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = 232, .W = 130, .K = 1}}})

        Dim NE As New OreDimension With {.Name = "下界", .MinY = 0, .MaxY = 127, .LayersPerBin = 2}
        NE.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-nether-quartz-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-nether-quartz-ore.png",
            .Name = "下界石英", .Accent = Color.FromRgb(226, 220, 210),
            .BestY = 63, .BestText = "Y 10~117", .BestLabel = "下界所有生物群系",
            .RangeText = "Y 10~117", .PeakText = "均匀分布",
            .MaxVein = "—", .AirDiscard = "—",
            .Note = "暴露于下界岩浆海沿岸的露天矿最易采集",
            .Desc = "下界最常见矿石，Y 10~117 均匀分布，任意高度开采效率接近。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "均匀分布", .Count = "16 次/区块", .MinY = 10, .MaxY = 117}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = 63, .W = 60, .K = 0.35}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = 10, .MaxY = 117, .K = 0.9}}})
        NE.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-nether-gold-ore.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-nether-gold-ore.png",
            .Name = "下界金矿", .Accent = Color.FromRgb(232, 195, 60),
            .BestY = 15, .BestText = "Y 15", .BestLabel = "下界所有生物群系",
            .RangeText = "Y 10~117", .PeakText = "Y 15",
            .MaxVein = "9 方块", .AirDiscard = "—",
            .Note = "玄武岩三角洲附近分布更密集",
            .Desc = "生成于 Y 10~117，越低越常见，Y 15 附近为峰值。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "低地偏好分布", .Count = "10 次/区块", .MinY = 10, .MaxY = 117}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = 15, .W = 60, .K = 1}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = 10, .MaxY = 117, .K = 0.2}}})
        NE.Ores.Add(New OreInfo With {
            .ImageUrl = "pack://application:,,,/images/Ores/ore-ancient-debris.png", .ImageUrlFallback = "pack://application:,,,/images/Ores/ore-ancient-debris.png",
            .Name = "远古残骸", .Accent = Color.FromRgb(150, 108, 82),
            .BestY = 15, .BestText = "Y 15", .BestLabel = "下界所有生物群系",
            .RangeText = "Y 8~119", .PeakText = "Y 8~22",
            .MaxVein = "1~2 方块", .AirDiscard = "—",
            .Note = "床爆 / 鱼骨挖掘法效率最高",
            .Desc = "下界最稀有矿石：主矿脉 1~2 方块集中于 Y 8~22（峰值 Y 15），另有极低概率散布于 Y 8~119。",
            .Placements = New List(Of OrePlacement) From {
                New OrePlacement With {.Label = "主矿脉 · 1~2 方块", .Count = "约 1 次/区块", .MinY = 8, .MaxY = 22},
                New OrePlacement With {.Label = "低概率散布", .Count = "约 0.4 次/区块", .MinY = 8, .MaxY = 119}},
            .Tris = New List(Of OreTri) From {New OreTri With {.C = 15, .W = 8, .K = 1}},
            .Zones = New List(Of OreZone) From {New OreZone With {.MinY = 8, .MaxY = 119, .K = 0.06}}})

        Dims.Add(OW)
        Dims.Add(NE)
    End Sub

    ' ==================== 交互入口 ====================

    Private Sub DimChanged(sender As Object, e As RoutedEventArgs) Handles RadioOverworld.Checked, RadioNether.Checked
        If Dims Is Nothing OrElse PanOreChips Is Nothing Then Return
        If sender Is RadioOverworld Then
            SwitchDimension(RadioOverworld)
        Else
            SwitchDimension(RadioNether)
        End If
    End Sub

    ''' <summary>
    ''' 本页自己的入场动画：卡片、矿石选择、分布图都是 Border，框架的
    ''' MyPageRight.GetAllAnimControls 遇到 Border 不递归、只认 MyCard/TextBlock，
    ''' 所以框架的逐个入场动画只能盖到标题那几个 TextBlock——卡片会直接出现。
    ''' 因此这里补一套按容器粒度的入场，和框架那套并行（容器之间不重叠，不会抢属性）。
    ''' </summary>
    Private Sub PlayEnterAnimation()
        Try
            AniStop("OreGuide Enter")
            Dim Items As FrameworkElement() = {PanDimTabs, PanOreChips, PanTargetCard, PanInspectorCard, PanChartCard}
            Dim Anims As New List(Of AniData)
            Dim i As Integer = 0
            For Each Elem As FrameworkElement In Items
                If Elem Is Nothing Then Continue For
                Elem.Opacity = 0
                Dim T = TryCast(Elem.RenderTransform, TranslateTransform)
                If T Is Nothing Then
                    T = New TranslateTransform(0, 14)
                    Elem.RenderTransform = T
                Else
                    T.Y = 14
                End If
                Anims.Add(AaOpacity(Elem, 1, 220, 60 + i * 55, New AniEaseOutFluent(AniEasePower.Weak)))
                Anims.Add(AaTranslateY(Elem, -14, 280, 60 + i * 55, New AniEaseOutFluent(AniEasePower.Weak)))
                i += 1
            Next
            If Anims.Count > 0 Then AniStart(Anims.ToArray(), "OreGuide Enter")
        Catch ex As Exception
            Logger.Warn(ex, "矿石分布入场动画失败")
            For Each Elem As FrameworkElement In {PanDimTabs, PanOreChips, PanTargetCard, PanInspectorCard, PanChartCard}
                If Elem Is Nothing Then Continue For
                Elem.Opacity = 1
                Dim T = TryCast(Elem.RenderTransform, TranslateTransform)
                If T IsNot Nothing Then T.Y = 0
            Next
        End Try
    End Sub

    ''' <summary>
    ''' 入场动画交给 MyPageRight.TriggerEnterAnimation 统一处理（整页淡入 + 逐控件跟进）。
    ''' <para/>这里不再自建一套：页面级 Opacity 动画与框架的整页淡入会抢同一个属性，
    ''' 框架刚开始把内容从透明淡入，页面这边又把它压回 0，观感就是"先出现、再瞬间消失"。
    ''' </summary>

    Private Sub SwitchDimension(Radio As RadioButton)
        If _SyncingSlider Then Return
        Dim Target = If(Radio Is RadioOverworld, Dims(0), Dims(1))
        '框架的入场动画（TriggerEnterAnimation）期间不播翻页：
        '它会先把整页压成透明再逐个淡入，这时若同时把内容摆到屏幕外、挂上快照叠层，
        '两套动画抢同一个 Opacity/位移，画面会先出现一帧再消失。
        If Not _PageSettled Then
            BuildDimensionContent(Radio)
            Return
        End If
        '内容已经是这个维度、且分布图也建好了：只把滑块与文字色对齐，不重复翻页
        If CurDim Is Target AndAlso PanChartRows.Children.Count > 0 Then
            MoveDimSlider(True)
            AnimateDimTextColors(Radio)
            Return
        End If
        '方向：往"下一个维度"切时整块向左翻，切回去向右翻
        Dim NewIdx As Integer = If(Radio Is RadioOverworld, 0, 1)
        Dim Dir As Integer = If(NewIdx >= _DimIndex, 1, -1)
        If NewIdx = _DimIndex Then Dir = 1
        _DimIndex = NewIdx
        '滑块与文字色先起步，和内容翻页同帧开始：放在 SlidePage 之后的话，
        'SlidePage 里的快照抓取会先占掉一帧，滑块看起来是"等一下才动"。
        MoveDimSlider(True)
        AnimateDimTextColors(Radio)
        Try
            '矿石选择、两张卡、分布图是一整块内容，切换维度时一起翻页
            SlidePage(Dir, PanSnapLayer, {PanSlideBody}, {PanSlideBody},
                Sub()
                    CurDim = Target
                    CurOre = Target.Ores(0)
                    CurY = Math.Max(CurDim.MinY, Math.Min(CurDim.MaxY, CurOre.BestY))
                    'Y 层插值的目标值也要一起对齐：只改 CurY 不改目标的话，
                    '切完维度再拖滑块，画面会先从上一个维度的旧 Y 滑过来，看着像抽了一下。
                    HookYSlide(False)
                    YSlideTarget = CurY
                    YSlideCurrent = CurY
                    RebuildOreChips()
                    UpdateTarget()
                    RebuildChart()
                    _SyncingSlider = True
                    SliderY.MaxValue = CurDim.MaxY - CurDim.MinY
                    SliderY.Value = CurY - CurDim.MinY
                    _SyncingSlider = False
                    LabSliderMin.Text = CurDim.MinY
                    LabSliderMax.Text = CurDim.MaxY
                    TextYInput.Text = CurY
                    UpdateInspector()
                End Sub, "OreGuide Dim Slide")
        Catch ex As Exception
            Logger.Warn(ex, "切换维度失败")
            FinishSlide("OreGuide Dim Slide")
            ResetSlideState({PanSlideBody}, PanSnapLayer)
        End Try
    End Sub

    ''' <summary>
    ''' 维度分段的滑块：选中的那一块底会左右滑过去（宽高随笔）。
    ''' <para/>滑块放在 Canvas 里，宽度动画不会撑动外层布局，因此不会被 SizeChanged 掐断。
    ''' </summary>
    Private Sub MoveDimSlider(Animate As Boolean)
        If PanDimSlider Is Nothing OrElse PanDimRail Is Nothing Then Return
        Dim Btn As RadioButton = Nothing
        If RadioNether IsNot Nothing AndAlso RadioNether.IsChecked = True Then Btn = RadioNether Else Btn = RadioOverworld
        If Btn Is Nothing OrElse Btn.ActualWidth < 1 Then Return
        Dim TargetX As Double
        Try
            '按钮到 Canvas 的坐标（Canvas 与 Rail 左上角重合，直接量到 Rail 即可）
            TargetX = Btn.TransformToAncestor(PanDimRail).Transform(New Point(0, 0)).X
        Catch
            Return
        End Try
        Dim T = TryCast(PanDimSlider.RenderTransform, TranslateTransform)
        If T Is Nothing Then
            T = New TranslateTransform(0, 0)
            PanDimSlider.RenderTransform = T
        End If
        If Not Animate OrElse AniControlEnabled <> 0 Then
            AniStop("OreGuide DimSlider")
            T.X = TargetX
            PanDimSlider.Width = Btn.ActualWidth
            Return
        End If
        '位移与宽度同时起步、同时结束，用同一条缓动曲线：
        '宽度先到或后到都会让滑块在目标位置"抖"一下。
        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
        Logger.Info($"[矿石分布] 滑块动画：目标X={TargetX:0.0} 当前X={T.X:0.0} 目标宽={Btn.ActualWidth:0.0} 当前宽={PanDimSlider.Width:0.0} 高={PanDimSlider.ActualHeight:0.0}")
        AniStart({AaTranslateX(PanDimSlider, TargetX - T.X, 240, 0, Ease),
                  AaWidth(PanDimSlider, Btn.ActualWidth - PanDimSlider.Width, 240, 0, Ease)}, "OreGuide DimSlider")
    End Sub

    ''' <summary>
    ''' 维度文字色跟滑块一起过渡：新选中的淡到强调色，旧的退回次要色。
    ''' <para/>样式触发器在勾选那一刻已经把颜色改成了最终值，所以先把两个按钮压回上一帧的颜色，
    ''' 再朝目标色补动画，结束后把本地值清掉交回样式——不这么做的话，
    ''' 动画是在"已经是最终色"的基础上跑，看起来就是文字先跳变再回弹。
    ''' </summary>
    Private Sub AnimateDimTextColors(NewBtn As RadioButton)
        Dim OldBtn As RadioButton = _LastDimRadio
        _LastDimRadio = NewBtn
        Try
            AniStop("OreGuide DimText")
            If NewBtn Is Nothing OrElse NewBtn Is OldBtn Then Return
            If AniControlEnabled <> 0 OrElse Not IsLoaded Then Return
            '终点色必须与 XAML 里 IsChecked 触发器的 Foreground 完全一致，
            '否则动画跑完 ClearValue 交回样式时会跳一下。XAML 用的是 ColorBrush3。
            Dim SelCol As New MyColor(TryCast(FindResource("ColorBrush3"), Brush))
            Dim DimCol As New MyColor(TryCast(FindResource("BrushText2"), Brush))
            Dim Anims As New List(Of AniData)
            '新选中的：从次要色出发，朝强调色过渡
            NewBtn.Foreground = New SolidColorBrush(DimCol)
            Anims.Add(AaColor(NewBtn, Control.ForegroundProperty, SelCol - DimCol, 240))
            '旧选中的：从强调色出发，退回次要色
            If OldBtn IsNot Nothing Then
                OldBtn.Foreground = New SolidColorBrush(SelCol)
                Anims.Add(AaColor(OldBtn, Control.ForegroundProperty, DimCol - SelCol, 240))
            End If
            '动画跑完把本地值清掉，交回样式触发器（否则下次切换的起点会是上一次的残留色）
            Anims.Add(AaCode(
                Sub()
                    NewBtn.ClearValue(Control.ForegroundProperty)
                    If OldBtn IsNot Nothing Then OldBtn.ClearValue(Control.ForegroundProperty)
                End Sub, 0, True))
            AniStart(Anims.ToArray(), "OreGuide DimText")
        Catch ex As Exception
            Logger.Warn(ex, "维度文字色动画失败")
        End Try
    End Sub

    Private Sub SliderY_Change(sender As Object, user As Boolean) Handles SliderY.Change
        If _SyncingSlider OrElse CurDim Is Nothing Then Return
        SetY(SliderY.Value + CurDim.MinY)
    End Sub

    Private Sub TextYInput_KeyDown(sender As Object, e As KeyEventArgs) Handles TextYInput.KeyDown
        If e.Key <> Key.Enter Then Return
        e.Handled = True
        Dim Y As Integer
        If Integer.TryParse(If(TextYInput.Text, "").Trim, Y) Then
            SetY(Y)
        Else
            Hint("请输入有效的整数 Y 层", HintType.Red)
        End If
    End Sub

    Private Sub BtnBackToBest_Click(sender As Object, e As RoutedEventArgs) Handles BtnBackToBest.Click
        If CurOre IsNot Nothing Then SetY(CurOre.BestY)
    End Sub

    Private Sub BtnCopy_Click(sender As Object, e As RoutedEventArgs) Handles BtnCopy.Click
        Try
            If CurOre Is Nothing Then Return
            Dim Pct = RelativeAt(CurOre, CurY)
            Dim PctText = If(Pct < 0.03, "无分布", CInt(Pct * 100) & "%")
            Dim Sb As New Text.StringBuilder()
            Sb.Append($"【{CurOre.Name}】实用开采层 {CurOre.BestText}（生成范围 {CurOre.RangeText}，规则峰值 {CurOre.PeakText}）。")
            Sb.Append($"当前 Y {CurY}，相对自身峰值 {PctText}。生成规则：")
            Dim First = True
            For Each P In CurOre.Placements
                If CurY >= P.MinY AndAlso CurY <= P.MaxY Then
                    Sb.Append(If(First, "", "；")).Append($"{P.Label} {P.Count}")
                    First = False
                End If
            Next
            Sb.Append("。")
            If CurOre.Note <> "" Then Sb.Append(CurOre.Note & "。")
            ClipboardSet(Sb.ToString())
        Catch ex As Exception
            Logger.Warn(ex, "复制矿石结论失败")
        End Try
    End Sub

    ' ==================== Y 层平滑滑动 ====================
    Private YSlideTarget As Double
    Private YSlideCurrent As Double
    Private YSlideHooked As Boolean = False

    Private Sub HookYSlide(Active As Boolean)
        If Active AndAlso Not YSlideHooked Then
            YSlideHooked = True
            AddHandler CompositionTarget.Rendering, AddressOf YSlideFrame
        ElseIf Not Active AndAlso YSlideHooked Then
            YSlideHooked = False
            RemoveHandler CompositionTarget.Rendering, AddressOf YSlideFrame
        End If
    End Sub

    ''' <summary>逐帧插值：当前 Y 以 30% 步长逼近目标（色带指示器随之逐格滑动）。</summary>
    Private Sub YSlideFrame(sender As Object, e As EventArgs)
        Try
            YSlideCurrent += (YSlideTarget - YSlideCurrent) * 0.3
            If Math.Abs(YSlideTarget - YSlideCurrent) < 0.51 Then YSlideCurrent = YSlideTarget
            Dim NewY = CInt(Math.Round(YSlideCurrent))
            If NewY <> CurY Then
                CurY = NewY
                ApplyY()
            End If
            If Math.Abs(YSlideTarget - YSlideCurrent) < 0.51 Then HookYSlide(False)
        Catch
        End Try
    End Sub

    ''' <summary>轻量刷新：检查器数值与色带指示（每帧调用；规则列表由签名防抖）。</summary>
    Private Sub ApplyY()
        Try
            LabInspectorY.Text = CurY
            Dim Pct = RelativeAt(CurOre, CurY)
            LabInspectorPercent.Text = If(Pct < 0.005, "此层无生成", $"相对自身峰值 {CInt(Pct * 100)}%")
            DeltaChartHighlight()
            '滑杆只在值真的变了才赋值：MySlider 的 Value 变更会触发一次自身重绘，
            '逐帧无脑赋值在 150% 缩放下会白白多出几十次重绘。
            Dim SliderTarget As Double = CurY - CurDim.MinY
            If Math.Abs(SliderY.Value - SliderTarget) > 0.01 Then
                _SyncingSlider = True
                SliderY.Value = SliderTarget
                _SyncingSlider = False
            End If
            If TextYInput.Text <> CurY Then TextYInput.Text = CurY
            RebuildInspectorRules()
        Catch
        End Try
    End Sub

    ' ==================== 色带 / 坐标轴：点击定位 + 按住拖动 ====================
    Private _ChartDragging As Boolean = False
    Private _DragHooked As Boolean = False

    ''' <summary>按下：按鼠标横向位置定位 Y，并开始拖动（后续移动由页面级事件接管）。</summary>
    Private Sub ChartDragStart(sender As Object, e As MouseButtonEventArgs)
        If CurDim Is Nothing OrElse PanChartAxisArea Is Nothing Then Return
        Try
            Dim X As Double = e.GetPosition(PanChartAxisArea).X
            '只认绘图区：点在左侧矿石名或右侧百分比上不算拖图
            If X < 0 OrElse X > PanChartAxisArea.ActualWidth Then Return
            _ChartDragging = True
            '捕获鼠标：拖到绘图区外面也能继续跟手；万一捕获失败，区内的移动事件仍然够用
            Try : Me.CaptureMouse() : Catch : End Try
            ChartDragToY(X)
            e.Handled = True
        Catch ex As Exception
            Logger.Warn(ex, "矿石分布：开始拖动失败")
        End Try
    End Sub

    ''' <summary>把绘图区内的横坐标换算成 Y 层：连续跟手，不是只在格子之间跳。</summary>
    Private Sub ChartDragToY(X As Double)
        If CurDim Is Nothing OrElse PanChartAxisArea Is Nothing Then Return
        Dim W As Double = PanChartAxisArea.ActualWidth
        If W <= 1 Then Return
        Dim Frac As Double = X / W
        If Frac < 0 Then Frac = 0
        If Frac > 1 Then Frac = 1
        Dim Span As Integer = CurDim.MaxY + 1 - CurDim.MinY
        Dim Target As Integer = CurDim.MinY + CInt(Math.Floor(Frac * Span))
        If Target > CurDim.MaxY Then Target = CurDim.MaxY
        '拖动是 1:1 跟手：直接落位，不走逐帧插值。
        '走插值的话，鼠标每移动一个像素就改写一次目标值，而插值每帧只走 30%，
        '指针早就停了指示器还在追——观感就是拖起来"黏"、松手后还在滑。
        _ChartDraggingY = True
        Try
            If Target <> CurY Then SetY(Target)
        Finally
            _ChartDraggingY = False
        End Try
    End Sub

    Private _ChartDraggingY As Boolean = False

    Private Sub ChartDragMove(sender As Object, e As MouseEventArgs)
        If Not _ChartDragging Then Return
        Try
            '拖到绘图区外也跟手：换算时会自动夹到两端
            ChartDragToY(e.GetPosition(PanChartAxisArea).X)
            e.Handled = True
        Catch
        End Try
    End Sub

    Private Sub ChartDragEnd(sender As Object, e As MouseButtonEventArgs)
        If Not _ChartDragging Then Return
        _ChartDragging = False
        Try : Me.ReleaseMouseCapture() : Catch : End Try
        e.Handled = True
    End Sub

    Private Sub SetY(Y As Integer)
        If CurDim Is Nothing Then Return
        Dim Target = Math.Max(CurDim.MinY, Math.Min(CurDim.MaxY, Y))
        If Target = CurY AndAlso Target = YSlideTarget Then
            TextYInput.Text = CurY
            Return
        End If
        YSlideTarget = Target
        '翻页进行中不做逐帧插值：插值每帧都要刷新规则行与徽标，正好压在滑动的那 300ms 上。
        '翻页时直接落位，等滑动结束再交还给检查器。
        '拖动色带同理：指针位置就是目标位置，中间再插一段插值只会让指示器追不上手。
        If _SlideBusy > 0 OrElse _ChartDraggingY Then
            HookYSlide(False)
            YSlideCurrent = Target
            CurY = Target
            ApplyY()
            Return
        End If
        If Not YSlideHooked Then
            YSlideCurrent = CurY
            HookYSlide(True)
        End If
        ApplyY()
    End Sub

    ''' <summary>高亮用的固定刷子：每格都 New 一个 SolidColorBrush 会在整条色带上堆出几百个画刷实例。</summary>
    Private Shared ReadOnly MarkBrush As New SolidColorBrush(Color.FromRgb(25, 25, 25))
    Private Shared ReadOnly MarkThickness As New Thickness(2)
    Private Shared ReadOnly MarkRadius As New CornerRadius(2)
    Private Shared ReadOnly ClearThickness As New Thickness(0)
    Private Shared ReadOnly ClearRadius As New CornerRadius(0)

    ''' <summary>
    ''' 设置某一格「当前 Y」高亮的外观。
    ''' <para/>必须成对复位：只给新格加圆角、不复位旧格的话，拖动扫过多少格，
    ''' 色带上就留多少个圆角，看起来就是整条色带一圈锯齿。
    ''' <para/>这里改 BorderThickness 会触发该格重新测量；只改一两格时无所谓，
    ''' 但全量遍历（每个矿石 96 格）时就是近千次布局。所以高亮统一走 MarkCell，
    ''' 全量路径改用 RebuildChart 后的一次性重建，不再逐格改厚度。
    ''' </summary>
    Private Sub MarkCell(Cell As Border, Active As Boolean)
        If Cell Is Nothing Then Return
        If Active Then
            Cell.BorderThickness = MarkThickness
            Cell.BorderBrush = MarkBrush
            Cell.CornerRadius = MarkRadius
        Else
            Cell.BorderThickness = ClearThickness
            Cell.BorderBrush = Nothing
            Cell.CornerRadius = ClearRadius
        End If
    End Sub

    ' <summary>增量刷新：仅切换新旧两个色带格的高亮与徽标（全量遍历在拖动滑杆时会卡顿）。</summary>
    Private Sub DeltaChartHighlight()
        For Each Ore In CurDim.Ores
            If Not ChartBins.ContainsKey(Ore.Name) Then Continue For
            Dim Borders = ChartBins(Ore.Name)
            Dim NewIdx = Math.Max(0, Math.Min(Borders.Count - 1, (CurY - CurDim.MinY) \ CurDim.LayersPerBin))
            Dim OldIdx As Integer
            If Not ChartPrevIdx.TryGetValue(Ore.Name, OldIdx) Then OldIdx = -1
            If OldIdx <> NewIdx Then
                If OldIdx >= 0 AndAlso OldIdx < Borders.Count Then MarkCell(Borders(OldIdx), False)
                MarkCell(Borders(NewIdx), True)
                ChartPrevIdx(Ore.Name) = NewIdx
            End If
            If ChartBadges.ContainsKey(Ore.Name) Then
                Dim Pct = RelativeAt(Ore, CurY)
                ChartBadges(Ore.Name).Text = If(Pct < 0.03, "无分布", CInt(Pct * 100) & "%")
            End If
        Next
        LabChartCurrent.Text = "当前 Y：" & CurY
    End Sub

    ' ==================== 分布图 ====================

    Private ChipList As New List(Of KeyValuePair(Of OreInfo, Border))

    Private Sub RebuildOreChips()
        PanOreChips.Children.Clear()
        ChipList.Clear()
        For Each Ore In CurDim.Ores
            Dim Chip As New Border With {
                .CornerRadius = New CornerRadius(8), .Padding = New Thickness(9, 7, 12, 7),
                .Margin = New Thickness(0, 0, 8, 8), .Cursor = Cursors.Hand,
                .Background = New SolidColorBrush(Colors.White), .BorderBrush = FindResource("BrushBorder"),
                .BorderThickness = New Thickness(1), .Child = BuildOreChipContent(Ore)}
            AddHandler Chip.MouseLeftButtonUp,
                Sub(sender, e) SelectOre(Ore)
            PanOreChips.Children.Add(Chip)
            ChipList.Add(New KeyValuePair(Of OreInfo, Border)(Ore, Chip))
        Next
        RestyleChips()
        '两套维度的矿石数量不同（9 个 / 3 个），窄窗口下主世界会折成两行、下界只占一行；
        '不预留高度的话，切维度时卡片会整体上下错开一行，翻页看起来就像"左边那张卡被压扁了"。
        ApplyChipsMinHeight()
    End Sub

    ''' <summary>把矿石选择行的高度按「两套维度里更高的那套」预留出来，换维度时行高保持不变。</summary>
    Private Sub ApplyChipsMinHeight()
        Try
            Dim Width As Double = PanOreChips.ActualWidth
            If Width < 40 Then Return
            '宽度没变就直接用上次的结果：切维度时 RebuildOreChips 会再调一次这里，
            '而这段要临时建两套共 12 个 chip 并各做一次完整 Measure，重复算没有意义。
            If Math.Abs(Width - _ChipsMinHeightForWidth) < 0.5 AndAlso _ChipsMinHeightCached > 0 Then
                If Math.Abs(PanOreChips.MinHeight - _ChipsMinHeightCached) > 0.5 Then PanOreChips.MinHeight = _ChipsMinHeightCached
                Return
            End If
            Dim Probe As New WrapPanel With {.Width = Width}
            Dim MaxHeight As Double = 0
            For Each DimInfo In Dims
                Probe.Children.Clear()
                For Each Ore In DimInfo.Ores
                    Probe.Children.Add(New Border With {
                        .CornerRadius = New CornerRadius(8), .Padding = New Thickness(9, 7, 12, 7),
                        .Margin = New Thickness(0, 0, 8, 8), .Child = BuildOreChipContent(Ore)})
                Next
                Probe.Measure(New Size(Width, Double.PositiveInfinity))
                MaxHeight = Math.Max(MaxHeight, Probe.DesiredSize.Height)
            Next
            '外面还留着 WrapPanel 自己的下边距（12），这里只补到面板内容高度
            If MaxHeight > 0 Then
                _ChipsMinHeightCached = MaxHeight
                _ChipsMinHeightForWidth = Width
                If Math.Abs(PanOreChips.MinHeight - MaxHeight) > 0.5 Then PanOreChips.MinHeight = MaxHeight
            End If
        Catch ex As Exception
            Logger.Warn(ex, "计算矿石选择行预留高度失败")
        End Try
    End Sub

    ''' <summary>预留高度缓存：宽度 → 算好的高度。</summary>
    Private _ChipsMinHeightCached As Double = 0
    Private _ChipsMinHeightForWidth As Double = 0

    ''' <summary>宽度变化会改变折行数，预留高度要跟着重算；只在宽度真的变了时重算，避免反复触发。</summary>
    Private _ChipsMeasureWidth As Double = 0
    Private Sub PanOreChips_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanOreChips.SizeChanged
        If Math.Abs(e.NewSize.Width - _ChipsMeasureWidth) < 1 Then Return
        _ChipsMeasureWidth = e.NewSize.Width
        ApplyChipsMinHeight()
    End Sub

    Private Function BuildOreChipContent(Ore As OreInfo) As UIElement
        Dim P As New StackPanel With {.Orientation = Orientation.Horizontal}
        P.Children.Add(BuildOreImageIcon(Ore, 26))
        Dim T As New StackPanel With {.Margin = New Thickness(9, 0, 0, 0), .VerticalAlignment = VerticalAlignment.Center}
        T.Children.Add(New TextBlock With {.Text = Ore.Name, .FontSize = 12.5, .FontWeight = FontWeights.SemiBold, .Foreground = FindResource("BrushText1")})
        T.Children.Add(New TextBlock With {.Text = Ore.BestText, .FontSize = 10, .Foreground = FindResource("BrushText3"), .Margin = New Thickness(0, 1, 0, 0)})
        P.Children.Add(T)
        Return P
    End Function

    Private Sub RestyleChips()
        For Each Pair In ChipList
            Dim Sel = Pair.Key Is CurOre
            Pair.Value.Background = If(Sel, TryFindResource("BrushAccentSoft"), TryFindResource("BrushSurface"))
            Pair.Value.BorderBrush = If(Sel, TryFindResource("ColorBrush3"), TryFindResource("BrushBorder"))
            Pair.Value.BorderThickness = New Thickness(If(Sel, 1.5, 1))
        Next
    End Sub

    ''' <summary>
    ''' 切换矿石：两张卡按「日历翻页」的方式左右滑动——旧内容按快照滑出，新内容从另一侧滑入。
    ''' <para/>方向按矿石在列表里的先后决定：点后面的矿石向左翻，点前面的向右翻。
    ''' </summary>
    Private Sub SelectOre(Ore As OreInfo)
        If CurOre Is Ore Then Return
        Dim OldIdx As Integer = CurDim.Ores.IndexOf(CurOre)
        Dim NewIdx As Integer = CurDim.Ores.IndexOf(Ore)
        Dim Dir As Integer = If(NewIdx >= OldIdx, 1, -1)
        Try
            SlidePage(Dir, PanCardSnapLayer, {PanTargetCard, PanInspectorCard}, {PanTargetCard, PanInspectorCard},
                Sub()
                    CurOre = Ore
                    '先落位再刷新：反过来的话，检查器会拿新矿石配旧 Y 算一帧百分比
                    SetY(Ore.BestY)
                    RestyleChips()
                    UpdateTarget()
                    UpdateInspector()
                    '这里绝不能再调 HighlightChart()：它会把每个矿石的每一格色带都复位一遍
                    '（主世界 9 个矿石 × 96 格 = 864 个 Border，每个都改 BorderThickness 会触发整条色带重新布局），
                    '而切换矿石只改了 Y，真正需要变的只有每行的 1 格。SetY → ApplyY 里已经走了增量刷新。
                End Sub, "OreGuide Card Slide")
        Catch ex As Exception
            Logger.Warn(ex, "切换矿石动画失败")
            FinishSlide("OreGuide Card Slide")
            ResetSlideState({PanTargetCard, PanInspectorCard}, PanCardSnapLayer)
            CurOre = Ore
            SetY(Ore.BestY)
            RestyleChips()
            UpdateTarget()
            UpdateInspector()
        End Try
    End Sub

    ' ==================== 左右翻页 ====================

    ''' <summary>
    ''' 一轮翻页的运行状态。快照、参与滑动的元素、兜底计时器都按组各存一份。
    ''' <para/>以前切维度和切矿石共用一个计时器和一份字段，切维度时会把切矿石那组的状态覆盖掉：
    ''' 切矿石的快照再也收不回来，卡片就永久停在偏移位置上。这是左右滑动"有 bug"的根源。
    ''' </summary>
    Private Class SlideRun
        Public Group As String
        Public Host As Panel
        Public Snaps As New List(Of FrameworkElement)
        Public Movers As FrameworkElement()
        ''' <summary>兜底收尾的截止时刻（毫秒时间戳）。</summary>
        Public Deadline As Long
    End Class

    ''' <summary>正在翻页的组（组名 → 状态）。切维度、切矿石各占一格，互不干扰。</summary>
    Private ReadOnly SlideRuns As New Dictionary(Of String, SlideRun)

    ''' <summary>翻页进行中的组数。大于 0 时暂停 Y 层逐帧插值，免得每帧重建规则列表把动画拖成卡顿。</summary>
    Private _SlideBusy As Integer = 0

    ''' <summary>翻页时长（毫秒，1 倍速下）。快照与卡片共用同一条曲线。</summary>
    Private Const SlideTime As Integer = 280

    ''' <summary>
    ''' 左右翻页：把当前内容冻结成一张快照滑出去，重建后的新内容从另一侧滑进来。
    ''' <para/>和日历换月是同一套做法——快照必须是真像素（RenderTargetBitmap），
    ''' VisualBrush 是"活的"，源控件一重建它也跟着变，滑出去的就不再是旧内容了。
    ''' </summary>
    ''' <param name="Dir">1：整块向左翻（新内容从右侧进）；-1：向右翻。</param>
    ''' <param name="SnapHost">放快照的 Canvas 叠层（不参与布局，放进去不会把卡片挤窄）。</param>
    ''' <param name="Sources">要冻结快照的元素，逐个按自己的实际位置与尺寸冻结。</param>
    ''' <param name="Movers">参与滑动的元素（新内容）。</param>
    ''' <param name="Rebuild">切到新内容的重建动作，在旧内容滑出前执行。</param>
    Private Sub SlidePage(Dir As Integer, SnapHost As Panel, Sources As FrameworkElement(),
                          Movers As FrameworkElement(), Rebuild As Action, Group As String)
        '动画被全局关闭 / 没有快照层：直接换内容，但上一轮的残留必须先收干净
        If AniControlEnabled <> 0 OrElse SnapHost Is Nothing OrElse Sources Is Nothing OrElse Movers Is Nothing Then
            FinishAllSlideRuns()
            Rebuild()
            ResetMovers(Movers)
            Return
        End If
        '连点 / 跨组打断：把还在跑的那一轮就地收尾（撤快照 + 位移归零），
        '否则拍出来的快照会带着上一轮的偏移，旧内容看着像被撕成两半。
        FinishAllSlideRuns()
        ResetMovers(Movers)

        '翻页距离取整个滑动窗口的宽度：两页正好首尾相接
        Dim Ref = TryCast(SnapHost.Parent, FrameworkElement)
        Dim W As Double = Math.Max(120, If(Ref IsNot Nothing AndAlso Ref.ActualWidth > 1, Ref.ActualWidth, 1200))
        '逐元素冻结：每个快照都放在自己元素的实际位置上，尺寸就是元素自己的尺寸，
        '不依赖"容器高度 / 对齐方式"，容器怎么变都不会错位或矮一截
        Dim Run As New SlideRun With {.Group = Group, .Host = SnapHost, .Movers = Movers}
        For Each S As FrameworkElement In Sources
            Dim Sn = FreezeSnapshot(S, SnapHost)
            If Sn IsNot Nothing Then Run.Snaps.Add(Sn)
        Next

        Dim EnterFrom As Double = Dir * W
        '先登记本轮、把新内容挪到屏幕外并压成透明，再重建：
        '1) 登记必须在 Rebuild 之前，Rebuild 里会调 SetY，要让它看到「正在翻页」而直接落位；
        '2) 挪到屏幕外与压透明也必须在 Rebuild 之前。只设位移不设透明时，重建那一刻
        '   新内容会以不透明状态在屏幕外完整绘制一遍（两张 432 高的卡各带一层位图缓存），
        '   这一帧就是卡顿的起点。
        SlideRuns(Group) = Run
        _SlideBusy += 1
        For Each M As FrameworkElement In Movers
            EnsureTranslate(M).X = EnterFrom
            M.Opacity = 0.85
        Next
        Try
            Rebuild()
        Catch
            FinishSlide(Group)
            Throw
        End Try

        Dim Anims As New List(Of AniData)
        Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
        For Each Sn As FrameworkElement In Run.Snaps
            Anims.Add(AaTranslateX(Sn, -EnterFrom, SlideTime, 0, Ease))
        Next
        For Each M As FrameworkElement In Movers
            Anims.Add(AaTranslateX(M, -EnterFrom, SlideTime, 0, Ease))
            '透明度在位移之前挂上，两者同帧起跑：起始值已在上面设过，这里只补动画。
            Anims.Add(AaOpacity(M, 0.15, SlideTime, 0, Ease))
        Next
        '收尾只能有一个 After 代码：动画引擎每轮只处理一个「之后」项，
        '写两个（撤快照 + 复位位移）时后一个会被丢掉，卡片就永远停在偏移位置。
        '延迟给 0：原来给 300 会让快照在新内容停稳后再多挂 300ms。
        Anims.Add(AaCode(Sub() FinishSlide(Group), 0, True))
        '兜底截止时刻按真实动画速度算：动画快进时 300ms 的定时器会把还没滑完的一轮掐掉
        Run.Deadline = GetTimeMs() + CLng((SlideTime + 220) / Math.Max(0.1, AniSpeed))
        AniStart(Anims.ToArray(), Group)
        '兜底：动画被打断时上面那段收尾不会执行，靠统一计时器强制收尾
        ArmSlideGuard()
    End Sub

    ''' <summary>
    ''' 收尾：撤掉快照、位移归零、把 Y 层逐帧刷新交还给检查器。
    ''' <para/>正常路径由动画的「之后」项触发，被打断时由兜底计时器触发，两条路都走这里。
    ''' </summary>
    Private Sub FinishSlide(Group As String)
        Dim Run As SlideRun = Nothing
        If Group Is Nothing OrElse Not SlideRuns.TryGetValue(Group, Run) OrElse Run Is Nothing Then Return
        SlideRuns.Remove(Group)
        Try
            For Each Sn As FrameworkElement In Run.Snaps
                RemoveSnapshot(Sn, Run.Host)
            Next
            Run.Snaps.Clear()
            ResetMovers(Run.Movers)
        Catch ex As Exception
            Logger.Warn(ex, "翻页收尾失败")
        Finally
            If _SlideBusy > 0 Then _SlideBusy -= 1
        End Try
    End Sub

    ''' <summary>
    ''' 翻页兜底：动画被 AniStop 掐断时收尾不会执行，超时后强制收掉。
    ''' <para/>只用一个页面级计时器：以前每组一个计时器，切维度那组会把切矿石那组的引用覆盖掉，
    ''' 于是切矿石的快照永远没人撤、卡片永远停在偏移位置——这就是"左右移动有 bug"的直接原因。
    ''' </summary>
    Private ReadOnly SlideGuard As New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(120)}

    Private Sub ArmSlideGuard()
        Try
            If Not _SlideGuardHooked Then
                _SlideGuardHooked = True
                AddHandler SlideGuard.Tick, AddressOf SlideGuardTick
            End If
            If Not SlideGuard.IsEnabled Then SlideGuard.Start()
        Catch ex As Exception
            Logger.Warn(ex, "翻页兜底计时器启动失败")
        End Try
    End Sub

    Private _SlideGuardHooked As Boolean = False

    ''' <summary>把所有已过截止时刻的翻页强制收尾；没有待收的就停表。</summary>
    Private Sub SlideGuardTick()
        Try
            If SlideRuns.Count = 0 Then
                SlideGuard.Stop()
                Return
            End If
            Dim Now As Long = GetTimeMs()
            Dim Expired As New List(Of String)
            For Each Pair In SlideRuns
                If Now >= Pair.Value.Deadline Then Expired.Add(Pair.Key)
            Next
            For Each GroupKey As String In Expired
                AniStop(GroupKey)
                FinishSlide(GroupKey)
            Next
            If SlideRuns.Count = 0 Then SlideGuard.Stop()
        Catch ex As Exception
            Logger.Warn(ex, "翻页兜底复位失败")
        End Try
    End Sub

    ''' <summary>把两套翻页的残留一次收干净（离开页面 / 重新进入时用）。</summary>
    Private Sub ResetAllSlides()
        Try
            FinishAllSlideRuns()
            _SlideBusy = 0
            ResetSlideState({PanTargetCard, PanInspectorCard}, PanCardSnapLayer)
            ResetSlideState({PanSlideBody}, PanSnapLayer)
        Catch ex As Exception
            Logger.Warn(ex, "复位全部翻页状态失败")
        End Try
    End Sub

    ''' <summary>把所有正在进行的翻页就地收尾，并停掉各自的动画组。</summary>
    Private Sub FinishAllSlideRuns()
        Try
            For Each GroupKey As String In SlideRuns.Keys.ToList()
                AniStop(GroupKey)
                FinishSlide(GroupKey)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "收尾翻页状态失败")
        End Try
    End Sub

    ''' <summary>离开页面时收干净：动画组、快照、位移、兜底计时器、Y 层插值全部复位。</summary>
    Private Sub PageOreGuide_Unloaded() Handles Me.Unloaded
        Try
            FinishAllSlideRuns()
            _SlideBusy = 0
            SlideGuard.Stop()
            HookYSlide(False)
            ResetSlideState({PanTargetCard, PanInspectorCard}, PanCardSnapLayer)
            ResetSlideState({PanSlideBody}, PanSnapLayer)
        Catch ex As Exception
            Logger.Warn(ex, "离开矿石分布页时复位失败")
        End Try
    End Sub

    ''' <summary>把位移与快照立刻复位（动画失败或异常时调用）。</summary>
    Private Sub ResetSlideState(Movers As FrameworkElement(), SnapHost As Panel)
        Try
            If SnapHost IsNot Nothing Then
                For Each Item In SnapHost.Children.OfType(Of FrameworkElement)().ToList()
                    If TypeOf Item Is Border AndAlso Panel.GetZIndex(Item) >= 500 Then SnapHost.Children.Remove(Item)
                Next
            End If
            ResetMovers(Movers)
        Catch ex As Exception
            Logger.Warn(ex, "复位翻页状态失败")
        End Try
    End Sub

    ''' <summary>把参与翻页的元素恢复到「原位、不透明」。</summary>
    Private Sub ResetMovers(Movers As FrameworkElement())
        If Movers Is Nothing Then Return
        For Each M As FrameworkElement In Movers
            ResetTranslate(M)
            M.Opacity = 1
        Next
    End Sub

    Private Function FreezeSnapshot(Source As FrameworkElement, Host As Panel) As FrameworkElement
        Try
            If Source Is Nothing OrElse Host Is Nothing Then Return Nothing
            Dim W As Double = Source.ActualWidth
            Dim H As Double = Source.ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
            '按元素实际 DPI 抓图：固定用 96 抓会在缩放 125% / 150% 的屏上把快照拍虚，
            '滑出去的旧内容和滑进来的新内容一眼就能看出清晰度不一样，翻页就像"跳了一下"。
            Dim Dpi As DpiScale
            Try
                Dpi = VisualTreeHelper.GetDpi(Source)
            Catch
                Dpi = New DpiScale(1, 1)
            End Try
            Dim ScaleX As Double = If(Dpi.DpiScaleX > 0.1, Dpi.DpiScaleX, 1)
            Dim ScaleY As Double = If(Dpi.DpiScaleY > 0.1, Dpi.DpiScaleY, 1)
            Dim Bmp As New RenderTargetBitmap(CInt(Math.Ceiling(W * ScaleX)), CInt(Math.Ceiling(H * ScaleY)),
                                              96 * ScaleX, 96 * ScaleY, PixelFormats.Pbgra32)
            '卡片上开着 BitmapCache：直接抓会把"缓存过的位图"抓进来，尺寸/清晰度都可能对不上。
            '这里临时关掉缓存再抓一次，抓完还原。
            Dim OldCache = Source.CacheMode
            Try
                Source.CacheMode = Nothing
                Source.InvalidateVisual()
                Source.UpdateLayout()
                Bmp.Render(Source)
            Finally
                Source.CacheMode = OldCache
            End Try
            Bmp.Freeze()
            'Stretch.Uniform：位图自带 DPI，铺满 W×H 时正好是 1:1，不会被拉伸；
            '尺寸与位置都取「这个元素自己」的，和容器高度、对齐方式无关
            Dim Snap As New Border With {
                .Width = W, .Height = H,
                .HorizontalAlignment = HorizontalAlignment.Left,
                .VerticalAlignment = VerticalAlignment.Top,
                .IsHitTestVisible = False,
                .RenderTransform = New TranslateTransform(0, 0),
                .Background = New ImageBrush(Bmp) With {
                    .Stretch = Stretch.UniformToFill,
                    .AlignmentX = AlignmentX.Left,
                    .AlignmentY = AlignmentY.Top}}
            If TypeOf Host Is Canvas Then
                Dim Ref = TryCast(Host.Parent, FrameworkElement)
                Dim Pos As New Point(0, 0)
                If Ref IsNot Nothing Then
                    Try
                        Pos = Source.TransformToAncestor(Ref).Transform(New Point(0, 0))
                    Catch
                        Pos = New Point(0, 0)
                    End Try
                End If
                Canvas.SetLeft(Snap, Pos.X)
                Canvas.SetTop(Snap, Pos.Y)
            End If
            Panel.SetZIndex(Snap, 500)
            Host.Children.Add(Snap)
            Return Snap
        Catch ex As Exception
            Logger.Warn(ex, "创建矿石分布快照失败")
            Return Nothing
        End Try
    End Function

    Private Sub RemoveSnapshot(Snap As FrameworkElement, Host As Panel)
        Try
            If Snap IsNot Nothing AndAlso Host IsNot Nothing Then Host.Children.Remove(Snap)
        Catch
        End Try
    End Sub

    Private Function EnsureTranslate(E As FrameworkElement) As TranslateTransform
        Dim T = TryCast(E.RenderTransform, TranslateTransform)
        If T Is Nothing Then
            T = New TranslateTransform(0, 0)
            E.RenderTransform = T
        End If
        Return T
    End Function

    Private Sub ResetTranslate(E As FrameworkElement)
        Dim T = TryCast(E.RenderTransform, TranslateTransform)
        If T IsNot Nothing Then T.X = 0
    End Sub

    ' ==================== 当前目标卡 ====================

    Private Sub UpdateTarget()
        If CurOre Is Nothing OrElse LabTargetOre Is Nothing Then Return
        PanTargetIcon.Child = BuildOreImageIcon(CurOre, 38)
        LabTargetKicker.Text = "当前目标 · " & CurOre.BestLabel
        LabTargetOre.Text = CurOre.Name
        LabTargetBestY.Text = "Y " & CurOre.BestY
        LabTargetDesc.Text = CurOre.Desc
        LabStatRange.Text = CurOre.RangeText
        LabStatPeak.Text = CurOre.PeakText
        LabStatVein.Text = CurOre.MaxVein
        LabStatAir.Text = CurOre.AirDiscard
        LabTargetNote.Text = CurOre.Note
    End Sub

    ' ==================== Y 层检查器 ====================

    Private Sub UpdateInspector()
        If CurOre Is Nothing OrElse CurDim Is Nothing OrElse LabInspectorY Is Nothing Then Return
        LabInspectorY.Text = CurY
        Dim Pct = RelativeAt(CurOre, CurY)
        LabInspectorPercent.Text = If(Pct < 0.005, "此层无生成", $"相对自身峰值 {CInt(Pct * 100)}%")
        RebuildInspectorRules()
    End Sub

    Private _RulesSig As String = ""

    ''' <summary>规则行缓存：切矿石时只改文字与配色，不再整套重建子控件。</summary>
    Private Class RuleRow
        Public Root As Border
        Public Check As TextBlock
        Public Lab As TextBlock
        Public Count As TextBlock
    End Class

    Private ReadOnly RuleRows As New List(Of RuleRow)

    Private Sub RebuildInspectorRules()
        '签名必须带上矿石名：只按「命中状态」算的话，切换到一个规则条数和命中情况都相同的矿石时
        '会误判成「没变」而不重建，列表里留着的还是上一个矿石的规则。
        Dim Sig = CurOre.Name & "#" & String.Join("|", CurOre.Placements.Select(Function(P) If(CurY >= P.MinY AndAlso CurY <= P.MaxY, "1", "0")))
        If Sig = _RulesSig AndAlso PanInspectorRules.Children.Count > 0 Then Return
        _RulesSig = Sig

        '规则条数最多 4 条，切矿石时条数会变。这里按需增删缓存里的行，
        '已有的行只改文字和颜色——每次 Clear + 新建会让整张检查器卡在翻页那一帧重新测量。
        While RuleRows.Count < CurOre.Placements.Count
            RuleRows.Add(CreateRuleRow())
        End While
        While RuleRows.Count > CurOre.Placements.Count
            Dim Last = RuleRows(RuleRows.Count - 1)
            RuleRows.RemoveAt(RuleRows.Count - 1)
            PanInspectorRules.Children.Remove(Last.Root)
        End While
        '行数不足时上面新建的行还没进可视树，这里统一补齐顺序
        For i As Integer = 0 To RuleRows.Count - 1
            If i >= PanInspectorRules.Children.Count Then
                PanInspectorRules.Children.Add(RuleRows(i).Root)
            ElseIf Not Object.ReferenceEquals(PanInspectorRules.Children(i), RuleRows(i).Root) Then
                PanInspectorRules.Children.Insert(i, RuleRows(i).Root)
            End If
        Next

        For i As Integer = 0 To CurOre.Placements.Count - 1
            Dim P = CurOre.Placements(i)
            Dim Active = CurY >= P.MinY AndAlso CurY <= P.MaxY
            Dim R = RuleRows(i)
            R.Check.Text = If(Active, "✓", "○")
            R.Check.SetResourceReference(TextBlock.ForegroundProperty, If(Active, "ColorBrush3", "BrushText3"))
            R.Lab.Text = P.Label
            R.Lab.Opacity = If(Active, 1.0, 0.45)
            R.Count.Text = P.Count
            R.Count.Opacity = If(Active, 1.0, 0.45)
        Next
    End Sub

    ''' <summary>创建一条空的规则行（只在条数增加时调用一次）。</summary>
    Private Function CreateRuleRow() As RuleRow
        Dim Row As New Border With {
            .Background = TryFindResource("BrushSurface2"), .CornerRadius = New CornerRadius(6),
            .Padding = New Thickness(10, 6, 10, 6), .Margin = New Thickness(0, 0, 0, 6)}
        Dim G As New Grid
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Dim Check As New TextBlock With {
            .FontSize = 12, .FontWeight = FontWeights.Bold, .VerticalAlignment = VerticalAlignment.Center}
        G.Children.Add(Check)
        Dim Lab As New TextBlock With {
            .FontSize = 12, .Foreground = FindResource("BrushText1"),
            .Margin = New Thickness(8, 0, 0, 0), .VerticalAlignment = VerticalAlignment.Center}
        Grid.SetColumn(Lab, 1)
        G.Children.Add(Lab)
        Dim Count As New TextBlock With {
            .FontSize = 10.5, .Foreground = FindResource("BrushText3"),
            .VerticalAlignment = VerticalAlignment.Center}
        Grid.SetColumn(Count, 2)
        G.Children.Add(Count)
        Row.Child = G
        Return New RuleRow With {.Root = Row, .Check = Check, .Lab = Lab, .Count = Count}
    End Function

    ' ==================== 分布图 ====================

    ''' <summary>上一次建图时每行的格数，用来判断能不能复用已有色带格。</summary>
    Private _ChartBinsPerRow As Integer = 0

    ''' <summary>
    ''' 复用已有的色带格：只重算每格的颜色与列数，不重建可视树。
    ''' <para/>主世界 96 列、下界 64 列，两者列数不同，所以这里按需增删格，
    ''' 而不是要求完全一致。整块重建一次要丢弃并新建近千个 Border，
    ''' 那一下正好卡在翻页动画的第一帧上，就是"切维度很卡"的主因。
    ''' </summary>
    Private Function TryReuseChart(BinCount As Integer) As Boolean
        Try
            If _ChartBinsPerRow <= 0 Then Return False
            If PanChartRows.Children.Count <> CurDim.Ores.Count Then Return False
            If ChartBins.Count <> CurDim.Ores.Count Then Return False
            For Each Ore In CurDim.Ores
                Dim Borders As List(Of Border) = Nothing
                If Not ChartBins.TryGetValue(Ore.Name, Borders) OrElse Borders Is Nothing Then Return False
                If Borders.Count = 0 Then Return False
            Next

            For Each Ore In CurDim.Ores
                Dim Borders = ChartBins(Ore.Name)
                '先把上一轮高亮的那一格复位：只动这 1 格，不动其余格。
                Dim OldIdx As Integer
                If ChartPrevIdx.TryGetValue(Ore.Name, OldIdx) AndAlso OldIdx >= 0 AndAlso OldIdx < Borders.Count Then
                    MarkCell(Borders(OldIdx), False)
                End If

                Dim MaxW = 0.00001
                Dim Weights(BinCount - 1) As Double
                For i As Integer = 0 To BinCount - 1
                    Dim W = OreWeightAt(Ore, CurDim.MinY + i * CurDim.LayersPerBin + CurDim.LayersPerBin \ 2)
                    Weights(i) = W
                    If W > MaxW Then MaxW = W
                Next
                ChartMaxWeight(Ore.Name) = MaxW

                '列数按需增减：主世界 96 ↔ 下界 64
                Dim Bars = TryGetRowBars(Ore)
                If Bars Is Nothing Then Return False
                If Bars.Columns <> BinCount Then
                    Bars.Columns = BinCount
                    While Borders.Count < BinCount
                        Dim Cell As New Border With {
                            .Margin = New Thickness(0, 2, 0, 2), .Cursor = Cursors.SizeWE, .SnapsToDevicePixels = True}
                        Grid.SetColumn(Cell, Borders.Count)
                        Bars.Children.Add(Cell)
                        Borders.Add(Cell)
                    End While
                    While Borders.Count > BinCount
                        Dim Last = Borders(Borders.Count - 1)
                        Borders.RemoveAt(Borders.Count - 1)
                        Bars.Children.Remove(Last)
                    End While
                End If

                For i As Integer = 0 To BinCount - 1
                    Dim Lvl = If(MaxW > 0.0001, Weights(i) / MaxW, 0)
                    Dim Alpha = If(Lvl >= 0.75, 235, If(Lvl >= 0.35, 150, If(Lvl >= 0.08, 75, 0)))
                    Dim Cell = Borders(i)
                    '只换刷子：背景是纯色，改 Background 不会触发重新测量
                    Cell.Background = If(Alpha > 0,
                        New SolidColorBrush(Color.FromArgb(CByte(Alpha), Ore.Accent.R, Ore.Accent.G, Ore.Accent.B)),
                        TryFindResource("BrushSurface2"))
                    Cell.Tag = CurDim.MinY + i * CurDim.LayersPerBin
                Next
            Next
            ChartPrevIdx.Clear()
            _ChartBinsPerRow = BinCount
            Return True
        Catch ex As Exception
            Logger.Warn(ex, "复用色带失败，改为整块重建")
            Return False
        End Try
    End Function

    ''' <summary>按矿石名找回它那一行的 UniformGrid（色带容器）。</summary>
    Private Function TryGetRowBars(Ore As OreInfo) As System.Windows.Controls.Primitives.UniformGrid
        Try
            For k As Integer = 0 To PanChartRows.Children.Count - 1
                Dim Row = TryCast(PanChartRows.Children(k), Grid)
                If Row Is Nothing OrElse Row.Children.Count < 2 Then Continue For
                '约定：第 0 列是矿石名，第 1 列是色带
                Dim Bars = TryCast(Row.Children(1), System.Windows.Controls.Primitives.UniformGrid)
                If Bars Is Nothing Then Continue For
                Dim Head = TryCast(Row.Children(0), StackPanel)
                If Head Is Nothing OrElse Head.Children.Count < 2 Then Continue For
                Dim Name = TryCast(Head.Children(1), TextBlock)
                If Name IsNot Nothing AndAlso Name.Text = Ore.Name Then Return Bars
            Next
        Catch ex As Exception
            Logger.Warn(ex, "查找色带行失败")
        End Try
        Return Nothing
    End Function

    Private Sub RebuildChart()
        If CurDim Is Nothing OrElse PanChartRows Is Nothing Then Return
        '切维度时按「同一个维度」重建：色带格数量与列数一致（主世界 96 列、下界 64 列），
        '行结构也一样，只是每格颜色要重算。整块重建 = 一次性丢弃并新建 864 个 Border，
        '这一下会卡住整整一帧，翻页动画第一帧就顿住。
        '这里改为复用已有的格子，只改背景刷，不碰可视树结构。
        Dim BinCount = (CurDim.MaxY - CurDim.MinY + 1) \ CurDim.LayersPerBin
        If TryReuseChart(BinCount) Then
            HighlightChart()
            LabChartTitle.Text = CurDim.Name & "矿石完整分布"
            LabChartNote.Text = $"每格代表{CurDim.Name} {CurDim.LayersPerBin} 层，颜色取该区间内的相对高度；在色带或上方坐标轴上点一下即可定位，按住左右拖动可以连续移动 Y 层。下界矿石色带同理（每格 2 层）。"
            Return
        End If

        PanChartAxis.Children.Clear()
        PanChartRows.Children.Clear()
        ChartBins.Clear()
        ChartBadges.Clear()
        ChartMaxWeight.Clear()
        ChartPrevIdx.Clear()
        _ChartBinsPerRow = 0

        '轴刻度线：每 4 格一个短竖线（视觉密度适中）
        For i As Integer = 0 To BinCount - 1
            If i Mod 4 = 0 Then
                PanChartAxis.Children.Add(New Border With {
                    .Width = 1, .Height = 5, .VerticalAlignment = VerticalAlignment.Bottom,
                    .HorizontalAlignment = HorizontalAlignment.Center, .Background = TryFindResource("BrushText3")})
            Else
                PanChartAxis.Children.Add(New Border With {.Height = 20})
            End If
        Next
        '轴刻度值：每 8 格一个标签，独占 8 格宽的标签槽（左对齐到刻度线，数字完整显示）
        PanAxisLabels.Children.Clear()
        Dim LabelCount = Math.Max(1, BinCount \ 8)
        PanAxisLabels.Columns = LabelCount
        For j As Integer = 0 To LabelCount - 1
            Dim Val = CurDim.MinY + j * 8 * CurDim.LayersPerBin
            Dim Cell As New Border With {.Height = 20}
            Cell.Child = New TextBlock With {
                .Text = Val, .FontSize = 10.5, .Foreground = FindResource("BrushText3"),
                .HorizontalAlignment = HorizontalAlignment.Left, .VerticalAlignment = VerticalAlignment.Top,
                .Margin = New Thickness(3, 0, 0, 0), .TextTrimming = TextTrimming.None}
            PanAxisLabels.Children.Add(Cell)
        Next

        For Each Ore In CurDim.Ores
            Dim MaxW = 0.00001
            Dim Weights(BinCount - 1) As Double
            For i As Integer = 0 To BinCount - 1
                Dim W = OreWeightAt(Ore, CurDim.MinY + i * CurDim.LayersPerBin + CurDim.LayersPerBin \ 2)
                Weights(i) = W
                If W > MaxW Then MaxW = W
            Next
            ChartMaxWeight(Ore.Name) = MaxW

            Dim Row As New Grid With {.Margin = New Thickness(0, 0, 0, 7)}
            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(172)})
            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(76)})

            Dim Head As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
            Head.Children.Add(BuildOreImageIcon(Ore, 26))
            Head.Children.Add(New TextBlock With {
                .Text = Ore.Name, .FontSize = 12.5, .FontWeight = FontWeights.SemiBold,
                .Foreground = FindResource("BrushText1"), .Margin = New Thickness(8, 0, 0, 0),
                .VerticalAlignment = VerticalAlignment.Center})
            Grid.SetColumn(Head, 0)
            Row.Children.Add(Head)

            'UseLayoutRounding：让每一格的左右边界落在整数像素上，相邻两格之间不会因为半像素而出现细缝
            Dim Bars As New System.Windows.Controls.Primitives.UniformGrid With {.Rows = 1, .Columns = BinCount, .UseLayoutRounding = True}
            Dim Borders As New List(Of Border)
            For i As Integer = 0 To BinCount - 1
                Dim Lvl = If(MaxW > 0.0001, Weights(i) / MaxW, 0)
                Dim Alpha = If(Lvl >= 0.75, 235, If(Lvl >= 0.35, 150, If(Lvl >= 0.08, 75, 0)))
                Dim Cell As New Border With {
                    .Margin = New Thickness(0, 2, 0, 2),
                    .Background = If(Alpha > 0, New SolidColorBrush(Color.FromArgb(CByte(Alpha), Ore.Accent.R, Ore.Accent.G, Ore.Accent.B)), TryFindResource("BrushSurface2")),
                    .Cursor = Cursors.SizeWE, .Tag = CurDim.MinY + i * CurDim.LayersPerBin, .SnapsToDevicePixels = True}
                '按下 / 拖动统一由 PanChartRows 上的 ChartDragStart 处理，这里不再单独挂点击
                Grid.SetColumn(Cell, i)
                Bars.Children.Add(Cell)
                Borders.Add(Cell)
            Next
            Grid.SetColumn(Bars, 1)
            Row.Children.Add(Bars)

            Dim Badge As New Border With {
                .Background = TryFindResource("BrushSurface2"), .CornerRadius = New CornerRadius(10),
                .Padding = New Thickness(8, 3, 8, 3),
                .HorizontalAlignment = HorizontalAlignment.Center, .VerticalAlignment = VerticalAlignment.Center}
            Dim BadgeText As New TextBlock With {
                .FontSize = 10.5, .FontWeight = FontWeights.SemiBold,
                .Foreground = FindResource("BrushText2"), .HorizontalAlignment = HorizontalAlignment.Center}
            Badge.Child = BadgeText
            Grid.SetColumn(Badge, 2)
            Row.Children.Add(Badge)

            PanChartRows.Children.Add(Row)
            ChartBins(Ore.Name) = Borders
            ChartBadges(Ore.Name) = BadgeText
        Next

        _ChartBinsPerRow = BinCount
        LabChartTitle.Text = CurDim.Name & "矿石完整分布"
        LabChartNote.Text = $"每格代表{CurDim.Name} {CurDim.LayersPerBin} 层，颜色取该区间内的相对高度；在色带或上方坐标轴上点一下即可定位，按住左右拖动可以连续移动 Y 层。下界矿石色带同理（每格 2 层）。"
        HighlightChart()
    End Sub

    ''' <summary>
    ''' 高亮包含当前 Y 的色带格，并刷新各行徽标百分比。
    ''' <para/>只在分布图刚建好、或维度切换这类「整条色带都变了」的时候调用。
    ''' 切换矿石只改了 Y，走 DeltaChartHighlight（每行只动 1 格），不要调这里。
    ''' <para/>不再对每一格都调 MarkCell(False)：改 BorderThickness 会让该格重新测量，
    ''' 主世界 9 个矿石 × 96 格 = 864 次布局，切维度那一帧直接顿住。
    ''' 这里只把「上一轮高亮的那一格」复位，其余格在重建/复用路径里本来就是干净状态。
    ''' </summary>
    Private Sub HighlightChart()
        If CurDim Is Nothing Then Return
        For Each Ore In CurDim.Ores
            If Not ChartBins.ContainsKey(Ore.Name) Then Continue For
            Dim Borders = ChartBins(Ore.Name)
            '只复位上一次高亮的那一格
            Dim OldIdx As Integer
            If ChartPrevIdx.TryGetValue(Ore.Name, OldIdx) AndAlso OldIdx >= 0 AndAlso OldIdx < Borders.Count Then
                MarkCell(Borders(OldIdx), False)
            End If
            Dim Idx = Math.Max(0, Math.Min(Borders.Count - 1, (CurY - CurDim.MinY) \ CurDim.LayersPerBin))
            ChartPrevIdx(Ore.Name) = Idx
            If Idx >= 0 AndAlso Idx < Borders.Count Then MarkCell(Borders(Idx), True)
            If ChartBadges.ContainsKey(Ore.Name) Then
                Dim Pct = RelativeAt(Ore, CurY)
                ChartBadges(Ore.Name).Text = If(Pct < 0.03, "无分布", CInt(Pct * 100) & "%")
            End If
        Next
        LabChartCurrent.Text = "当前 Y：" & CurY
    End Sub

    ' ==================== 分布模型 ====================

    ''' <summary>某矿石在 Y 层的相对权重（0~1，以该矿石峰值归一化）。</summary>
    Private Function OreWeightAt(Ore As OreInfo, Y As Integer) As Double
        Dim W As Double = 0
        For Each T In Ore.Tris
            If Math.Abs(Y - T.C) <= T.W Then W += T.K * (1 - Math.Abs(Y - T.C) / T.W)
        Next
        For Each Z In Ore.Zones
            If Y >= Z.MinY AndAlso Y <= Z.MaxY Then W += Z.K
        Next
        Return W
    End Function

    Private Function RelativeAt(Ore As OreInfo, Y As Integer) As Double
        If Not ChartMaxWeight.ContainsKey(Ore.Name) Then Return 0
        Dim Max = ChartMaxWeight(Ore.Name)
        If Max < 0.0001 Then Return 0
        Return Math.Min(1, OreWeightAt(Ore, Y) / Max)
    End Function

    ' ==================== 矿石图标 ====================

    ''' <summary>矿石强调色的渐变底（图片加载中/失败时的兜底）。</summary>
    Private Function OreAccentBrush(Accent As Color) As Brush
        Dim Dark = Color.FromRgb(CByte(Accent.R * 0.55), CByte(Accent.G * 0.55), CByte(Accent.B * 0.55))
        Dim Light = Color.FromRgb(
            CByte(Accent.R + (255 - Accent.R) * 0.35),
            CByte(Accent.G + (255 - Accent.G) * 0.35),
            CByte(Accent.B + (255 - Accent.B) * 0.35))
        Dim Brush As New LinearGradientBrush With {.StartPoint = New Point(0, 0), .EndPoint = New Point(0, 1)}
        Brush.GradientStops.Add(New GradientStop(Light, 0))
        Brush.GradientStops.Add(New GradientStop(Dark, 1))
        Return Brush
    End Function

    ''' <summary>矿石图标源的缓存：按 URL 缓存已冻结的 ImageSource。</summary>
    ''' <para/>切换矿石时 UpdateTarget 每次都会重建图标，直接 New MyBitmap 会重新走一遍
    ''' 资源解码与位图转换（内置资源虽有 Pic 缓存，但 ImageSource 那一层每次都是新的），
    ''' 在翻页那一帧上就是一次多余的光栅化。ImageSource 是不可变的，可以安全共享。</para>
    Private ReadOnly OreIconCache As New Dictionary(Of String, ImageSource)

    Private Function GetOreIconSource(Ore As OreInfo) As ImageSource
        Dim Key As String = If(Ore.ImageUrl, "")
        If Key = "" Then Return Nothing
        Dim Cached As ImageSource = Nothing
        If OreIconCache.TryGetValue(Key, Cached) AndAlso Cached IsNot Nothing Then Return Cached
        Try
            Dim Src As ImageSource = New MyBitmap(Key)
            If Src IsNot Nothing Then
                OreIconCache(Key) = Src
                Return Src
            End If
        Catch ex As Exception
            Logger.Warn(ex, $"矿石图标加载失败：{Key}")
        End Try
        Return Nothing
    End Function

    ''' <summary>矿石图标：mcshuo 图鉴贴图（MyImage 网络加载 + 本地缓存），渐变底兜底。</summary>
    Private Function BuildOreImageIcon(Ore As OreInfo, Size As Double) As Border
        Dim Icon As New Border With {
            .Width = Size, .Height = Size, .CornerRadius = New CornerRadius(Size * 0.22),
            .BorderBrush = New SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), .BorderThickness = New Thickness(1),
            .Background = OreAccentBrush(Ore.Accent), .ClipToBounds = True}
        Dim Img As New Image With {
            .Source = GetOreIconSource(Ore), .Stretch = Stretch.UniformToFill}
        Icon.Child = Img
        Return Icon
    End Function

End Class
