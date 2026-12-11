' =============================================================================
'  PageSetupAdvanced —— 设置 · 高级页
'  内容：调试开关与可选服务凭据；隐藏入口启用的凭据只显示状态说明。
'  说明：该页设置会明显影响性能，只用于排查问题；滑条文案在页面加载时挂上。
' =============================================================================
Public Class PageSetupAdvanced

    Private Sub PageSetupAdvanced_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded

        '重复加载部分
        PanBack.ScrollToHome()

        '非重复加载部分
        Static IsLoaded As Boolean = False
        If IsLoaded Then Return
        IsLoaded = True

        AniControlEnabled += 1
        Reload()
        SliderDebugAnim.GetHintText = Function(v) If(v > 29, "关闭", (v / 10 + 0.1) & "x")
        AniControlEnabled -= 1

        '微软登录教程是个网页入口：右键要能按「网页打开手势」的相反方式打开
        If Not String.IsNullOrWhiteSpace(MsClientIdGuideUrl) Then CustomEventService.SetWebUrl(BtnMsGuideSetup, MsClientIdGuideUrl)

    End Sub
    Public Sub Reload()
        ModHiddenSetup.MigrateLegacyCredentialsIfNeeded()
        '刷新设置时会触发 TextChanged；暂时禁止回写，避免隐藏凭据被空文本框覆盖。
        AniControlEnabled += 1
        Try
            SettingService.RefreshSettings(Me)
            ApplyHiddenCredentialState()
        Finally
            AniControlEnabled -= 1
        End Try
    End Sub

    ''' <summary>隐藏入口启用的凭据不回填文本框，只显示一条不可编辑的状态说明。</summary>
    Private Sub ApplyHiddenCredentialState()
        Try
            Dim UseHiddenCurseForge As Boolean = ModHiddenCredentials.HasCurseForgeApiKey
            TextCurseForgeKey.Visibility = If(UseHiddenCurseForge, Visibility.Collapsed, Visibility.Visible)
            LabCurseForgeHidden.Visibility = If(UseHiddenCurseForge, Visibility.Visible, Visibility.Collapsed)
            If UseHiddenCurseForge Then TextCurseForgeKey.Text = ""

            Dim UseHiddenMsId As Boolean = ModHiddenCredentials.HasOAuthClientId
            TextOAuthClientId.Visibility = If(UseHiddenMsId, Visibility.Collapsed, Visibility.Visible)
            LabOAuthClientIdHidden.Visibility = If(UseHiddenMsId, Visibility.Visible, Visibility.Collapsed)
            If UseHiddenMsId Then TextOAuthClientId.Text = ""

            Dim UseHiddenTranslator As Boolean = ModHiddenCredentials.HasTranslatorApiKey
            TextTranslatorKey.Visibility = If(UseHiddenTranslator, Visibility.Collapsed, Visibility.Visible)
            LabTranslatorKeyHidden.Visibility = If(UseHiddenTranslator, Visibility.Visible, Visibility.Collapsed)
            If UseHiddenTranslator Then TextTranslatorKey.Text = ""
        Catch ex As Exception
            Logger.Warn(ex, "刷新隐藏凭据状态失败")
        End Try
    End Sub
    Public Sub Reset()
        Try
            SettingService.ResetSettings(Me)
            Logger.Info("已初始化高级页设置")
            Hint("已初始化高级页设置！", HintType.Green, False)
        Catch ex As Exception
            Logger.Error(ex, "初始化高级页设置失败", LogBehavior.Alert)
        End Try
        Reload()
    End Sub

    '调试模式
    Private Sub CheckDebugMode_Change() Handles CheckDebugMode.Change
        If AniControlEnabled = 0 Then Hint("部分调试信息将在刷新或启动器重启后切换显示！",, False)
    End Sub

    '获取微软登录用的客户端 ID
    '按「网页打开手势」打开：左键默认走启动器内置浏览器，右键用系统浏览器（可在设置里对调）
    Private Sub BtnMsGuideSetup_Click() Handles BtnMsGuideSetup.Click
        Try
            If String.IsNullOrWhiteSpace(MsClientIdGuideUrl) Then
                Hint("教程链接还没配置：改一下 ModSecret.MsClientIdGuideUrl 就行", HintType.Blue)
                Return
            End If
            OpenWebsite(MsClientIdGuideUrl)
        Catch ex As Exception
            Logger.Error(ex, "打开微软登录教程失败")
        End Try
    End Sub

    ''' <summary>
    ''' 客户端 ID 输入框失去焦点时校验格式：填错了当场标出来，
    ''' 别等去登录时才在登录页看到一串英文报错。
    ''' </summary>
    Private Sub TextOAuthClientId_LostFocus(sender As Object, e As RoutedEventArgs) Handles TextOAuthClientId.LostFocus
        Try
            If TextOAuthClientId Is Nothing Then Return
            '隐藏凭据生效时这个框是收起的，不参与校验
            If TextOAuthClientId.Visibility <> Visibility.Visible Then Return
            Dim Text As String = If(TextOAuthClientId.Text, "").Trim()
            If Text = "" Then Return
            Dim Reason As String = ""
            If CheckClientIdFormat(Text, Reason) Then
                Hint("客户端 ID 格式正确", HintType.Green, False)
            Else
                Hint("客户端 ID 格式有误：" & Reason, HintType.Red)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "校验客户端 ID 格式失败")
        End Try
    End Sub

End Class
