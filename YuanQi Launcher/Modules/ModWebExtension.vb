Imports Microsoft.Web.WebView2.Core

''' <summary>
''' 内置网页的浏览器扩展：把随启动器附带的「沉浸式翻译」扩展解压到用户目录并加载到 WebView2。
''' 微软登录网页使用另一套不带扩展的配置目录，不加载这里的扩展。
''' </summary>
Public Module ModWebExtension

    Private Const ImmersiveTranslateResource As String = "Resources\Extensions\ImmersiveTranslate.crx"
    Private Const ImmersiveTranslateFolder As String = "ImmersiveTranslate"
    ''' <summary>修改解压后的默认设置或注入的页面桥接时同步加一，让旧目录重新解压并应用新预设。</summary>
    Private Const PresetVersion As String = "2"
    Private ReadOnly PrepareLock As New Object()
    Private _PreparedPath As String = Nothing
    Private _ImmersiveExtensionId As String = ""

    ''' <summary>当前会话里内置翻译扩展的 ID；未加载时返回空字符串。</summary>
    Public Function GetImmersiveExtensionId() As String
        Return If(_ImmersiveExtensionId, "")
    End Function

    ''' <summary>翻译插件的设置页地址（直接打开新版设置页，避免旧入口跳转打断导航）；扩展未加载时返回空字符串。</summary>
    Public Function GetImmersiveSettingsUrl() As String
        Dim Id As String = GetImmersiveExtensionId()
        If String.IsNullOrWhiteSpace(Id) Then Return ""
        Return $"chrome-extension://{Id}/options-modern.html#general"
    End Function

    ''' <summary>设置-通用-启动器中的「浏览器翻译」开关变化时，通知已经打开的网页同步按钮显隐。</summary>
    Public Sub OnBrowserTranslateSettingChanged(Value As Object)
        Try
            PageWeb.NotifyBrowserTranslateSettingChanged(CBool(Value))
        Catch ex As Exception
            Logger.Warn(ex, "同步浏览器翻译设置失败")
        End Try
    End Sub

    ''' <summary>
    ''' 把扩展加载到指定 WebView2 内核；失败只记日志，不影响网页继续打开。
    ''' </summary>
    Public Async Function LoadBuiltInExtensionsAsync(Core As CoreWebView2) As Task
        If Core Is Nothing Then Return
        If Not Settings.Get(Of Boolean)("UiBrowserTranslate") Then Return
        Dim ExtPath As String = ""
        Try
            ExtPath = Await Task.Run(Function() PrepareImmersiveTranslate())
        Catch ex As Exception
            Logger.Warn(ex, "准备内置翻译扩展失败")
        End Try
        If String.IsNullOrWhiteSpace(ExtPath) Then Return
        Try
            '同一目录重复安装按 WebView2 的规则等于重装，不会产生第二份；每个新内核都显式装一次，开关重新打开后也能立刻生效
            Dim Added = Await Core.Profile.AddBrowserExtensionAsync(ExtPath)
            If Added IsNot Nothing Then
                _ImmersiveExtensionId = If(Added.Id, "")
                Logger.Info($"已加载内置翻译扩展：{Added.Name}（{Added.Id}）")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "加载内置翻译扩展失败")
        End Try
    End Function

    ''' <summary>返回可加载的扩展目录；资源缺失或解压失败时返回空字符串。</summary>
    Private Function PrepareImmersiveTranslate() As String
        Try
            Dim Source As String = Paths.Base & ImmersiveTranslateResource
            If Not IO.File.Exists(Source) Then
                Logger.Warn("找不到内置翻译扩展资源：" & Source)
                Return ""
            End If
            Dim Root As String = Paths.Base & "YQL\Extensions"
            Dim Target As String = Path.Combine(Root, ImmersiveTranslateFolder)
            Dim StampFile As String = Path.Combine(Root, ImmersiveTranslateFolder & ".stamp")
            Dim Stamp As String = GetFileStamp(Source) & "|preset" & PresetVersion
            SyncLock PrepareLock
                If _PreparedPath IsNot Nothing AndAlso IO.File.Exists(Path.Combine(_PreparedPath, "manifest.json")) Then Return _PreparedPath
                If IO.Directory.Exists(Target) AndAlso IO.File.Exists(Path.Combine(Target, "manifest.json")) AndAlso
                   IO.File.Exists(StampFile) AndAlso IO.File.ReadAllText(StampFile) = Stamp Then
                    _PreparedPath = Target
                    Return Target
                End If
                Dim Temp As String = Path.Combine(Root, ImmersiveTranslateFolder & ".tmp")
                Try
                    If IO.Directory.Exists(Temp) Then IO.Directory.Delete(Temp, True)
                    IO.Directory.CreateDirectory(Temp)
                    ExtractCrxZip(Source, Temp)
                    ' 未打包扩展不需要商店的校验元数据，留着反而可能被 Chromium 当成保留目录拒绝加载
                    Dim MetaDir As String = Path.Combine(Temp, "_metadata")
                    If IO.Directory.Exists(MetaDir) Then IO.Directory.Delete(MetaDir, True)
                    If Not IO.File.Exists(Path.Combine(Temp, "manifest.json")) Then
                        Throw New IO.InvalidDataException("扩展包中缺少 manifest.json")
                    End If
                    ApplyBundledExtensionDefaults(Temp)
                    If IO.Directory.Exists(Target) Then IO.Directory.Delete(Target, True)
                    IO.Directory.Move(Temp, Target)
                    IO.File.WriteAllText(StampFile, Stamp)
                    _PreparedPath = Target
                    Logger.Info("内置翻译扩展已解压：" & Target)
                    Return Target
                Catch ex As Exception
                    Logger.Warn(ex, "解压内置翻译扩展失败")
                    Try
                        If IO.Directory.Exists(Temp) Then IO.Directory.Delete(Temp, True)
                    Catch
                    End Try
                    ' 更新解压失败时，旧目录如果还完整就继续用旧版，至少别把功能弄没
                    If IO.Directory.Exists(Target) AndAlso IO.File.Exists(Path.Combine(Target, "manifest.json")) Then
                        _PreparedPath = Target
                        Return Target
                    End If
                    Return ""
                End Try
            End SyncLock
        Catch ex As Exception
            Logger.Warn(ex, "准备内置翻译扩展失败")
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 给随启动器分发的翻译扩展写入默认设置与页面桥接：
    ''' 默认设置来自当前 bin 中已经保存的插件配置，并保留中文界面、简体中文目标语言和 Bing 翻译服务；
    ''' 页面桥接让内置浏览器的「译」按钮直接切换当前网页的翻译开关。
    ''' </summary>
    Private Sub ApplyBundledExtensionDefaults(ExtDir As String)
        Try
            Dim BgPath As String = IO.Path.Combine(ExtDir, "background.js")
            If IO.File.Exists(BgPath) Then
                Dim JsText As String = IO.File.ReadAllText(BgPath, System.Text.Encoding.UTF8)
                Dim OldSig As String = "function Dr(){return ee.local.get(ji,{})}"
                Dim NewSig As String = "function Dr(){return ee.local.get(ji,{}).then(function(e){return e&&Object.keys(e).length?e:" & GetBundledDefaultConfigJson() & "})}"
                If JsText.Contains(OldSig) Then
                    IO.File.WriteAllText(BgPath, JsText.Replace(OldSig, NewSig), New System.Text.UTF8Encoding(False))
                    Logger.Info("已为内置翻译扩展写入预设默认设置")
                Else
                    Logger.Warn("内置翻译扩展预设补丁未匹配，跳过默认设置")
                End If
            Else
                Logger.Warn("内置翻译扩展缺少 background.js，跳过默认设置")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "写入内置翻译扩展默认设置失败")
        End Try

        Try
            Dim ContentPath As String = IO.Path.Combine(ExtDir, "content_main.js")
            If IO.File.Exists(ContentPath) Then
                Dim JsText As String = IO.File.ReadAllText(ContentPath, System.Text.Encoding.UTF8)
                Dim StatusPatch As String = "function Mo(e){g1=e,nre(g1);try{document.documentElement.setAttribute(""data-yql-imt-status"",String(e||""Original""));}catch(yqlStatusError){}"
                If JsText.Contains(StatusPatch) Then
                    '已经打过补丁
                Else
                    Dim OldStatus As String = "function Mo(e){g1=e,nre(g1);"
                    If JsText.Contains(OldStatus) Then
                        JsText = JsText.Replace(OldStatus, StatusPatch)
                    Else
                        Logger.Warn("内置翻译扩展状态补丁未匹配，按钮状态可能不会跟随翻译进度")
                    End If
                End If

                Dim ExportSig As String = "export{HCr as runContentMain};"
                Dim BridgeCode As String =
                    ";(function(){try{document.documentElement.setAttribute(""data-yql-imt-status"",String(Ut()||""Original""));}catch(e){}" &
                    "if(globalThis.__yqlImmersiveBridgeInstalled)return;globalThis.__yqlImmersiveBridgeInstalled=true;" &
                    "globalThis.addEventListener(""message"",function(ev){var d=ev&&ev.data;" &
                    "if(!d||d.__yqlImmersive!==true||d.action!==""toggle"")return;" &
                    "try{Promise.resolve(ke(""content"",{method:""toggleTranslatePage"",data:{trigger:""shortcutKey"",currentPageStatus:Ut()}})).catch(function(){});}catch(e){}});})();"
                If JsText.Contains(ExportSig) AndAlso Not JsText.Contains("__yqlImmersiveBridgeInstalled") Then
                    JsText = JsText.Replace(ExportSig, BridgeCode & ExportSig)
                    IO.File.WriteAllText(ContentPath, JsText, New System.Text.UTF8Encoding(False))
                    Logger.Info("已为内置翻译扩展写入页面切换桥接")
                ElseIf Not JsText.Contains("__yqlImmersiveBridgeInstalled") Then
                    Logger.Warn("内置翻译扩展桥接补丁未匹配，翻译按钮可能无法切换网页翻译")
                End If
            Else
                Logger.Warn("内置翻译扩展缺少 content_main.js，跳过页面切换桥接")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "写入内置翻译扩展页面桥接失败")
        End Try
    End Sub

    ''' <summary>当前 bin 里的插件配置，加上此前随启动器附带的中文界面与 Bing 翻译服务偏好。</summary>
    Private Function GetBundledDefaultConfigJson() As String
        Dim Saved As String = <r><![CDATA[{"aiAssistantIds":["paraphrase","plain-english","paragraph-summarizer-expert","twitter","tech","reddit","paper","news","music"],"cache":false,"deletedAlwaysTranslatedUrls":[],"enableInputTranslation":false,"generalRule":{"aiWriting.add":{"enable":false},"preTranslateLimiter.add":{"side.enableTranslate":true},"selectionTranslation.add":{"enable":false}},"isChangedAlwaysTranslatedUrls":false,"isEnableGuideTips":false,"isEnableNotification":false,"isShowContextMenu":false,"localUpdatedAt":"2026-12-20T13:26:37.627Z","modifiedBySystem":true,"notificationShowTimes":{"new-guide":"1797772750294"},"pcFloatBall.add":{"actionButtons":{"favorite":true,"feedback":false,"settings":false},"enable":false,"fixedPosition":"right"},"pcFloatBallMainBtnTooltipShownCount":8,"sensitiveConfig":{"telemetry":false},"shortcuts":{"toggleTranslateTheWholePage":"Alt+W","translateInputBox":"Alt+I"},"translationArea":"main","translationMode":"translation","translationServiceShortcutItems":[],"translationUrlPattern":{"excludeMatches":[],"matches":["twitter.com","x.com","www.reddit.com","www.kadaza.com","en.wikipedia.org","*.medium.com","news.ycombinator.com"]},"updatedAt":"2026-12-20T13:26:37.627Z"}]]></r>.Value
        Saved = Saved.Trim()
        If Not Saved.StartsWith("{") Then Return "{}"
        Return "{""interfaceLanguage"":""zh-CN"",""targetLanguage"":""zh-CN"",""translationService"":""bing"",""translationTheme"":""none"",""translationStartMode"":""dynamic""," & Saved.Substring(1)
    End Function

    Private Function GetFileStamp(FilePath As String) As String
        Dim Info As New IO.FileInfo(FilePath)
        Return Info.Length.ToString() & "|" & Info.LastWriteTimeUtc.Ticks.ToString()
    End Function

    ''' <summary>把 CRX（或普通 zip）解压到指定目录；CRX3 去掉文件头后再按 zip 解压。</summary>
    Private Sub ExtractCrxZip(CrxPath As String, DestDir As String)
        Using Fs As New IO.FileStream(CrxPath, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.Read)
            Dim Header(15) As Byte
            Dim ReadCount As Integer = Fs.Read(Header, 0, Header.Length)
            If ReadCount < 4 Then Throw New IO.InvalidDataException("扩展包文件为空")
            Dim ZipStart As Long = 0
            Dim IsCr24 As Boolean = Header(0) = &H43 AndAlso Header(1) = &H72 AndAlso Header(2) = &H32 AndAlso Header(3) = &H34
            If IsCr24 Then
                If ReadCount < 12 Then Throw New IO.InvalidDataException("CRX 文件头不完整")
                ZipStart = 12 + CLng(BitConverter.ToUInt32(Header, 8))
            ElseIf Not (Header(0) = &H50 AndAlso Header(1) = &H4B) Then
                Throw New IO.InvalidDataException("不支持的扩展包格式")
            End If
            If ZipStart >= Fs.Length Then Throw New IO.InvalidDataException("CRX 数据区无效")
            Fs.Position = ZipStart
            Dim DataLen As Integer = CInt(Fs.Length - ZipStart)
            Dim Data(DataLen - 1) As Byte
            Dim Offset As Integer = 0
            While Offset < DataLen
                Dim N As Integer = Fs.Read(Data, Offset, DataLen - Offset)
                If N <= 0 Then Exit While
                Offset += N
            End While
            Using Ms As New IO.MemoryStream(Data, 0, Offset, False)
                Using Archive As New IO.Compression.ZipArchive(Ms, IO.Compression.ZipArchiveMode.Read)
                    Dim Root As String = IO.Path.GetFullPath(DestDir)
                    If Not Root.EndsWith("\") Then Root &= "\"
                    For Each Entry In Archive.Entries
                        Dim Rel As String = Entry.FullName.Replace("/"c, "\"c).TrimStart("\"c)
                        If String.IsNullOrEmpty(Rel) Then Continue For
                        Dim Full As String = IO.Path.GetFullPath(IO.Path.Combine(Root, Rel))
                        If Not Full.StartsWith(Root, StringComparison.OrdinalIgnoreCase) Then Continue For
                        If String.IsNullOrEmpty(Entry.Name) Then
                            IO.Directory.CreateDirectory(Full)
                        Else
                            Dim Parent As String = IO.Path.GetDirectoryName(Full)
                            If Not String.IsNullOrEmpty(Parent) Then IO.Directory.CreateDirectory(Parent)
                            Entry.ExtractToFile(Full, True)
                        End If
                    Next
                End Using
            End Using
        End Using
    End Sub

End Module