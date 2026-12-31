Imports System.ComponentModel
Imports System.Windows.Interop
Imports System.Runtime.InteropServices

Public Class FormMain

#Region "基础"

    '更新日志
    Private Sub ShowUpdateLog(LastVersion As Integer)
        '全新安装 / 还没走完新手引导：这次是「安装」而不是「更新」，一律不弹更新公告。
        '否则不但会冒出「缘启已更新至 …」这种把装新软件说成升级的提示，还会把首次引导顶掉。
        If IsFirstUseRun OrElse ModGuide.ShouldAutoStart() Then
            Try : ModTools.ConsumeUpdateNotes() : Catch : End Try '顺手清掉残留的说明，免得下次误弹
            Logger.Info("首次使用：跳过更新公告")
            Return
        End If
        '优先用这次更新时存下来的发布说明：更新完成后的第一次启动会读到它
        If ShowReleaseNotesLog() Then Return
        Dim FeatureCount As Integer = 0, BugCount As Integer = 0
        Dim FeatureList As New List(Of KeyValuePair(Of Integer, String))
        '统计更新日志条目
        If BuildType = BuildTypes.Release Then
            If LastVersion < 433 Then 'Release 2.16.3.3
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "联机页左上角改为横向「联机 / 文件传输」大标题，下方绿色指示条跟着点击滑动伸缩；切换卡片时整页横向推移不糊字，房间状态变化由新内容从下方推上来，高度平滑变化"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "彩色文字预览切换聊天 / MotD / 标题时改为左右翻页，翻页边界保持圆角不露直角；聊天、MotD、标题与输出格式按钮的选中底色会跟着点击左右滑动，输出格式内容也轻滑淡入"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "彩色文字预览的阴影开关改为渐隐渐显，深 / 浅底色切换改为交叉淡入；实时预览改用更细致的 Minecraft 风格像素字体，并重做 MotD 与标题预览画面：状态信息不再挤压截断，标题改为像素山丘场景并自动适配长标题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "内置浏览器页面主体一就绪就立即显示，不再等慢子资源全部加载完；遇到人机验证时页面保持可操作，可自己点击完成"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "正版账户的皮肤详情页打开时直接显示上次缓存的名字与披风，同时在后台获取最新档案，有变化再平滑替换，不再先显示「正在读取」或清空披风列表"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "游戏统计在「近 1 月」与「自定义」之间新增「全部」，显示从首次打开启动器至今的全部数据，游玩记录不再只保留最近 120 天"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "已经开启过隐藏入口后，再连续点击作者头像不再弹出密码输入框"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "加入房间时邀请码有误不再弹出消息，改为输入行抖动、描边变红并在输入框下方直接显示错误原因"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "下载 Mod 时前置检查更可靠：Fabric API 等常见前置也会检查，已装前置识别更准，按当前游戏版本与加载器挑前置，检查移入后台不卡界面"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "工具箱「模组翻译」页面改版：左侧模组列表与等待队列，支持搜索筛选、展开词条明细，「翻译全部」把剩余模组排入队列，逐项停止或移出队列、顶部「停止全部」一次停止所有任务；右侧「资源包管理」查看覆盖率并逐个开关控制哪些模组的译文保留在资源包内；底部实时日志默认收起，可展开、复制、清空；设置 - 工具仍可选微软或 AI 翻译并开关联网 CFPA 匹配；大型整合包下扫描和列表浏览也更流畅"))
            End If
            If LastVersion < 432 Then 'Release 2.16.3.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "彩色文字实时预览更接近游戏内效果：聊天与 MotD 使用场景化底色，标题铺上草方块纹理背景，并新增阴影开关与深/浅底色切换"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化彩色文字预览刷新与 §k 乱码动画：连续输入时只重建当前场景，主层与阴影层乱码保持同步且不破坏换行"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "切换聊天、MotD、标题场景时加入轻微上浮淡入过渡，预览框高度保持一致"))
            End If
            If LastVersion < 431 Then 'Release 2.16.3.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "种子地图入场动画全程保持最终精度，动画结束时画面不再突然跳清晰；「已载入存档种子」提示离开地图页即收起"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "版本图标换成更清晰简洁的素材，主页与各列表清楚不噪，滚动与悬停更流畅"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "当前实例卡片与「开始游戏」按钮悬停、按下、松手时过渡更连贯，按钮和文字同步移动缩放"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "主页可直接拖入整合包安装，不用先选版本，安装进度在任务管理页显示"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复左下角消息通知阴影左侧被截断，联机页标题与副标题依次浮入"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复左下角头像随当前版本账户变化、切换正版账户没有弹跳反馈的问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化皮肤与披风预览展开：头像随背景框放大并渐隐，独立按键图标居中、背景框和外框渐显"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "设置-通用「缓存」改为「占用」，按大小显示全部占用明细，支持单项清理与「清理推荐项」"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "下载页版本筛选改为点击展开，并新增「手动输入」自定义版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "内置网页加入「沉浸式翻译」，工具栏「译」键一键开关，设置-通用-启动器可开关浏览器翻译并打开翻译设置"))
            End If
            If LastVersion < 430 Then 'Release 2.16.3.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "种子地图拖动、缩放、切换维度都更跟手，下界与末地不再卡顿，末地缩到很小也流畅"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "未加载区域过渡更柔和，和已加载区域之间不再有硬边与色块"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "地图按从中心向四周的顺序加载，缩小放大后结构图标立刻刷新，屏幕两侧也能看到"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "网格与史莱姆区块改为渐显渐隐，清晰度按钮用三根横条逐档点亮"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "修复刚创建 Minecraft 档案后登录，进正版服务器提示「登录失败：无效会话」的问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "跳转坐标面板再点一次即收起并带收起动画，第一人称与 3D 预览只能选一个"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "左下角同一按键的状态提示只保留一条，折叠导航栏时不再来回抽搐"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "主页可直接拖入整合包安装，不用先选版本；添加离线账户时违规名字会在输入框下方直接提示"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "左下角头像固定显示全局账户，不随当前版本账户变化；切换正版账户时账户卡片恢复弹跳反馈"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "打开启动器时鼠标不再短暂卡顿，更换披风页缩略图居中、无披风虚线框更清楚且不再显示多余说明，当前实例卡片悬停过渡更柔和连贯，皮肤预览展开时头像随框放大并渐隐，下载页版本筛选点开即展开列表、右侧「手动输入」可自定义版本，设置-通用可查看整个启动器与游戏版本的占用分配，按大小排列、隐藏空项，不推荐清理的项目有红色清理按键并会二次确认，「清理推荐项」点一下直接显示清理中与完成、只清理不影响使用的内容，内置网页自带「沉浸式翻译」扩展并预置好默认设置，点工具栏「译」字即可翻译当前网页，再点一次关闭翻译；设置-通用-启动器可开关浏览器翻译并打开翻译设置，按钮随开关渐显渐隐"))
            End If
            If LastVersion < 429 Then 'Release 2.16.2.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "下载来源新增「模板 / 自定义」：模板里选国内或全球环境一步配好，自定义保留逐项设置，切回来会记住上次的组合"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "版本下载不再卡住或掉到十几 KB：修复了几处会让连接一直挂着的判断，慢连接现在会及时断开重连"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "加载器（Forge / Fabric / NeoForge）支持库明显变快：以前等于一直在从官方源慢慢下"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "下载快结束时不再卡在最后几个文件干耗：剩余文件不多时会多开几条连接，把空出来的带宽用上"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "下载不再因为小文件写盘出错而反复重来，文件大小与校验也能对上了"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "切到 Forge 时版本列表不再多等：直接读镜像的列表，和 Fabric、NeoForge 一样快"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "设置 → 系统 → 下载速度新增两项：慢速重连的速度与时长，可自行调整判定松紧"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "任务卡片的暂停键换成醒目的双竖条，暂停、重试、关闭排成一行，关闭键改红色避免误点"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "修复游玩日历里玩得多的日期选中框看不见"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复文件传输收完没有「完成」键、选中 NeoForge 时点 OptiFine 条目报错退出"))
            End If
            If LastVersion < 428 Then 'Release 2.16.1.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "联机页右下角新增悬浮球：点开是文件传输，可在同一局域网内直接互传文件与文件夹"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "切换器的两个名称改为固定位置，不再换字闪烁，左侧强调色竖条指示当前页面"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "新增皮肤管理入口设置：可选独立按键或点头像打开，按键可按账户类型分别显示"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "从头像打开皮肤管理时，浮层原地展开，头像随浮层淡入淡出"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "发送时生成四位数字码，对方输码即可接收，两台电脑不必装任何额外软件"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "主页支持拖入导入：把存档、资源包、光影包或模组拖进来，自动装到当前版本的对应位置"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "主页账户卡片新增皮肤与披风管理，能看角色、传皮肤、换披风，正版账户可改、其他账户只看"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "一次可以拖入多个；装着各种内容的文件夹会自动拆开，存档、资源包、光影各归各位"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "导入在后台进行，任务栏能看到正在处理哪一项，导入完可以一键撤回"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "角色模型可以拖着转，披风有厚度和角度，转到背面就能看见，不用进游戏确认"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "内置网页的四颗工具键整块都能点，不再只有图标描边能按"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "点了停止加载就真的停住，不会再自己转起来"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "上传皮肤时可以选粗手臂或细手臂，每个账户分别记住"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "删除存档不再卡住界面，大存档也照常响应"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "微软登录的客户端 ID 填错会当场提示具体问题，不用等到登录页报错"))
            End If
            If LastVersion < 427 Then 'Release 2.16.0.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "内置网页工具条重做：图标键 + 细滚动条，网页显示区域更大，刷新键在加载中自动变为停止"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复内置网页在界面缩放或页面动画时点击位置与显示位置错位的问题（输入框看着在左边、点了却没反应）"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "修复输入框只有压在文字那一行才能按住拖动框选的问题，整块输入区都能框选"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "修复双击选中后单击不落光标、在「全选」与「取消全选」之间来回跳的问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "开屏图标飞行途中切换页面时，图标会跟着主页一起收下去"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增工具箱「炼药查询」：支持药水、喷溅药水、滞留药水、药箭与合成物五类物品的配方查询，逐步列出投入物、酿造材料与产物"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "末地种子地图改为按地表高度区分岛屿与虚空，仅对实际存在地形的区域着色"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复种子地图视野缩小至约 60% 及以下时，切换维度出现停滞与画面空白的问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "优化末地种子地图的打开、拖动与缩放性能，与主世界保持一致"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "指令查询与炼药查询的搜索框支持拼音首字母检索"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "种子地图维度切换改为滑块式选中，滑块随选中项移动，文字颜色同步过渡"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "炼药查询切换物品时，卡片高度与酿造流程逐行平滑过渡，不再出现瞬时位移"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "重做矿石分布切换矿石的左右滑动：旧内容以位图快照完整滑出，卡片不再停留于偏移位置，连续切换不再叠加残影"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "炼药查询的进入动画改为左侧清单先行入场，右侧卡片依次跟进"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化矿石分布切换矿石与切换维度的滑动流畅度，翻页期间不再逐帧刷新检查器"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "调整工具箱左侧顺序，游戏统计移至下载之后"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复高缩放比例屏幕下矿石分布翻页时旧内容模糊的问题，快照改为按元素实际 DPI 抓取"))
            End If
            If LastVersion < 425 Then 'Release 2.15.5.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "重做账户池与账户切换：切换后列表立刻刷新，当前账户直接标「使用中」，不再出现选完账户列表不动、账户像是被吞掉的情况"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "优化：切换正版账户几乎瞬时完成——仍在有效期内的登录令牌会被直接复用，快过期时再在后台悄悄续期，不再每次都要干等好几秒"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：指令台 NBT 补全支持高版本 / 低版本切换（1.20.5+ 的 [] 组件写法与 {} 旧 NBT 写法），写完物品 ID 可以直接点「添加组件」继续填"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复：低版本种子地图缩小到一定程度后比例错乱（纵向被压缩成竖条纹），现在各级缩放的采样完全对齐"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：正版登录的拥有权校验与玩家档案获取改为并行，登录与切换都更快"))
            End If
            If LastVersion < 423 Then 'Release 2.15.4.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：下载页社区资源支持微软翻译，默认关闭；名称和详情可分别设置为全部翻译、只翻译鼠标悬浮项、翻译非鼠标悬浮项或不翻译"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "优化：翻译优先处理可见资源的标题，再处理详情；等待结果时在英文内容末尾显示旋转加载图标，并加入内存与本地缓存"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "优化：下载或导入整合包完成后自动切换到新版本；版本收藏改为局部更新，不再重载整个页面"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "新增：版本管理中的版本可直接打开所在文件夹"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：移除启动阶段无实际作用的注册表与旧数据迁移检查，以及重复文件扫描，减少无效文件操作"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：陶瓦联机取消联机或关闭启动器后仍残留后台进程"))
            End If
            If LastVersion < 421 Then 'Release 2.15.4.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "重构微软登录流程：设备代码申请、等待授权、取令牌、登记账户由同一处统一负责，登录弹窗只负责显示和按钮，界面出问题不会再让登录卡在半路"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复：微软登录网页显示已授权、启动器里却没有账户；现在只要拿到了授权结果，就一定会完成剩下的登录步骤并把账户加进账户池"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：微软登录直接在启动器内置网页里完成——网页顶部显示设备代码与「复制代码」，登录完成后变成「已完成登录 / 返回启动器」，不用再对着弹出的登录框来回切换"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：登录成功后账户自动入池并设为当前账户，只在「这次登录带来了新账户」时提示，日常开游戏不会再弹「已添加账户」"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：微软账户列表里只要有一个账号读取失败，就会把已保存的全部微软账号清空"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：登录弹窗会实时显示当前状态（等待授权 / 网络返回不完整 / 已拿到令牌），每一步都写进运行日志"))
            End If
            If LastVersion < 419 Then 'Release 2.15.4.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "优化：指令查询的数据改为随启动器一起发布的内置数据，没装游戏、没有版本文件也能直接查（物品、方块、实体、音效等一万多条）"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "修复：换主题后联机页「创建房间」的底色、游玩日历的色块、种子地图的开关与列表配色不跟着变，要再点一下才刷新"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复：全新安装第一次启动会弹出「缘启已更新至 …」公告，还会把新手引导顶掉"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：全新安装时主页账号位置显示成「离线账户」，看起来像已经自动建好了账号，现在显示「点击注册账号」并正常出现新手引导"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "删除：工具箱 · 更多里的「清理垃圾」入口（清理功能在「设置 · 通用 · 缓存」里）"))
            End If
            If LastVersion < 416 Then 'Release 2.15.3.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：设置 · 通用新增「缓存」卡片，按类别显示各类缓存占用了多少，可以单独清理，也可以一次全清"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：版本管理页右上角新增「批量归档」，自动挑出 60 天以上没玩过的版本，勾选后一次压完"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：清理日志与崩溃报告并入缓存卡片，归档入口挪到版本管理页，设置与体检的按钮排成一行"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：精简运行日志，正常使用不再刷大量无用记录，日志文件小了很多"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：联网数据缓存超过 50 MB 时自动清掉最久没用过的部分"))
            End If
            If LastVersion < 414 Then 'Release 2.15.3.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：检查到新版本改为弹窗提示，可直接下载并静默安装，装完自动重启"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "新增：更新完成后第一次启动会弹出本次的更新日志"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：检查更新会把相同版本判断成「比当前版本旧」，导致发现不了真正的新版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：启动时偶尔弹出「已更新至」提示，内容却是「没有更新日志」"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：已经用过启动器的用户，启动时仍会被自动带进首次使用教程"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：联机模块已经是最新版时仍提示可以更新"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：默认窗口尺寸改为 1250 × 793"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：未选择版本时的启动器图标改为圆角，账号下拉箭头改为从中心旋转"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：关于页许可声明里最后几项的文字与按钮重叠"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：报错时可能连界面一起卡死，错误弹窗改为后台弹出且同时只弹一个"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：体检里下载联机模块改走启动器下载器，进度显示在任务列表"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：窗口的缩放热区比可见边框偏外 8px，贴着边框拖不动"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：默认窗口尺寸对齐 1250 × 793"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：检查联机模块更新时按钮显示「检查中」，不再弹提示气泡"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：重新查看引导时，「返回主页」这一步只能退出、不能跳过"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：首次引导可以导入 PCL / HMCL / 官方启动器的游戏文件，可选导入哪些版本，复制后可把原文件夹移入回收站"))
                BugCount += 4
            End If
            If LastVersion < 411 Then 'Release 2.14.0.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：允许修改、添加、移除、更新已安装版本的 MC 版本以及各个组件，可从版本设置中进入"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：启动游戏时允许按 Esc 取消"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：允许复制主页的启动日志中的内容"))
                FeatureCount += 19
                BugCount += 26
            End If
            If LastVersion < 408 Then 'Release 2.13.1.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：版本设置中，添加打开截图文件夹的快捷方式"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：导出整合包时，可以勾选导出光影设置文件"))
                FeatureCount += 23
                BugCount += 28
            End If
            If LastVersion < 406 Then 'Release 2.13.0.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：重做 Java 管理与相关设置，允许调整 Java 优先级、指定 Java 版本范围等"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：导出整合包时允许自动导出版本文件夹中的 Java"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：重做弹出提示的样式以及动画，以更符合现代 UI 审美"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：可能无法安装 OptiFine 26.1.2"))
                FeatureCount += 35
                BugCount += 17
            End If
            If LastVersion < 404 Then 'Release 2.12.8.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：Windows 7 无法正常联网"))
                FeatureCount += 1
                BugCount += 2
            End If
            If LastVersion < 402 Then 'Release 2.12.8.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：升级框架到 .NET Framework 4.8"))
                FeatureCount += 35
                BugCount += 21
            End If
            If LastVersion < 398 Then 'Release 2.12.7.3
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：下载游戏、整合包的稳定性"))
                FeatureCount += 1
                BugCount += 5
            End If
            If LastVersion < 391 Then 'Release 2.12.6.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：会为部分 Forge / NeoForge 选择不支持的 Java"))
                BugCount += 4
            End If
            If LastVersion < 389 Then 'Release 2.12.6.1
                If LastVersion = 387 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：无法使用 Java 25+ 启动 Forge"))
                FeatureCount += 4
                BugCount += 3
            End If
            If LastVersion < 387 Then 'Release 2.12.6
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：降低 Minecraft 的内存占用"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：Minecraft 使用 Java 25+ 时的一个性能问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：无法下载 NeoForge 26.1"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：部分关键词搜不到资源，特别是中文 Mod 搜索经常没有结果"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：老版本 Windows 无法启动游戏"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：连接 Mojang 的服务可能失败，提示错误码 421"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：无法访问爱发电"))
                FeatureCount += 24
                BugCount += 19
            End If
            If LastVersion < 383 Then 'Release 2.12.3
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：部分关键词搜不到资源，特别是中文 Mod 搜索经常没有结果"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：下载可能完全卡住，或是下载进度反复回退"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "新增：内存管理设置，可以选择 G1GC、ZGC 或分代 ZGC"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：来自 Modrinth 的文件下载速度"))
                FeatureCount += 15
                BugCount += 16
            End If
            If LastVersion < 381 Then 'Release 2.12.2
                FeatureCount += 3
                BugCount += 13
            End If
            If LastVersion < 379 Then 'Release 2.12.1
                If LastVersion >= 376 Then
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "删除：暂时隐藏联机入口……不过只是暂时关闭，它还会回来的！"))
                End If
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "新增：适配新的 Minecraft 版本号系统与 Unobfuscated 版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：巨幅优化各个下载页面和 Mod 管理页面的性能"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：更换披风时会显示当前使用的披风"))
                FeatureCount += 33
                BugCount += 29
            End If
            If LastVersion < 376 Then 'Release 2.11.2
                'FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：联机功能！"))
                FeatureCount += 32
                BugCount += 21
            End If
        Else
            '5：          FEAT+
            '4：     IMP+ FEAT*
            '3：BUG+ IMP* FEAT-
            '2：BUG* IMP-
            '1：BUG-
            If LastVersion < 434 Then 'Snapshot 2.16.3.3
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "联机页改为横向「联机 / 文件传输」大标题与滑动伸缩的绿色指示条；卡片切换整页横向推移，房间状态变化由新内容从下方推上来并平滑变高"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "彩色文字预览切换类型左右翻页，边界保持圆角；场景与输出格式按钮的选中底色跟着点击滑动，格式内容轻滑淡入"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "阴影开关渐隐渐显、深浅底色交叉淡入；实时预览换成更细致的 Minecraft 风格像素字体，重做 MotD 与标题预览画面，标题自动适配长文本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "内置浏览器页面主体就绪就立即显示，遇到人机验证可自己点击完成，不再一直停在加载中"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "正版皮肤详情打开即显示上次缓存的名字与披风，后台取到最新档案有变化再平滑替换"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "游戏统计新增「全部」范围，显示首次打开启动器至今的数据并完整保留游玩记录"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "已开启隐藏入口后再次连点作者头像不再弹密码框"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "加入房间邀请码有误时改为抖动、描边变红并就地显示原因，不再弹消息"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "下载 Mod 前置检查更稳：常见前置与已装识别更准，按当前实例挑版本，检查放后台不卡界面"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "工具箱「模组翻译」页面改版：左侧模组列表与等待队列，支持搜索筛选与展开词条明细，「翻译全部」自动排队，可逐项停止或移出队列、顶部「停止全部」一次停止；右侧管理资源包内容，可逐个开关模组译文并实时更新覆盖率；底部实时日志默认收起可展开、复制与清空；大型整合包下扫描和列表操作更流畅"))
            End If
            If LastVersion < 433 Then 'Snapshot 2.16.3.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "彩色文字实时预览更贴近游戏内效果：聊天与 MotD 场景化底色、标题草方块纹理背景，新增阴影开关与深浅底色切换"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "预览连续输入只重建当前场景，§k 乱码与阴影同步且保留换行，场景切换带轻微上浮淡入"))
            End If
            If LastVersion < 432 Then 'Snapshot 2.16.3.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "种子地图入场全程保持最终精度，动画结束不再瞬间变清晰，存档种子提示离开地图页即收起"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "版本图标更清晰简洁，列表滚动悬停更流畅；当前实例卡片与开始游戏按钮悬停更连贯，按钮与文字同步"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "主页拖入整合包可直接安装；左下角头像固定全局账户，正版账户恢复弹跳反馈"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "通知阴影不再被截断，联机页标题与副标题依次浮入，皮肤披风预览头像随框放大渐隐"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "设置-通用「占用」显示全部明细并可单项清理或清理推荐项；下载页版本筛选支持点击展开与手动输入"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "内置网页加入「沉浸式翻译」，工具栏「译」键开关翻译，设置中可开关浏览器翻译并打开翻译设置"))
            End If
            If LastVersion < 431 Then 'Snapshot 2.16.3.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "种子地图更跟手，下界与末地不再卡顿，未加载区域过渡柔和，进入页面后画面不再在动画结束时突然变清晰，载入存档种子的提示离开地图页即收起"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "地图从中心向四周加载，结构图标缩小后也立刻刷新、两侧可见"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "网格与史莱姆区块渐显渐隐，清晰度改为横条点亮"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复刚建档案后登录进正版服务器提示无效会话"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "跳转面板再点即收起，第一人称与 3D 预览互斥，通知按按键合并"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "主页拖入整合包可直接安装，不必先选版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "左下角头像固定显示全局账户，不随版本账户变化；切换正版账户恢复弹跳反馈"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "离线账户名含中文时输入框下方直接提示，打开启动器鼠标不再卡"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "更换披风页缩略图居中，无披风虚线框更清楚且不再显示多余说明，当前实例卡片悬停过渡更柔和连贯，皮肤预览展开时头像随框放大并渐隐"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "下载页版本筛选点一下就能展开列表，右侧「手动输入」可自定义版本；设置-通用可查看整个启动器与游戏版本的占用分配，按大小排列、隐藏空项，不推荐清理的项目有红色清理按键并会二次确认，「清理推荐项」点一下直接显示清理中与完成、只清理不影响使用的内容；内置网页自带「沉浸式翻译」并可一键开关；设置-通用-启动器可开关浏览器翻译并打开翻译设置，按钮渐显渐隐"))
            End If
            If LastVersion < 430 Then 'Snapshot 2.16.2.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "下载来源可选模板或自定义，模板选国内或全球环境即可一步配好"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "版本下载不再卡住或掉到十几 KB，加载器支持库也明显变快"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "下载快结束时不再干耗在最后几个文件上"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "小文件下载不再反复重来，文件大小与校验能对上"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "Forge 版本列表和 Fabric、NeoForge 一样快"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "设置里可调慢速重连的速度与时长"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "暂停键换成醒目的双竖条，三颗键排成一行，关闭键改红色"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复日历选中框看不见、文件传输没有「完成」键、通知瞬移与 OptiFine 条目报错"))
            End If
            If LastVersion < 429 Then 'Snapshot 2.16.1.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "联机页右下角新增悬浮球，点开可局域网直传文件与文件夹，四位码配对"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "切换器的两个名称不再互换文字，改用强调色竖条指示当前页"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "皮肤管理入口可选独立按键或点头像打开，按键可按账户类型显示"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "主页支持拖入存档、资源包、光影包与模组，自动装到当前版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "账户卡片新增皮肤与披风管理，能看角色、传皮肤、换披风"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "拖入支持多个与混合文件夹，导入在后台跑，完成后可撤回"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "内置网页工具键整块可点，停止加载后不再自动重试"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "皮肤可选手臂粗细，按账户记住"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "微软登录客户端 ID 填错当场提示"))
            End If
            If LastVersion < 428 Then 'Snapshot 2.16.0.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增工具箱「炼药查询」：药水、喷溅药水、滞留药水、药箭与合成物的配方查询"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "末地种子地图改为仅对实际存在地形的区域着色，虚空不再被涂成陆地"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复种子地图缩小后切换维度的停滞与白屏问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "优化末地种子地图的打开与拖动性能，与主世界一致"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "搜索支持拼音首字母检索"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "种子地图维度切换改为滑块式选中，文字颜色同步过渡"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "炼药查询切换物品时高度与流程平滑衔接"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "重做矿石分布切换矿石的左右滑动，旧内容完整滑出，卡片不再停留于偏移位置"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复炼药查询切换后位移、连续点击分类卡住与九宫格空白的问题"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化矿石分布切换矿石与切换维度的滑动流畅度"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "调整工具箱左侧顺序"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复高缩放比例屏幕下矿石分布翻页时旧内容模糊的问题"))
            End If
            If LastVersion < 426 Then 'Snapshot 2.15.5.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "重做账户池与账户切换：列表实时刷新、当前账户标「使用中」，不再有账户消失"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "切换正版账户改为复用有效令牌，瞬时完成；快过期时后台续期"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "指令台 NBT 补全支持高/低版本切换（[] 组件 / {} 旧 NBT）"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复低版本种子地图缩小后比例错乱（纵向压缩成竖条纹）"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "正版登录的拥有权校验与档案获取并行化"))
            End If
            If LastVersion < 424 Then 'Snapshot 2.15.4.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：社区资源微软翻译，支持名称与详情独立模式、可见项优先、加载动画和本地缓存"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "优化：新下载或导入的版本自动选中；收藏版本不再重载页面；版本可直接打开文件夹"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：移除启动阶段无意义的迁移与重复扫描，并修复联机进程残留"))
            End If
            If LastVersion < 422 Then 'Snapshot 2.15.4.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "重构微软登录流程：设备代码申请、等待授权、取令牌、登记账户由同一处统一负责，登录弹窗只负责显示和按钮，界面出问题不会再让登录卡在半路"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "修复：微软登录网页显示已授权、启动器里却没有账户；现在只要拿到了授权结果，就一定会完成剩下的登录步骤并把账户加进账户池"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：微软登录直接在启动器内置网页里完成——网页顶部显示设备代码与「复制代码」，登录完成后变成「已完成登录 / 返回启动器」，不用再对着弹出的登录框来回切换"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：登录成功后账户自动入池并设为当前账户，只在「这次登录带来了新账户」时提示，日常开游戏不会再弹「已添加账户」"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：微软账户列表里只要有一个账号读取失败，就会把已保存的全部微软账号清空"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：登录弹窗会实时显示当前状态（等待授权 / 网络返回不完整 / 已拿到令牌），每一步都写进运行日志"))
            End If
            If LastVersion < 420 Then 'Snapshot 2.15.4.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "优化：指令查询的数据改为随启动器一起发布的内置数据，没装游戏、没有版本文件也能直接查（物品、方块、实体、音效等一万多条）"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "修复：换主题后联机页「创建房间」的底色、游玩日历的色块、种子地图的开关与列表配色不跟着变，要再点一下才刷新"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "修复：全新安装第一次启动会弹出「缘启已更新至 …」公告，还会把新手引导顶掉"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：全新安装时主页账号位置显示成「离线账户」，看起来像已经自动建好了账号，现在显示「点击注册账号」并正常出现新手引导"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "删除：工具箱 · 更多里的「清理垃圾」入口（清理功能在「设置 · 通用 · 缓存」里）"))
            End If
            If LastVersion < 417 Then 'Snapshot 2.15.3.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：设置 · 通用新增「缓存」卡片，按类别显示各类缓存占用了多少，可以单独清理，也可以一次全清"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：版本管理页右上角新增「批量归档」，自动挑出 60 天以上没玩过的版本，勾选后一次压完"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：清理日志与崩溃报告并入缓存卡片，归档入口挪到版本管理页，设置与体检的按钮排成一行"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：精简运行日志，正常使用不再刷大量无用记录，日志文件小了很多"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：联网数据缓存超过 50 MB 时自动清掉最久没用过的部分"))
            End If
            If LastVersion < 415 Then 'Snapshot 2.15.3.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：检查到新版本改为弹窗提示，可直接下载并静默安装，装完自动重启"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "新增：更新完成后第一次启动会弹出本次的更新日志"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：检查更新会把相同版本判断成「比当前版本旧」，导致发现不了真正的新版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：启动时偶尔弹出「已更新至」提示，内容却是「没有更新日志」"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：已经用过启动器的用户，启动时仍会被自动带进首次使用教程"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：联机模块已经是最新版时仍提示可以更新"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：默认窗口尺寸改为 1250 × 793"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：未选择版本时的启动器图标改为圆角，账号下拉箭头改为从中心旋转"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：关于页许可声明里最后几项的文字与按钮重叠"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：报错时可能连界面一起卡死，错误弹窗改为后台弹出且同时只弹一个"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：体检里下载联机模块改走启动器下载器，进度显示在任务列表"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：窗口的缩放热区比可见边框偏外 8px，贴着边框拖不动"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：默认窗口尺寸对齐 1250 × 793"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：检查联机模块更新时按钮显示「检查中」，不再弹提示气泡"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：重新查看引导时，「返回主页」这一步只能退出、不能跳过"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：首次引导可以导入 PCL / HMCL / 官方启动器的游戏文件，可选导入哪些版本，复制后可把原文件夹移入回收站"))
                BugCount += 4
            End If
            If LastVersion < 412 Then 'Snapshot 2.14.0.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：允许修改、添加、移除、更新已安装版本的 MC 版本以及各个组件，可从版本设置中进入"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：启动游戏时允许按 Esc 取消"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：允许复制主页的启动日志中的内容"))
                FeatureCount += 19
                BugCount += 26
            End If
            If LastVersion < 410 Then 'Snapshot 2.13.1.1
                If LastVersion = 409 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：更新 Mod 时可能更新成另一个 Mod 加载器的版本"))
                FeatureCount += 2
                BugCount += 6
            End If
            If LastVersion < 409 Then 'Snapshot 2.13.1.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：版本设置中，添加打开截图文件夹的快捷方式"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：导出整合包时，可以勾选导出光影设置文件"))
                FeatureCount += 21
                BugCount += 22
            End If
            If LastVersion < 407 Then 'Snapshot 2.13.0.1
                If LastVersion = 405 Then
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：使用部分主页预设时崩溃"))
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：无法删除部分文件夹"))
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：版本设置中指定的 Java 无法被保存"))
                    FeatureCount += 1
                    BugCount += 3
                End If
                FeatureCount += 2
            End If
            If LastVersion < 405 Then 'Snapshot 2.13.0.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(4, "新增：重做 Java 管理与相关设置，允许调整 Java 优先级、指定 Java 版本范围等"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：导出整合包时允许自动导出版本文件夹中的 Java"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：重做弹出提示的样式以及动画，以更符合现代 UI 审美"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：可能无法安装 OptiFine 26.1.2"))
                FeatureCount += 35
                BugCount += 17
            End If
            If LastVersion < 403 Then 'Snapshot 2.12.8.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：Windows 7 无法正常联网"))
                FeatureCount += 1
                BugCount += 2
            End If
            If LastVersion < 401 Then 'Snapshot 2.12.8.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：可能无法更换披风"))
                FeatureCount += 8
                BugCount += 6
            End If
            If LastVersion < 399 Then 'Snapshot 2.12.8.0
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：升级框架到 .NET Framework 4.8"))
                FeatureCount += 28
                BugCount += 19
            End If
            If LastVersion < 397 Then 'Snapshot 2.12.7.3
                If LastVersion >= 393 AndAlso LastVersion < 397 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：无法使用自定义隐藏主题"))
            End If
            If LastVersion < 395 Then 'Snapshot 2.12.7.2
                If LastVersion = 393 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：部分个性化功能失效"))
            End If
            If LastVersion < 393 Then 'Snapshot 2.12.7.1
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：允许永久关闭启动页面的快照版提示"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：下载游戏、整合包的稳定性"))
                FeatureCount += 1
                BugCount += 5
            End If
            If LastVersion < 390 Then 'Snapshot 2.12.6.2
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：会为部分 Forge / NeoForge 选择不支持的 Java"))
                BugCount += 4
            End If
            If LastVersion < 388 Then 'Snapshot 2.12.6.1
                If LastVersion = 386 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：无法使用 Java 25+ 启动 Forge"))
                FeatureCount += 4
                BugCount += 3
            End If
            If LastVersion < 386 Then 'Snapshot 2.12.6
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：Minecraft 使用 Java 25+ 时的一个性能问题"))
                If LastVersion = 384 OrElse LastVersion = 385 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：无法正常重命名游戏版本"))
                If LastVersion = 385 Then FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：无法显示 Modrinth 整合包的版本列表"))
                BugCount += 1
            End If
            If LastVersion < 385 Then 'Snapshot 2.12.5
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：无法下载 NeoForge 26.1"))
                If LastVersion = 384 Then
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：下载可能失败，提示任务管理刷新线程出错"))
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：无法保存选择的 Minecraft 文件夹"))
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：使用中文搜索 Mod 时，部分结果会忽略筛选条件"))
                End If
                FeatureCount += 3
                BugCount += 6
            End If
            If LastVersion < 384 Then 'Snapshot 2.12.4
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：降低 Minecraft 的内存占用"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：部分关键词搜不到资源，特别是中文 Mod 搜索经常没有结果"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：老版本 Windows 无法启动游戏"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：连接 Mojang 的服务可能失败，提示错误码 421"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：无法访问爱发电"))
                FeatureCount += 21
                BugCount += 14
            End If
            If LastVersion < 382 Then 'Snapshot 2.12.3
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "修复：下载可能完全卡住，或是下载进度反复回退"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "新增：内存管理设置，可以选择 G1GC、ZGC 或分代 ZGC"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：来自 Modrinth 的文件下载速度"))
                FeatureCount += 15
                BugCount += 16
            End If
            If LastVersion < 380 Then 'Snapshot 2.12.2
                FeatureCount += 3
                BugCount += 13
            End If
            If LastVersion < 378 Then 'Snapshot 2.12.1
                If LastVersion >= 377 Then
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "修复：在版本列表中存在 OptiFine 时可能无法加载版本列表"))
                    BugCount += 2
                End If
            End If
            If LastVersion < 377 Then 'Snapshot 2.12.0
                If LastVersion >= 373 Then
                    FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "删除：暂时隐藏联机入口……不过只是暂时关闭，它还会回来的！"))
                End If
                FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "新增：适配新的 Minecraft 版本号系统与 Unobfuscated 版本"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：巨幅优化各个下载页面和 Mod 管理页面的性能"))
                FeatureList.Add(New KeyValuePair(Of Integer, String)(1, "优化：更换披风时会显示当前使用的披风"))
                FeatureCount += 33
                BugCount += 29
            End If
            If LastVersion < 375 Then 'Snapshot 2.11.2
                'If LastVersion >= 373 Then
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：对联机进行了各种各样的优化，以改善稳定性"))
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：若有加入者的网络环境比房主更好，会提示可以让那位加入者担任房主"))
                'End If
                FeatureCount += 16
                BugCount += 4
            End If
            If LastVersion < 374 Then 'Snapshot 2.11.1
                'If LastVersion >= 373 Then
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：使用离线登录也可以直接加入联机房间了"))
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(3, "优化：会从所有共享节点中自动选择负载最低的进行中继连接"))
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：若复制了邀请码，则可以直接快速加入房间"))
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "优化：关闭 缘启 时总是会提示是否退出联机，防止在关闭 缘启 时无意地关闭或退出了房间"))
                '    FeatureList.Add(New KeyValuePair(Of Integer, String)(2, "新增：允许自定义要连接的节点"))
                'End If
                FeatureCount += 9
                BugCount += 7
            End If
            If LastVersion < 373 Then 'Snapshot 2.11.0
                'FeatureList.Add(New KeyValuePair(Of Integer, String)(5, "新增：联机功能！"))
                FeatureCount += 7
                BugCount += 10
            End If
        End If
        '整理更新日志文本
        Dim ContentList As New List(Of String)
        Dim SortedFeatures = FeatureList.OrderByDescending(Function(f) f.Key).ToList
        '这次升级没有可展示的条目：直接不弹，避免出现「已更新至 xxx / · 没有更新日志……」这种空提示
        If Not SortedFeatures.Any() AndAlso FeatureCount = 0 AndAlso BugCount = 0 Then
            Logger.Info($"版本号从 {LastVersion} 升到 {VersionCode}，但没有需要展示的更新日志，跳过弹窗")
            Return
        End If
        For i = 0 To Math.Min(9, SortedFeatures.Count - 1) '最多取 10 项
            ContentList.Add(SortedFeatures(i).Value)
        Next
        If SortedFeatures.Count > 10 Then FeatureCount += SortedFeatures.Count - 10
        If FeatureCount > 0 OrElse BugCount > 0 Then
            ContentList.Add(If(FeatureCount > 0, FeatureCount & " 项小调整与修改", "") &
                If(FeatureCount > 0 AndAlso BugCount > 0, "，", "") &
                If(BugCount > 0, "修复了 " & BugCount & " 个 Bug", "") &
                "，详见完整更新日志")
        End If
        Dim Content As String = "· " & ContentList.Join(vbCrLf & "· ")
        '输出更新日志
        RunInNewThread(
        Sub()
            If MyMsgBox(Content, "缘启已更新至" & VersionDisplay, "确定", "完整更新日志") = 2 Then
                OpenWebsite(ModTools.RepoUrl & "/releases")
            End If
        End Sub, "UpdateLog Output")
    End Sub

    ''' <summary>
    ''' 更新完成后弹更新日志：优先用下载更新时存下的发布说明（来自 GitHub Release）。
    ''' 没有说明时返回 False，让调用方退回内置的更新日志摘要。
    ''' </summary>
    Private Function ShowReleaseNotesLog() As Boolean
        Try
            '兜底：首次使用时不走这条路径（调用方已经挡过一层）
            If IsFirstUseRun OrElse ModGuide.ShouldAutoStart() Then Return False
            Dim Notes = ModTools.ConsumeUpdateNotes()
            If Notes Is Nothing Then Return False
            Dim NotesVersion As String = If(Notes?("version")?.ToString(), VersionBaseName).Trim()
            Dim PageUrl As String = If(Notes?("url")?.ToString(), ModTools.RepoUrl & "/releases/latest").Trim()
            Dim Published As String = If(Notes?("published")?.ToString(), "").Trim()
            Dim Body As String = ModTools.FormatReleaseNotes(If(Notes?("body")?.ToString(), ""), 14)
            If String.IsNullOrWhiteSpace(Body) Then Return False
            Dim Content As New StringBuilder
            Content.Append($"版本：{NotesVersion}")
            If Published <> "" Then Content.Append($"　·　{Published}")
            Content.AppendLine()
            Content.AppendLine()
            Content.Append(Body)
            Dim Text As String = Content.ToString
            RunInNewThread(
            Sub()
                If MyMsgBox(Text, "缘启已更新至" & VersionDisplay, "确定", "完整更新日志") = 2 Then
                    OpenWebsite(PageUrl)
                End If
            End Sub, "UpdateLog Output")
            Return True
        Catch ex As Exception
            Logger.Warn(ex, "显示更新说明失败")
            Return False
        End Try
    End Function

    '窗口加载
    Private IsWindowLoadFinished As Boolean = False

    ''' <summary>
    ''' 窗口与启动动画是否已经收尾。更新提示等它变 True 再弹，避免和开屏动画抢镜；
    ''' 后台线程可以安全读取（只是个 Boolean 字段）。
    ''' </summary>
    Public ReadOnly Property IsStartupSettled As Boolean
        Get
            Return IsWindowLoadFinished
        End Get
    End Property
    ''' <summary>本次启动是不是「全新安装后的第一次启动」——即这个程序目录以前没跑过启动器。</summary>
    Private IsFirstUseRun As Boolean = False

    ''' <summary>
    ''' 全新安装时把「首次使用」相关的记录清掉：新用户第一次打开一定要看到新手引导。
    ''' 这些键有可能是随程序目录一起被带过来的（整个文件夹拷到新机器、或者装到了一个
    ''' 曾经留有旧配置的目录），而版本记录为空就说明这台机器上没人真正用过启动器，
    ''' 此时清掉不会误伤任何人。
    ''' </summary>
    Private Sub ResetFirstUseFlags()
        Try
            Logger.Info("全新安装：重置首次使用引导记录，保证新手引导会出现")
            '四次写入合并成一次落盘：每次 Settings.Set 都会把整份 Setup.ini 重写一遍，没必要写四遍
            IniSuspendWrites()
            Try
                Settings.Set("GuideFinished", False)
                Settings.Set("GuideTourStarted", False)
                Settings.Set("GuideTourFinished", False)
                Settings.Set("SystemGuideVersion", 0)
            Finally
                IniResumeWrites()
            End Try
        Catch ex As Exception
            Logger.Warn(ex, "重置首次使用引导记录失败")
        End Try
    End Sub
    Public Sub New()
        ApplicationStartTick = GetTimeMs()
        '窗体参数初始化
        FrmMain = Me
        '主页较重（首次构建约 1s）：默认推迟到窗口首帧后再构建，避免拖慢启动；
        '开启“主页苏醒动画”时会在动画前同步构建（动画本身盖住构建耗时）
        '版本号改变
        Dim LastVersion As Integer = Settings.Get(Of Integer)("SystemLastVersionReg")
        '这个目录从来没跑过启动器（版本记录是空的）→ 这次是「安装」，不是「更新」。
        '顺便把可能被一起带过来的「新手引导已完成」清掉：新用户第一次打开一定要看到引导。
        IsFirstUseRun = LastVersion <= 0
        If IsFirstUseRun Then ResetFirstUseFlags()
        '记下首次打开启动器的日期（只写一次，老用户从现有记录与设置文件创建时间推算），供游戏统计「全部」使用
        PlayLogModule.EnsureFirstLaunchDate()
        If LastVersion < VersionCode Then
            '触发升级
            UpgradeSub(LastVersion)
        ElseIf LastVersion > VersionCode Then
            '触发降级
            DowngradeSub(LastVersion)
        End If
        '版本隔离设置迁移
        If Not Settings.HasSaved("LaunchArgumentIndieV2") Then
            If Settings.HasSaved("LaunchArgumentIndie") Then
                Logger.Info("从老版本迁移版本隔离")
                Settings.Set("LaunchArgumentIndieV2", Settings.Get(Of Integer)("LaunchArgumentIndie"))
            ElseIf HasIniKey("Setup", "LaunchVersionSelect") Then
                Logger.Info("从老版本升级，但此前未调整版本隔离，使用老的版本隔离默认值")
                Settings.Set("LaunchArgumentIndieV2", Settings.GetDefault("LaunchArgumentIndie"))
            Else
                Logger.Info("全新安装，使用新的版本隔离默认值")
                Settings.Set("LaunchArgumentIndieV2", Settings.GetDefault("LaunchArgumentIndieV2"))
            End If
        End If
        '刷新主题
        ThemeRefresh(Settings.Get(Of Integer)("UiLauncherTheme"))
        '注册拖拽事件（不能直接加 Handles，否则没用；#6340）
        [AddHandler](DragDrop.DragEnterEvent, New DragEventHandler(AddressOf HandleDrag), handledEventsToo:=True)
        [AddHandler](DragDrop.DragOverEvent, New DragEventHandler(AddressOf HandleDrag), handledEventsToo:=True)
        '加载 UI
        InitializeComponent()
        ApplyWindowAccelerationMode()
        '开屏期间不再统一拦截鼠标按下：切页请求由 PageChangeActual 负责打断开屏，
        '展开账户池、点日历这类页内操作要放行、让图标继续飞。
        AddHandler Me.PreviewMouseLeftButtonDown, AddressOf OnEggPreviewMouseDown
        AddHandler Me.PreviewMouseRightButtonUp, AddressOf OnWebLinkPreviewMouseRightUp
        '硬件加速模式的窗口是不透明的：Show 之后到首帧渲染之间会露出"启动器本体页面"一瞬。
        '透明模式下这段被窗口 Opacity=0 挡住了，这里改用开屏白幕先盖上（Show 之前设置），
        '后面的开屏动画 / 白幕淡出流程会照常把它收掉；异常兜底时 SplashFinishInstant 也会收起它。
        If AccelWindowMode AndAlso PanSplash IsNot Nothing Then PanSplash.Visibility = Visibility.Visible
        '窗口先按设计尺寸出现、Loaded 后再改成上次的尺寸与位置，中间那一下跳动会在右下角闪过一道阴影
        '（不透明窗口更明显）。这里在 Show 之前就把尺寸与位置摆好，整个启动过程窗口不再跳。
        ApplySavedWindowGeometry()
        AddHandler LocationChanged, AddressOf FormMain_SavePosition
        '硬件加速模式下窗口是不透明的：启动时若把 Opacity 置 0，WPF 会把不足 1 的部分与黑色混合，
        '表现为启动先黑一下。所以这个模式直接满不透明出现，淡入动画在 ContentRendered 里也会跳过。
        If AccelWindowMode Then Opacity = 1 Else Opacity = 0
        '开启管理员权限下的文件拖拽
        If WindowsUtils.HasAdminRole() Then
            Static Helper As New DragHelper
            AddHandler SourceInitialized,
            Sub()
                Dim WpfHelper As New WindowInteropHelper(Me)
                Helper.HwndIntPtrSource = HwndSource.FromHwnd(WpfHelper.Handle)
                Helper.AddHook()
            End Sub
            AddHandler Closing, Sub() Helper.RemoveDragHook()
            AddHandler Helper.DragDrop, Sub() FileDrag(Helper.DropFilePaths)
        End If
        '切换到首页
        '模式提醒
        If BuildType = BuildTypes.Debug Then Hint("[开发者模式] 缘启正以开发者模式运行，这可能会造成严重的性能下降，请务必立即向开发者反馈此问题！", HintType.Red)
        If ModeDebug Then Hint("[调试模式] 缘启正以调试模式运行，这可能会导致性能下降，若无必要请不要开启！")
        '尽早执行的加载池
        McFolderListLoader.Start(0) '为了让下载已存在文件检测可以正常运行，必须跑一次；为了让启动按钮尽快可用，需要尽早执行；为了与 PageLaunchLeft 联动，需要为 0 而不是 GetUuid

        Logger.Info($"第二阶段加载用时：{GetTimeMs() - ApplicationStartTick} ms")
    End Sub

    '---- 硬件加速模式：摘掉系统非客户区边框 ----

    <Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="GetWindowLongW")>
    Private Shared Function AccelGetWindowLong(hWnd As IntPtr, nIndex As Integer) As Integer
    End Function
    <Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="SetWindowLongW")>
    Private Shared Function AccelSetWindowLong(hWnd As IntPtr, nIndex As Integer, dwNewLong As Integer) As Integer
    End Function
    <Runtime.InteropServices.DllImport("user32.dll")>
    Private Shared Function SetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr, X As Integer, Y As Integer,
                                          cx As Integer, cy As Integer, uFlags As Integer) As Boolean
    End Function


    Private Const GWL_STYLE As Integer = -16
    Private Const DWMWA_TRANSITIONS_FORCEDISABLED As Integer = 3
    ''' <summary>窗口圆角偏好（Windows 11 起支持）。</summary>
    Private Const DWMWA_WINDOW_CORNER_PREFERENCE As Integer = 33
    Private Const WS_CAPTION As Integer = &HC00000
    Private Const WS_THICKFRAME As Integer = &H40000
    Private Const WS_BORDER As Integer = &H800000
    Private Const WS_DLGFRAME As Integer = &H400000
    Private Const SWP_NOSIZE As Integer = &H1
    Private Const SWP_NOMOVE As Integer = &H2
    Private Const SWP_NOZORDER As Integer = &H4
    Private Const SWP_FRAMECHANGED As Integer = &H20

    ''' <summary>是否处于"关闭分层窗口以启用硬件加速"模式：布局上的 8px 内缩要一并去掉。</summary>
    Private AccelWindowMode As Boolean = False
    Private AccelModeHooked As Boolean = False
    ''' <summary>上次实际应用到的「硬件加速窗口模式」设置值；值没变时不必把整套窗口设置再套一遍。</summary>
    Private _AccelModeApplied As Nullable(Of Boolean) = Nothing

    ''' <summary>窗口句柄创建后，把系统边框样式摘掉——那圈黑边就是它画的。</summary>
    Private Sub AccelMode_StripFrame(sender As Object, e As EventArgs)
        Try
            Dim H As IntPtr = New WindowInteropHelper(Me).Handle
            If H = IntPtr.Zero Then Return
            'DWM 会给带边框的窗口画一圈投影；摘掉边框后这圈投影是"淡出"消失的，
            '淡的那一两百毫秒就是启动时右下角闪过的黑影。先关掉本窗口的 DWM 过渡动画，投影立刻消失。
            Try
                Dim NoTransitions As Integer = 1
                DwmSetWindowAttribute(H, DWMWA_TRANSITIONS_FORCEDISABLED, NoTransitions, 4)
            Catch ex As Exception
            End Try
            Dim Style As Integer = AccelGetWindowLong(H, GWL_STYLE)
            Dim NewStyle As Integer = Style And Not (WS_THICKFRAME Or WS_CAPTION Or WS_BORDER Or WS_DLGFRAME)
            If NewStyle <> Style Then
                AccelSetWindowLong(H, GWL_STYLE, NewStyle)
                SetWindowPos(H, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE Or SWP_NOMOVE Or SWP_NOZORDER Or SWP_FRAMECHANGED)
            End If
            '硬件加速模式没有系统边框，窗口是直角；让 DWM 直接画圆角（Windows 11 起支持）
            Try
                Dim RoundCorners As Integer = 2 'DWMWCP_ROUND
                Dim Result As Integer = DwmSetWindowAttribute(H, DWMWA_WINDOW_CORNER_PREFERENCE, RoundCorners, 4)
                If Result <> 0 Then Logger.Trace("当前系统不支持窗口圆角（需要 Windows 11 及以上）")
            Catch ex As Exception
            End Try
            '摘掉边框后客户区变大（多出边框那一圈），WPF 默认要等下一次布局才把内容铺满，
            '中间那一帧就是内容比窗口小一圈、右边和下边露出底色。这里立刻按新尺寸重排一次，
            '让首帧就是铺满的。
            Try
                Dispatcher.BeginInvoke(New Action(
                    Sub()
                        Me.UpdateLayout()
                        FormMain_SizeChanged()
                    End Sub), System.Windows.Threading.DispatcherPriority.Send)
            Catch ex As Exception
            End Try
        Catch ex As Exception
            Logger.Warn(ex, "摘掉窗口边框失败")
        End Try
    End Sub


    ''' <summary>Show 之前按配置文件里的 WindowWidth/Height/Left/Top 摆好窗口，避免启动时窗口跳动闪出阴影。</summary>
    Private Sub ApplySavedWindowGeometry()
        Try
            '走 ReadIni（有内存缓存）：这里以前自己 ReadAllLines 整份读一遍，
            '紧接着 ApplyWindowAccelerationMode 又整份读一遍，同一个文件在启动时被读两次。
            Dim W As Integer = 0, H As Integer = 0, L As Integer = 0, T As Integer = 0
            Integer.TryParse(ReadIni("Setup", "WindowWidth", ""), W)
            Integer.TryParse(ReadIni("Setup", "WindowHeight", ""), H)
            Integer.TryParse(ReadIni("Setup", "WindowLeft", ""), L)
            Integer.TryParse(ReadIni("Setup", "WindowTop", ""), T)
            If W >= MinWidth AndAlso W <= 20000 Then Width = W
            If H >= MinHeight AndAlso H <= 20000 Then Height = H
            If L <> 0 OrElse T <> 0 Then
                Dim Vt As New Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                   SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
                If Vt.Contains(New Point(L + 120, T + 60)) Then
                    WindowStartupLocation = WindowStartupLocation.Manual
                    Left = L
                    Top = T
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "提前恢复窗口尺寸失败")
        End Try
    End Sub

    ''' <summary>
    ''' 关闭分层窗口（AllowsTransparency=False）以恢复 WPF 硬件加速。
    ''' 必须在窗口 Show 之前设置，所以放在构造函数里；需重启生效。
    ''' </summary>
    Private Sub ApplyWindowAccelerationMode()
        Dim Accel As Boolean = False
        Try
            '这里要拿到"磁盘上的真值"，所以走 ReadIni（有内存缓存），不再自己整份读文件——
            '同一个文件在构造函数里以前被 ReadAllLines 读了两遍（这份 + ApplySavedWindowGeometry）。
            Dim IniPath As String = Paths.Base & "YQL\Setup.ini"
            Dim RawVal As String = "(文件不存在)"
            Try
                If IO.File.Exists(IniPath) Then
                    RawVal = "(未找到键)"
                    Dim IniVal As String = ReadIni("Setup", "UiWindowAccelerated", "")
                    If IniVal <> "" Then
                        RawVal = IniVal
                        Accel = IniVal.Trim().Equals("True", StringComparison.OrdinalIgnoreCase)
                    End If
                End If
            Catch ex As Exception
                RawVal = "(读取异常)"
            End Try
            If Not Accel Then
                Try
                    Accel = Settings.Get(Of Boolean)("UiWindowAccelerated")
                Catch ex As Exception
                End Try
            End If
            If Not Accel Then
                _AccelModeApplied = False
                Return
            End If
            '已经按同一个设置值应用过就不再重来：Loaded 之后那次 ApplicationIdle 兜底调用
            '存在的意义是"万一构造期读到的是默认值"，值真的变了才会重新应用一遍。
            If _AccelModeApplied.HasValue AndAlso _AccelModeApplied.Value = Accel AndAlso AccelWindowMode Then Return
            AccelWindowMode = True
            'AllowsTransparency 只能在窗口句柄创建前设置，之后设置会抛异常；单独用 Try 包住，
            '不能让它把后面的背景/边距/WindowChrome 一起跳过（否则会出现黑边）
            Try
                If AllowsTransparency Then AllowsTransparency = False
            Catch ex As Exception
            End Try
            '窗口模板是裸 ContentPresenter，Window.Background 压根不会被绘制（这就是之前改背景没反应的原因）。
            '真正要铺的是内容根容器 PanBack：卡片外侧露出的区域全靠它兜底，否则露黑。
            '底色用白色而不是浅灰：这层只在"内容还没铺满"的瞬间露出来（右边、下边那一圈），
            '和开屏白幕同色就不会被看出来；界面铺满后它完全被内容盖住，正常使用时看不到。
            Dim BackBrush As New SolidColorBrush(Colors.White)
            BackBrush.Freeze()
            Background = BackBrush
            '只在自己没有背景时才铺底，避免盖掉用户自定义的界面背景图
            If PanBack IsNot Nothing AndAlso PanBack.Background Is Nothing Then PanBack.Background = BackBrush
            If BorderForm IsNot Nothing Then
                If BorderForm.Margin <> New Thickness(0) Then BorderForm.Margin = New Thickness(0)
                '1px 描边在不透明窗口下就是一圈细线，边缘那圈"黑线"也有它的一份，直接去掉
                BorderForm.BorderThickness = New Thickness(0)
                BorderForm.BorderBrush = Nothing
            End If
            '裁切几何原本是 8px 圆角：不透明窗口下圆角外侧那一点点没有元素覆盖，会露出窗口底色（右下角最明显）。
            '这个模式本来就是硬边直角，直接把圆角改成 0。
            If RectForm IsNot Nothing Then
                RectForm.RadiusX = 0
                RectForm.RadiusY = 0
            End If
            '开屏白幕原本只盖 2 行，窗口不透明时没盖到的行会先露出界面
            If PanSplash IsNot Nothing AndAlso PanForm IsNot Nothing Then
                Grid.SetRowSpan(PanSplash, Math.Max(2, PanForm.RowDefinitions.Count))
            End If
            '四周那圈深色渐变原本是缩放热区的"阴影"，铺在透明边缘上看不出来；
            '窗口不透明后它就变成一圈黑边，所以填充一律清掉。
            '注意：热区本身不能跟着隐藏——加速模式把 WS_THICKFRAME 摘掉了，系统不再提供缩放边框，
            '拖边改大小全靠这 8 条热区；它们被藏起来的话窗口就完全没法缩放了。
            For Each Elem In New FrameworkElement() {ResizerT, ResizerB, ResizerL, ResizerR, ResizerLT, ResizerLB, ResizerRB, ResizerRT}
                Dim Rc = TryCast(Elem, Shapes.Rectangle)
                If Rc IsNot Nothing Then Rc.Fill = Brushes.Transparent
            Next
            If RectLeftShadow IsNot Nothing Then RectLeftShadow.Visibility = Visibility.Collapsed
            '加速模式卡片铺满窗口，热区贴窗口边（普通模式是内缩 8px，见 FormMain_SizeChanged）
            SetResizerInset(0)
            SetResizers(True)
            '---- 核心：去掉 Windows 绘制的非客户区边框（黑边就在这层，客户区背景盖不住）----
            '1) 整窗玻璃化：GlassFrameThickness=-1 让 DWM 不再画那圈黑色边框
            '2) 同时把 WS_THICKFRAME / WS_CAPTION 从窗口样式里摘掉
            '3) ResizeBorderThickness 设为 0：系统缩放边框已经不在了，留着它只会把边缘 6px 内的点击
            '   先吞掉、再交给一个无效的系统缩放循环，表现就是"贴着边拖不动"。缩放全部交给上面那 8 条热区
            Dim Chrome As New System.Windows.Shell.WindowChrome With {
                .CaptionHeight = 0,
                .ResizeBorderThickness = New Thickness(0),
                .GlassFrameThickness = New Thickness(-1),
                .CornerRadius = New CornerRadius(0),
                .UseAeroCaptionButtons = False}
            System.Windows.Shell.WindowChrome.SetWindowChrome(Me, Chrome)
            If Not AccelModeHooked Then
                AccelModeHooked = True
                AddHandler SourceInitialized, AddressOf AccelMode_StripFrame
            End If
        Catch ex As Exception
            Logger.Warn(ex, "应用硬件加速窗口模式失败")
        End Try
            '布局里的裁剪矩形按 8px 内缩计算，这里立刻重排一次，让卡片铺满窗口
            FormMain_SizeChanged()
            _AccelModeApplied = Accel '记下已按这个值应用过，后面的兜底调用可以早退
    End Sub
    ''' <summary>
    ''' 构建并挂载主页。因主页首次构建约需 1 秒，默认推迟到窗口首帧后的空闲时机执行，
    ''' 显著加快窗口出现时间；可安全重入（已构建时直接返回）。
    ''' </summary>
    Public Sub ConstructLaunchPages()
        If FrmLaunchLeft IsNot Nothing Then Return
        FrmLaunchLeft = New PageLaunchLeft
        FrmLaunchRight = New PageLaunchRight
        If Not IsNothing(FrmLaunchLeft.Parent) Then FrmLaunchLeft.SetValue(ContentPresenter.ContentProperty, Nothing)
        If Not IsNothing(FrmLaunchRight.Parent) Then FrmLaunchRight.SetValue(ContentPresenter.ContentProperty, Nothing)
        '启动页单页全宽：宽度交给列宽分配（左列 1*）而不是显式 Width。
        '此前这里直接挂载页面、没有走 PageChangeAnim 的「PageLeft.Width = PanMain.Width」，
        '页面又待在 Auto 列里，于是被压缩成内容的自然宽度，右侧空出一截没铺满（只有再次改变窗口大小时才被修好）。
        ApplyMainColumns(True)
        FrmLaunchLeft.Width = Double.NaN
        FrmLaunchLeft.HorizontalAlignment = HorizontalAlignment.Stretch
        PanMainLeft.Child = FrmLaunchLeft
        PageLeft = FrmLaunchLeft
        PanMainRight.Child = FrmLaunchRight
        PageRight = FrmLaunchRight
        FrmLaunchRight.PageState = MyPageRight.PageStates.ContentStay
        '开屏动画仍在播放时（构建被推迟到了动画停留期）：实例图标保持隐藏，等待飞行结束的交叉淡化交接
        If PanSplash IsNot Nothing AndAlso PanSplash.Visibility = Visibility.Visible Then
            FrmLaunchLeft.ImgInstanceLogo.Opacity = 0
            SplashSyncInstanceIcon()
        End If
    End Sub

    ''' <summary>
    ''' 首次渲染完成后：播放窗口淡入动画，并在这段淡入上挂开屏动画的其余时序。
    ''' 首帧渲染阻塞 UI 线程期间不能启动动画，否则动画时间被耗尽、表现为无淡入。
    ''' 时序安排在这里（而不是 Loaded），因为此刻窗口才真正开始可见：
    ''' 0ms 窗口淡入与卡片浮现并行 → 520ms 主页构建（画面静止在已浮现的卡片上，构建耗时不表现为掉帧）→ 随后起飞。
    ''' </summary>
    Private Sub FormMain_ContentRendered(sender As Object, e As EventArgs) Handles Me.ContentRendered
        '窗口从全透明浮现：时间压短（340→180ms）并改用先快后缓的曲线——一出手就见画面、收尾不生硬
        '（原来线性 340ms 会显得“慢慢渗出来”）
        Dim ShowAnims As New List(Of AniData) From {
            AaCode(Sub() AniControlEnabled -= 1, 30),
            If(AccelWindowMode,
                AaCode(Sub() Opacity = 1, 20),
                AaOpacity(Me, Settings.Get(Of Integer)("UiLauncherTransparent") / 1000 + 0.4, 180, 20, New AniEaseOutFluent(AniEasePower.Middle))),
            AaCode(
            Sub()
                IsWindowLoadFinished = True
                Logger.Info($"DPI：{DPI}，系统版本：{Environment.OSVersion.VersionString}，缘启位置：{PathExe}")
            End Sub, , True),
            AaCode(AddressOf SplashShowCard, 140), '卡片随窗口淡入一起浮现（先以启动器图标占位，不等主页）
            AaCode(AddressOf DeferredHomeInit, If(PlainRevealMode, 200, 520)) '有开屏卡片时落在卡片静止停留里；纯白揭示则尽早构建，缩短白屏时间
        }
        '开屏动画会自己等构建完成后才揭示主页，收尾时再补界面刷新；
        '关掉开屏动画时则在这里直接把后续刷新排上
        If Not SplashIsActive Then ShowAnims.Add(AaCode(AddressOf DeferredHomeInitLate, 620))
        AniStart(ShowAnims.ToArray(), "Form Show")
    End Sub

    ''' <summary>主页是否已构建完成（开屏动画据此决定何时揭示）。</summary>
    Private SplashHomeReady As Boolean = False

    ''' <summary>
    ''' 窗口淡入完成后执行：只构建主页（开屏动画的落点依赖它）。
    ''' 背景图/标题栏/音乐这类开销较大的刷新拆到 DeferredHomeInitLate，等开屏动画结束再做，
    ''' 否则它们会和揭示/起飞动画抢 UI 线程（实测会各吃掉 250~300ms，表现为卡顿）。
    ''' 可安全重入。
    ''' </summary>
    Private Sub DeferredHomeInit()
        Dim BuildTick As Long = GetTimeMs()
        ConstructLaunchPages()
        Logger.Info($"主页构建用时：{GetTimeMs() - BuildTick} ms")
        SplashHomeReady = True
        '关掉开屏动画时：主页构建完再揭示（等一帧布局，别让用户先看到半成品）
        If PlainRevealMode Then AniStart(AaCode(AddressOf PlainRevealNow, 60), "Form Plain Reveal Prep")
    End Sub

    ''' <summary>开屏动画结束后的界面刷新（背景图、标题栏样式、音乐等）。可安全重入。</summary>
    Private Sub DeferredHomeInitLate()
        Try
            PageSetupUI.HiddenRefresh()
            PageSetupUI.BackgroundRefresh(False, True)
            MusicRefreshPlay(False, True)
        Catch ex As Exception
            Logger.Warn(ex, "启动界面刷新失败")
        End Try
    End Sub

    Private Sub FormMain_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        ApplicationStartTick = GetTimeMs()
        Handle = New WindowInteropHelper(Me).Handle
        '低层鼠标钩子（侧键）延后到启动结束后再装：WH_MOUSE_LL 的回调是跑在本进程 UI 线程上的，
        '而 Windows 会把每一次鼠标移动都交给钩子并等它返回（超时就当这个程序卡住）。
        '启动过程中 UI 线程本来就有首帧布局、主页构建各几百毫秒的同步阻塞，钩子一旦在这个窗口里装上，
        '鼠标指针就会跟着一顿一顿。等界面稳定再装，侧键只是晚一两秒可用。
        ScheduleMouseHookInstall()
        FixMinimizeBeep()
        '读取设置（HiddenRefresh/BackgroundRefresh 依赖主页控件，移至主页构建完成后执行）
        UpdateBackgroundAndTitleBar()
        ModRenderPerf.ApplySetting() '按设置应用界面渲染性能档位
        ApplyUiScale() '应用保存的界面缩放比例
        '扩展按钮
        BtnExtraDownload.ShowCheck = AddressOf BtnExtraDownload_ShowCheck
        BtnExtraBack.ShowCheck = AddressOf BtnExtraBack_ShowCheck
        BtnExtraApril.ShowCheck = AddressOf BtnExtraApril_ShowCheck
        BtnExtraShutdown.ShowCheck = AddressOf BtnExtraShutdown_ShowCheck
        BtnExtraApril.ShowRefresh()
        '初始化尺寸改变
        '缩放热区原本只靠 0.0001 的描边做命中，几乎点不到；给一个近乎全透明的填充让它可命中
        Try
            Dim HitBrush As New SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
            For Each Item As FrameworkElement In New FrameworkElement() {ResizerT, ResizerB, ResizerL, ResizerR, ResizerLT, ResizerLB, ResizerRB, ResizerRT}
                Dim Rect As Shapes.Rectangle = TryCast(Item, Shapes.Rectangle)
                If Rect IsNot Nothing Then Rect.Fill = HitBrush
                '内容在加速模式下铺满到窗口边缘，会把热区盖住：把热区提到最上层
                Panel.SetZIndex(Item, 9999)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "设置缩放热区填充失败")
        End Try
        Dim Resizer As New MyResizer(Me)
        Resizer.addResizerDown(ResizerB)
        Resizer.addResizerLeft(ResizerL)
        Resizer.addResizerLeftDown(ResizerLB)
        Resizer.addResizerLeftUp(ResizerLT)
        Resizer.addResizerRight(ResizerR)
        Resizer.addResizerRightDown(ResizerRB)
        Resizer.addResizerRightUp(ResizerRT)
        Resizer.addResizerUp(ResizerT)
        'PLC 彩蛋
        If RandomInteger(1, 1000) = 233 Then
            ShapeTitleLogo.Data = New GeometryConverter().ConvertFromString("M26,29 v-25 h6 a7,7 180 0 1 0,14 h-6 M83,6.5 a10,11.5 180 1 0 0,18 M48,2.5 v24.5 h13.5")
        End If
        '加载窗口
        ThemeRefreshMain()
        '左侧导航栏状态与标题栏面包屑
        Try
            IsRailCollapsed = Settings.Get(Of Boolean)("UiNavCollapsed")
        Catch ex As Exception
            IsRailCollapsed = False
        End Try
        RefreshRailLayout(False)
        '种子地图页首次构建要解析一整页 XAML、建几百个控件，压在点击那一帧上就是"卡一下"。
        '鼠标移到导航项上时先把它建好，真正点击时只剩挂载。
        AddHandler BtnTitleSelectSeedMap.MouseEnter, Sub() PreloadSeedMapPage()
        LabTitleCrumb.Text = PageTitleText(PageCurrent)
        RefreshAccountAvatar()
        Try
            Height = Settings.Get(Of Integer)("WindowHeight")
            Width = Settings.Get(Of Integer)("WindowWidth")
        '恢复窗口位置（之前只记了宽高）。换了显示器/分辨率后不能把窗口丢到屏幕外，所以做一次可见性校验
        Try
            Dim WL As Integer = Settings.Get(Of Integer)("WindowLeft")
            Dim WT As Integer = Settings.Get(Of Integer)("WindowTop")
            If WL <> 0 OrElse WT <> 0 Then
                Dim Vt As New Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                   SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
                If Vt.Contains(New Point(WL + 120, WT + 60)) Then
                    WindowStartupLocation = WindowStartupLocation.Manual
                    Left = WL
                    Top = WT
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "恢复窗口位置失败")
        End Try
            '若上次退出时处于最大化状态，窗口尺寸可能等于屏幕尺寸，这里收缩回可用区域
            Dim WorkArea = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea
            Dim MaxWidth As Double = Math.Max(MinWidth, GetWPFSize(WorkArea.Width) - 40)
            Dim MaxHeight As Double = Math.Max(MinHeight, GetWPFSize(WorkArea.Height) - 40)
            If Width > MaxWidth OrElse Height > MaxHeight Then
                Width = Math.Min(Width, MaxWidth)
                Height = Math.Min(Height, MaxHeight)
            End If
        Catch ex As Exception '修复 #2019
            Logger.Error(ex, "读取窗口默认大小失败", LogBehavior.Toast)
            Height = MinHeight + 100
            Width = MinWidth + 100
        End Try
        'MinHeight = 50
        'MinWidth = 50
        Topmost = False
        If FrmStart IsNot Nothing Then FrmStart.Close(New TimeSpan(0, 0, 0, 0, 400 / AniSpeed))
        '更改窗口
        Top = (GetWPFSize(My.Computer.Screen.WorkingArea.Height) - Height) / 2
        Left = (GetWPFSize(My.Computer.Screen.WorkingArea.Width) - Width) / 2
        IsSizeSaveable = True
        ShowWindowToTop()
        Dim HwndSource As Interop.HwndSource = PresentationSource.FromVisual(Me)
        HwndSource.AddHook(New Interop.HwndSourceHook(AddressOf WndProc))
        '窗口淡入：改在首次渲染完成后（ContentRendered）播放——首帧渲染会阻塞 UI 线 程数百毫秒，
        '若在 Loaded 直接启动淡入，动画时间会在渲染期间耗尽、表现为“窗口瞬间出现”
        '启动动画（主页苏醒）：立即开始，不再等待主页构建；主页构建被排入动画时间线（图标淡入
        '完成后的静止停留期，见 StartSplashAnimation），约 1s 的构建耗时被停留期盖住、肉眼不可见，
        '使“点击启动器 → 开屏动画开始”的间隔缩短约 1 秒（DeferredHomeInit 作为未开动画时的构建入口）
        Dim PlaySplashNow As Boolean = Not IsSplashPlayed
        StartSplashAnimation()

        'Timer 启动
        AniStart()
        TimerMainStart()
        '加载池
        RunInNewThread(
        Sub()
            '开屏动画播放期间先不启动加载池：否则网络/新闻/协议弹窗会和动画抢 CPU，导致掉帧
            '（动画时序现在挂在 ContentRendered 上，用 SplashIsActive 而不是动画组名判断）
            If PlaySplashNow Then
                Dim SplashWaitTick As Long = GetTimeMs()
                Do While SplashIsActive AndAlso GetTimeMs() - SplashWaitTick < 12000 '兜底 12s，避免异常状态下卡住加载池
                    Thread.Sleep(60)
                Loop
            End If
            StartInitLoaders()
        End Sub, "初始化", ThreadPriority.Lowest)

        Logger.Info($"第三阶段加载用时：{GetTimeMs() - ApplicationStartTick} ms")
        '设置是在 Loaded 之后才从磁盘加载的，这里排到空闲时机再应用一次，
        '否则构造函数与 Loaded 开头读到的都是默认值（False），开关等于没生效
        Dispatcher.BeginInvoke(New Action(AddressOf ApplyWindowAccelerationMode),
                               System.Windows.Threading.DispatcherPriority.Background)
    End Sub
    ''' <summary>
    ''' 启动后执行的初始化：协议授权、Java 初始化与各加载池。
    ''' 从 FormMain_Loaded 中拆出，以便在启动动画结束后再执行弹窗类初始化。
    ''' </summary>
    Private Sub StartInitLoaders()
        Try
            'EULA 提示
            Const EulaVersion As Integer = 2
            '旧版本在“跳过引导”分支里漏记了协议版本；已经完成引导的用户不应再补弹旧协议。
            If Settings.Get(Of Integer)("SystemEulaVersion") = 0 AndAlso Settings.Get(Of Boolean)("GuideFinished") Then
                Settings.Set("SystemEulaVersion", EulaVersion)
            End If
            '首次使用时，协议确认并入通知弹窗，不再单独弹一次
            If Settings.Get(Of Integer)("SystemEulaVersion") < EulaVersion AndAlso ModGuide.ShouldAutoStart() Then
                ModGuide.EulaPending = True
            ElseIf Settings.Get(Of Integer)("SystemEulaVersion") < EulaVersion Then
                Select Case MyMsgBox(
                    If(Settings.Get(Of Integer)("SystemEulaVersion") = 0,
                        "在使用缘启前，请先阅读用户协议与隐私政策。",
                        $"缘启的用户协议与隐私政策已更新。{vbCrLf}请阅读更新后的用户协议与隐私政策。"),
                        "协议授权", "同意", "拒绝", "查看用户协议与隐私政策",
                        Button3Action:=Sub() OpenWebsite(ModTools.PrivacyPolicyUrl))
                    Case 1
                        Settings.Set("SystemEulaVersion", EulaVersion)
                    Case 2
                        EndProgram(False)
                End Select
            End If
            '首次使用：先介绍启动器，再进分步教程（教程里翻页全由用户自己点）
            If ModGuide.ShouldAutoStart() Then
                ModGuide.ShowIntro() '介绍弹窗 + 环境体检
            ElseIf ModGuide.ShouldStartTour() Then
                ModGuide.StartGuide() '介绍看过了但教程没走完，直接续上
            End If
            '启动加载器池
            Try
                JavaInit() '延后到同意协议后再执行，避免在初次启动时进行进程操作
                '不再自动做环境体检：改由首次使用的介绍弹窗，或「设置 → 通用 → 环境体检」手动触发 '首次使用改由教程引导用户手动体检，不再自动跑
                AutoCheckLauncherUpdate() '按设置自动检查更新（默认关闭）
                PromptPendingInstaller() '上次下载好但没安装的更新包，问一次要不要装
                RunCountSub()
            Catch ex As Exception
                Logger.Error(ex, "初始化加载池运行失败")
            End Try
        Catch ex As Exception
            Logger.Error(ex, "启动初始化执行失败")
        End Try
    End Sub

