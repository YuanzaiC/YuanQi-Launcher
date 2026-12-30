Imports System.Security.Cryptography
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

''' <summary>
''' 隐藏入口：在「关于」页连续点击作者头像 10 次，输入密码，正确后启用
''' 「设置 · 高级」里的微软登录客户端 ID、CurseForge API Key 与微软翻译 API Key。
''' <para/>内置值在源码里以密文保存；启用后只写入当前 Windows 用户可解密的独立凭据文件，
''' 不会再把这些值写进 Setup.ini，也不会在设置页显示任何字符。
''' </summary>
Public Module ModHiddenSetup

    ''' <summary>需要连续点击作者头像的次数。</summary>
    Public Const ClicksNeeded As Integer = 10
    ''' <summary>两次点击间隔超过这个时间（毫秒）就重新计数，避免「今天点几下、明天点几下」也能凑齐。</summary>
    Private Const ClickGapMs As Integer = 3000

    '---- 密文（DES CBC，密钥由下面这个种子串派生；改种子必须重新生成密文）----
    Private Const CipherSeed As String = "YQL-Hidden-2.15.4.0"
    ''' <summary>激活密码。</summary>
    Private Const PasswordCipher As String = "vRggGIad7uA31/9OrMC18Q=="
    ''' <summary>CurseForge API Key。</summary>
    Private Const CurseForgeKeyCipher As String = "HYpZ3nHpZNB68qy4otsfZprWP5saRBTHUGMruU1DOI03QxznoQ30pW4iAubxL+X6Yr1xqoR4Ez2b9gMH+2dW+g=="
    ''' <summary>微软登录用的应用客户端 ID。</summary>
    Private Const MsClientIdCipher As String = "g6BMCueOkWljWzKb78kmgkDmpMEQNmirY6MZPrTdLskEy75YQ7qvpg=="
    ''' <summary>微软翻译 API Key。</summary>
    Private Const TranslatorApiKeyCipher As String = "tU5mkVPdxbdjCX/od3brwDAdUzMDdxN+f4SuW6efLrRzoCsT8Xkd55mGgSxzbTlnI9KNDpil2eQunb32lKsHVVxa6GHkmgfEC5mFOu5EdKC1fvoCMABZAg=="

    Private LastClickTick As Long = 0
    Private ClickCount As Integer = 0
    Private ReadOnly LegacyCheckLock As New Object()
    Private LegacyChecked As Boolean = False
    Private ReadOnly LegacyMigrationMarker As String = Paths.Base & "YQL\HiddenCredentialsMigrationV2.flag"

    ''' <summary>记录一次「点了作者头像」。凑够次数就要求输入密码。</summary>
    Public Sub RegisterAuthorClick()
        Try
            '已经开启过隐藏入口就不再重复弹密码框，避免日常误触头像后被反复打断
            If ModHiddenCredentials.HasAny Then
                ClickCount = 0
                Return
            End If
            Dim Now As Long = GetTimeMs()
            If ClickCount > 0 AndAlso Now - LastClickTick > ClickGapMs Then ClickCount = 0
            LastClickTick = Now
            ClickCount += 1
            If ClickCount < ClicksNeeded Then Return
            ClickCount = 0
            Logger.Trace("隐藏入口：作者头像已连点 " & ClicksNeeded & " 次，等待密码")
            AskPassword()
        Catch ex As Exception
            Logger.Warn(ex, "处理作者头像点击失败")
        End Try
    End Sub

    ''' <summary>要求输入密码；正确就启用隐藏凭据。</summary>
    Private Sub AskPassword()
        Try
            Dim Input As String = MyMsgBoxInput("需要密码", "请输入激活密码。", Nothing, Nothing, "密码", "确定", "取消", IsPassword:=True)
            If Input Is Nothing Then Return '用户取消
            Dim Expected As String = Decode(PasswordCipher)
            If Expected = "" Then
                Hint("内置数据损坏，请联系作者。", HintType.Red)
                Return
            End If
            If Not String.Equals(Input.Trim(), Expected, StringComparison.Ordinal) Then
                Logger.Trace("隐藏入口：密码不正确")
                Hint("密码不正确。", HintType.Red)
                Return
            End If
            ApplyKeys()
        Catch ex As Exception
            Logger.Warn(ex, "隐藏入口校验失败")
        End Try
    End Sub

    ''' <summary>把三项凭据写入同一个独立加密文件，并让已经打开的「高级」页立刻切换为隐藏状态。</summary>
    Private Sub ApplyKeys()
        Dim Api As String = Decode(CurseForgeKeyCipher)
        Dim MsId As String = Decode(MsClientIdCipher)
        Dim TranslatorApi As String = Decode(TranslatorApiKeyCipher)
        If Api = "" OrElse MsId = "" OrElse TranslatorApi = "" Then
            Hint("内置数据损坏，未能启用。", HintType.Red)
            Return
        End If
        If Not ModHiddenCredentials.SaveHiddenCredentials(MsId, Api, TranslatorApi) Then
            Hint("凭据加密保存失败，请检查启动器目录是否可写。", HintType.Red)
            Return
        End If
        RemoveLegacyCredentialsFromSettings()
        ModHiddenCredentials.RemoveLegacyTranslatorCredentialFile()
        Try
            RunInUi(
            Sub()
                If FrmSetupAdvanced IsNot Nothing Then FrmSetupAdvanced.Reload()
            End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "刷新高级设置页失败")
        End Try
        Logger.Trace("隐藏入口：已启用统一加密凭据")
        Hint("已开启开发者信任模式", HintType.Green)
    End Sub

    ''' <summary>
    ''' 兼容旧版本：把旧版明文设置或缺少翻译 Key 的隐藏凭据自动迁移到统一加密文件，
    ''' 并删除旧翻译密钥文件，避免同一份 Key 出现两套存储。
    ''' </summary>
    Friend Sub MigrateLegacyCredentialsIfNeeded()
        SyncLock LegacyCheckLock
            If LegacyChecked Then Return
            LegacyChecked = True
            If FileUtils.Exists(LegacyMigrationMarker) Then Return
            Try
                If ModHiddenCredentials.HasAny Then
                    If Not ModHiddenCredentials.HasTranslatorApiKey Then
                        Dim TranslatorApiForUpgrade As String = Decode(TranslatorApiKeyCipher)
                        Dim ExistingMsId As String = ModHiddenCredentials.HiddenOAuthClientId
                        Dim ExistingApi As String = ModHiddenCredentials.HiddenCurseForgeApiKey
                        If TranslatorApiForUpgrade = "" OrElse ExistingMsId = "" OrElse ExistingApi = "" Then Return
                        If Not ModHiddenCredentials.SaveHiddenCredentials(ExistingMsId, ExistingApi, TranslatorApiForUpgrade) Then Return
                    End If
                    RemoveLegacyCredentialsFromSettings()
                    ModHiddenCredentials.RemoveLegacyTranslatorCredentialFile()
                    MarkLegacyCredentialsChecked()
                    Return
                End If

                Dim MsId As String = Decode(MsClientIdCipher)
                Dim Api As String = Decode(CurseForgeKeyCipher)
                Dim TranslatorApi As String = Decode(TranslatorApiKeyCipher)
                If MsId = "" OrElse Api = "" OrElse TranslatorApi = "" Then Return

                Dim OldMsId As String = Settings.Get(Of String)("LaunchOAuthClientId")
                Dim OldApi As String = Settings.Get(Of String)("ToolCurseForgeApiKey")
                If String.IsNullOrWhiteSpace(OldMsId) OrElse String.IsNullOrWhiteSpace(OldApi) OrElse
                   Not String.Equals(OldMsId.Trim(), MsId, StringComparison.Ordinal) OrElse
                   Not String.Equals(OldApi.Trim(), Api, StringComparison.Ordinal) Then
                    MarkLegacyCredentialsChecked()
                    Return
                End If

                If ModHiddenCredentials.SaveHiddenCredentials(MsId, Api, TranslatorApi) Then
                    RemoveLegacyCredentialsFromSettings()
                    ModHiddenCredentials.RemoveLegacyTranslatorCredentialFile()
                    Logger.Trace("隐藏入口：旧明文凭据已迁移到统一加密文件")
                    MarkLegacyCredentialsChecked()
                End If
            Catch ex As Exception
                Logger.Warn(ex, "迁移隐藏凭据失败")
            End Try
        End SyncLock
    End Sub

    Private Sub MarkLegacyCredentialsChecked()
        Try
            FileUtils.Write(LegacyMigrationMarker, "2")
        Catch ex As Exception
            Logger.Warn(ex, "写入隐藏凭据迁移完成标记失败")
        End Try
    End Sub

    ''' <summary>清除旧版本或手工设置中可能残留的三项凭据，并同步清空设置缓存。</summary>
    Friend Sub RemoveLegacyCredentialsFromSettings()
        RemoveLegacySetting("LaunchOAuthClientId")
        RemoveLegacySetting("ToolCurseForgeApiKey")
        RemoveLegacySetting("ToolTranslatorApiKey")
    End Sub

    Private Sub RemoveLegacySetting(Key As String)
        Try
            Settings.Reset(Key)
            'Reset 在缓存已经是默认值时会提前返回，所以再无条件删除一次文件中的键。
            DeleteIniKey("Setup", Key)
        Catch ex As Exception
            Logger.Warn(ex, "清理旧凭据设置失败")
        End Try
    End Sub

    ''' <summary>解密一段内置密文；失败返回空串（不抛异常、不写日志内容）。</summary>
    Private Function Decode(Cipher As String) As String
        Try
            If String.IsNullOrWhiteSpace(Cipher) Then Return ""
            Return Settings.DesDecrypt(Cipher, CipherSeed)
        Catch ex As Exception
            Logger.Warn(ex, "解析内置密文失败")
            Return ""
        End Try
    End Function

End Module

''' <summary>
''' 隐藏入口专用的凭据存储。
''' <para/>使用 Windows DPAPI 的 CurrentUser 范围加密，文件复制到其他 Windows 账户或电脑后无法解密。
''' 凭据只保存在内存和加密文件中，不进入普通设置、不写日志，也不会回填到设置页文本框。
''' </summary>
Friend Module ModHiddenCredentials

    Private Const CredentialFileName As String = "HiddenCredentials.dat"
    Private Const PayloadVersion As Integer = 2
    Private Const MinimumReadableVersion As Integer = 1
    Private Const PayloadSource As String = "author-avatar-hidden"

    Private ReadOnly EncryptionEntropy As Byte() = Encoding.UTF8.GetBytes("YQL.HiddenCredentials.v1")
    Private ReadOnly CacheLock As New Object()
    Private CacheLoaded As Boolean = False
    Private CacheData As HiddenCredentialData = HiddenCredentialData.Empty

    Friend ReadOnly Property HiddenOAuthClientId As String
        Get
            Return GetSnapshot().MsClientId
        End Get
    End Property

    Friend ReadOnly Property HiddenCurseForgeApiKey As String
        Get
            Return GetSnapshot().CurseForgeApiKey
        End Get
    End Property

    Friend ReadOnly Property HiddenTranslatorApiKey As String
        Get
            Return GetSnapshot().TranslatorApiKey
        End Get
    End Property

    Friend ReadOnly Property HasOAuthClientId As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(HiddenOAuthClientId)
        End Get
    End Property

    Friend ReadOnly Property HasCurseForgeApiKey As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(HiddenCurseForgeApiKey)
        End Get
    End Property

    Friend ReadOnly Property HasTranslatorApiKey As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(HiddenTranslatorApiKey)
        End Get
    End Property

    Friend ReadOnly Property HasAny As Boolean
        Get
            Dim Data As HiddenCredentialData = GetSnapshot()
            Return Not String.IsNullOrWhiteSpace(Data.MsClientId) OrElse
                   Not String.IsNullOrWhiteSpace(Data.CurseForgeApiKey) OrElse
                   Not String.IsNullOrWhiteSpace(Data.TranslatorApiKey)
        End Get
    End Property

    ''' <summary>保存三项隐藏凭据。只有写入成功后才会更新内存缓存。</summary>
    Friend Function SaveHiddenCredentials(MsClientId As String, CurseForgeApiKey As String, TranslatorApiKey As String) As Boolean
        If String.IsNullOrWhiteSpace(MsClientId) OrElse
           String.IsNullOrWhiteSpace(CurseForgeApiKey) OrElse
           String.IsNullOrWhiteSpace(TranslatorApiKey) Then Return False

        SyncLock CacheLock
            Dim PlainBytes As Byte() = Nothing
            Try
                Dim Payload As New JObject From {
                    {"version", PayloadVersion},
                    {"source", PayloadSource},
                    {"msClientId", MsClientId.Trim()},
                    {"curseForgeApiKey", CurseForgeApiKey.Trim()},
                    {"translatorApiKey", TranslatorApiKey.Trim()}
                }
                PlainBytes = Encoding.UTF8.GetBytes(Payload.ToString(Formatting.None))
                Dim ProtectedBytes As Byte() = ProtectedData.Protect(PlainBytes, EncryptionEntropy, DataProtectionScope.CurrentUser)
                DirectoryUtils.Create(Paths.Base & "YQL\")
                IO.File.WriteAllText(CredentialPath, Convert.ToBase64String(ProtectedBytes), Encoding.ASCII)
                Try
                    IO.File.SetAttributes(CredentialPath, IO.File.GetAttributes(CredentialPath) Or IO.FileAttributes.Hidden)
                Catch
                    '隐藏文件属性只是减少误触，真正的保护由 DPAPI 完成。
                End Try
                CacheData = New HiddenCredentialData(MsClientId.Trim(), CurseForgeApiKey.Trim(), TranslatorApiKey.Trim())
                CacheLoaded = True
                Return True
            Catch ex As Exception
                Logger.Warn(ex, "保存隐藏凭据失败")
                Return False
            Finally
                If PlainBytes IsNot Nothing Then Array.Clear(PlainBytes, 0, PlainBytes.Length)
            End Try
        End SyncLock
    End Function

    ''' <summary>删除早期版本单独保存翻译密钥的文件；密钥已统一进入 HiddenCredentials.dat。</summary>
    Friend Sub RemoveLegacyTranslatorCredentialFile()
        Try
            Dim LegacyPath As String = Paths.Base & "YQL\TranslatorCredentials.dat"
            If FileUtils.Exists(LegacyPath) Then IO.File.Delete(LegacyPath)
        Catch ex As Exception
            Logger.Warn(ex, "清理旧翻译密钥文件失败")
        End Try
    End Sub

    Private ReadOnly Property CredentialPath As String
        Get
            Return Paths.Base & "YQL\" & CredentialFileName
        End Get
    End Property

    Private Function GetSnapshot() As HiddenCredentialData
        SyncLock CacheLock
            If Not CacheLoaded Then LoadFromDisk()
            Return CacheData
        End SyncLock
    End Function

    Private Sub LoadFromDisk()
        CacheLoaded = True
        CacheData = HiddenCredentialData.Empty
        Dim PlainBytes As Byte() = Nothing
        Try
            If Not FileUtils.Exists(CredentialPath) Then Return
            Dim Encoded As String = FileUtils.ReadAsString(CredentialPath, Encoding.ASCII).Trim()
            If Encoded = "" Then Return
            Dim ProtectedBytes As Byte() = Convert.FromBase64String(Encoded)
            PlainBytes = ProtectedData.Unprotect(ProtectedBytes, EncryptionEntropy, DataProtectionScope.CurrentUser)
            Dim Payload As JObject = JObject.Parse(Encoding.UTF8.GetString(PlainBytes))
            Dim Version As Integer
            If Not Integer.TryParse(Convert.ToString(Payload("version")), Version) Then Return
            If Version < MinimumReadableVersion OrElse Version > PayloadVersion Then Return
            If Not String.Equals(Convert.ToString(Payload("source")), PayloadSource, StringComparison.Ordinal) Then Return
            Dim MsClientId As String = Convert.ToString(Payload("msClientId"))
            Dim CurseForgeApiKey As String = Convert.ToString(Payload("curseForgeApiKey"))
            If String.IsNullOrWhiteSpace(MsClientId) OrElse String.IsNullOrWhiteSpace(CurseForgeApiKey) Then Return
            Dim TranslatorApiKey As String = If(Version >= 2, Convert.ToString(Payload("translatorApiKey")), "")
            CacheData = New HiddenCredentialData(MsClientId.Trim(), CurseForgeApiKey.Trim(), If(TranslatorApiKey, "").Trim())
        Catch ex As Exception
            '损坏、来自其他 Windows 用户或旧格式的凭据一律当作未配置，不输出任何凭据内容。
            Logger.Warn(ex, "读取隐藏凭据失败")
        Finally
            If PlainBytes IsNot Nothing Then Array.Clear(PlainBytes, 0, PlainBytes.Length)
        End Try
    End Sub

    Friend NotInheritable Class HiddenCredentialData
        Friend ReadOnly MsClientId As String
        Friend ReadOnly CurseForgeApiKey As String
        Friend ReadOnly TranslatorApiKey As String

        Friend Sub New(MsClientId As String, CurseForgeApiKey As String, TranslatorApiKey As String)
            Me.MsClientId = MsClientId
            Me.CurseForgeApiKey = CurseForgeApiKey
            Me.TranslatorApiKey = TranslatorApiKey
        End Sub

        Friend Shared ReadOnly Empty As New HiddenCredentialData("", "", "")
    End Class

End Module
