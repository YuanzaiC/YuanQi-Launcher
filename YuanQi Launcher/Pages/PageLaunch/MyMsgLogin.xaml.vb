''' <summary>
''' 微软登录弹窗：只负责「把设备代码和状态显示给人看」，加上复制代码、重开网页、取消三个按钮。
''' <para/>登录本身（申请代码、轮询令牌、收尾）都在 <see cref="MsLoginFlow"/> 里跑，
''' 这个窗口关掉或界面出问题时不会把登录卡在半路。
''' </summary>
Public Class MyMsgLogin

    Private ReadOnly MyConverter As MyMsgBoxConverter
    Private ReadOnly Uuid As Integer = GetUuid()
    Private ReadOnly Session As MsLoginSession
    Private Timer As Windows.Threading.DispatcherTimer
    Private LastStatus As String = ""

    Public Sub New(Converter As MyMsgBoxConverter)
        Try
            InitializeComponent()
            MyConverter = Converter
            Session = TryCast(Converter.Content, MsLoginSession)
            ShapeLine.StrokeThickness = GetWPFSize(1)
            If Session Is Nothing Then
                LabCaption.Text = "登录信息无效，请重新登录。"
                Return
            End If
            LabCaption.Text =
                $"请在浏览器里输入代码 {Session.UserCode} 并登录你的 Microsoft 账户。" & vbCrLf &
                $"完成授权后这里会自动继续，不需要回来点任何东西。" & vbCrLf & vbCrLf &
                $"如果浏览器没有自动打开，点「重新打开网页」；也可以用手机等任意设备打开 {Session.VerificationUri} 输入上面的代码。" & vbCrLf &
                $"关掉本窗口会取消这次登录（代码 {Session.UserCode} 随之作废）。"
            UpdateStatus()
        Catch ex As Exception
            Logger.Error(ex, "微软登录弹窗初始化失败", LogBehavior.Toast)
        End Try
    End Sub

    Private Sub Load(sender As Object, e As EventArgs) Handles MyBase.Loaded
        Try
            'UI 初始化
            Opacity = 0
            AniStart(AaColor(FrmMain.PanMsg, Grid.BackgroundProperty, If(MyConverter.IsWarn, New MyColor(140, 80, 0, 0), New MyColor(90, 0, 0, 0)) - FrmMain.PanMsg.Background, 200), "PanMsg Background")
            AniStart({
                AaOpacity(Me, 1, 120, 60),
                AaDouble(Sub(i) TransformPos.Y += i, -TransformPos.Y, 300, 60, New AniEaseOutBack(AniEasePower.Weak)),
                AaDouble(Sub(i) TransformRotate.Angle += i, -TransformRotate.Angle, 300, 60, New AniEaseOutFluent(AniEasePower.Weak))
            }, "MyMsgBox " & Uuid)
            Logger.Info($"登录弹窗：{LabTitle.Text}（代码 {If(Session Is Nothing, "?", Session.UserCode)}）")
            '会话状态由这里盯着刷新：登录流程在别的线程跑，不往界面上抛事件
            Timer = New Windows.Threading.DispatcherTimer With {.Interval = New TimeSpan(0, 0, 0, 0, 250)}
            AddHandler Timer.Tick, AddressOf OnTick
            Timer.Start()
        Catch ex As Exception
            Logger.Error(ex, "微软登录弹窗加载失败", LogBehavior.Toast)
        End Try
    End Sub

    ''' <summary>每 250ms 同步一次状态；会话结束时把结果交回队列。</summary>
    Private Sub OnTick(sender As Object, e As EventArgs)
        Try
            If Session Is Nothing Then
                Finish(New Exception("登录信息无效，请重新登录。"))
                Return
            End If
            UpdateStatus()
            If Not Session.IsDone Then Return
            Select Case Session.State
                Case MsLoginState.Authorized
                    '令牌由 MsLoginFlow 直接交回登录流程，这里只需要把弹窗收掉
                    Finish(True)
                Case MsLoginState.Failed
                    Finish(Session.[Error])
                Case Else
                    Finish(New OperationCanceledException())
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "同步微软登录状态失败")
        End Try
    End Sub

    Private Sub UpdateStatus()
        If LabStatus Is Nothing OrElse Session Is Nothing Then Return
        If Session.StatusText = LastStatus Then Return
        LastStatus = Session.StatusText
        LabStatus.Text = Session.StatusText
    End Sub

    '========== 按钮 ==========

    ''' <summary>回车 / 「重新打开网页」：用系统浏览器打开授权页。</summary>
    Public Sub Btn1_Click() Handles Btn1.Click
        Try
            If Session Is Nothing Then Return
            OpenWebsiteExternal(Session.VerificationUri)
        Catch ex As Exception
            Logger.Warn(ex, "重新打开微软授权页失败")
        End Try
    End Sub

    ''' <summary>「复制代码」。</summary>
    Private Sub Btn2_Click(sender As Object, e As RoutedEventArgs) Handles Btn2.Click
        Try
            If Session Is Nothing Then Return
            '静默复制：只把按钮文字变成「已复制」，不弹提示气泡
            ClipboardSet(Session.UserCode, ShowSuccessHint:=False)
            Btn2.Text = "已复制"
        Catch ex As Exception
            '剪贴板被别的程序占着时会失败，提示一下即可，不影响继续登录
            Logger.Warn(ex, "复制微软登录代码失败")
            Hint("复制失败，请手动记下代码", HintType.Red, False)
        End Try
    End Sub

    ''' <summary>Esc / 「取消」：取消这次登录。</summary>
    Public Sub Btn3_Click() Handles Btn3.Click
        Try
            Logger.Info("微软登录：用户在弹窗里点了取消")
            Session?.Cancel()
        Catch ex As Exception
        End Try
        Finish(New OperationCanceledException())
    End Sub

    '========== 收尾 ==========

    ''' <summary>
    ''' 结束弹窗并把结果交回 MyMsgBox 队列（队列靠 IsExited 才会处理下一个弹窗）。
    ''' </summary>
    Private Sub Finish(Result As Object)
        Try
            If Timer IsNot Nothing Then
                Timer.Stop()
                RemoveHandler Timer.Tick, AddressOf OnTick
                Timer = Nothing
            End If
            If MyConverter IsNot Nothing AndAlso Not MyConverter.IsExited Then
                MyConverter.IsExited = True
                MyConverter.Result = Result
            End If
            Close()
        Catch ex As Exception
            Logger.Warn(ex, "关闭微软登录弹窗失败")
        End Try
    End Sub

    Private Sub Close()
        '动画
        AniStart({
            AaCode(
            Sub()
                If Not WaitingMyMsgBox.Any() Then
                    AniStart(AaColor(FrmMain.PanMsg, Grid.BackgroundProperty, New MyColor(0, 0, 0, 0) - FrmMain.PanMsg.Background, 200, Ease:=New AniEaseOutFluent(AniEasePower.Weak)))
                End If
            End Sub, 30),
            AaOpacity(Me, -Opacity, 80, 20),
            AaDouble(Sub(i) TransformPos.Y += i, 20 - TransformPos.Y, 150, 0, New AniEaseOutFluent),
            AaDouble(Sub(i) TransformRotate.Angle += i, 6 - TransformRotate.Angle, 150, 0, New AniEaseInFluent(AniEasePower.Weak)),
            AaCode(Sub() CType(Parent, Grid).Children.Remove(Me), , True)
        }, "MyMsgBox " & Uuid)
    End Sub

    Private Sub Drag(sender As Object, e As MouseButtonEventArgs) Handles PanBorder.MouseLeftButtonDown, LabTitle.MouseLeftButtonDown
        On Error Resume Next
        If e.GetPosition(ShapeLine).Y <= 2 Then FrmMain.DragMove()
    End Sub

End Class