#Region "启动动画：主页苏醒"

    ''' <summary>启动动画是否已播放（每次进程仅播放一次）。</summary>
    Private IsSplashPlayed As Boolean = False
    ''' <summary>开屏卡片是否已浮现（避免重复触发淡入）。</summary>
    Private SplashCardShown As Boolean = False
    ''' <summary>本次启动选中的特殊苏醒动画。彩蛋需要「先弹图标再播视频」，因此在揭示阶段才真正接管。</summary>
    Private SplashSpecialMode As ModSplashEvent.SpecialSplashTypes = ModSplashEvent.SpecialSplashTypes.None
    ''' <summary>本次启动已经播过的特殊开屏动画（消费后仍保留，供其它页面联动）。</summary>
    Private _SplashPlayedSpecial As ModSplashEvent.SpecialSplashTypes = ModSplashEvent.SpecialSplashTypes.None
    ''' <summary>本次启动实际播放的特殊开屏动画类型。</summary>
    Public ReadOnly Property SplashPlayedSpecial As ModSplashEvent.SpecialSplashTypes
        Get
            If _SplashPlayedSpecial <> ModSplashEvent.SpecialSplashTypes.None Then Return _SplashPlayedSpecial
            Return SplashSpecialMode '还没被消费时直接从待播放状态取
        End Get
    End Property
    ''' <summary>彩蛋视频是否正在播放（播放期间主页可见但不可交互）。</summary>
    Private SplashVideoPlaying As Boolean = False
    ''' <summary>彩蛋视频的 WebView2 是否已初始化完成。</summary>
    Private SplashVideoReady As Boolean = False
    ''' <summary>彩蛋视频的兜底计时器：视频解码异常或未触发 ended 时强制收尾。</summary>
    Private SplashVideoWatchdog As Windows.Threading.DispatcherTimer = Nothing
    ''' <summary>彩蛋视频播到第几秒时揭示主页。</summary>
    Private Const SplashVideoRevealSecond As Double = 2.0
    ''' <summary>彩蛋视频结束前多少秒开始淡出。</summary>
    Private Const SplashVideoFadeOutSeconds As Double = 0.5
    ''' <summary>国庆动画：绛红渐变停留多久再继续原版飞行动画（毫秒）。</summary>
    Private Const SplashNationalDayRedHoldMs As Integer = 2000
    ''' <summary>国庆开屏渐变由白过渡到绛红所需时间（毫秒）。</summary>
    Private Const SplashNationalDayFadeMs As Integer = 800
    ''' <summary>国庆开屏渐变各停靠点，用于做「白 → 绛红」的颜色插值。</summary>
    Private SplashNationalStops As GradientStop() = Nothing
    ''' <summary>彩蛋动画期间始终显示启动器图标，不切换成当前实例的图标。</summary>
    Private SplashKeepLauncherLogo As Boolean = False

    ''' <summary>开屏覆盖层是否正在播放（动画结束后为 False）。</summary>
    Private SplashIsActive As Boolean = False    ''' <summary>开屏覆盖层是否正在播放（供页面判断是否需要让出/推迟自己的入场动画）。</summary>
    Public ReadOnly Property SplashPlaying As Boolean
        Get
            Return SplashIsActive
        End Get
    End Property

    ''' <summary>开屏动画起飞阶段等待主页构建的重试次数。</summary>
    Private SplashFlightRetryCount As Integer = 0

    ''' <summary>
    ''' 主页苏醒启动动画（简约）：窗口从无淡入为纯白界面，开屏卡片以高分辨率启动器图标轻柔淡入并轻微放大；
    ''' 起飞后短时间内图标与当前实例的图标交叉淡化（消失与浮现同时进行），卡片以平滑直线滑入 Hero 实例图标的实时位置，
    ''' 同时纯白底层淡出、主页内容与标题栏导航栏自然淡入；落位后与真实图标交叉淡化交接，
    ''' 动画结束的最后一帧即原生主页。
    ''' 全程基于真实 UI 元素，目标位置在起飞瞬间实时测量，不受窗口缩放与 DPI 影响。
    ''' 时序以「窗口淡入」为起点安排（见 FormMain_ContentRendered），保证任何时刻都没有重活落在动画中间。
    ''' </summary>
    Private Sub StartSplashAnimation()
        If IsSplashPlayed Then Return
        IsSplashPlayed = True
        Try
            '被快捷方式强制指定时，即使设置里关掉了启动动画也要播放（方便随时预览）
            Dim IsForced As Boolean = ModSplashEvent.ForcedType IsNot Nothing
            Dim SplashEnabled As Boolean = Settings.Get(Of Boolean)("UiLauncherSplash") OrElse IsForced
            '特殊苏醒动画（春节 / 国庆 / 彩蛋）：
            '快捷方式参数可强制指定（-spring / -national / -egg），否则按日期与概率自动判定。
            Try
                Dim Special = ModSplashEvent.Resolve()
                If Special <> ModSplashEvent.SpecialSplashTypes.None Then
                    Logger.Info($"本次启动使用特殊苏醒动画：{ModSplashEvent.GetTypeName(Special)}")
                    If SplashEnabled Then
                        '返回 True 表示该动画已完全接管；返回 False 表示先按普通流程走（彩蛋就是这种）
                        Select Case Special
                            Case ModSplashEvent.SpecialSplashTypes.SpringFestival
                                If StartSpringFestivalSplash() Then Return
                            Case ModSplashEvent.SpecialSplashTypes.NationalDay
                                If StartNationalDaySplash() Then Return
                            Case ModSplashEvent.SpecialSplashTypes.EasterEgg
                                If StartEasterEggSplash() Then Return
                        End Select
                    End If
                End If
            Catch ex As Exception
                Logger.Warn(ex, "特殊苏醒动画判定失败，将使用普通动画")
                SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.None
            End Try
            If Not SplashEnabled Then
                '没有开屏动画：改用「白色底层淡出」让启动器页面从无到有浮现（不浮现卡片、不做飞行动画）
                StartPlainReveal()
                Return
            End If
            If PanSplash Is Nothing OrElse PanForm.ActualWidth < 200 Then Return '布局异常时兜底
            SplashIsActive = True
            StartSplashWatchdog()
            '卡片占位图：这样窗口一淡入就能看到卡片，不必对着纯白界面等主页构建完；
            '主页就绪后由 SplashSyncInstanceIcon → SplashSwapIconFade 交叉淡化换成当前实例图标。
            '「打开启动器时显示 缘启 图标」开着时，卡片也用启动器图标（和前面那张系统开屏图一致，观感连贯）；
            '关掉时用 Minecraft 标题图，避免一张缘启图标凭空出现在白底上。
            If String.IsNullOrEmpty(ImgSplashInstance.Source) Then
                ImgSplashInstance.Source = If(Settings.Get(Of Boolean)("UiLauncherLogo"),
                                              PathImage & "SplashIcon.png",
                                              PathImage & "SplashMinecraft.png")
            End If
            '覆盖层可见；标题栏与导航栏暂隐
            PanSplash.Visibility = Visibility.Visible
            SplashBlock.Opacity = 0
            PanTitle.Opacity = 0
            PanNavRail.Opacity = 0
            PanExtraButtons.Opacity = 0
            '主页与背景不参与淡入：它们本来就被纯白覆盖层挡着，逐帧改整页透明度会让页面每帧重排重绘
            '（掉帧的主要来源之一）；这里直接置为最终值，交给白色底层一次性淡出揭示。
            PanMain.Opacity = 1
            PanMain.IsHitTestVisible = False
            ImgBack.Opacity = Settings.Get(Of Integer)("UiBackgroundOpacity") / 1000
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.ImgInstanceLogo.Opacity = 0 '实例图标先隐藏，等待卡片交接
            '这里不再自己排时序：卡片浮现与主页构建都挂在窗口淡入动画上（FormMain_ContentRendered），
            '以免构建耗时落在淡入/浮现动画中间造成掉帧。
        Catch ex As Exception
            Logger.Warn(ex, "启动动画执行失败，直接显示主页")
            SplashFinishInstant()
        End Try
    End Sub

    ''' <summary>让开屏卡片浮现并安排「揭示主页」。可安全重入：只有第一次调用生效。</summary>
    Private Sub SplashShowCard()
        If SplashCardShown OrElse Not SplashIsActive Then Return
        SplashCardShown = True
        Try
            If String.IsNullOrEmpty(ImgSplashInstance.Source) Then SplashSyncInstanceIcon() '兜底时至少放上当前实例图标
            If String.IsNullOrEmpty(ImgSplashInstance.Source) Then
                SplashFinishInstant() '连兜底图都取不到，直接显示主页
                Return
            End If
            AniStart({
                AaOpacity(SplashBlock, 1, 300, 0, New AniEaseOutFluent),
                AaDouble(SplashBlockScale, ScaleTransform.ScaleXProperty, 1 - SplashBlockScale.ScaleX, 300, 0, New AniEaseOutFluent),
                AaDouble(SplashBlockScale, ScaleTransform.ScaleYProperty, 1 - SplashBlockScale.ScaleY, 300, 0, New AniEaseOutFluent),
                AaCode(AddressOf StartSplashSettleWatch, 460) '浮现后停一下：主页构建（520ms 触发）正好落在这段静止停留里
            }, "Form Splash Card")
        Catch ex As Exception
            Logger.Warn(ex, "开屏卡片浮现失败，直接显示主页")
            SplashFinishInstant()
        End Try
    End Sub

    ''' <summary>开屏「等主页稳定」的检查计时器（100ms 一次，按真实时间走）。</summary>
    Private _SplashSettleTimer As Windows.Threading.DispatcherTimer = Nothing
    ''' <summary>开始等待的时间戳：超时按时间算，不再按次数算。</summary>
    Private _SplashSettleStartTick As Long = 0
    ''' <summary>连续稳定次数：连续两次检查都稳定才揭示。</summary>
    Private _SplashSettleStableCount As Integer = 0

    ''' <summary>
    ''' 主页是否已经「安静」下来：构建完成、Hero 图标完成布局、实例列表已就绪、页面自己的延迟刷新已跑完。
    ''' 只有安静下来才允许揭开白底 —— 否则用户会看到主页在卡顿中露出来。
    ''' </summary>
    Private Function IsHomeSettled() As Boolean
        If Not SplashHomeReady OrElse FrmLaunchLeft Is Nothing Then Return False
        Dim HeroImg As FrameworkElement = FrmLaunchLeft.ImgInstanceLogo
        If HeroImg Is Nothing OrElse Not HeroImg.IsArrangeValid Then Return False
        '实例列表正在加载时图标与文案还会变，卡片落点会漂（Waiting/已结束都算可用，避免永远等不到）
        If McInstanceListLoader IsNot Nothing AndAlso McInstanceListLoader.State = LoadState.Loading Then Return False
        '主页自身的延迟刷新还在跑
        If AniIsRun("Launch Left Loaded Refresh") Then Return False
        Return True
    End Function

    ''' <summary>
    ''' 开始等主页稳定。
    ''' <para/>以前是在动画回调里再 AniStart 一个 80ms 的「过会儿再查」，而动画组在遍历中被重建
    ''' 会让这段延迟被同一帧吃掉：30 次预算在几帧之内就烧完，于是白底揭开时主页其实还没稳。
    ''' 现在改成独立计时器按真实时间检查，超时也按时间算（2.5 秒）。
    ''' </summary>
    Private Sub StartSplashSettleWatch()
        Try
            If Not SplashIsActive Then Return
            _SplashSettleStartTick = GetTimeMs()
            _SplashSettleStableCount = 0
            If _SplashSettleTimer Is Nothing Then
                _SplashSettleTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(100)}
                AddHandler _SplashSettleTimer.Tick, Sub() SplashSettleCheck()
            End If
            _SplashSettleTimer.Stop()
            _SplashSettleTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "开始等待主页稳定失败")
        End Try
    End Sub

    ''' <summary>停止等待（揭示完成、强制收尾、页面被替换时调用）。</summary>
    Private Sub StopSplashSettleWatch()
        Try
            If _SplashSettleTimer IsNot Nothing Then _SplashSettleTimer.Stop()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>每 100ms 检查一次主页是否稳定，稳定后揭示。</summary>
    Private Sub SplashSettleCheck()
        Try
            If Not SplashIsActive Then
                StopSplashSettleWatch()
                Return
            End If
            If IsHomeSettled() Then
                _SplashSettleStableCount += 1
                If _SplashSettleStableCount < 2 Then Return '连续两次都稳定（约 200ms）再揭示
                StopSplashSettleWatch()
                SplashDoReveal()
                Return
            End If
            _SplashSettleStableCount = 0
            If GetTimeMs() - _SplashSettleStartTick <= 2500 Then Return
            '等太久就不要再拖了：主页只要能测量就直接揭示+起飞（宁可露一点，也不要不播动画）
            StopSplashSettleWatch()
            If Not SplashHomeReady OrElse FrmLaunchLeft Is Nothing OrElse FrmLaunchLeft.ImgInstanceLogo Is Nothing OrElse Not FrmLaunchLeft.ImgInstanceLogo.IsArrangeValid Then
                Logger.Warn("开屏动画等待主页就绪超时，直接显示主页")
                SplashFinishInstant()
                Return
            End If
            Logger.Warn("开屏动画等待主页稳定超时，提前揭示")
            SplashDoReveal()
        Catch ex As Exception
            Logger.Error(ex, "开屏稳定检查失败")
            StopSplashSettleWatch()
        End Try
    End Sub

    ''' <summary>
    ''' 揭示主页：白色底层淡出、标题栏与导航栏归位、主页模块依次出场。
    ''' 关键在于「全部放在起飞之前」：整屏半透明白底每帧都会让整个窗口重绘，
    ''' 若和卡片的位移叠在一起，飞行必然掉帧；先揭示完再起飞，飞行阶段窗口里就只有
    ''' 卡片这一小块（已转位图缓存）在变化，帧率才稳。
    ''' </summary>
    Private Sub SplashDoReveal()
        If Not SplashIsActive Then Return
        '彩蛋动画：图标已经弹出来了，这里改为播放视频（不再飞向主页）
        If SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.EasterEgg Then
            _SplashPlayedSpecial = ModSplashEvent.SpecialSplashTypes.EasterEgg
            SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.None
            SplashBeginEasterEggVideo()
            Return
        End If
        '国庆动画：图标已经弹出来了，先把白底渐变成红色，再继续原版飞行动画
        If SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.NationalDay Then
            _SplashPlayedSpecial = ModSplashEvent.SpecialSplashTypes.NationalDay
            SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.None
            SplashFadeToFestival("国庆", {CType(PaletteRedDark, Color), CType(PaletteRedDark2, Color),
                                         CType(PaletteRedDeep, Color), CType(PaletteRedMain, Color)})
            Return
        End If
        '春节动画：同样的流程，目标色换成更暖更亮的灯火红
        If SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.SpringFestival Then
            _SplashPlayedSpecial = ModSplashEvent.SpecialSplashTypes.SpringFestival
            SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.None
            SplashFadeToFestival("春节", {CType(PaletteSpringDark, Color), CType(PaletteSpringDark2, Color),
                                         CType(PaletteSpringRed, Color), CType(PaletteSpringRed2, Color)})
            Return
        End If
        '加载完成后短暂停留 0.7s 再开始（这段时间白底挡住一切，构建/刷新的掉帧都看不见），
        '随后「图标移动」与「主页逐渐显示」同时开始
        AniStart(AaCode(AddressOf SplashBeginFlight, 700), "Form Splash Reveal")
    End Sub

    ''' <summary>让开屏图形与主页当前实例的图标保持同源（实例列表异步加载后也会随之更新）。</summary>
    ''' <param name="ShowCard">主页已经确定当前实例图标时传 True：同步图标后立刻让卡片浮现。</param>
    Public Sub SplashSyncInstanceIcon(Optional ShowCard As Boolean = False)
        Try
            If PanSplash Is Nothing OrElse PanSplash.Visibility <> Visibility.Visible Then Return
            '彩蛋动画固定显示启动器图标，不切换成当前实例的图标
            If SplashKeepLauncherLogo Then
                If ShowCard AndAlso Not SplashCardShown Then SplashShowCard()
                Return
            End If
            Dim HeroSource As String = FrmLaunchLeft?.ImgInstanceLogo?.Source
            '只有确实是「实例图标」时才替换开屏卡片上的图；占位图（启动器图标 / Minecraft 标题图）不覆盖
            If Not String.IsNullOrEmpty(HeroSource) AndAlso Not IsSplashPlaceholder(HeroSource) AndAlso
               HeroSource <> ImgSplashInstance.Source Then
                If SplashBlock.Opacity > 0.05 Then
                    '卡片已经可见：用交叉淡化换图，避免图标突然跳变
                    SplashSwapIconFade()
                Else
                    '卡片尚未浮现：直接换源，随后淡入的就是新图标
                    ImgSplashInstance.Source = HeroSource
                    If SplashIconSwapTick = 0 Then SplashIconSwapTick = GetTimeMs()
                End If
            End If
            If ShowCard AndAlso Not IsSplashPlaceholder(HeroSource) Then SplashShowCard()
        Catch ex As Exception
            Logger.Warn(ex, "同步开屏实例图标失败")
        End Try
    End Sub

    ''' <summary>是否为「还没确定实例图标」时的占位图（启动器图标 / 开屏用的 Minecraft 标题图）。</summary>
    Private Function IsSplashPlaceholder(Source As String) As Boolean
        If String.IsNullOrEmpty(Source) Then Return True
        Dim S As String = Source.Replace("\"c, "/"c).ToLowerInvariant()
        Return S.EndsWith("/images/splashicon.png") OrElse S.EndsWith("/images/splashminecraft.png")
    End Function

    ''' <summary>移动过程中：卡片图标双层同步交叉淡化——启动器图标淡出的同时实例图标浮现，随后双层归位。</summary>
    Private Sub SplashSwapIconFade()
        Try
            If PanSplash Is Nothing OrElse PanSplash.Visibility <> Visibility.Visible Then Return
            If AniIsRun("Form Splash Icon") Then Return '上一次交叉淡化还没结束，避免叠加
            Dim HeroSource As String = FrmLaunchLeft.ImgInstanceLogo?.Source
            If String.IsNullOrEmpty(HeroSource) OrElse HeroSource = ImgSplashInstance.Source Then Return
            If SplashIconSwapTick = 0 Then SplashIconSwapTick = GetTimeMs()
            ImgSplashInstanceNext.Source = HeroSource
            ImgSplashInstanceNext.Opacity = 0
            AniStart({
                AaOpacity(ImgSplashInstanceNext, 1 - ImgSplashInstanceNext.Opacity, 260, , New AniEaseOutFluent),
                AaOpacity(ImgSplashInstance, -ImgSplashInstance.Opacity, 260, , New AniEaseOutFluent),
                AaCode(
                Sub()
                    ImgSplashInstance.Source = HeroSource '上层已完全浮现，将底层同步为新图标并复位双层
                    ImgSplashInstance.Opacity = 1
                    ImgSplashInstanceNext.Opacity = 0
                End Sub, 270)
            }, "Form Splash Icon")
        Catch ex As Exception
            Logger.Warn(ex, "开屏图标渐变切换失败")
        End Try
    End Sub

    ''' <summary>
    ''' 衔接阶段：实时测量 Hero 实例图标位置，让卡片以平滑直线滑入并缩放至图标尺寸；
    ''' 同时主页淡入苏醒，并在移动开始后的短时间内将卡片图标渐变为当前实例的图标。
    ''' 落位后与真实图标交叉淡化，随后折叠覆盖层。
    ''' </summary>
    Private Sub SplashBeginFlight()
        If Not SplashIsActive Then Return
        '页面已经在开屏期间被切走了：没有落点可飞，直接收掉开屏，别让卡片飞向一个已经不在树上的图标
        If FrmLaunchLeft Is Nothing OrElse Not FrmLaunchLeft.IsVisible Then
            Logger.Trace("开屏飞行前页面已切换，直接收尾")
            SplashFinishInstant()
            Return
        End If
        '等主页构建完成并完成一次布局：只有量到 Hero 图标的实际尺寸才能算出落点，
        '否则会飞向错误位置（甚至原地不动）。IsArrangeValid 保证不是「刚挂载、还没排版」的中间态。
        Dim HeroImg As FrameworkElement = Nothing
        If FrmLaunchLeft IsNot Nothing Then HeroImg = FrmLaunchLeft.ImgInstanceLogo
        If HeroImg Is Nothing OrElse Not HeroImg.IsArrangeValid OrElse HeroImg.ActualWidth <= 4 Then
            '主页尚未构建完成（构建被排在了卡片停留期）：稍后重试；持续不可用则立即结束动画保证主页可用
            SplashFlightRetryCount += 1
            If SplashFlightRetryCount > 40 Then
                Logger.Warn("开屏动画等待主页构建超时，直接显示主页")
                SplashFinishInstant()
            Else
                AniStart(AaCode(AddressOf SplashBeginFlight, 80), "Form Splash Retry")
            End If
            Return
        End If
        SplashFlightRetryCount = 0
        Try
            '落点必须是 Hero 图标的静态位置：先强制走完一次布局/动画合成，避免量到出场动画中途的位移
            PanForm.UpdateLayout()
            Dim BlockCenter As Point = SplashBlock.TransformToAncestor(PanForm).Transform(New Point(SplashBlock.ActualWidth / 2, SplashBlock.ActualHeight / 2))
            Dim HeroCenter As Point = HeroImg.TransformToAncestor(PanForm).Transform(New Point(HeroImg.ActualWidth / 2, HeroImg.ActualHeight / 2))
            Dim HeroSize As Double = HeroImg.ActualWidth
            Dim BlockDelta As New Vector(HeroCenter.X - BlockCenter.X, HeroCenter.Y - BlockCenter.Y)
            Dim BlockScale As Double = Math.Max(0.2, HeroSize / SplashBlock.ActualWidth)
            '沿二次贝塞尔曲线飞行（控制点垂直偏移 10% 距离），以连续缓动驱动：缓起 → 滑行 → 轻落；缩放先行到位
            Dim CtrlX As Double = BlockDelta.X / 2 - BlockDelta.Y * 0.1
            Dim CtrlY As Double = BlockDelta.Y / 2 + BlockDelta.X * 0.1
            Dim FlightProg As Double = 0
            '飞行期间把卡片转成位图缓存：位移/缩放交给合成器，不必每帧重绘圆角、描边与投影
            '（位图缓存会把超出元素边界的投影裁成硬边方形，所以飞行时先把投影去掉——此刻在快速移动，看不出来）
            SplashBlock.Effect = Nothing
            SplashBlock.CacheMode = New BitmapCache(RenderAtScale:=2)
            '此时主页已就绪并静置 0.7 秒：起飞与「主页逐渐显示」同时开始
            '（白色底层淡出、标题栏/导航栏归位、模块依次出场；Hero 不参与模块出场，落点保持不动）
            Dim ShowModules As ThreadStart = AddressOf FrmLaunchLeft.PlayDeferredModulesEnter
            SplashFlightStarted = True '从这里开始"图标在飞"：被切页面等打断时要把卡片收掉
            If SplashIconSwapTick > 0 Then Logger.Trace($"开屏：卡片图标切成实例图标 → 开始移动，间隔 {GetTimeMs() - SplashIconSwapTick} ms")
            '国庆的绛红渐变层必须跟白底一起淡出，否则会一直盖住主页直到图标飞完
            AniStart({
                AaCode(AddressOf SplashSwapIconFade, 20),
                AaOpacity(RectSplashWhite, -RectSplashWhite.Opacity, 460, 40, New AniEaseOutFluent),
                AaOpacity(RectSplashNational, -RectSplashNational.Opacity, 460, 40, New AniEaseOutFluent),
                AaOpacity(RectSplashTexture, -RectSplashTexture.Opacity, 460, 40, New AniEaseOutFluent),
                AaOpacity(PanTitle, 1 - PanTitle.Opacity, 300, 80, New AniEaseOutFluent),
                AaOpacity(PanNavRail, 1 - PanNavRail.Opacity, 300, 80, New AniEaseOutFluent),
                AaOpacity(PanExtraButtons, 1 - PanExtraButtons.Opacity, 300, 80, New AniEaseOutFluent),
                AaCode(Sub() PanMain.IsHitTestVisible = True, 40),
                AaCode(ShowModules, 140),
                AaDouble(
                Sub(i)
                    FlightProg += i
                    Dim t As Double = FlightProg.Clamp(0, 1)
                    Dim Inv = 1 - t
                    '落点每帧重新取一次：飞行途中滚动页面时，图标会跟着目标一起移，不会掉在原地
                    Dim DeltaX As Double = BlockDelta.X
                    Dim DeltaY As Double = BlockDelta.Y
                    Dim CtrlNowX As Double = CtrlX
                    Dim CtrlNowY As Double = CtrlY
                    Try
                        If HeroImg IsNot Nothing AndAlso HeroImg.IsArrangeValid AndAlso PanForm IsNot Nothing Then
                            Dim NowPoint As Point = HeroImg.TransformToAncestor(PanForm).Transform(New Point(HeroImg.ActualWidth / 2, HeroImg.ActualHeight / 2))
                            DeltaX = NowPoint.X - BlockCenter.X
                            DeltaY = NowPoint.Y - BlockCenter.Y
                            CtrlNowX = DeltaX / 2 - DeltaY * 0.1
                            CtrlNowY = DeltaY / 2 + DeltaX * 0.1
                        End If
                    Catch ex As Exception
                    End Try
                    SplashBlockPos.X = 2 * Inv * t * CtrlNowX + t * t * DeltaX
                    SplashBlockPos.Y = 2 * Inv * t * CtrlNowY + t * t * DeltaY
                End Sub, 1, 880, 0, New AniEaseSplashGlide),
                AaDouble(SplashBlockScale, ScaleTransform.ScaleXProperty, BlockScale - SplashBlockScale.ScaleX, 720, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaDouble(SplashBlockScale, ScaleTransform.ScaleYProperty, BlockScale - SplashBlockScale.ScaleY, 720, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                AaCode(AddressOf SplashHandoverToHeroIcon, 880),
                AaCode(AddressOf SplashFinishAfterHandover, 890)
            }, "Form Splash Move")
        Catch ex As Exception
            Logger.Warn(ex, "启动动画飞行阶段失败")
            SplashFinishInstant()
        End Try
    End Sub

    ''' <summary>
    ''' 飞行到位的瞬间做交接：点亮首页真实图标、把开屏卡片撤掉。
    ''' <para/>交接点是 880ms，此刻卡片的落点与缩放都已到位（落点直接量自 ImgInstanceLogo 本身），
    ''' 所以两者完全重合，切换没有跳变。
    ''' <para/>在此之前是「卡片再淡出 200ms、真实图标同时淡入」，那 200ms 里卡片仍悬在半空；
    ''' 此时切页面，首页整体缩小退场而卡片不动，就会出现割裂。
    ''' 交接之后屏幕上只剩首页自己的图标，首页怎么缩、怎么移、怎么淡，它都跟着走。
    ''' </summary>
    Private Sub SplashHandoverToHeroIcon()
        Try
            If FrmLaunchLeft IsNot Nothing AndAlso FrmLaunchLeft.ImgInstanceLogo IsNot Nothing Then
                FrmLaunchLeft.ImgInstanceLogo.Opacity = 1
            End If
            If SplashBlock IsNot Nothing Then SplashBlock.Opacity = 0
        Catch ex As Exception
            Logger.Warn(ex, "开屏交接失败")
        End Try
    End Sub

    ''' <summary>交接完成后收掉开屏覆盖层，并补上被推迟的界面刷新。</summary>
    Private Sub SplashFinishAfterHandover()
        Try
            If PanSplash IsNot Nothing Then PanSplash.Visibility = Visibility.Collapsed
            If SplashBlock IsNot Nothing Then SplashBlock.CacheMode = Nothing '撤掉位图缓存，恢复正常矢量渲染
            SplashIsActive = False
            '交接完成后就不再有「飞行中的卡片」了：此后切页面不需要再收它
            SplashFlightStarted = False
            Logger.Trace("启动动画完成")
            '开屏结束后再补背景图/标题栏/音乐等刷新：此时画面静止，短暂停顿不参与任何动画
            AniStart(AaCode(AddressOf DeferredHomeInitLate, 200), "Form Splash After")
        Catch ex As Exception
            Logger.Warn(ex, "开屏收尾失败")
        End Try
    End Sub

    ''' <summary>开屏图标是否已进入「飞行」阶段（此后被打断就需要把卡片收掉）。</summary>
    Private SplashFlightStarted As Boolean = False
    ''' <summary>开屏卡片图标切成「当前实例图标」的时间点（GetTimeMs），用于测量到起飞的间隔。</summary>
    Private SplashIconSwapTick As Long = 0
    ''' <summary>执行过「打断收尾」就不再重复进入。</summary>
    Private SplashAborting As Boolean = False

    ''' <summary>
    ''' 保险：开屏图标飞行途中被外部打断（切换页面、动画被清掉、异常等）时，
    ''' 先让卡片与白底快速淡出（而不是硬切成主页），再走兜底恢复界面状态，
    ''' 避免卡片悬在半空、或 SplashIsActive 一直为 True 卡住后续动画。
    ''' </summary>
    Public Sub AbortSplashFlight(Optional Reason As String = "")
        If SplashAborting Then Return
        Try
            '飞行没开始（还在卡片停留期）就不处理：这时候切页面是动画之前的事
            If Not SplashIsActive AndAlso Not SplashFlightStarted Then Return
            SplashAborting = True
            Logger.Trace($"开屏动画被打断（{Reason}），淡出卡片并恢复界面")
            AniStop("Form Splash Move")
            AniStop("Form Splash Card")
            AniStop("Form Splash Icon")
            AniStop("Form Splash Reveal")
            AniStop("Form Splash Retry")
            AniStop("Form Plain Reveal")
            AniStop("Form Plain Reveal Prep")
            Dim NeedFade As Boolean = SplashBlock IsNot Nothing AndAlso SplashBlock.Opacity > 0.01
            If NeedFade Then
                '打断时让卡片「跟着首页一起退场」：不是给它补一个原地缩小的动画，
                '而是把卡片当成首页里的一层——每帧把它摆到首页坐标系里该在的位置上。
                '
                '原因：SplashBlock 在 PanSplash 里，是窗口级覆盖层、与 PanMain 平级，
                '首页退场（MyPageLeft.TriggerHideAnimation 把整页缩到 0.95 再淡出）时它完全不受影响。
                '首页那次退场同时包含缩放、位移和淡出，缩放中心还是左页中心而不是图标中心，
                '所以任何"照着写一遍"的固定动画都对不齐；只有逐帧跟着首页自己的变换才跟得住。
                '跟随细节见 StartSplashFollowHome。
                Dim CanFollow As Boolean = SplashBlock IsNot Nothing AndAlso FrmLaunchLeft IsNot Nothing AndAlso SplashFlightStarted

                Dim Anims As New List(Of AniData)
                If CanFollow Then
                    '跟随期间卡片不再自己做位移/缩放/透明度：全部由首页决定，
                    '否则两套动画会互相打架（卡片的旧飞行值还在继续累加）。
                    '用合成器逐帧回调而不是限时动画：首页退场的实际时长不确定，
                    '限时动画一结束就跟丢，卡片会停在半路。
                    StartSplashFollowHome()
                    '白底（以及节日底色）照常快速淡出，把下面的新页面露出来
                    Anims.Add(AaOpacity(RectSplashWhite, -RectSplashWhite.Opacity, 170, , New AniEaseInFluent))
                    Anims.Add(AaOpacity(RectSplashNational, -RectSplashNational.Opacity, 170, , New AniEaseInFluent))
                    Anims.Add(AaOpacity(RectSplashTexture, -RectSplashTexture.Opacity, 170, , New AniEaseInFluent))
                    '收尾给到 260ms：首页退场是 110ms 缩放 + 80ms 淡出，留足余量，
                    '免得卡片在首页还没收完时就被硬切掉。
                    Anims.Add(AaCode(AddressOf EndSplashAbort, 260, True))
                Else
                    '拿不到真实图标（异常兜底）：退回简单淡出
                    Anims.Add(AaOpacity(SplashBlock, -SplashBlock.Opacity, 130, , New AniEaseInFluent))
                    Anims.Add(AaOpacity(RectSplashWhite, -RectSplashWhite.Opacity, 170, , New AniEaseInFluent))
                    Anims.Add(AaCode(AddressOf EndSplashAbort, 180, True))
                End If
                AniStart(Anims.ToArray(), "Form Splash Abort", True)
            Else
                EndSplashAbort()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "打断开屏动画失败")
            SplashAborting = False
            SplashFinishInstant()
        End Try
    End Sub

    '===============================
    '  开屏被打断：卡片跟着首页一起退场
    '===============================

    ''' <summary>是否正在让开屏卡片跟随首页退场。</summary>
    Private SplashFollowing As Boolean = False
    ''' <summary>跟随起始时间（GetTimeMs）。</summary>
    Private SplashFollowStartTick As Long = 0
    ''' <summary>打断瞬间卡片的缩放、透明度与中心（窗口坐标）。</summary>
    Private SplashFollowStartScale As Double = 1
    Private SplashFollowStartOpacity As Double = 1
    Private SplashFollowStartCenter As Point
    ''' <summary>打断瞬间首页的缩放：卡片缩放换算到「首页局部坐标」要除它。</summary>
    Private SplashFollowStartPageScale As Double = 1
    ''' <summary>卡片中心在首页局部坐标里的锚点（打断瞬间）与首页真实图标的锚点（终点）。</summary>
    Private SplashFollowAnchor As Point
    Private SplashFollowHeroAnchor As Point
    Private SplashFollowHasAnchor As Boolean = False
    Private SplashFollowHasHero As Boolean = False
    ''' <summary>首页真实图标在首页局部坐标里的缩放比：卡片滑到位时的尺寸。</summary>
    Private SplashFollowHeroScale As Double = 0
    ''' <summary>卡片透明度只减不增：页面被换掉后新页面是不透明的，不能把卡片又点亮。</summary>
    Private SplashFollowLastOpacity As Double = 1
    ''' <summary>锚点滑到首页图标位置的时长（与首页退场约 110ms 同量级）。</summary>
    Private Const SplashFollowAnchorMs As Double = 150
    ''' <summary>跟随兜底时长：超过就交给打断收尾，避免异常时卡片一直挂着。</summary>
    Private Const SplashFollowMaxMs As Double = 420

    ''' <summary>
    ''' 挂上合成器逐帧回调，让卡片跟着首页一起退场（缩放 + 位移 + 淡出，缺一不可）。
    ''' <para/>做法：把卡片当成首页里的一层——记下打断瞬间「卡片中心」在首页局部坐标里的锚点，
    ''' 之后每帧都用首页自己的变换（TransformToAncestor）把它映射回窗口坐标。
    ''' 于是首页怎么缩、怎么平移、祖先层怎么动，卡片都跟着一起动；透明度直接取首页的可见度。
    ''' <para/>另外锚点会朝首页真实图标（ImgInstanceLogo）的位置滑过去，尺寸也一起插值：
    ''' 打断瞬间还在半空的图标会继续"飞回家"，而不是原地缩掉，也不会有瞬移。
    ''' </summary>
    Private Sub StartSplashFollowHome()
        If SplashFollowing Then Return
        Try
            If SplashBlock Is Nothing OrElse SplashBlockScale Is Nothing OrElse SplashBlockPos Is Nothing Then Return
            If FrmLaunchLeft Is Nothing OrElse PanForm Is Nothing Then Return
            If FrmLaunchLeft.ActualWidth <= 0.5 OrElse FrmLaunchLeft.ActualHeight <= 0.5 Then Return

            SplashFollowStartTick = GetTimeMs()
            SplashFollowStartScale = If(SplashBlockScale.ScaleX > 0.001, SplashBlockScale.ScaleX, 1)
            SplashFollowStartOpacity = SplashBlock.Opacity
            SplashFollowLastOpacity = SplashFollowStartOpacity
            SplashFollowStartCenter = SplashBlock.TransformToAncestor(PanForm).Transform(
                New Point(SplashBlock.ActualWidth / 2, SplashBlock.ActualHeight / 2))
            SplashFollowStartPageScale = SplashFollowPageScale()

            '卡片中心 → 首页局部坐标：这张"车票"决定卡片在页面里坐在哪个位置
            SplashFollowHasAnchor = False
            Dim ToPage As GeneralTransform = PanForm.TransformToDescendant(FrmLaunchLeft)
            If ToPage IsNot Nothing Then
                SplashFollowAnchor = ToPage.Transform(SplashFollowStartCenter)
                SplashFollowHasAnchor = True
            End If

            '首页真实图标的锚点与尺寸：卡片最后滑到这里、缩到这个大小
            SplashFollowHasHero = False
            SplashFollowHeroScale = 0
            Try
                Dim HeroIcon = FrmLaunchLeft.ImgInstanceLogo
                If HeroIcon IsNot Nothing AndAlso HeroIcon.IsArrangeValid AndAlso HeroIcon.ActualWidth > 0.5 AndAlso ToPage IsNot Nothing Then
                    SplashFollowHeroAnchor = ToPage.Transform(HeroIcon.TransformToAncestor(PanForm).Transform(
                        New Point(HeroIcon.ActualWidth / 2, HeroIcon.ActualHeight / 2)))
                    Dim BaseW As Double = SplashBlock.Width
                    If Double.IsNaN(BaseW) OrElse BaseW <= 0.5 Then BaseW = 104
                    SplashFollowHeroScale = HeroIcon.ActualWidth / BaseW
                    SplashFollowHasHero = True
                End If
            Catch ex As Exception
            End Try

            SplashFollowing = True
            AddHandler System.Windows.Media.CompositionTarget.Rendering, AddressOf SplashFollowHomeFrame
        Catch ex As Exception
            SplashFollowing = False
            Logger.Warn(ex, "启动开屏跟随失败")
        End Try
    End Sub

    ''' <summary>摘掉逐帧跟随。</summary>
    Private Sub StopSplashFollowHero()
        If Not SplashFollowing Then Return
        SplashFollowing = False
        Try
            RemoveHandler System.Windows.Media.CompositionTarget.Rendering, AddressOf SplashFollowHomeFrame
        Catch ex As Exception
        End Try
    End Sub

    Private Sub SplashFollowHomeFrame(sender As Object, e As EventArgs)
        If Not SplashFollowing Then Return
        Try
            If SplashBlock Is Nothing Then
                StopSplashFollowHero()
                Return
            End If
            '首页已经被换掉、或跟随超时：跟随到此为止（此刻卡片基本已经看不见了，收尾交给 EndSplashAbort）
            If FrmLaunchLeft Is Nothing OrElse Not FrmLaunchLeft.IsVisible OrElse
               GetTimeMs() - SplashFollowStartTick > SplashFollowMaxMs Then
                StopSplashFollowHero()
                Return
            End If
            SplashFollowHomeStep()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 逐帧把卡片摆到「首页坐标系里它该在的位置」：锚点在首页局部坐标里从打断位置滑到图标位置，
    ''' 每帧再用首页当前的变换映射回窗口坐标，所以卡片会跟着首页一起缩小、一起平移、一起淡出。
    ''' </summary>
    Private Sub SplashFollowHomeStep()
        Try
            If SplashBlock Is Nothing OrElse SplashBlockScale Is Nothing OrElse SplashBlockPos Is Nothing Then Return
            If FrmLaunchLeft Is Nothing OrElse PanForm Is Nothing Then Return

            Dim PageToForm As GeneralTransform = FrmLaunchLeft.TransformToAncestor(PanForm)
            If PageToForm Is Nothing Then Return

            '首页当前的缩放与可见度
            Dim PageScaleNow As Double = SplashFollowPageScale(PageToForm)
            Dim Elapsed As Double = GetTimeMs() - SplashFollowStartTick

            '锚点进度：0 → 1（缓出，先快后慢，像接着飞完最后一段）
            Dim K As Double = 0
            If SplashFollowHasHero Then K = New AniEaseOutFluent(AniEasePower.Middle).GetValue((Elapsed / SplashFollowAnchorMs).Clamp(0, 1))

            '目标中心
            Dim TargetCenter As Point
            If SplashFollowHasAnchor Then
                Dim Anchor As New Point(
                    SplashFollowAnchor.X + (SplashFollowHeroAnchor.X - SplashFollowAnchor.X) * K,
                    SplashFollowAnchor.Y + (SplashFollowHeroAnchor.Y - SplashFollowAnchor.Y) * K)
                TargetCenter = PageToForm.Transform(Anchor)
            Else
                '兜底：拿不到卡片在页面里的锚点时，绕首页中心按同一比例缩放（方向至少是对的）
                Dim Pivot As Point = PageToForm.Transform(New Point(FrmLaunchLeft.ActualWidth / 2, FrmLaunchLeft.ActualHeight / 2))
                TargetCenter = New Point(Pivot.X + (SplashFollowStartCenter.X - Pivot.X) * PageScaleNow,
                                         Pivot.Y + (SplashFollowStartCenter.Y - Pivot.Y) * PageScaleNow)
            End If

            '目标缩放：打断时的尺寸 ↔ 首页图标尺寸，再乘上首页当前的缩放
            Dim LocalScale As Double = SplashFollowStartScale / Math.Max(0.05, SplashFollowStartPageScale)
            If SplashFollowHasHero AndAlso SplashFollowHeroScale > 0.01 Then
                LocalScale = LocalScale + (SplashFollowHeroScale - LocalScale) * K
            End If
            Dim TargetScale As Double = Math.Max(0.02, LocalScale * PageScaleNow)

            '先改缩放（绕卡片中心，中心不动），再按中心差值补位移
            SplashBlockScale.ScaleX = TargetScale
            SplashBlockScale.ScaleY = TargetScale

            Dim NowCenter As Point = SplashBlock.TransformToAncestor(PanForm).Transform(
                New Point(SplashBlock.ActualWidth / 2, SplashBlock.ActualHeight / 2))
            SplashBlockPos.X += TargetCenter.X - NowCenter.X
            SplashBlockPos.Y += TargetCenter.Y - NowCenter.Y

            '透明度：首页淡出多少，卡片就淡多少；页面迟迟不淡（例如点了当前页）时自己收尾
            Dim SelfFade As Double = 1
            If Elapsed > 150 Then SelfFade = (1 - (Elapsed - 150) / 100).Clamp(0, 1)
            Dim Op As Double = SplashFollowStartOpacity * SplashFollowPageFade() * SelfFade
            If Op > SplashFollowLastOpacity Then Op = SplashFollowLastOpacity
            SplashFollowLastOpacity = Math.Max(0, Op)
            SplashBlock.Opacity = SplashFollowLastOpacity
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>首页当前的缩放系数（首页局部 → 窗口 的映射长度比）。</summary>
    Private Function SplashFollowPageScale(Optional PageToForm As GeneralTransform = Nothing) As Double
        Try
            If FrmLaunchLeft Is Nothing OrElse PanForm Is Nothing Then Return 1
            If PageToForm Is Nothing Then PageToForm = FrmLaunchLeft.TransformToAncestor(PanForm)
            If PageToForm Is Nothing Then Return 1
            Dim A As Point = PageToForm.Transform(New Point(0, 0))
            Dim B As Point = PageToForm.Transform(New Point(10, 0))
            Dim Len As Double = Math.Sqrt((B.X - A.X) ^ 2 + (B.Y - A.Y) ^ 2)
            If Len <= 0.05 Then Return 1
            Return Len / 10
        Catch ex As Exception
            Return 1
        End Try
    End Function

    ''' <summary>首页整体的可见度：首页自身与祖先层（PanMainLeft、PanMain…）透明度的乘积。</summary>
    Private Function SplashFollowPageFade() As Double
        Dim Fade As Double = 1
        Try
            Dim Cur As DependencyObject = FrmLaunchLeft
            Do While Cur IsNot Nothing
                If Cur Is PanForm Then Exit Do
                Dim Fe = TryCast(Cur, FrameworkElement)
                If Fe IsNot Nothing Then Fade *= Fe.Opacity.Clamp(0, 1)
                Dim V = TryCast(Cur, Visual)
                If V Is Nothing Then Exit Do
                Cur = VisualTreeHelper.GetParent(V)
            Loop
        Catch ex As Exception
        End Try
        Return Fade.Clamp(0, 1)
    End Function

    Private Sub EndSplashAbort()
        Try
            SplashAborting = False
            SplashFinishInstant()
        Catch ex As Exception
            Logger.Warn(ex, "开屏打断收尾失败")
        End Try
    End Sub

    '---- 开屏看门狗：任何未知原因导致开屏没结束，超时强制收尾 ----

    Private SplashWatchdog As Windows.Threading.DispatcherTimer = Nothing

    Private Sub StartSplashWatchdog(Optional Seconds As Double = 8)
        StopSplashWatchdog()
        Try
            Dim T As New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromSeconds(Seconds)}
            AddHandler T.Tick,
                Sub(s, e)
                    T.Stop()
                    If SplashIsActive Then
                        Logger.Warn("开屏动画超时未结束，强制恢复界面")
                        AbortSplashFlight("超时")
                    End If
                End Sub
            SplashWatchdog = T
            T.Start()
        Catch ex As Exception
            Logger.Warn(ex, "启动开屏看门狗失败")
        End Try
    End Sub

    Private Sub StopSplashWatchdog()
        Try
            If SplashWatchdog IsNot Nothing Then
                SplashWatchdog.Stop()
                SplashWatchdog = Nothing
            End If
        Catch ex As Exception
            Logger.Warn(ex, "停止开屏看门狗失败")
        End Try
    End Sub

    ''' <summary>立即结束启动动画并确保界面处于完整可用状态（异常与开关关闭时的兜底）。</summary>
    Private Sub SplashFinishInstant()
        Try
            AniStop("Form Splash")
            AniStop("Form Splash Card")
            AniStop("Form Splash Icon")
            AniStop("Form Splash Reveal")
            AniStop("Form Splash Move")
            AniStop("Form Splash Retry")
            AniStop("Form Plain Reveal")
            AniStop("Form Plain Reveal Prep")
            PlainRevealMode = False
            SplashFlightStarted = False
            SplashIconSwapTick = 0
            SplashAborting = False
            StopSplashFollowHero()
            StopSplashSettleWatch()
            StopSplashWatchdog()
            If PanSplash IsNot Nothing Then PanSplash.Visibility = Visibility.Collapsed
            If RectSplashTexture IsNot Nothing Then RectSplashTexture.Visibility = Visibility.Collapsed
            If SplashBlock IsNot Nothing Then SplashBlock.CacheMode = Nothing
            '打断飞行时卡片会跟着首页一起缩到 0.95，这里必须复位成初始的 0.9 并清掉位移，
            '否则同一进程内再次播放开屏（或异常兜底后）会带着上次的缩放和偏移出场。
            If SplashBlockScale IsNot Nothing Then
                SplashBlockScale.ScaleX = 0.9
                SplashBlockScale.ScaleY = 0.9
            End If
            If SplashBlockPos IsNot Nothing Then
                SplashBlockPos.X = 0
                SplashBlockPos.Y = 0
            End If
            If SplashBlock IsNot Nothing Then
                '飞行前会把投影摘掉（位图缓存会把阴影裁成硬边方形），这里恢复回来
                If SplashBlock.Effect Is Nothing Then
                    SplashBlock.Effect = New System.Windows.Media.Effects.DropShadowEffect With {
                        .Color = Colors.Black, .BlurRadius = 14, .ShadowDepth = 2,
                        .Direction = 270, .Opacity = 0.13,
                        .RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance}
                End If
                SplashBlock.Opacity = 0
            End If
            SplashIsActive = False
            LabTitleLogo.Opacity = 1
            PanTitle.Opacity = 1
            PanNavRail.Opacity = 1
            PanMain.Opacity = 1
            PanMain.IsHitTestVisible = True
            PanExtraButtons.Opacity = 1
            ImgBack.Opacity = Settings.Get(Of Integer)("UiBackgroundOpacity") / 1000
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.ImgInstanceLogo.Opacity = 1
            '兜底结束时也要补上被推迟的界面刷新，避免背景图/标题栏/音乐没初始化
            AniStart(AaCode(AddressOf DeferredHomeInitLate, 200), "Form Splash After")
        Catch ex As Exception
            Logger.Warn(ex, "启动动画兜底恢复失败")
        End Try
    End Sub

    '===============================
    '  无开屏动画时的「纯白揭示」
    '===============================

    ''' <summary>是否处于「无开屏动画」的纯白揭示流程（白底已铺上，等主页构建完再淡出）。</summary>
    Private PlainRevealMode As Boolean = False

    ''' <summary>
    ''' 关掉「主页苏醒动画」时的启动效果：
    ''' 用同一套白色覆盖层当幕布（但不浮现卡片、不飞行），等主页构建完成再让白底淡出，
    ''' 于是启动器页面是「从无到有」地渐变出现，而不是先露一个空壳再突然塞进内容。
    ''' 这里把 SplashIsActive 保持为 True，是为了让加载池等淡入结束再启动，避免和淡入抢 UI 线程。
    ''' </summary>
    Private Sub StartPlainReveal()
        Try
            If PanSplash Is Nothing OrElse PanForm.ActualWidth < 200 Then Return
            PlainRevealMode = True
            SplashIsActive = True
            StartSplashWatchdog()
            SplashCardShown = True '不要浮现开屏卡片
            SplashBlock.Opacity = 0
            RectSplashWhite.Opacity = 1
            PanSplash.Visibility = Visibility.Visible
            '标题栏/导航栏/附加按钮从无到有，跟着页面一起浮现
            PanTitle.Opacity = 0
            PanNavRail.Opacity = 0
            PanExtraButtons.Opacity = 0
            '页面本身直接置于最终值，由白底淡出完成"从无到有"（逐帧改整页透明度会每帧重排，反而卡）
            PanMain.Opacity = 1
            PanMain.IsHitTestVisible = False
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.ImgInstanceLogo.Opacity = 1
        Catch ex As Exception
            Logger.Warn(ex, "准备启动淡入失败")
            SplashFinishInstant()
        End Try
    End Sub

    ''' <summary>主页构建完成后：白色幕布淡出（页面从无到有），标题栏/导航栏一起淡入，随后播放主页模块入场动画。</summary>
    Private Sub PlainRevealNow()
        If Not PlainRevealMode Then Return
        PlainRevealMode = False
        Try
            '主页此刻已构建：实例图标在 StartPlainReveal 时还取不到控件，这里补上（否则 Hero 图标是空的）
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.ImgInstanceLogo.Opacity = 1
            AniStart({
                AaCode(Sub() PanMain.IsHitTestVisible = True, 30),
                AaOpacity(RectSplashWhite, -RectSplashWhite.Opacity, 340, 40, New AniEaseOutFluent(AniEasePower.Middle)),
                AaOpacity(PanTitle, 1 - PanTitle.Opacity, 300, 80, New AniEaseOutFluent(AniEasePower.Middle)),
                AaOpacity(PanNavRail, 1 - PanNavRail.Opacity, 300, 80, New AniEaseOutFluent(AniEasePower.Middle)),
                AaOpacity(PanExtraButtons, 1 - PanExtraButtons.Opacity, 300, 80, New AniEaseOutFluent(AniEasePower.Middle)),
                AaCode(AddressOf PlayHomeModulesEnterAnimated, 150),
                AaCode(
                Sub()
                    PanSplash.Visibility = Visibility.Collapsed
                    SplashIsActive = False
                    Logger.Trace("启动淡入完成")
                    '淡入结束后再补背景图/标题栏/音乐等重刷新，避免和淡入抢 UI 线程
                    AniStart(AaCode(AddressOf DeferredHomeInitLate, 200), "Form Splash After")
                End Sub, 420)
            }, "Form Plain Reveal", True)
        Catch ex As Exception
            Logger.Warn(ex, "启动淡入失败")
            SplashFinishInstant()
        End Try
    End Sub

    ''' <summary>补播主页模块入场动画（无开屏动画时模块入场被推迟到这里）。</summary>
    Private Sub PlayHomeModulesEnterAnimated()
        Try
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.PlayDeferredModulesEnterAnimated()
        Catch ex As Exception
            Logger.Warn(ex, "播放主页入场动画失败")
        End Try
    End Sub

    ''' <summary>
    ''' 启动飞行的缓动：smootherstep（6t⁵−15t⁴+10t³）。
    ''' 起止速度均为 0 且二阶连续，没有分段接缝处的速度突变，观感是一整段连续的「缓起 → 滑行 → 轻落」。
    ''' </summary>
    Private Class AniEaseSplashGlide
        Inherits AniEase
        Public Overrides Function GetValue(t As Double) As Double
            t = t.Clamp(0, 1)
            Return t * t * t * (t * (t * 6 - 15) + 10)
        End Function
    End Class

#Region "特殊苏醒动画（春节 / 国庆 / 彩蛋）"

    '以下三个方法由 StartSplashAnimation 调用，触发规则见 ModSplashEvent：
    '  · 春节：春节当天及前后 3 天
    '  · 国庆：10 月 1 日及前后 3 天
    '  · 彩蛋：每次启动 0.3% 概率
    '  · 快捷方式参数 -spring / -national / -egg 可强制触发
    '
    '约定：返回 True 表示本次动画已由该方法接管（后续自行负责收尾，例如调用 SplashFinishInstant）；
    '      返回 False 表示暂时不做处理，由 StartSplashAnimation 回退到普通苏醒动画。
    '目前动画尚未绘制，三个方法都直接返回 False。

    ''' <summary>
    ''' 国庆苏醒动画（10 月 1 日及前后 3 天）。
    ''' 流程：照常弹出启动器图标（不切换成实例图标）→ 白色底渐变为节日红 → 继续原版的「起飞」动画。
    ''' 这里只登记模式并返回 False，让普通流程先把图标弹出来；接管发生在 SplashReveal。
    ''' </summary>
    Private Function StartNationalDaySplash() As Boolean
        SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.NationalDay
        SplashKeepLauncherLogo = True '国庆动画固定显示启动器图标
        '开屏从纯白开始；图标弹出后再让这条渐变「变色」成绛红（不是叠一层半透明红，避免发灰）
        Try
            RectSplashWhite.Fill = New SolidColorBrush(New MyColor(255, 255, 255))
            If RectSplashNational IsNot Nothing Then
                Dim Brush As New LinearGradientBrush With {.StartPoint = New Point(0.1, 0), .EndPoint = New Point(0.75, 1)}
                Dim Offsets As Double() = {0, 0.35, 0.72, 1}
                Dim Stops(3) As GradientStop
                For i = 0 To 3
                    Stops(i) = New GradientStop(Colors.White, Offsets(i))
                    Brush.GradientStops.Add(Stops(i))
                Next
                SplashNationalStops = Stops
                RectSplashNational.Fill = Brush
                RectSplashNational.Opacity = 1 '整层常驻，靠停靠点变色实现过渡
            End If
            '金色只用在这里：给开屏卡片描一道细金线
            If SplashBlock IsNot Nothing Then SplashBlock.BorderBrush = New SolidColorBrush(PaletteGold)
        Catch ex As Exception
            Logger.Warn(ex, "设置国庆开屏样式失败")
        End Try
        Logger.Trace("国庆苏醒动画：图标弹出后白底平滑过渡为绛红渐变，再继续原版动画")
        Return False '先走普通流程弹出图标
    End Function

    ''' <summary>
    ''' 白底平滑过渡到节日渐变（国庆绛红 / 春节暖红），停留一会儿后继续原有的飞行动画。
    ''' </summary>
    ''' <param name="Name">节日名称，仅用于日志。</param>
    ''' <param name="Targets">渐变各停靠点的目标色。</param>
    Private Sub SplashFadeToFestival(Name As String, Targets As Color())
        Try
            If RectSplashNational Is Nothing OrElse SplashNationalStops Is Nothing Then
                AniStart(AaCode(AddressOf SplashBeginFlight, 100), "Form Splash Reveal")
                Return
            End If
            '各停靠点从白插值到自己的目标色：整条渐变平滑「晕染」过去，中途不会发灰
            Dim Ease As New System.Windows.Media.Animation.CubicEase With {.EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut}
            For i = 0 To Math.Min(SplashNationalStops.Length, Targets.Length) - 1
                Dim Anim As New System.Windows.Media.Animation.ColorAnimation(Targets(i), TimeSpan.FromMilliseconds(SplashNationalDayFadeMs)) With {
                    .EasingFunction = Ease, .FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd}
                SplashNationalStops(i).BeginAnimation(GradientStop.ColorProperty, Anim)
            Next
            '过渡完成后让渐变停留一会儿，再继续原版动画
            AniStart(AaCode(AddressOf SplashBeginFlight, SplashNationalDayRedHoldMs), "Form Splash Reveal")
            Logger.Trace($"{Name}苏醒动画：白底已平滑过渡为节日渐变（{SplashNationalDayFadeMs}ms），停留 {SplashNationalDayRedHoldMs} ms 后继续原版动画")
        Catch ex As Exception
            Logger.Warn(ex, $"{Name}苏醒动画渐变失败，直接继续普通动画")
            AniStart(AaCode(AddressOf SplashBeginFlight, 100), "Form Splash Reveal")
        End Try
    End Sub

    ''' <summary>
    ''' 春节苏醒动画（春节当天及前后 3 天）。
    ''' 与国庆同样的流程：照常弹出启动器图标 → 白底平滑过渡为暖红渐变 → 停留 → 继续原版动画。
    ''' 配色更暖更亮，金色更多（描边更粗 + 暖金光晕），并叠一层极低透明度的年味纹理。
    ''' </summary>
    Private Function StartSpringFestivalSplash() As Boolean
        SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.SpringFestival
        SplashKeepLauncherLogo = True '春节动画固定显示启动器图标
        Try
            RectSplashWhite.Fill = New SolidColorBrush(New MyColor(255, 255, 255))
            '与国庆共用同一套「停靠点变色」实现，只是目标色不同
            If RectSplashNational IsNot Nothing Then
                Dim Brush As New LinearGradientBrush With {.StartPoint = New Point(0.1, 0), .EndPoint = New Point(0.75, 1)}
                Dim Offsets As Double() = {0, 0.35, 0.72, 1}
                Dim Stops(3) As GradientStop
                For i = 0 To 3
                    Stops(i) = New GradientStop(Colors.White, Offsets(i))
                    Brush.GradientStops.Add(Stops(i))
                Next
                SplashNationalStops = Stops
                RectSplashNational.Fill = Brush
                RectSplashNational.Opacity = 1
            End If
            '低透明度年味纹理（细金线菱格），只做气味不做主角
            If RectSplashTexture IsNot Nothing Then
                RectSplashTexture.Opacity = 0.045
                RectSplashTexture.Visibility = Visibility.Visible
            End If
            '金色比国庆多：卡片描金加粗 + 暖金光晕
            If SplashBlock IsNot Nothing Then
                SplashBlock.BorderBrush = New SolidColorBrush(PaletteSpringGold)
                SplashBlock.BorderThickness = New Thickness(1.5)
                SplashBlock.Effect = New System.Windows.Media.Effects.DropShadowEffect With {
                    .Color = CType(PaletteSpringGold2, Color), .BlurRadius = 20, .ShadowDepth = 0,
                    .Opacity = 0.32, .RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance}
            End If
        Catch ex As Exception
            Logger.Warn(ex, "设置春节开屏样式失败")
        End Try
        Logger.Trace("春节苏醒动画：图标弹出后白底平滑过渡为暖红渐变，再继续原版动画")
        Return False '先走普通流程弹出图标
    End Function

    ''' <summary>
    ''' 彩蛋苏醒动画。
    ''' 流程：照常弹出启动器图标 → 播放透明背景的苦力怕爆炸视频 →
    ''' 播到第 2 秒时把主页显示出来（不做额外动画）→ 视频播完后收尾。
    ''' 这里只登记模式并返回 False，让普通流程先把图标弹出来；真正的接管发生在 SplashReveal。
    ''' </summary>
    Private Function StartEasterEggSplash() As Boolean
        Dim VideoPath As String = GetEasterEggVideoPath()
        If String.IsNullOrEmpty(VideoPath) Then
            Logger.Warn("彩蛋动画缺少视频文件，将使用普通苏醒动画")
            Return False
        End If
        SplashSpecialMode = ModSplashEvent.SpecialSplashTypes.EasterEgg
        SplashKeepLauncherLogo = True '彩蛋只用启动器图标，不跟随当前实例
        Logger.Trace($"彩蛋苏醒动画：视频 {VideoPath}")
        Return False '先走普通流程弹出图标
    End Function

    ''' <summary>
    ''' 彩蛋动画的视频文件路径。找不到时返回 Nothing。
    ''' </summary>
    Private Function GetEasterEggVideoPath() As String
        Dim BundledVideo As String = Paths.Base & "Videos\easter-egg.webm"
        Dim DevelopmentVideo As String = Paths.BaseThenName & "Videos\easter-egg.webm"

        If FileUtils.Exists(BundledVideo) Then Return BundledVideo
        If FileUtils.Exists(DevelopmentVideo) Then Return DevelopmentVideo
        Return Nothing
    End Function


    ''' <summary>
    ''' 图标弹出后启动彩蛋视频：显示透明视频层并播放。
    ''' </summary>
    Private Sub SplashBeginEasterEggVideo()
        Try
            If PanSplashVideo Is Nothing OrElse BrowserSplashVideo Is Nothing Then
                SplashFinishInstant()
                Return
            End If
            SplashVideoPlaying = True
            '视频时长未知，看门狗放宽，避免中途被强制收尾
            StartSplashWatchdog(45)
            PanSplashVideo.Visibility = Visibility.Visible
            BrowserSplashVideo.Visibility = Visibility.Visible
            BrowserSplashVideo.IsHitTestVisible = False
            InitSplashVideoBrowser()
        Catch ex As Exception
            Logger.Warn(ex, "彩蛋视频初始化失败，直接结束启动动画")
            FinishEasterEggVideo()
        End Try
    End Sub

    ''' <summary>
    ''' 初始化用于播放彩蛋视频的 WebView2（按需创建，透明背景，映射视频目录后用虚拟域名加载）。
    ''' </summary>
    Private Sub InitSplashVideoBrowser()
        If SplashVideoReady Then
            PlaySplashVideoInBrowser()
            Return
        End If
        Dim VideoPath As String = GetEasterEggVideoPath()
        If String.IsNullOrEmpty(VideoPath) Then
            FinishEasterEggVideo()
            Return
        End If
        '透明背景：让视频里 alpha 为 0 的区域显示下面的主页
        Try
            BrowserSplashVideo.DefaultBackgroundColor = System.Drawing.Color.Transparent
        Catch ex As Exception
            Logger.Warn(ex, "设置视频层透明背景失败")
        End Try
        'WebView2 合成控件的 D3D 表面按 DIP 分配，而页面按 dpr 渲染，于是只有左上角 1/dpr 的区域能进表面、
        '再被放大 dpr 倍显示。让页面内容自己缩到 1/dpr（见 PlaySplashVideoInBrowser 的 CSS）即可正好铺满。
        '这里只做日志，方便排查不同 DPI 下的表现。
        Dim Folder As String = IO.Path.GetDirectoryName(VideoPath)
        Dim FileName As String = IO.Path.GetFileName(VideoPath)
        Dim Env As Microsoft.Web.WebView2.Core.CoreWebView2Environment =
            Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(Nothing, Paths.Base & "YQL\WebView2").GetAwaiter().GetResult()
        BrowserSplashVideo.EnsureCoreWebView2Async(Env).ContinueWith(
            Sub(T)
                RunInUi(
                Sub()
                    Try
                        If T.IsFaulted Then
                            Logger.Warn(T.Exception, "彩蛋视频的 WebView2 初始化失败")
                            FinishEasterEggVideo()
                            Return
                        End If
                        Dim Core = BrowserSplashVideo.CoreWebView2
                        Core.Settings.AreDefaultContextMenusEnabled = False
                        Core.Settings.AreDevToolsEnabled = False
                        Core.Settings.IsStatusBarEnabled = False
                        Core.Settings.IsZoomControlEnabled = False
                        Core.Settings.AreBrowserAcceleratorKeysEnabled = False
                        Core.Settings.IsScriptEnabled = True
                        '把视频所在目录映射成虚拟站点，避免 file:// 被拦截
                        Core.SetVirtualHostNameToFolderMapping("splash.local", Folder,
                            Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow)
                        AddHandler Core.WebMessageReceived, AddressOf SplashVideo_MessageReceived
                        SplashVideoReady = True
                        PlaySplashVideoInBrowser()
                    Catch ex As Exception
                        Logger.Warn(ex, "彩蛋视频层初始化失败")
                        FinishEasterEggVideo()
                    End Try
                End Sub)
            End Sub)
    End Sub

    ''' <summary>
    ''' 加载播放彩蛋视频的页面。页面在「第 2 秒」与「播放结束」时通过 postMessage 通知启动器。
    ''' </summary>
    Private Sub PlaySplashVideoInBrowser()
        Try
            Dim VideoPath As String = GetEasterEggVideoPath()
            If String.IsNullOrEmpty(VideoPath) Then
                FinishEasterEggVideo()
                Return
            End If
            Dim FileName As String = IO.Path.GetFileName(VideoPath)
            Dim Html As String =
                "<!DOCTYPE html><html><head><meta charset=""utf-8""><style>" &
                "html,body{margin:0;padding:0;width:100%;height:100%;background:transparent;overflow:hidden}" &
                "#wrap{position:fixed;left:0;top:0;width:100%;height:100%}" &
                "video{position:absolute;left:0;top:0;width:100%;height:100%;object-fit:cover;background:transparent;outline:none}" &
                "</style></head><body><div id=""wrap""><video id=""v"" autoplay muted playsinline preload=""auto""></video></div><script>" &
                "var v=document.getElementById('v');var revealed=false;var fading=false;" &
                "v.src='https://splash.local/" & Uri.EscapeDataString(FileName) & "';" &
                "function tick(){if(!revealed&&v.currentTime>=" & SplashVideoRevealSecond.ToString(System.Globalization.CultureInfo.InvariantCulture) & "){revealed=true;try{chrome.webview.postMessage('reveal');}catch(e){}}" &
                "if(!fading&&isFinite(v.duration)&&v.duration>0&&v.currentTime>=v.duration-" & SplashVideoFadeOutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) & "){fading=true;v.style.transition='opacity " & SplashVideoFadeOutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) & "s linear';v.style.opacity='0';}}" &
                "v.addEventListener('timeupdate',tick);" &
                "(function loop(){tick();requestAnimationFrame(loop);})();" &
                "v.addEventListener('ended',function(){try{chrome.webview.postMessage('ended');}catch(e){}});" &
                "v.addEventListener('error',function(){try{chrome.webview.postMessage('error');}catch(e){}});" &
                "v.play().catch(function(e){try{chrome.webview.postMessage('error');}catch(x){}});" &
                "</script></body></html>"
            BrowserSplashVideo.CoreWebView2.NavigateToString(Html)
            StartSplashVideoWatchdog()
            Try
                Dim Dpi As DpiScale = VisualTreeHelper.GetDpi(Me)
                Logger.Trace($"彩蛋视频层：控件 {BrowserSplashVideo.ActualWidth:0}x{BrowserSplashVideo.ActualHeight:0}，DPI {Dpi.DpiScaleX:0.##}")
            Catch ex As Exception
                Logger.Warn(ex, "彩蛋视频尺寸诊断失败")
            End Try
        Catch ex As Exception
            Logger.Warn(ex, "彩蛋视频播放失败")
            FinishEasterEggVideo()
        End Try
    End Sub

    ''' <summary>接收视频页面的消息。</summary>
    Private Sub SplashVideo_MessageReceived(sender As Object, e As Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs)
        Dim Message As String = Nothing
        Try
            Message = e.TryGetWebMessageAsString()
        Catch
        End Try
        RunInUi(
        Sub()
            Select Case If(Message, "")
                Case "reveal"
                    '视频播到第 2 秒：把主页显示出来（不做额外动画）
                    SplashRevealHomeForVideo()
                Case "ended"
                    FinishEasterEggVideo()
                Case "error"
                    Logger.Warn("彩蛋视频播放出错，直接收尾")
                    FinishEasterEggVideo()
            End Select
        End Sub)
    End Sub

    ''' <summary>
    ''' 彩蛋视频播放中把主页显示出来：只把开屏覆盖层收起，不播放任何位移动画。
    ''' 此时 SplashIsActive 仍为 True，弹窗类初始化会继续等待，避免盖住视频。
    ''' </summary>
    Private Sub SplashRevealHomeForVideo()
        Try
            AniStop("Form Splash Card")
            PanSplash.Visibility = Visibility.Collapsed
            If SplashBlock IsNot Nothing Then SplashBlock.CacheMode = Nothing
            LabTitleLogo.Opacity = 1
            PanTitle.Opacity = 1
            PanNavRail.Opacity = 1
            PanExtraButtons.Opacity = 1
            PanMain.Opacity = 1
            PanMain.IsHitTestVisible = False '视频还在播，先不允许操作
            ImgBack.Opacity = Settings.Get(Of Integer)("UiBackgroundOpacity") / 1000
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.ImgInstanceLogo.Opacity = 1
            Logger.Trace("彩蛋视频已播放到第 2 秒，主页已显示")
        Catch ex As Exception
            Logger.Warn(ex, "彩蛋视频显示主页失败")
        End Try
    End Sub

    ''' <summary>视频播放异常时的兜底计时器。</summary>
    Private Sub StartSplashVideoWatchdog()
        StopSplashVideoWatchdog()
        Try
            Dim T As New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromSeconds(40)}
            AddHandler T.Tick,
                Sub(s, e)
                    T.Stop()
                    If SplashVideoPlaying Then
                        Logger.Warn("彩蛋视频超时未结束，强制收尾")
                        FinishEasterEggVideo()
                    End If
                End Sub
            SplashVideoWatchdog = T
            T.Start()
        Catch ex As Exception
            Logger.Warn(ex, "启动彩蛋视频看门狗失败")
        End Try
    End Sub

    Private Sub StopSplashVideoWatchdog()
        Try
            If SplashVideoWatchdog IsNot Nothing Then
                SplashVideoWatchdog.Stop()
                SplashVideoWatchdog = Nothing
            End If
        Catch
        End Try
    End Sub

    ''' <summary>彩蛋视频播放完毕：收起视频层并结束启动动画。</summary>
    Private Sub FinishEasterEggVideo()
        If Not SplashVideoPlaying Then
            SplashFinishInstant()
            Return
        End If
        SplashVideoPlaying = False
        StopSplashVideoWatchdog()
        Try
            If PanSplashVideo IsNot Nothing Then PanSplashVideo.Visibility = Visibility.Collapsed
            If BrowserSplashVideo IsNot Nothing Then BrowserSplashVideo.Visibility = Visibility.Collapsed
            '如视频异常（没触发 reveal），此时也要保证主页可见
            If PanSplash IsNot Nothing Then PanSplash.Visibility = Visibility.Collapsed
            If RectSplashTexture IsNot Nothing Then RectSplashTexture.Visibility = Visibility.Collapsed
            LabTitleLogo.Opacity = 1
            PanTitle.Opacity = 1
            PanNavRail.Opacity = 1
            PanExtraButtons.Opacity = 1
            PanMain.Opacity = 1
            PanMain.IsHitTestVisible = True
            ImgBack.Opacity = Settings.Get(Of Integer)("UiBackgroundOpacity") / 1000
            If FrmLaunchLeft IsNot Nothing Then FrmLaunchLeft.ImgInstanceLogo.Opacity = 1
        Catch ex As Exception
            Logger.Warn(ex, "收尾彩蛋视频层失败")
        End Try
        SplashIsActive = False
        StopSplashWatchdog()
        Logger.Trace("彩蛋苏醒动画结束")
        '通过快捷方式参数强制触发时给出可见反馈，便于确认参数确实生效
        Try
            If ModSplashEvent.ForcedType IsNot Nothing Then
                Hint("已按快捷方式参数播放彩蛋动画", HintType.Blue, False)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "提示彩蛋动画参数失效")
        End Try
        '视频只播这一次，释放掉浏览器实例，避免整个会话常驻一份 WebView2 内存
        Try
            If BrowserSplashVideo IsNot Nothing Then
                BrowserSplashVideo.Dispose()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "释放彩蛋视频的 WebView2 失败")
        End Try
        Try
            AniStart(AaCode(AddressOf DeferredHomeInitLate, 200), "Form Splash After")
        Catch ex As Exception
            Logger.Warn(ex, "彩蛋动画结束后的界面刷新失败")
        End Try
    End Sub

#End Region

#End Region
    '根据打开次数触发的事件
    Private Sub RunCountSub()
        Settings.Set("SystemCount", Settings.Get(Of Integer)("SystemCount") + 1)
        If BuildType = BuildTypes.Snapshot Then
            Select Case Settings.Get(Of Integer)("SystemCount")
                Case 1
                    MyMsgBox("欢迎使用缘启快照版！" & vbCrLf &
                             "快照版包含尚未在正式版发布的测试性功能，仅用于赞助者本人尝鲜。所以请不要发给其他人或者用于制作整合包哦！" & vbCrLf &
                             "如果你并非通过赞助或赞助者本人邀请进群获得的本程序，那么可能是有人在违规传播，记得提醒他一下啦。", "快照版使用说明")
            End Select

        End If
    End Sub
    '升级与降级事件
    Private Sub UpgradeSub(LastVersionCode As Integer)
        Logger.Info($"版本号从 {LastVersionCode} 升高到 {VersionCode}")
        Settings.Set("SystemLastVersionReg", VersionCode)
        '检查有记录的最高版本号
        Dim HighestVersionCode As Integer
        Const SettingKey = If(BuildType = BuildTypes.Snapshot, "SystemHighestAlphaVersionReg", "SystemHighestBetaVersionReg")
        HighestVersionCode = Settings.Get(Of Integer)(SettingKey)
        If HighestVersionCode < VersionCode Then
            Settings.Set(SettingKey, VersionCode)
            Logger.Info($"最高版本号从 {HighestVersionCode} 升高到 {VersionCode}")
        End If
        '被移除的窗口设置选项
        If Settings.Get(Of Integer)("LaunchArgumentWindowType") = 5 Then Settings.Set("LaunchArgumentWindowType", 1)
        '移动自定义皮肤（旧版放在系统临时目录，便携版统一收进 YQL\CustomSkin.png）
        '仅兼容旧版放在系统临时目录中的离线皮肤
        If LastVersionCode <= 263 AndAlso Not FileUtils.Exists(PathSkin) Then
            Dim LegacySkin As String = PathUtils.AddSlashSuffix(IO.Path.GetTempPath() & "YQL\") & "CustomSkin.png"
            If FileUtils.Exists(LegacySkin) Then
                FileUtils.Copy(LegacySkin, PathSkin)
                Logger.Info("已移动离线自定义皮肤 (264)")
            End If
        End If

        '单向迁移微软登录结果（#4836）
        If Not Settings.Get(Of Boolean)("CacheMsV2Migrated") Then
            Settings.Set("CacheMsV2Migrated", True)
            Settings.Set("CacheMsV2OAuthRefresh", Settings.Get(Of String)("CacheMsOAuthRefresh"))
            Settings.Set("CacheMsV2Access", Settings.Get(Of String)("CacheMsAccess"))
            Settings.Set("CacheMsV2ProfileJson", Settings.Get(Of String)("CacheMsProfileJson"))
            Settings.Set("CacheMsV2Uuid", Settings.Get(Of String)("CacheMsUuid"))
            Settings.Set("CacheMsV2Name", Settings.Get(Of String)("CacheMsName"))
            Logger.Info("已从老版本迁移微软登录结果")
        End If
        'Mod 命名设置迁移
        If Settings.HasSaved("ToolDownloadTranslate") AndAlso Not Settings.HasSaved("ToolDownloadTranslateV2") Then
            Settings.Set("ToolDownloadTranslateV2", Settings.Get(Of Integer)("ToolDownloadTranslate") + 1)
            Logger.Info("已从老版本迁移 Mod 命名设置")
        End If
        '重置 JVM 参数设置
        If LastVersionCode <= 381 AndAlso Settings.HasSaved("LaunchAdvanceJvm") AndAlso
           Settings.Get(Of String)("LaunchAdvanceJvm").ToString.Replace("-XX:+UseG1GC ", "").Replace("-XX:-UseAdaptiveSizePolicy ", "").Trim = Settings.GetDefault("LaunchAdvanceJvm") Then
            Settings.Reset("LaunchAdvanceJvm")
            Logger.Info("已重置 JVM 参数设置")
        End If
        '输出更新日志
        If LastVersionCode <= 0 Then Return
        If HighestVersionCode >= VersionCode Then Return
        ShowUpdateLog(HighestVersionCode)
    End Sub
    Private Sub DowngradeSub(LastVersionCode As Integer)
        Logger.Info($"版本号从 {LastVersionCode} 降低到 {VersionCode}")
        Settings.Set("SystemLastVersionReg", VersionCode)
    End Sub

#End Region

#Region "自定义窗口"

    '关闭
    Private Sub FormMain_Closing(sender As Object, e As CancelEventArgs) Handles Me.Closing
        '休眠态下按 Alt+F4 或点关闭，先退出休眠，不要顺手把启动器关掉
        If IsSleeping Then
            e.Cancel = True
            ExitImmersiveMode()
            Return
        End If
        EndProgram(True)
        e.Cancel = True
    End Sub
    ''' <summary>
    ''' 正常关闭程序。程序将在执行此方法后约 0.3s 退出。
    ''' </summary>
    ''' <param name="SendWarning">是否在还有下载任务未完成时发出警告。</param>
    Public Sub EndProgram(SendWarning As Boolean)
        '强行结束下载任务？
        If HasDownloadingTask() Then
            If SendWarning AndAlso MyMsgBox("还有下载任务尚未完成，是否确定退出？", "提示", "确定", "取消") = 2 Then Return
            RunInNewThread(
            Sub()
                Logger.Info("正在强行停止任务")
                For Each Task As LoaderBase In LoaderTaskbar.ToList()
                    Task.Cancel()
                Next
            End Sub, "强行停止下载任务")
        End If
        '关闭联机？
        If FrmLinkMain?.TryExit(Not SendWarning, True) Then Return
        '关闭
        RunInUiWait(
        Sub()
            Try
                '只清理界面，不把未完成的教程记成已完成；下次启动继续显示
                If ModGuide.IsRunning Then ModGuide.[Stop]()
            Catch ex As Exception
                Logger.Warn(ex, "关闭引导失败")
            End Try
            Try
                PageWeb.SaveCookiesAny() '退出前尽力保存网页登录状态（正常保存由导航与定时器完成）
            Catch
            End Try
            FlushWindowSizeSave() '退出前把还没落盘的窗口尺寸写掉（拖动结束的 400ms 防抖可能还没到点）
            IsHitTestVisible = False
            If PanBack.RenderTransform Is Nothing Then
                Dim TransformPos As New TranslateTransform(0, 0)
                Dim TransformRotate As New RotateTransform(0)
                Dim TransformScale As New ScaleTransform(1, 1)
                PanBack.RenderTransform = New TransformGroup() With {.Children = New TransformCollection({TransformRotate, TransformPos, TransformScale})}
                AniStart({
                    AaOpacity(Me, -Opacity, 140, 40, New AniEaseOutFluent(AniEasePower.Weak)),
                    AaDouble(
                    Sub(i)
                        TransformScale.ScaleX += i
                        TransformScale.ScaleY += i
                    End Sub, 0.88 - TransformScale.ScaleX, 180),
                    AaDouble(Sub(i) TransformPos.Y += i, 20 - TransformPos.Y, 180, 0, New AniEaseOutFluent(AniEasePower.Weak)),
                    AaDouble(Sub(i) TransformRotate.Angle += i, 0.6 - TransformRotate.Angle, 180, 0, New AniEaseInoutFluent(AniEasePower.Weak)),
                    AaCode(
                    Sub()
                        IsHitTestVisible = False
                        Top = -10000
                        ShowInTaskbar = False
                    End Sub, 210),
                    AaCode(AddressOf EndProgramForce, 230)
                }, "Form Close")
            Else
                EndProgramForce()
            End If
            Logger.Info("收到关闭指令")
        End Sub)
    End Sub
    Private Shared IsLogShown As Boolean = False
    Public Shared Sub EndProgramForce(Optional ReturnCode As ProcessReturnValues = ProcessReturnValues.Success)
        On Error Resume Next
        IsProgramEnding = True
        AniControlEnabled += 1
        If IsUpdateWaitingRestart Then UpdateRestart(False)
        If ReturnCode = ProcessReturnValues.Exception Then
            If Not IsLogShown Then
                FeedbackInfo()
                Logger.Info("请在启动器的问题反馈渠道提交错误报告，以便于作者解决此问题！")
                IsLogShown = True
                StartProcess(Paths.Base & "YQL\Log1.txt")
            End If
            Thread.Sleep(500) '防止 缘启 在记事本打开前就被掐掉
        End If
        Logger.Info($"程序已退出，返回值：{ReturnCode}")
        '兜底清理联机模块（用户可能已在待机状态，TryExit 不会处理这种情况）
        On Error Resume Next
        ModTerracotta.StopCore()
        ConfigUtils.SaveAll()
        Logger.Instance.Flush()
        If ReturnCode <> ProcessReturnValues.Success Then Environment.Exit(ReturnCode)
        Process.GetCurrentProcess.Kill()
    End Sub
    Private Sub BtnTitleClose_Click(sender As Object, e As RoutedEventArgs) Handles BtnTitleClose.Click
        EndProgram(True)
    End Sub

    '移动
    Private Sub FormDragMove(sender As Object, e As MouseButtonEventArgs) Handles PanTitle.MouseLeftButtonDown, PanMsg.MouseLeftButtonDown
        On Error Resume Next
        '只有真正点在标题栏上才允许双击最大化 / 还原。
        '弹窗遮罩 PanMsg 覆盖整个窗口，对话框里的标题文字、白边都不属于可交互控件，
        '以前双击它们会冒泡到这里，把整个启动器最大化 / 最小化——看起来就是"双击 UI 触发了最大化"。
        Dim OnTitleBar As Boolean = Object.ReferenceEquals(sender, PanTitle)
        If e.ClickCount = 2 Then
            If Not OnTitleBar Then Return
            If IsInteractiveSource(e.OriginalSource) Then Return
            ToggleMaximize()
            Return
        End If
        If sender.IsMouseDirectlyOver Then DragMove()
    End Sub
    ''' <summary>
    ''' 判断鼠标事件是否发生在按钮、输入框等可交互控件上。
    ''' 弹窗遮罩 PanMsg 覆盖整个窗口，若不排除子控件，快速双击任意按钮都会冒泡成「双击标题栏」。
    ''' </summary>
    Private Function IsInteractiveSource(Source As Object) As Boolean
        Dim Current As DependencyObject = TryCast(Source, DependencyObject)
        Do While Current IsNot Nothing
            If TypeOf Current Is System.Windows.Controls.Primitives.ButtonBase Then Return True
            If TypeOf Current Is System.Windows.Controls.Primitives.TextBoxBase Then Return True
            If TypeOf Current Is MyButton OrElse TypeOf Current Is MyIconButton OrElse TypeOf Current Is MyTextButton OrElse
               TypeOf Current Is MyIconTextButton OrElse TypeOf Current Is MyCheckBox OrElse TypeOf Current Is MyComboBox OrElse
               TypeOf Current Is MyListItem OrElse TypeOf Current Is MyNavItem OrElse TypeOf Current Is MySlider OrElse
               TypeOf Current Is MyTextBox OrElse TypeOf Current Is MyRadioBox OrElse TypeOf Current Is MyRadioButton Then Return True
            If TypeOf Current Is Visual Then
                Current = VisualTreeHelper.GetParent(Current)
            Else
                Current = LogicalTreeHelper.GetParent(Current)
            End If
        Loop
        Return False
    End Function

    '改变大小
    ''' <summary>
    ''' 是否可以向注册表储存尺寸改变信息。以此避免初始化时误储存。
    ''' </summary>
    Public IsSizeSaveable As Boolean = False
    ''' <summary>记住窗口位置（最小化时 Left/Top 会变成 -32000，不保存）。</summary>
    ''' <summary>最小化时让种子地图释放缓存、停止后台刷新；还原时重新加载。</summary>
    Private Sub FormMain_StateChanged(sender As Object, e As EventArgs) Handles Me.StateChanged
        '最小化 / 还原时把浮层一起收掉或恢复：提示气泡和浮动返回键是独立窗口，
        '主窗口最小化以后它们还挂在屏幕上，会一直浮在游戏窗口前面。
        SyncOverlayPopups()
        Try
            If FrmSeedMapMain Is Nothing Then Return
            If WindowState = WindowState.Minimized Then
                FrmSeedMapMain.OnHostMinimized()
            Else
                FrmSeedMapMain.OnHostRestored()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "通知种子地图窗口状态失败")
        End Try
    End Sub


    Private Sub FormMain_SavePosition(sender As Object, e As EventArgs)
        Try
            If WindowState <> WindowState.Normal Then Return
            If Not IsSizeSaveable Then Return
            Settings.Set("WindowLeft", CInt(Left))
            Settings.Set("WindowTop", CInt(Top))
        Catch ex As Exception
        End Try
    End Sub


    '---- 窗口尺寸延迟保存：拖边框不该每个像素都写一次 ini ----
    'SizeChanged 在拖动时连续触发几十上百次，而 Settings.Set 每次都会把整份 Setup.ini
    '（两百多个键）重建再截断重写，全在 UI 线程上，表现为拖边框发涩、磁盘灯狂闪。
    '这里只记下「有变化」，停止拖动 400ms 后写一次，退出时再强制写一次。
    Private _WindowSizeSaveTimer As Windows.Threading.DispatcherTimer = Nothing
    Private _WindowSizeSavePending As Boolean = False

    Private Sub QueueWindowSizeSave()
        Try
            _WindowSizeSavePending = True
            If _WindowSizeSaveTimer Is Nothing Then
                _WindowSizeSaveTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(400)}
                AddHandler _WindowSizeSaveTimer.Tick,
                    Sub()
                        _WindowSizeSaveTimer.Stop()
                        FlushWindowSizeSave()
                    End Sub
            End If
            _WindowSizeSaveTimer.Stop()
            _WindowSizeSaveTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "排队保存窗口尺寸失败")
        End Try
    End Sub

    ''' <summary>把窗口尺寸写进设置。防抖结束后与退出时各调用一次。</summary>
    Friend Sub FlushWindowSizeSave()
        Try
            If _WindowSizeSaveTimer IsNot Nothing Then _WindowSizeSaveTimer.Stop()
            If Not _WindowSizeSavePending Then Return
            _WindowSizeSavePending = False
            If WindowState <> WindowState.Normal OrElse Not IsSizeSaveable OrElse IsSleeping Then Return
            Settings.Set("WindowHeight", Height)
            Settings.Set("WindowWidth", Width)
        Catch ex As Exception
            Logger.Warn(ex, "保存窗口尺寸失败")
        End Try
    End Sub

    Private Sub FormMain_SizeChanged() Handles Me.SizeChanged, Me.Loaded
        '最小化时的尺寸不是真实尺寸，既不保存也不参与布局计算
        If WindowState = WindowState.Minimized Then Return
        If IsSizeSaveable AndAlso WindowState <> WindowState.Maximized AndAlso Not IsSleeping Then
            QueueWindowSizeSave()
        End If
        '先更新圆角与透明边缘状态，再据此计算内容尺寸（避免依赖可能滞后的 ActualWidth）
        RefreshWindowChrome()
        '休眠页现在是独立窗口，启动器窗口在休眠期间完全不变形，所以这里只看最大化
        Dim Margin = If(IsMaximizedCustom OrElse AccelWindowMode, 0.0, 8.0)
        '界面缩放时，根容器的布局尺寸要放大为「窗口尺寸 ÷ 缩放比例」，
        '这样 LayoutTransform 缩小后的画面正好铺满窗口，不会留白也不会被裁掉
        Dim S As Double = If(UiScaleFactor <= 0, 1.0, UiScaleFactor)
        Dim BaseW As Double = Width
        Dim BaseH As Double = Height
        If Math.Abs(S - 1) > 0.001 Then
            BaseW = Width / S
            BaseH = Height / S
            If PanBack IsNot Nothing Then
                If Math.Abs(PanBack.Width - BaseW) > 0.5 Then PanBack.Width = BaseW
                If Math.Abs(PanBack.Height - BaseH) > 0.5 Then PanBack.Height = BaseH
            End If
        End If
        Dim ContentW = Math.Max(0, BaseW - Margin * 2)
        Dim ContentH = Math.Max(0, BaseH - Margin * 2)
        RectForm.Rect = New Rect(0, 0, ContentW, ContentH)
        PanForm.Width = ContentW + 0.001
        PanForm.Height = ContentH + 0.001
        PanMain.Width = Math.Max(0, PanForm.Width - RailWidth)
        '启动页全宽：由 ColMainLeft 的 1* 自动铺满，这里不再需要给页面补显式宽度
        PanMain.Height = Math.Max(0, PanForm.Height - PanTitle.ActualHeight)
    End Sub

    ''' <summary>
    ''' 当前界面缩放比例（1.0 表示 100%）。
    ''' </summary>
    Private UiScaleFactor As Double = 1

    ''' <summary>
    ''' 应用界面缩放（80%~150%）。通过根容器的 LayoutTransform 整体缩放，同时把根容器的布局尺寸
    ''' 放大为「窗口尺寸 ÷ 缩放比例」，这样缩放后的画面正好铺满窗口，不会出现空白或内容被裁掉。
    ''' </summary>
    Public Sub ApplyUiScale()
        Try
            If PanBack Is Nothing Then Return
            Dim Scale As Integer = Settings.Get(Of Integer)("UiUiScale")
            If Scale < 80 Then Scale = 80
            If Scale > 150 Then Scale = 150
            Dim S As Double = Scale / 100.0
            UiScaleFactor = S
            If Math.Abs(S - 1) < 0.001 Then
                PanBack.LayoutTransform = Nothing
                PanBack.ClearValue(WidthProperty)
                PanBack.ClearValue(HeightProperty)
            Else
                PanBack.LayoutTransform = New ScaleTransform(S, S)
            End If
            '窗口最小尺寸随缩放调整，保证缩放后仍有相同的可用内容（同时不超过屏幕可用区域）
            Dim Area As Rect = SystemParameters.WorkArea
            MinWidth = Math.Min(1040 * S, Math.Max(600, Area.Width - 40))
            MinHeight = Math.Min(640 * S, Math.Max(420, Area.Height - 40))
            Logger.Trace($"界面缩放已应用：{Scale}%")
            FormMain_SizeChanged()
        Catch ex As Exception
            Logger.Warn(ex, "应用界面缩放失败")
        End Try
    End Sub

    <Runtime.InteropServices.DllImport("dwmapi.dll")>
    Private Shared Function DwmSetWindowAttribute(hwnd As IntPtr, attr As Integer, ByRef value As Integer, size As Integer) As Integer
    End Function
    Private Shared Function GetWindowLongPtrSafe(hwnd As IntPtr, index As Integer) As Integer
        Return CInt(GetWindowLong(hwnd, index))
    End Function
    <Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="GetWindowLongW")>
    Private Shared Function GetWindowLong(hwnd As IntPtr, index As Integer) As Integer
    End Function
    <Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="SetWindowLongW")>
    Private Shared Function SetWindowLong(hwnd As IntPtr, index As Integer, value As Integer) As Integer
    End Function

    ''' <summary>
    ''' 分层（AllowsTransparency）+ 无边框窗口在系统最小化/还原时，Windows 会先响一声提示音。
    ''' 这里关掉该窗口的 DWM 过渡动画，并确保窗口带 WS_MINIMIZEBOX，让还原按普通窗口处理。
    ''' </summary>
    Private Sub FixMinimizeBeep()
        Try
            Dim Hwnd As IntPtr = New Interop.WindowInteropHelper(Me).Handle
            If Hwnd = IntPtr.Zero Then Return
            Dim Disable As Integer = 1
            DwmSetWindowAttribute(Hwnd, 3, Disable, 4) 'DWMWA_TRANSITIONS_FORCEDISABLED
            Const GWL_STYLE As Integer = -16
            Const WS_MINIMIZEBOX As Integer = &H20000
            Dim Style As Integer = GetWindowLongPtrSafe(Hwnd, GWL_STYLE)
            If (Style And WS_MINIMIZEBOX) = 0 Then
                SetWindowLong(Hwnd, GWL_STYLE, Style Or WS_MINIMIZEBOX)
                Logger.Trace("已为窗口补上 WS_MINIMIZEBOX")
            End If
            Logger.Trace("已关闭窗口过渡动画以规避还原提示音")
        Catch ex As Exception
            Logger.Warn(ex, "处理最小化提示音失败")
        End Try
    End Sub

    '最小化
    Private Sub BtnTitleMin_Click() Handles BtnTitleMin.Click
        WindowState = WindowState.Minimized
    End Sub

    '最大化 / 还原（无边框窗口手动贴合工作区，避免分层窗口的最大化问题）
    Public IsMaximizedCustom As Boolean = False
    Private RestoreRectCustom As Rect
    Private Sub BtnTitleMax_Click() Handles BtnTitleMax.Click
        ToggleMaximize()
    End Sub
    Public Sub ToggleMaximize()
        If WindowState = WindowState.Maximized Then
            WindowState = WindowState.Normal
        Else
            WindowState = WindowState.Maximized
        End If
    End Sub

    ''' <summary>系统最大化/还原状态变化时，同步自定义最大化状态并刷新窗口边框。</summary>
    Private Sub FormMain_StateChanged() Handles Me.StateChanged
        '最小化时不要改 ResizeMode / 边距等窗口样式：改动会让 HWND 样式重建，
        '导致第一次点任务栏的还原请求丢失（表现为点一次没反应、还会响一声），必须点第二次
        If WindowState = WindowState.Minimized Then Return
        IsMaximizedCustom = (WindowState = WindowState.Maximized)
        RefreshWindowChrome()
    End Sub
    ''' <summary>
    ''' 根据是否最大化调整透明边距与圆角。
    ''' </summary>
    Private _ChromeIsMaximized As Boolean? = Nothing
    Private Sub RefreshWindowChrome()
        '休眠态下的窗口外观（无圆角、无透明边缘、无缩放热区）由 EnterImmersiveMode 自己接管，
        '这里若继续按最大化状态刷新，会把圆角和 8px 边缘又加回去
        If IsSleeping Then Return
        '硬件加速模式：窗口恒为硬边直角、铺满整个窗口、不显示自定义缩放条。
        '必须在下面的"状态没变就返回"之前处理——否则窗口状态一变，这里会把 8px 透明边缘、
        '8px 圆角和那八条缩放热区重新加回去，表现就是启动时先出现一圈灰边、界面再往外缩回。
        If AccelWindowMode Then
            RectForm.RadiusX = 0
            RectForm.RadiusY = 0
            If BorderForm IsNot Nothing Then
                BorderForm.Margin = New Thickness(0)
                BorderForm.BorderThickness = New Thickness(0)
                BorderForm.BorderBrush = Nothing
            End If
            ResizeMode = System.Windows.ResizeMode.CanResize
            '摘掉 WS_THICKFRAME 后系统不再提供缩放边框，只能靠这 8 条自定义热区；
            '加速模式卡片铺满窗口，热区贴窗口边
            SetResizerInset(0)
            SetResizers(True)
            Return
        End If
        '状态没变就不重复改窗口样式：反复重建 HWND 样式会打断系统的还原/激活流程
        Dim Target As Boolean = IsMaximizedCustom
        If _ChromeIsMaximized.HasValue AndAlso _ChromeIsMaximized.Value = Target Then Return
        _ChromeIsMaximized = Target
        If IsMaximizedCustom Then
            RectForm.RadiusX = 0
            RectForm.RadiusY = 0
            '最大化时贴满工作区：取消透明边缘、禁用原生缩放、隐藏自定义缩放条
            BorderForm.Margin = New Thickness(0)
            ResizeMode = System.Windows.ResizeMode.NoResize
            SetResizers(False)
        Else
            RectForm.RadiusX = 8
            RectForm.RadiusY = 8
            '保留 8px 透明边缘：热区要内缩到卡片可见边缘上，否则鼠标得飘到窗口外才有反应
            BorderForm.Margin = New Thickness(8)
            ResizeMode = System.Windows.ResizeMode.CanResize
            SetResizerInset(8)
            SetResizers(True)
        End If
    End Sub

    ''' <summary>显示或隐藏窗口边缘的 8 个自定义缩放热区。</summary>
    Private Sub SetResizers(Visible As Boolean)
        Dim V = If(Visible, Visibility.Visible, Visibility.Collapsed)
        ResizerT.Visibility = V
        ResizerB.Visibility = V
        ResizerL.Visibility = V
        ResizerR.Visibility = V
        ResizerLT.Visibility = V
        ResizerLB.Visibility = V
        ResizerRB.Visibility = V
        ResizerRT.Visibility = V
    End Sub

    ''' <summary>
    ''' 缩放热区离窗口边缘的内缩量。
    ''' 普通模式：卡片在窗口里内缩 8px（外面那圈是投影留白），热区要跟着卡片走，
    ''' 否则鼠标要飘到窗口外面、离可见边框 8px 远的地方才有反应。
    ''' 加速模式：卡片铺满窗口，热区贴窗口边（内缩 0）。
    ''' </summary>
    Private Sub SetResizerInset(Inset As Double)
        Try
            ResizerT.Margin = New Thickness(Inset, Inset, Inset, 0)
            ResizerB.Margin = New Thickness(Inset, 0, Inset, Inset)
            ResizerL.Margin = New Thickness(Inset, Inset, 0, Inset)
            ResizerR.Margin = New Thickness(0, Inset, Inset, Inset)
            ResizerLT.Margin = New Thickness(Inset, Inset, 0, 0)
            ResizerLB.Margin = New Thickness(Inset, 0, 0, Inset)
            ResizerRB.Margin = New Thickness(0, 0, Inset, Inset)
            ResizerRT.Margin = New Thickness(0, Inset, Inset, 0)
        Catch ex As Exception
            Logger.Warn(ex, "设置缩放热区内缩失败")
        End Try
    End Sub

    '左侧导航栏展开 / 收起
    Public IsRailCollapsed As Boolean = False
    ''' <summary>进入全幅页面（网页 / 种子地图）前的导航栏折叠状态，离开时恢复。</summary>
    Private _RailCollapsedBeforeFullBleed As Boolean = False
    ''' <summary>导航栏折叠/展开动画进行中：普通页面的背景宽度需要即时跟随导航栏。</summary>
    Private _RailAnimating As Boolean = False
    ''' <summary>
    ''' 种子地图切页期间用于接管真实白底的宽度动画；地图展开由页面挂载后独立开始。
    ''' </summary>
    Private _SeedMapEntryTarget As PageSeedMap = Nothing
    ''' <summary>导航栏收起完成后再解除种子地图首屏的最终尺寸锁定。</summary>
    Private _SeedMapLayoutTarget As PageSeedMap = Nothing
    ''' <summary>
    ''' 左侧主图标栏的当前宽度（展开 72，收起 48）。
    ''' </summary>
    Public ReadOnly Property RailWidth As Double
        Get
            Return If(IsRailCollapsed, 48, 72)
        End Get
    End Property
    Private Sub RefreshRailVisuals(Optional animate As Boolean = True)
        For Each Item In PanTitleSelect.Children
            If TypeOf Item Is MyNavItem Then CType(Item, MyNavItem).SetCollapsed(IsRailCollapsed, animate)
        Next
        '折叠按钮的箭头指示"点一下会往哪边去"：展开时指左（收起），收起时指右（展开）
        If PathRailToggle IsNot Nothing Then
            PathRailToggle.RenderTransformOrigin = New Point(0.5, 0.5)
            PathRailToggle.RenderTransform = New ScaleTransform(If(IsRailCollapsed, -1.0, 1.0), 1.0)
        End If
        If BtnRailToggle IsNot Nothing Then
            BtnRailToggle.ToolTip = If(IsRailCollapsed, "展开导航", "收起导航")
        End If
        PanHint.Margin = New Thickness(HintShadowPad, 0, 0, HintShadowPad)
        '气泡位置统一交给 RepositionHintPopup / ApplyRailWidth 处理：
        '以前这里直接写 HorizontalOffset = RailWidth + 16，与另一处写死的 96 互相打架，
        '折叠时谁后执行谁说了算，画面上就是气泡来回跳。
        If PopHint IsNot Nothing AndAlso PopHint.IsOpen Then RepositionHintPopup()
    End Sub
    Private Sub RefreshRailLayout(animate As Boolean)
        Dim NewWidth As Double = RailWidth
        RefreshRailVisuals(animate)
        If animate Then
            '导航栏宽度作为主动画：内容区边距与宽度在其 SizeChanged 中逐帧跟随，
            '使两侧边缘全程贴合、平滑过渡（无瞬间跳位）
            _RailAnimating = True
            AniStart({
                AaWidth(PanNavRail, NewWidth - PanNavRail.ActualWidth, 320, , New AniEaseOutBack(AniEasePower.Weak)),
                AaCode(
                    Sub()
                        _RailAnimating = False
                        FinishSeedMapLayoutTransition()
                        '动画收尾再对一次：逐帧跟随的最后一帧可能差一点，
                        '这里按最终宽度重新贴合，保证气泡和内容区严丝合缝
                        If PopHint IsNot Nothing AndAlso PopHint.IsOpen Then RepositionHintPopup()
                    End Sub, 340, True)
            }, "FrmMain Rail", True)
            ApplyRailWidth(PanNavRail.ActualWidth)
        Else
            AniStop("FrmMain Rail")
            _RailAnimating = False
            PanNavRail.Width = NewWidth
            ApplyRailWidth(NewWidth)
            FinishSeedMapLayoutTransition()
        End If
    End Sub

    ''' <summary>按导航栏当前宽度同步内容区边距与宽度（导航栏动画期间逐帧调用）。</summary>
    Private Sub ApplyRailWidth(RailW As Double)
        Dim ContentWidth As Double = Math.Max(0, PanForm.Width - RailW)
        PanLeft.Margin = New Thickness(RailW, 0, 0, 0)
        PanMain.Margin = New Thickness(RailW, 0, 0, 0)
        PanMain.Width = ContentWidth
        '启动页宽度由左列（1*）随此处逐帧跟随，无需再赋值给页面
        '消息气泡也要跟着导航栏走：它挂在 Popup 上，不会自动跟随内容区边距，
        '不在这里逐帧更新的话，折叠 / 展开导航栏时气泡会停在旧位置，再突然跳过去。
        If PopHint IsNot Nothing AndAlso PopHint.IsOpen Then
            PlacePopupOnContent(PopHint, RailW + HintContentPadding - HintShadowPad, Math.Max(0, PanForm.ActualHeight - 224))
        End If
    End Sub

    ''' <summary>
    ''' 设置内容区两列的分配方式。
    ''' 启动页是单页全宽布局：左列（页面）取 1* 占满、右列宽度归零，页面宽度完全交给布局计算，
    ''' 不再依赖「什么时候给 PageLeft.Width 赋值」——此前主页改成延迟构建后，挂载时没有赋值，
    ''' 页面在 Auto 列里就塌缩成内容的自然宽度，右侧留下一片没铺满的空区。
    ''' 其余页面沿用原设计：左列 Auto（二级菜单 212 或 0），右列 1*。
    ''' </summary>
    Private Sub ApplyMainColumns(FullBleed As Boolean)
        If PanMain.ColumnDefinitions.Count < 2 Then Return
        If FullBleed Then
            PanMain.ColumnDefinitions(0).Width = New GridLength(1, GridUnitType.Star)
            PanMain.ColumnDefinitions(1).Width = New GridLength(0)
        Else
            PanMain.ColumnDefinitions(0).Width = GridLength.Auto
            PanMain.ColumnDefinitions(1).Width = New GridLength(1, GridUnitType.Star)
        End If
    End Sub

    Private Sub PanNavRail_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanNavRail.SizeChanged
        If e.WidthChanged AndAlso _RailAnimating Then ApplyRailWidth(PanNavRail.ActualWidth)
    End Sub

    '消息弹窗位于 Popup（PopHint）中。WPF 的 Popup 在自定义无边框窗口拖动时存在不跟随
    'PlacementTarget 重新定位的缺陷，导致弹窗停在屏幕旧位置；在窗口移动 / 缩放时微调偏移量强制其重新计算位置。
    Private Sub FrmMain_LocationChanged(sender As Object, e As EventArgs) Handles Me.LocationChanged
        RepositionHintPopup()
    End Sub

    ''' <summary>布局完成时兜底校准浮层位置：还原动画 / 换显示器这类场景 LocationChanged 拿不到。</summary>
    Private Sub FrmMain_LayoutUpdated(sender As Object, e As EventArgs) Handles Me.LayoutUpdated
        RefreshPopupAnchor()
    End Sub

    Private Sub FrmMain_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles Me.SizeChanged
        '窗口尺寸变化时 PanForm 的 ActualHeight 要等这一轮布局才更新，
        '立刻算会用到旧高度（放大 / 还原时气泡差一截），所以延到渲染优先级再定位一次。
        Dispatcher.BeginInvoke(New Action(AddressOf RepositionHintPopup), Windows.Threading.DispatcherPriority.Render)
    End Sub

    Private Sub RepositionHintPopup()
        '提示气泡贴在内容区左下角：X 跟着导航栏宽度走（不能写死），
        'Y = 内容区高度 - 224（24 底边距 + 200 气泡容器高）。
        '以前 X 固定 96，收起导航栏时内容区整体左移、气泡却还停在原位，看着就是"瞬移"。
        Dim HintY As Double = Math.Max(0, PanForm.ActualHeight - 224)
        PlacePopupOnContent(PopHint, HintLeftOffset - HintShadowPad, HintY)
        RepositionFloatingBack()
    End Sub

    ''' <summary>
    ''' 提示气泡左边距：导航栏宽度 + 内容区左侧留白。
    ''' <para/>导航栏展开 72、收起 48，气泡必须跟着走，否则折叠时会与内容区错位。
    ''' </summary>
    Private ReadOnly Property HintLeftOffset As Double
        Get
            Dim Rail As Double = If(PanNavRail IsNot Nothing AndAlso PanNavRail.ActualWidth > 1, PanNavRail.ActualWidth, RailWidth)
            Return Rail + HintContentPadding
        End Get
    End Property

    ''' <summary>气泡与内容区左边缘之间的距离。</summary>
    Private Const HintContentPadding As Double = 24

    ''' <summary>气泡阴影预留空间：Popup 内容区在左、下各留出这么多像素，避免阴影被窗口边界裁掉。</summary>
    Private Const HintShadowPad As Double = 16

    ''' <summary>上一次用到的窗口位置 / 内容区尺寸，用来判断"要不要重新定位浮层"。</summary>
    Private _PopupAnchorX As Double = Double.NaN
    Private _PopupAnchorY As Double = Double.NaN
    Private _PopupAnchorW As Double = 0
    Private _PopupAnchorH As Double = 0

    ''' <summary>
    ''' 每次布局完成都检查一次窗口位置和内容区尺寸。
    ''' 窗口被拖动 / 缩放 / 最大化 / 从最小化还原 / 换显示器之后都可能变，
    ''' 光靠 LocationChanged 有时候拿不到（例如还原动画期间），这里按几何变化兜底，
    ''' 只有真的变了才重新定位，平时一次布局就一次浮点比较。
    ''' 比较用的是 WPF 自己的 DIP 值（Left / Top / ActualWidth / ActualHeight），
    ''' 不做任何屏幕坐标换算，避免 DPI 带来的误差。
    ''' </summary>
    Private Sub RefreshPopupAnchor()
        Try
            If PanForm Is Nothing OrElse Not PanForm.IsVisible Then Return
            If (PopHint Is Nothing OrElse Not PopHint.IsOpen) AndAlso
               (PopFloatingBack Is Nothing OrElse Not PopFloatingBack.IsOpen) Then Return
            Dim L As Double = Me.Left
            Dim T As Double = Me.Top
            Dim W As Double = PanForm.ActualWidth
            Dim H As Double = PanForm.ActualHeight
            If W < 200 OrElse H < 240 Then Return
            If Math.Abs(L - _PopupAnchorX) < 0.01 AndAlso Math.Abs(T - _PopupAnchorY) < 0.01 AndAlso
               Math.Abs(W - _PopupAnchorW) < 0.01 AndAlso Math.Abs(H - _PopupAnchorH) < 0.01 Then Return
            _PopupAnchorX = L : _PopupAnchorY = T : _PopupAnchorW = W : _PopupAnchorH = H
            RepositionHintPopup()
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' 把 Popup 贴到内容区的指定位置（内容区左上角为原点，单位 DIP）。
    ''' <para/>
    ''' 这里用 <c>PlacementMode.Relative</c> 相对 PlacementTarget 定位，**完全不碰屏幕坐标**：
    ''' 之前用 Absolute + PointToScreen 自己算屏幕坐标，两个坑都会把气泡甩到启动器外面：
    ''' 一是 150% 缩放下 Absolute 的 HorizontalOffset / VerticalOffset 会被当成设备像素，
    ''' 算出来的值直接偏左上；二是布局还没稳定时内容区高度是 0，算出的 Y 会变成负数，
    ''' 气泡就跑到窗口上方去了。
    ''' <para/>
    ''' 另外单纯改偏移量不足以让 WPF 重算位置（值没变它认为不用动），
    ''' 所以顺手把 Placement 切一轮强制重算——两次赋值都在同一个同步块里，
    ''' 中间状态不会被渲染，看不到闪烁。
    ''' </summary>
    Private Sub PlacePopupOnContent(P As System.Windows.Controls.Primitives.Popup, X As Double, Y As Double)
        Try
            If P Is Nothing OrElse PanForm Is Nothing Then Return
            '布局还没稳定（宽高为 0 或明显偏小）时不要定位：
            '这时算出来的 Y 是负数，气泡会直接出现在窗口外面。等下一次布局后
            'RefreshPopupAnchor 发现几何变了会再调一次。
            If PanForm.ActualWidth < 200 OrElse PanForm.ActualHeight < 240 Then Return
            P.PlacementTarget = PanForm
            '定位模式只切一次，之后一直保持相对定位。
            '以前每次定位都用「先切 Bottom 再切回 Relative」来逼 WPF 重算位置，
            '可 Bottom 的偏移量是从目标底边算的（放不下还会被 WPF 翻到目标上方），
            '拿 Relative 的「距顶边 Y」去填它，弹窗每帧都要先被甩到窗口上方再落回来；
            '导航栏动画会逐帧调用这里，于是整个动画过程都在上下抽。
            If P.Placement <> System.Windows.Controls.Primitives.PlacementMode.Relative Then
                P.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative
            End If
            If Math.Abs(P.HorizontalOffset - X) < 0.01 AndAlso Math.Abs(P.VerticalOffset - Y) < 0.01 Then
                '偏移量没变，WPF 认为不用动；但目标窗口可能刚被拖动 / 缩放（LocationChanged 走这条），
                '用亚像素级的抖动逼它重算一次位置，肉眼看不出来，也不会跳到别的地方。
                P.HorizontalOffset = X + 0.5
                P.HorizontalOffset = X
            Else
                '偏移量真的变了（导航栏展开 / 收起逐帧跟随）：直接写新值，Popup 会自己重算
                P.HorizontalOffset = X
                P.VerticalOffset = Y
            End If
        Catch
            '定位失败就保持原位置，不要把异常冒到布局回调里
        End Try
    End Sub

    ''' <summary>
    ''' 浮动返回键贴在内容区右下角。右下角还有「下载 / 回到顶部 / 关机」等浮动按钮，
    ''' 所以要把它们当前占用的高度算进去，把返回键抬到它们上方，否则会叠在一起。
    ''' </summary>
    Private Sub RepositionFloatingBack()
        Try
            If PopFloatingBack Is Nothing OrElse PanForm Is Nothing Then Return
            Const ButtonSize As Double = 40
            Const EdgeMargin As Double = 15
            Const BaseBottomMargin As Double = 14
            Const ExtraGap As Double = 8
            '量那一列自身的实际高度：子项收起时它会真的变小，也不会留下边距残差
            Dim ExtraHeight As Double = 0
            If PanExtraButtons IsNot Nothing AndAlso PanExtraButtons.Visibility = Visibility.Visible Then
                ExtraHeight = PanExtraButtons.ActualHeight + PanExtraButtons.Margin.Bottom
            End If
            '有附加按钮时贴近那一列的上沿（只留 ExtraGap）；没有时才按基础下边距贴底
            Dim BottomMargin As Double
            If ExtraHeight > 0 Then
                BottomMargin = ExtraHeight + ExtraGap
            Else
                BottomMargin = BaseBottomMargin
            End If
            PlacePopupOnContent(PopFloatingBack,
                                Math.Max(0, PanForm.ActualWidth - ButtonSize - EdgeMargin),
                                Math.Max(0, PanForm.ActualHeight - ButtonSize - BottomMargin))
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>右下角附加按钮的出现/消失会改变堆叠高度，返回键要跟着重新定位。</summary>
    Private Sub PanExtraButtons_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanExtraButtons.SizeChanged
        '逐帧跟随，看起来是平滑移动
        RepositionFloatingBack()
        '子项的高度动画结束后还会把可见性切成收起，那一次不会再触发尺寸变化；
        '不补这一次收尾定位的话，返回键会先停在半路，等下次事件才"瞬移"到位。
        ScheduleFloatingBackSettle()
    End Sub

    ''' <summary>附加按钮尺寸稳定后（动画 200ms 左右）再定位一次。</summary>
    Private _FloatingBackSettleTimer As Threading.DispatcherTimer

    Private Sub ScheduleFloatingBackSettle()
        Try
            If _FloatingBackSettleTimer Is Nothing Then
                _FloatingBackSettleTimer = New Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(260)}
                AddHandler _FloatingBackSettleTimer.Tick,
                    Sub(Sender As Object, Args As EventArgs)
                        _FloatingBackSettleTimer.Stop()
                        RepositionFloatingBack()
                    End Sub
            End If
            _FloatingBackSettleTimer.Stop()
            _FloatingBackSettleTimer.Start()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 根据浮动返回键是否可见调整消息弹窗高度：
    ''' 返回键出现在左下角时抬高弹窗避让，返回键隐藏时回落，减少对页面内容的遮挡。
    ''' </summary>
    ''' <summary>是否应该显示浮动返回键（与 Popup 实际开关状态分开记录）。</summary>
    Private _FloatingBackWanted As Boolean = False

    ''' <summary>
    ''' 提示气泡与浮动返回键都承载在独立的 Popup 窗口里，属于"另一个窗口"：
    ''' 启动器不处于激活状态（切到别的程序、最小化）时必须收起，否则会浮在别人上面。
    ''' </summary>
    Private Sub SyncOverlayPopups()
        Try
            Dim Active As Boolean = IsActive AndAlso WindowState <> WindowState.Minimized AndAlso Visibility = Visibility.Visible AndAlso Not IsSleeping
            '先把坐标算好、再打开：反过来的话 Popup 会先用上一次的旧坐标显示一帧，
            '看起来就是气泡跑到启动器外面去了，动一下窗口才回位。
            RepositionHintPopup()
            If PopHint IsNot Nothing Then PopHint.IsOpen = Active
            If PopFloatingBack IsNot Nothing Then PopFloatingBack.IsOpen = Active AndAlso _FloatingBackWanted
        Catch ex As Exception
            Logger.Warn(ex, "同步浮层弹窗状态失败")
        End Try
    End Sub

    Private Sub FrmMain_OverlayStateChanged(sender As Object, e As EventArgs) Handles Me.Activated, Me.Deactivated
        SyncOverlayPopups()
    End Sub

    Private Sub FrmMain_OverlayVisibleChanged(sender As Object, e As DependencyPropertyChangedEventArgs) Handles Me.IsVisibleChanged
        SyncOverlayPopups()
    End Sub

    Private Sub UpdateHintOffset()
        '气泡位置统一由 RepositionHintPopup / PlacePopupOnContent 按内容区实时计算，
        '这里保留入口，避免调用点散落。
        RepositionHintPopup()
    End Sub

    Private Sub BtnRailToggle_Click() Handles BtnRailToggle.Click
        IsRailCollapsed = Not IsRailCollapsed
        RefreshRailLayout(True)
        Settings.Set("UiNavCollapsed", IsRailCollapsed)
        Logger.Trace($"左侧导航栏{(If(IsRailCollapsed, "收起", "展开"))}")
    End Sub
    ''' <summary>
    ''' 刷新左侧导航栏的皮肤头像：固定显示全局账户，不随当前版本选中的账户变化。
    ''' </summary>
    Public Sub RefreshAccountAvatar()
        Try
            If ImgAvatarHead Is Nothing Then Return
            ImgAvatarHead.SetSkin(PageLaunchLeft.GetDefaultAccountSkin())
            '还没选过全局账号时，角落这颗头像的说明直接告诉人去选一个
            Try
                If BtnAvatar IsNot Nothing Then
                    Dim GlobalRef = AccountPool.GetDefaultAccount()
                    BtnAvatar.ToolTip = If(GlobalRef Is Nothing, "选择一个全局账号", $"全局账号：{GlobalRef.Name}（点击切换）")
                End If
            Catch
            End Try
        Catch ex As Exception
            Logger.Warn(ex, "刷新导航栏头像失败")
        End Try
    End Sub
    '导航栏头像：切换全局账户（不跳转页面）
    Private Sub BtnAvatar_Click() Handles BtnAvatar.Click
        PageLaunchLeft.ShowGlobalAccountSwitcher()
    End Sub

    '背景图片与标题栏
    Public Shared Sub UpdateBackgroundAndTitleBar(Value) '从设置更新
        If FrmMain Is Nothing OrElse Not FrmMain.IsLoaded Then Return
        FrmMain.UpdateBackgroundAndTitleBar()
    End Sub
    '背景图片模糊：预渲染相关状态
    ''' <summary>未被模糊的原始背景图。</summary>
    Private _BgOrigin As ImageSource = Nothing
    ''' <summary>预渲染出来的模糊背景图（缓存）。</summary>
    Private _BgBlurred As ImageSource = Nothing
    ''' <summary>缓存对应的模糊半径。</summary>
    Private _BgBlurredRadius As Double = -1
    ''' <summary>拖动模糊滑块时的重建防抖。</summary>
    Private _BgBlurTimer As Windows.Threading.DispatcherTimer = Nothing

    Public Sub UpdateBackgroundAndTitleBar()
        Logger.Trace("从设置更新背景图片与标题栏样式")
        '背景图片透明度
        ImgBack.Opacity = Settings.Get(Of Integer)("UiBackgroundOpacity") / 1000
        '认一下当前画刷里的图是哪一张：
        '如果它就是我们上一次预渲染出来的模糊图，说明原图没换；否则就是新图，缓存作废。
        Dim Brush As ImageBrush = TryCast(ImgBack.Background, ImageBrush)
        If Brush Is Nothing Then
            _BgOrigin = Nothing
            _BgBlurred = Nothing
            _BgBlurredRadius = -1
        ElseIf Brush.ImageSource IsNot Nothing AndAlso Not ReferenceEquals(Brush.ImageSource, _BgBlurred) AndAlso Not ReferenceEquals(Brush.ImageSource, _BgOrigin) Then
            _BgOrigin = Brush.ImageSource
            _BgBlurred = Nothing
            _BgBlurredRadius = -1
        End If
        Dim Origin As ImageSource = _BgOrigin
        '背景图片模糊：改成一次性预渲染，彻底避免逐帧执行 BlurEffect
        '（分层窗口只能软件渲染，逐帧模糊是整个界面最贵的一笔开销）
        Dim BlurRadius As Double = Settings.Get(Of Integer)("UiBackgroundBlur") + 1
        Dim UseBlur As Boolean = BlurRadius > 1 AndAlso Origin IsNot Nothing
        If Not UseBlur Then
            ImgBack.Effect = Nothing
            ImgBack.Margin = New Thickness(0)
            If Brush IsNot Nothing AndAlso Origin IsNot Nothing Then Brush.ImageSource = Origin
        End If
        '背景图片适应方式（智能判断必须基于原始图片尺寸，而不是缩小过的模糊图）
        Dim BackgroundType As Integer = Settings.Get(Of Integer)("UiBackgroundSuit")
        If Brush IsNot Nothing AndAlso Origin IsNot Nothing Then
            If BackgroundType = 0 Then
                '智能：当图片较小时平铺，较大时适应
                If Origin.Width < PanMain.ActualWidth / 2 AndAlso Origin.Height < PanMain.ActualHeight / 2 Then
                    BackgroundType = 4 '平铺
                Else
                    BackgroundType = 2 '适应
                End If
            End If
            Brush.Stretch = Stretch.UniformToFill
            Brush.TileMode = TileMode.None
            Brush.Viewport = New Rect(0, 0, 1, 1)
            Brush.ViewportUnits = BrushMappingMode.RelativeToBoundingBox
            Brush.AlignmentX = AlignmentX.Center
            Brush.AlignmentY = AlignmentY.Center
            Select Case BackgroundType
                Case 1 '中
                    Brush.Stretch = Stretch.None
                Case 3 '拉伸
                    Brush.Stretch = Stretch.Fill
                Case 4 '平铺
                    Brush.Stretch = Stretch.None
                    Brush.TileMode = TileMode.Tile
                    Brush.Viewport = New Rect(0, 0, Origin.Width, Origin.Height)
                    Brush.ViewportUnits = BrushMappingMode.Absolute

                Case 2 '适应
                Case 5 '左上
                    Brush.AlignmentX = AlignmentX.Left
                    Brush.AlignmentY = AlignmentY.Top
                Case 6 '右上
                    Brush.AlignmentX = AlignmentX.Right
                    Brush.AlignmentY = AlignmentY.Top
                Case 7 '左下
                    Brush.AlignmentX = AlignmentX.Left
                    Brush.AlignmentY = AlignmentY.Bottom
                Case 8 '右下
                    Brush.AlignmentX = AlignmentX.Right
                    Brush.AlignmentY = AlignmentY.Bottom
                Case 9 '左
                    Brush.AlignmentX = AlignmentX.Left
                    Brush.AlignmentY = AlignmentY.Center
                Case 10 '右
                    Brush.AlignmentX = AlignmentX.Right
                    Brush.AlignmentY = AlignmentY.Center
                Case 11 '上
                    Brush.AlignmentX = AlignmentX.Center
                    Brush.AlignmentY = AlignmentY.Top
                Case 12 '下
                    Brush.AlignmentX = AlignmentX.Center
                    Brush.AlignmentY = AlignmentY.Bottom
            End Select
        End If
        '应用模糊：能预渲染的一律预渲染，省掉逐帧的 BlurEffect
        If UseBlur Then ApplyBackgroundBlur(BlurRadius, BackgroundType)
        '标题栏标志（设置 → 个性化 → 标题栏：无 / 默认 / 文本 / 图片）
        PanTitleBadge.Visibility = Visibility.Collapsed
        ShapeTitleLogo.Visibility = Visibility.Collapsed
        LabTitleLogo.Visibility = Visibility.Collapsed
        Select Case Settings.Get(Of Integer)("UiLogoType")
            Case 0 '无：标题栏不放任何标志
                ImageTitleLogo.Visibility = Visibility.Collapsed
            Case 2 '文本：按设置里填写的文本显示（留空就是不放标志，与「无」一致）
                ImageTitleLogo.Visibility = Visibility.Collapsed
                LabTitleLogo.Visibility = Visibility.Visible
                LabTitleLogo.Text = If(Settings.Get(Of String)("UiLogoText"), "")
            Case 3 '图片：显示 YQL\Logo.png
                Dim LogoImagePath As String = Paths.Base & "YQL\Logo.png"
                If FileUtils.Exists(LogoImagePath) Then
                    Try
                        ImageTitleLogo.Source = Nothing '防止前后值相同导致不重新加载（#5628）
                        ImageTitleLogo.Source = LogoImagePath
                        ImageTitleLogo.Visibility = Visibility.Visible
                    Catch ex As Exception
                        Logger.Warn(ex, "显示标题栏图片失败")
                    End Try
                End If
                '图片缺失或读不出来时退回文字，避免标题栏留一片空白
                If ImageTitleLogo.Visibility <> Visibility.Visible Then
                    LabTitleLogo.Visibility = Visibility.Visible
                    LabTitleLogo.Text = "缘启"
                End If
            Case Else '默认：只显示「缘启」
                ImageTitleLogo.Visibility = Visibility.Collapsed
                LabTitleLogo.Visibility = Visibility.Visible
                LabTitleLogo.Text = "缘启"
        End Select
        FrmSetupUI?.CardLogo.TriggerForceResize()
    End Sub

    ''' <summary>
    ''' 应用背景模糊。能预渲染成位图的一律预渲染：
    ''' 背景图本身在运行期间几乎不变，而逐帧执行 BlurEffect 是软件渲染下最贵的一笔开销。
    ''' </summary>
    Private Sub ApplyBackgroundBlur(Radius As Double, BackgroundType As Integer)
        Try
            '「居中（原始尺寸）」与「平铺」两种模式下图片的像素尺寸本身有意义，
            '预渲染是缩过图的，会改变观感，这两种保持实时模糊。
            If BackgroundType = 1 OrElse BackgroundType = 4 OrElse _BgOrigin Is Nothing Then
                ImgBack.Margin = New Thickness(-Radius / 1.8)
                ImgBack.Effect = New Effects.BlurEffect With {.Radius = Radius}
                Return
            End If
            ImgBack.Effect = Nothing
            ImgBack.Margin = New Thickness(0)
            '命中缓存：直接换图，开销为零
            If _BgBlurred IsNot Nothing AndAlso Math.Abs(_BgBlurredRadius - Radius) < 0.5 Then
                ApplyBackgroundSource(_BgBlurred)
                Return
            End If
            '设置变化后再算：拖动模糊滑块时每一次都重算会让界面一顿一顿的
            If _BgBlurTimer Is Nothing Then
                _BgBlurTimer = New Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(200)}
                AddHandler _BgBlurTimer.Tick, AddressOf BackgroundBlurTimer_Tick
            End If
            _BgBlurTimer.Stop()
            _BgBlurTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "应用背景模糊失败")
        End Try
    End Sub

    Private Sub BackgroundBlurTimer_Tick(sender As Object, e As EventArgs)
        _BgBlurTimer.Stop()
        Try
            Dim Radius As Double = Settings.Get(Of Integer)("UiBackgroundBlur") + 1
            Dim Origin As ImageSource = _BgOrigin
            If Radius <= 1 OrElse Origin Is Nothing Then Return
            '模糊是纯像素运算，丢到线程池算：否则启动时的苏醒动画会被这几十毫秒卡一下
            Threading.Tasks.Task.Run(
                Sub()
                    Dim Result As ImageSource = Nothing
                    Try
                        Result = ModRenderPerf.CreateBlurredSource(Origin, Radius)
                    Catch ex As Exception
                        Logger.Warn(ex, "预渲染背景模糊失败")
                    End Try
                    RunInUi(
                        Sub()
                            Try
                                If Not ReferenceEquals(_BgOrigin, Origin) Then Return '期间换了图，本次结果作废
                                If Result Is Nothing Then
                                    '预渲染失败：退回实时模糊，至少保证观感
                                    ImgBack.Effect = New Effects.BlurEffect With {.Radius = Radius}
                                    ImgBack.Margin = New Thickness(-Radius / 1.8)
                                    Return
                                End If
                                _BgBlurred = Result
                                _BgBlurredRadius = Radius
                                ApplyBackgroundSource(Result)
                            Catch ex As Exception
                                Logger.Warn(ex, "应用预渲染的背景模糊失败")
                            End Try
                        End Sub)
                End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "启动背景模糊预渲染失败")
        End Try
    End Sub

    ''' <summary>把背景画刷的图换成指定的图（模糊前 / 模糊后）。</summary>
    Private Sub ApplyBackgroundSource(Source As ImageSource)
        If Source Is Nothing Then Return
        Dim Brush As ImageBrush = TryCast(ImgBack.Background, ImageBrush)
        If Brush Is Nothing Then Return
        If ReferenceEquals(Brush.ImageSource, Source) Then Return
        Brush.ImageSource = Source
    End Sub

#End Region

#Region "窗体事件"

    '==================== 浮层宿主 ====================
    ''' <summary>当前是否有浮层打开（Esc / Enter / 鼠标侧键都要先问它）。</summary>
    Public ReadOnly Property IsOverlayOpen As Boolean
        Get
            Return PanPopup IsNot Nothing AndAlso PanPopup.Children.Count > 0
        End Get
    End Property

    ''' <summary>把浮层挂到页面上方。允许后台线程发起。</summary>
    Public Sub ShowOverlay(Content As FrameworkElement)
        RunInUi(
            Sub()
                Try
                    If PanPopup Is Nothing OrElse Content Is Nothing Then Return
                    PanPopup.Children.Clear()
                    PanPopup.Children.Add(Content)
                    PanPopup.Visibility = Visibility.Visible
                Catch ex As Exception
                    Logger.Error(ex, "显示浮层失败")
                End Try
            End Sub)
    End Sub

    ''' <summary>摘掉浮层。由浮层自己的收尾动画在最后一帧调用。</summary>
    Public Sub ClearOverlay()
        RunInUi(
            Sub()
                Try
                    If PanPopup Is Nothing Then Return
                    PanPopup.Children.Clear()
                    PanPopup.Visibility = Visibility.Collapsed
                Catch ex As Exception
                    Logger.Warn(ex, "关闭浮层失败")
                End Try
            End Sub)
    End Sub

    '按键事件
    Private Sub FormMain_KeyDown(sender As Object, e As KeyEventArgs) Handles Me.KeyDown
        '休眠态下只有 ESC 有意义：其余按键一律吞掉，避免误触页面切换或启动游戏
        If IsSleeping Then
            If e.Key = Key.Escape Then ExitImmersiveMode()
            e.Handled = True
            Return
        End If
        If e.IsRepeat Then Return
        '修复按下 Alt 后误认为弹出系统菜单导致的冻结
        If e.SystemKey = Key.LeftAlt OrElse e.SystemKey = Key.RightAlt Then e.Handled = True
        '在有弹窗时：回车选择第一个，Esc 选择最后一个
        If PanMsg.Children.Any Then
            If e.Key = Key.Enter Then
                CType(PanMsg.Children(0), Object).Btn1_Click()
            ElseIf e.Key = Key.Escape Then
                Dim Msg As Object = PanMsg.Children(0)
                '记一笔：微软登录弹窗被 Esc 关掉时，至少能从日志里看出是键盘关的而不是别的东西
                Logger.Info($"关闭弹窗（Esc，{Msg.GetType().Name}）")
                If TypeOf Msg IsNot MyMsgInput AndAlso TypeOf Msg IsNot MyMsgSelect AndAlso Msg.Btn3.Visibility = Visibility.Visible Then
                    Msg.Btn3_Click()
                ElseIf Msg.Btn2.Visibility = Visibility.Visible Then
                    Msg.Btn2_Click()
                Else
                    Msg.Btn1_Click()
                End If
            End If
            Return
        End If

        '==========================
        ' 在没有弹窗时：继续检查……
        '==========================

        '浮层打开时，Esc / Enter 先收浮层：别让它们冒泡成「返回上一页」或「启动游戏」
        If IsOverlayOpen Then
            If e.Key = Key.Escape OrElse e.Key = Key.Enter Then
                Dim Overlay As Object = PanPopup.Children(0)
                If TypeOf Overlay Is MySaveListDialog Then
                    CType(Overlay, MySaveListDialog).CloseDialog()
                ElseIf TypeOf Overlay Is MySkinCapeDialog Then
                    CType(Overlay, MySkinCapeDialog).CloseDialog()
                Else
                    ClearOverlay()
                End If
                e.Handled = True
            End If
            Return
        End If

        '按 ESC 取消启动，或返回上一级
        If e.Key = Key.Escape Then
            If PageCurrent = FormMain.PageType.Launch AndAlso McLaunchLoader.State = LoadState.Loading Then
                FrmLaunchLeft.BtnCancel_Click()
                Return
            End If
            TriggerPageBack()
        End If
        '更改隐藏版本可见性
        If e.Key = Key.F11 AndAlso PageCurrent = FormMain.PageType.InstanceSelect Then
            FrmSelectRight.ShowHidden = Not FrmSelectRight.ShowHidden
            LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun, MaxDepth:=1, ExtraPath:="versions\")
            Return
        End If
        '更改功能隐藏可见性
        If e.Key = Key.F12 Then
            PageSetupUI.HiddenForceShow = Not PageSetupUI.HiddenForceShow
            If PageSetupUI.HiddenForceShow Then
                Hint("功能隐藏设置已暂时关闭！", HintType.Green)
            Else
                Hint("功能隐藏设置已重新开启！", HintType.Green)
            End If
            PageSetupUI.HiddenRefresh()
            Return
        End If
        '按 F5 刷新页面
        If e.Key = Key.F5 Then
            If TypeOf PageLeft Is IRefreshable Then CType(PageLeft, IRefreshable).Refresh()
            If TypeOf PageRight Is IRefreshable Then CType(PageRight, IRefreshable).Refresh()
            Return
        End If
        '调用启动游戏
        If e.Key = Key.Enter AndAlso PageCurrent = FormMain.PageType.Launch Then
            If IsAprilEnabled AndAlso Not IsAprilGiveup Then
                Hint("木大！")
            Else
                FrmLaunchLeft.LaunchButtonClick()
            End If
        End If
    End Sub
    Private Sub FormMain_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseDown
        '休眠态下点一下就返回，不处理侧键返回
        If IsSleeping Then Return
        '鼠标侧键返回上一级
        If FrmMain.PanMsg.Children.Count > 0 OrElse WaitingMyMsgBox.Any Then Return '弹窗中（#5513）
        If IsOverlayOpen Then Return '浮层打开时侧键不返回
        If e.ChangedButton = MouseButton.XButton1 OrElse e.ChangedButton = MouseButton.XButton2 Then TriggerPageBack()
    End Sub

    Private Sub TriggerPageBack()
        If PageCurrent = PageType.Download AndAlso PageCurrentSub = PageSubType.DownloadInstall AndAlso FrmDownloadInstall.IsInSelectPage Then
            FrmDownloadInstall.ExitSelectPage()
        Else
            PageBack()
        End If
    End Sub

    '切回窗口
    Private Sub FormMain_Activated() Handles Me.Activated
        '切回窗口时自动刷新
        Try
            If PageCurrent = PageType.InstanceSetup AndAlso PageCurrentSub = PageSubType.InstanceMod Then
                'Mod 管理
                FrmInstanceMod.ReloadModList()
            ElseIf PageCurrent = PageType.InstanceSetup AndAlso (PageCurrentSub = PageSubType.InstanceSetup OrElse PageCurrentSub = PageSubType.InstanceExport) Then
                '更新当前选用的 Java
                PageInstanceLeft.ReloadCurrentJava()
            ElseIf PageCurrent = PageType.InstanceSelect Then
                '版本选择
                LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.RunOnUpdated, MaxDepth:=1, ExtraPath:="versions\")
            End If
        Catch ex As Exception
            Logger.Error(ex, "切回窗口时出错")
        End Try
        '读取剪贴板，自动加入联机房间
        If PageLinkMain.LinkState <> PageLinkMain.LinkStates.Waiting Then Return '已启动联机
        If PageCurrent = PageType.Link Then Return '已在联机界面
        Dim Code = ClipboardGetText() : If Code Is Nothing Then Return '剪贴板无文本
        If Settings.Get(Of String)("LinkLastAutoJoinInviteCode") = Code Then Return
        If PageLinkMain.ValidateCodeFormat(Code) IsNot Nothing Then Return '不是邀请码
        Settings.Set("LinkLastAutoJoinInviteCode", Code)
        RunInThread(
        Sub()
            If MyMsgBox("嘿，是否使用复制的邀请码加入房间？", "加入联机房间", "加入", "取消") = 2 Then Return '防止弹窗阻碍主线程，所以必须放在工作线程
            RunInUi(
            Sub()
                PageLinkMain.Join(Code)
                ClipboardSet(Nothing, False)
            End Sub)
        End Sub)
    End Sub

    '文件拖放
    Private Sub HandleDrag(sender As Object, e As DragEventArgs)
        Try
            If e.Handled AndAlso (e.Effects <> DragDropEffects.None) Then Return
            e.Handled = True
            '缓存
            Static PrevData As IDataObject, PrevEffects As DragDropEffects
            If e.Data Is PrevData Then
                e.Effects = PrevEffects
                Return
            End If
            '确定拖放效果
            e.Effects = DragDropEffects.None
            If e.Data.GetDataPresent(DataFormats.Text) Then
                Dim Str As String = e.Data.GetData(DataFormats.Text)
                If Str.StartsWithF("authlib-injector:yggdrasil-server:") Then
                    e.Effects = DragDropEffects.Copy
                ElseIf Str.StartsWithF("file:///") Then
                    e.Effects = DragDropEffects.Copy
                End If
            ElseIf e.Data.GetDataPresent(DataFormats.FileDrop) Then
                Dim Files As String() = e.Data.GetData(DataFormats.FileDrop)
                If Files IsNot Nothing AndAlso Files.Length > 0 Then
                    e.Effects = DragDropEffects.Link
                End If
            End If
            PrevData = e.Data
            PrevEffects = e.Effects
            Logger.Trace($"设置拖放类型：{e.Effects}")
        Catch ex As Exception
            Logger.Error(ex, "处理拖放时出错")
        End Try
    End Sub
    Private Sub FrmMain_Drop(sender As Object, e As DragEventArgs) Handles Me.Drop
        Try
            ShowWindowToTop()
            If e.Data.GetDataPresent(DataFormats.Text) Then
                '获取文本
                Try
                    Dim Str As String = e.Data.GetData(DataFormats.Text)
                    Logger.Trace($"接受文本拖拽：{Str}")
                    If Str.StartsWithF("authlib-injector:yggdrasil-server:") Then
                        'Authlib 拖拽
                        e.Handled = True
                        e.Effects = DragDropEffects.Copy
                        Dim AuthlibServer As String = StringUtils.FormUrlUnescape(Str.Substring("authlib-injector:yggdrasil-server:".Length))
                        Logger.Trace($"Authlib 拖拽：{AuthlibServer}")
                        If Not String.IsNullOrEmpty(New ValidateHttp().Validate(AuthlibServer)) Then
                            Hint($"输入的 Authlib 验证服务器不符合网址格式（{AuthlibServer}）！", HintType.Red)
                            Return
                        End If
                        Dim Target = If(PageCurrent = PageType.InstanceSetup, PageInstanceLeft.Instance, McInstanceSelected)
                        If Target Is Nothing Then
                            Hint("请先下载游戏，再设置第三方登录！", HintType.Red)
                            Return
                        End If
                        If AuthlibServer = "https://littleskin.cn/api/yggdrasil" Then
                            'LittleSkin
                            If MyMsgBox($"是否要在版本 {Target.Name} 中开启 LittleSkin 登录？" & vbCrLf &
                                        "你可以在 版本设置 → 设置 → 服务器选项 中修改登录方式。", "第三方登录开启确认", "确定", "取消") = 2 Then
                                Return
                            End If
                            Settings.Set("VersionServerLogin", 4, Instance:=Target)
                            Settings.Set("VersionServerAuthServer", "https://littleskin.cn/api/yggdrasil", Instance:=Target)
                            Settings.Set("VersionServerAuthRegister", "https://littleskin.cn/auth/register", Instance:=Target)
                            Settings.Set("VersionServerAuthName", "LittleSkin 登录", Instance:=Target)
                        Else
                            '第三方 Authlib 服务器
                            If MyMsgBox($"是否要在版本 {Target.Name} 中开启第三方登录？" & vbCrLf &
                                        $"登录服务器：{AuthlibServer}" & vbCrLf & vbCrLf &
                                        "你可以在 版本设置 → 设置 → 服务器选项 中修改登录方式。", "第三方登录开启确认", "确定", "取消") = 2 Then
                                Return
                            End If
                            Settings.Set("VersionServerLogin", 4, Instance:=Target)
                            Settings.Set("VersionServerAuthServer", AuthlibServer, Instance:=Target)
                            Settings.Set("VersionServerAuthRegister", AuthlibServer.Replace("api/yggdrasil", "auth/register"), Instance:=Target)
                            Settings.Set("VersionServerAuthName", "", Instance:=Target)
                        End If
                        If PageCurrent = PageType.InstanceSetup AndAlso PageCurrentSub = PageSubType.InstanceSetup Then
                            '正在服务器选项页，需要刷新设置项显示
                            FrmInstanceSetup.Reload()
                        ElseIf PageCurrent = PageType.Launch Then
                            '正在主页，需要刷新左边栏
                            FrmLaunchLeft.RefreshPage(True, False)
                        End If
                    ElseIf Str.StartsWithF("file:///") Then
                        '文件拖拽（例如从浏览器下载窗口拖入）
                        Dim FilePath = Net.WebUtility.UrlDecode(Str).Substring("file:///".Length).Replace("/", "\")
                        e.Handled = True
                        e.Effects = DragDropEffects.Copy
                        FileDrag(New List(Of String) From {FilePath})
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "无法接取文本拖拽事件")
                    Return
                End Try
            ElseIf e.Data.GetDataPresent(DataFormats.FileDrop) Then
                '获取文件并检查
                Dim FilePathRaw = e.Data.GetData(DataFormats.FileDrop)
                If FilePathRaw Is Nothing Then '#2690
                    Hint("请将文件解压后再拖入！", HintType.Red)
                    Return
                End If
                e.Handled = True
                e.Effects = DragDropEffects.Link
                FileDrag(CType(FilePathRaw, IEnumerable(Of String)))
            End If
        Catch ex As Exception
            Logger.Error(ex, "接取拖拽事件失败")
        End Try
    End Sub
    Private Sub FileDrag(FilePathList As IEnumerable(Of String))
        RunInNewThread(
        Sub()
            Dim FilePath As String = FilePathList.First
            Logger.Warn($"接受文件拖拽：{FilePath}{If(FilePathList.Any, $" 等 {FilePathList.Count} 个文件", "")}")
            '基础检查
            If DirectoryUtils.Exists(FilePathList.First) AndAlso Not FileUtils.Exists(FilePathList.First) Then
                Hint("请拖入一个文件，而非文件夹！", HintType.Red)
                Return
            ElseIf Not FileUtils.Exists(FilePathList.First) Then
                Hint("拖入的文件不存在：" & FilePathList.First, HintType.Red)
                Return
            End If
            '多文件拖拽
            Dim PathList As List(Of String) = FilePathList.ToList()
            If FilePathList.Count > 1 Then
                '必须要求全部为 jar 文件
                For Each File In PathList
                    If Not {"jar", "litemod", "disabled", "old"}.Contains(PathUtils.GetExtension(File)) Then
                        Hint("一次请只拖入一个文件！", HintType.Red)
                        Return
                    End If
                Next
            End If
            '主页
            Dim Extension As String = PathUtils.GetExtension(FilePath)
            If Extension = "xaml" Then
                Logger.Info("文件后缀为 XAML，作为主页加载")
                Dim CustomPath As String = Settings.Get(Of String)("UiCustomLocal")
                If String.IsNullOrWhiteSpace(CustomPath) Then CustomPath = Paths.Base & "YQL\Custom.xaml"
                If FileUtils.Exists(CustomPath) Then
                    If MyMsgBox("已存在一个主页文件，是否要将它覆盖？", "覆盖确认", "覆盖", "取消") = 2 Then
                        Return
                    End If
                End If
                FileUtils.Copy(FilePath, CustomPath)
                RunInUi(
                Sub()
                    Settings.Set("UiCustomType", 1)
                    FrmLaunchRight.ForceRefresh()
                    Hint("已加载主页自定义文件！", HintType.Green)
                End Sub)
                Return
            End If
            '安装 Mod
            If PageInstanceMod.InstallMods(PathList) Then Return
            '安装整合包
            If {"zip", "rar", "mrpack"}.Any(Function(t) t = Extension) Then '部分压缩包是 zip 格式但后缀为 rar，总之试一试
                Hint("正在读取压缩包……")
                Try
                    Logger.Info("文件为压缩包，尝试作为整合包安装")
                    ModpackInstall(FilePath)
                    RunInUi(Sub() FrmMain.PageChange(FormMain.PageType.TaskManager))
                    Return
                Catch ex As Exception
                    If ex.IsCanceled Then Return
                    '安装失败，继续往后尝试
                End Try
            End If
            'RAR 处理
            If Extension = "rar" Then
                Hint("缘启无法处理 rar 格式的压缩包，请在解压后重新压缩为 zip 格式再试！", HintType.Red)
                Return
            End If
            '错误报告分析
            Try
                Logger.Info("尝试进行错误报告分析")
                Dim Analyzer As New CrashAnalyzer
                Analyzer.Import(FilePath)
                If Not Analyzer.Prepare() Then Exit Try
                Analyzer.Analyze()
                Analyzer.Output(True, New List(Of String))
                Return
            Catch ex As Exception
                Logger.Error(ex, "自主错误报告分析失败")
            End Try
            '未知操作
            Hint("缘启无法确定适合的操作……", HintType.Red)
        End Sub, "文件拖拽")
    End Sub

    '接受到 Windows 窗体事件
    Public IsSystemTimeChanged As Boolean = False
    <Runtime.InteropServices.StructLayout(Runtime.InteropServices.LayoutKind.Sequential)>
    Private Structure NativePoint
        Public X As Integer
        Public Y As Integer
    End Structure
    <Runtime.InteropServices.StructLayout(Runtime.InteropServices.LayoutKind.Sequential)>
    Private Structure MinMaxInfo
        Public ptReserved As NativePoint
        Public ptMaxSize As NativePoint
        Public ptMaxPosition As NativePoint
        Public ptMinTrackSize As NativePoint
        Public ptMaxTrackSize As NativePoint
    End Structure
    Private Function WndProc(hwnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr, ByRef handled As Boolean) As IntPtr
        If msg = 30 Then
            Dim NowDate = Date.Now
            If NowDate.Date = ApplicationOpenTime.Date Then
                Logger.Info($"系统时间微调为：{NowDate.ToLongDateString} {NowDate.ToLongTimeString}")
                IsSystemTimeChanged = False
            Else
                Logger.Info($"系统时间修改为：{NowDate.ToLongDateString} {NowDate.ToLongTimeString}")
                IsSystemTimeChanged = True
            End If
        ElseIf msg = &H24 Then 'WM_GETMINMAXINFO：让无边框窗口最大化时贴合工作区
            Try
                Dim Info = CType(Runtime.InteropServices.Marshal.PtrToStructure(lParam, GetType(MinMaxInfo)), MinMaxInfo)
                Dim Area = Windows.Forms.Screen.FromHandle(hwnd).WorkingArea
                Info.ptMaxPosition.X = Area.Left
                Info.ptMaxPosition.Y = Area.Top
                Info.ptMaxSize.X = Area.Width
                Info.ptMaxSize.Y = Area.Height
                Runtime.InteropServices.Marshal.StructureToPtr(Info, lParam, True)
            Catch ex As Exception
                Logger.Warn(ex, "处理窗口最大化尺寸失败")
            End Try
        ElseIf msg = &H20B Then 'WM_XBUTTONDOWN：鼠标侧键
            Try
                Dim XButton As Integer = CInt(wParam.ToInt64() And &HFFFF)
                If XButton = 1 Then 'XBUTTON1（后退）
                    SideButtonBack()
                    handled = True
                ElseIf XButton = 2 Then 'XBUTTON2（前进）
                    SideButtonForward()
                    handled = True
                End If
            Catch ex As Exception
                Logger.Warn(ex, "处理鼠标侧键失败")
            End Try
        ElseIf msg = &H112 Then 'WM_SYSCOMMAND：任务栏点击最小化窗口时由系统发出还原请求
            Dim Cmd As Integer = wParam.ToInt32() And &HFFF0
            If Cmd = &HF020 Then 'SC_MINIMIZE
                Logger.Info("窗口最小化")
            ElseIf Cmd = &HF120 Then 'SC_RESTORE
                '分层 + 无边框窗口在还原时偶尔会把这次请求丢掉，
                '表现就是"点一次任务栏没反应、要再点一次才出来"。
                '这里不指望 WPF 自己处理，默认处理之后再补一次 Win32 级别的还原。
                ScheduleRestoreIfStillMinimized("SC_RESTORE")
            End If
        ElseIf msg = &H6 Then 'WM_ACTIVATE：窗口被激活却仍是最小化，也是同一种"还原请求被吞"
            If (wParam.ToInt32() And &HFFFF) <> 0 Then ScheduleRestoreIfStillMinimized("WM_ACTIVATE")
        ElseIf msg = 400 * 16 + 2 Then
            Logger.Info($"收到置顶信息：{hwnd.ToInt64}")
            '窗口尚未加载完成时也要把可见性与窗口状态修好，否则会出现「点了一次没反应」
            ShowWindowToTop()
            handled = True
        End If
        Return IntPtr.Zero
    End Function

    '窗口隐藏与置顶
    ''' <summary>
    ''' 任务栏点击还原时，系统发出的 SC_RESTORE / WM_ACTIVATE 有可能被"样式重建"打断而丢掉，
    ''' 表现就是点一次没反应、要再点一次才出来。这里等默认处理跑完再看一眼：
    ''' 如果窗口还停在最小化，就自己补一次 Win32 还原。窗口已经出来的话什么都不做。
    ''' </summary>
    Private Sub ScheduleRestoreIfStillMinimized(Reason As String)
        Try
            Dispatcher.BeginInvoke(New Action(
                Sub()
                    Try
                        If WindowState <> WindowState.Minimized Then Return
                        Logger.Info($"窗口还原请求（{Reason}）没有生效，补一次 Win32 还原")
                        RestoreWindowNative(New Interop.WindowInteropHelper(Me).Handle)
                        WindowState = WindowState.Normal
                        Activate()
                    Catch ex As Exception
                        Logger.Warn(ex, "补还原窗口失败")
                    End Try
                End Sub), Windows.Threading.DispatcherPriority.Background)
        Catch ex As Exception
        End Try
    End Sub

    Private _Hidden As Boolean = False
    Public Property Hidden As Boolean
        Get
            Return _Hidden
        End Get
        Set(value As Boolean)
            If _Hidden = value Then Return
            _Hidden = value
            If value Then
                '隐藏
                Left -= 10000
                ShowInTaskbar = False
                Visibility = Visibility.Hidden
                Logger.Trace($"窗口已隐藏，位置：({Left},{Top})")
            Else
                '取消隐藏
                If Left < -2000 Then Left += 10000
                '游戏还在跑的时候只把窗口显示出来，不抢前台：
                '抢前台会让启动器直接盖到游戏窗口上（"游戏画面出来之后启动器突然挡在前面"）。
                ShowWindowToTop(StealForeground:=Not ModWatcher.HasRunningMinecraft)
            End If
        End Set
    End Property
    ''' <summary>
    ''' 把当前窗口拖到最前面。
    ''' <paramref name="StealForeground"/> 为 False 时只把窗口显示出来，不抢前台、也不做置顶抖动——
    ''' 游戏正在跑的时候抢前台会把启动器盖到游戏窗口上。
    ''' </summary>
    Public Sub ShowWindowToTop(Optional StealForeground As Boolean = True)
        RunInUi(
        Sub()
            Try
                '先把被"隐藏到屏幕外"的窗口挪回来，再处理显示状态
                If Left < -2000 Then Left += 10000
                _Hidden = False
                Visibility = Visibility.Visible
                ShowInTaskbar = True
                WindowState = WindowState.Normal
                Dim Hwnd As IntPtr = New Interop.WindowInteropHelper(Me).Handle
                '系统级还原（最小化时只改 WindowState 有时不会真正出现）
                RestoreWindowNative(Hwnd, Activate:=StealForeground)
                If StealForeground Then
                    Logger.Info($"把启动器提到最前（游戏运行中={ModWatcher.HasRunningMinecraft}，调用 {ShowWindowCaller()}）")
                    '用 Win32 置顶再取消：WPF 里连续写 Topmost = True / False 会被合并，
                    '偶尔留下永久置顶，表现就是启动器一直盖着游戏窗口
                    SetWindowTopmost(Hwnd, True) '偶尔 SetForegroundWindow 失效
                    SetWindowTopmost(Hwnd, False)
                    SetForegroundWindow(Hwnd)
                    Activate()
                    Focus()
                End If
                Logger.Trace($"窗口已置顶，位置：({Left}, {Top}), {Width} x {Height}")
            Catch ex As Exception
                Logger.Warn(ex, "窗口置顶失败")
            End Try
        End Sub)
    End Sub

    ''' <summary>记录一次「把启动器提到最前」是谁触发的，便于定位"启动器忽然盖住游戏"。</summary>
    Private Function ShowWindowCaller() As String
        Try
            Dim St As New Diagnostics.StackTrace(2, False)
            Dim Parts As New List(Of String)
            For i As Integer = 0 To Math.Min(3, St.FrameCount - 1)
                Dim F As Diagnostics.StackFrame = St.GetFrame(i)
                If F Is Nothing Then Continue For
                Dim M As Reflection.MethodBase = F.GetMethod()
                If M Is Nothing Then Continue For
                Dim TypeName As String = If(M.DeclaringType Is Nothing, "?", M.DeclaringType.Name)
                Parts.Add(TypeName & "." & M.Name)
            Next
            Return String.Join(" ← ", Parts)
        Catch ex As Exception
            Return "?"
        End Try
    End Function

    ''' <summary>确保窗口不在最上层：启动游戏后把前台让给游戏窗口。</summary>
    Public Sub ClearWindowTopmost()
        RunInUi(
        Sub()
            Try
                SetWindowTopmost(New Interop.WindowInteropHelper(Me).Handle, False)
            Catch ex As Exception
                Logger.Warn(ex, "取消窗口置顶失败")
            End Try
        End Sub)
    End Sub

