Public Class MyResourceItem

#Region "基础属性"
    Public Uuid As Integer = GetUuid()

    '标题。Title / Description 始终保存接口返回的原文，翻译只在控件显示层临时切换。
    Private _OriginalTitle As String = ""
    Private _TranslatedTitle As String = ""
    Private _ShowTitleTranslation As Boolean = False
    Public Property Title As String
        Get
            Return _OriginalTitle
        End Get
        Set(value As String)
            value = If(value, "")
            If String.Equals(_OriginalTitle, value, StringComparison.Ordinal) Then Return
            _OriginalTitle = value
            _TranslatedTitle = ""
            _ShowTitleTranslation = False
            RefreshTitleDisplay()
        End Set
    End Property

    ''' <summary>接口返回的原始标题，翻译请求与缓存键只使用这个值。</summary>
    Public ReadOnly Property OriginalTitle As String
        Get
            Return _OriginalTitle
        End Get
    End Property

    '副标题
    Public Property SubTitle As String
        Get
            Return If(LabTitleRaw?.Text, "")
        End Get
        Set(value As String)
            If LabTitleRaw.Text = value Then Return
            LabTitleRaw.Text = value
            LabTitleRaw.Visibility = If(value = "", Visibility.Collapsed, Visibility.Visible)
        End Set
    End Property

    '描述
    Private _OriginalDescription As String = ""
    Private _TranslatedDescription As String = ""
    Private _ShowDescriptionTranslation As Boolean = False
    Public Property Description As String
        Get
            Return _OriginalDescription
        End Get
        Set(value As String)
            value = If(value, "")
            If String.Equals(_OriginalDescription, value, StringComparison.Ordinal) Then Return
            _OriginalDescription = value
            _TranslatedDescription = ""
            _ShowDescriptionTranslation = False
            RefreshDescriptionDisplay()
        End Set
    End Property

    ''' <summary>接口返回的原始简介，翻译请求与缓存键只使用这个值。</summary>
    Public ReadOnly Property OriginalDescription As String
        Get
            Return _OriginalDescription
        End Get
    End Property

    ''' <summary>由显式鼠标进入/离开事件维护，避免离开事件里 IsMouseOver 已经变化。</summary>
    Public ReadOnly Property TranslationHovered As Boolean
        Get
            Return _TranslationHovered
        End Get
    End Property
    Private _TranslationHovered As Boolean = False

    Public Sub SetTranslationHovered(Hovered As Boolean)
        _TranslationHovered = Hovered
    End Sub

    ''' <summary>保存译文但不立即显示；是否显示由当前翻译模式和悬浮状态决定。</summary>
    Public Sub SetTitleTranslation(Translation As String)
        _TranslatedTitle = If(Translation, "").Trim()
        RefreshTitleDisplay()
    End Sub

    Public Sub SetTitleTranslationVisible(Visible As Boolean)
        _ShowTitleTranslation = Visible
        RefreshTitleDisplay()
    End Sub

    Public Sub ClearTitleTranslation()
        _TranslatedTitle = ""
        _ShowTitleTranslation = False
        RefreshTitleDisplay()
    End Sub

    Public Sub SetDescriptionTranslation(Translation As String)
        _TranslatedDescription = If(Translation, "").Trim()
        RefreshDescriptionDisplay()
    End Sub

    Public Sub SetDescriptionTranslationVisible(Visible As Boolean)
        _ShowDescriptionTranslation = Visible
        RefreshDescriptionDisplay()
    End Sub

    Public Sub ClearDescriptionTranslation()
        _TranslatedDescription = ""
        _ShowDescriptionTranslation = False
        RefreshDescriptionDisplay()
    End Sub

    Private Sub RefreshTitleDisplay()
        Dim Display As String = If(_ShowTitleTranslation AndAlso _TranslatedTitle <> "", _TranslatedTitle, _OriginalTitle)
        If LabTitle.Text <> Display Then LabTitle.Text = Display
    End Sub

    Private Sub RefreshDescriptionDisplay()
        Dim Display As String = If(_ShowDescriptionTranslation AndAlso _TranslatedDescription <> "", _TranslatedDescription, _OriginalDescription)
        If LabInfo.Text <> Display Then LabInfo.Text = Display
    End Sub

    ''' <summary>标题正在后台翻译时，在标题内容后显示旋转标记。</summary>
    Public Sub SetTitleTranslating(Translating As Boolean)
        SetLoadingIndicator(LabTitleLoading, Translating)
    End Sub

    ''' <summary>简介正在后台翻译时，在简介内容后显示旋转标记。</summary>
    Public Sub SetDescriptionTranslating(Translating As Boolean)
        SetLoadingIndicator(LabInfoLoading, Translating)
    End Sub

    Private Shared Sub SetLoadingIndicator(Block As FrameworkElement, Translating As Boolean)
        If Block Is Nothing Then Return
        Dim Rotate As RotateTransform = TryCast(Block.RenderTransform, RotateTransform)
        If Rotate Is Nothing Then
            Rotate = New RotateTransform(0)
            Block.RenderTransform = Rotate
            Block.RenderTransformOrigin = New Point(0.5, 0.5)
        End If
        If Translating Then
            Block.Visibility = Visibility.Visible
            Rotate.Angle = 0
            Rotate.BeginAnimation(RotateTransform.AngleProperty,
                New System.Windows.Media.Animation.DoubleAnimation(0, 360, New Duration(TimeSpan.FromMilliseconds(900))) With {
                    .RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                })
        Else
            Rotate.BeginAnimation(RotateTransform.AngleProperty, Nothing)
            Rotate.Angle = 0
            Block.Visibility = Visibility.Collapsed
        End If
    End Sub

    '指向时扩展描述
    Private Sub LabInfo_MouseEnter(sender As Object, e As MouseEventArgs) Handles LabInfo.MouseEnter
        ToolTipInfo.Content = LabInfo.Text
        LabInfo.ToolTip = If(IsTextTrimmed(LabInfo), ToolTipInfo, Nothing)
    End Sub

    'Tag
    Public WriteOnly Property Tags As List(Of String)
        Set(Tags As List(Of String))
            PanTags.Children.Clear()
            PanTags.Visibility = If(Tags.Any(), Visibility.Visible, Visibility.Collapsed)
            For Each TagText In Tags
                Dim BorderTag As New Border With {
                    .Background = New MyColor("#11000000"), .Padding = New Thickness(3, 1, 3, 1), .CornerRadius = New CornerRadius(3),
                    .Margin = New Thickness(0, 0, 3, 0), .SnapsToDevicePixels = True, .UseLayoutRounding = False}
                Dim LabTag As New TextBlock With {
                    .Text = TagText, .Foreground = New MyColor("#868686"), .FontSize = 11}
                BorderTag.Child = LabTag
                PanTags.Children.Add(BorderTag)
            Next
        End Set
    End Property

