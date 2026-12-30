' =============================================================================
'  PageLinkMain —— 联机页（陶瓦 / Terracotta）
'  结构：整页只有一张卡片，卡片内分三层——
'        ① PanSelect  选择联机方式（创建房间 / 加入房间）
'        ② PanRoom    连接中与失败（步骤条、进度、取消 / 重试 / 返回）
'        ③ PanDone    已连接（房主看邀请码，访客看服务器地址）
'        三层通过 ShowLayer 在同一张卡片内互换，卡片外框不动。
'  状态：Waiting / Loading / Failed / Finished，由 LinkStates 驱动；
'        加载三步（准备下载 → 下载模块 → 启动并建房/入房）由 LinkLoader 执行。
' =============================================================================
Imports System.Collections.ObjectModel
Imports System.Runtime.InteropServices
Imports 缘启

''' <summary>
''' 联机页面。联机功能由 陶瓦联机（Terracotta）提供：
''' 由它负责 P2P 组网、Minecraft 端口扫描与局域网广播，本页面只负责调用其本地 HTTP 接口。
''' </summary>
Public Class PageLinkMain

    '===============================
    '  状态机与前端页面
    '===============================

#Region "状态管理"

    Public Enum LinkStates
        Waiting
        Loading
        Failed
        Finished
    End Enum
    Public Shared LinkState As LinkStates = LinkStates.Waiting

    ''' <summary>
    ''' 最近一次获取到的房间状态。
    ''' </summary>
    Private Shared CurrentState As ModTerracotta.TerracottaState = Nothing
    ''' <summary>
    ''' 获取房间状态连续失败的次数。
    ''' </summary>
    Private FailCount As Integer = 0
    '' <summary>用户点了取消：此后加载器再报失败/完成都不再切面板。</summary>
    Private CancelRequested As Boolean = False

    ''' <summary>
    ''' 切换到指定的状态。
    ''' </summary>
    Private Sub ChangeState(NewState As LinkStates)
        If LinkState = NewState Then Return
        Dim OldState = LinkState
        LinkState = NewState
        Logger.Trace($"主状态由 {OldState} 变更为 {NewState}")
        '触发状态切换
        RunInUi(
        Sub()
            Select Case NewState
                Case LinkStates.Waiting
                    SwitchToWaiting(OldState)
                Case LinkStates.Loading
                    SwitchToLoading(OldState)
                Case LinkStates.Failed
                    SwitchToFailed(OldState)
                Case LinkStates.Finished
                    SwitchToFinished(OldState)
            End Select
        End Sub)
    End Sub

    '让加载器的 成功/失败 事件触发状态切换
    Private Sub LoaderInit() Handles Me.Initialized
        '本页不用框架的"加载面板/内容面板"切换（那会把整块界面换掉、看起来像跳页面），
        '改为同一张卡片内部三层互换，所以这里只接管加载器事件。
        If LabSubtitle IsNot Nothing Then DisabledPageAnimControls.Add(LabSubtitle) '由 PlayTabTitlesEnter 统一做进入动画，避免被通用动画重复接管
        If LabSubtitleOld IsNot Nothing Then DisabledPageAnimControls.Add(LabSubtitleOld) '旧副标题叠层只由换字动画控制
        Try
            ' 与方案 B 预览一致：卡片宽 604、圆角 15
            CardMain.CornerRadius = New CornerRadius(15)
        Catch ex As Exception
        End Try
        PanSelect.Visibility = Visibility.Visible
        PanRoom.Visibility = Visibility.Collapsed
        PanDone.Visibility = Visibility.Collapsed
        PanAlways.Visibility = Visibility.Visible
        _ActiveLayer = PanSelect
        AddHandler LinkLoader.OnStateChangedUi,
        Sub(Loader As LoaderBase, NewState As LoadState, OldState As LoadState)
            If CancelRequested Then Return '用户已取消，忽略后续状态
            Select Case NewState
                Case LoadState.Finished
                    ChangeState(LinkStates.Finished)
                Case LoadState.Failed
                    Telemetry("联机失败", "Exception", FilterUserName(Loader.Error.GetDisplay(True), "*"))
                    ChangeState(LinkStates.Failed)
            End Select
        End Sub
    End Sub

    '页面动画兼容
    Private Sub UpdatePanelVisibility() Handles Me.PageEnter
        '进页面不播切换动画：上一轮的残留先收干净，再一次性落位
        Try
            AniStop("Link Swap")
            FinishSwapRun()
        Catch ex As Exception
        End Try
        ClearJoinError(False)
        SetTabEmphasis(Not _TransferMode, False)
        SetSubtitleDirect(_TransferMode)
        SetFooterVisible(Not _TransferMode, False)
        '停在文件传输页时离开再回来，仍回这一页：两页的状态彼此独立
        If _TransferMode Then
            PlaceLayer(PanTransfer)
            Return
        End If
        Select Case LinkState
            Case LinkStates.Waiting
                PlaceLayer(PanSelect)
            Case LinkStates.Loading, LinkStates.Failed
                PlaceLayer(PanRoom)
            Case LinkStates.Finished
                PlaceLayer(PanDone)
        End Select
    End Sub

    ''' <summary>
    ''' 接管整页入场：不再走 MyPageRight 的通用逐控件下落动画。
    ''' 通用动画会把上方标题、卡片、副标题的变换/透明度重新覆盖一遍，
    ''' 和方案 B 自己的标题浮入、卡片入场打架，肉眼看到的就是「点了没预览里的那种效果」。
    ''' </summary>
    Public Overrides Sub TriggerEnterAnimation(ParamArray Elements As FrameworkElement())
        Try
            For Each Element As FrameworkElement In Elements
                If Element Is Nothing Then Continue For
                Element.Visibility = Visibility.Visible
                Element.Opacity = 1
                '把上一次退场留在控件上的位移与不可点击状态清干净（与通用入场做同样的善后）
                For Each Control As FrameworkElement In GetAllAnimControls(Element, True)
                    Control.IsHitTestVisible = True
                    If Control.RenderTransform IsNot Nothing AndAlso TypeOf Control.RenderTransform Is TranslateTransform Then
                        Control.RenderTransform = Nothing
                    End If
                Next
            Next
            AniStop("Link Page Enter")
            PlayTabTitlesEnter()
            PlayPageEnter(Not _TransferMode)
            '沿用页面状态机的收尾回调，动画结束后把 PageState 推进到 ContentStay
            AniStart(AaCode(
                Sub()
                    Try
                        PageOnEnterAnimationFinished()
                    Catch ex As Exception
                        Logger.Warn(ex, "联机页入场收尾失败")
                    End Try
                End Sub, 380), "PageRight PageChange " & PageUuid)
        Catch ex As Exception
            Logger.Warn(ex, "联机页入场动画失败")
            Try
                PageOnEnterAnimationFinished()
            Catch ex2 As Exception
            End Try
        End Try
    End Sub

    ''' <summary>方案 B 的页面入场：卡片轻轻上浮淡入，上方标题各自错峰浮入，页脚延后淡入。</summary>
    Private Sub PlayPageEnter(ShowFooter As Boolean)
        Try
            AniStop("Link Page Enter")
            If CardMain Is Nothing Then Return
            If Not IsLoaded OrElse AniControlEnabled <> 0 Then
                CardMain.Opacity = 1
                CardMain.RenderTransform = Nothing
                If PanAlways IsNot Nothing Then PanAlways.Opacity = If(ShowFooter, FooterBaseOpacity, 0)
                Return
            End If
            CardMain.Opacity = 0
            CardMain.RenderTransformOrigin = New Point(0.5, 0.5)
            Dim Move As New TranslateTransform(0, 10)
            Dim Scale As New ScaleTransform(0.992, 0.992)
            Dim Group As New TransformGroup()
            Group.Children.Add(Scale)
            Group.Children.Add(Move)
            CardMain.RenderTransform = Group
            If PanAlways IsNot Nothing Then PanAlways.Opacity = 0
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
            Dim Ani As New List(Of AniData) From {
                AaOpacity(CardMain, 1, 260, 30, Ease),
                AaDouble(Move, TranslateTransform.YProperty, -10, 340, 30, Ease),
                AaDouble(Scale, ScaleTransform.ScaleXProperty, 0.008, 340, 30, Ease),
                AaDouble(Scale, ScaleTransform.ScaleYProperty, 0.008, 340, 30, Ease)
            }
            Dim FooterTarget As Double = If(ShowFooter, FooterBaseOpacity, 0)
            If ShowFooter AndAlso PanAlways IsNot Nothing Then
                Ani.Add(AaOpacity(PanAlways, FooterTarget, 240, 140, Ease))
            End If
            Dim CaptureCard As MyCard = CardMain
            Dim CaptureFooter As Grid = PanAlways
            Ani.Add(AaCode(
                Sub()
                    Try
                        CaptureCard.Opacity = 1
                        CaptureCard.RenderTransform = Nothing
                        If CaptureFooter IsNot Nothing Then CaptureFooter.Opacity = FooterTarget
                    Catch ex As Exception
                    End Try
                End Sub, 390))
            AniStart(Ani, "Link Page Enter")
        Catch ex As Exception
            Logger.Warn(ex, "联机页卡片入场失败")
            If CardMain IsNot Nothing Then
                CardMain.Opacity = 1
                CardMain.RenderTransform = Nothing
            End If
        End Try
    End Sub

    '离开页面时先停掉自己的入场动画，避免它的收尾回调清掉通用退场正在用的变换
    Private Sub PageLinkMain_PageExit() Handles Me.PageExit
        AniStop("Link Page Enter")
    End Sub

#End Region

#Region "初始页面 (Waiting)"

    '由任意状态切换到 Waiting
    Private Sub SwitchToWaiting(OldState As LinkStates)
        '加载器与进程状态
        LinkLoader.Cancel()
        SyncLock LinkLoader.LockState
            LinkLoader.State = LoadState.Waiting
        End SyncLock
        '正常取消联机后立即结束陶瓦；若正在关闭启动器，则由 EndProgramForce 同步收尾后再退出，
        '避免启动器先结束导致清理线程被一起掐断。
        If Not IsClosingApp Then ProcessStop(False)
        IsClosingApp = False
        CurrentState = Nothing
        FailCount = 0
        '页面切换
        '回到"选择联机方式"层（同一张卡片内切换，用更短的时长）
        '停在文件传输页时不要被拉回联机页：等用户自己切回联机标签时再显示等待层
        If Not _TransferMode Then ShowLayer(PanSelect, Fast:=True)
    End Sub

    '===============================
    '  页面 UI
    '===============================

    '创建房间
    Private Sub Create_MouseLeftButtonUp() Handles PanSelectCreate.MouseLeftButtonUp
        '陶瓦会自动扫描本机 Minecraft 端口，因此不需要玩家填写端口号
        ClearJoinError()
        JoinNodesFromInvite = False '建房时按自己的设置走
        IsServerSide = True
        RoomCode = Nothing
        Logger.Info("尝试使用陶瓦联机创建房间")
        ChangeState(LinkStates.Loading)
    End Sub

    '加入房间
    Private Shared LastCode As String = Nothing
    ''' <summary>
    ''' 输入邀请码，切换到联机页并立即加入房间。
    ''' </summary>
    ''' <summary>
    ''' 外部入口（自定义事件「加入房间」等）：切到联机页，并把光标放进邀请码输入框。
    ''' 邀请码本身由玩家粘贴，或走下面的 Join(Code) 重载直接加入。
    ''' </summary>
    Public Shared Sub Join()
        Try
            If FrmMain.PageCurrent <> FormMain.PageType.Link Then FrmMain.PageChange(FormMain.PageType.Link)
            If FrmLinkMain IsNot Nothing AndAlso FrmLinkMain.TextJoinCode IsNot Nothing Then FrmLinkMain.TextJoinCode.Focus()
        Catch ex As Exception
            Logger.Warn(ex, "打开联机页失败")
        End Try
    End Sub
    ''' <summary>
    ''' 回退键 / 侧键：联机页是左侧导航的一级页面，按返回不应该跳回首页
    ''' （正在建房或已进房时跳走还会把界面状态丢掉）。有页面栈时仍按正常返回处理。
    ''' </summary>
    Public Overrides Function PageBackInner() As Boolean
        Try
            If FrmMain.PageStack Is Nothing OrElse FrmMain.PageStack.Count = 0 Then
                Hint("联机页请用左侧导航切换页面", HintType.Blue, Key:="LinkBack")
                Return True '吃掉这次返回
            End If
        Catch ex As Exception
        End Try
        Return False
    End Function
    ''' <summary>把输入框里的内容当作邀请码加入（支持直接粘贴整条消息，会自动提取）。</summary>
    Private Sub JoinFromInput()
        Dim Code As String = If(TextJoinCode Is Nothing, "", TextJoinCode.Text)
        If String.IsNullOrWhiteSpace(Code) Then
            ShowJoinError("请先粘贴房主发来的邀请码")
            If TextJoinCode IsNot Nothing Then TextJoinCode.Focus()
            Return
        End If
        JoinInternal(Code)
    End Sub

    Private Sub TextJoinCode_TextChanged(sender As Object, e As TextChangedEventArgs) Handles TextJoinCode.TextChanged
        If LabJoinError IsNot Nothing AndAlso LabJoinError.Visibility = Visibility.Visible Then ClearJoinError()
    End Sub

    Private Sub BtnJoinInline_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnJoinInline.Click
        JoinFromInput()
    End Sub

    Private Sub TextJoinCode_KeyDown(sender As Object, e As KeyEventArgs) Handles TextJoinCode.KeyDown
        If e.Key = Key.Enter Then
            e.Handled = True
            JoinFromInput()
        End If
    End Sub
    Public Sub JoinInternal(Code As String)
        If Code Is Nothing Then Return
        '房主发的整条消息里可能带一行"节点：…"，用它就和房主走同一个中转节点
        JoinNodesFromInvite = False
        JoinNodesOverride = Nothing
        If Code.Contains("节点") Then
            Dim Matched As Text.RegularExpressions.Match = Text.RegularExpressions.Regex.Match(Code, "节点\s*[:：]\s*([^\r\n]+)")
            If Matched.Success Then
                Dim NodeText As String = Matched.Groups(1).Value.Trim
                If NodeText <> "" Then
                    If NodeText <> "-" AndAlso NodeText <> "直连" Then
                        JoinNodesOverride = NodeText.Split({","c, "，"c, ";"c, " "c}, StringSplitOptions.RemoveEmptyEntries).
                            Select(Function(Item) Item.Trim).Where(Function(Item) Item <> "").ToArray
                    End If
                    JoinNodesFromInvite = True
                    Logger.Info($"使用房主消息里的节点：{NodeText}")
                End If
                Code = Code.Replace(Matched.Value, "")
            End If
        End If
        '基础格式校验
        Dim ValidateResult = ValidateCodeFormat(Code)
        If ValidateResult IsNot Nothing Then
            ShowJoinError(ValidateResult)
            If TextJoinCode IsNot Nothing Then TextJoinCode.Focus()
            Return
        End If
        ClearJoinError()
        Code = FixCodeFormat(Code)
        Logger.Info($"实际使用的邀请码：{Code}")
        '基础信息
        IsServerSide = False
        RoomCode = Code
        LastCode = Code
        '启动
        ChangeState(LinkStates.Loading)
    End Sub
    '===== 加入房间：邀请码错误时就地反馈（不弹消息） =====

    Private Const JoinErrorRed As String = "#E05555"

    ''' <summary>在当前选择页上就地显示邀请码错误：文字展开、外框与输入框描边变红、输入行抖动一下。</summary>
    Private Sub ShowJoinError(Message As String)
        Try
            If LabJoinError Is Nothing Then Return
            Message = If(String.IsNullOrWhiteSpace(Message), "邀请码有误，请检查后重试！", Message.TrimStart("$"))
            AniStop("Link Join Error Text")
            AniStop("Link Join Error Shake")
            ResetJoinInputShake()
            LabJoinError.Text = Message
            Dim Width As Double = If(PanStage IsNot Nothing AndAlso PanStage.ActualWidth > 1, PanStage.ActualWidth, 548)
            LabJoinError.Height = Double.NaN
            LabJoinError.Visibility = Visibility.Visible
            LabJoinError.Measure(New Size(Math.Max(Width - 2, 120), Double.PositiveInfinity))
            Dim TargetH As Double = Math.Max(LabJoinError.DesiredSize.Height, 16)
            If AniControlEnabled <> 0 OrElse Not IsLoaded Then
                LabJoinError.Height = Double.NaN
                LabJoinError.Opacity = 1
            Else
                LabJoinError.Opacity = 0
                LabJoinError.Height = 0
                Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
                AniStart({
                    AaOpacity(LabJoinError, 1, 170, 0, Ease),
                    AaDouble(LabJoinError, FrameworkElement.HeightProperty, TargetH, 190, 0, Ease)
                }, "Link Join Error Text")
            End If
            SetJoinErrorRed(True)
            StartJoinErrorShake(0)
        Catch ex As Exception
            Logger.Warn(ex, "显示邀请码错误失败")
        End Try
    End Sub

    ''' <summary>在面板重新入位前先把错误行摆好（不带动画），这样目标高度测量会把它算进去。</summary>
    Private Sub PrepareJoinError(Message As String)
        Try
            If LabJoinError Is Nothing Then Return
            Message = If(String.IsNullOrWhiteSpace(Message), "邀请码有误，请检查后重试！", Message.TrimStart("$"))
            AniStop("Link Join Error Text")
            AniStop("Link Join Error Shake")
            ResetJoinInputShake()
            LabJoinError.Text = Message
            LabJoinError.Height = Double.NaN
            LabJoinError.Opacity = 1
            LabJoinError.Visibility = Visibility.Visible
            SetJoinErrorRed(True)
        Catch ex As Exception
            Logger.Warn(ex, "准备邀请码错误提示失败")
        End Try
    End Sub

    ''' <summary>清掉邀请码错误反馈（用户改输入 / 再次提交 / 切换页时调用）。</summary>
    Private Sub ClearJoinError(Optional Animate As Boolean = True)
        Try
            AniStop("Link Join Error Shake")
            ResetJoinInputShake()
            SetJoinErrorRed(False)
            If LabJoinError Is Nothing OrElse LabJoinError.Visibility <> Visibility.Visible Then
                If LabJoinError IsNot Nothing Then
                    LabJoinError.Height = Double.NaN
                    LabJoinError.Opacity = 0
                End If
                Return
            End If
            AniStop("Link Join Error Text")
            If Not Animate OrElse AniControlEnabled <> 0 OrElse Not IsLoaded Then
                LabJoinError.Visibility = Visibility.Collapsed
                LabJoinError.Height = Double.NaN
                LabJoinError.Opacity = 0
                Return
            End If
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Weak)
            If Double.IsNaN(LabJoinError.Height) Then LabJoinError.Height = LabJoinError.ActualHeight
            Dim Capture As TextBlock = LabJoinError
            AniStart({
                AaOpacity(LabJoinError, -LabJoinError.Opacity, 130, 0, Ease),
                AaDouble(LabJoinError, FrameworkElement.HeightProperty, -LabJoinError.Height, 150, 0, Ease),
                AaCode(
                    Sub()
                        Try
                            Capture.Visibility = Visibility.Collapsed
                            Capture.Height = Double.NaN
                            Capture.Opacity = 0
                        Catch ex As Exception
                        End Try
                    End Sub, 0, True)
            }, "Link Join Error Text")
        Catch ex As Exception
            Logger.Warn(ex, "清除邀请码错误失败")
        End Try
    End Sub

    Private Sub SetJoinErrorRed(ShowError As Boolean)
        Try
            If PanSelectJoin Is Nothing Then Return
            If ShowError Then
                AniStop("Link Hover Join Border")
                AniStop("Link Join Error Block")
                AniStop("Link Join Error Code")
                If AniControlEnabled <> 0 OrElse Not IsLoaded Then
                    PanSelectJoin.BorderBrush = New MyColor(JoinErrorRed)
                    If JoinCodeErrorBorder IsNot Nothing Then JoinCodeErrorBorder.BorderBrush = New MyColor(JoinErrorRed)
                    Return
                End If
                Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Weak)
                Dim BlockCur As MyColor = BrushColor(TryCast(PanSelectJoin.GetValue(Border.BorderBrushProperty), Brush))
                AniStart(AaColor(PanSelectJoin, Border.BorderBrushProperty, New MyColor(JoinErrorRed) - BlockCur, 170, 0, Ease), "Link Join Error Block")
                If JoinCodeErrorBorder IsNot Nothing Then
                    Dim CodeCur As MyColor = BrushColor(TryCast(JoinCodeErrorBorder.GetValue(Border.BorderBrushProperty), Brush))
                    AniStart(AaColor(JoinCodeErrorBorder, Border.BorderBrushProperty, New MyColor(JoinErrorRed) - CodeCur, 170, 0, Ease), "Link Join Error Code")
                End If
            Else
                AniStop("Link Join Error Block")
                If AniControlEnabled <> 0 OrElse Not IsLoaded Then
                    If PanSelectJoin.IsMouseOver Then
                        PanSelectJoin.BorderBrush = New MyColor("#D4E2CB")
                    Else
                        PanSelectJoin.SetResourceReference(Border.BorderBrushProperty, "BrushBorder")
                    End If
                    If JoinCodeErrorBorder IsNot Nothing Then JoinCodeErrorBorder.BorderBrush = Brushes.Transparent
                    Return
                End If
                AnimateHoverBorder(PanSelectJoin, PanSelectJoin.IsMouseOver, "#D4E2CB", "BrushBorder", "Link Hover Join Border")
                If JoinCodeErrorBorder IsNot Nothing Then
                    AniStop("Link Join Error Code")
                    Dim CodeCur As MyColor = BrushColor(TryCast(JoinCodeErrorBorder.GetValue(Border.BorderBrushProperty), Brush))
                    If CodeCur.A > 0.01 Then
                        AniStart(AaColor(JoinCodeErrorBorder, Border.BorderBrushProperty, New MyColor(0, 0, 0, 0) - CodeCur, 170, 0, New AniEaseOutFluent(AniEasePower.Weak)), "Link Join Error Code")
                    End If
                End If
            End If
        Catch ex As Exception
            Logger.Warn(ex, "更新邀请码错误描边失败")
        End Try
    End Sub

    Private Sub ResetJoinInputShake()
        Try
            If JoinInputRow Is Nothing Then Return
            Dim T As TranslateTransform = TryCast(JoinInputRow.RenderTransform, TranslateTransform)
            If T IsNot Nothing Then T.X = 0
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>输入行左右快速衰减抖动（0 → +8 → -7 → +4 → -4 → +1 → -2 → 0）。</summary>
    Private Sub StartJoinErrorShake(Optional Delay As Integer = 0)
        Try
            If JoinInputRow Is Nothing Then Return
            ResetJoinInputShake()
            If AniControlEnabled <> 0 OrElse Not IsLoaded Then Return
            Dim T As TranslateTransform = EnsureTranslateX(JoinInputRow)
            Dim Linear As AniEase = New AniEaseLinear
            AniStart({
                AaDouble(T, TranslateTransform.XProperty, 8, 50, Delay, Linear),
                AaDouble(T, TranslateTransform.XProperty, -15, 60, Delay + 50, Linear),
                AaDouble(T, TranslateTransform.XProperty, 11, 60, Delay + 110, Linear),
                AaDouble(T, TranslateTransform.XProperty, -8, 55, Delay + 170, Linear),
                AaDouble(T, TranslateTransform.XProperty, 5, 50, Delay + 225, Linear),
                AaDouble(T, TranslateTransform.XProperty, -3, 45, Delay + 275, Linear),
                AaDouble(T, TranslateTransform.XProperty, 2, 45, Delay + 320, Linear)
            }, "Link Join Error Shake")
        Catch ex As Exception
            Logger.Warn(ex, "邀请码输入抖动失败")
        End Try
    End Sub

    ''' <summary>服务端判定邀请码无效：退回选择页，在输入框上直接抖红并显示原因。</summary>
    Private Sub ReturnToJoinWithError(Message As String)
        Try
            PrepareJoinError(Message)
            BackToWaiting()
            If TextJoinCode IsNot Nothing Then
                TextJoinCode.Focus()
                TextJoinCode.SelectAll()
            End If
            StartJoinErrorShake(160)
        Catch ex As Exception
            Logger.Warn(ex, "返回邀请码输入失败")
        End Try
    End Sub

    ''' <summary>
    ''' 校验邀请码格式。格式正确时返回 Nothing，否则返回错误原因。
    ''' </summary>
    Public Shared Function ValidateCodeFormat(Code As String) As String
        If Code Is Nothing Then Return "邀请码为空！"
        Code = FixCodeFormat(Code)
        If Code.Length = 0 Then Return "邀请码为空！"
        '旧版缘启的邀请码
        If Code.Length >= 14 AndAlso Code(0) = "P"c AndAlso Code(5) = "-"c Then
            Return "这是旧版缘启的邀请码，陶瓦联机无法使用。请让房主更新后重新创建房间！"
        End If
        '陶瓦的房间码形如 U/XXXX-XXXX-XXXX-XXXX
        If Code.Length <> 21 OrElse Not Code.StartsWithF("U/") Then
            Return "邀请码格式有误，请让房主使用 缘启 的陶瓦联机创建房间！"
        End If
        For Each Pos As Integer In {6, 11, 16} 'U/ 之后每 5 个字符有一个连字符
            If Code(Pos) <> "-"c Then Return "邀请码格式有误，请检查是否复制完整！"
        Next
        For i = 0 To Code.Length - 1
            If i <= 1 OrElse Code(i) = "-"c Then Continue For '跳过 U/ 前缀与连字符
            If (Code(i) >= "0"c AndAlso Code(i) <= "9"c) OrElse (Code(i) >= "A"c AndAlso Code(i) <= "Z"c) Then Continue For
            Return "邀请码中包含无效字符，请检查是否复制完整！"
        Next
        Return Nothing
    End Function
    ''' <summary>
    ''' 把用户输入（可能是整条消息）修正为标准格式的邀请码。
    ''' </summary>
    Private Shared Function FixCodeFormat(Code As String) As String
        Code = Code.Between("【", "】").Between("[", "]") '从完整消息中提取
        Code = Code.Replace(" ", "").Replace(vbTab, "").Replace(vbCr, "").Replace(vbLf, "") '去掉空白
        Code = Code.Upper.Replace("O", "0").Replace("I", "1") '输入修正
        Return Code
    End Function

    '自动加入

    ''' <summary>
    ''' 切换到联机页并立即加入指定房间。
    ''' </summary>
    Public Shared Sub Join(Code As String)
        If LinkState <> LinkStates.Waiting Then
            Hint("你已经在联机房间中了！", HintType.Red)
        ElseIf FrmMain.PageCurrent = FormMain.PageType.Link Then
            FrmLinkMain.JoinInternal(Code)
        Else
            AutoJoinCode = Code
            FrmMain.PageChange(FormMain.PageType.Link, FormMain.PageSubType.LinkMain)
        End If
    End Sub
    '在进入页面时自动尝试加入房间
    Private Shared AutoJoinCode As String = Nothing
    Private Sub PanSelectJoin_Loaded() Handles PanSelectJoin.Loaded
        If AutoJoinCode Is Nothing Then Return
        If LinkState = LinkStates.Waiting Then JoinInternal(AutoJoinCode)
        AutoJoinCode = Nothing
    End Sub

    '页脚：打开陶瓦联机文档
    Private Sub BtnFooter_Click() Handles BtnFooter.Click
        OpenWebsite("https://burningtnt.github.io/Terracotta/")
    End Sub

    '===============================
    '  页面 UI
    '===============================

    ''' <summary>由 Waiting 切换到 Loading。</summary>
    Private Sub SwitchToLoading(OldState As LinkStates)
        CancelRequested = False
        '清理变量
        FailCount = 0
        CurrentState = Nothing
        '加载器与进程状态
        LinkLoader.Start(IsForceRestart:=True)
        '页面切换会由卡片内过渡完成
        'UI 更新（先就位再切换，测量高度和分块入场都按加载态来）
        UpdateProgressBar(0)
        LinkStartTick = GetTimeMs()
        SetLoadDescStyle(True)
        If BtnLoadCancel IsNot Nothing Then BtnLoadCancel.Visibility = Visibility.Visible
        If PanLoadRetryGroup IsNot Nothing Then PanLoadRetryGroup.Visibility = Visibility.Collapsed
        LabLoadTitle.Text = If(IsServerSide, "创建房间", "加入房间")
        UpdateLoadingPage("正在准备联机模块……", "准备联机模块")
        StartLyricTimer()
        If Not _TransferMode Then ShowLayer(PanRoom)
    End Sub

    ''' <summary>由 Loading 切换到 Failed。</summary>
    Private Sub SwitchToFailed(OldState As LinkStates)
        '先取出写给玩家的原因：如果服务端判定邀请码无效，直接退回选择页在输入框上就地提示，不再进入失败面板
        Dim Brief As String = LinkLoader.Error.GetDisplay(False)
        Dim InnerEx As Exception = LinkLoader.Error
        If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Do While InnerEx.InnerException IsNot Nothing
            InnerEx = InnerEx.InnerException
            If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Loop
        If Not IsServerSide AndAlso Brief.StartsWithF("$") AndAlso Brief.Contains("邀请码无效") Then
            Dim FirstLine As String = Brief.TrimStart("$").Split(New String() {vbCrLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            If String.IsNullOrWhiteSpace(FirstLine) Then FirstLine = "邀请码无效，或者房间已经过期。"
            ReturnToJoinWithError(FirstLine)
            Return
        End If
        '加载器与进程状态（失败时彻底停止模块，避免残留异常状态影响下次建房）
        LinkLoader.Cancel()
        '不要立刻杀掉模块：它在退出时才会把 application.log 写完。
        '后台等几秒再停，然后把日志末尾贴到失败卡片上，省得玩家到处找文件。
        RunInNewThread(
            Sub()
                '模块的 application.log 只在退出时才刷盘，实例临时目录随后又会被清掉，
                '所以先让它正常退出、把日志复制出来，再兜底强停。
                Dim Tail As String = ModTerracotta.ShutdownAndCollectLog(6000, 25)
                Try
                    ProcessStop(True)
                Catch ex As Exception
                End Try
                If String.IsNullOrWhiteSpace(Tail) Then Return
                RunInUi(
                    Sub()
                        Try
                            If FrmLinkMain Is Nothing OrElse FrmLinkMain.LabLoadDesc Is Nothing Then Return
                            If LinkState <> LinkStates.Failed Then Return
                            FrmLinkMain.LabLoadDesc.Text = FrmLinkMain.LabLoadDesc.Text & vbCrLf & vbCrLf & "模块日志：" & vbCrLf & Tail
                        Catch ex As Exception
                        End Try
                    End Sub)
            End Sub, "Link Failure Diag")
        'UI 更新
        UpdateProgressBar(1)
        UpdateStepBar(LinkLoader.Progress, IsFailed:=True)
        '失败时把内存里的模块日志落盘一份，方便反馈时取用（只写一次，不会拖慢界面）
        ModTerracotta.DumpModuleLog()
        '显示错误信息
        LabLoadTitle.Text = FailReason
        '取出最内层带 $ 前缀的那句，它才是写给玩家看的
        Do While InnerEx.InnerException IsNot Nothing
            InnerEx = InnerEx.InnerException
            If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Loop
        DescPhase = "idle"
        DescPendingText = Nothing
        If LabLoadDesc IsNot Nothing Then LabLoadDesc.Opacity = 1
        LabLoadDesc.Text = If(Brief.StartsWithF("$"), Brief.TrimStart("$"), LinkLoader.Error.GetDisplay(True))
        If BtnLoadCancel IsNot Nothing Then BtnLoadCancel.Visibility = Visibility.Collapsed
        If PanLoadRetryGroup IsNot Nothing Then PanLoadRetryGroup.Visibility = Visibility.Visible
        Logger.Warn(LinkLoader.Error, LabLoadTitle.Text)
        StopLyricTimer()
    End Sub

    Private Sub SetLoadDescStyle(HintMode As Boolean)
        Try
            If LabLoadDesc Is Nothing Then Return
            LabLoadDesc.FontWeight = If(HintMode, FontWeights.SemiBold, FontWeights.Normal)
            LabLoadDesc.FontSize = If(HintMode, 17.0, 14.0)
        Catch ex As Exception
        End Try
    End Sub

    Private Sub UpdateLoadingPage(Title As String, FailBrief As String, Optional WaitHint As String = Nothing)
        If FailReason = FailBrief & "失败" Then Return
        FailReason = FailBrief & "失败"
        Logger.Info($"开始步骤：{Title}")
        RunInUiWait(
        Sub()
            Try
                If FrmLinkMain Is Nothing OrElse FrmLinkMain.LabLoadDesc Is Nothing Then Return
                '文字先挂起，等阶段动画滚到这一步时一起显示
                FrmLinkMain.PendingDesc = Title
                FrmLinkMain.ShowPhase(FailBrief)
            Catch ex As Exception
            End Try
        End Sub)
    End Sub
    Private FailReason As String = "准备联机模块"

    '取消加载 / 返回等待页
    ''' <summary>
    ''' 直接退回「未连接」面板。
    ''' 加载器、模块和三个面板一起复位，保证一定回到选择界面。
    ''' </summary>
    Private Sub BackToWaiting()
        Try
            CancelRequested = True
            LinkLoader.Cancel()
            SyncLock LinkLoader.LockState
                LinkLoader.State = LoadState.Waiting
            End SyncLock
            ProcessStop(False)
            CurrentState = Nothing
            FailCount = 0
            LinkState = LinkStates.Waiting
            StopLyricTimer()
            '按钮状态复位：连接中显示取消，失败组收起
            If BtnLoadCancel IsNot Nothing Then BtnLoadCancel.Visibility = Visibility.Visible
            If PanLoadRetryGroup IsNot Nothing Then PanLoadRetryGroup.Visibility = Visibility.Collapsed
            '回到选择层（用更短的时长，卡片缩回不拖沓）
            ShowLayer(PanSelect, Fast:=True)
            Logger.Info("已取消联机并回到选择界面")
        Catch ex As Exception
            Logger.Warn(ex, "取消联机失败")
        End Try
    End Sub
    Private Sub BtnLoadCancel_Click() Handles BtnLoadCancel.Click
        BackToWaiting()
    End Sub

    '' <summary>失败后重试：清掉失败态，按上次的方式重新连一次。</summary>
    Private Sub BtnLoadRetry_Click() Handles BtnLoadRetry.Click
        Try
            CancelRequested = False
            FailCount = 0
            CurrentState = Nothing
            LinkState = LinkStates.Waiting
            ChangeState(LinkStates.Loading)
        Catch ex As Exception
            Logger.Warn(ex, "联机重试失败")
            BackToWaiting()
        End Try
    End Sub

    '' <summary>失败后返回：回到选择界面。</summary>
    Private Sub BtnLoadBack_Click() Handles BtnLoadBack.Click
        BackToWaiting()
    End Sub

    '===============================
    '  阶段（歌词式滚动）
    '===============================
    '约定：四行文字始终填满（上一行 / 当前 / 下一步 / 再下一步），
    '任何时刻都不留空格；过渡只做"整块上移一行 + 两行字号互换"，由定时器按时间推进。
    '每一步的数值都会写进日志，可以仅凭日志核对动画是否真的在走。

    Private Const LyricRowHeight As Double = 42.0
    ''' <summary>每个阶段的保底停留时间（毫秒）。</summary>
    Private Const LyricMinDwell As Integer = 900
    ''' <summary>划线时长（毫秒）。</summary>
    Private Const LyricStrikeMs As Integer = 180
    ''' <summary>划线结束后停一下再滚。</summary>
    Private Const LyricStrikeHold As Integer = 120
    ''' <summary>整块上移一行的时长（毫秒）。</summary>
    Private Const LyricRollMs As Integer = 620

    Private LyricStages As String() = Nothing
    Private LyricIndex As Integer = -1 '当前中间那一行是第几阶段
    Private LyricWanted As Integer = -1 '流程真正走到第几阶段
    Private LyricPhase As String = "idle" '"dwell" / "strike" / "roll"
    Private LyricPhaseStart As Integer = 0
    Private LyricTimer As System.Windows.Threading.DispatcherTimer = Nothing
    Private LyricLastLogTick As Integer = 0
    Private PendingDesc As String = Nothing
    '描述文字的进场/退场
    Private Const DescFadeOutMs As Integer = 130
    Private Const DescFadeInMs As Integer = 190
    Private DescPhase As String = "idle" '"idle" / "out" / "in"
    Private DescPhaseStart As Integer = 0
    Private DescPendingText As String = Nothing
    Private LyricBrushRow1 As SolidColorBrush = Nothing
    Private LyricBrushRow2 As SolidColorBrush = Nothing
    Private LyricBrushBar As SolidColorBrush = Nothing
    Private BarRollFrom As Double = 0
    Private BarRollTo As Double = 0
    Private BarFullAt165 As Double = 0

    Private Function LyricLabs() As TextBlock()
        If LabLyric0 Is Nothing OrElse LabLyric1 Is Nothing OrElse LabLyric2 Is Nothing OrElse LabLyric3 Is Nothing Then Return Nothing
        Return {LabLyric0, LabLyric1, LabLyric2, LabLyric3}
    End Function

    Private Function LyricBars() As Shapes.Rectangle()
        If BarLyric0 Is Nothing OrElse BarLyric1 Is Nothing OrElse BarLyric2 Is Nothing Then Return Nothing
        Return {BarLyric0, BarLyric1, BarLyric2, Nothing}
    End Function

    ''' <summary>各阶段的名字（房主 / 加入方不同）。</summary>
    Private Function GetStages() As String()
        Return If(IsServerSide,
            {"准备联机模块", "检查联机组件", "等待开放局域网", "接入中转节点", "房间创建完成"},
            {"准备联机模块", "检查联机组件", "加入房间", "连接房主", "进入房间完成"})
    End Function

    ''' <summary>把当前步骤归到阶段序号。</summary>
    Private Function StageFromPhase(PhaseKey As String) As Integer
        If PhaseKey Is Nothing Then Return 0
        If PhaseKey.Contains("房间创建完成") OrElse PhaseKey.Contains("进入房间完成") Then Return 4
        If PhaseKey.Contains("等待开放局域网") Then Return 2
        If IsServerSide Then
            If PhaseKey.Contains("创建房间") OrElse PhaseKey.Contains("接入中转") Then Return 3
        Else
            If PhaseKey.Contains("加入房间") Then Return 2
            If PhaseKey.Contains("连接房主") OrElse PhaseKey.Contains("建立连接") OrElse
               PhaseKey.Contains("等待联机模块") Then Return 3
        End If
        If PhaseKey.Contains("检查") OrElse PhaseKey.Contains("下载") OrElse PhaseKey.Contains("解压") OrElse
           PhaseKey.Contains("启动") OrElse PhaseKey.Contains("CPU") OrElse PhaseKey.Contains("地址") Then Return 1
        Return 0
    End Function

    ''' <summary>步骤变了：阶段与下方文字一起走。</summary>
    Private Sub ShowPhase(PhaseKey As String)
        Try
            SetLyricStage(GetStages(), StageFromPhase(PhaseKey), False)
            FlushDescIfCaught()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>阶段追上流程了才换下方文字。</summary>
    Private Sub FlushDescIfCaught()
        Try
            If LabLoadDesc Is Nothing Then Return
            If LyricPhase <> "idle" Then Return
            If LyricIndex <> LyricWanted Then Return
            If PendingDesc Is Nothing Then Return
            Dim Text As String = PendingDesc
            PendingDesc = Nothing
            If Text = LabLoadDesc.Text Then Return
            DescPendingText = Text
            '正在淡入淡出就只更新目标文字，等这一轮走完再换
            If DescPhase <> "idle" Then Return
            DescPhase = "out"
            DescPhaseStart = GetTimeMs()
            StartLyricTimer()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>描述文字：淡出 → 换字 → 淡入（由同一个定时器驱动，不依赖动画对象）。</summary>
    Private Sub TickDesc()
        Try
            If DescPhase = "idle" Then Return
            If LabLoadDesc Is Nothing Then
                DescPhase = "idle"
                Return
            End If
            Dim Elapsed As Integer = GetTimeMs() - DescPhaseStart
            Select Case DescPhase
                Case "out"
                    Dim Q As Double = Math.Min(1.0, Elapsed / DescFadeOutMs)
                    LabLoadDesc.Opacity = 1 - 0.92 * Q
                    If Elapsed >= DescFadeOutMs Then
                        If DescPendingText IsNot Nothing Then
                            LabLoadDesc.Text = DescPendingText
                            DescPendingText = Nothing
                        End If
                        DescPhase = "in"
                        DescPhaseStart = GetTimeMs()
                    End If
                Case "in"
                    Dim Q As Double = Math.Min(1.0, Elapsed / DescFadeInMs)
                    LabLoadDesc.Opacity = 0.08 + 0.92 * Q
                    If Elapsed >= DescFadeInMs Then
                        LabLoadDesc.Opacity = 1
                        DescPhase = "idle"
                    End If
            End Select
        Catch ex As Exception
            DescPhase = "idle"
        End Try
    End Sub

    ''' <summary>等阶段动画彻底走完。</summary>
    Private Sub WaitLyricIdle(MaxMs As Integer)
        Try
            Dim Start As Integer = GetTimeMs()
            Do
                If LyricPhase = "idle" AndAlso DescPhase = "idle" AndAlso LyricIndex >= LyricWanted Then Return
                If GetTimeMs() - Start > MaxMs Then Return
                Thread.Sleep(50)
            Loop
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>失败 / 完成时用。</summary>
    Private Sub UpdateStepBar(Progress As Double, Optional IsFailed As Boolean = False)
        Try
            Dim Stages As String() = GetStages()
            If IsFailed Then
                SetLyricStage(Stages, Math.Max(0, LyricIndex), True)
            ElseIf Progress >= 0.99 Then
                SetLyricStage(Stages, Stages.Length - 1, False)
            End If
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>流程走到第 Index 阶段：直接落位或开始推进动画。</summary>
    Private Sub SetLyricStage(Stages As String(), Index As Integer, Optional IsFailed As Boolean = False)
        Try
            If PanLyricInner Is Nothing OrElse LyricLabs() Is Nothing Then Return
            If Not Dispatcher.CheckAccess() Then
                Dispatcher.BeginInvoke(New Action(Sub() SetLyricStage(Stages, Index, IsFailed)))
                Return
            End If
            Dim Changed As Boolean = (LyricStages Is Nothing OrElse String.Join("|", LyricStages) <> String.Join("|", Stages))
            LyricStages = Stages
            Dim Target As Integer = Math.Max(0, Math.Min(Index, Stages.Length - 1))
            If IsFailed Then
                LyricPhase = "idle"
                If LyricIndex < 0 Then RenderLyric(Target)
                SetAccentColor(True)
                LyricWanted = Math.Max(0, LyricIndex)
                Return
            End If
            If Changed OrElse LyricIndex < 0 OrElse Target < LyricIndex Then
                RenderLyric(Target)
                LyricWanted = Target
                FlushDescIfCaught()
                Return
            End If
            LyricWanted = Target
            If LyricPhase = "idle" Then BeginDwell()
        Catch ex As Exception
            Logger.Warn(ex, "切换联机阶段失败")
        End Try
    End Sub

    Private Sub BeginDwell()
        Try
            If LyricIndex >= LyricWanted Then
                LyricPhase = "idle"
                FlushDescIfCaught()
                Return
            End If
            LyricPhase = "dwell"
            LyricPhaseStart = GetTimeMs()
            StartLyricTimer()
        Catch ex As Exception
        End Try
    End Sub

    Private Sub StartLyricTimer()
        Try
            If LyricTimer Is Nothing Then
                LyricTimer = New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(25)}
                AddHandler LyricTimer.Tick, Sub(Sender As Object, Args As EventArgs) LyricTick()
            End If
            If Not LyricTimer.IsEnabled Then LyricTimer.Start()
        Catch ex As Exception
            Logger.Warn(ex, "启动联机阶段定时器失败")
        End Try
    End Sub

    Private Sub StopLyricTimer()
        Try
            If LyricTimer IsNot Nothing Then LyricTimer.Stop()
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>心跳：停留 → 划线 → 滚一行 → 落位。</summary>
    Private Sub LyricTick()
        Try
            TickDesc()
            If LyricStages Is Nothing Then Exit Sub
            If LyricPhase = "idle" Then
                If LyricIndex < LyricWanted Then
                    BeginDwell()
                ElseIf LyricIndex > LyricWanted Then
                    RenderLyric(LyricWanted)
                Else
                    FlushDescIfCaught()
                End If
                Return
            End If
            Dim Elapsed As Integer = GetTimeMs() - LyricPhaseStart
            Select Case LyricPhase
                Case "dwell"
                    If LyricIndex >= LyricWanted Then
                        LyricPhase = "idle"
                        FlushDescIfCaught()
                        Return
                    End If
                    If Elapsed >= LyricMinDwell Then
                        If LyricIndex >= LyricStages.Length - 1 Then
                            LyricPhase = "idle"
                            FlushDescIfCaught()
                            Return
                        End If
                        LyricPhase = "strike"
                        LyricPhaseStart = GetTimeMs()
                        Logger.Trace($"联机阶段：开始划线（第 {LyricIndex + 1} 行，共 {LyricStages.Length} 行）")
                    End If
                Case "strike"
                    ApplyStrike(Math.Min(1.0, Elapsed / LyricStrikeMs))
                    If Elapsed >= LyricStrikeMs + LyricStrikeHold Then
                        LyricPhase = "roll"
                        LyricPhaseStart = GetTimeMs()
                        LyricLastLogTick = 0
                        '划线长度按字号比例换算（16.5 → 13），不重新测量，避免量到缓存值导致"线不变"
                        If BarLyric1 IsNot Nothing Then
                            BarRollFrom = BarLyric1.Width
                            If BarRollFrom <= 1 Then BarRollFrom = MeasureText(LabLyric1) + 2
                            BarRollTo = BarRollFrom * 13.0 / 16.5
                        End If
                        ApplyRoll(0)
                        Logger.Trace("联机阶段：开始滚动")
                    End If
                Case "roll"
                    Dim P As Double = EaseRoll(Math.Min(1.0, Elapsed / LyricRollMs))
                    ApplyRoll(P)
                    If Elapsed - LyricLastLogTick >= 120 Then
                        LyricLastLogTick = Elapsed
                        Dim LabsLog As TextBlock() = LyricLabs()
                        Logger.Trace($"联机阶段：滚动 {Elapsed}ms 位移={PanLyricInner.Margin.Top:0.0} 上字号={LabsLog(1).FontSize:0.0} 中字号={LabsLog(2).FontSize:0.0} 线长={If(BarLyric1 Is Nothing, -1, BarLyric1.Width):0.0} 上色={ColorText(LabsLog(1).Foreground)} 中色={ColorText(LabsLog(2).Foreground)}")
                    End If
                    If Elapsed >= LyricRollMs Then
                        '先把 p=1 这一帧画出来，落位帧与它完全一致，收尾不会有一点跳动
                        ApplyRoll(1.0)
                        Dim NextIdx As Integer = Math.Min(LyricIndex + 1, LyricStages.Length - 1)
                        RenderLyric(NextIdx)
                        Logger.Trace($"联机阶段：落位到第 {NextIdx + 1} 行 [{LabLyric0.Text}|{LabLyric1.Text}|{LabLyric2.Text}|{LabLyric3.Text}] 位移={PanLyricInner.Margin.Top:0.0}")
                        BeginDwell()
                    End If
                Case Else
                    LyricPhase = "idle"
                    FlushDescIfCaught()
            End Select
        Catch ex As Exception
            LyricPhase = "idle"
            Logger.Warn(ex, "联机阶段动画出错")
        End Try
    End Sub

    ''' <summary>划线：当前行从左往右长出线。</summary>
    Private Sub ApplyStrike(Progress As Double)
        Try
            If LabLyric1 Is Nothing OrElse BarLyric1 Is Nothing Then Return
            Dim Full As Double = MeasureText(LabLyric1) + 2
            BarLyric1.Width = Full * Math.Max(0.0, Math.Min(1.0, Progress))
            BarLyric1.Opacity = 0.85
            If Progress >= 1 Then BarFullAt165 = Full
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 滚动：整块上移一行；同时上格缩到 13 号变灰、中格放大到 16.5 变主题色、划线一起缩短。
    ''' Progress 从 0 到 1，所有属性都是绝对赋值，不存在累积误差。
    ''' </summary>
    Private Sub ApplyRoll(Progress As Double)
        Try
            If PanLyricInner Is Nothing Then Return
            Dim Labs As TextBlock() = LyricLabs()
            If Labs Is Nothing Then Return
            Dim P As Double = Math.Max(0.0, Math.Min(1.0, Progress))
            PanLyricInner.Margin = New Thickness(0, -LyricRowHeight * P, 0, 0)
            Labs(1).FontSize = 16.5 - 3.5 * P
            Labs(1).Opacity = 1.0 - 0.58 * P
            Labs(2).FontSize = 13.0 + 3.5 * P
            Labs(2).Opacity = 0.42 + 0.58 * P
            '最下面那一格正在滑进等待位：透明度从 0.16 升到 0.42，落位后正好接上，不会突然变"灰"
            Labs(3).Opacity = 0.16 + 0.26 * P
            '划线：先做这一步，且单独保护，颜色出问题也不影响线长
            Try
                If BarLyric1 IsNot Nothing Then
                    '线长跟着当前字号走：16.5 号时的完整线长 × (当前字号 / 16.5)
                    If BarFullAt165 <= 1 Then BarFullAt165 = MeasureTextAt(Labs(1), 16.5) + 2
                    BarLyric1.Width = BarFullAt165 * (Labs(1).FontSize / 16.5)
                    BarLyric1.Opacity = 0.85 - 0.30 * P
                End If
            Catch ex As Exception
                Logger.Warn(ex, "滚动时调整划线失败")
            End Try
            '颜色：文字与划线一起按进度插值
            Try
                Dim AccentColor As Color = ColorOf(AccentBrush(False), Colors.Green)
                Dim FadedColor As Color = ColorOf(FadedBrush(), Colors.Gray)
                '每帧新建画刷再赋值：改已赋值画刷的 Color 在冻结状态下会抛异常，颜色就永远不变
                Labs(1).Foreground = New SolidColorBrush(LerpColor(AccentColor, FadedColor, P))
                Labs(2).Foreground = New SolidColorBrush(LerpColor(FadedColor, AccentColor, P))
                If BarLyric1 IsNot Nothing Then BarLyric1.Fill = New SolidColorBrush(LerpColor(AccentColor, FadedColor, P))
            Catch ex As Exception
                Logger.Warn(ex, "滚动时颜色过渡失败")
            End Try
        Catch ex As Exception
            Logger.Warn(ex, "滚动失败")
        End Try
    End Sub

    ''' <summary>两端缓动（划线的淡入这类短动画用）。</summary>
    Private Function ColorText(B As Brush) As String
        Dim S As SolidColorBrush = TryCast(B, SolidColorBrush)
        If S Is Nothing Then Return "非纯色"
        Return $"#{S.Color.R:X2}{S.Color.G:X2}{S.Color.B:X2}"
    End Function

    Private Sub EnsureLyricBrushes()
        If LyricBrushRow1 Is Nothing Then LyricBrushRow1 = New SolidColorBrush(Colors.Gray)
        If LyricBrushRow2 Is Nothing Then LyricBrushRow2 = New SolidColorBrush(Colors.Gray)
        If LyricBrushBar Is Nothing Then LyricBrushBar = New SolidColorBrush(Colors.Gray)
    End Sub

    Private Function ColorOf(B As Brush, Fallback As Color) As Color
        Dim S As SolidColorBrush = TryCast(B, SolidColorBrush)
        If S Is Nothing Then Return Fallback
        Return S.Color
    End Function

    ''' <summary>两色按进度插值（颜色也能平滑过渡）。</summary>
    Private Function ClampByte(V As Double) As Byte
        If V <= 0 Then Return 0
        If V >= 255 Then Return 255
        Return CByte(Math.Round(V))
    End Function

    ''' <summary>
    ''' 两色按进度插值。注意：VB 里 Byte - Byte 的运算结果仍是 Byte，
    ''' 通道值下降时（例如 0x9B → 0x8A）会直接抛 OverflowException，
    ''' 所以必须先转成 Double 再算，否则整段颜色代码每帧都会失败。
    ''' </summary>
    Private Function LerpColor(A As Color, B As Color, P As Double) As Color
        Dim T As Double = Math.Max(0.0, Math.Min(1.0, P))
        Dim CA As Color = A, CB As Color = B
        Dim Alpha As Double = CDbl(CA.A) + (CDbl(CB.A) - CDbl(CA.A)) * T
        Dim Red As Double = CDbl(CA.R) + (CDbl(CB.R) - CDbl(CA.R)) * T
        Dim Green As Double = CDbl(CA.G) + (CDbl(CB.G) - CDbl(CA.G)) * T
        Dim Blue As Double = CDbl(CA.B) + (CDbl(CB.B) - CDbl(CA.B)) * T
        Return Color.FromArgb(ClampByte(Alpha), ClampByte(Red), ClampByte(Green), ClampByte(Blue))
    End Function

    Private Function EaseInOut(P As Double) As Double
        Return (1 - Math.Cos(Math.PI * P)) / 2
    End Function

    ''' <summary>
    ''' 滚动专用曲线：起步略快、尾段长距离缓慢衰减（幂次越高，收尾越"软"）。
    ''' 直接线性或余弦曲线在结束瞬间速度归零太快，看起来就像"滑到位又被钉住"。
    ''' </summary>
    Private Function EaseRoll(P As Double) As Double
        Dim X As Double = Math.Max(0.0, Math.Min(1.0, P))
        Return 1 - Math.Pow(1 - X, 2.4)
    End Function

    ''' <summary>直接落位：四行填满、样式归位、位移归零。</summary>
    Private Sub RenderLyric(Index As Integer)
        Try
            If LyricStages Is Nothing OrElse LyricStages.Length = 0 Then Return
            Dim Labs As TextBlock() = LyricLabs()
            Dim Bars As Shapes.Rectangle() = LyricBars()
            If Labs Is Nothing OrElse Bars Is Nothing OrElse PanLyricInner Is Nothing Then Return
            Index = Math.Max(0, Math.Min(Index, LyricStages.Length - 1))
            LyricIndex = Index
            LyricPhase = "idle"
            PanLyricInner.Margin = New Thickness(0)
            PanLyricInner.Opacity = 1
            For k As Integer = 0 To 3
                Dim StageIdx As Integer = Index - 1 + k
                Dim Text As String = If(StageIdx >= 0 AndAlso StageIdx < LyricStages.Length, LyricStages(StageIdx), "")
                Labs(k).Text = Text
                Labs(k).FontWeight = FontWeights.SemiBold
                Select Case k
                    Case 0
                        Labs(k).FontSize = 13
                        Labs(k).Opacity = 0.42
                    Case 1
                        Labs(k).FontSize = 16.5
                        Labs(k).Opacity = 1
                    Case 2
                        Labs(k).FontSize = 13
                        Labs(k).Opacity = 0.42
                    Case Else
                        Labs(k).FontSize = 13
                        Labs(k).Opacity = 0.16
                End Select
                '上一行已完成：带满划线；其余收起
                SetStrike(Bars(k), Labs(k), k = 0 AndAlso Text <> "")
            Next
            If BarLyric1 IsNot Nothing Then
                BarLyric1.Width = 0
                BarLyric1.Opacity = 0
            End If
            BarFullAt165 = 0
            SetAccentColor(False)
        Catch ex As Exception
            Logger.Warn(ex, "渲染联机阶段失败")
        End Try
    End Sub

    Private Sub SetStrike(Bar As Shapes.Rectangle, Line As TextBlock, Visible As Boolean)
        Try
            If Bar Is Nothing OrElse Line Is Nothing Then Return
            If Not Visible Then
                Bar.Width = 0
                Bar.Opacity = 0
                Return
            End If
            Bar.Fill = FadedBrush()
            Bar.Width = MeasureText(Line) + 2
            Bar.Opacity = 0.8
        Catch ex As Exception
        End Try
    End Sub

    Private Function MeasureText(Line As TextBlock) As Double
        Try
            If Line Is Nothing Then Return 120
            Line.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Dim Width As Double = Line.DesiredSize.Width
            If Width <= 1 Then Width = 120
            Return Width
        Catch ex As Exception
            Return 120
        End Try
    End Function

    ''' <summary>按指定字号量宽度（不改变控件当前状态）。</summary>
    Private Function MeasureTextAt(Line As TextBlock, Size As Double) As Double
        Try
            If Line Is Nothing Then Return 120
            Dim Old As Double = Line.FontSize
            Line.FontSize = Size
            Line.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Dim Width As Double = Line.DesiredSize.Width
            Line.FontSize = Old
            If Width <= 1 Then Width = 120
            Return Width
        Catch ex As Exception
            Return 120
        End Try
    End Function

    Private Function AccentBrush(IsFailed As Boolean) As Brush
        Dim Result As Brush = Nothing
        Try
            Result = TryCast(Application.Current.FindResource(If(IsFailed, "ColorBrushRedDark", "ColorBrush3")), Brush)
        Catch ex As Exception
        End Try
        If Result Is Nothing Then Result = Brushes.Green
        Return Result
    End Function

    Private Function FadedBrush() As Brush
        Dim Result As Brush = TryCast(Application.Current.FindResource("ColorBrushGray3"), Brush)
        If Result Is Nothing Then Result = Brushes.Gray
        Return Result
    End Function

    ''' <summary>当前行的强调色 / 失败红。</summary>
    Private Sub SetAccentColor(IsFailed As Boolean)
        Try
            If LabLyric1 IsNot Nothing Then LabLyric1.Foreground = New SolidColorBrush(ColorOf(AccentBrush(IsFailed), Colors.Green))
            If BarLyric1 IsNot Nothing Then BarLyric1.Fill = AccentBrush(IsFailed)
            If LabLyric0 IsNot Nothing Then LabLyric0.Foreground = New SolidColorBrush(ColorOf(FadedBrush(), Colors.Gray))
            If LabLyric2 IsNot Nothing Then LabLyric2.Foreground = FadedBrush()
            If LabLyric3 IsNot Nothing Then LabLyric3.Foreground = FadedBrush()
        Catch ex As Exception
        End Try
    End Sub
    ''' <summary>
    ''' 合成位移 + 缩放状态：层本身用 TransformGroup（先缩放再平移），分块只用平移。
    ''' </summary>
    Private Class LayerMotion
        Public Scale As ScaleTransform
        Public Move As TranslateTransform
    End Class

    Private Function EnsureLayerMotion(Element As FrameworkElement) As LayerMotion
        Dim Group As TransformGroup = TryCast(Element.RenderTransform, TransformGroup)
        Dim S As ScaleTransform = Nothing
        Dim T As TranslateTransform = Nothing
        If Group IsNot Nothing Then
            For Each Tr As Transform In Group.Children
                If TypeOf Tr Is ScaleTransform AndAlso S Is Nothing Then S = CType(Tr, ScaleTransform)
                If TypeOf Tr Is TranslateTransform AndAlso T Is Nothing Then T = CType(Tr, TranslateTransform)
            Next
        End If
        If S Is Nothing OrElse T Is Nothing Then
            S = New ScaleTransform(1, 1)
            T = New TranslateTransform(0, 0)
            Group = New TransformGroup()
            Group.Children.Add(S)
            Group.Children.Add(T)
            Element.RenderTransform = Group
        End If
        Element.RenderTransformOrigin = New Point(0.5, 0.5)
        Return New LayerMotion With {.Scale = S, .Move = T}
    End Function

    Private Function GetBlockMove(Block As FrameworkElement) As TranslateTransform
        Dim T As TranslateTransform = TryCast(Block.RenderTransform, TranslateTransform)
        If T Is Nothing Then
            T = New TranslateTransform(0, 0)
            Block.RenderTransform = T
        End If
        Return T
    End Function

    Private Function EnsureBlockMove(Block As FrameworkElement) As TranslateTransform
        Dim T As TranslateTransform = GetBlockMove(Block)
        T.X = 0
        T.Y = 0
        Return T
    End Function

    ''' <summary>层在 PanStage 里的叠放顺序（0 选择 / 1 连接中 / 2 已连接 / 3 文件传输），也决定谁盖着谁。</summary>
    Private Function LayerOrder(Layer As FrameworkElement) As Integer
        Try
            If Layer Is Nothing OrElse PanStage Is Nothing Then Return 0
            Return PanStage.Children.IndexOf(Layer)
        Catch ex As Exception
            Return 0
        End Try
    End Function

    ''' <summary>
    ''' 参与错峰入场的块：选择页是两块操作，传输页是两块操作，
    ''' 连接中 / 已连接按根面板里可见的直接子元素逐块跟进。
    ''' </summary>
    Private Function CollectAnimBlocks(Layer As FrameworkElement) As List(Of FrameworkElement)
        Dim Result As New List(Of FrameworkElement)
        If Layer Is Nothing Then Return Result
        If Layer Is PanSelect Then
            If PanSelectCreate IsNot Nothing Then Result.Add(PanSelectCreate)
            If PanSelectJoin IsNot Nothing Then Result.Add(PanSelectJoin)
            Return Result
        End If
        If Layer Is PanTransfer Then
            If PanSendBlock IsNot Nothing Then Result.Add(PanSendBlock)
            If PanRecvBlock IsNot Nothing Then Result.Add(PanRecvBlock)
            Return Result
        End If
        Dim Root As Panel = TryCast(Layer, Panel)
        If Root IsNot Nothing Then
            For Each Child As UIElement In Root.Children
                Dim FE As FrameworkElement = TryCast(Child, FrameworkElement)
                If FE IsNot Nothing AndAlso FE.Visibility = Visibility.Visible AndAlso TypeOf FE IsNot Canvas Then Result.Add(FE)
            Next
        End If
        If Result.Count = 0 Then Result.Add(Layer)
        Return Result
    End Function

    Private Sub ResetLayerVisual(Layer As FrameworkElement)
        If Layer Is Nothing Then Return
        Layer.Opacity = 1
        Dim M As LayerMotion = EnsureLayerMotion(Layer)
        M.Scale.ScaleX = 1
        M.Scale.ScaleY = 1
        M.Move.X = 0
        M.Move.Y = 0
        For Each B As FrameworkElement In CollectAnimBlocks(Layer)
            B.Opacity = 1
            EnsureBlockMove(B)
        Next
    End Sub

    Private Sub HideLayerClean(Layer As FrameworkElement)
        If Layer Is Nothing Then Return
        Try
            AniStop("Link Layer " & Layer.Name)
            Layer.Visibility = Visibility.Collapsed
            ResetLayerVisual(Layer)
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 同一张卡片内换核心内容：
    ''' · 联机 ⇄ 文件传输：整幅横向推页，旧层和新层都是不透明白底、并排贴合一起平移一整幅宽度，不再靠半透明交叉淡化；
    ''' · 联机内部状态切换：向前（选择→连接中→已连接）由新层从下方整幅推上来盖住旧层；
    '''   向后则由旧层向下滑走露出已就位的新层。全程只动位置与高度，不做半透明文字叠影；
    ''' · 内部块顺着推进方向错开 8–10px 错峰追到位，卡片高度同节奏变形，末尾扫过一道更轻更短的柔光。
    ''' <para/>Direction：+1 联机 → 文件传输，-1 文件传输 → 联机，0 表示同一页内的状态切换。
    ''' </summary>
    Public Sub ShowLayer(Target As FrameworkElement, Optional Fast As Boolean = False, Optional ScaleFrom As Double = -1, Optional Direction As Integer = 0)
        Try
            If Target Is Nothing Then Return
            If AniControlEnabled <> 0 OrElse Not IsLoaded Then
                PlaceLayer(Target)
                Return
            End If

            For Each Layer As FrameworkElement In New FrameworkElement() {PanSelect, PanRoom, PanDone, PanTransfer}
                If Layer IsNot Nothing Then AniStop("Link Layer " & Layer.Name)
            Next
            AniStop("Link Swap")

            Dim OldLayer As FrameworkElement = If(_ActiveLayer, VisibleLayer())
            If OldLayer Is Nothing OrElse OldLayer Is Target Then
                PlaceLayer(Target)
                Return
            End If

            '上一次切换还没收尾时目标层可能还露在视野里，这时要顺着它当前的位置继续动，不能瞬间跳回起点
            Dim TargetWasVisible As Boolean = Target.Visibility = Visibility.Visible AndAlso Target.Opacity > 0.01

            For Each Layer As FrameworkElement In New FrameworkElement() {PanSelect, PanRoom, PanDone, PanTransfer}
                If Layer Is Nothing OrElse Layer Is OldLayer OrElse Layer Is Target Then Continue For
                HideLayerClean(Layer)
            Next

            OldLayer.Visibility = Visibility.Visible
            OldLayer.Opacity = 1

            Dim OldHeight As Double = If(Not Double.IsNaN(PanStage.Height) AndAlso PanStage.Height > 0, PanStage.Height, 0)
            If OldHeight <= 0 Then OldHeight = OldLayer.ActualHeight

            Dim W As Double = If(PanStage.ActualWidth > 1, PanStage.ActualWidth, Math.Max(CardMain.ActualWidth - 56, 548))
            Target.Visibility = Visibility.Visible
            If Not TargetWasVisible Then ResetLayerVisual(Target)
            Target.Opacity = 1
            Target.Measure(New Size(W, Double.PositiveInfinity))
            Dim TargetHeight As Double = Target.DesiredSize.Height
            If TargetHeight < 1 Then TargetHeight = Math.Max(Target.ActualHeight, 1)
            If OldHeight < 1 Then OldHeight = TargetHeight
            PanStage.Height = OldHeight
            _ActiveLayer = Target

            Dim IsMode As Boolean = Direction <> 0
            Dim D As Double = If(IsMode, Math.Sign(Direction), 1)
            Dim Forward As Boolean = If(IsMode, True, LayerOrder(Target) >= LayerOrder(OldLayer))
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Strong)
            Dim MoveMs As Integer = If(Fast, 280, If(IsMode, 340, 370))
            Dim MorphMs As Integer = If(Fast, 240, If(IsMode, 320, 350))
            Dim BlockBase As Integer = If(Fast, 14, 24)
            Dim BlockStep As Integer = If(Fast, 24, 34)
            Dim BlockMs As Integer = If(Fast, 220, 280)
            Dim CleanupMs As Integer = If(Fast, 370, 480)
            Dim Ani As New List(Of AniData)

            If Math.Abs(TargetHeight - OldHeight) > 0.5 Then
                Ani.Add(AaDouble(PanStage, FrameworkElement.HeightProperty, TargetHeight - OldHeight, MorphMs, 0, Ease))
            End If

            Dim OM As LayerMotion = EnsureLayerMotion(OldLayer)
            Dim TM As LayerMotion = EnsureLayerMotion(Target)

            If IsMode Then
                '===== 整幅横向推页：两层白底并排、中间留出 40px 间隔，以同一缓动和时间一起平移 =====
                Dim PageGap As Double = 40.0
                Dim Travel As Double = W + PageGap
                Dim OutX As Double = -D * Travel
                OM.Scale.ScaleX = 1
                OM.Scale.ScaleY = 1
                If Math.Abs(OM.Move.Y) > 0.01 Then
                    Ani.Add(AaDouble(OM.Move, TranslateTransform.YProperty, -OM.Move.Y, MoveMs, 0, Ease))
                End If
                Ani.Add(AaDouble(OM.Move, TranslateTransform.XProperty, OutX - OM.Move.X, MoveMs, 0, Ease))

                TM.Scale.ScaleX = 1
                TM.Scale.ScaleY = 1
                TM.Move.Y = 0
                If Not TargetWasVisible Then TM.Move.X = D * Travel
                If Math.Abs(TM.Move.X) > 0.01 Then
                    Ani.Add(AaDouble(TM.Move, TranslateTransform.XProperty, -TM.Move.X, MoveMs, 0, Ease))
                End If

                Dim Blocks As List(Of FrameworkElement) = CollectAnimBlocks(Target)
                For i As Integer = 0 To Blocks.Count - 1
                    Dim B As FrameworkElement = Blocks(i)
                    Dim BT As TranslateTransform = GetBlockMove(B)
                    If Not TargetWasVisible Then
                        BT.X = 10 * D
                        BT.Y = 0
                    End If
                    Dim Delay As Integer = If(TargetWasVisible, 0, BlockBase + i * BlockStep)
                    If Math.Abs(BT.X) > 0.01 Then Ani.Add(AaDouble(BT, TranslateTransform.XProperty, -BT.X, BlockMs, Delay, Ease))
                    If Math.Abs(BT.Y) > 0.01 Then Ani.Add(AaDouble(BT, TranslateTransform.YProperty, -BT.Y, BlockMs, Delay, Ease))
                Next
            ElseIf Forward Then
                '===== 向前：旧层不动被盖住，新层从视口下方整幅推上来 =====
                OM.Scale.ScaleX = 1
                OM.Scale.ScaleY = 1
                If Math.Abs(OM.Move.X) > 0.01 Then Ani.Add(AaDouble(OM.Move, TranslateTransform.XProperty, -OM.Move.X, MoveMs, 0, Ease))
                If Math.Abs(OM.Move.Y) > 0.01 Then Ani.Add(AaDouble(OM.Move, TranslateTransform.YProperty, -OM.Move.Y, MoveMs, 0, Ease))

                TM.Scale.ScaleX = 1
                TM.Scale.ScaleY = 1
                TM.Move.X = 0
                If Not TargetWasVisible Then TM.Move.Y = OldHeight
                If Math.Abs(TM.Move.Y) > 0.01 Then
                    Ani.Add(AaDouble(TM.Move, TranslateTransform.YProperty, -TM.Move.Y, MoveMs, 0, Ease))
                End If

                Dim Blocks As List(Of FrameworkElement) = CollectAnimBlocks(Target)
                For i As Integer = 0 To Blocks.Count - 1
                    Dim B As FrameworkElement = Blocks(i)
                    Dim BT As TranslateTransform = GetBlockMove(B)
                    If Not TargetWasVisible Then
                        BT.Y = 9
                        BT.X = 0
                    End If
                    Dim Delay As Integer = If(TargetWasVisible, 0, BlockBase + i * BlockStep)
                    If Math.Abs(BT.X) > 0.01 Then Ani.Add(AaDouble(BT, TranslateTransform.XProperty, -BT.X, BlockMs, Delay, Ease))
                    If Math.Abs(BT.Y) > 0.01 Then Ani.Add(AaDouble(BT, TranslateTransform.YProperty, -BT.Y, BlockMs, Delay, Ease))
                Next
            Else
                '===== 向后：旧层向下整幅滑走，把后面的新层完整露出来 =====
                Dim ExitY As Double = Math.Max(OldHeight, TargetHeight)
                OM.Scale.ScaleX = 1
                OM.Scale.ScaleY = 1
                If Math.Abs(OM.Move.X) > 0.01 Then Ani.Add(AaDouble(OM.Move, TranslateTransform.XProperty, -OM.Move.X, MoveMs, 0, Ease))
                Ani.Add(AaDouble(OM.Move, TranslateTransform.YProperty, ExitY - OM.Move.Y, MoveMs, 0, Ease))

                TM.Scale.ScaleX = 1
                TM.Scale.ScaleY = 1
                TM.Move.X = 0
                If Math.Abs(TM.Move.Y) > 0.01 Then
                    Ani.Add(AaDouble(TM.Move, TranslateTransform.YProperty, -TM.Move.Y, CInt(MoveMs * 0.85), 0, Ease))
                End If

                Dim Blocks As List(Of FrameworkElement) = CollectAnimBlocks(Target)
                For i As Integer = 0 To Blocks.Count - 1
                    Dim B As FrameworkElement = Blocks(i)
                    Dim BT As TranslateTransform = GetBlockMove(B)
                    If Not TargetWasVisible Then
                        BT.Y = -8
                        BT.X = 0
                    End If
                    Dim Delay As Integer = If(TargetWasVisible, 0, BlockBase + i * BlockStep)
                    If Math.Abs(BT.X) > 0.01 Then Ani.Add(AaDouble(BT, TranslateTransform.XProperty, -BT.X, BlockMs, Delay, Ease))
                    If Math.Abs(BT.Y) > 0.01 Then Ani.Add(AaDouble(BT, TranslateTransform.YProperty, -BT.Y, BlockMs, Delay, Ease))
                Next
            End If

            '收尾：高度交还自动测量，清掉旧层与残留位移
            Dim CaptureTarget As FrameworkElement = Target
            Ani.Add(AaCode(
                Sub()
                    Try
                        PanStage.Height = Double.NaN
                        If _ActiveLayer Is CaptureTarget Then
                            ResetLayerVisual(CaptureTarget)
                            CaptureTarget.Visibility = Visibility.Visible
                        End If
                        For Each L As FrameworkElement In New FrameworkElement() {PanSelect, PanRoom, PanDone, PanTransfer}
                            If L IsNot CaptureTarget Then HideLayerClean(L)
                        Next
                    Catch ex As Exception
                    End Try
                End Sub, CleanupMs))

            AniStart(Ani, "Link Swap")
        Catch ex As Exception
            Logger.Warn(ex, "切换联机界面层失败")
            Try
                PlaceLayer(Target)
            Catch ex2 As Exception
            End Try
        End Try
    End Sub

    Private Sub PlayMorphIn(Target As FrameworkElement, Optional Delay As Integer = 0)
        Try
            If Target Is Nothing Then Return
            Target.RenderTransformOrigin = New Point(0.5, 0.5)
            Target.Opacity = 0
            Dim Scale As New ScaleTransform(0.985, 0.985)
            Target.RenderTransform = Scale
            AniStart({
                AaOpacity(Target, 1, 220, Delay, New AniEaseOutFluent),
                AaScaleTransform(Target, 1 - 0.985, 240, Delay, New AniEaseOutFluent(AniEasePower.Middle))
            }, "Link Morph " & GetUuid())
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>进入动画：淡入 + 从下方上浮，避免界面"啪"地一下出现。</summary>
    Private Sub PlayEnterAnim(Target As FrameworkElement, Optional Delay As Integer = 0, Optional FromY As Double = 12)
        Try
            If Target Is Nothing Then Return
            Target.Opacity = 0
            Dim Move As New TranslateTransform(0, FromY)
            Target.RenderTransform = Move
            AniStart({
                AaOpacity(Target, 1, 220, Delay, New AniEaseOutFluent),
                AaTranslateY(Target, -FromY, 260, Delay, New AniEaseOutFluent(AniEasePower.Middle))
            }, "Link Enter " & GetUuid())
        Catch ex As Exception
        End Try
    End Sub

    Private Sub UpdateProgressBar(Optional Value As Double = -1)
        If Value = -1 Then Value = LinkLoader.Progress
        UpdateStepBar(Value)
        Dim DisplayingProgress As Double = ColumnProgressA.Width.Value
        If Math.Round(Value - DisplayingProgress, 3) = 0 Then Return
        If DisplayingProgress <= Value Then
            Dim NewProgress As Double = If(Value = 1, 1, DisplayingProgress +
                (Value - DisplayingProgress) ^ 2 * 0.5)
            AniStart({
                AaGridLengthWidth(ColumnProgressA, NewProgress - ColumnProgressA.Width.Value, 200),
                AaGridLengthWidth(ColumnProgressB, (1 - NewProgress) - ColumnProgressB.Width.Value, 200)
            }, "Link Progress")
        Else
            ColumnProgressA.Width = New GridLength(Value, GridUnitType.Star)
            ColumnProgressB.Width = New GridLength(1 - Value, GridUnitType.Star)
            AniStop("Link Progress")
        End If
        '显示百分比，让进度更直观
        Try
            If LabLoadPercent IsNot Nothing Then LabLoadPercent.Text = $"{Math.Round(Value * 100)}%"
        Catch ex As Exception
            Logger.Warn(ex, "更新联机进度百分比失败")
        End Try
    End Sub
    Private Sub PanRoom_SizeChanged() Handles PanRoom.SizeChanged
        '高度必须与进度条实际高度一致，否则圆角矩形的下半个圆角落在条外，左上角会缺一块
        RectProgressClip.Rect = New Rect(0, 0, PanRoom.ActualWidth, 8)
    End Sub

#End Region

#Region "完成页面 (Finished)"

    '由 Loading 状态切换到 Finished
    Private Sub SwitchToFinished(OldState As LinkStates)
        '先把完成态的内容、显隐全部就位，再开始卡片内过渡：
        '这样高度和错峰分块都是按最终内容来的，不会先量到矮的一版再突然长高
        Dim CostText As String = ""
        If LinkStartTick > 0 Then CostText = $"{vbCrLf}连接耗时：{(GetTimeMs() - LinkStartTick) / 1000.0:0.0} 秒"
        If IsServerSide Then
            LabFinishTitle.Text = "房间已创建"
            PanFinishCode.Visibility = Visibility.Visible
            PanFinishHall.Visibility = Visibility.Collapsed
            LabFinishCode.Text = If(String.IsNullOrWhiteSpace(RoomCode), "—", RoomCode)
            BtnFinishExit.Text = "关闭房间"
            SetFinishTip(Nothing)
            Copy() '立即复制邀请码
            '房主自己看不到"别人能不能加进来"：连不上中转节点时房间建得出来但谁进不来，
            '必须当面提示房主，否则会一直以为是加入方的问题。
            RunInNewThread(
                Sub()
                    Thread.Sleep(9000)
                    Dim Net As String = ModTerracotta.DescribeNetwork()
                    If Not Net.Contains("一个中转节点都没连上") Then Return
                    RunInUi(
                        Sub()
                            Try
                                If LinkState <> LinkStates.Finished Then Return
                                SetFinishTip("这台电脑连不上中转节点，别人加不进来：换个节点或重启网络后再建房", Warn:=True)
                            Catch ex As Exception
                            End Try
                        End Sub)
                End Sub, "Link Host NetCheck")
        Else
            LabFinishTitle.Text = "已连接房主"
            PanFinishCode.Visibility = Visibility.Collapsed
            PanFinishHall.Visibility = Visibility.Visible
            LabFinishIp.Text = If(CurrentState Is Nothing OrElse String.IsNullOrWhiteSpace(CurrentState.Url), "—", CurrentState.Url)
            BtnFinishExit.Text = "离开房间"
            SetFinishTip("进游戏 → 多人游戏 → 最下方双击「陶瓦联机大厅」")
        End If
        StopLyricTimer()
        '立即刷新（不使用网络请求，避免阻塞 UI 线程）
        If CurrentState IsNot Nothing Then RefreshFinishedUi(CurrentState)
        '停在文件传输页时只更新数据，等用户切回联机标签再显示完成层
        If Not _TransferMode Then ShowLayer(PanDone)
    End Sub

    '===============================
    '  页面 UI
    '===============================

    '退出
    Private Sub BtnFinishExit_Click() Handles BtnFinishExit.Click
        TryExit(False, False)
    End Sub
    ''' <summary>
    ''' 退出联机。
    ''' 返回是否弹出了警告窗口并且玩家选择了取消。
    ''' </summary>
    Public Function TryExit(Silent As Boolean, Closing As Boolean) As Boolean
        If LinkState = LinkStates.Waiting OrElse LinkState = LinkStates.Failed Then Return False
        If Not Silent Then
            If IsServerSide AndAlso CurrentState IsNot Nothing AndAlso CurrentState.PeopleCount > 1 Then
                If MyMsgBox("你确定要关闭联机房间吗？" & vbCrLf & "所有玩家都需要重新输入邀请码才可加入游戏！", "退出联机", "确定", "取消", IsWarn:=True) = 2 Then Return True
            ElseIf Closing Then
                If MyMsgBox(If(IsServerSide, "你确定要关闭联机房间吗？", "你确定要离开联机房间吗？"), "退出联机", "确定", "取消") = 2 Then Return True
            End If
        End If
        If Closing Then IsClosingApp = True '启动器退出时才真正结束联机模块
        ChangeState(LinkStates.Waiting)
        Return False
    End Function

    '复制邀请码
    Private Sub Copy() Handles BtnFinishCopy.Click
        '复制房间码，并带上房主自己用的节点：两边节点不一致时联机模块永远找不到对方
        Dim RawNode As String = Settings.Get(Of String)("LinkCustomPeer")
        Dim CopyText As String = RoomCode
        If Not String.IsNullOrWhiteSpace(RawNode) Then CopyText &= vbCrLf & "节点：" & RawNode.Trim
        ClipboardSet(CopyText, False)
        Settings.Set("LinkLastAutoJoinInviteCode", RoomCode)
        Hint("已复制邀请码！", HintType.Green)
    End Sub

    '复制 IP
    Private Sub BtnFinishIp_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles BtnFinishIp.MouseLeftButtonUp
        ClipboardSet(LabFinishIp.Text, False)
        Hint("已复制服务器地址！", HintType.Green)
    End Sub

#End Region

    '===============================
    '  后端
    '===============================

    ''' <summary>
    ''' 当前是服务端还是客户端。
    ''' </summary>
    Private IsServerSide As Boolean
    ''' <summary>这次加入要用的节点（从房主发来的消息里读出来的），Nothing 表示按设置走。</summary>
    Private JoinNodesOverride As String() = Nothing
    Private JoinNodesFromInvite As Boolean = False
    ''' <summary>
    ''' 当前使用的房间邀请码（房主在房间就绪后才有值）。
    ''' </summary>
    Private Shared RoomCode As String = Nothing
    ''' <summary>
    ''' 本次建房的起始时间戳，用于统计连接耗时。
    ''' </summary>
    Private Shared LinkStartTick As Long = 0

    ''' <summary>
    ''' 成员列表摘要：标注房主与你。
    ''' </summary>
    Private Function GetMemberSummary(State As ModTerracotta.TerracottaState) As String
        Try
            Dim Parts As New List(Of String)
            For Each P In State.Profiles
                Dim Role As String = ""
                Select Case P.Kind
                    Case "HOST"
                        Role = "（房主）"
                    Case "LOCAL"
                        Role = "（你）"
                    Case "GUEST"
                        Role = ""
                End Select
                Parts.Add($"{P.Name}{Role}")
            Next
            If Parts.Count = 0 Then Return State.PlayerNames
            Return String.Join("、", Parts)
        Catch ex As Exception
            Logger.Warn(ex, "生成成员列表失败")
            Return State.PlayerNames
        End Try
    End Function

#Region "加载"

    ''' <summary>本次下载的联机模块版本，解压完成后写进版本记录。</summary>
    Private Shared PendingModuleVersion As String = Nothing

    Private WithEvents LinkLoader As New LoaderCombo(Of Integer)("联机", {
        New LoaderTask(Of Integer, List(Of NetFile))("准备下载联机模块", AddressOf InitPrepareDownload) With {.ProgressWeight = 5},
        New LoaderDownload("下载联机模块", New List(Of NetFile)) With {.ProgressWeight = 45},
        New LoaderTask(Of Integer, Integer)("启动联机模块", AddressOf InitLaunch) With {.ProgressWeight = 50}
    })

    '1. 检查联机模块，必要时准备下载
    Private Sub InitPrepareDownload(Task As LoaderTask(Of Integer, List(Of NetFile)))
        '获取 CPU 架构
        UpdateLoadingPage("正在获取 CPU 架构……", "获取 CPU 架构")
        Dim Arch As String
        Select Case RuntimeInformation.OSArchitecture
            Case System.Runtime.InteropServices.Architecture.X64
                Arch = "x86_64"
            Case System.Runtime.InteropServices.Architecture.Arm64
                Arch = "arm64"
            Case Else
                Arch = "x86_64"
        End Select
        Logger.Info($"CPU 架构：{Arch}")
        Telemetry("联机开始")
        '检查联机模块
        UpdateLoadingPage("正在检查联机模块……", "检查联机模块")
        Dim RequiredFiles As New List(Of NetFile)
        '两侧启动器版本不同，自带的陶瓦版本也会不同；版本不一致时访客会一直卡在"正在建立连接"。
        '这里把本地版本和官方最新版比一次，不一致就顺带更新。
        Dim LatestModuleVersion As String = ""
        Dim GotLatest As Boolean = ModTerracotta.TryGetLatestVersion(LatestModuleVersion)
        If Not GotLatest Then Logger.Warn("获取联机模块最新版本失败，直接使用现有模块")
        Dim LocalModuleVersion As String = ModTerracotta.GetEffectiveVersion()
        '只有确实查到最新版、且确实比本地新时才更新：断网或本地更新（例如内测版）时不动它
        Dim ModuleOutdated As Boolean = GotLatest AndAlso ModTerracotta.IsNewerVersion(LocalModuleVersion, LatestModuleVersion)
        If ModuleOutdated Then
            Logger.Info($"联机模块需要更新：本地 {LocalModuleVersion} → 最新 {LatestModuleVersion}")
            UpdateLoadingPage($"正在更新联机模块（{LocalModuleVersion} → {LatestModuleVersion}）……", "更新联机模块")
            DirectoryUtils.Create(ModTerracotta.DataPath)
            RequiredFiles.Add(New NetFile(
                ModTerracotta.GetDownloadUrls(Arch, LatestModuleVersion),
                ModTerracotta.DataPath & "terracotta.tar.gz",
                New FileChecker With {.MinSize = 1024 * 1024}))
            PendingModuleVersion = LatestModuleVersion
        ElseIf ModTerracotta.IsCorePresent() Then
            Logger.Info($"已找到联机模块（版本 {LocalModuleVersion}）：{ModTerracotta.CorePath}")
        Else
            Logger.Warn("未找到联机模块，将尝试下载")
            UpdateLoadingPage("正在获取联机模块下载地址……", "获取下载地址")
            DirectoryUtils.Create(ModTerracotta.DataPath)
            RequiredFiles.Add(New NetFile(
                ModTerracotta.GetDownloadUrls(Arch, If(GotLatest, LatestModuleVersion, Nothing)),
                ModTerracotta.DataPath & "terracotta.tar.gz",
                New FileChecker With {.MinSize = 1024 * 1024}))
            '首次下载也要记下版本，否则下次还会以为"本地版本是内置版本"而重复下载
            If GotLatest Then PendingModuleVersion = LatestModuleVersion
        End If
        '开始下载
        UpdateLoadingPage("正在下载联机模块……", "下载联机模块")
        Task.Output = RequiredFiles
    End Sub

    '2. 解压并启动联机模块，然后创建或加入房间
    Private Sub InitLaunch(Task As LoaderTask(Of Integer, Integer))
        '解压文件
        Dim Package As String = ModTerracotta.DataPath & "terracotta.tar.gz"
        If FileUtils.Exists(Package) Then
            UpdateLoadingPage("正在解压联机模块……", "解压联机模块")
            ModTerracotta.ExtractPackage(Package)
            If Not String.IsNullOrWhiteSpace(PendingModuleVersion) Then
                ModTerracotta.MarkCoreVersion(PendingModuleVersion)
                Logger.Info($"联机模块已更新到 {PendingModuleVersion}")
                PendingModuleVersion = Nothing
            End If
        End If
        Task.Progress = 0.05
        '启动进程
        UpdateLoadingPage("正在启动联机模块……", "启动联机模块")
        ModTerracotta.StartCore()
        Task.Progress = 0.15
        '获取玩家名与自定义公共节点
        Dim PlayerName As String = GetPlayerName()
        Dim PublicNodes As String() = GetPublicNodes()
        '创建或加入房间
        If IsServerSide Then
            UpdateLoadingPage("正在创建房间……", "创建房间")
            ModTerracotta.CreateRoom(PlayerName, PublicNodes)
        Else
            UpdateLoadingPage("正在加入房间……", "加入房间")
            Try
                ModTerracotta.JoinRoom(RoomCode, PlayerName, PublicNodes)
            Catch ex As Exception
                '接口返回 400 代表邀请码无效，或联机模块当前不在待机状态
                Throw New Exception($"$邀请码无效，或者房间已经过期。{vbCrLf}请让房主重新创建房间后再试。{vbCrLf}{vbCrLf}{ex.Message}", ex)
            End Try
        End If
        Task.Progress = 0.25
        '等待房间就绪
        Dim FinalState As ModTerracotta.TerracottaState = Nothing
        Dim StateFailCount As Integer = 0
        Dim StallTime As Double = 0
        Dim LastProgress As Double = -1
        Dim ScanTime As Double = 0 'host-scanning 的独立计时器
        Dim GuestTime As Double = 0 'guest-starting 的独立计时器（等待房主开放局域网）
        Dim GuestRetry As Integer = 0 '模块 15 秒就放弃，这里自己再试两次，免得为了几秒时差让玩家重走流程
        Dim HostNetWait As Double = 0 '房主拿到房间码后，等联机组件真正挂上中转节点的秒数
        Dim HostNetTry As Integer = 0 '房主接入中转失败后重建房间的次数
        Do
            Thread.Sleep(300)
            If Task.IsCanceled Then Throw New OperationCanceledException
            '查询状态
            Dim Current As ModTerracotta.TerracottaState
            Try
                Current = ModTerracotta.GetRoomState(3000)
                StateFailCount = 0
            Catch ex As Exception
                StateFailCount += 1
                Logger.Warn(ex, "获取联机状态失败")
                If StateFailCount >= 5 Then
                    Panic("联机模块已停止运行", $"无法连接到联机模块。{vbCrLf}它可能被安全软件拦截，或者已经崩溃。{vbCrLf}{vbCrLf}{GetRecentLog()}")
                    Throw New OperationCanceledException
                End If
                Continue Do
            End Try
            '房间码一出现就记住：房主不必等自己开放局域网才能先把码发给朋友
            If Not String.IsNullOrWhiteSpace(Current.Room) Then RoomCode = Current.Room
            '处理状态
            Select Case Current.State
                Case "host-ok", "guest-ok"
                    '房主拿到房间码不代表别人能进来：联机组件没挂上中转服务器时，房间建得出来但谁都找不到。
                    '所以先等它真的接上，接不上就重建房间，重建之后才有新的房间码。
                    If IsServerSide Then
                        If HostNetWait < 12 Then
                            HostNetWait += 0.3
                            UpdateLoadingPage("正在接入中转节点……", "接入中转节点")
                            Continue Do
                        End If
                        If HostNetTry < 3 AndAlso ModTerracotta.DescribeNetwork().Contains("一个中转节点都没连上") Then
                            HostNetTry += 1
                            Logger.Info($"房主没能接入中转节点，第 {HostNetTry} 次重建房间")
                            Try
                                ModTerracotta.ApiGet("/state/ide", 4000)
                            Catch ex As Exception
                            End Try
                            Thread.Sleep(1200)
                            Try
                                ModTerracotta.CreateRoom(PlayerName, PublicNodes)
                            Catch ex As Exception
                                Logger.Warn(ex, "重建房间失败")
                            End Try
                            HostNetWait = 0
                            Continue Do
                        End If
                    End If
                    '先把最后一格演完再切界面，否则邀请码会抢在动画前面弹出来
                    UpdateLoadingPage(If(IsServerSide, "房间已创建", "已进入房间"),
                                      If(IsServerSide, "房间创建完成", "进入房间完成"))
                    WaitLyricIdle(3200)
                    FinalState = Current
                    Exit Do
                Case "host-scanning"
                    '房主侧：陶瓦在等游戏里的局域网房间。这里只讲"你该做什么"和"邀请码有没有生成"。
                    ScanTime += 0.3
                    SetLoadDescStyle(True)
                    '房主侧只留一句醒目提示，不再叠一行状态 + 一条提示条
                    Dim ScanTitle As String = If(String.IsNullOrWhiteSpace(RoomCode),
                                                 "请打开游戏局域网功能",
                                                 "邀请码 " & RoomCode & "（请打开游戏局域网功能）")
                    UpdateLoadingPage(ScanTitle, If(ScanTime < 20, "等待开放局域网", If(ScanTime < 60, "等待开放局域网2", "等待开放局域网3")))
                    Task.Progress = Math.Min(0.3 + ScanTime / 600 * 0.25, 0.55)
                    If ScanTime > 600 Then
                        Panic("没有检测到局域网房间", $"请确认你已经在游戏中进入存档，并按 ESC 选择了「对局域网开放」，{vbCrLf}且游戏仍在运行、没有关闭存档。")
                        Throw New OperationCanceledException
                    End If
                Case "host-starting"
                    UpdateLoadingPage("正在创建房间……", "创建房间")
                    Task.Progress = Math.Max(Task.Progress, 0.6)
                Case "guest-connecting"
                    UpdateLoadingPage("正在联系房主……（这一步你无需操作）", "连接房主")
                    Task.Progress = Math.Max(Task.Progress, 0.3)
                Case "guest-starting"
                    '访客侧：房间已经找到，剩下在等房主把局域网开放出来。访客什么都不用做，只提示他去找房主。
                    GuestTime += 0.3
                    '能拿到邀请码就说明房主早已开放局域网，这一步与"房主开局域网"无关，
                    '真正在等的是与房主之间建立连接通道（直连打洞成功，或通过中转节点成功）。
                    Dim GuestTitle As String = If(GuestRetry = 0, "正在与房主建立连接", $"正在与房主建立连接（第 {GuestRetry + 1} 次）")
                    Dim GuestHint As String = Nothing
                    If GuestTime < 15 Then
                        GuestHint = "正在尝试直连，通常几秒内完成"
                    ElseIf GuestTime < 45 Then
                        GuestTitle = "直连没通，正在尝试中转节点"
                        GuestHint = "跨网络联机需要中转，这一步可能要多等一会儿"
                    Else
                        GuestTitle = "和房主的连接一直没建立"
                        GuestHint = "多为网络无法互通：让双方确认节点可用，或在设置里把节点填成 - 只走直连再试"
                    End If
                    '卡住超过 12 秒就把联机模块自己的最后一行日志亮出来，便于直接看出卡在哪
                    If GuestTime >= 12 Then
                        Dim LogTail As String = ModTerracotta.GetModuleLogTail(2)
                        If Not String.IsNullOrWhiteSpace(LogTail) Then
                            LogTail = LogTail.Replace(vbCr, " ").Replace(vbLf, " ").Trim()
                            If LogTail.Length > 90 Then LogTail = LogTail.Substring(LogTail.Length - 90)
                            GuestHint = "模块日志：" & LogTail
                        End If
                    End If
                    UpdateLoadingPage(GuestTitle, "建立连接" & (If(GuestTime < 20, "1", If(GuestTime < 60, "2", "3"))), GuestHint)
                    '0.5 → 0.85 缓慢推进（90 秒），既不假装完成，也不让进度条一动不动
                    Task.Progress = Math.Min(0.5 + GuestTime / 90 * 0.35, 0.85)
                    '进度在动，停滞判定就永远不会触发，所以这里自己掐 90 秒
                    If GuestTime > 90 Then
                        Panic("与房主的连接没能建立", $"邀请码有效说明房主已开放局域网，卡住的是你与房主之间的连接通道。{vbCrLf}常见原因：{vbCrLf}- 双方网络无法互通，且中转节点不可用{vbCrLf}- 两边联机模块版本不一致{vbCrLf}{vbCrLf}可以这样试：{vbCrLf}- 双方在 设置 → 工具 → 联机 → 额外节点 填同一个可用节点{vbCrLf}- 或两边都填 - 只走直连（同一局域网/同一路由器下最稳）{vbCrLf}- 双方都点「检查模块更新」保证版本一致{vbCrLf}{vbCrLf}联机模块日志：{vbCrLf}{ModTerracotta.GetModuleLogTail(15)}{vbCrLf}{vbCrLf}{GetRecentLog()}")
                        Throw New OperationCanceledException
                    End If
                Case "exception"
                    '模块自己 15 秒就判定"找不到房主"，而房主可能只是晚几秒才出现在中转网络上，
                    '所以加入方自动重试两次，不用玩家自己重走一遍流程。
                    If Not IsServerSide AndAlso Current.ExceptionType = 0 AndAlso GuestRetry < 5 Then
                        GuestRetry += 1
                        Logger.Info($"没找到房主，自动重试第 {GuestRetry} 次")
                        Try
                            ModTerracotta.ApiGet("/state/ide", 4000)
                        Catch ex As Exception
                        End Try
                        Thread.Sleep(800)
                        Try
                            ModTerracotta.JoinRoom(RoomCode, PlayerName, PublicNodes)
                        Catch ex As Exception
                        End Try
                        GuestTime = 0
                        Continue Do
                    End If
                    Dim ExceptionLog As String = ModTerracotta.GetModuleLogTail(15)
                    Panic(ModTerracotta.GetExceptionBrief(Current.ExceptionType),
                          ModTerracotta.GetExceptionDetail(Current.ExceptionType) &
                          vbCrLf & vbCrLf & "网络情况：" & ModTerracotta.DescribeNetwork() &
                          If(String.IsNullOrWhiteSpace(ExceptionLog), "", vbCrLf & vbCrLf & "联机模块日志：" & vbCrLf & ExceptionLog))
                    Throw New OperationCanceledException
                Case Else
                    UpdateLoadingPage("正在等待联机模块响应……", "等待联机模块响应")
            End Select
            '停滞判定
            If Task.Progress <> LastProgress Then
                LastProgress = Task.Progress
                StallTime = 0
            Else
                StallTime += 0.3
                Dim StallLimit As Double = If(Current.State = "host-scanning", 600, If(Current.State = "guest-starting", 90, 120))
                If StallTime > StallLimit Then
                    Select Case Current.State
                        Case "host-scanning"
                            Panic("没有检测到局域网房间", $"请确认你已经在游戏中按 ESC 并选择「对局域网开放」，{vbCrLf}且游戏仍在运行、没有关闭存档。")
                        Case "guest-starting"
                            Panic("与房主的连接没能建立", $"邀请码有效说明房主已开放局域网，卡住的是你与房主之间的连接通道。{vbCrLf}常见原因：{vbCrLf}- 双方网络无法互通，且中转节点不可用{vbCrLf}- 两边联机模块版本不一致{vbCrLf}{vbCrLf}可以这样试：{vbCrLf}- 双方在 设置 → 工具 → 联机 → 额外节点 填同一个可用节点{vbCrLf}- 或两边都填 - 只走直连（同一局域网/同一路由器下最稳）{vbCrLf}- 双方都点「检查模块更新」保证版本一致{vbCrLf}{vbCrLf}联机模块日志：{vbCrLf}{ModTerracotta.GetModuleLogTail(15)}{vbCrLf}{vbCrLf}{GetRecentLog()}")
                        Case "waiting"
                            Panic("联机模块没有响应", $"联机模块没有接受创建或加入房间的请求。{vbCrLf}请点击重试；若反复出现，请向开发者反馈。")
                        Case Else
                            Panic("连接房主超时", $"可能的原因：{vbCrLf}- 你或者房主的网络环境不佳{vbCrLf}- 房主已关闭房间{vbCrLf}- 邀请码输错了{vbCrLf}{vbCrLf}{GetRecentLog()}")
                    End Select
                    Throw New OperationCanceledException
                End If
            End If
        Loop
        '完成
        If FinalState Is Nothing Then Throw New OperationCanceledException
        CurrentState = FinalState
        If Not String.IsNullOrWhiteSpace(FinalState.Room) Then RoomCode = FinalState.Room
        Task.Progress = 0.99
        Logger.Info($"联机房间已就绪：{FinalState.State}，邀请码 {RoomCode}，成员 {FinalState.PlayerNames}")
        Telemetry("联机成功", "Server", If(IsServerSide, "True", "False"), "NAT", If(FinalState.Difficulty, "UNKNOWN"))
    End Sub

    ''' <summary>
    ''' 获取用于展示给其他玩家的名称。
    ''' 优先使用设置中填写的名称，其次使用当前登录的玩家名。
    ''' </summary>
    Private Function GetPlayerName() As String
        Dim Name As String = Settings.Get(Of String)("LinkPlayerName")
        If String.IsNullOrWhiteSpace(Name) Then
            Try
                Name = McLoginName()
            Catch ex As Exception
                Logger.Warn(ex, "获取玩家名失败")
            End Try
        End If
        If String.IsNullOrWhiteSpace(Name) Then Name = Environment.UserName
        If String.IsNullOrWhiteSpace(Name) Then Return Nothing
        Return Name.Trim.BeforeFirst("¨").Trim
    End Function

    ''' <summary>
    ''' 获取玩家填写在设置中的自定义公共节点。
    ''' </summary>
    Private Function GetPublicNodes() As String()
        '房主发来的消息里带了自己用的节点时，就用房主那个：两边节点不一致是连不上最常见的原因
        If JoinNodesFromInvite Then Return JoinNodesOverride
        Dim Raw As String = Settings.Get(Of String)("LinkCustomPeer")
        If String.IsNullOrWhiteSpace(Raw) Then Return ModTerracotta.GetNodes() '没填就用官方节点列表，取不到才退回内置节点
        '填 "-" 或 "直连" 表示不用节点、只走直连（同一局域网或 NAT 友好时更快）
        If Raw.Trim() = "-" OrElse Raw.Trim() = "直连" Then Return Nothing
        Dim Custom As String() = Raw.Split({","c, "，"c, ";"c, "；"c, vbCr, vbLf, " "c}, StringSplitOptions.RemoveEmptyEntries).
            Select(Function(Node) Node.Trim).Where(Function(Node) Node <> "").ToArray
        If Custom.Length = 0 Then Return ModTerracotta.GetNodes()
        Return Custom
    End Function

#End Region

#Region "进程与日志"

    ''' <summary>
    ''' 是否正在退出启动器（决定是彻底结束联机模块，还是只回到待机以便复用）。
    ''' </summary>
    Private Shared IsClosingApp As Boolean = False

    ''' <summary>
    ''' 退出联机并结束本次使用的陶瓦进程。
    ''' 普通取消放到后台执行，避免动画和页面切换被进程退出等待卡住；
    ''' 启动器关闭时由 EndProgramForce 在进程真正退出前同步等待清理完成。
    ''' </summary>
    Public Shared Sub ProcessStop(Optional Closing As Boolean = False)
        If Closing Then
            ModTerracotta.StopCore()
        Else
            ModTerracotta.StopCoreAsync()
        End If
    End Sub

    ''' <summary>
    ''' 出现意外错误，给出错误信息并结束联机。
    ''' </summary>
    Private Sub Panic(Brief As String, Detail As String)
        '常见原因分析
        If Detail.Contains("public") OrElse Detail.Contains("node") OrElse Detail.Contains("relay") Then
            Detail = $"中转节点不可用。{vbCrLf}请检查双方网络能否访问联机节点；也可以在 设置 → 工具 → 联机 里换一个节点后重试。{vbCrLf}{vbCrLf}{Detail}"
        End If
        If Detail.Contains("failed to listen on ") Then
            Detail = $"监听端口失败。{vbCrLf}请点击重试，如果还是出现此错误，可以重启电脑解决。{vbCrLf}{vbCrLf}{Detail}"
        End If
        '显示信息
        If LinkState = LinkStates.Loading Then
            FailReason = Brief
            LinkLoader.Failed(New Exception(Detail))
        Else
            MyMsgBox(Detail, "联机出错：" & Brief, IsWarn:=True)
            ChangeState(LinkStates.Waiting)
            Telemetry("联机失败", "Exception", FilterUserName(Brief & "：" & Detail, "*"))
        End If
    End Sub

    ''' <summary>
    ''' 获取联机模块最近若干行日志，用于出错时展示。
    ''' </summary>
    Private Function GetRecentLog() As String
        Try
            Dim Log As String = ModTerracotta.ApiGet("/log?fetch=true", 3000)
            If String.IsNullOrWhiteSpace(Log) Then Return "（联机模块没有输出日志）"
            Dim Lines = Log.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
            Return $"近期日志：{vbCrLf}{Lines.Skip(Math.Max(Lines.Length - 8, 0)).Join(vbCrLf)}"
        Catch ex As Exception
            Logger.Warn(ex, "获取联机模块日志失败")
            Return "（无法获取联机模块日志）"
        End Try
    End Function

#End Region

#Region "定时任务"

    '启动
    ''' <summary>
    ''' 卡片外框的换形态动画。
    ''' <para/>三层（选择 / 房间 / 完成）互换时，卡片高度、宽度跨度都不小，而 MyCard 默认那套
    ''' 150ms 强缓出是给清单卡"缩一下"用的，用在这里一下就弹完了，看着发脆。
    ''' 这里只给这一张卡片换成更长的时长、两头都软的曲线，外框跟着内容一起"长"出来。
    ''' </summary>
    Private Sub ApplyCardMorphProfile() Handles Me.Loaded
        Try
            If CardMain Is Nothing OrElse _MorphProfileApplied Then Return
            _MorphProfileApplied = True
            CardMain.MorphTime = 280
            CardMain.MorphEase = New AniEaseInout(New AniEaseInFluent(AniEasePower.Weak),
                                                  New AniEaseOutFluent(AniEasePower.Middle), 0.35)
        Catch ex As Exception
            Logger.Warn(ex, "联机页卡片动画参数设置失败")
        End Try
    End Sub
    Private _MorphProfileApplied As Boolean = False

    ''' <summary>卡片内容按外框圆角裁切：翻页时滑到边缘的内容和扫光都不会露出方角。</summary>
    Private Sub CardRoot_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles CardRoot.SizeChanged
        Try
            Dim Radius As Double = 8
            If CardMain IsNot Nothing Then Radius = Math.Max(CardMain.CornerRadius.TopLeft, 0)
            CardRoot.Clip = New RectangleGeometry(New Rect(0, 0, e.NewSize.Width, e.NewSize.Height), Radius, Radius)
        Catch ex As Exception
            Logger.Warn(ex, "裁切联机页卡片圆角失败")
        End Try
    End Sub

    Private Sub StartTimerThread() Handles Me.Loaded
        Static IsTimerStarted As Boolean = False
        If IsTimerStarted Then Return
        RunInNewThread(
        Sub()
            Dim Counter As Integer = 0
            Do While True
                Try
                    Thread.Sleep(200)
                    Counter += 200
                    '每秒执行一次
                    If Counter >= 1000 Then
                        Counter = 0
                        Update()
                    End If
                    '每 200ms 更新进度条
                    If LinkState = LinkStates.Loading Then RunInUi(AddressOf UpdateProgressBar)
                Catch ex As Exception
                    Logger.Error(ex, "联机模块主时钟出错")
                    Thread.Sleep(10000)
                End Try
            Loop
        End Sub, "Link Timer")
    End Sub

    '每秒或进入页面时触发
    Private Sub Update() Handles Me.Loaded
        If LinkState <> LinkStates.Finished Then Return
        '获取最新状态
        Dim NewState As ModTerracotta.TerracottaState
        Try
            NewState = ModTerracotta.GetRoomState(3000)
            FailCount = 0
        Catch ex As Exception
            FailCount += 1
            Logger.Warn(ex, "获取联机状态失败")
            If FailCount >= 5 Then
                Panic("联机模块已停止运行", $"无法连接到联机模块。{vbCrLf}它可能被安全软件拦截，或者已经崩溃。{vbCrLf}{vbCrLf}{GetRecentLog()}")
            End If
            Return
        End Try
        CurrentState = NewState
        '异常状态
        If NewState.IsException Then
            Panic(ModTerracotta.GetExceptionBrief(NewState.ExceptionType), ModTerracotta.GetExceptionDetail(NewState.ExceptionType))
            Return
        End If
        '房主关掉局域网后，房间会退回等待状态
        If IsServerSide AndAlso NewState.State = "host-scanning" Then
            Hint("检测到局域网已关闭：朋友现在进不来，重新开放后会自动恢复", HintType.Blue)
        End If
        '房间已关闭
        If NewState.State = "waiting" Then
            MyMsgBox("房间已关闭。", "联机结束")
            ChangeState(LinkStates.Waiting)
            Return
        End If
        '更新 UI
        If FrmMain.PageCurrent = FormMain.PageType.Link Then
            RunInUi(Sub() RefreshFinishedUi(NewState))
        End If
    End Sub

    ''' <summary>
    ''' 刷新完成页面上的信息。
    ''' </summary>
    Private Sub RefreshFinishedUi(State As ModTerracotta.TerracottaState)
        'Logo 旋转动画
        AniStart(AaRotateTransform(ImgFinishLogo, 500, 5000), "Link Logo Rotation")
        '人数显示
        LabFinishPlayer.Text = State.PeopleCount & " 人"
        '地址显示
        If Not IsServerSide Then
            LabFinishIp.Text = If(String.IsNullOrWhiteSpace(State.Url), "—", State.Url)
        End If
        '完成页底部只留一行说明，不再用提示条
        If State.PeopleCount <= 1 Then
            SetFinishTip(If(IsServerSide, "等待朋友加入房间", "正在等待房主开始游戏"))
            Return
        End If
        If Not IsServerSide AndAlso State.Difficulty = "TOUGH" Then
            SetFinishTip("和房主的网络较差，可能走了中继，延迟会偏高", Warn:=True)
            Return
        End If
        SetFinishTip($"房间内已有 {State.PeopleCount} 名玩家：{GetMemberSummary(State)}")
    End Sub

    ''' <summary>完成页底部那一行说明（不是提示条）。</summary>
    Private Sub SetFinishTip(Text As String, Optional Warn As Boolean = False)
        Try
            If LabFinishTip Is Nothing Then Return
            LabFinishTip.Text = If(Text, "")
            Dim TipBrush As Brush = Nothing
            Try
                TipBrush = TryCast(Application.Current.FindResource(If(Warn, "ColorBrushRedDark", "ColorBrushGray4")), Brush)
            Catch ex As Exception
            End Try
            If TipBrush IsNot Nothing Then LabFinishTip.Foreground = TipBrush
        Catch ex As Exception
        End Try
    End Sub

#End Region

#Region "文件传输"

    ''' <summary>当前是不是停在「文件传输」那一页。</summary>
    Private _TransferMode As Boolean = False
    ''' <summary>正在发送的会话；Nothing 表示没在发送。</summary>
    Private _SendSession As ModLanTransfer.TransferSession = Nothing
    ''' <summary>接收是否正在跑（防重复点）。</summary>
    Private _RecvRunning As Boolean = False
    ''' <summary>接收是否被要求中断。</summary>
    Private _RecvCancel As Boolean = False
    ''' <summary>最近一次接收进度，用于布局还没算好时补画进度条。</summary>
    Private _RecvProgress As Double = 0
    ''' <summary>当前接收任务（取消走任务栏也需要它）。</summary>
    Private _RecvLoader As LoaderBase = Nothing

    '点标题切换页面：点哪个就切到哪个
    Private Sub TabTop_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles TabTop.MouseLeftButtonUp
        If _TransferMode Then SlideSwapTo(False)
    End Sub
    Private Sub TabBottom_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles TabBottom.MouseLeftButtonUp
        If Not _TransferMode Then SlideSwapTo(True)
    End Sub

    '未选中标签的悬停反馈（预览：#91988f → #61695f，180ms 过渡）
    Private Sub TabTop_MouseEnter(sender As Object, e As MouseEventArgs) Handles TabTop.MouseEnter
        PlayTabHover(True, True)
    End Sub
    Private Sub TabTop_MouseLeave(sender As Object, e As MouseEventArgs) Handles TabTop.MouseLeave
        PlayTabHover(True, False)
    End Sub
    Private Sub TabBottom_MouseEnter(sender As Object, e As MouseEventArgs) Handles TabBottom.MouseEnter
        PlayTabHover(False, True)
    End Sub
    Private Sub TabBottom_MouseLeave(sender As Object, e As MouseEventArgs) Handles TabBottom.MouseLeave
        PlayTabHover(False, False)
    End Sub
    Private Sub PlayTabHover(IsTop As Boolean, Enter As Boolean)
        Try
            If Not IsLoaded OrElse AniControlEnabled <> 0 Then Return
            Dim Label As TextBlock = If(IsTop, LabTabTop, LabTabBottom)
            If Label Is Nothing Then Return
            Dim IsActive As Boolean = If(IsTop, Not _TransferMode, _TransferMode)
            Dim Group As String = "Link Tab Hover " & If(IsTop, "Top", "Bottom")
            AniStop(Group)
            If IsActive Then Return
            Dim Res As String = If(Enter, "BrushText2", "BrushText3")
            AniStart(AaColor(Label, TextBlock.ForegroundProperty, Res, 180, 0, New AniEaseOutFluent(AniEasePower.Weak)), Group)
        Catch ex As Exception
        End Try
    End Sub

    '卡片内主/次操作块的悬停反馈（对齐方案 B 预览：底色/描边颜色过渡 + 箭头右移 3px）
    Private Sub PanSelectCreate_MouseEnter(sender As Object, e As MouseEventArgs) Handles PanSelectCreate.MouseEnter
        AnimateHoverFill(PanSelectCreate, True, "#D9E9CF", "BrushAccentSoft", "Link Hover Create Fill")
        AnimateHoverArrow(PathCreateArrow, True, "Link Hover Create Arrow")
    End Sub
    Private Sub PanSelectCreate_MouseLeave(sender As Object, e As MouseEventArgs) Handles PanSelectCreate.MouseLeave
        AnimateHoverFill(PanSelectCreate, False, "#D9E9CF", "BrushAccentSoft", "Link Hover Create Fill")
        AnimateHoverArrow(PathCreateArrow, False, "Link Hover Create Arrow")
    End Sub
    Private Sub PanSendBlock_MouseEnter(sender As Object, e As MouseEventArgs) Handles PanSendBlock.MouseEnter
        AnimateHoverFill(PanSendBlock, True, "#D9E9CF", "BrushAccentSoft", "Link Hover Send Fill")
        AnimateHoverArrow(PathSendArrow, True, "Link Hover Send Arrow")
    End Sub
    Private Sub PanSendBlock_MouseLeave(sender As Object, e As MouseEventArgs) Handles PanSendBlock.MouseLeave
        AnimateHoverFill(PanSendBlock, False, "#D9E9CF", "BrushAccentSoft", "Link Hover Send Fill")
        AnimateHoverArrow(PathSendArrow, False, "Link Hover Send Arrow")
    End Sub
    Private Sub PanSelectJoin_MouseEnter(sender As Object, e As MouseEventArgs) Handles PanSelectJoin.MouseEnter
        If LabJoinError IsNot Nothing AndAlso LabJoinError.Visibility = Visibility.Visible Then Return
        AnimateHoverBorder(PanSelectJoin, True, "#D4E2CB", "BrushBorder", "Link Hover Join Border")
    End Sub
    Private Sub PanSelectJoin_MouseLeave(sender As Object, e As MouseEventArgs) Handles PanSelectJoin.MouseLeave
        If LabJoinError IsNot Nothing AndAlso LabJoinError.Visibility = Visibility.Visible Then Return
        AnimateHoverBorder(PanSelectJoin, False, "#D4E2CB", "BrushBorder", "Link Hover Join Border")
    End Sub
    Private Sub PanRecvBlock_MouseEnter(sender As Object, e As MouseEventArgs) Handles PanRecvBlock.MouseEnter
        AnimateHoverBorder(PanRecvBlock, True, "#D4E2CB", "BrushBorder", "Link Hover Recv Border")
    End Sub
    Private Sub PanRecvBlock_MouseLeave(sender As Object, e As MouseEventArgs) Handles PanRecvBlock.MouseLeave
        AnimateHoverBorder(PanRecvBlock, False, "#D4E2CB", "BrushBorder", "Link Hover Recv Border")
    End Sub

    Private Function BrushColor(B As Brush) As MyColor
        Try
            Dim SB As SolidColorBrush = TryCast(B, SolidColorBrush)
            If SB IsNot Nothing Then Return New MyColor(SB.Color)
        Catch ex As Exception
        End Try
        Return New MyColor(Colors.Transparent)
    End Function

    Private Sub AnimateHoverFill(Target As Border, Enter As Boolean, HoverHex As String, ResKey As String, Group As String)
        Try
            AniStop(Group)
            If Target Is Nothing OrElse Not IsLoaded OrElse AniControlEnabled <> 0 Then Return
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Weak)
            If Enter Then
                Dim Current As MyColor = BrushColor(TryCast(Target.GetValue(Border.BackgroundProperty), Brush))
                Dim Delta As MyColor = New MyColor(HoverHex) - Current
                If Math.Abs(Delta.R) + Math.Abs(Delta.G) + Math.Abs(Delta.B) < 0.01 Then Return
                AniStart(AaColor(Target, Border.BackgroundProperty, Delta, 200, 0, Ease), Group)
            Else
                AniStart(AaColor(Target, Border.BackgroundProperty, ResKey, 200, 0, Ease), Group)
            End If
        Catch ex As Exception
        End Try
    End Sub

    Private Sub AnimateHoverBorder(Target As Border, Enter As Boolean, HoverHex As String, ResKey As String, Group As String)
        Try
            AniStop(Group)
            If Target Is Nothing OrElse Not IsLoaded OrElse AniControlEnabled <> 0 Then Return
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Weak)
            If Enter Then
                Dim Current As MyColor = BrushColor(TryCast(Target.GetValue(Border.BorderBrushProperty), Brush))
                Dim Delta As MyColor = New MyColor(HoverHex) - Current
                If Math.Abs(Delta.R) + Math.Abs(Delta.G) + Math.Abs(Delta.B) < 0.01 Then Return
                AniStart(AaColor(Target, Border.BorderBrushProperty, Delta, 200, 0, Ease), Group)
            Else
                AniStart(AaColor(Target, Border.BorderBrushProperty, ResKey, 200, 0, Ease), Group)
            End If
        Catch ex As Exception
        End Try
    End Sub

    Private Sub AnimateHoverArrow(Arrow As FrameworkElement, Enter As Boolean, Group As String)
        Try
            AniStop(Group)
            If Arrow Is Nothing OrElse Not IsLoaded OrElse AniControlEnabled <> 0 Then Return
            Dim T As TranslateTransform = TryCast(Arrow.RenderTransform, TranslateTransform)
            If T Is Nothing Then
                T = New TranslateTransform(0, 0)
                Arrow.RenderTransform = T
            End If
            Dim TargetX As Double = If(Enter, 3, 0)
            Dim Delta As Double = TargetX - T.X
            If Math.Abs(Delta) < 0.01 Then Return
            AniStart(AaDouble(T, TranslateTransform.XProperty, Delta, 240, 0, New AniEaseOutFluent(AniEasePower.Middle)), Group)
        Catch ex As Exception
        End Try
    End Sub

    '===============================
    '  切换器（方案 B：横向大标题 + 流体指示条）
    '===============================
    '两个页名横向并排，选中项 21 号半粗主色、未选中项 15 号次要色；
    '指示条在文字下方，切换时宽度与 X 同时插值，像流体一样吸附到目标标签下面；
    '副标题在下一行，跟随切换方向左右淡入淡出。

    Private Const TabLinkWidth As Double = 58.0
    Private Const TabTransferWidth As Double = 104.0
    Private Const TabGap As Double = 12.0
    Private Const TabActiveSize As Double = 21.0
    Private Const TabInactiveSize As Double = 15.0

    Private Function EnsureMarkTranslate() As TranslateTransform
        Dim T As TranslateTransform = TryCast(BarTabMark.RenderTransform, TranslateTransform)
        If T Is Nothing Then
            T = New TranslateTransform(0, 0)
            BarTabMark.RenderTransform = T
        End If
        Return T
    End Function

    ''' <summary>指示条在指定选中态下的目标宽度和 X（相对 PanSwitcher）。</summary>
    Private Sub GetTabIndicatorTarget(LinkSelected As Boolean, ByRef OutWidth As Double, ByRef OutX As Double)
        Try
            Dim ActiveLabel As TextBlock = If(LinkSelected, LabTabTop, LabTabBottom)
            Dim BoxLeft As Double = If(LinkSelected, 0.0, TabLinkWidth + TabGap)
            Dim BoxWidth As Double = If(LinkSelected, TabLinkWidth, TabTransferWidth)
            '标签本身有固定宽度且居中，直接 Measure 会量成盒宽；用同字体同字重的临时文本量真实字宽
            Dim Probe As New TextBlock With {
                .Text = ActiveLabel.Text,
                .FontFamily = ActiveLabel.FontFamily,
                .FontSize = TabActiveSize,
                .FontWeight = ActiveLabel.FontWeight
            }
            Probe.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Dim TargetWidth As Double = Probe.DesiredSize.Width
            If TargetWidth < 8 OrElse Double.IsInfinity(TargetWidth) Then TargetWidth = If(LinkSelected, 42.0, 84.0)
            OutWidth = TargetWidth
            OutX = BoxLeft + Math.Max((BoxWidth - TargetWidth) / 2, 0)
        Catch ex As Exception
            OutWidth = If(LinkSelected, 42.0, 84.0)
            OutX = If(LinkSelected, 8.0, 80.0)
        End Try
    End Sub

    ''' <summary>
    ''' 切换器选中态：当前页是 21 号主标题色，另一页是 15 号次要色；
    ''' 指示条宽度与 X 一起插值，从当前标签下面吸附到目标标签下面。
    ''' </summary>
    Private Sub SetTabEmphasis(LinkSelected As Boolean, Animate As Boolean)
        Try
            AniStop("Link Tab")
            AniStop("Link Tab Hover Top")
            AniStop("Link Tab Hover Bottom")
            If LabTabTop Is Nothing OrElse LabTabBottom Is Nothing OrElse BarTabMark Is Nothing Then Return
            Dim TopSize As Double = If(LinkSelected, TabActiveSize, TabInactiveSize)
            Dim BottomSize As Double = If(LinkSelected, TabInactiveSize, TabActiveSize)
            Dim TopBrush As String = If(LinkSelected, "BrushText1", "BrushText3")
            Dim BottomBrush As String = If(LinkSelected, "BrushText3", "BrushText1")
            '字重先改，量指示条目标宽度时用的就是目标字重（与预览一致：选中 700、未选中 500）
            LabTabTop.FontWeight = If(LinkSelected, FontWeights.Bold, FontWeights.Medium)
            LabTabBottom.FontWeight = If(LinkSelected, FontWeights.Medium, FontWeights.Bold)

            Dim TargetW As Double, TargetX As Double
            GetTabIndicatorTarget(LinkSelected, TargetW, TargetX)
            Dim T As TranslateTransform = EnsureMarkTranslate()

            If Not Animate OrElse AniControlEnabled <> 0 OrElse Not IsLoaded Then
                LabTabTop.FontSize = TopSize
                LabTabBottom.FontSize = BottomSize
                LabTabTop.SetResourceReference(TextBlock.ForegroundProperty, TopBrush)
                LabTabBottom.SetResourceReference(TextBlock.ForegroundProperty, BottomBrush)
                BarTabMark.Width = TargetW
                T.X = TargetX
                Return
            End If

            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
            Dim CurrentW As Double = If(Double.IsNaN(BarTabMark.Width), TargetW, BarTabMark.Width)
            AniStart({
                AaDouble(BarTabMark, FrameworkElement.WidthProperty, TargetW - CurrentW, 310, 0, Ease),
                AaDouble(T, TranslateTransform.XProperty, TargetX - T.X, 310, 0, Ease),
                AaDouble(LabTabTop, TextBlock.FontSizeProperty, TopSize - LabTabTop.FontSize, 240, 0, Ease),
                AaDouble(LabTabBottom, TextBlock.FontSizeProperty, BottomSize - LabTabBottom.FontSize, 240, 0, Ease),
                AaColor(LabTabTop, TextBlock.ForegroundProperty, TopBrush, 220, 0, Ease),
                AaColor(LabTabBottom, TextBlock.ForegroundProperty, BottomBrush, 220, 0, Ease)
            }, "Link Tab")
        Catch ex As Exception
            Logger.Warn(ex, "切换器选中态失败")
        End Try
    End Sub

    ''' <summary>进页面时两个横向页名、指示条与副标题依次浮入。</summary>
    Private Sub PlayTabTitlesEnter()
        Try
            AniStop("Link Tab Enter")
            If LabTabTop Is Nothing OrElse LabTabBottom Is Nothing Then Return
            Dim TopMove As TranslateTransform = EnsureTabTitleTranslate(LabTabTop)
            Dim BottomMove As TranslateTransform = EnsureTabTitleTranslate(LabTabBottom)
            Dim SubMove As TranslateTransform = Nothing
            If LabSubtitle IsNot Nothing Then SubMove = EnsureTabTitleTranslate(LabSubtitle)
            If LabSubtitleOld IsNot Nothing Then
                LabSubtitleOld.Visibility = Visibility.Collapsed
                LabSubtitleOld.Opacity = 0
            End If
            If Not IsLoaded OrElse AniControlEnabled <> 0 Then
                LabTabTop.Opacity = 1
                LabTabBottom.Opacity = 1
                TopMove.Y = 0
                BottomMove.Y = 0
                If BarTabMark IsNot Nothing Then BarTabMark.Opacity = 1
                If LabSubtitle IsNot Nothing Then
                    LabSubtitle.Opacity = 1
                    SubMove.Y = 0
                End If
                Return
            End If
            LabTabTop.Opacity = 0
            LabTabBottom.Opacity = 0
            TopMove.Y = 8
            BottomMove.Y = 8
            If BarTabMark IsNot Nothing Then BarTabMark.Opacity = 0
            If LabSubtitle IsNot Nothing Then
                LabSubtitle.Opacity = 0
                SubMove.Y = 8
            End If
            Dim Ease As AniEase = New AniEaseOutFluent(AniEasePower.Middle)
            Dim Ani As New List(Of AniData) From {
                AaOpacity(LabTabTop, 1, 240, 40, Ease),
                AaTranslateY(LabTabTop, -8, 320, 40, Ease),
                AaOpacity(LabTabBottom, 1, 240, 85, Ease),
                AaTranslateY(LabTabBottom, -8, 320, 85, Ease)
            }
            If BarTabMark IsNot Nothing Then Ani.Add(AaOpacity(BarTabMark, 1, 230, 70, Ease))
            If LabSubtitle IsNot Nothing Then
                Ani.Add(AaOpacity(LabSubtitle, 1, 240, 120, Ease))
                Ani.Add(AaTranslateY(LabSubtitle, -8, 320, 120, Ease))
            End If
            AniStart(Ani, "Link Tab Enter")
        Catch ex As Exception
            Logger.Warn(ex, "联机页标题进入动画失败")
        End Try
    End Sub

    Private Function EnsureTabTitleTranslate(Target As TextBlock) As TranslateTransform
        Dim Move As TranslateTransform = TryCast(Target.RenderTransform, TranslateTransform)
        If Move Is Nothing Then
            Move = New TranslateTransform(0, 0)
            Target.RenderTransform = Move
        End If
        Return Move
    End Function

    Private Function SubtitleText(InTransfer As Boolean) As String
        Return If(InTransfer, "局域网内直接传，不经过服务器", "局域网与远程联机")
    End Function

    ''' <summary>副标题一次性落定（进页面时用，不播动画）。</summary>
    Private Sub SetSubtitleDirect(InTransfer As Boolean)
        Try
            If LabSubtitle Is Nothing Then Return
            AniStop("Link Tab Sub")
            If LabSubtitleOld IsNot Nothing Then
                LabSubtitleOld.Visibility = Visibility.Collapsed
                LabSubtitleOld.Opacity = 0
                EnsureTabTitleTranslate(LabSubtitleOld).X = 0
            End If
            LabSubtitle.Text = SubtitleText(InTransfer)
            LabSubtitle.Opacity = 1
            LabSubtitle.RenderTransform = New TranslateTransform(0, 0)
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>
    ''' 副标题交叉换字：旧字沿切换反方向 7px 淡出（130ms 缓入），
    ''' 新字延迟 35ms 从另一侧 7px 处淡入（210ms 强缓出），两段有一小段重叠，不会出现空字帧。
    ''' </summary>
    Private Sub SwapSubtitleText(InTransfer As Boolean, Optional Animate As Boolean = True, Optional Direction As Integer = 0)
        Try
            If LabSubtitle Is Nothing Then Return
            AniStop("Link Tab Sub")
            Dim NewText As String = SubtitleText(InTransfer)
            Dim Move As TranslateTransform = EnsureTabTitleTranslate(LabSubtitle)
            If LabSubtitleOld IsNot Nothing Then
                LabSubtitleOld.Visibility = Visibility.Collapsed
                LabSubtitleOld.Opacity = 0
            End If
            If LabSubtitle.Text = NewText Then
                LabSubtitle.Opacity = 1
                Move.X = 0
                Move.Y = 0
                Return
            End If
            If Not Animate OrElse Not IsLoaded OrElse AniControlEnabled <> 0 Then
                LabSubtitle.Text = NewText
                LabSubtitle.Opacity = 1
                Move.X = 0
                Move.Y = 0
                Return
            End If
            Dim D As Integer = If(Direction = 0, If(InTransfer, 1, -1), Math.Sign(Direction))
            Dim CurrentText As String = LabSubtitle.Text
            Dim CurrentOpacity As Double = Math.Max(0.15, Math.Min(1, LabSubtitle.Opacity))
            Dim CurrentX As Double = Move.X

            '把当前这份字交给叠在上层的旧字，原地接住，不闪
            If LabSubtitleOld IsNot Nothing Then
                Panel.SetZIndex(LabSubtitleOld, 1)
                Dim OldMove As TranslateTransform = EnsureTabTitleTranslate(LabSubtitleOld)
                LabSubtitleOld.Text = CurrentText
                LabSubtitleOld.Opacity = CurrentOpacity
                OldMove.X = CurrentX
                OldMove.Y = 0
                LabSubtitleOld.Visibility = Visibility.Visible
            End If

            '新字先藏好并放到反方向，再从另一侧滑入
            LabSubtitle.Text = NewText
            LabSubtitle.Opacity = 0
            Move.X = 7 * D
            Move.Y = 0

            Dim EaseIn As AniEase = New AniEaseInFluent(AniEasePower.Weak)
            Dim EaseOut As AniEase = New AniEaseOutFluent(AniEasePower.Strong)
            Dim Ani As New List(Of AniData)
            Ani.Add(AaOpacity(LabSubtitle, 1, 210, 35, EaseOut))
            Ani.Add(AaDouble(Move, TranslateTransform.XProperty, -7 * D, 210, 35, EaseOut))
            If LabSubtitleOld IsNot Nothing Then
                Dim OldMove As TranslateTransform = EnsureTabTitleTranslate(LabSubtitleOld)
                Dim OldCapture As TextBlock = LabSubtitleOld
                Ani.Add(AaOpacity(OldCapture, -CurrentOpacity, 130, 0, EaseIn))
                Ani.Add(AaDouble(OldMove, TranslateTransform.XProperty, -7 * D - CurrentX, 130, 0, EaseIn))
                Ani.Add(AaCode(
                    Sub()
                        Try
                            If OldCapture IsNot Nothing Then
                                OldCapture.Visibility = Visibility.Collapsed
                                OldCapture.Opacity = 0
                            End If
                        Catch ex As Exception
                        End Try
                    End Sub, 136))
            End If
            AniStart(Ani, "Link Tab Sub")
        Catch ex As Exception
            Logger.Warn(ex, "切换副标题失败")
        End Try
    End Sub

    '===============================
    '  两页之间的切换
    '===============================

    ''' <summary>一轮切换的收尾信息。Nothing 表示没有在切。</summary>
    Private Class SwapRun
        Public Host As Canvas
        Public Snaps As New List(Of FrameworkElement)
        Public Movers As New List(Of FrameworkElement)
        Public Deadline As Long
    End Class

    Private _SwapRun As SwapRun = Nothing
    ''' <summary>切换期间被临时隐去的旧层：收尾时必须把它恢复成"可显示"，否则下次状态切换会找不到它。</summary>
    Private _SwapHiddenLayer As FrameworkElement = Nothing

    ''' <summary>兜底计时器：动画被外部掐断时 AaCode 不执行，靠它强制收尾，否则会残留快照与位移。</summary>
    Private ReadOnly SwapGuard As New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(120)}
    Private _SwapGuardHooked As Boolean = False
    ''' <summary>逻辑上当前所在的层：过渡动画进行中也指向新层，避免 VisibleLayer 取到正在退出的旧层。</summary>
    Private _ActiveLayer As FrameworkElement = Nothing

    ''' <summary>当前显示着的层（选择 / 连接中 / 已连接 / 文件传输）。</summary>
    Private Function VisibleLayer() As FrameworkElement
        For Each Layer As FrameworkElement In New FrameworkElement() {PanSelect, PanRoom, PanDone, PanTransfer}
            If Layer IsNot Nothing AndAlso Layer.Visibility = Visibility.Visible Then Return Layer
        Next
        Return Nothing
    End Function

    ''' <summary>当前模式该显示哪一层。</summary>
    Private Function TargetLayer() As FrameworkElement
        If _TransferMode Then Return PanTransfer
        Select Case LinkState
            Case LinkStates.Loading, LinkStates.Failed
                Return PanRoom
            Case LinkStates.Finished
                Return PanDone
            Case Else
                Return PanSelect
        End Select
    End Function

    ''' <summary>参与错峰入场的块：主操作块 → 次操作块；其余层整体当一个块。</summary>
    Private Function SwapBlocks(Layer As FrameworkElement) As List(Of FrameworkElement)
        Dim Result As New List(Of FrameworkElement)
        If Layer Is Nothing Then Return Result
        If Layer Is PanSelect Then
            If PanSelectCreate IsNot Nothing Then Result.Add(PanSelectCreate)
            If PanSelectJoin IsNot Nothing Then Result.Add(PanSelectJoin)
        ElseIf Layer Is PanTransfer Then
            If PanSendBlock IsNot Nothing Then Result.Add(PanSendBlock)
            If PanRecvBlock IsNot Nothing Then Result.Add(PanRecvBlock)
        Else
            Result.Add(Layer)
        End If
        Return Result
    End Function

    ''' <summary>
    ''' 单块层内部的三个层级：头部（图标与标题）、正文（描述 / 歌词 / 邀请码）、底部操作。
    ''' <para/>按层的根面板直接子元素逐档分配，不依赖具体控件名，层里换了排版也不影响。
    ''' </summary>
    Private Function SplitLayerBlocks(Layer As FrameworkElement) As List(Of FrameworkElement)
        Dim Result As New List(Of FrameworkElement)
        If Layer Is Nothing Then Return Result
        Try
            Dim Root As Panel = TryCast(VisualTreeHelper.GetChild(Layer, 0), Panel)
            If Root Is Nothing OrElse Root.Children.Count = 0 Then
                Result.Add(Layer)
                Return Result
            End If
            For Index As Integer = 0 To Root.Children.Count - 1
                Dim Child As FrameworkElement = TryCast(Root.Children(Index), FrameworkElement)
                If Child IsNot Nothing Then Result.Add(Child)
            Next
            If Result.Count = 0 Then Result.Add(Layer)
        Catch ex As Exception
            Result.Clear()
            Result.Add(Layer)
        End Try
        Return Result
    End Function

    ''' <summary>
    ''' 页脚（陶瓦联机说明）只对联机页有意义：切到文件传输页时淡出，切回来淡入。
    ''' PanAlways 的基准透明度与方案 B 预览一致为 0.58（XAML 里也是 0.58）。
    ''' </summary>
    Private Const FooterBaseOpacity As Double = 0.58

    Private Sub SetFooterVisible(Visible As Boolean, Animate As Boolean)
        Try
            If PanAlways Is Nothing Then Return
            AniStop("Link Footer")
            Dim Target As Double = If(Visible, FooterBaseOpacity, 0)
            If Not Animate OrElse AniControlEnabled <> 0 OrElse Not IsLoaded Then
                PanAlways.Opacity = Target
                PanAlways.IsHitTestVisible = Visible
                Return
            End If
            PanAlways.IsHitTestVisible = False
            AniStart({
                AaOpacity(PanAlways, Target - PanAlways.Opacity, If(Visible, 200, 130), If(Visible, 60, 0), New AniEaseOutFluent),
                AaCode(Sub() PanAlways.IsHitTestVisible = Visible, 0, True)
            }, "Link Footer")
        Catch ex As Exception
            Logger.Warn(ex, "切换页脚显示失败")
        End Try
    End Sub

    Private Function EnsureTranslateX(Element As FrameworkElement) As TranslateTransform
        Dim T As TranslateTransform = TryCast(Element.RenderTransform, TranslateTransform)
        If T Is Nothing Then
            T = New TranslateTransform(0, 0)
            Element.RenderTransform = T
        End If
        Return T
    End Function

    ''' <summary>
    ''' 在同一张卡片里无动画落位到目标层：只改可见性与位移，不播缩放淡入。
    ''' <para/>跨页切换要自己掌控节奏，不能被 ShowLayer 那套交叉淡化插一脚。
    ''' </summary>
    Private Sub PlaceLayer(Target As FrameworkElement)
        Try
            If Target Is Nothing Then Return
            AniStop("Link Swap")
            For Each Layer As FrameworkElement In New FrameworkElement() {PanSelect, PanRoom, PanDone, PanTransfer}
                If Layer Is Nothing Then Continue For
                AniStop("Link Layer " & Layer.Name)
                If Layer Is Target Then
                    Layer.Visibility = Visibility.Visible
                    ResetLayerVisual(Layer)
                Else
                    Layer.Visibility = Visibility.Collapsed
                    ResetLayerVisual(Layer)
                End If
            Next
            _ActiveLayer = Target
            ' 静止时高度交还给内容自动测量
            PanStage.Height = Double.NaN
            PanStage.UpdateLayout()
        Catch ex As Exception
            Logger.Warn(ex, "切换联机页面层失败")
        End Try
    End Sub

    ''' <summary>
    ''' 把一层冻结成真像素快照放到底部叠层。
    ''' <para/>必须用 RenderTargetBitmap：VisualBrush 是"活的"，源控件一变它跟着变，滑出去的就不是旧内容了。
    ''' </summary>
    Private Function FreezeLayerSnapshot(Source As FrameworkElement, Host As Canvas) As FrameworkElement
        Try
            If Source Is Nothing OrElse Host Is Nothing Then Return Nothing
            Dim W As Double = Source.ActualWidth
            Dim H As Double = Source.ActualHeight
            If W < 1 OrElse H < 1 Then Return Nothing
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
            '开着位图缓存时抓进来的是"缓存过的位图"，尺寸与清晰度都可能对不上：临时关掉再抓，抓完还原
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
            Dim Ref As FrameworkElement = TryCast(Host.Parent, FrameworkElement)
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
            Panel.SetZIndex(Snap, 500)
            Host.Children.Add(Snap)
            Return Snap
        Catch ex As Exception
            Logger.Warn(ex, "创建联机页切换快照失败")
            Return Nothing
        End Try
    End Function

    ''' <summary>一轮切换的收尾：撤快照、位移归零、恢复命中测试与卡片变形参数。</summary>
    Private Sub FinishSwapRun()
        Try
            Dim Run As SwapRun = _SwapRun
            _SwapRun = Nothing
            '旧层是切换期间被隐去的"名义可见层"：恢复成 Clipped。
            'Collapsed 的层在面板切换时会被自动改成 Visible，只在收尾这一刻还原才不会让它悄悄多出来。
            If _SwapHiddenLayer IsNot Nothing Then
                AniStop("Link Layer " & _SwapHiddenLayer.Name)
                _SwapHiddenLayer.Visibility = Visibility.Collapsed
                _SwapHiddenLayer.Opacity = 1
                _SwapHiddenLayer.RenderTransform = New TranslateTransform(0, 0)
                _SwapHiddenLayer = Nothing
            End If
            If Run Is Nothing Then Return
            For Each Sn As FrameworkElement In Run.Snaps
                Try
                    If Run.Host IsNot Nothing AndAlso Sn IsNot Nothing Then Run.Host.Children.Remove(Sn)
                Catch ex As Exception
                End Try
            Next
            Run.Snaps.Clear()
            For Each M As FrameworkElement In Run.Movers
                If M Is Nothing Then Continue For
                Dim T As TranslateTransform = TryCast(M.RenderTransform, TranslateTransform)
                If T IsNot Nothing Then T.X = 0
                M.Opacity = 1
            Next
            If CardMain IsNot Nothing Then
                CardMain.IsHitTestVisible = True
                CardMain.MorphTime = 280
            End If
        Catch ex As Exception
            Logger.Warn(ex, "收尾联机页切换失败")
        End Try
    End Sub

    Private Sub ArmSwapGuard()
        Try
            If Not _SwapGuardHooked Then
                _SwapGuardHooked = True
                AddHandler SwapGuard.Tick, AddressOf SwapGuardTick
            End If
            If Not SwapGuard.IsEnabled Then SwapGuard.Start()
        Catch ex As Exception
            Logger.Warn(ex, "启动切换兜底计时器失败")
        End Try
    End Sub

    Private Sub SwapGuardTick()
        Try
            If _SwapRun Is Nothing Then
                SwapGuard.Stop()
                Return
            End If
            If GetTimeMs() < _SwapRun.Deadline Then Return
            AniStop("Link Swap")
            FinishSwapRun()
            SwapGuard.Stop()
        Catch ex As Exception
            SwapGuard.Stop()
        End Try
    End Sub

    ''' <summary>
    ''' 联机页 ⇄ 文件传输页：切换器横向流体指示条、副标题反向淡入淡出、卡片内容方向性翻页。
    ''' </summary>
    Private Sub SlideSwapTo(InTransfer As Boolean)
        Try
            If _TransferMode = InTransfer Then Return
            _TransferMode = InTransfer
            Dim Dir As Integer = If(InTransfer, 1, -1)
            SetTabEmphasis(Not InTransfer, True)
            SetFooterVisible(Not InTransfer, True)
            SwapSubtitleText(InTransfer, True, Dir)
            Dim Target As FrameworkElement = TargetLayer()
            If Target Is Nothing Then Return
            If Target.Visibility = Visibility.Visible AndAlso _ActiveLayer Is Target Then Return
            ShowLayer(Target, Direction:=Dir)
        Catch ex As Exception
            Logger.Warn(ex, "切换联机页面失败")
            _TransferMode = InTransfer
            Try
                PlaceLayer(TargetLayer())
            Catch ex2 As Exception
            End Try
        End Try
    End Sub



    ''' <summary>发送方的状态写在发送卡片自己的副标题上（LabSendDesc）。</summary>
    Private Sub SetSendStatus(Text As String)
        Try
            If LabSendDesc Is Nothing Then Return
            LabSendDesc.Text = If(Text, "")
        Catch ex As Exception
            Logger.Warn(ex, "更新发送状态文字失败")
        End Try
    End Sub

#End Region

#Region "发送"

    Private Sub PanSendBlock_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles PanSendBlock.MouseLeftButtonUp
        Try
            '发送中这块整体只是个状态展示，不再响应选新内容；
            '停止键在 PanSendActive 里且 e.Handled，到这里说明点的是块的非按钮区域
            If _SendSession IsNot Nothing Then
                SetSendStatus("正在发送中，点右侧「停止发送」可以结束")
                AniFlashBlock(PanSendBlock)
                Return
            End If
            Dim Controls As New List(Of IMyRadio) From {
                New MyRadioBox With {.Text = "选择文件（可多选）", .Checked = True},
                New MyRadioBox With {.Text = "选择文件夹（可多选）"}
            }
            Dim Choice As Integer? = MyMsgBoxSelect(Controls, "要发送什么", "下一步", "取消")
            If Choice Is Nothing Then Return

            Dim Paths As List(Of String)
            If CInt(Choice) = 0 Then
                Paths = Dialogs.SelectFile("选择要发送的文件", True)
            Else
                Paths = Dialogs.SelectFolder("选择要发送的文件夹", True)
            End If
            If Paths Is Nothing OrElse Paths.Count = 0 Then Return
            StartSend(Paths)
        Catch ex As Exception
            Logger.Error(ex, "选择发送内容失败")
            SetSendStatus("选择失败：" & ex.Message)
        End Try
    End Sub

    ''' <summary>给一块卡片一个轻微的晃动提醒：有话要说时用它，不弹气泡。</summary>
    Private Sub AniFlashBlock(Block As FrameworkElement)
        Try
            If AniControlEnabled <> 0 OrElse Block Is Nothing Then Return
            AniStop("Link Transfer Flash " & Block.Name)
            Block.RenderTransform = New TranslateTransform(0, 0)
            AniStart({
                AaTranslateX(Block, 5, 50, 0, New AniEaseOutFluent),
                AaTranslateX(Block, -10, 90, 50, New AniEaseOutFluent),
                AaTranslateX(Block, 10, 90, 140, New AniEaseOutFluent),
                AaTranslateX(Block, -5, 70, 230, New AniEaseOutFluent),
                AaTranslateX(Block, 0, 60, 300, New AniEaseOutFluent)
            }, "Link Transfer Flash " & Block.Name)
        Catch ex As Exception
            Logger.Warn(ex, "播放卡片晃动失败")
        End Try
    End Sub

    ''' <summary>打包压缩可能要几秒到几十秒：挂进任务栏，和接收、下载一个体系。</summary>
    Private Sub StartSend(Paths As List(Of String))
        Try
            SetSendStatus("正在打包，请稍候…")
            Dim Task As New LoaderTask(Of Integer, ModLanTransfer.TransferSession)("打包发送内容",
                Sub(T As LoaderTask(Of Integer, ModLanTransfer.TransferSession))
                    T.Output = ModLanTransfer.StartSession(Paths)
                End Sub)
            Dim Loader As New LoaderCombo(Of Integer)("发送文件", {Task}) With {
                .OnStateChanged =
                Sub(L As LoaderBase)
                    Select Case L.State
                        Case LoadState.Finished
                            Dim Session As ModLanTransfer.TransferSession = Task.Output
                            RunInUi(Sub() ApplySendSession(Session))
                        Case LoadState.Failed
                            Dim Message As String = If(Task.Error Is Nothing, "未知错误", Task.Error.Message)
                            Logger.Warn(Task.Error, "启动局域网发送失败")
                            RunInUi(
                            Sub()
                                SetSendStatus("发送失败：" & Message)
                                AniFlashBlock(PanSendBlock)
                            End Sub)
                    End Select
                End Sub}
            LoaderTaskbarAdd(Loader)
            Loader.Start(1)
        Catch ex As Exception
            Logger.Error(ex, "启动发送失败")
            SetSendStatus("发送失败：" & ex.Message)
            AniFlashBlock(PanSendBlock)
        End Try
    End Sub

    ''' <summary>进入「发送中」：发送块原地换成码，整块高度不变，卡片不会跟着跳。</summary>
    Private Sub ApplySendSession(Session As ModLanTransfer.TransferSession)
        Try
            StopSendQuietly()
            _SendSession = Session
            LabSendCode.Text = Session.Code
            LabSendFile.Text = Session.PackageName & " · " & FormatFileSize(Session.PackageSize)
            '两态切换带交叉淡入，码不是"啪"地跳出来
            AniSwapInCard(PanSendIdle, PanSendActive)
            SetSendStatus("等待对方输入右边这个码…")
        Catch ex As Exception
            Logger.Warn(ex, "显示发送信息失败")
        End Try
    End Sub

    Private Sub BtnSendStop_Click(sender As Object, e As RoutedEventArgs) Handles BtnSendStop.Click
        Try
            e.Handled = True '吃掉这一下，别让停止键的点击穿透到 PanSendBlock 再触发一次选文件
            StopSendQuietly()
            AniSwapInCard(PanSendActive, PanSendIdle)
            SetSendStatus("我是发送方")
        Catch ex As Exception
            Logger.Warn(ex, "停止发送失败")
        End Try
    End Sub

    ''' <summary>同一块卡片里两个态交叉淡入淡出：旧的缩一点淡出，新的从略小放大进入。</summary>
    Private Sub AniSwapInCard(Hide As FrameworkElement, Show As FrameworkElement)
        Try
            AniStop("Link Send Swap")
            If AniControlEnabled <> 0 Then
                Hide.Visibility = Visibility.Collapsed
                Hide.Opacity = 1
                Show.Visibility = Visibility.Visible
                Show.Opacity = 1
                Return
            End If
            Show.Visibility = Visibility.Visible
            Show.Opacity = 0
            Show.RenderTransformOrigin = New Point(0.5, 0.5)
            Show.RenderTransform = New ScaleTransform(0.96, 0.96)
            AniStart({
                AaOpacity(Hide, -Hide.Opacity, 110, 0, New AniEaseOutFluent),
                AaCode(Sub() Hide.Visibility = Visibility.Collapsed, 130, True),
                AaOpacity(Show, 1, 180, 90, New AniEaseOutFluent),
                AaScaleTransform(Show, 1 - 0.96, 220, 90, New AniEaseOutFluent(AniEasePower.Middle))
            }, "Link Send Swap")
        Catch ex As Exception
            Logger.Warn(ex, "切换卡片状态失败")
            Hide.Visibility = Visibility.Collapsed
            Show.Visibility = Visibility.Visible
            Show.Opacity = 1
        End Try
    End Sub

    Private Sub StopSendQuietly()
        If _SendSession Is Nothing Then Return
        Try
            ModLanTransfer.StopSession(_SendSession)
        Catch ex As Exception
            Logger.Warn(ex, "停止发送会话失败")
        End Try
        _SendSession = Nothing
    End Sub

#End Region

#Region "接收"

    Private Sub BtnRecvStart_Click(sender As Object, e As RoutedEventArgs) Handles BtnRecvStart.Click
        Try
            If _RecvRunning Then Return
            Dim Code As String = If(TextRecvCode.Text, "").Trim()
            If Code.Length <> 4 OrElse Not Code.All(Function(C) Char.IsDigit(C)) Then
                SetRecvDesc("请输入对方的四位数字码")
                AniFlashBlock(PanRecvBlock)
                Return
            End If
            Dim Folder As String = Dialogs.SelectFolder("选择保存位置", False).FirstOrDefault()
            If String.IsNullOrWhiteSpace(Folder) Then Return
            StartRecv(Code, Folder)
        Catch ex As Exception
            Logger.Error(ex, "开始接收失败")
            SetRecvDesc("接收失败：" & ex.Message)
            AniFlashBlock(PanRecvBlock)
        End Try
    End Sub

    ''' <summary>接收卡片的副标题：状态都写在这行上。</summary>
    Private Sub SetRecvDesc(Text As String)
        Try
            If LabRecvDesc Is Nothing Then Return
            LabRecvDesc.Text = If(Text, "")
        Catch ex As Exception
        End Try
    End Sub

    Private Sub TextRecvCode_KeyDown(sender As Object, e As KeyEventArgs) Handles TextRecvCode.KeyDown
        If e.Key = Key.Enter Then
            BtnRecvStart_Click(Nothing, Nothing)
            e.Handled = True
        End If
    End Sub

    ''' <summary>接收块三态：输码 / 接收中（进度条 + 取消）/ 完成（满进度条 + 完成键）。同一位置交接，块高不变。</summary>
    Private Sub SetRecvButton(Running As Boolean)
        Try
            AniStop("Link Send Swap")
            PanRecvInput.Visibility = If(Running, Visibility.Collapsed, Visibility.Visible)
            PanRecvInput.Opacity = 1
            PanRecvBar.Visibility = If(Running, Visibility.Visible, Visibility.Collapsed)
            PanRecvBar.Opacity = 1
            BtnRecvCancel.Visibility = If(Running, Visibility.Visible, Visibility.Collapsed)
            BtnRecvCancel.Opacity = 1
            If Running Then PanRecvDone.Visibility = Visibility.Collapsed
        Catch ex As Exception
            Logger.Warn(ex, "切换接收状态失败")
        End Try
    End Sub

    ''' <summary>接收完成：不回输码界面，进度条留在原位走满，右侧亮出「完成」键。</summary>
    Private Sub ShowRecvDone(Target As String)
        Try
            PanRecvInput.Visibility = Visibility.Collapsed
            PanRecvBar.Visibility = Visibility.Collapsed
            PanRecvDone.Visibility = Visibility.Visible
            SetRecvDesc("接收完成，已保存到 " & Target)
        Catch ex As Exception
            Logger.Warn(ex, "显示接收完成状态失败")
        End Try
    End Sub

    ''' <summary>点完成：收起完成态，回到输码界面准备下一次。</summary>
    Private Sub BtnRecvDone_Click(sender As Object, e As RoutedEventArgs) Handles BtnRecvDone.Click
        Try
            e.Handled = True
            PanRecvDone.Visibility = Visibility.Collapsed
            SetRecvDesc("我是接收方")
            SetRecvButton(False)
        Catch ex As Exception
            Logger.Warn(ex, "关闭接收完成状态失败")
        End Try
    End Sub

    Private Sub BtnRecvCancel_Click(sender As Object, e As RoutedEventArgs) Handles BtnRecvCancel.Click
        Try
            If Not _RecvRunning Then Return
            _RecvCancel = True
            If _RecvLoader IsNot Nothing Then _RecvLoader.Cancel()
            SetRecvDesc("正在取消…")
        Catch ex As Exception
            Logger.Warn(ex, "取消接收失败")
        End Try
    End Sub

    ''' <summary>接收也挂进任务栏（右下角任务列表），和下载、导入一个体系，进度显示在系统任务栏上。</summary>
    Private Sub StartRecv(Code As String, Folder As String)
        _RecvRunning = True
        _RecvCancel = False
        _RecvProgress = 0
        SetRecvButton(True)
        SetRecvBar(0)
        SetRecvDesc("正在局域网里查找 " & Code & "…")

        Dim Task As New LoaderTask(Of Integer, String)("接收文件：" & Code,
            Sub(T As LoaderTask(Of Integer, String))
                Dim Info As ModLanTransfer.TransferInfo = Nothing
                If Not ModLanTransfer.FindSender(Code, 12000, Info) Then
                    Throw New Exception("没找到这个码。确认对方已经开始发送，且两台电脑在同一个局域网里。")
                End If
                RunInUi(Sub() SetRecvDesc("已找到发送方，正在接收 " & Info.Name & "…"))
                Dim Target As String = ModLanTransfer.Download(Info, Folder,
                    Sub(P As Double)
                        RunInUi(
                        Sub()
                            _RecvProgress = P
                            SetRecvDesc("正在接收 " & Info.Name & " · " & Math.Floor(P * 100) & "%")
                            SetRecvBar(P)
                        End Sub)
                        T.Progress = P
                    End Sub,
                    Function() _RecvCancel OrElse T.IsCanceled)
                T.Output = Target
            End Sub)
        Dim Loader As New LoaderCombo(Of Integer)("接收文件", {Task}) With {
            .OnStateChanged =
            Sub(L As LoaderBase)
                Select Case L.State
                    Case LoadState.Finished
                        RunInUi(
                        Sub()
                            Dim Target As String = Task.Output
                            _RecvRunning = False
                            '不回到输码界面：进度条走满，右侧亮出完成键，由用户点完成才收起
                            ShowRecvDone(Target)
                        End Sub)
                    Case LoadState.Failed
                        Dim Message As String = If(Task.Error Is Nothing, "未知错误", Task.Error.Message)
                        If _RecvCancel OrElse TypeOf Task.Error Is OperationCanceledException Then
                            RunInUi(
                            Sub()
                                SetRecvDesc("已取消接收")
                                _RecvRunning = False
                                SetRecvButton(False)
                            End Sub)
                        Else
                            Logger.Warn(Task.Error, "局域网接收失败")
                            RunInUi(
                            Sub()
                                SetRecvDesc("接收失败：" & Message)
                                AniFlashBlock(PanRecvBlock)
                                _RecvRunning = False
                                SetRecvButton(False)
                            End Sub)
                        End If
                    Case LoadState.Canceled
                        RunInUi(
                        Sub()
                            SetRecvDesc("已取消接收")
                            _RecvRunning = False
                            SetRecvButton(False)
                        End Sub)
                End Select
            End Sub}
        _RecvLoader = Loader
        LoaderTaskbarAdd(Loader)
        Loader.Start(1)
    End Sub

    Private Sub SetRecvBar(P As Double)
        Try
            If RecvBarFill Is Nothing OrElse PanRecvBar Is Nothing Then Return
            Dim Width As Double = PanRecvBar.ActualWidth
            If Width <= 0 Then Return
            RecvBarFill.Width = Math.Max(0, Math.Min(Width, Width * Math.Max(0, Math.Min(1, P))))
        Catch ex As Exception
        End Try
    End Sub

    ''' <summary>进度条刚显示出来时 ActualWidth 还是 0，布局一算好就把当前进度补上。</summary>
    Private Sub PanRecvBar_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanRecvBar.SizeChanged
        SetRecvBar(_RecvProgress)
    End Sub

#End Region

    ''' <summary>把字节数说成人话。</summary>
    Private Shared Function FormatFileSize(Bytes As Long) As String
        If Bytes < 1024 Then Return Bytes & " B"
        If Bytes < 1024 * 1024 Then Return Math.Round(Bytes / 1024, 1) & " KB"
        If Bytes < 1024L * 1024 * 1024 Then Return Math.Round(Bytes / 1024 / 1024, 1) & " MB"
        Return Math.Round(Bytes / 1024 / 1024 / 1024, 2) & " GB"
    End Function

End Class