#End Region

#Region "切换页面"

    '页面种类与属性
    ''' <summary>
    ''' 页面种类。
    ''' 该枚举在自定义事件中使用，是公开 API 的一部分。
    ''' </summary>
    Public Enum PageType
        ''' <summary>
        ''' 启动。
        ''' </summary>
        Launch = 0
        ''' <summary>
        ''' 下载。
        ''' </summary>
        Download = 1
        ''' <summary>
        ''' 联机。
        ''' </summary>
        Link = 2
        ''' <summary>
        ''' 设置。
        ''' </summary>
        Setup = 3
        ''' <summary>
        ''' 更多。
        ''' </summary>
        Other = 4
        ''' <summary>
        ''' 版本选择。这是一个副页面。
        ''' </summary>
        InstanceSelect = 5
        ''' <summary>
        ''' 任务管理。这是一个副页面。
        ''' </summary>
        TaskManager = 6
        ''' <summary>
        ''' 版本设置。这是一个副页面。
        ''' </summary>
        InstanceSetup = 7
        ''' <summary>
        ''' 社区资源详情。这是一个副页面。
        ''' </summary>
        ResourceDetail = 8
        ''' <summary>
        ''' 帮助详情。这是一个副页面。
        ''' </summary>
        HelpDetail = 9
        ''' <summary>
        ''' 内嵌网页。这是一个副页面。
        ''' </summary>
        Web = 10
        ''' <summary>
        ''' 存档设置。这是一个副页面。
        ''' </summary>
        SaveInfo = 11
        ''' <summary>
        ''' 工具箱。顶级页面。
        ''' </summary>
        Tools = 12
        ''' <summary>
        ''' 种子地图。顶级页面。
        ''' </summary>
        SeedMap = 13
    End Enum
    ''' <summary>
    ''' 次要页面种类。其数值必须与 StackPanel 中的下标一致。
    ''' 该枚举在自定义事件中使用，是公开 API 的一部分。
    ''' </summary>
    Public Enum PageSubType
        [Default] = 0
        DownloadInstall = 0
        DownloadMod = 2
        DownloadPack = 3
        DownloadDataPack = 4
        DownloadResourcePack = 5
        DownloadShader = 6
        DownloadMap = 7
        SetupLaunch = 0
        SetupLink = 1
        SetupUI = 2
        SetupSystem = 3
        SetupGeneral = 4
        SetupAdvanced = 5
        LinkMain = 0
        OtherAbout = 0
        OtherTools = 1
        OtherColorText = 2
        OtherOreGuide = 3
        OtherGameStats = 4
        OtherCommandQuery = 5
        OtherDownload = 6
        OtherBrewingGuide = 7
        OtherModTranslate = 8
        InstanceOverall = 0
        InstanceSetup = 1
        InstanceModify = 2
        InstanceMod = 3
        InstanceModDisabled = 4
        InstanceExport = 5
    End Enum
    ''' <summary>
    ''' 获取次级页面的名称。若并非次级页面则返回空字符串，故可以以此判断是否为次级页面。
    ''' </summary>
    Private Function PageNameGet(Stack As PageStackData) As String
        Select Case Stack.Page
            Case PageType.InstanceSelect
                Return "版本管理"
            Case PageType.TaskManager
                Return "任务管理"
            Case PageType.InstanceSetup
                Return "版本设置 - " & If(PageInstanceLeft.Instance Is Nothing, "未知版本", PageInstanceLeft.Instance.Name)
            Case PageType.ResourceDetail
                Return CType(Stack.Additional(0), ResourceProject).TranslatedName
            Case PageType.HelpDetail
                Return CType(Stack.Additional(0), String)
            Case PageType.Web
                Return "网页"
            Case PageType.SaveInfo
                Return "存档详情"
            Case Else
                Return ""
        End Select
    End Function
    ''' <summary>
    ''' 获取页面在标题栏面包屑中显示的名称。
    ''' </summary>
    Public Function PageTitleText(Stack As PageStackData) As String
        Select Case Stack.Page
            Case PageType.Launch
                Return "启动"
            Case PageType.Download
                Return "下载"
            Case PageType.Link
                Return "联机"
            Case PageType.SeedMap
                Return "种子地图"
            Case PageType.Setup
                Return "设置"
            Case PageType.Other
                Return "更多"
            Case PageType.Tools
                Return "工具箱"
            Case PageType.InstanceSelect
                Return "版本管理"
            Case PageType.TaskManager
                Return "任务管理"
            Case PageType.InstanceSetup
                Return "版本设置"
            Case PageType.ResourceDetail
                Return "资源详情"
            Case PageType.HelpDetail
                Return "帮助"
            Case PageType.Web
                Return "网页"
            Case PageType.SaveInfo
                Return "存档详情"
            Case Else
                Return "启动"
        End Select
    End Function
    ''' <summary>
    ''' 刷新次级页面的名称。
    ''' </summary>
    Public Sub PageNameRefresh(Type As PageStackData)
        LabTitleInner.Text = PageNameGet(Type)
    End Sub
    ''' <summary>
    ''' 刷新次级页面的名称。
    ''' </summary>
    Public Sub PageNameRefresh()
        PageNameRefresh(PageCurrent)
    End Sub

    '页面状态存储
    ''' <summary>
    ''' 当前的主页面。
    ''' </summary>
    Public PageCurrent As PageStackData = PageType.Launch
    ''' <summary>
    ''' 上一个主页面。
    ''' </summary>
    Public PageLast As PageStackData = PageType.Launch
    ''' <summary>
    ''' 当前的子页面。
    ''' </summary>
    Public ReadOnly Property PageCurrentSub As PageSubType
        Get
            Select Case PageCurrent
                Case PageType.Download
                    If FrmDownloadLeft Is Nothing Then FrmDownloadLeft = New PageDownloadLeft
                    Return FrmDownloadLeft.PageID
                Case PageType.Setup
                    If FrmSetupLeft Is Nothing Then FrmSetupLeft = New PageSetupLeft
                    Return FrmSetupLeft.PageID
                Case PageType.Tools
                    If FrmToolsLeft Is Nothing Then FrmToolsLeft = New PageToolsLeft
                    Return FrmToolsLeft.PageID
                Case PageType.InstanceSetup
                    If FrmInstanceLeft Is Nothing Then FrmInstanceLeft = New PageInstanceLeft
                    Return FrmInstanceLeft.PageID
                Case Else
                    Return 0 '没有子页面
            End Select
        End Get
    End Property
    ''' <summary>
    ''' 上层页面的编号堆栈，用于返回。
    ''' </summary>
    Public PageStack As New List(Of PageStackData)
    Public Class PageStackData

        Public Page As PageType
        Public Additional As Object

        Public Overrides Function Equals(other As Object) As Boolean
            If other Is Nothing Then Return False
            If TypeOf other Is PageStackData Then
                Dim PageOther As PageStackData = other
                If Page <> PageOther.Page Then Return False
                If Additional Is Nothing Then
                    Return PageOther.Additional Is Nothing
                Else
                    Return PageOther.Additional IsNot Nothing AndAlso Additional.Equals(PageOther.Additional)
                End If
            ElseIf TypeOf other Is Integer Then
                If Page <> other Then Return False
                Return Additional Is Nothing
            Else
                Return False
            End If
        End Function
        Public Shared Operator =(left As PageStackData, right As PageStackData) As Boolean
            Return EqualityComparer(Of PageStackData).Default.Equals(left, right)
        End Operator
        Public Shared Operator <>(left As PageStackData, right As PageStackData) As Boolean
            Return Not left = right
        End Operator
        Public Shared Widening Operator CType(Value As PageType) As PageStackData
            Return New PageStackData With {.Page = Value}
        End Operator
        Public Shared Widening Operator CType(Value As PageStackData) As PageType
            Return Value.Page
        End Operator
    End Class
    Public PageLeft As MyPageLeft, PageRight As MyPageRight

    ' ==================== 休眠观赏页（全屏待机） ====================

    ''' <summary>
    ''' 休眠页是否覆盖任务栏。设计方案 §6.4 暂定「保留任务栏」，需要真全屏时把这里改成 True。
    ''' </summary>
    Public Property SleepCoverTaskbar As Boolean = False

    ''' <summary>
    ''' 休眠观赏页本体。它不在启动器窗口里，而是放在一个独立的置顶全屏窗口里 ——
    ''' 主窗口从头到尾尺寸一动不动，所以「窗口瞬间放大 / 缩小」这一类跳变从根上就不存在了。
    ''' </summary>
    Friend PanSleep As MySleepOverlay
    ''' <summary>承载休眠页的独立窗口，首次进入时创建，之后复用。</summary>
    Private _SleepWindow As Window

    Private _SleepActive As Boolean = False
    ''' <summary>正在播放退出过渡：这期间的重新进入请求要忽略，否则会打架。</summary>
    Private _SleepExiting As Boolean = False
    ''' <summary>进入前抓下的启动器画面，用来顶住独立窗口的第一帧。</summary>
    Private _SleepPhantom As BitmapSource
    ''' <summary>该画面在屏幕坐标系里的位置。</summary>
    Private _SleepPhantomRect As Rect
    ''' <summary>等休眠页真正绘出第一帧后再启动进场动画，避免动画在首帧前就被时间线吃掉。</summary>
    Private ReadOnly SleepEnterDelayTimer As New System.Windows.Threading.DispatcherTimer()
    Private _SleepEnterDelayHooked As Boolean
    Private _SleepEnterRenderHooked As Boolean
    Private _SleepEnterFrames As Integer
    Private _SleepEnterStarted As Boolean

    ''' <summary>
    ''' 是否正处在休眠观赏页（含进退场动画）。
    ''' 休眠态下 Alt+F4、关闭按钮、ESC 都先退出休眠，不会顺手把启动器关掉。
    ''' </summary>
    Public ReadOnly Property IsSleeping As Boolean
        Get
            Return _SleepActive
        End Get
    End Property

    ''' <summary>旧命名，保留以兼容已有调用。</summary>
    Public ReadOnly Property IsImmersive As Boolean
        Get
            Return _SleepActive
        End Get
    End Property

    ''' <summary>
    ''' 进入无标题栏的全屏休眠观赏页。主页右上角「全屏」按钮的唯一出口。
    ''' 页面本身没有任何操作：只有风景、时间、日期和当前版本，点一下任意处或按 ESC 返回。
    ''' 设计方案与预览见 docs\沉浸模式-设计方案.md 与 docs\immersive-preview.html。
    ''' </summary>
    ''' <param name="Options">预留的进入参数，目前未使用。</param>
    Public Sub EnterImmersiveMode(Optional Options As Object = Nothing)
        If _SleepActive OrElse _SleepExiting Then Return
        _SleepActive = True
        Try
            '先抓一帧启动器画面：独立窗口的第一帧画的就是「启动器还待在原地」，
            '两边完全一致，所以窗口出现的那一下看不出任何交接。
            _SleepPhantomRect = New Rect(Left, Top, Width, Height)
            _SleepPhantom = CaptureLauncherPhantom()

            Dim Area As Rect = GetSleepScreenArea()
            EnsureSleepWindow()
            Logger.Trace($"休眠页：目标区域 {Area.Left:0},{Area.Top:0} {Area.Width:0}x{Area.Height:0}，DPI 缩放 {GetDpiScale():0.##}")

            '尺寸在 Show 之前就定好：窗口一出现就是全屏，全程没有一次改尺寸
            _SleepWindow.Left = Area.Left
            _SleepWindow.Top = Area.Top
            _SleepWindow.Width = Area.Width
            _SleepWindow.Height = Area.Height
            '窗口底色是全透明的：先让空窗口出现，内容铺好并完成首帧绘制后再开始淡入
            PanSleep.Visibility = Visibility.Collapsed '先空着，等 Prepare 摆好再显出来
            If Not _SleepWindow.IsVisible Then _SleepWindow.Show()
            _SleepWindow.Activate()
            PanSleep.Prepare(McInstanceSelected, _SleepPhantom, PhantomRectOf(_SleepPhantomRect))
            _SleepWindow.UpdateLayout()
            ScheduleSleepEnter()
            Logger.Trace($"已进入休眠观赏页（窗口 {_SleepWindow.Left:0},{_SleepWindow.Top:0} {_SleepWindow.Width:0}x{_SleepWindow.Height:0}）")
        Catch ex As Exception
            CancelSleepEnterWait()
            Logger.Error(ex, "进入休眠观赏页失败", LogBehavior.Toast)
            ExitImmersiveMode()
        End Try
    End Sub

    ''' <summary>
    ''' 先让休眠页完成一次真实绘制，再启动进场动画。只调用 Show / UpdateLayout 并不会保证用户已经看到首帧；
    ''' 如果立刻 BeginAnimation，动画可能在第一帧出现前就走过一段，表现就是「直接切进全屏」。
    ''' </summary>
    Private Sub ScheduleSleepEnter()
        CancelSleepEnterWait()
        _SleepEnterFrames = 0
        _SleepEnterStarted = False

        If Not _SleepEnterRenderHooked Then
            _SleepEnterRenderHooked = True
            AddHandler System.Windows.Media.CompositionTarget.Rendering, AddressOf OnSleepEnterRendering
        End If
        If Not _SleepEnterDelayHooked Then
            _SleepEnterDelayHooked = True
            SleepEnterDelayTimer.Interval = TimeSpan.FromMilliseconds(360)
            AddHandler SleepEnterDelayTimer.Tick, AddressOf OnSleepEnterDelayTick
        End If
        SleepEnterDelayTimer.Start()
    End Sub

    ''' <summary>连续等到第二帧，确保第一帧已经交给合成器，再开始淡入。</summary>
    Private Sub OnSleepEnterRendering(sender As Object, e As EventArgs)
        If Not _SleepActive OrElse _SleepExiting Then
            CancelSleepEnterWait()
            Return
        End If
        _SleepEnterFrames += 1
        If _SleepEnterFrames >= 2 Then StartSleepEnterAnimation()
    End Sub

    ''' <summary>渲染事件在极少数环境里不触发时，仍让页面可靠显示出来。</summary>
    Private Sub OnSleepEnterDelayTick(sender As Object, e As EventArgs)
        StartSleepEnterAnimation()
    End Sub

    Private Sub StartSleepEnterAnimation()
        If _SleepEnterStarted Then Return
        If Not _SleepActive OrElse _SleepExiting OrElse PanSleep Is Nothing Then
            CancelSleepEnterWait()
            Return
        End If

        _SleepEnterStarted = True
        RemoveSleepEnterRenderWait()
        SleepEnterDelayTimer.Stop()
        Try
            PanSleep.PlayEnter()
        Catch ex As Exception
            Logger.Error(ex, "播放休眠观赏页进场动画失败", LogBehavior.Toast)
            ExitImmersiveMode()
        End Try
    End Sub

    Private Sub CancelSleepEnterWait()
        RemoveSleepEnterRenderWait()
        SleepEnterDelayTimer.Stop()
    End Sub

    Private Sub RemoveSleepEnterRenderWait()
        If Not _SleepEnterRenderHooked Then Return
        _SleepEnterRenderHooked = False
        RemoveHandler System.Windows.Media.CompositionTarget.Rendering, AddressOf OnSleepEnterRendering
    End Sub

    ''' <summary>创建休眠页窗口（只创建一次，之后复用）。</summary>
    Private Sub EnsureSleepWindow()
        If _SleepWindow IsNot Nothing Then Return
        If PanSleep Is Nothing Then PanSleep = New MySleepOverlay()
        _SleepWindow = New Window With {
            .WindowStyle = WindowStyle.None,
            .AllowsTransparency = True,
            .Background = Brushes.Transparent,
            .ShowInTaskbar = False,
            .ResizeMode = ResizeMode.NoResize,
            .WindowStartupLocation = WindowStartupLocation.Manual,
            .Topmost = True,
            .Cursor = Cursors.None,
            .Content = PanSleep}
        '跟着启动器走：休眠页压在启动器上面，启动器一关它也一起走
        _SleepWindow.Owner = Me
        AddHandler _SleepWindow.PreviewKeyDown, AddressOf SleepWindow_KeyDown
        AddHandler _SleepWindow.Closing, AddressOf SleepWindow_Closing
    End Sub

    ''' <summary>焦点在休眠页上时 ESC 直接返回（主窗口收不到这个按键）。</summary>
    Private Sub SleepWindow_KeyDown(sender As Object, e As KeyEventArgs)
        If Not _SleepActive Then Return
        If e.Key <> Key.Escape Then Return
        e.Handled = True
        ExitImmersiveMode()
    End Sub

    ''' <summary>休眠页上的 Alt+F4：先退出休眠，别把启动器一起带走。</summary>
    Private Sub SleepWindow_Closing(sender As Object, e As CancelEventArgs)
        If Not _SleepActive AndAlso Not _SleepExiting Then Return
        e.Cancel = True
        ExitImmersiveMode()
    End Sub

    ''' <summary>
    ''' 把「屏幕坐标里的一块矩形」换算成休眠页坐标：休眠页窗口就是整块屏幕区域，减掉窗口原点即可。
    ''' </summary>
    Private Function PhantomRectOf(Target As Rect) As Rect
        Dim OriginX As Double = 0, OriginY As Double = 0
        If _SleepWindow IsNot Nothing Then
            OriginX = _SleepWindow.Left
            OriginY = _SleepWindow.Top
        End If
        Return New Rect(Target.Left - OriginX, Target.Top - OriginY, Target.Width, Target.Height)
    End Function

    ''' <summary>抓一帧当前窗口画面。窗口尺寸变化时用它顶住画面，避免看到启动器被拉伸。</summary>
    Private Function CaptureLauncherPhantom() As BitmapSource
        Try
            Dim W As Integer = CInt(Math.Ceiling(ActualWidth))
            Dim H As Integer = CInt(Math.Ceiling(ActualHeight))
            If W <= 0 OrElse H <= 0 Then Return Nothing
            Dim Bitmap As New RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32)
            Bitmap.Render(PanBack)
            Bitmap.Freeze()
            Return Bitmap
        Catch ex As Exception
            Logger.Warn(ex, "休眠页：抓取启动器画面失败，改为直接切换")
            Return Nothing
        End Try
    End Function

    ''' <summary>当前窗口所在显示器的 DPI 缩放（1 表示 100%）。</summary>
    Private Function GetDpiScale() As Double
        Try
            Dim Source As PresentationSource = PresentationSource.FromVisual(Me)
            If Source IsNot Nothing AndAlso Source.CompositionTarget IsNot Nothing Then
                Dim M As Matrix = Source.CompositionTarget.TransformToDevice
                If M.M11 > 0 Then Return M.M11
            End If
        Catch
        End Try
        Return 1
    End Function

    ''' <summary>
    ''' 休眠页占用的屏幕区域（WPF 单位）。默认取工作区以保留任务栏，见 SleepCoverTaskbar。
    ''' </summary>
    Private Function GetSleepScreenArea() As Rect
        Try
            Dim Handle As IntPtr = New Interop.WindowInteropHelper(Me).Handle
            Dim Screen = System.Windows.Forms.Screen.FromHandle(Handle)
            Dim Bounds = If(SleepCoverTaskbar, Screen.Bounds, Screen.WorkingArea)
            'Screen 给的是物理像素，WPF 用 DIP，要按当前 DPI 换算
            Dim Scale As Double = GetDpiScale()
            Return New Rect(Bounds.Left / Scale, Bounds.Top / Scale, Bounds.Width / Scale, Bounds.Height / Scale)
        Catch ex As Exception
            Logger.Warn(ex, "获取休眠页屏幕区域失败，改用主屏工作区")
            Return SystemParameters.WorkArea
        End Try
    End Function

    ''' <summary>
    ''' 退出休眠观赏页。
    ''' 先播退出动画（启动器画面浮回原来的位置、风景淡出），等幻影已经盖住那个位置，
    ''' 再把整个休眠页窗口收起来 —— 启动器窗口一直就在那里没动过，所以看不出交接。
    ''' </summary>
    Public Sub ExitImmersiveMode()
        If Not _SleepActive Then Return
        _SleepActive = False
        _SleepExiting = True

        Try
            CancelSleepEnterWait()
            If PanSleep IsNot Nothing Then PanSleep.[End]()

            SleepSwapTimer.Stop()
            If Not _SleepSwapHooked Then
                _SleepSwapHooked = True
                SleepSwapTimer.Interval = TimeSpan.FromMilliseconds(350)
                AddHandler SleepSwapTimer.Tick, Sub() OnSleepSwapTick()
            End If
            SleepSwapTimer.Start()

            '兜底：万一中途出错没走到收尾，这里强制定时把休眠页收起来，否则它会一直盖在屏幕上
            Dim Guard As New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(900)}
            AddHandler Guard.Tick,
                Sub()
                    Guard.Stop()
                    If Not _SleepActive AndAlso _SleepExiting Then FinishExitImmersive()
                End Sub
            Guard.Start()
        Catch ex As Exception
            Logger.Error(ex, "退出休眠观赏页失败", LogBehavior.Toast)
            _SleepExiting = False
        End Try
    End Sub

    Private ReadOnly SleepSwapTimer As New System.Windows.Threading.DispatcherTimer()
    Private _SleepSwapHooked As Boolean

    Private Sub OnSleepSwapTick()
        SleepSwapTimer.Stop()
        FinishExitImmersive()
    End Sub

    ''' <summary>
    ''' 收起休眠页。这一帧屏幕上最后画的是「按原尺寸摆回原处的启动器画面」，
    ''' 而启动器窗口本来就在那个位置，所以收掉这一层等于什么都没变。
    ''' </summary>
    Private Sub FinishExitImmersive()
        If _SleepActive Then
            '过渡期间又被叫去休眠了，放弃这次收尾
            _SleepExiting = False
            Return
        End If
        Try
            If _SleepWindow IsNot Nothing Then
                _SleepWindow.Hide()
            End If
            If PanSleep IsNot Nothing Then PanSleep.Visibility = Visibility.Collapsed
            Activate()
            Logger.Trace($"已退出休眠观赏页（启动器窗口 {Left:0},{Top:0} {Width:0}x{Height:0}，{WindowState}）")
            '下次进场换一套，届时按需解码
            ModImmersiveAssets.ClearPanoramaCache()
        Catch ex As Exception
            Logger.Error(ex, "退出休眠观赏页失败", LogBehavior.Toast)
        Finally
            _SleepExiting = False
        End Try
    End Sub

    '引发实际页面切换的入口
    Private IsChangingPage As Boolean = False
    ''' <summary>
    ''' 切换页面，并引起对应选择 UI 的改变。
    ''' </summary>
    Public Sub PageChange(Stack As PageStackData, Optional SubType As PageSubType = PageSubType.Default)
        If PageNameGet(Stack) = "" Then
            '切换到主页面
            PageChangeExit()
            IsChangingPage = True '防止下面的勾选直接触发了 PageChangeActual
            Dim NavItem As MyNavItem = Nothing
            For Each Child As Object In PanTitleSelect.Children
                Dim Ni = TryCast(Child, MyNavItem)
                If Ni IsNot Nothing AndAlso Val(Ni.Tag) = CInt(Stack.Page) Then NavItem = Ni : Exit For
            Next
            If NavItem IsNot Nothing Then NavItem.SetChecked(True, True, PageNameGet(PageCurrent) = "")
            IsChangingPage = False
            Select Case Stack.Page
                Case PageType.Download
                    If FrmDownloadLeft Is Nothing Then FrmDownloadLeft = New PageDownloadLeft
                    CheckLeftListItem(FrmDownloadLeft.PanItem, SubType, Stack = PageCurrent)
                Case PageType.Setup
                    If FrmSetupLeft Is Nothing Then FrmSetupLeft = New PageSetupLeft
                    CheckLeftListItem(FrmSetupLeft.PanItem, SubType, Stack = PageCurrent)
            End Select
            PageChangeActual(Stack, SubType)
        Else
            '切换到次页面
            Select Case Stack.Page
                Case PageType.InstanceSetup
                    If FrmInstanceLeft Is Nothing Then FrmInstanceLeft = New PageInstanceLeft
                    CheckLeftListItem(FrmInstanceLeft.PanItem, SubType, Stack = PageCurrent)
            End Select
            PageChangeActual(Stack, SubType)
        End If
    End Sub

    ''' <summary>
    ''' 按 Tag 勾选左侧列表里的对应项（与子页面编号对应）。
    ''' 不能按索引直接取 Children(SubType)：下载页的左列表里混着「游戏 / 社区资源」这类分组标题，
    ''' 索引会落到 TextBlock 上，强转成 MyListItem 会抛 InvalidCastException（点「下载游戏」必现）。
    ''' </summary>
    Private Sub CheckLeftListItem(Panel As System.Windows.Controls.Panel, SubType As PageSubType, Anime As Boolean)
        If Panel Is Nothing Then Return
        For Each Child As Object In Panel.Children
            Dim Item As MyListItem = TryCast(Child, MyListItem)
            If Item Is Nothing OrElse Item.Tag Is Nothing Then Continue For
            If Val(Item.Tag) = CInt(SubType) Then
                Item.SetChecked(True, True, Anime)
                Return
            End If
        Next
    End Sub
    ''' <summary>
    ''' 通过点击导航栏改变页面。
    ''' </summary>
    Private Sub BtnTitleSelect_Click(sender As MyNavItem, raiseByMouse As Boolean) Handles BtnTitleSelect0.Check, BtnTitleSelect1.Check, BtnTitleSelect2.Check, BtnTitleSelectSeedMap.Check, BtnTitleSelect3.Check, BtnTitleSelect4.Check, BtnTitleSelect5.Check
        If IsChangingPage Then Return
        PageChangeActual(Val(sender.Tag))
    End Sub

    ''' <summary>
    ''' 再次点击已经选中的导航项：回到该分区的首页（默认子页）。
    ''' 例如在「下载 → 模组」里点一下左边高亮的「下载」，就退回「下载 → 下载游戏」；
    ''' 在「版本设置」这类子页面里点一下「启动」，就退回启动页首页。
    ''' </summary>
    Private Sub BtnTitleSelect_ReCheck(sender As MyNavItem) Handles BtnTitleSelect0.ReCheck, BtnTitleSelect1.ReCheck, BtnTitleSelect2.ReCheck, BtnTitleSelectSeedMap.ReCheck, BtnTitleSelect3.ReCheck, BtnTitleSelect4.ReCheck, BtnTitleSelect5.ReCheck
        If IsChangingPage Then Return
        Try
            Dim Target As PageType = CType(CInt(Val(sender.Tag)), PageType)
            Dim Home As PageSubType = Nothing
            Dim HasSubPages As Boolean = False
            Select Case Target
                Case PageType.Download
                    If FrmDownloadLeft Is Nothing Then FrmDownloadLeft = New PageDownloadLeft
                    Home = LeftHomeSubType(FrmDownloadLeft.PanItem, PageSubType.DownloadInstall)
                    HasSubPages = True
                Case PageType.Setup
                    If FrmSetupLeft Is Nothing Then FrmSetupLeft = New PageSetupLeft
                    Home = LeftHomeSubType(FrmSetupLeft.PanItem, PageSubType.SetupLaunch)
                    HasSubPages = True
                Case PageType.Tools
                    If FrmToolsLeft Is Nothing Then FrmToolsLeft = New PageToolsLeft
                    Home = LeftHomeSubType(FrmToolsLeft.PanItem, PageSubType.OtherColorText)
                    HasSubPages = True
            End Select
            If PageCurrent.Page = Target Then
                If Not HasSubPages Then Return '本来就在这个分区的首页，没什么可退的
                '先让页面自己收掉内部的一层（比如下载页正开着的版本详情），收不动再退回默认子页
                Dim CurrentRight As MyPageRight = TryCast(PageRight, MyPageRight)
                If CurrentRight IsNot Nothing AndAlso CurrentRight.PageBackInner() Then Return
                If PageCurrentSub = Home Then Return
            End If
            PageChange(Target, Home)
        Catch ex As Exception
            Logger.Error(ex, "回到分区首页失败")
        End Try
    End Sub

    ''' <summary>
    ''' 取左侧列表里第一个可见条目作为该分区的首页子页。
    ''' 设置页的子页可能被隐藏，所以不能直接写死成 0。
    ''' </summary>
    Private Function LeftHomeSubType(Panel As System.Windows.Controls.Panel, Fallback As PageSubType) As PageSubType
        If Panel Is Nothing Then Return Fallback
        For Each Child As Object In Panel.Children
            Dim Item As MyListItem = TryCast(Child, MyListItem)
            If Item Is Nothing OrElse Item.Tag Is Nothing Then Continue For
            If Item.Visibility <> Visibility.Visible Then Continue For
            Return CType(CInt(Val(Item.Tag)), PageSubType)
        Next
        Return Fallback
    End Function
    ''' <summary>
    ''' 通过点击返回按钮或手动触发返回来改变页面。
    ''' </summary>
    Public Sub PageBack() Handles BtnTitleInner.Click, BtnFloatingBack.Click
        '当前页面自己还有一层（如下载页的版本详情 → 版本列表）时，先让页面处理，
        '否则会直接退到上一个主页面（看起来就像"回到首页"）
        Dim CurrentRight As MyPageRight = TryCast(PageRight, MyPageRight)
        If CurrentRight IsNot Nothing AndAlso CurrentRight.PageBackInner() Then Return
        If PageStack.Any() Then
            PageChangeActual(PageStack(0))
        Else
            PageChange(PageType.Launch)
        End If
    End Sub

    ''' <summary>
    ''' 鼠标侧键后退：内嵌网页内优先后退浏览历史，否则返回上一页。
    ''' </summary>
    Private Sub SideButtonBack()
        Try
            Dim Arr = TryCast(PageCurrent.Additional, Object())
            If PageCurrent.Page = PageType.Web AndAlso Arr IsNot Nothing AndAlso Arr.Length > 1 Then
                Dim Web = TryCast(Arr(1), PageWeb)
                If Web IsNot Nothing AndAlso Web.TryBack() Then Return
            End If
            PageBack()
        Catch ex As Exception
            Logger.Warn(ex, "侧键后退失败")
        End Try
    End Sub

    ''' <summary>
    ''' 鼠标侧键前进：仅在内嵌网页有前进历史时生效。
    ''' </summary>
    Private Sub SideButtonForward()
        Try
            Dim Arr = TryCast(PageCurrent.Additional, Object())
            If PageCurrent.Page = PageType.Web AndAlso Arr IsNot Nothing AndAlso Arr.Length > 1 Then
                Dim Web = TryCast(Arr(1), PageWeb)
                If Web IsNot Nothing Then Web.TryForward()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "侧键前进失败")
        End Try
    End Sub

    '=== 全局鼠标钩子：WebView2 原生窗口会吞掉侧键消息，改用低级钩子接管 ===
    Private Const WH_MOUSE_LL As Integer = 14
    Private Const WM_XBUTTONDOWN As Integer = &H20B
    Private Delegate Function LowLevelMouseProcDelegate(nCode As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    Private MouseHookProc As LowLevelMouseProcDelegate
    Private MouseHookId As IntPtr = IntPtr.Zero

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SetWindowsHookEx(idHook As Integer, lpfn As LowLevelMouseProcDelegate, hMod As IntPtr, dwThreadId As UInteger) As IntPtr
    End Function
    <DllImport("user32.dll")>
    Private Shared Function CallNextHookEx(hhk As IntPtr, nCode As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function
    <DllImport("user32.dll")>
    Private Shared Function GetForegroundWindow() As IntPtr
    End Function

    Private Sub InstallMouseHook()
        Try
            If MouseHookId <> IntPtr.Zero Then Return
            MouseHookProc = AddressOf MouseHookCallback
            MouseHookId = SetWindowsHookEx(WH_MOUSE_LL, MouseHookProc, Marshal.GetHINSTANCE(GetType(FormMain).Module), 0)
        Catch ex As Exception
            Logger.Warn(ex, "安装鼠标侧键钩子失败")
        End Try
    End Sub

    ''' <summary>延后安装钩子用的轮询计时器（装好后即释放）。</summary>
    Private _MouseHookWait As Windows.Threading.DispatcherTimer = Nothing

    ''' <summary>
    ''' 把低层鼠标钩子推迟到启动真正结束之后安装。
    ''' <para/>
    ''' 原因：低层鼠标钩子的回调在安装它的线程上执行，而 Windows 在回调返回前会一直等
    ''' （等不到就按超时处理）。启动过程中 UI 线程有首帧布局（数百毫秒）和主页构建（约 1 秒）
    ''' 两段同步阻塞，钩子落在这段里就会让鼠标指针跟着一起顿。
    ''' 判定标准：启动动画放完、主页已构建、且至少过了 1.5 秒；最多等 10 秒兜底。
    ''' </summary>
    Private Sub ScheduleMouseHookInstall()
        If MouseHookId <> IntPtr.Zero OrElse _MouseHookWait IsNot Nothing Then Return
        Try
            Dim Ticks As Integer = 0
            _MouseHookWait = New Windows.Threading.DispatcherTimer With {.Interval = New TimeSpan(0, 0, 0, 0, 250)}
            AddHandler _MouseHookWait.Tick,
                Sub()
                    Ticks += 1
                    Dim Settled As Boolean = Ticks >= 6 AndAlso Not SplashIsActive AndAlso FrmLaunchLeft IsNot Nothing
                    If Not Settled AndAlso Ticks < 40 Then Return
                    _MouseHookWait.Stop()
                    _MouseHookWait = Nothing
                    InstallMouseHook()
                End Sub
            _MouseHookWait.Start()
        Catch ex As Exception
            '排不上就按老办法立刻装，侧键功能优先
            InstallMouseHook()
        End Try
    End Sub

    Private Function MouseHookCallback(nCode As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        Try
            If nCode >= 0 AndAlso wParam.ToInt32() = WM_XBUTTONDOWN Then
                'MSLLHOOKSTRUCT：pt(8 字节) + mouseData(4 字节)，mouseData 高 16 位为侧键编号
                Dim MouseData As UInteger = CUInt(Marshal.ReadInt32(lParam, 8))
                Dim XButton As Integer = CInt((MouseData >> 16) And &HFFFF)
                '仅当启动器为前台窗口时接管，否则放行给其它程序
                If GetForegroundWindow() = Handle Then
                    If XButton = 1 Then
                        RunInUi(
                        Sub()
                            SideButtonBack()
                        End Sub, True)
                        Return New IntPtr(1) '吞掉消息，避免 WebView2 / WndProc 重复处理
                    ElseIf XButton = 2 Then
                        RunInUi(
                        Sub()
                            SideButtonForward()
                        End Sub, True)
                        Return New IntPtr(1)
                    End If
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "处理侧键钩子失败")
        End Try
        Return CallNextHookEx(MouseHookId, nCode, wParam, lParam)
    End Function

    '实际处理页面切换
    ''' <summary>「首次构建让出一帧」的序号：只有最后一次点击会真正落地。</summary>
    Private _PageDeferSerial As Integer = 0
    ''' <summary>正在执行那次「让出一帧后的构建」：避免构建失败时又触发一次推迟（死循环）。</summary>
    Private _PageDeferRunning As Boolean = False

    ''' <summary>
    ''' 这个页面是不是还没建过。只有首次进入才值得让出一帧——
    ''' 已经建过的页面切换只是挂载，很快，没必要多一帧延迟。
    ''' </summary>
    Private Function IsFirstBuildOfPage(Stack As PageStackData) As Boolean
        Select Case Stack.Page
            Case PageType.Download
                Return FrmDownloadLeft Is Nothing
            Case PageType.Link
                Return FrmLinkMain Is Nothing
            Case PageType.SeedMap
                Return FrmSeedMapMain Is Nothing
            Case PageType.Setup
                Return FrmSetupLeft Is Nothing
            Case PageType.Other
                Return FrmOtherAbout Is Nothing
            Case PageType.Tools
                Return FrmToolsLeft Is Nothing
            Case PageType.InstanceSelect
                Return FrmSelectLeft Is Nothing OrElse FrmSelectRight Is Nothing
            Case PageType.TaskManager
                Return FrmSpeedLeft Is Nothing OrElse FrmSpeedRight Is Nothing
            Case PageType.InstanceSetup
                Return FrmInstanceLeft Is Nothing
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>
    ''' 切换现有页面的实际方法。
    ''' </summary>
    Private Sub PageChangeActual(Stack As PageStackData, Optional SubType As PageSubType = -1)
        '一切切页请求（导航栏、存档行、版本卡片……）都要打断开屏图标的飞行：
        '先把飞行中的卡片淡出收掉，避免它悬在屏幕上或把 SplashIsActive 卡住，
        '然后照常切过去。不切页的页内操作（展开账户池、点日历）不经过这里，图标照常继续飞。
        If SplashFlightStarted Then AbortSplashFlight("切换页面")
        If PageCurrent = Stack AndAlso (PageCurrentSub = SubType OrElse SubType = -1) Then Return
        If Stack.Page = PageType.InstanceSetup AndAlso PageInstanceLeft.Instance IsNot Nothing AndAlso McInstanceLock.IsLocked(PageInstanceLeft.Instance) Then
            Hint("该版本正在被修改，暂时无法进入版本设置！", HintType.Red)
            Return
        End If
        '首次进入某个页面时，「整页 new + Loaded 里的首批刷新」全压在点击这一帧上
        '（种子地图 4500 行、联机 1600 行这种重页面要 50~200ms），手感就是"卡一下、然后突然跳过去"。
        '这里先让出一帧，把点击反馈画出来，再真正构建。用序号保证只有最后一次点击会落地：
        '连续点两个页面时，先前排队的那个会自己放弃，不会来回切。
        If IsFirstBuildOfPage(Stack) AndAlso Not _PageDeferRunning Then
            _PageDeferSerial += 1
            Dim MySerial As Integer = _PageDeferSerial
            'Input 优先级低于渲染、高于空闲：保证这一帧先画出来，又不会被无限期饿死
            Dispatcher.BeginInvoke(New Action(
                Sub()
                    If MySerial <> _PageDeferSerial Then Return '已被更新的点击取代
                    _PageDeferRunning = True
                    Try
                        PageChangeActual(Stack, SubType)
                    Finally
                        _PageDeferRunning = False
                    End Try
                End Sub), System.Windows.Threading.DispatcherPriority.Input)
            Return
        End If
        If Stack.Page <> PageType.SeedMap Then CancelSeedMapEntryTransition()
        AniControlEnabled += 1
        Try

#Region "子页面处理"
            Dim PageName As String = PageNameGet(Stack)
            If PageName = "" Then
                '即将切换到一个顶级页面
                PageChangeExit()
            Else
                '即将切换到一个子页面
                If PageStack.Any Then
                    '子页面 → 另一个子页面，更新（标题栏固定显示「缘启」，无面包屑动画）
                    If PageStack.Contains(Stack) Then
                        '返回到更上层的子页面
                        Do While PageStack.Contains(Stack)
                            PageStack.RemoveAt(0)
                        Loop
                    Else
                        '进入更深层的子页面
                        PageStack.Insert(0, PageCurrent)
                    End If
                Else
                    '主页面 → 子页面，进入（标题栏固定显示「缘启」，显示浮动返回键）
                    _FloatingBackWanted = True
                    SyncOverlayPopups()
                    UpdateHintOffset()
                    PageStack.Insert(0, PageCurrent)
                End If
            End If
#End Region

#Region "实际更改页面框架 UI"
            PageLast = PageCurrent
            PageCurrent = Stack
            LabTitleCrumb.Text = PageTitleText(Stack)
            Select Case Stack.Page
                Case PageType.Launch '启动
                    ConstructLaunchPages()
                    PageChangeAnim(FrmLaunchLeft, FrmLaunchRight)
                Case PageType.Download '下载
                    If FrmDownloadLeft Is Nothing Then FrmDownloadLeft = New PageDownloadLeft
                    'PageGet 方法会在未设置 SubType 时指定默认值，并建立相关页面的实例
                    PageChangeAnim(FrmDownloadLeft, FrmDownloadLeft.PageGet(SubType))
                Case PageType.Link '联机
                    If FrmLinkMain Is Nothing Then FrmLinkMain = New PageLinkMain
                    PageChangeAnim(New MyPageLeft, FrmLinkMain)
                Case PageType.SeedMap '种子地图
                    Dim SwSeedMap As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                    If FrmSeedMapMain Is Nothing Then
                        FrmSeedMapMain = New PageSeedMap
                        Logger.Info($"种子地图页面构建：{SwSeedMap.ElapsedMilliseconds} ms")
                    End If
                    BeginSeedMapEntryTransition(FrmSeedMapMain)
                    PageChangeAnim(New MyPageLeft, FrmSeedMapMain)
                    Logger.Info($"种子地图入场：上一页 {PageLast.Page}，调用 {SeedMapEntryCaller()}，构建 {SwSeedMap.ElapsedMilliseconds} ms")
                Case PageType.Setup '设置
                    If FrmSetupLeft Is Nothing Then FrmSetupLeft = New PageSetupLeft
                    PageChangeAnim(FrmSetupLeft, FrmSetupLeft.PageGet(SubType))
                Case PageType.Other '关于（原「更多」，无二级菜单）
                    If FrmOtherAbout Is Nothing Then FrmOtherAbout = New PageOtherAbout
                    PageChangeAnim(New MyPageLeft, FrmOtherAbout)
                Case PageType.Tools '工具箱
                    If FrmToolsLeft Is Nothing Then FrmToolsLeft = New PageToolsLeft
                    '从别的页面带子页跳进来时（如主页「游玩洞察」→ 游戏统计），同步左侧选中项；
                    '从导航栏点进来时 SubType 是 -1，沿用上次选中的工具
                    If SubType >= 0 Then FrmToolsLeft.SyncChecked(SubType)
                    PageChangeAnim(FrmToolsLeft, FrmToolsLeft.PageGet(SubType))
                Case PageType.InstanceSelect '版本选择
                    If FrmSelectLeft Is Nothing Then FrmSelectLeft = New PageSelectLeft
                    If FrmSelectRight Is Nothing Then FrmSelectRight = New PageSelectRight
                    PageChangeAnim(FrmSelectLeft, FrmSelectRight)
                Case PageType.TaskManager '任务管理
                    If FrmSpeedLeft Is Nothing Then FrmSpeedLeft = New PageSpeedLeft
                    If FrmSpeedRight Is Nothing Then FrmSpeedRight = New PageSpeedRight
                    PageChangeAnim(FrmSpeedLeft, FrmSpeedRight)
                Case PageType.InstanceSetup '版本设置
                    If FrmInstanceLeft Is Nothing Then FrmInstanceLeft = New PageInstanceLeft
                    PageChangeAnim(FrmInstanceLeft, FrmInstanceLeft.PageGet(SubType))
                Case PageType.ResourceDetail '社区资源详情
                    If FrmDownloadResourceDetail Is Nothing Then FrmDownloadResourceDetail = New PageDownloadResourceDetail
                    PageChangeAnim(New MyPageLeft, FrmDownloadResourceDetail)
                Case PageType.HelpDetail '帮助详情
                    PageChangeAnim(New MyPageLeft, Stack.Additional(1))
                Case PageType.Web '内嵌网页
                    PageChangeAnim(New MyPageLeft, CType(Stack.Additional(1), MyPageRight))
                Case PageType.SaveInfo '存档设置
                    PageChangeAnim(New MyPageLeft, CType(Stack.Additional(1), MyPageRight))
            End Select
#End Region

#Region "设置为最新状态"
            BtnExtraDownload.ShowRefresh()
            BtnExtraApril.ShowRefresh()
#End Region

            Logger.Trace($"切换主要页面：{Stack.Page}, {SubType}")
        Catch ex As Exception
            Logger.Error(ex, $"切换主要页面失败（ID {PageCurrent.Page}）")
        Finally
            AniControlEnabled -= 1
        End Try
        '全幅页面（网页 / 种子地图）全宽展示：进入时自动把白色导航栏折叠至左侧一个图标身位，离开时恢复原状态
        '（放在 Try/Finally 之外，避免 AniControlEnabled 抑制折叠动画）
        Try
            If IsFullBleedPage(Stack.Page) AndAlso Not IsFullBleedPage(PageLast.Page) Then
                _RailCollapsedBeforeFullBleed = IsRailCollapsed
                IsRailCollapsed = True
                RefreshRailLayout(True)
            ElseIf IsFullBleedPage(PageLast.Page) AndAlso Not IsFullBleedPage(Stack.Page) Then
                IsRailCollapsed = _RailCollapsedBeforeFullBleed
                RefreshRailLayout(True)
            ElseIf _SeedMapLayoutTarget IsNot Nothing AndAlso Not _RailAnimating Then
                '从另一个全幅页进入时导航栏已经是最终宽度，不需要等待并不存在的收起动画。
                FinishSeedMapLayoutTransition()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "切换全幅页面时调整导航栏失败")
        End Try
    End Sub

    ''' <summary>是否为占满内容区、进入时需要折叠导航栏的全幅页面（网页 / 种子地图）。</summary>
    Private Function IsFullBleedPage(Page As PageType) As Boolean
        Return Page = PageType.Web OrElse Page = PageType.SeedMap
    End Function

    ''' <summary>
    ''' 鼠标悬浮在「种子地图」导航项上时先把这个页面建好（只建，不挂载、不生成地图）。
    ''' 这样点击时省掉「解析整页 XAML + 建几百个控件」的那一次开销，也不用再让出一帧。
    ''' </summary>
    Private Sub PreloadSeedMapPage()
        If FrmSeedMapMain IsNot Nothing Then Return
        If Not IsLoaded Then Return
        Try
            Dim Sw As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            FrmSeedMapMain = New PageSeedMap
            Logger.Info($"种子地图页面预构建（悬浮预热）：{Sw.ElapsedMilliseconds} ms")
        Catch ex As Exception
            FrmSeedMapMain = Nothing
            Logger.Warn(ex, "预构建种子地图页面失败")
        End Try
    End Sub

    ''' <summary>
    ''' 记录一次种子地图入场是谁触发的。这个页面入场代价高，一旦被反复触发就会表现为卡顿，
    ''' 所以在日志里直接带上调用链，定位时不用猜。
    ''' </summary>
    Private Function SeedMapEntryCaller() As String
        Try
            Dim St As New Diagnostics.StackTrace(2, False)
            Dim Parts As New List(Of String)
            For i As Integer = 0 To Math.Min(3, St.FrameCount - 1)
                Dim F As Diagnostics.StackFrame = St.GetFrame(i)
                If F Is Nothing Then Continue For
                Dim M As Reflection.MethodBase = F.GetMethod()
                If M Is Nothing Then Continue For
                Dim TypeName As String = If(M.DeclaringType Is Nothing, "?", M.DeclaringType.Name)
                Parts.Add(TypeName & "." & M.Name)
            Next
            Return String.Join(" ← ", Parts)
        Catch ex As Exception
            Return "?"
        End Try
    End Function

    ''' <summary>
    ''' 切页前只预置种子地图的初始画面；此时不生成、不展示，也不参与任何页面框架计时。
    ''' </summary>
    Private Sub BeginSeedMapEntryTransition(Target As PageSeedMap)
        AniStop("FrmMain LeftChange")
        RestoreSeedMapBackgroundLayer()
        _SeedMapEntryTarget = Target
        _SeedMapLayoutTarget = Target

        '切页开始前锁住当前二级菜单白底的真实宽度。若等到旧页面列收缩后才读，
        '白底可能已经是 0，退场就会只剩种子地图底色。
        Dim StartWidth As Double = Math.Max(RectLeftBackground.Width, PanMainLeft.ActualWidth)
        RectLeftBackground.Width = StartWidth
        RectLeftShadow.Opacity = If(StartWidth > 0.1, 1.0, 0.0)

        '全幅页面最终会收起导航栏。先把最终内容尺寸交给种子地图，
        '让首屏层级从第一块瓦片开始就按最终视口计算，避免布局展开过程中先画粗层再换细层。
        Dim FinalContentWidth As Double = Math.Max(1.0, PanForm.Width - 48.0)
        Dim FinalContentHeight As Double = Math.Max(1.0, PanMain.ActualHeight)
        Target.ArmSeedMapHostTransition(FinalContentWidth, FinalContentHeight)
        '从切页第一帧就把真实白底抬到内容层上方；宽度仍由 PanMainLeft_Resize 驱动。
        RaiseSeedMapBackgroundLayer()
    End Sub

    Private Sub CancelSeedMapEntryTransition()
        Dim Target = _SeedMapEntryTarget
        FinishSeedMapLayoutTransition()
        RestoreSeedMapBackgroundLayer()
        If Target IsNot Nothing Then Target.RevealSeedMapHostSurface()
        _SeedMapEntryTarget = Nothing
    End Sub

    ''' <summary>导航栏完全落到最终宽度后，解除种子地图首屏的临时尺寸与精度锁。</summary>
    Private Sub FinishSeedMapLayoutTransition()
        Dim Target = _SeedMapLayoutTarget
        _SeedMapLayoutTarget = Nothing
        If Target IsNot Nothing Then Target.CompleteSeedMapHostTransition()
    End Sub

    ''' <summary>白底完成自身宽度动画后释放切页状态，并恢复它原本的排列层级。</summary>
    Private Sub FinishSeedMapBackgroundTransition()
        Dim Target = _SeedMapEntryTarget
        If Target Is Nothing Then Return
        If PageCurrent.Page <> PageType.SeedMap Then Return
        If Not Object.ReferenceEquals(PageRight, Target) Then Return
        Target.RevealSeedMapHostSurface()
        RestoreSeedMapBackgroundLayer()
        _SeedMapEntryTarget = Nothing
    End Sub

    ''' <summary>
    ''' 切页期间把真实二级菜单白底临时抬到内容区上方，让用户能看见它随页面移动；
    ''' 这里不创建仿制遮罩，宽度仍由 RectLeftBackground 的原有动画驱动。
    ''' </summary>
    Private Sub RaiseSeedMapBackgroundLayer()
        Panel.SetZIndex(PanLeft, 10000)
        PanLeft.IsHitTestVisible = False
    End Sub

    Private Sub RestoreSeedMapBackgroundLayer()
        Panel.SetZIndex(PanLeft, 0)
        PanLeft.IsHitTestVisible = True
    End Sub
    ''' <summary>
    ''' 下载、设置、工具箱之间切换时，左侧菜单先整体淡出，再让新菜单入场。
    ''' </summary>
    Private Function ShouldSequenceTopPageMenu() As Boolean
        Return IsTopPageMenuPage(PageLast.Page) AndAlso IsTopPageMenuPage(PageCurrent.Page) AndAlso PageLast.Page <> PageCurrent.Page
    End Function

    Private Function IsTopPageMenuPage(Page As PageType) As Boolean
        Return Page = PageType.Download OrElse Page = PageType.Setup OrElse Page = PageType.Tools
    End Function

    Private Sub StartTopPageMenuExit()
        AniStart(AaOpacity(PanMainLeft, -PanMainLeft.Opacity, 140,, New AniEaseInFluent(AniEasePower.Weak)), "FrmMain TopPageMenu")
    End Sub

    Private Sub StartTopPageMenuEnter()
        PanMainLeft.Opacity = 0
        AniStart(AaOpacity(PanMainLeft, 1, 180,, New AniEaseOutFluent(AniEasePower.Weak)), "FrmMain TopPageMenu")
    End Sub

    Private Sub PageChangeAnim(TargetLeft As FrameworkElement, TargetRight As FrameworkElement, Optional RightDelay As Integer = 110)
        Dim SequenceTopMenu As Boolean = ShouldSequenceTopPageMenu()
        AniStop("FrmMain LeftChange")
        AniStop("FrmMain TopPageMenu")
        AniStop("PageLeft PageChange") '停止左边栏变更导致的右页面切换动画，防止它与本动画一起触发多次 PageOnEnter
        If Not SequenceTopMenu Then PanMainLeft.Opacity = 1
        AniControlEnabled += 1
        '清除新页面关联性
        If TargetLeft.Parent IsNot Nothing Then TargetLeft.SetValue(ContentPresenter.ContentProperty, Nothing)
        If TargetRight IsNot Nothing AndAlso TargetRight.Parent IsNot Nothing Then TargetRight.SetValue(ContentPresenter.ContentProperty, Nothing)
        PageLeft = TargetLeft
        PageRight = TargetRight
        '触发页面通用动画
        If SequenceTopMenu Then
            StartTopPageMenuExit()
        Else
            CType(PanMainLeft.Child, MyPageLeft).TriggerHideAnimation()
        End If
        CType(PanMainRight.Child, MyPageRight).PageOnExit()
        AniControlEnabled -= 1
        '执行动画
        AniStart({
            AaCode(
            Sub()
                AniControlEnabled += 1
                '把新页面添加进容器
                PanMainLeft.Child = PageLeft
                PageLeft.Opacity = 0
                If SequenceTopMenu Then PanMainLeft.Opacity = 0
                PanMainLeft.Background = Nothing
                '启动页采用单页全宽布局，取消左侧分栏
                If TypeOf PageLeft Is PageLaunchLeft Then
                    ApplyMainColumns(True)
                    PageLeft.Width = Double.NaN
                    PageLeft.HorizontalAlignment = HorizontalAlignment.Stretch
                ElseIf PageLeft.GetType() Is GetType(MyPageLeft) Then
                    '无二级菜单的页面（联机、资源详情等）
                    ApplyMainColumns(False)
                    PageLeft.Width = 0
                    PageLeft.HorizontalAlignment = HorizontalAlignment.Left
                Else
                    '二级菜单固定宽度 212
                    ApplyMainColumns(False)
                    PageLeft.Width = 212
                    PageLeft.HorizontalAlignment = HorizontalAlignment.Stretch
                End If
                AniControlEnabled -= 1
                RunInUi(Sub() PanMainLeft_Resize(PanMainLeft.ActualWidth), True)
            End Sub, If(SequenceTopMenu, 180, 110)),
            AaCode(
            Sub()
                '延迟触发页面通用动画，以使得在 Loaded 事件中加载的控件得以处理
                PageLeft.Opacity = 1
                If SequenceTopMenu Then StartTopPageMenuEnter()
                PageLeft.TriggerShowAnimation()
            End Sub, 30, True)
        }, "FrmMain PageChangeLeft")
        AniStart({
            AaCode(
            Sub()
                AniControlEnabled += 1
                CType(PanMainRight.Child, MyPageRight).PageOnForceExit()
                '把新页面添加进容器
                PanMainRight.Child = PageRight
                PageRight.Opacity = 0
                PanMainRight.Background = Nothing
                AniControlEnabled -= 1
                RunInUi(Sub() BtnExtraBack.ShowRefresh(), True)
            End Sub, RightDelay),
            AaCode(
            Sub()
                '延迟触发页面通用动画，以使得在 Loaded 事件中加载的控件得以处理
                PageRight.Opacity = 1
                PageRight.PageOnEnter()
            End Sub, 30, True)
        }, "FrmMain PageChangeRight")
        '新页面里的阴影是降档之后才建出来的，补一次降档遍历
        ModRenderPerf.RefreshLowPower()
    End Sub

    ''' <summary>
    ''' 退出子界面。
    ''' </summary>
    Private Sub PageChangeExit()
        If PageStack.Any Then
            '子页面 → 主页面，退出（标题栏固定显示「缘启」，隐藏浮动返回键）
            PageStack.Clear()
        End If
        _FloatingBackWanted = False
        SyncOverlayPopups()
        UpdateHintOffset()
    End Sub

    '左边栏改变
    Private Sub PanMainLeft_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanMainLeft.SizeChanged
        If Not e.WidthChanged Then Return
        PanMainLeft_Resize(e.NewSize.Width)
    End Sub
    Private Sub PanMainLeft_Resize(NewWidth As Double)
        '种子地图入场期间，真实白底和地图展开并行；这里只负责白底宽度动画。
        If _SeedMapEntryTarget IsNot Nothing Then
            RaiseSeedMapBackgroundLayer()
            AniStop("FrmMain LeftChange")
            Dim SeedMapBackgroundDelta As Double = NewWidth - RectLeftBackground.Width
            If Math.Abs(SeedMapBackgroundDelta) > 0.1 Then
                Dim ShadowTarget As Double = If(NewWidth > 0.1, 1.0, 0.0)
                AniStart({
                    AaWidth(RectLeftBackground, SeedMapBackgroundDelta, 180,, New AniEaseOutFluent(AniEasePower.ExtraStrong)),
                    AaOpacity(RectLeftShadow, ShadowTarget - RectLeftShadow.Opacity, 180),
                    AaCode(
                        Sub()
                            PanMainLeft.IsHitTestVisible = True
                            If NewWidth <= 0.1 Then FinishSeedMapBackgroundTransition()
                        End Sub, 190, True)
                }, "FrmMain LeftChange", True)
            Else
                RectLeftBackground.Width = NewWidth
                RectLeftShadow.Opacity = If(NewWidth > 0.1, 1.0, 0.0)
                PanMainLeft.IsHitTestVisible = True
                '实际宽度尚未落到零时不能提前恢复页面底色；否则白底动画会被不透明的地图页盖住。
                If NewWidth <= 0.1 Then FinishSeedMapBackgroundTransition()
            End If
            Return
        End If

        If _RailAnimating Then
            '导航栏折叠动画期间：背景宽度逐帧即时跟随，避免叠加二次动画产生回弹
            RectLeftBackground.Width = NewWidth
            PanMainLeft.IsHitTestVisible = True
            Return
        End If
        Dim Delta As Double = NewWidth - RectLeftBackground.Width
        If Math.Abs(Delta) > 0.1 AndAlso AniControlEnabled = 0 Then
            If PanMain.Opacity < 0.1 Then PanMainLeft.IsHitTestVisible = False '避免左边栏指向背景未能完美覆盖左边栏
            If NewWidth > 0 Then
                '宽度足够，显示
                AniStart({
                    AaWidth(RectLeftBackground, NewWidth - RectLeftBackground.Width, 180,, New AniEaseOutFluent(AniEasePower.ExtraStrong)),
                    AaOpacity(RectLeftShadow, 1 - RectLeftShadow.Opacity, 180),
                    AaCode(Sub() PanMainLeft.IsHitTestVisible = True, 150)
                }, "FrmMain LeftChange", True)
            Else
                '宽度不足，隐藏
                AniStart({
                    AaWidth(RectLeftBackground, -RectLeftBackground.Width, 180,, New AniEaseOutFluent),
                    AaOpacity(RectLeftShadow, -RectLeftShadow.Opacity, 180),
                    AaCode(Sub() PanMainLeft.IsHitTestVisible = True, 150)
                }, "FrmMain LeftChange", True)
            End If
        Else
            RectLeftBackground.Width = NewWidth
            PanMainLeft.IsHitTestVisible = True
            AniStop("FrmMain LeftChange")
        End If
    End Sub

#End Region

#Region "控件拖动"

    '在时钟中调用，使得即使鼠标在窗口外松开，也可以释放控件
    Public Sub DragTick()
        If DragControl Is Nothing Then Return
        If Not Mouse.LeftButton = MouseButtonState.Pressed Then
            DragStop()
        End If
    End Sub
    '在鼠标移动时调用，以改变 Slider 位置
    Public Sub DragDoing() Handles PanBack.MouseMove
        If DragControl Is Nothing Then Return
        If Mouse.LeftButton = MouseButtonState.Pressed Then
            DragControl.DragDoing()
        Else
            DragStop()
        End If
    End Sub
    Public Sub DragStop()
        '存在其他线程调用的可能性，因此需要确保在 UI 线程运行
        RunInUi(Sub()
                    If DragControl Is Nothing Then Return
                    Dim Control = DragControl
                    DragControl = Nothing
                    Control.DragStop() '控件会在该事件中判断 DragControl，所以得放在后面
                End Sub)
    End Sub

#End Region

#Region "附加按钮"

    '音乐
    Private Sub BtnExtraMusic_Click(sender As Object, e As EventArgs) Handles BtnExtraMusic.Click
        MusicControlPause()
    End Sub
    Private Sub BtnExtraMusic_RightClick(sender As Object, e As EventArgs) Handles BtnExtraMusic.RightClick
        MusicControlNext()
    End Sub

    '任务管理
    Private Sub BtnExtraDownload_Click(sender As Object, e As EventArgs) Handles BtnExtraDownload.Click
        PageChange(PageType.TaskManager)
    End Sub
    Private Function BtnExtraDownload_ShowCheck() As Boolean
        Return HasDownloadingTask() AndAlso Not PageCurrent = PageType.TaskManager
    End Function

    '投降
    Public Sub AprilGiveup() Handles BtnExtraApril.Click
        If IsAprilEnabled AndAlso Not IsAprilGiveup Then
            Hint("=D", HintType.Green)
            IsAprilGiveup = True
            FrmLaunchLeft.AprilScaleTrans.ScaleX = 1
            FrmLaunchLeft.AprilScaleTrans.ScaleY = 1
            BtnExtraApril.ShowRefresh()
        End If
    End Sub
    Public Function BtnExtraApril_ShowCheck() As Boolean
        Return IsAprilEnabled AndAlso Not IsAprilGiveup AndAlso PageCurrent = PageType.Launch
    End Function

    '关闭 Minecraft
    Public Sub BtnExtraShutdown_Click() Handles BtnExtraShutdown.Click
        Try
            If McLaunchLoaderReal IsNot Nothing Then McLaunchLoaderReal.Cancel()
            For Each Watcher In McWatcherList
                Watcher.Kill()
            Next
            Hint("已关闭运行中的 Minecraft！", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "强制关闭所有 Minecraft 失败")
        End Try
    End Sub
    '---- 彩蛋开关：点问候语切换（首页用它决定启动按钮要不要躲鼠标）----

    Private _EggDodgeActive As Boolean = False

    ''' <summary>彩蛋是否已开启（点了问候语之后才为 True）。</summary>
    Public ReadOnly Property EasterEggChaosRunning As Boolean
        Get
            Return _EggDodgeActive
        End Get
    End Property

    Private ReadOnly _EggRand As New Random()

    ''' <summary>彩蛋：点什么都没反应在原来的按钮上，直接随机跳一个页面。</summary>
    Private Sub EggRandomNavigate()
        Try
            Dim Targets As New List(Of (Page As PageType, SubPage As PageSubType)) From {
                (PageType.Launch, PageSubType.Default),
                (PageType.Download, PageSubType.DownloadInstall),
                (PageType.Link, PageSubType.LinkMain),
                (PageType.Setup, PageSubType.SetupLaunch),
                (PageType.Tools, PageSubType.OtherTools),
                (PageType.SeedMap, PageSubType.Default),
                (PageType.Other, PageSubType.Default),
                (PageType.InstanceSelect, PageSubType.Default)
            }
            Dim Pick = Targets(_EggRand.Next(Targets.Count))
            Logger.Trace($"彩蛋：随机跳到 {Pick.Page}")
            PageChange(Pick.Page, Pick.SubPage)
        Catch ex As Exception
            Logger.Warn(ex, "彩蛋随机跳转失败")
        End Try
    End Sub

    ''' <summary>
    ''' 网页入口的右键：与左键相反。未开启「交换左右键」时用系统浏览器打开，
    ''' 开启后改用启动器内置浏览器；其他控件的右键行为不受影响。
    ''' </summary>
    Private Sub OnWebLinkPreviewMouseRightUp(Sender As Object, E As MouseButtonEventArgs)
        Try
            Dim Url As String = Nothing
            Dim Node As DependencyObject = TryCast(E.OriginalSource, DependencyObject)
            Dim Depth As Integer = 0
            Do While Node IsNot Nothing AndAlso Depth < 60
                Url = GetWebEventUrl(Node)
                If Url IsNot Nothing Then Exit Do
                If TypeOf Node Is FrameworkContentElement Then
                    Node = LogicalTreeHelper.GetParent(Node)
                Else
                    Node = VisualTreeHelper.GetParent(Node)
                End If
                Depth += 1
            Loop
            If String.IsNullOrWhiteSpace(Url) Then Return
            E.Handled = True
            OpenWebsiteSecondary(Url)
        Catch ex As Exception
            Logger.Warn(ex, "右键打开网页失败")
        End Try
    End Sub

    ''' <summary>控件本身绑定的网页地址；没有则返回 Nothing。</summary>
    Private Function GetWebEventUrl(Control As DependencyObject) As String
        If Control Is Nothing Then Return Nothing
        '显式声明的网页地址：只给右键用，左键仍走控件自己的 Click（关于页那几个按钮就是这么标的）
        Dim Declared As String = CustomEventService.GetWebUrl(Control)
        If Not String.IsNullOrWhiteSpace(Declared) Then Return Declared
        If CustomEventService.GetEventType(Control) = CustomEvent.EventType.打开网页 Then
            Dim Address As String = CustomEventService.GetEventData(Control)
            If Not String.IsNullOrWhiteSpace(Address) Then Return Address
        End If
        For Each Ev As CustomEvent In CustomEventService.GetEvents(Control)
            If Ev Is Nothing Then Continue For
            If DirectCast(Ev.GetValue(CustomEvent.TypeProperty), CustomEvent.EventType) <> CustomEvent.EventType.打开网页 Then Continue For
            Dim Address As String = TryCast(Ev.GetValue(CustomEvent.DataProperty), String)
            If Not String.IsNullOrWhiteSpace(Address) Then Return Address
        Next
        Return Nothing
    End Function

    ''' <summary>彩蛋开启期间：点按钮就随机跳页（问候语、标题栏按钮、滚动条放行）。</summary>
    Private Sub OnEggPreviewMouseDown(Sender As Object, E As MouseButtonEventArgs)
        Try
            If Not _EggDodgeActive Then Return
            Dim Node As DependencyObject = TryCast(E.OriginalSource, DependencyObject)
            Dim IsButton As Boolean = False
            Dim Depth As Integer = 0
            Do While Node IsNot Nothing AndAlso Depth < 40
                Dim Fe As FrameworkElement = TryCast(Node, FrameworkElement)
                If Fe IsNot Nothing Then
                    Dim N As String = If(Fe.Name, "")
                    If N = "LabGreetingTitle" OrElse N = "BtnMin" OrElse N = "BtnMax" OrElse N = "BtnClose" Then Return
                    If TypeOf Fe Is System.Windows.Controls.Primitives.ScrollBar Then Return
                    If TypeOf Fe Is System.Windows.Controls.Primitives.ButtonBase OrElse TypeOf Fe Is MyButton OrElse TypeOf Fe Is MyIconButton OrElse TypeOf Fe Is MyTextButton Then IsButton = True
                End If
                Node = VisualTreeHelper.GetParent(Node)
                Depth += 1
            Loop
            If Not IsButton Then Return
            E.Handled = True
            EggRandomNavigate()
        Catch ex As Exception
            Logger.Warn(ex, "彩蛋点击拦截失败")
        End Try
    End Sub

    '---- 彩蛋：彩色渐变背景 ----

    Private _EggGradient As LinearGradientBrush = Nothing
    Private _EggBackSaved As Boolean = False
    Private _EggPrevWindow As Brush = Nothing
    Private _EggPrevPanBack As Brush = Nothing
    Private _EggPrevPanForm As Brush = Nothing

    Private Sub EggBackground_Enable()
        Try
            If _EggBackSaved Then Return
            _EggPrevWindow = Background
            If PanBack IsNot Nothing Then _EggPrevPanBack = PanBack.Background
            If PanForm IsNot Nothing Then _EggPrevPanForm = PanForm.Background
            _EggBackSaved = True
            Dim B As New LinearGradientBrush With {.StartPoint = New Point(0, 0), .EndPoint = New Point(1, 1)}
            B.GradientStops.Add(New GradientStop(Color.FromRgb(255, 126, 126), 0.0))
            B.GradientStops.Add(New GradientStop(Color.FromRgb(255, 190, 110), 0.17))
            B.GradientStops.Add(New GradientStop(Color.FromRgb(255, 242, 140), 0.33))
            B.GradientStops.Add(New GradientStop(Color.FromRgb(150, 232, 150), 0.5))
            B.GradientStops.Add(New GradientStop(Color.FromRgb(128, 200, 255), 0.67))
            B.GradientStops.Add(New GradientStop(Color.FromRgb(178, 160, 255), 0.84))
            B.GradientStops.Add(New GradientStop(Color.FromRgb(255, 150, 220), 1.0))
            _EggGradient = B
            Background = B
            If PanBack IsNot Nothing Then PanBack.Background = B
            If PanForm IsNot Nothing Then PanForm.Background = B
        Catch ex As Exception
            Logger.Warn(ex, "开启彩蛋渐变背景失败")
        End Try
    End Sub

    Private Sub EggBackground_Disable()
        Try
            If Not _EggBackSaved Then Return
            Background = _EggPrevWindow
            If PanBack IsNot Nothing Then PanBack.Background = _EggPrevPanBack
            If PanForm IsNot Nothing Then PanForm.Background = _EggPrevPanForm
            _EggBackSaved = False
            _EggGradient = Nothing
        Catch ex As Exception
            Logger.Warn(ex, "还原彩蛋背景失败")
        End Try
    End Sub

    ''' <summary>切换彩蛋：开启后首页的启动按钮会躲鼠标，再点一次关闭。</summary>
    Public Sub ToggleEasterEggBounce()
        Try
            _EggDodgeActive = Not _EggDodgeActive
            If _EggDodgeActive Then
                EggBackground_Enable()
            Else
                EggBackground_Disable()
            End If
            Logger.Trace($"彩蛋按钮躲避：{If(_EggDodgeActive, "开启", "关闭")}")
            Hint(If(_EggDodgeActive, "彩蛋：启动按钮开始躲你了", "彩蛋已关掉"), If(_EggDodgeActive, HintType.Green, HintType.Blue))
        Catch ex As Exception
            Logger.Warn(ex, "切换彩蛋失败")
        End Try
    End Sub
    Public Function BtnExtraShutdown_ShowCheck() As Boolean
        '不再在右下角显示"关闭游戏"：这一职责移到首页的启动按钮（按当前实例 + 当前账号判断）
        Return False
    End Function

    ''' <summary>
    ''' 返回顶部。
    ''' </summary>
    Public Sub BackToTop() Handles BtnExtraBack.Click
        Dim RealScroll As MyScrollViewer = BtnExtraBack_GetRealChild()
        If RealScroll IsNot Nothing Then
            RealScroll.PerformVerticalOffsetDelta(-RealScroll.VerticalOffset)
        Else
            Logger.Error("无法返回顶部，未找到合适的 RealScroll", LogBehavior.Toast)
        End If
    End Sub
    Private Function BtnExtraBack_ShowCheck() As Boolean
        Dim RealScroll As MyScrollViewer = BtnExtraBack_GetRealChild()
        Return RealScroll IsNot Nothing AndAlso RealScroll.Visibility = Visibility.Visible AndAlso RealScroll.VerticalOffset > Height + If(BtnExtraBack.Show, 0, 700)
    End Function
    Private Function BtnExtraBack_GetRealChild() As MyScrollViewer
        If PanMainRight.Child Is Nothing OrElse TypeOf PanMainRight.Child IsNot MyPageRight Then Return Nothing
        Dim Page As MyPageRight = PanMainRight.Child
        Return Page.FindName(Page.PanScroll)
    End Function

#End Region

    '愚人节鼠标位置
    Public lastMouseArg As MouseEventArgs = Nothing
    Private Sub FormMain_MouseMove(sender As Object, e As MouseEventArgs) Handles Me.MouseMove
        lastMouseArg = e
    End Sub

End Class