#End Region

#Region "点击"

    '触发点击事件
    Public Event Click(sender As Object, e As MouseButtonEventArgs)
    Private Sub Button_MouseUp(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseLeftButtonUp
        If IsMouseDown Then
            RaiseEvent Click(sender, e)
            If e.Handled Then Return
            Logger.Info($"按下资源工程列表项：{LabTitle.Text}")
        End If
    End Sub
    Private Sub MyResourceItem_Click(sender As MyResourceItem, e As EventArgs) Handles Me.Click
        '记录当前展开的卡片标题（#2712）
        Dim Titles As New List(Of String)
        If FrmMain.PageCurrent.Page = FormMain.PageType.ResourceDetail Then
            For Each Card As MyCard In FrmDownloadResourceDetail.PanResults.Children
                If Card.Title <> "" AndAlso Not Card.IsSwapped Then Titles.Add(Card.Title)
            Next
            Logger.Info($"记录当前已展开的卡片：{String.Join("、", Titles)}")
        End If
        '打开详情页
        Dim TargetType As ResourceTypes
        Dim TargetInstance As String = Nothing
        Dim TargetLoader As ModLoaders = ModLoaders.None
        If FrmMain.PageCurrent.Page = FormMain.PageType.Download Then
            '从下载页进入
            Select Case FrmMain.PageCurrentSub
                Case FormMain.PageSubType.DownloadMod
                    TargetType = ResourceTypes.Mod
                    TargetInstance = FrmDownloadMod.Content.Loader.Input.GameVersion
                    TargetLoader = FrmDownloadMod.Content.Loader.Input.ModLoaders
                Case FormMain.PageSubType.DownloadPack
                    TargetType = ResourceTypes.ModPack
                    TargetInstance = FrmDownloadPack.Content.Loader.Input.GameVersion
                Case FormMain.PageSubType.DownloadDataPack
                    TargetType = ResourceTypes.DataPack
                    TargetInstance = FrmDownloadDataPack.Content.Loader.Input.GameVersion
                Case FormMain.PageSubType.DownloadResourcePack
                    TargetType = ResourceTypes.ResourcePack
                    TargetInstance = FrmDownloadResourcePack.Content.Loader.Input.GameVersion
                Case FormMain.PageSubType.DownloadShader
                    TargetType = ResourceTypes.Shader
                    TargetInstance = FrmDownloadShader.Content.Loader.Input.GameVersion
                Case FormMain.PageSubType.DownloadMap
                    TargetType = ResourceTypes.Map
                    'Loader.Input 在第一次搜索前是 Nothing，用 ?. 兜一下，别让点列表项直接崩
                    TargetInstance = If(FrmDownloadMap?.Content?.Loader?.Input?.GameVersion, Nothing)
            End Select
        Else
            '从详情页进入（查看前置）
            TargetType = ResourceTypes.Any '允许任意类别
            TargetInstance = FrmMain.PageCurrent.Additional(2)
            TargetLoader = FrmMain.PageCurrent.Additional(3)
        End If
        FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.ResourceDetail,
                           .Additional = {sender.Tag, Titles, TargetInstance, TargetLoader, TargetType}})
    End Sub

    '鼠标点击判定
    Private IsMouseDown As Boolean = False
    Private Sub Button_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseLeftButtonDown
        If IsMouseOver AndAlso CanInteraction Then IsMouseDown = True
    End Sub
    Private Sub Button_MouseLeave(sender As Object, e As Object) Handles Me.MouseLeave, Me.PreviewMouseLeftButtonUp
        IsMouseDown = False
    End Sub

    '翻译模式需要知道鼠标是否停在这个资源项上；这里不受 CanInteraction 影响。
    Private Sub MyResourceItem_MouseEnter(sender As Object, e As MouseEventArgs) Handles Me.MouseEnter
        SetTranslationHovered(True)
        ModResourceTranslation.OnItemPointerChanged(Me, True)
    End Sub

    Private Sub MyResourceItem_MouseLeave(sender As Object, e As MouseEventArgs) Handles Me.MouseLeave
        SetTranslationHovered(False)
        ModResourceTranslation.OnItemPointerChanged(Me, False)
    End Sub

#End Region

#Region "后加载指向背景"

    Private _RectBack As Border = Nothing
    Public ReadOnly Property RectBack As Border
        Get
            If _RectBack Is Nothing Then
                Dim Rect As New Border With {
                    .Name = "RectBack",
                    .CornerRadius = New CornerRadius(3),
                    .RenderTransform = New ScaleTransform(0.8, 0.8),
                    .RenderTransformOrigin = New Point(0.5, 0.5),
                    .BorderThickness = New Thickness(GetWPFSize(1)),
                    .SnapsToDevicePixels = True,
                    .IsHitTestVisible = False,
                    .Opacity = 0
                }
                Rect.SetResourceReference(Border.BackgroundProperty, "ColorBrush7")
                Rect.SetResourceReference(Border.BorderBrushProperty, "ColorBrush6")
                SetColumnSpan(Rect, 999)
                SetRowSpan(Rect, 999)
                Children.Insert(0, Rect)
                _RectBack = Rect
                '<!--<Border x:Name = "RectBack" CornerRadius="3" RenderTransformOrigin="0.5,0.5" SnapsToDevicePixels="True" 
                'IsHitTestVisible = "False" Opacity="0" BorderThickness="1" 
                'Grid.ColumnSpan = "4" Background="{DynamicResource ColorBrush7}" BorderBrush="{DynamicResource ColorBrush6}"/>-->
            End If
            Return _RectBack
        End Get
    End Property

#End Region

    Private StateLast As String
    ''' <summary>
    ''' 是否允许交互。目前仅用于 PageDownloadResourceDetail 的顶部栏展示：若关闭碰撞检测，则无法展开 Tooltip。
    ''' </summary>
    Public Property CanInteraction As Boolean = True
    Public Sub RefreshColor(sender As Object, e As EventArgs) Handles Me.MouseEnter, Me.MouseLeave, Me.MouseLeftButtonDown, Me.MouseLeftButtonUp
        If Not CanInteraction Then Return
        '判断当前颜色
        Dim StateNew As String, Time As Integer
        If IsMouseOver Then
            If IsMouseDown Then
                StateNew = "MouseDown"
                Time = 120
            Else
                StateNew = "MouseOver"
                Time = 120
            End If
        Else
            StateNew = "Idle"
            Time = 180
        End If
        If StateLast = StateNew Then Return
        StateLast = StateNew
        '触发颜色动画
        If IsLoaded AndAlso AniControlEnabled = 0 Then '防止默认属性变更触发动画
            '有动画
            Dim Ani As New List(Of AniData)
            If IsMouseOver Then
                Ani.AddRange({
                    AaColor(RectBack, Border.BackgroundProperty, If(IsMouseDown, "ColorBrush6", "ColorBrushBg1"), Time),
                    AaOpacity(RectBack, 1 - RectBack.Opacity, Time,, New AniEaseOutFluent)
                })
                If IsMouseDown Then
                    Ani.Add(AaScaleTransform(RectBack, 0.996 - CType(RectBack.RenderTransform, ScaleTransform).ScaleX, Time * 1.2,, New AniEaseOutFluent))
                Else
                    Ani.Add(AaScaleTransform(RectBack, 1 - CType(RectBack.RenderTransform, ScaleTransform).ScaleX, Time * 1.2,, New AniEaseOutFluent))
                End If
            Else
                Ani.AddRange({
                    AaOpacity(RectBack, -RectBack.Opacity, Time),
                    AaColor(RectBack, Border.BackgroundProperty, If(IsMouseDown, "ColorBrush6", "ColorBrush7"), Time),
                    AaScaleTransform(RectBack, 0.996 - CType(RectBack.RenderTransform, ScaleTransform).ScaleX, Time,, New AniEaseOutFluent),
                    AaScaleTransform(RectBack, -0.196, 1,,, True)
                })
            End If
            AniStart(Ani, "MyResourceItem Color " & Uuid)
        Else
            '无动画
            AniStop("MyResourceItem Color " & Uuid)
            If _RectBack IsNot Nothing Then RectBack.Opacity = 0
        End If
    End Sub

End Class
