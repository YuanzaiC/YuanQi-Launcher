Imports System.IO.Compression
Imports System.IO.Compression.FileSystem
Imports System.Net.Http
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

''' <summary>
''' 工具箱 · 模组翻译：读取模组语言文件，优先复用已有中文，再调用微软 / AI 翻译补全，
''' 统一写入当前实例的「缘启模组翻译.zip」资源包，并在游戏未运行时自动启用。
''' </summary>
Public Module ModTranslate

    Public Const PackName As String = "缘启模组翻译.zip"

    Public Const StateWaiting As Integer = 0
    Public Const StateRunning As Integer = 1
    Public Const StateDone As Integer = 2
    Public Const StateFailed As Integer = 3
    Public Const StateCanceled As Integer = 4

    Public Const LogInfo As Integer = 0
    Public Const LogSuccess As Integer = 1
    Public Const LogWarn As Integer = 2
    Public Const LogError As Integer = 3

    Private Const MsTranslateEndpoint As String = "https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&from=en&to=zh-Hans"
    Private Const BatchMaxItems As Integer = 20
    Private Const BatchMaxChars As Integer = 2200
    Private Const CfpaPackTtlHours As Double = 24.0
    Private Const CfpaMaxDownloadBytes As Long = 64L * 1024 * 1024

    Private Class CfpaSourceInfo
        Public ReadOnly Name As String
        Public ReadOnly Root As String

        Public Sub New(Name As String, Root As String)
            Me.Name = Name
            Me.Root = If(Root.EndsWith("/"), Root, Root & "/")
        End Sub
    End Class

    Private ReadOnly CfpaSources As CfpaSourceInfo() = {
        New CfpaSourceInfo("CFPA 镜像", "http://downloader1.meitangdehulu.com:22943/"),
        New CfpaSourceInfo("BMCL 镜像", "https://bmclapi2.bangbang93.com/mirrors/i18n-update-mod/"),
        New CfpaSourceInfo("GitHub", "https://github.com/CFPAOrg/Minecraft-Mod-Language-Package/releases/download/autobuild/")
    }

    Private Class CfpaPackHandle
        Implements IDisposable

        Public ReadOnly PackVersion As String
        Private _Zip As ZipArchive
        Private ReadOnly _ZhEntryIndex As Dictionary(Of String, String)
        Private ReadOnly _LangCache As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)

        Public Sub New(PackVersion As String, Zip As ZipArchive)
            Me.PackVersion = PackVersion
            _Zip = Zip
            _ZhEntryIndex = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            For Each Entry In Zip.Entries
                If Entry.FullName.EndsWith("/") Then Continue For
                Dim Path = Entry.FullName.Replace("\"c, "/"c)
                Dim Parts = Path.Split("/"c)
                If Parts.Length <> 4 OrElse Not Parts(0).Equals("assets", StringComparison.OrdinalIgnoreCase) OrElse
                   Not Parts(2).Equals("lang", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim FileLower = Parts(3).ToLowerInvariant()
                If FileLower = "zh_cn.json" OrElse FileLower = "zh_cn.lang" Then
                    _ZhEntryIndex(Path.ToLowerInvariant()) = Path
                End If
            Next
        End Sub

        Public Function GetLanguage(NsName As String) As Dictionary(Of String, String)
            Dim CacheKey = NsName.ToLowerInvariant()
            Dim Cached As Dictionary(Of String, String) = Nothing
            If _LangCache.TryGetValue(CacheKey, Cached) Then Return Cached
            Dim Result As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each Ext In {"zh_cn.json", "zh_cn.lang"}
                Dim Key = "assets/" & CacheKey & "/lang/" & Ext
                Dim RealPath As String = Nothing
                If Not _ZhEntryIndex.TryGetValue(Key, RealPath) Then Continue For
                Dim Entry = FindZipEntryIgnoreCase(_Zip, RealPath)
                If Entry Is Nothing Then Continue For
                Dim Text = ReadZipText(Entry)
                Dim Dict = If(Ext.EndsWith(".json", StringComparison.OrdinalIgnoreCase), ParseLangJson(Text), ParseLangText(Text))
                MergeMissing(Result, Dict)
                Exit For
            Next
            _LangCache(CacheKey) = Result
            Return Result
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Try
                If _Zip IsNot Nothing Then _Zip.Dispose()
            Catch
            End Try
            _Zip = Nothing
        End Sub
    End Class

    Private ReadOnly PlaceholderRegex As New Regex(
        "§[0-9a-fk-orA-FK-OR]|%(?:\d+\$)?[-+# 0,(]*\d*(?:\.\d+)?[a-zA-Z%]|\$\{[^}]+\}|\$\([^)]*\)|\{[0-9A-Za-z_]+\}|\\[nrt]|&[0-9a-fk-orA-FK-OR]|</?[A-Za-z][^<>]{0,20}>",
        RegexOptions.Compiled)
    Private ReadOnly CjkRegex As New Regex("[\u4e00-\u9fff]", RegexOptions.Compiled)
    Private ReadOnly LetterRegex As New Regex("[A-Za-z]", RegexOptions.Compiled)

    Private ReadOnly _StateLock As New Object()
    Private _Running As Boolean
    Private _JobCts As CancellationTokenSource
    Private ReadOnly _FileCts As New Dictionary(Of String, CancellationTokenSource)(StringComparer.OrdinalIgnoreCase)
    Private _FileStates As New Dictionary(Of String, ModTranslateFileState)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _Queue As New List(Of String)()
    Private _ActiveFile As String = ""
    Private ReadOnly _PackLock As New Object()
    Private ReadOnly _LogLock As New Object()
    Private _LogHistory As New List(Of ModTranslateLogEntry)

    Private Class RawInspectEntry
        Public Length As Long
        Public WriteTicks As Long
        Public Info As ModTranslateFileInfo
    End Class
    Private Class PackLanguageIndexSnapshot
        Public Key As String = ""
        Public Index As Dictionary(Of String, Dictionary(Of String, String))
    End Class
    Private ReadOnly _InspectCacheLock As New Object()
    Private ReadOnly _InspectCache As New Dictionary(Of String, RawInspectEntry)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _PackLanguageIndexLock As New Object()
    Private _PackLanguageIndexSnapshot As PackLanguageIndexSnapshot
    Private _PackLanguageIndexVersion As Long

    Private Class PackExclusionState
        Public Excluded As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Public Entries As New Dictionary(Of String, Byte())(StringComparer.OrdinalIgnoreCase)
    End Class

    Public Event LogAdded(Line As String, Level As Integer)
    Public Event FileStateChanged(FilePath As String, State As Integer, Detail As String)
    Public Event JobRunningChanged(Running As Boolean)

#Region "对外数据与状态"

    Public Class ModTranslateLogEntry
        Public ReadOnly TimeText As String
        Public ReadOnly Message As String
        Public ReadOnly Level As Integer

        Public Sub New(TimeText As String, Message As String, Level As Integer)
            Me.TimeText = TimeText
            Me.Message = Message
            Me.Level = Level
        End Sub

        Public ReadOnly Property DisplayText As String
            Get
                Return "[" & TimeText & "] " & Message
            End Get
        End Property
    End Class

    Public Class ModTranslateFileState
        Public State As Integer
        Public Detail As String
    End Class

    Public Class ModTranslatePackMod
        Public FilePath As String = ""
        Public DisplayName As String = ""
        Public FileName As String = ""
        Public Included As Boolean = True
        Public Keys As Integer
        Public TotalKeys As Integer
    End Class

    Public Class ModTranslateNamespaceInfo
        Public NsName As String = ""
        ''' <summary>0 = 现代 JSON，1 = 旧版 .lang。</summary>
        Public Kind As Integer
        Public English As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Existing As New Dictionary(Of String, String)(StringComparer.Ordinal)
    End Class

    Public Class ModTranslateFileInfo
        Public FilePath As String = ""
        Public FileName As String = ""
        Public DisplayName As String = ""
        Public IsExternal As Boolean
        Public Namespaces As New List(Of ModTranslateNamespaceInfo)
        Public HasEnglishFile As Boolean
        Public TotalKeys As Integer
        Public OwnCoveredKeys As Integer
        Public PackOnlyKeys As Integer
        Public PackCoveredKeys As Integer
        Public PackEntryKeys As Integer
        Public PendingKeys As Integer
        Public ErrorText As String = ""

        Public ReadOnly Property IsMissingLanguage As Boolean
            Get
                Return String.IsNullOrEmpty(ErrorText) AndAlso Not HasEnglishFile
            End Get
        End Property

        Public ReadOnly Property IsOwnComplete As Boolean
            Get
                Return String.IsNullOrEmpty(ErrorText) AndAlso HasEnglishFile AndAlso TotalKeys > 0 AndAlso OwnCoveredKeys >= TotalKeys
            End Get
        End Property

        Public ReadOnly Property IsPackComplete As Boolean
            Get
                Return String.IsNullOrEmpty(ErrorText) AndAlso HasEnglishFile AndAlso TotalKeys > 0 AndAlso PendingKeys <= 0
            End Get
        End Property
    End Class

    Public ReadOnly Property IsRunning As Boolean
        Get
            SyncLock _StateLock
                Return _Running
            End SyncLock
        End Get
    End Property

    Public Function GetFileState(FilePath As String) As ModTranslateFileState
        If String.IsNullOrEmpty(FilePath) Then Return Nothing
        SyncLock _StateLock
            Dim St As ModTranslateFileState = Nothing
            If _FileStates.TryGetValue(FilePath, St) Then
                Return New ModTranslateFileState With {.State = St.State, .Detail = St.Detail}
            End If
        End SyncLock
        Return Nothing
    End Function

    Public Function GetLogHistory() As List(Of ModTranslateLogEntry)
        SyncLock _LogLock
            Return New List(Of ModTranslateLogEntry)(_LogHistory)
        End SyncLock
    End Function

    Public Sub ClearLogHistory()
        SyncLock _LogLock
            _LogHistory.Clear()
        End SyncLock
    End Sub

    Public Sub ClearFinishedFileStates()
        SyncLock _StateLock
            If _Running Then Return
            _FileStates.Clear()
        End SyncLock
    End Sub

    ''' <summary>取得某个模组在当前等待队列中的位置（从 1 开始）；0 表示不在队列中。</summary>
    Public Function GetQueuePosition(FilePath As String) As Integer
        Dim Full = NormalizeFullPath(FilePath)
        SyncLock _StateLock
            For i = 0 To _Queue.Count - 1
                If String.Equals(_Queue(i), Full, StringComparison.OrdinalIgnoreCase) Then Return i + 1
            Next
        End SyncLock
        Return 0
    End Function

    ''' <summary>当前等待翻译的文件列表（按顺序）。</summary>
    Public Function GetQueuedFiles() As List(Of String)
        SyncLock _StateLock
            Return New List(Of String)(_Queue)
        End SyncLock
    End Function

    ''' <summary>停止全部模组翻译：清空等待队列，并取消整个任务及所有翻译中的文件。</summary>
    Public Sub CancelTranslation()
        Dim JobCts As CancellationTokenSource = Nothing
        Dim Queued As New List(Of String)
        SyncLock _StateLock
            If Not _Running OrElse _JobCts Is Nothing Then Return
            JobCts = _JobCts
            For Each Q In _Queue
                Queued.Add(Q)
                _FileStates(Q) = New ModTranslateFileState With {.State = StateCanceled, .Detail = "已停止"}
            Next
            _Queue.Clear()
        End SyncLock
        Try
            JobCts.Cancel()
        Catch
        End Try
        EmitLog("正在停止全部翻译任务…", LogWarn)
        For Each Q In Queued
            RaiseFileStateEvent(Q, StateCanceled, "已停止")
        Next
    End Sub

    ''' <summary>只停止某一个模组的翻译或等待，不影响同一任务里的其他模组。</summary>
    Public Function CancelFileTranslation(FilePath As String) As Boolean
        If String.IsNullOrWhiteSpace(FilePath) Then Return False
        Dim Full = NormalizeFullPath(FilePath)
        Dim Target As CancellationTokenSource = Nothing
        Dim Mode As Integer = 0 '1 = 从等待队列移出，2 = 取消正在翻译的模组
        SyncLock _StateLock
            If Not _Running Then Return False
            Dim QueueIndex = _Queue.FindIndex(Function(P) String.Equals(P, Full, StringComparison.OrdinalIgnoreCase))
            If QueueIndex >= 0 Then
                _Queue.RemoveAt(QueueIndex)
                Dim QueuedCts As CancellationTokenSource = Nothing
                If _FileCts.TryGetValue(Full, QueuedCts) Then
                    If QueuedCts IsNot Nothing Then
                        Try
                            QueuedCts.Dispose()
                        Catch
                        End Try
                    End If
                    _FileCts.Remove(Full)
                End If
                _FileStates(Full) = New ModTranslateFileState With {.State = StateCanceled, .Detail = "已移出队列"}
                Mode = 1
                '队列里已经没有任何待处理文件，且当前没有在翻的文件时，顺便把任务（例如 CFPA 准备阶段）停下来
                If _Queue.Count = 0 AndAlso String.IsNullOrEmpty(_ActiveFile) AndAlso _JobCts IsNot Nothing Then
                    Target = _JobCts
                End If
            ElseIf String.Equals(_ActiveFile, Full, StringComparison.OrdinalIgnoreCase) Then
                Dim FileCts As CancellationTokenSource = Nothing
                If _FileCts.TryGetValue(Full, FileCts) AndAlso FileCts IsNot Nothing Then
                    Target = FileCts
                Else
                    Target = _JobCts
                End If
                Mode = 2
            Else
                Return False
            End If
        End SyncLock
        If Target IsNot Nothing Then
            Try
                Target.Cancel()
            Catch
            End Try
        End If
        If Mode = 1 Then
            EmitLog("已从等待队列移出：" & IO.Path.GetFileName(Full), LogWarn)
            RaiseFileStateEvent(Full, StateCanceled, "已移出队列")
            Return True
        End If
        If Mode = 2 Then
            EmitLog("正在停止：" & IO.Path.GetFileName(Full), LogWarn)
            Return True
        End If
        Return False
    End Function

    Private Function NormalizeFullPath(FilePath As String) As String
        If String.IsNullOrWhiteSpace(FilePath) Then Return ""
        Try
            Return IO.Path.GetFullPath(FilePath)
        Catch
            Return FilePath
        End Try
    End Function

    Private Sub RaiseFileStateEvent(FilePath As String, State As Integer, Detail As String)
        Try
            RaiseEvent FileStateChanged(FilePath, State, Detail)
        Catch ex As Exception
            Logger.Warn(ex, "通知模组翻译状态失败")
        End Try
    End Sub

    ''' <summary>取得单文件取消令牌；任务级取消也会让所有文件令牌一起取消。</summary>
    Private Function GetFileToken(FilePath As String, JobToken As CancellationToken) As CancellationToken
        SyncLock _StateLock
            Dim Cts As CancellationTokenSource = Nothing
            If _FileCts.TryGetValue(FilePath, Cts) AndAlso Cts IsNot Nothing Then Return Cts.Token
        End SyncLock
        Return JobToken
    End Function

#End Region

#Region "设置读取"

    Public Function GetEngine() As Integer
        Try
            Dim V As Integer = Settings.Get(Of Integer)("ToolModTranslateEngine")
            Return If(V = 1, 1, 0)
        Catch
            Return 0
        End Try
    End Function

    Public Function GetAiUrl() As String
        Try
            Return If(Settings.Get(Of String)("ToolModTranslateAiUrl"), "").Trim()
        Catch
            Return ""
        End Try
    End Function

    Public Function GetAiModel() As String
        Try
            Return If(Settings.Get(Of String)("ToolModTranslateAiModel"), "").Trim()
        Catch
            Return ""
        End Try
    End Function

    Public Function GetAiKey() As String
        Try
            Return If(Settings.Get(Of String)("ToolModTranslateAiKey"), "").Trim()
        Catch
            Return ""
        End Try
    End Function

    Public Function GetAutoEnable() As Boolean
        Try
            Return Settings.Get(Of Boolean)("ToolModTranslateAutoEnable")
        Catch
            Return True
        End Try
    End Function

    Public Function GetCfpaOnline() As Boolean
        Try
            Return Settings.Get(Of Boolean)("ToolModTranslateCfpaOnline")
        Catch
            Return True
        End Try
    End Function

#End Region

#Region "文件扫描"

    Public Function GetModsFolder(Instance As McInstance) As String
        Try
            If Instance Is Nothing Then Return ""
            Return IO.Path.Combine(Instance.PathIndie, "mods")
        Catch
            Return ""
        End Try
    End Function

    Public Function ListModJars(ModsFolder As String) As List(Of String)
        Dim Result As New List(Of String)
        Try
            If String.IsNullOrWhiteSpace(ModsFolder) OrElse Not IO.Directory.Exists(ModsFolder) Then Return Result
            For Each F In IO.Directory.EnumerateFiles(ModsFolder, "*.jar", IO.SearchOption.TopDirectoryOnly)
                If F.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) Then Result.Add(F)
            Next
            Result.Sort(StringComparer.OrdinalIgnoreCase)
        Catch ex As Exception
            Logger.Warn(ex, "读取模组文件夹失败")
        End Try
        Return Result
    End Function

    ''' <summary>读取已生成的统一资源包里的中文词条，供列表判断“是否已完成”。
    ''' 被临时移出资源包的模组，其译文保存在 PackState 备份里，这里一并算作可用译文，避免主列表又变回“待翻译”。
    ''' 画面上每次刷新都会调用这里，资源包没变化时直接复用上次解析结果，避免大型整合包反复解压。</summary>
    Public Function LoadPackLanguageIndex(PackPath As String) As Dictionary(Of String, Dictionary(Of String, String))
        Dim Key As String = BuildPackLanguageIndexKey(PackPath)
        SyncLock _PackLanguageIndexLock
            If _PackLanguageIndexSnapshot IsNot Nothing AndAlso _PackLanguageIndexSnapshot.Key = Key Then
                Return _PackLanguageIndexSnapshot.Index
            End If
        End SyncLock

        Dim Index = LoadPackLanguageIndexCore(PackPath)
        SyncLock _PackLanguageIndexLock
            _PackLanguageIndexSnapshot = New PackLanguageIndexSnapshot With {.Key = Key, .Index = Index}
        End SyncLock
        Return Index
    End Function

    Private Function BuildPackLanguageIndexKey(PackPath As String) As String
        Dim Ver As Long
        SyncLock _PackLanguageIndexLock
            Ver = _PackLanguageIndexVersion
        End SyncLock
        If String.IsNullOrWhiteSpace(PackPath) Then Return "v" & Ver.ToString()
        Dim PackStamp = "-"
        Try
            If IO.File.Exists(PackPath) Then
                Dim Fi As New IO.FileInfo(PackPath)
                PackStamp = Fi.Length.ToString() & ":" & Fi.LastWriteTimeUtc.Ticks.ToString()
            End If
        Catch
        End Try
        Dim StateStamp = "-"
        Try
            Dim P = GetPackStateFilePath(PackPath)
            If IO.File.Exists(P) Then
                Dim Fi As New IO.FileInfo(P)
                StateStamp = Fi.Length.ToString() & ":" & Fi.LastWriteTimeUtc.Ticks.ToString()
            End If
        Catch
        End Try
        Return "v" & Ver.ToString() & "|" & PackPath.ToLowerInvariant() & "|" & PackStamp & "|" & StateStamp
    End Function

    Private Function LoadPackLanguageIndexCore(PackPath As String) As Dictionary(Of String, Dictionary(Of String, String))
        Dim Index As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)
        Try
            If String.IsNullOrWhiteSpace(PackPath) Then Return Index
            SyncLock _PackLock
                If IO.File.Exists(PackPath) Then
                    Using Zip As ZipArchive = ZipFile.OpenRead(PackPath)
                        For Each Entry In Zip.Entries
                            Dim Path = Entry.FullName.Replace("\"c, "/"c)
                            Dim Parts = Path.Split("/"c)
                            If Parts.Length <> 4 OrElse Not Parts(0).Equals("assets", StringComparison.OrdinalIgnoreCase) OrElse
                               Not Parts(2).Equals("lang", StringComparison.OrdinalIgnoreCase) Then Continue For
                            Dim FileNameLower = Parts(3).ToLowerInvariant()
                            If FileNameLower <> "zh_cn.json" AndAlso FileNameLower <> "zh_cn.lang" Then Continue For
                            MergeLangTextIntoIndex(Index, Parts(1), FileNameLower.EndsWith(".json"), ReadZipText(Entry))
                        Next
                    End Using
                End If
                Dim State = LoadPackStateNoLock(PackPath)
                For Each Pair In State.Entries
                    Dim Path = Pair.Key.Replace("\"c, "/"c)
                    Dim Parts = Path.Split("/"c)
                    If Parts.Length <> 4 OrElse Not Parts(0).Equals("assets", StringComparison.OrdinalIgnoreCase) OrElse
                       Not Parts(2).Equals("lang", StringComparison.OrdinalIgnoreCase) Then Continue For
                    Dim FileNameLower = Parts(3).ToLowerInvariant()
                    If FileNameLower <> "zh_cn.json" AndAlso FileNameLower <> "zh_cn.lang" Then Continue For
                    MergeLangTextIntoIndex(Index, Parts(1), FileNameLower.EndsWith(".json"), Encoding.UTF8.GetString(Pair.Value))
                Next
            End SyncLock
        Catch ex As Exception
            Logger.Warn(ex, "读取已生成翻译资源包失败")
        End Try
        Return Index
    End Function

    Private Sub MergeLangTextIntoIndex(Index As Dictionary(Of String, Dictionary(Of String, String)),
                                       NsName As String, IsJson As Boolean, Text As String)
        If String.IsNullOrWhiteSpace(Text) Then Return
        Dim Parsed = If(IsJson, ParseLangJson(Text), ParseLangText(Text))
        If Parsed.Count = 0 Then Return
        Dim Existing As Dictionary(Of String, String) = Nothing
        If Not Index.TryGetValue(NsName, Existing) Then
            Existing = New Dictionary(Of String, String)(StringComparer.Ordinal)
            Index(NsName) = Existing
        End If
        For Each Kv In Parsed
            If Not String.IsNullOrWhiteSpace(Kv.Value) AndAlso Not Existing.ContainsKey(Kv.Key) Then Existing(Kv.Key) = Kv.Value
        Next
    End Sub

    Public Function InspectModFile(FilePath As String, Optional PackIndex As Dictionary(Of String, Dictionary(Of String, String)) = Nothing) As ModTranslateFileInfo
        Dim Raw = InspectModFileRaw(FilePath)
        Dim Info As New ModTranslateFileInfo With {
            .FilePath = Raw.FilePath,
            .FileName = Raw.FileName,
            .DisplayName = Raw.DisplayName,
            .HasEnglishFile = Raw.HasEnglishFile,
            .TotalKeys = Raw.TotalKeys,
            .OwnCoveredKeys = Raw.OwnCoveredKeys,
            .Namespaces = Raw.Namespaces,
            .ErrorText = Raw.ErrorText
        }
        If Info.ErrorText = "" Then ApplyPackIndex(Info, PackIndex)
        Return Info
    End Function

    ''' <summary>读取模组 jar 自身的信息（语言文件、自带中文、显示名），并按文件长度与修改时间缓存。
    ''' 资源包变化时只需要重新套用资源包索引，不必再把上百个 jar 重新解压一遍。</summary>
    Private Function InspectModFileRaw(FilePath As String) As ModTranslateFileInfo
        Dim FullPath As String = FilePath
        Try
            FullPath = IO.Path.GetFullPath(FilePath)
        Catch
        End Try
        Dim Length As Long = -1
        Dim WriteTicks As Long = 0
        Try
            Dim Fi As New IO.FileInfo(FullPath)
            If Fi.Exists Then
                Length = Fi.Length
                WriteTicks = Fi.LastWriteTimeUtc.Ticks
            End If
        Catch
        End Try
        If Length >= 0 Then
            SyncLock _InspectCacheLock
                Dim Cached As RawInspectEntry = Nothing
                If _InspectCache.TryGetValue(FullPath, Cached) AndAlso Cached.Length = Length AndAlso Cached.WriteTicks = WriteTicks Then
                    Return Cached.Info
                End If
            End SyncLock
        End If

        Dim Info As New ModTranslateFileInfo With {
            .FilePath = FullPath,
            .FileName = IO.Path.GetFileName(FullPath),
            .DisplayName = IO.Path.GetFileNameWithoutExtension(FullPath)
        }
        Try
            Using Zip As ZipArchive = ZipFile.OpenRead(FullPath)
                Dim LangTexts As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                Dim MetaTexts As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                CollectJarTexts(Zip, LangTexts, MetaTexts, 0)

                Info.DisplayName = ParseDisplayName(MetaTexts, FullPath)

                Dim EnglishMap As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                For Each Pair In LangTexts
                    Dim Parts = Pair.Key.Split("/"c)
                    If Parts.Length <> 4 Then Continue For
                    Dim FileLower = Parts(3).ToLowerInvariant()
                    If FileLower <> "en_us.json" AndAlso FileLower <> "en_us.lang" Then Continue For
                    '同一命名空间同时存在 json 与 lang 时优先 json
                    Dim PrevPath As String = Nothing
                    If EnglishMap.TryGetValue(Parts(1), PrevPath) Then
                        If Not FileLower.EndsWith(".json") Then Continue For
                    End If
                    EnglishMap(Parts(1)) = Pair.Key
                Next
                Info.HasEnglishFile = EnglishMap.Count > 0

                For Each Pair In EnglishMap
                    Dim NsName As String = Pair.Key
                    Dim EnPath = Pair.Value
                    Dim EnLower = IO.Path.GetFileName(EnPath).ToLowerInvariant()
                    Dim NsInfo As New ModTranslateNamespaceInfo With {
                        .NsName = NsName,
                        .Kind = If(EnLower.EndsWith(".json"), 0, 1)
                    }
                    Dim EnText As String = Nothing
                    If Not LangTexts.TryGetValue(EnPath, EnText) Then Continue For
                    NsInfo.English = If(NsInfo.Kind = 0, ParseLangJson(EnText), ParseLangText(EnText))

                    '读取模组自带中文（同样兼容嵌套在 META-INF/jarjar 里的实际模组 jar）
                    Dim ZhText = FindLanguageText(LangTexts, NsName, {"zh_cn.json", "zh_CN.json"})
                    If ZhText IsNot Nothing Then
                        For Each Kv In ParseLangJson(ZhText)
                            If Not String.IsNullOrWhiteSpace(Kv.Value) Then NsInfo.Existing(Kv.Key) = Kv.Value
                        Next
                    Else
                        ZhText = FindLanguageText(LangTexts, NsName, {"zh_CN.lang", "zh_cn.lang"})
                        If ZhText IsNot Nothing Then
                            For Each Kv In ParseLangText(ZhText)
                                If Not String.IsNullOrWhiteSpace(Kv.Value) Then NsInfo.Existing(Kv.Key) = Kv.Value
                            Next
                        End If
                    End If

                    If NsInfo.English.Count > 0 Then Info.Namespaces.Add(NsInfo)
                Next

                For Each NsInfo In Info.Namespaces
                    For Each Kv In NsInfo.English
                        If Not NeedsTranslation(Kv.Value) Then Continue For
                        Info.TotalKeys += 1
                        If HasText(NsInfo.Existing, Kv.Key) Then Info.OwnCoveredKeys += 1
                    Next
                Next
            End Using
        Catch ex As Exception
            Info.ErrorText = ex.Message
        End Try

        If Info.ErrorText = "" AndAlso Length >= 0 Then
            SyncLock _InspectCacheLock
                If _InspectCache.Count > 800 Then _InspectCache.Clear()
                _InspectCache(FullPath) = New RawInspectEntry With {.Length = Length, .WriteTicks = WriteTicks, .Info = Info}
            End SyncLock
        End If
        Return Info
    End Function

    ''' <summary>把当前资源包里的译文覆盖情况套用到模组信息上。</summary>
    Private Sub ApplyPackIndex(Info As ModTranslateFileInfo, PackIndex As Dictionary(Of String, Dictionary(Of String, String)))
        Dim PackEntry As Integer = 0
        Dim PackOnly As Integer = 0
        For Each NsInfo In Info.Namespaces
            Dim PackZh As Dictionary(Of String, String) = Nothing
            If PackIndex IsNot Nothing Then PackIndex.TryGetValue(NsInfo.NsName, PackZh)
            For Each Kv In NsInfo.English
                Dim InPack = PackZh IsNot Nothing AndAlso HasText(PackZh, Kv.Key)
                If InPack Then PackEntry += 1
                If Not NeedsTranslation(Kv.Value) Then Continue For
                If Not HasText(NsInfo.Existing, Kv.Key) AndAlso InPack Then PackOnly += 1
            Next
        Next
        Info.PackEntryKeys = PackEntry
        Info.PackOnlyKeys = PackOnly
        Info.PackCoveredKeys = Info.OwnCoveredKeys + PackOnly
        Info.PendingKeys = Math.Max(0, Info.TotalKeys - Info.PackCoveredKeys)
    End Sub

    ''' <summary>判断条目路径的文件名部分是否正好等于指定文件名（不区分大小写）。</summary>
    Private Function EntryFileNameIs(NormPath As String, FileName As String) As Boolean
        If NormPath.Length < FileName.Length Then Return False
        If Not NormPath.EndsWith(FileName, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim Pos = NormPath.Length - FileName.Length
        Return Pos = 0 OrElse NormPath(Pos - 1) = "/"c
    End Function

    Private Function IsInspectLangFile(FileName As String) As Boolean
        Return FileName.Equals("en_us.json", StringComparison.OrdinalIgnoreCase) OrElse
               FileName.Equals("en_us.lang", StringComparison.OrdinalIgnoreCase) OrElse
               FileName.Equals("zh_cn.json", StringComparison.OrdinalIgnoreCase) OrElse
               FileName.Equals("zh_cn.lang", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' 读取 jar 里的语言文件与模组元数据；NeoForge 的 jarjar / Fabric 的 jars 会把真正的模组内容放进嵌套 jar，
    ''' 这里一并展开（最多两层），否则 Sodium 这类模组的语言文件会被漏掉。
    ''' </summary>
    Private Sub CollectJarTexts(Zip As ZipArchive, LangTexts As Dictionary(Of String, String),
                                MetaTexts As Dictionary(Of String, String), Depth As Integer)
        For Each Entry In Zip.Entries
            Dim RawName = Entry.FullName
            If RawName.Length = 0 OrElse RawName.EndsWith("/"c) Then Continue For
            Dim Name = If(RawName.IndexOf("\"c) >= 0, RawName.Replace("\"c, "/"c), RawName)

            '只有 assets/.../lang/... 才可能是语言文件，避免对每个 class 条目都 Split 分配数组
            If Name.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) Then
                Dim Parts = Name.Split("/"c)
                If Parts.Length = 4 AndAlso Parts(2).Equals("lang", StringComparison.OrdinalIgnoreCase) AndAlso IsInspectLangFile(Parts(3)) Then
                    If Not LangTexts.ContainsKey(Name) Then LangTexts(Name) = ReadZipText(Entry)
                    Continue For
                End If
            End If

            If EntryFileNameIs(Name, "fabric.mod.json") Then
                If Not MetaTexts.ContainsKey("fabric.mod.json") Then MetaTexts("fabric.mod.json") = ReadZipText(Entry)
                Continue For
            End If
            If EntryFileNameIs(Name, "quilt.mod.json") Then
                If Not MetaTexts.ContainsKey("quilt.mod.json") Then MetaTexts("quilt.mod.json") = ReadZipText(Entry)
                Continue For
            End If
            If EntryFileNameIs(Name, "neoforge.mods.toml") Then
                If Not MetaTexts.ContainsKey("neoforge.mods.toml") Then MetaTexts("neoforge.mods.toml") = ReadZipText(Entry)
                Continue For
            End If
            If EntryFileNameIs(Name, "mods.toml") Then
                If Not MetaTexts.ContainsKey("mods.toml") Then MetaTexts("mods.toml") = ReadZipText(Entry)
                Continue For
            End If

            If Depth < 2 AndAlso Name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) AndAlso
               (Name.StartsWith("META-INF/jarjar/", StringComparison.OrdinalIgnoreCase) OrElse
                Name.StartsWith("META-INF/jars/", StringComparison.OrdinalIgnoreCase)) Then
                Try
                    Using S = Entry.Open()
                        Using Ms As New IO.MemoryStream()
                            S.CopyTo(Ms)
                            Ms.Position = 0
                            Using Nested As New ZipArchive(Ms, ZipArchiveMode.Read)
                                CollectJarTexts(Nested, LangTexts, MetaTexts, Depth + 1)
                            End Using
                        End Using
                    End Using
                Catch
                    '嵌套 jar 损坏或格式特殊时忽略，不影响外层其他内容
                End Try
            End If
        Next
    End Sub

    Private Function ParseDisplayName(MetaTexts As Dictionary(Of String, String), FilePath As String) As String
        Try
            Dim Text As String = Nothing
            If MetaTexts.TryGetValue("fabric.mod.json", Text) Then
                Try
                    Dim Obj = TryParseJObject(Text)
                    Dim Name = If(Obj Is Nothing OrElse Obj("name") Is Nothing, "", Obj("name").ToString()).Trim()
                    If Name <> "" Then Return Name
                Catch
                End Try
            End If
            If MetaTexts.TryGetValue("quilt.mod.json", Text) Then
                Try
                    Dim Obj = TryParseJObject(Text)
                    Dim Ql = If(Obj Is Nothing, Nothing, Obj("quilt_loader"))
                    Dim Meta = If(Ql Is Nothing, Nothing, Ql("metadata"))
                    Dim Name = If(Meta Is Nothing, "", Convert.ToString(Meta("name")))
                    If String.IsNullOrWhiteSpace(Name) AndAlso Obj IsNot Nothing Then Name = Convert.ToString(Obj("name"))
                    If Not String.IsNullOrWhiteSpace(Name) Then Return Name.Trim()
                Catch
                End Try
            End If
            For Each MetaName In {"neoforge.mods.toml", "mods.toml"}
                If Not MetaTexts.TryGetValue(MetaName, Text) Then Continue For
                Dim M = Regex.Match(Text, "displayName\s*=\s*(?:""([^""]+)""|'([^']+)')")
                If M.Success Then
                    Dim Name = If(M.Groups(1).Success, M.Groups(1).Value, M.Groups(2).Value).Trim()
                    If Name <> "" AndAlso Not Name.Contains("${") Then Return Name
                End If
            Next
        Catch
        End Try
        Return IO.Path.GetFileNameWithoutExtension(FilePath)
    End Function

    Private Function FindZipEntryIgnoreCase(Zip As ZipArchive, Name As String) As ZipArchiveEntry
        Dim Direct = Zip.GetEntry(Name)
        If Direct IsNot Nothing Then Return Direct
        For Each E In Zip.Entries
            If E.FullName.Replace("\"c, "/"c).Equals(Name, StringComparison.OrdinalIgnoreCase) Then Return E
        Next
        Return Nothing
    End Function

    Private Function FindLanguageText(LangTexts As Dictionary(Of String, String), NsName As String, FileNames As String()) As String
        For Each F In FileNames
            Dim Text As String = Nothing
            If LangTexts.TryGetValue("assets/" & NsName & "/lang/" & F, Text) Then Return Text
        Next
        Return Nothing
    End Function

    Private Function ReadZipText(Entry As ZipArchiveEntry) As String
        Try
            Using S = Entry.Open()
                Using Sr As New StreamReader(S, Encoding.UTF8, True)
                    Return Sr.ReadToEnd()
                End Using
            End Using
        Catch
            Return ""
        End Try
    End Function

#End Region

#Region "语言文件解析"

    Private Function TryParseJObject(Text As String) As JObject
        If String.IsNullOrWhiteSpace(Text) Then Return Nothing
        Dim Cleaned = Text.TrimStart(ChrW(&HFEFF))
        Try
            Return JObject.Parse(Cleaned)
        Catch
            Try
                Using Sr As New IO.StringReader(Cleaned)
                    Using Jr As New JsonTextReader(Sr)
                        Dim LoadSettings As New JsonLoadSettings With {.CommentHandling = CommentHandling.Ignore}
                        Return JObject.Load(Jr, LoadSettings)
                    End Using
                End Using
            Catch
                Try
                    '容错：部分模组语言文件带有尾随逗号
                    Dim Sanitized = Regex.Replace(Cleaned, ",\s*([}\]])", "$1")
                    Return JObject.Parse(Sanitized)
                Catch
                    Return Nothing
                End Try
            End Try
        End Try
    End Function

    Private Function ParseLangJson(Text As String) As Dictionary(Of String, String)
        Dim Result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Dim Obj = TryParseJObject(Text)
        If Obj Is Nothing Then Return Result
        For Each Prop In Obj.Properties
            If Prop.Value IsNot Nothing AndAlso Prop.Value.Type = JTokenType.String Then
                Result(Prop.Name) = Prop.Value.ToString()
            End If
        Next
        Return Result
    End Function

    Private Function ParseLangText(Text As String) As Dictionary(Of String, String)
        Dim Result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        If String.IsNullOrEmpty(Text) Then Return Result
        For Each RawLine In Text.Replace(vbCrLf, vbLf).Split(ChrW(10))
            Dim Line = RawLine.Trim()
            If Line = "" OrElse Line.StartsWith("#") Then Continue For
            Dim Idx = Line.IndexOf("="c)
            If Idx <= 0 Then Continue For
            Dim Key = Line.Substring(0, Idx).Trim()
            Dim Value = Line.Substring(Idx + 1)
            If Key <> "" Then Result(Key) = Value
        Next
        Return Result
    End Function

    Private Function HasText(Dict As Dictionary(Of String, String), Key As String) As Boolean
        If Dict Is Nothing Then Return False
        Dim V As String = Nothing
        Return Dict.TryGetValue(Key, V) AndAlso Not String.IsNullOrWhiteSpace(V)
    End Function

    Public Function NeedsTranslation(Text As String) As Boolean
        If String.IsNullOrWhiteSpace(Text) Then Return False
        If CjkRegex.IsMatch(Text) Then Return False
        If Not LetterRegex.IsMatch(Text) Then Return False
        Dim Stripped = PlaceholderRegex.Replace(Text, "")
        Return LetterRegex.IsMatch(Stripped)
    End Function

#End Region

#Region "翻译任务"

    Public Function StartTranslation(FilePaths As List(Of String), Instance As McInstance) As Boolean
        If FilePaths Is Nothing OrElse FilePaths.Count = 0 Then
            EmitLog("没有可翻译的模组文件。", LogWarn)
            Return False
        End If

        Dim Normalized As New List(Of String)
        Dim Seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each P In FilePaths
            If String.IsNullOrWhiteSpace(P) Then Continue For
            Dim Full As String
            Try
                Full = IO.Path.GetFullPath(P)
            Catch
                Continue For
            End Try
            If IO.File.Exists(Full) AndAlso Seen.Add(Full) Then Normalized.Add(Full)
        Next
        If Normalized.Count = 0 Then
            EmitLog("所选模组文件不存在或无法读取。", LogError)
            Return False
        End If

        Dim AlreadyRunning As Boolean = False
        SyncLock _StateLock
            AlreadyRunning = _Running
        End SyncLock
        If AlreadyRunning Then Return EnqueueTranslationFiles(Normalized)

        Dim Engine As Integer = GetEngine()
        If Engine = 0 Then
            Try
                If String.IsNullOrWhiteSpace(ModSecret.TranslatorApiKey) Then
                    EmitLog("未配置微软翻译 API Key，请先在「设置 - 高级 - 服务凭据」中填写。", LogError)
                    Return False
                End If
            Catch ex As Exception
                EmitLog("读取微软翻译配置失败：" & ex.Message, LogError)
                Return False
            End Try
        Else
            If String.IsNullOrWhiteSpace(GetAiUrl()) OrElse String.IsNullOrWhiteSpace(GetAiModel()) OrElse String.IsNullOrWhiteSpace(GetAiKey()) Then
                EmitLog("AI 翻译配置不完整，请先在「设置 - 工具 - 模组翻译」中填写接口地址、模型名和密钥。", LogError)
                Return False
            End If
        End If

        Dim IndiePath As String = ""
        Dim PackFormat As Integer = 15
        Try
            If Instance IsNot Nothing Then
                IndiePath = If(Instance.PathIndie, "")
                PackFormat = GetResourcePackFormat(Instance)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取当前版本目录失败")
        End Try

        Dim OutputDir As String
        Dim ReuseDir As String
        If Not String.IsNullOrEmpty(IndiePath) Then
            OutputDir = IO.Path.Combine(IndiePath, "resourcepacks")
            ReuseDir = OutputDir
        Else
            Dim FirstDir = IO.Path.GetDirectoryName(Normalized(0))
            OutputDir = FirstDir
            ReuseDir = IO.Path.Combine(FirstDir, "resourcepacks")
        End If
        Dim PackPath = IO.Path.Combine(OutputDir, PackName)
        Dim AutoEnable As Boolean = GetAutoEnable()
        Dim CfpaOnline As Boolean = GetCfpaOnline()
        Dim CfpaVersions As List(Of String) = If(CfpaOnline, GetCfpaPackVersions(Instance), New List(Of String))
        Dim UseFabric As Boolean = IsFabricInstance(Instance)

        Dim JobCts As CancellationTokenSource
        SyncLock _StateLock
            If _Running Then
                '极端情况下（配置校验期间另一个入口已启动任务）改为排队
                JobCts = Nothing
            Else
                _Running = True
                JobCts = New CancellationTokenSource()
                _JobCts = JobCts
                For Each OldCts In _FileCts.Values
                    Try
                        OldCts.Dispose()
                    Catch
                    End Try
                Next
                _FileCts.Clear()
                _Queue.Clear()
                _ActiveFile = ""
                For Each F In Normalized
                    _Queue.Add(F)
                    _FileCts(F) = CancellationTokenSource.CreateLinkedTokenSource(JobCts.Token)
                    _FileStates(F) = New ModTranslateFileState With {.State = StateWaiting, .Detail = "等待中"}
                Next
            End If
        End SyncLock
        If JobCts Is Nothing Then Return EnqueueTranslationFiles(Normalized)

        EmitLog("开始模组翻译任务，共 " & Normalized.Count & " 个文件。", LogInfo)
        EmitLog("翻译通道：" & If(Engine = 0, "微软翻译", "AI 翻译") & " + 复用已有译文" & If(CfpaOnline, " + CFPA 联网匹配", ""), LogInfo)
        If CfpaOnline Then
            If CfpaVersions.Count > 0 Then
                EmitLog("CFPA 联网匹配将使用汉化包：" & String.Join("、", CfpaVersions) & "。", LogInfo)
            Else
                EmitLog("未识别到当前版本的 CFPA 汉化包映射，本次跳过联网匹配。", LogWarn)
            End If
        End If
        EmitLog("输出资源包：" & PackPath, LogInfo)
        If String.IsNullOrEmpty(IndiePath) Then
            EmitLog("当前未选择游戏版本：资源包会保存在模组文件旁，无法自动写入 options.txt。", LogWarn)
        End If

        Try
            RaiseEvent JobRunningChanged(True)
        Catch ex As Exception
            Logger.Warn(ex, "通知模组翻译任务开始失败")
        End Try
        Task.Run(
            Sub()
                RunTranslationJob(PackPath, OutputDir, ReuseDir, IndiePath, PackFormat, AutoEnable, Engine,
                                  CfpaOnline, CfpaVersions, UseFabric, JobCts)
            End Sub)
        Return True
    End Function

    ''' <summary>任务正在进行时，把新选的模组追加到等待队列末尾。</summary>
    Private Function EnqueueTranslationFiles(Normalized As List(Of String)) As Boolean
        Dim Added As New List(Of String)
        SyncLock _StateLock
            If Not _Running Then Return False
            For Each Full In Normalized
                If String.Equals(_ActiveFile, Full, StringComparison.OrdinalIgnoreCase) Then Continue For
                If _Queue.Any(Function(Q) String.Equals(Q, Full, StringComparison.OrdinalIgnoreCase)) Then Continue For
                _Queue.Add(Full)
                If _JobCts IsNot Nothing Then _FileCts(Full) = CancellationTokenSource.CreateLinkedTokenSource(_JobCts.Token)
                _FileStates(Full) = New ModTranslateFileState With {.State = StateWaiting, .Detail = "等待中"}
                Added.Add(Full)
            Next
        End SyncLock
        If Added.Count = 0 Then
            EmitLog("所选模组已经在等待或翻译中。", LogWarn)
            Return False
        End If
        For Each Full In Added
            Dim Pos = GetQueuePosition(Full)
            EmitLog("已加入等待队列：" & IO.Path.GetFileName(Full) & "（第 " & Pos & " 位）", LogInfo)
            RaiseFileStateEvent(Full, StateWaiting, "等待中")
        Next
        Return True
    End Function

    Private Sub RunTranslationJob(PackPath As String, OutputDir As String,
                                  ReuseDir As String, IndiePath As String, PackFormat As Integer,
                                  AutoEnable As Boolean, Engine As Integer,
                                  CfpaOnline As Boolean, CfpaVersions As List(Of String), UseFabric As Boolean,
                                  JobCts As CancellationTokenSource)
        Dim WasCanceled As Boolean = False
        Dim JobFinished As Boolean = False
        Dim CfpaPacks As New List(Of CfpaPackHandle)
        Dim JobToken As CancellationToken = JobCts.Token
        Try
            IO.Directory.CreateDirectory(OutputDir)
            Dim PackFiles = LoadExistingPackFiles(PackPath)
            '把之前被排除、暂存在备份里的译文也并入复用字典：只用于本模组复用旧译文，不会被误写回资源包
            SyncLock _PackLock
                Dim BackupState = LoadPackStateNoLock(PackPath)
                For Each Kv In BackupState.Entries
                    If Not PackFiles.ContainsKey(Kv.Key) Then PackFiles(Kv.Key) = Kv.Value
                Next
            End SyncLock
            Dim Cache = LoadCache()
            Dim ReusePacks = EnumerateReusePacks(ReuseDir, PackPath)

            If CfpaOnline AndAlso CfpaVersions IsNot Nothing AndAlso CfpaVersions.Count > 0 Then
                Try
                    EmitLog("正在准备 CFPA 联网汉化包…", LogInfo)
                    For Each PackVersion In CfpaVersions
                        JobToken.ThrowIfCancellationRequested()
                        Dim CfpaPath = EnsureCfpaPack(PackVersion, UseFabric, JobToken)
                        If CfpaPath Is Nothing Then Continue For
                        Try
                            CfpaPacks.Add(New CfpaPackHandle(PackVersion, ZipFile.OpenRead(CfpaPath)))
                        Catch ex As Exception
                            Logger.Warn(ex, "打开 CFPA 汉化包失败：" & PackVersion)
                            EmitLog("CFPA 汉化包 " & PackVersion & "：缓存文件无法读取，已跳过。", LogWarn)
                            Try
                                IO.File.Delete(CfpaPath)
                            Catch
                            End Try
                        End Try
                    Next
                    If CfpaPacks.Count = 0 Then
                        EmitLog("CFPA 联网汉化包暂不可用，将继续使用本地译文与翻译接口。", LogWarn)
                    End If
                Catch ex As OperationCanceledException
                    WasCanceled = True
                    EmitLog("已停止：正在准备 CFPA 联网汉化包。", LogWarn)
                End Try
            End If

            Do
                '逐个取出等待队列里的模组处理；处理过程中新点的“翻译”会继续追加到队列
                Do
                    If JobToken.IsCancellationRequested Then
                        WasCanceled = True
                        Exit Do
                    End If
                    Dim FilePath As String = Nothing
                    SyncLock _StateLock
                        If _Queue.Count > 0 Then
                            FilePath = _Queue(0)
                            _Queue.RemoveAt(0)
                            _ActiveFile = FilePath
                        End If
                    End SyncLock
                    If FilePath Is Nothing Then Exit Do

                    Dim FileName = IO.Path.GetFileName(FilePath)
                    Dim FileToken As CancellationToken = GetFileToken(FilePath, JobToken)
                    If FileToken.IsCancellationRequested Then
                        SetFileState(FilePath, StateCanceled, "已停止")
                        EmitLog("已停止：" & FileName, LogWarn)
                        ClearActiveFile(FilePath)
                        Continue Do
                    End If

                    SetFileState(FilePath, StateRunning, "读取中…")
                    EmitLog("开始处理：" & FileName, LogInfo)
                    Try
                        Dim Info = InspectModFile(FilePath)
                        If JobToken.IsCancellationRequested Then WasCanceled = True : Throw New OperationCanceledException(JobToken)
                        If FileToken.IsCancellationRequested Then Throw New OperationCanceledException(FileToken)
                        If Info.ErrorText <> "" Then
                            SetFileState(FilePath, StateFailed, "读取失败：" & Info.ErrorText)
                            EmitLog("读取失败：" & FileName & " — " & Info.ErrorText, LogError)
                            Continue Do
                        End If
                        If Not Info.HasEnglishFile OrElse Info.Namespaces.Count = 0 Then
                            SetFileState(FilePath, StateFailed, "无英文语言文件")
                            EmitLog("跳过：" & FileName & "（没有找到 en_us 语言文件）", LogWarn)
                            Continue Do
                        End If

                        Dim TotalAdded As Integer = 0
                        Dim TotalReused As Integer = 0
                        Dim PendingWrites As New List(Of KeyValuePair(Of String, Byte()))

                        For Each NsInfo In Info.Namespaces
                            If JobToken.IsCancellationRequested Then Throw New OperationCanceledException(JobToken)
                            If FileToken.IsCancellationRequested Then Throw New OperationCanceledException(FileToken)
                            SetFileState(FilePath, StateRunning, "翻译中…")
                            Dim Write = ProcessNamespace(NsInfo, FileName, FilePath, PackFiles, ReusePacks, Cache, Engine,
                                                         CfpaPacks, CfpaOnline, TotalAdded, TotalReused, FileToken)
                            If Write.HasValue Then PendingWrites.Add(Write.Value)
                        Next
                        If JobToken.IsCancellationRequested Then Throw New OperationCanceledException(JobToken)
                        If FileToken.IsCancellationRequested Then Throw New OperationCanceledException(FileToken)

                        Dim WrittenToPack As Boolean = CommitModPackWrites(PackPath, PackFormat, FilePath, PendingWrites, PackFiles)
                        SaveCache(Cache)
                        Dim Detail = "已完成"
                        If TotalAdded > 0 OrElse TotalReused > 0 Then
                            Detail &= " · 新增 " & TotalAdded & " 条"
                            If TotalReused > 0 Then Detail &= "，复用 " & TotalReused & " 条"
                        End If
                        If Not WrittenToPack Then
                            Detail &= " · 已排除"
                            EmitLog("完成：" & FileName & "，新增 " & TotalAdded & " 条，复用 " & TotalReused & " 条；该模组已从资源包排除，译文已暂存，重新开启后写入。", LogSuccess)
                        Else
                            EmitLog("完成：" & FileName & "，新增 " & TotalAdded & " 条，复用 " & TotalReused & " 条。", LogSuccess)
                        End If
                        SetFileState(FilePath, StateDone, Detail)
                    Catch ex As OperationCanceledException
                        If JobToken.IsCancellationRequested Then WasCanceled = True
                        SetFileState(FilePath, StateCanceled, "已停止")
                        EmitLog("已停止：" & FileName, LogWarn)
                    Catch ex As Exception
                        '这一份模组失败时，之前已完成的模组结果保留
                        SetFileState(FilePath, StateFailed, "翻译失败：" & ex.Message)
                        EmitLog("翻译失败：" & FileName & " — " & ex.Message, LogError)
                    Finally
                        ClearActiveFile(FilePath)
                    End Try
                Loop

                '当前队列处理完：保存缓存并尝试自动启用，然后原子地判断是继续处理新入队的模组还是结束任务
                If Cache IsNot Nothing Then SaveCache(Cache)
                If AutoEnable AndAlso Not WasCanceled AndAlso Not String.IsNullOrEmpty(IndiePath) AndAlso IO.File.Exists(PackPath) Then
                    EnableResourcePack(IndiePath, PackName)
                End If

                Dim ContinueJob As Boolean = False
                SyncLock _StateLock
                    If Not JobToken.IsCancellationRequested AndAlso _Queue.Count > 0 Then
                        ContinueJob = True
                    Else
                        JobFinished = True
                        _Running = False
                        If _JobCts Is JobCts Then _JobCts = Nothing
                        DisposeFileCtsNoLock()
                        _Queue.Clear()
                        _ActiveFile = ""
                    End If
                End SyncLock
                If Not ContinueJob Then
                    If WasCanceled Then
                        EmitLog("任务已停止，已保留完成的翻译结果。", LogWarn)
                    Else
                        EmitLog("翻译任务结束。", LogSuccess)
                    End If
                    Exit Do
                End If
                WasCanceled = False
            Loop
        Catch ex As Exception
            EmitLog("翻译任务异常终止：" & ex.Message, LogError)
        Finally
            Dim AbortedQueued As New List(Of String)
            SyncLock _StateLock
                If Not JobFinished Then
                    For Each Q In _Queue
                        AbortedQueued.Add(Q)
                        _FileStates(Q) = New ModTranslateFileState With {.State = StateFailed, .Detail = "任务异常终止"}
                    Next
                    _Queue.Clear()
                    _ActiveFile = ""
                    _Running = False
                    If _JobCts Is JobCts Then _JobCts = Nothing
                    DisposeFileCtsNoLock()
                End If
            End SyncLock
            For Each Q In AbortedQueued
                RaiseFileStateEvent(Q, StateFailed, "任务异常终止")
            Next
            For Each PackHandle In CfpaPacks
                Try
                    PackHandle.Dispose()
                Catch
                End Try
            Next
            Try
                JobCts.Dispose()
            Catch
            End Try
            Dim ShouldRaise As Boolean
            SyncLock _StateLock
                ShouldRaise = (_JobCts Is Nothing)
            End SyncLock
            If ShouldRaise Then
                Try
                    RaiseEvent JobRunningChanged(False)
                Catch ex As Exception
                    Logger.Warn(ex, "通知模组翻译任务结束失败")
                End Try
            End If
        End Try
    End Sub

    Private Sub ClearActiveFile(FilePath As String)
        SyncLock _StateLock
            If String.Equals(_ActiveFile, FilePath, StringComparison.OrdinalIgnoreCase) Then _ActiveFile = ""
        End SyncLock
    End Sub

    Private Sub DisposeFileCtsNoLock()
        For Each Cts In _FileCts.Values
            Try
                Cts.Dispose()
            Catch
            End Try
        Next
        _FileCts.Clear()
    End Sub

    Private Sub SetFileState(FilePath As String, State As Integer, Detail As String)
        SyncLock _StateLock
            _FileStates(FilePath) = New ModTranslateFileState With {.State = State, .Detail = Detail}
        End SyncLock
        RaiseFileStateEvent(FilePath, State, Detail)
    End Sub

    Private Sub EmitLog(Message As String, Optional Level As Integer = LogInfo)
        Dim Entry As New ModTranslateLogEntry(DateTime.Now.ToString("HH:mm:ss"), Message, Level)
        SyncLock _LogLock
            _LogHistory.Add(Entry)
            If _LogHistory.Count > 500 Then _LogHistory.RemoveRange(0, _LogHistory.Count - 500)
        End SyncLock
        Try
            RaiseEvent LogAdded(Entry.DisplayText, Level)
        Catch ex As Exception
            Logger.Warn(ex, "通知模组翻译日志失败")
        End Try
    End Sub

    Private Function ProcessNamespace(NsInfo As ModTranslateNamespaceInfo, FileName As String, FilePath As String,
                                      PackFiles As Dictionary(Of String, Byte()), ReusePacks As List(Of String),
                                      Cache As Dictionary(Of String, String), Engine As Integer,
                                      CfpaPacks As List(Of CfpaPackHandle), CfpaLookup As Boolean,
                                      ByRef TotalAdded As Integer, ByRef TotalReused As Integer,
                                      Token As CancellationToken) As KeyValuePair(Of String, Byte())?
        Dim ZhDict As New Dictionary(Of String, String)(StringComparer.Ordinal)
        '1. 模组自带中文
        For Each Kv In NsInfo.Existing
            If Not String.IsNullOrWhiteSpace(Kv.Value) Then ZhDict(Kv.Key) = Kv.Value
        Next

        '2. 已有汉化资源包（含之前生成的统一资源包）
        Dim Reusable = LoadReusableForNamespace(NsInfo.NsName, PackFiles, ReusePacks)
        '3. 联网获取的 CFPA 汉化包（只取当前命名空间，较新的包优先）
        Dim CfpaDict As Dictionary(Of String, String) = Nothing
        If CfpaLookup AndAlso CfpaPacks IsNot Nothing Then
            CfpaDict = New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each PackHandle In CfpaPacks
                Try
                    MergeMissing(CfpaDict, PackHandle.GetLanguage(NsInfo.NsName))
                Catch ex As Exception
                    Logger.Warn(ex, "读取 CFPA 汉化包失败：" & PackHandle.PackVersion)
                End Try
            Next
        End If

        Dim ReusedHere As Integer = 0
        Dim CfpaHere As Integer = 0
        Dim PendingItems As New List(Of KeyValuePair(Of String, String))
        For Each Kv In NsInfo.English
            If Not NeedsTranslation(Kv.Value) Then Continue For
            Dim Key = Kv.Key
            Dim Src = Kv.Value
            If HasText(ZhDict, Key) Then Continue For

            Dim Existing As String = Nothing
            If Reusable.TryGetValue(Key, Existing) AndAlso Not String.IsNullOrWhiteSpace(Existing) Then
                ZhDict(Key) = Existing
                ReusedHere += 1
                Continue For
            End If
            Dim CfpaText As String = Nothing
            If CfpaDict IsNot Nothing AndAlso CfpaDict.TryGetValue(Key, CfpaText) AndAlso Not String.IsNullOrWhiteSpace(CfpaText) Then
                ZhDict(Key) = CfpaText
                ReusedHere += 1
                CfpaHere += 1
                Continue For
            End If
            Dim CacheKey = MakeCacheKey(NsInfo.NsName, Key, Src)
            Dim Cached As String = Nothing
            If Cache.TryGetValue(CacheKey, Cached) AndAlso Not String.IsNullOrWhiteSpace(Cached) Then
                ZhDict(Key) = Cached
                ReusedHere += 1
                Continue For
            End If
            PendingItems.Add(New KeyValuePair(Of String, String)(Key, Src))
        Next

        Dim EnglishCount As Integer = 0
        For Each Kv In NsInfo.English
            If NeedsTranslation(Kv.Value) Then EnglishCount += 1
        Next
        Dim NsLog = FileName & " · " & NsInfo.NsName & "：共 " & EnglishCount & " 条，模组已有 " & NsInfo.Existing.Count & " 条，复用 " & ReusedHere & " 条"
        If CfpaLookup Then NsLog &= "（其中 CFPA 联网 " & CfpaHere & " 条）"
        NsLog &= "，待翻译 " & PendingItems.Count & " 条。"
        EmitLog(NsLog, LogInfo)
        TotalReused += ReusedHere

        Dim AddedHere As Integer = 0
        Dim FailedCount As Integer = 0
        If PendingItems.Count > 0 Then
            '相同英文原文只请求一次
            Dim SourceOrder As New List(Of String)
            Dim SourceSeen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each Item In PendingItems
                If SourceSeen.Add(Item.Value) Then SourceOrder.Add(Item.Value)
            Next

            Dim Batches = SplitBatches(SourceOrder)
            Dim TranslatedBySource As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For BatchIndex = 0 To Batches.Count - 1
                Token.ThrowIfCancellationRequested()
                Dim Batch = Batches(BatchIndex)
                SetFileState(FilePath, StateRunning, $"翻译中 · 第 {BatchIndex + 1}/{Batches.Count} 批")
                EmitLog(FileName & " · 正在翻译第 " & (BatchIndex + 1) & "/" & Batches.Count & " 批（" & Batch.Count & " 条）…", LogInfo)

                Dim MaskedList As New List(Of String)
                Dim MaskLists As New List(Of List(Of String))
                For Each Src In Batch
                    Dim Masks As New List(Of String)
                    MaskedList.Add(MaskPlaceholders(Src, Masks))
                    MaskLists.Add(Masks)
                Next

                Dim Results = RequestBatchWithRetry(MaskedList, Engine, Token)
                If Results Is Nothing OrElse Results.Count < Batch.Count Then
                    Throw New Exception("翻译接口返回的结果数量不足")
                End If
                Token.ThrowIfCancellationRequested()

                Dim BatchOk As Integer = 0
                For i = 0 To Batch.Count - 1
                    Dim Restored = RestorePlaceholders(Results(i), MaskLists(i), Batch(i))
                    If Not String.IsNullOrWhiteSpace(Restored) Then
                        TranslatedBySource(Batch(i)) = Restored
                        BatchOk += 1
                    End If
                Next
                EmitLog(FileName & " · 第 " & (BatchIndex + 1) & "/" & Batches.Count & " 批完成（" & BatchOk & " 条）。", LogInfo)
            Next

            For Each Item In PendingItems
                Dim Tr As String = Nothing
                If TranslatedBySource.TryGetValue(Item.Value, Tr) AndAlso Not String.IsNullOrWhiteSpace(Tr) Then
                    ZhDict(Item.Key) = Tr
                    Cache(MakeCacheKey(NsInfo.NsName, Item.Key, Item.Value)) = Tr
                    AddedHere += 1
                Else
                    FailedCount += 1
                End If
            Next
            If FailedCount > 0 Then
                EmitLog(FileName & " · " & NsInfo.NsName & " 有 " & FailedCount & " 条未得到有效译文（可能是占位符校验未通过），将保留英文原文。", LogWarn)
            End If
        End If
        TotalAdded += AddedHere

        If ZhDict.Count = 0 Then Return Nothing
        Dim EntryPath = GetZhEntryPath(NsInfo.NsName, NsInfo.Kind)
        Dim Bytes As Byte()
        If NsInfo.Kind = 0 Then
            Bytes = New UTF8Encoding(False).GetBytes(JsonConvert.SerializeObject(ZhDict, Formatting.Indented))
        Else
            Dim Sb As New StringBuilder()
            For Each Kv In ZhDict
                Sb.Append(Kv.Key).Append("="c).Append(Kv.Value).Append(vbLf)
            Next
            Bytes = New UTF8Encoding(False).GetBytes(Sb.ToString())
        End If
        Return New KeyValuePair(Of String, Byte())(EntryPath, Bytes)
    End Function

    Private Function GetZhEntryPath(NsName As String, Kind As Integer) As String
        If Kind = 0 Then Return "assets/" & NsName & "/lang/zh_cn.json"
        Return "assets/" & NsName & "/lang/zh_CN.lang"
    End Function

    Private Function MakeCacheKey(NsName As String, Key As String, Source As String) As String
        Return NsName & "|" & Key & "|" & Source
    End Function

    Private Function SplitBatches(Sources As List(Of String)) As List(Of List(Of String))
        Dim Result As New List(Of List(Of String))
        Dim Current As New List(Of String)
        Dim CharCount As Integer = 0
        For Each Src In Sources
            Dim Len = If(Src, "").Length
            If Current.Count > 0 AndAlso (Current.Count >= BatchMaxItems OrElse CharCount + Len > BatchMaxChars) Then
                Result.Add(Current)
                Current = New List(Of String)
                CharCount = 0
            End If
            Current.Add(Src)
            CharCount += Len
        Next
        If Current.Count > 0 Then Result.Add(Current)
        Return Result
    End Function

#End Region

#Region "占位符保护"

    Private Function MaskPlaceholders(Source As String, Masks As List(Of String)) As String
        Return PlaceholderRegex.Replace(Source,
            Function(M As Match) As String
                If Masks.Count >= 6000 Then Return M.Value
                Dim Code As Char = ChrW(&HE000 + Masks.Count)
                Masks.Add(M.Value)
                Return Code.ToString()
            End Function)
    End Function

    Private Function RestorePlaceholders(Translated As String, Masks As List(Of String), Source As String) As String
        If String.IsNullOrWhiteSpace(Translated) Then Return Nothing
        Dim Text = Translated.Trim()
        For i = 0 To Masks.Count - 1
            Text = Text.Replace(ChrW(&HE000 + i).ToString(), Masks(i))
        Next
        '如果还有私用区占位符残留，说明翻译损坏了占位符
        For Each Ch In Text
            If AscW(Ch) >= &HE000 AndAlso AscW(Ch) <= &HF8FF Then Return Nothing
        Next
        If PlaceholderSignature(Text) <> PlaceholderSignature(Source) Then Return Nothing
        Return Text
    End Function

    Private Function PlaceholderSignature(Text As String) As String
        Dim List As New List(Of String)
        For Each M As Match In PlaceholderRegex.Matches(Text)
            List.Add(M.Value)
        Next
        List.Sort(StringComparer.Ordinal)
        Return String.Join(vbNullChar, List)
    End Function

#End Region

#Region "翻译接口"

    Private Function RequestBatchWithRetry(Texts As List(Of String), Engine As Integer, Token As CancellationToken) As List(Of String)
        Dim LastError As Exception = Nothing
        For Attempt = 1 To 2
            Token.ThrowIfCancellationRequested()
            Try
                If Engine = 0 Then Return RequestMicrosoft(Texts, Token)
                Return RequestAi(Texts, Token)
            Catch ex As OperationCanceledException
                If Token.IsCancellationRequested Then Throw
                LastError = ex
            Catch ex As Exception
                LastError = ex
            End Try
            If Attempt < 2 Then
                Thread.Sleep(600)
                Token.ThrowIfCancellationRequested()
            End If
        Next
        Throw New Exception(If(Engine = 0, "微软翻译请求失败：", "AI 翻译请求失败：") & LastError.Message)
    End Function

    Private Function RequestMicrosoft(Texts As List(Of String), Token As CancellationToken) As List(Of String)
        Dim ApiKey As String = ModSecret.TranslatorApiKey
        If String.IsNullOrWhiteSpace(ApiKey) Then Throw New Exception("未配置微软翻译 API Key")
        Dim RequestArray As New JArray()
        For Each Src In Texts
            RequestArray.Add(New JObject From {{"Text", Src}})
        Next
        Dim Headers As String(,) = {{"Ocp-Apim-Subscription-Key", ApiKey}}
        Dim Raw As String = PostJsonWithCancel(MsTranslateEndpoint,
            RequestArray.ToString(Formatting.None), Headers, 30000, Token)
        Dim Response As JArray = JArray.Parse(Raw)
        Dim Result As New List(Of String)
        For Each Item In Response
            Dim Text As String = ""
            Try
                Text = Convert.ToString(Item("translations")(0)("text"))
            Catch
            End Try
            Result.Add(Text)
        Next
        Return Result
    End Function

    Private Function RequestAi(Texts As List(Of String), Token As CancellationToken) As List(Of String)
        Dim Url = GetAiUrl()
        Dim Key = GetAiKey()
        Dim Model = GetAiModel()
        If Url = "" OrElse Key = "" OrElse Model = "" Then Throw New Exception("AI 翻译配置不完整")

        Dim SystemPrompt =
            "You are a professional Minecraft mod localization translator. " &
            "Translate every English string in the JSON array into Simplified Chinese (zh_CN), using natural, concise game UI wording. " &
            "Keep every placeholder or special marker exactly unchanged, including %s, %1$s, %.2f, %%, §a color codes, " &
            "escaped sequences, {0}, ${name}, and any characters in the Unicode private use area (U+E000 to U+F8FF). " &
            "Do not add explanations. Return ONLY a JSON array of translated strings with the same length and order as the input array."
        Dim Payload As New JObject From {
            {"model", Model},
            {"temperature", 0.2},
            {"messages", New JArray(
                New JObject From {{"role", "system"}, {"content", SystemPrompt}},
                New JObject From {{"role", "user"}, {"content", NewStringArray(Texts).ToString(Formatting.None)}}
            )}
        }
        Dim Headers As String(,) = {{"Authorization", "Bearer " & Key}}
        Dim Raw As String = PostJsonWithCancel(Url, Payload.ToString(Formatting.None), Headers, 60000, Token)
        Dim RespObj = TryParseJObject(Raw)
        If RespObj Is Nothing Then Throw New Exception("返回内容不是有效 JSON")
        Dim Choices = If(RespObj Is Nothing, Nothing, RespObj("choices"))
        Dim FirstChoice = If(Choices Is Nothing OrElse Choices.Type <> JTokenType.Array OrElse Choices.Count = 0, Nothing, Choices(0))
        Dim Msg = If(FirstChoice Is Nothing, Nothing, FirstChoice("message"))
        Dim Content = If(Msg Is Nothing, "", Convert.ToString(Msg("content")))
        If String.IsNullOrWhiteSpace(Content) Then Throw New Exception("返回内容为空")
        Dim Parsed = ParseAiStringArray(Content)
        If Parsed Is Nothing Then Throw New Exception("无法从返回内容中解析翻译数组")
        Return Parsed
    End Function

    Private Function NewStringArray(Values As IEnumerable(Of String)) As JArray
        Dim Arr As New JArray()
        If Values IsNot Nothing Then
            For Each V In Values
                Arr.Add(If(V, ""))
            Next
        End If
        Return Arr
    End Function

    Private Function ParseAiStringArray(Content As String) As List(Of String)
        Dim S = Content.Trim()
        If S.StartsWith("```") Then
            Dim FirstLine = S.IndexOf(ChrW(10))
            If FirstLine >= 0 Then S = S.Substring(FirstLine + 1)
            Dim EndFence = S.LastIndexOf("```", StringComparison.Ordinal)
            If EndFence >= 0 Then S = S.Substring(0, EndFence)
            S = S.Trim()
        End If
        Dim StartIdx = S.IndexOf("["c)
        Dim EndIdx = S.LastIndexOf("]"c)
        If StartIdx >= 0 AndAlso EndIdx > StartIdx Then S = S.Substring(StartIdx, EndIdx - StartIdx + 1)
        Try
            Dim Arr = JArray.Parse(S)
            Dim Result As New List(Of String)
            For Each Tok In Arr
                Result.Add(If(Tok.Type = JTokenType.String, Tok.ToString(), Convert.ToString(Tok)))
            Next
            Return Result
        Catch
            Return Nothing
        End Try
    End Function

    Private ReadOnly _HttpLock As New Object()
    Private _SharedHttp As HttpClient = Nothing

    ''' <summary>模组翻译共用的 HTTP 客户端：不带自动超时，由每次请求的取消令牌控制。</summary>
    Private Function GetSharedHttp() As HttpClient
        SyncLock _HttpLock
            If _SharedHttp Is Nothing Then
                Dim Handler As New HttpClientHandler With {
                    .AutomaticDecompression = System.Net.DecompressionMethods.Deflate Or System.Net.DecompressionMethods.GZip,
                    .UseCookies = False
                }
                _SharedHttp = New HttpClient(Handler)
                _SharedHttp.Timeout = Threading.Timeout.InfiniteTimeSpan
                _SharedHttp.DefaultRequestHeaders.UserAgent.ParseAdd("YuanQiLauncher/1.0")
            End If
            Return _SharedHttp
        End SyncLock
    End Function

    Private Function ReadHttpResponseText(Resp As HttpResponseMessage, Token As CancellationToken) As String
        If Resp Is Nothing OrElse Resp.Content Is Nothing Then Return ""
        Using S = Resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
            Using Ms As New IO.MemoryStream()
                S.CopyToAsync(Ms, 81920, Token).GetAwaiter().GetResult()
                Return Encoding.UTF8.GetString(Ms.ToArray())
            End Using
        End Using
    End Function

    ''' <summary>发送 JSON POST 请求；取消令牌被触发时立即中断网络等待，超时则抛出 TimeoutException。</summary>
    Private Function PostJsonWithCancel(Url As String, Json As String, Headers As String(,), TimeoutMs As Integer,
                                        Token As CancellationToken) As String
        Using Cts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(Token)
            If TimeoutMs > 0 Then Cts.CancelAfter(TimeoutMs)
            Try
                Using Req As New HttpRequestMessage(HttpMethod.Post, Url)
                    Req.Content = New StringContent(Json, Encoding.UTF8, "application/json")
                    Req.Headers.TryAddWithoutValidation("Accept", "application/json")
                    If Headers IsNot Nothing Then
                        For i = 0 To Headers.GetLength(0) - 1
                            Dim Key = Headers(i, 0)
                            Dim Val = Headers(i, 1)
                            If Not String.IsNullOrEmpty(Key) Then Req.Headers.TryAddWithoutValidation(Key, Val)
                        Next
                    End If
                    Using Resp = GetSharedHttp().SendAsync(Req, HttpCompletionOption.ResponseHeadersRead, Cts.Token).GetAwaiter().GetResult()
                        Dim Text = ReadHttpResponseText(Resp, Cts.Token)
                        If Not Resp.IsSuccessStatusCode Then
                            Dim Err = If(Text, "").Replace(vbCrLf, " ").Replace(vbLf, " ").Trim()
                            If Err.Length > 300 Then Err = Err.Substring(0, 300)
                            Throw New Exception("HTTP " & CInt(Resp.StatusCode) & If(Err = "", "", "：" & Err))
                        End If
                        Return Text
                    End Using
                End Using
            Catch ex As OperationCanceledException
                If Token.IsCancellationRequested Then Throw New OperationCanceledException("已停止", Token)
                Throw New TimeoutException("翻译接口请求超时")
            End Try
        End Using
    End Function

#End Region

#Region "CFPA 联网汉化"

    ''' <summary>按当前游戏版本挑出 CFPA 汉化包顺序：当前版本包优先，再补邻近旧版本包。</summary>
    Private Function GetCfpaPackVersions(Instance As McInstance) As List(Of String)
        Dim Result As New List(Of String)
        Try
            If Instance Is Nothing OrElse Instance.Version Is Nothing OrElse Not Instance.Version.Valid Then
                Result.AddRange({"1.21", "1.20"})
                Return Result
            End If
            Dim V = Instance.Version.Vanilla
            Select Case V.Major
                Case Is >= 26
                    Result.AddRange({"26.1", "1.21", "1.20"})
                Case 21
                    Result.AddRange({"1.21", "1.20", "1.19"})
                Case 20
                    Result.AddRange({"1.20", "1.19", "1.18"})
                Case 19
                    Result.AddRange({"1.19", "1.18"})
                Case 18
                    Result.AddRange({"1.18"})
                Case 17
                    Result.AddRange({"1.18", "1.16"})
                Case 16
                    Result.AddRange({"1.16"})
                Case 12
                    Result.AddRange({"1.12.2"})
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "计算 CFPA 汉化包版本失败")
        End Try
        Return Result
    End Function

    Private Function IsFabricInstance(Instance As McInstance) As Boolean
        Try
            If Instance Is Nothing OrElse Instance.Version Is Nothing Then Return False
            Return Instance.Version.ModLoaders.HasFlagF(ModLoaders.Fabric)
        Catch
            Return False
        End Try
    End Function

    Private Function CfpaHasFabricVariant(PackVersion As String) As Boolean
        Return PackVersion = "26.1" OrElse PackVersion = "1.21" OrElse PackVersion = "1.20" OrElse
               PackVersion = "1.18" OrElse PackVersion = "1.16"
    End Function

    Private Function GetCfpaPackFileName(PackVersion As String, UseFabric As Boolean) As String
        Dim Base As String = ""
        Select Case PackVersion
            Case "26.1" : Base = "Minecraft-Mod-Language-Modpack-26-1"
            Case "1.21" : Base = "Minecraft-Mod-Language-Modpack-1-21"
            Case "1.20" : Base = "Minecraft-Mod-Language-Modpack-1-20"
            Case "1.19" : Base = "Minecraft-Mod-Language-Modpack-1-19"
            Case "1.18" : Base = "Minecraft-Mod-Language-Modpack-1-18"
            Case "1.16" : Base = "Minecraft-Mod-Language-Modpack-1-16"
            Case "1.12.2" : Return "Minecraft-Mod-Language-Modpack.zip"
            Case "1.10.2" : Return "Minecraft-Mod-Language-Modpack-1-10-2.zip"
            Case Else : Return ""
        End Select
        If UseFabric AndAlso CfpaHasFabricVariant(PackVersion) Then Return Base & "-Fabric.zip"
        Return Base & ".zip"
    End Function

    ''' <summary>获取 CFPA 整包：优先当天缓存，否则依次尝试 CFPA 镜像、BMCL 镜像、GitHub Release，并做 MD5 校验。</summary>
    Private Function EnsureCfpaPack(PackVersion As String, UseFabric As Boolean, Token As CancellationToken) As String
        Dim FileName = GetCfpaPackFileName(PackVersion, UseFabric)
        If String.IsNullOrEmpty(FileName) Then Return Nothing
        Dim Dir = IO.Path.Combine(PathCache, "ModTranslate", "Cfpa", PackVersion)
        Dim Target = IO.Path.Combine(Dir, FileName)
        Dim Md5Path = Target & ".md5"

        If IO.File.Exists(Target) AndAlso IO.File.Exists(Md5Path) AndAlso
           (DateTime.Now - IO.File.GetLastWriteTime(Target)).TotalHours < CfpaPackTtlHours Then
            EmitLog("CFPA 汉化包 " & PackVersion & "：使用本地缓存。", LogInfo)
            Return Target
        End If

        Dim UseFabricVariant = UseFabric AndAlso CfpaHasFabricVariant(PackVersion)
        Dim CheckName = PackVersion & If(UseFabricVariant, "-fabric", "") & ".md5"
        Dim HadCached = IO.File.Exists(Target)
        EmitLog("CFPA 汉化包 " & PackVersion & "：正在联网获取…", LogInfo)

        For Each Src In CfpaSources
            Token.ThrowIfCancellationRequested()
            Dim Temp = Target & "." & Guid.NewGuid().ToString("N") & ".tmp"
            Try
                Dim RawMd5 = HttpGetCfpaText(Src.Root & CheckName, 8, Token)
                Dim ExpectedMd5 = ExtractMd5(RawMd5)
                If ExpectedMd5 = "" Then Throw New Exception("校验文件内容无效")
                IO.Directory.CreateDirectory(Dir)
                DownloadCfpaFile(Src.Root & FileName, Temp, Token)
                Token.ThrowIfCancellationRequested()
                Dim Length As Long = New IO.FileInfo(Temp).Length
                If Length <= 0 OrElse Length > CfpaMaxDownloadBytes Then Throw New Exception("文件大小异常")
                If Not String.Equals(ComputeMd5(Temp), ExpectedMd5, StringComparison.OrdinalIgnoreCase) Then
                    Throw New Exception("MD5 校验未通过")
                End If
                Using CheckZip As ZipArchive = ZipFile.OpenRead(Temp)
                    If Not CheckZip.Entries.Any(Function(E) E.FullName.Replace("\"c, "/"c).StartsWith("assets/", StringComparison.OrdinalIgnoreCase)) Then
                        Throw New Exception("压缩包内容无效")
                    End If
                End Using
                If IO.File.Exists(Target) Then IO.File.Delete(Target)
                IO.File.Move(Temp, Target)
                IO.File.WriteAllText(Md5Path, ExpectedMd5, Encoding.ASCII)
                IO.File.SetLastWriteTime(Target, DateTime.Now)
                EmitLog("CFPA 汉化包 " & PackVersion & "：已从" & Src.Name & "获取并校验（" & (Length / 1024.0 / 1024.0).ToString("0.0") & " MB）。", LogSuccess)
                Return Target
            Catch ex As OperationCanceledException
                Try
                    If IO.File.Exists(Temp) Then IO.File.Delete(Temp)
                Catch
                End Try
                Throw
            Catch ex As Exception
                Logger.Warn(ex, "从 " & Src.Name & " 获取 CFPA 汉化包 " & PackVersion & " 失败")
                Try
                    If IO.File.Exists(Temp) Then IO.File.Delete(Temp)
                Catch
                End Try
            End Try
        Next

        If HadCached Then
            EmitLog("CFPA 汉化包 " & PackVersion & "：联网更新失败，继续使用上一次缓存。", LogWarn)
            Return Target
        End If
        EmitLog("CFPA 汉化包 " & PackVersion & "：没有可用的下载源，本次跳过。", LogWarn)
        Return Nothing
    End Function

    Private Function HttpGetCfpaText(Url As String, TimeoutSeconds As Integer, Token As CancellationToken) As String
        Using Cts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(Token)
            Cts.CancelAfter(TimeoutSeconds * 1000)
            Try
                Using Req As New HttpRequestMessage(HttpMethod.Get, Url)
                    Using Resp = GetSharedHttp().SendAsync(Req, HttpCompletionOption.ResponseHeadersRead, Cts.Token).GetAwaiter().GetResult()
                        Dim Text = ReadHttpResponseText(Resp, Cts.Token)
                        If Not Resp.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(Resp.StatusCode))
                        Return Text
                    End Using
                End Using
            Catch ex As OperationCanceledException
                If Token.IsCancellationRequested Then Throw New OperationCanceledException("已停止", Token)
                Throw New TimeoutException("请求超时")
            End Try
        End Using
    End Function

    Private Sub DownloadCfpaFile(Url As String, LocalPath As String, Token As CancellationToken)
        Using Cts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(Token)
            Cts.CancelAfter(60000)
            Try
                Using Req As New HttpRequestMessage(HttpMethod.Get, Url)
                    Using Resp = GetSharedHttp().SendAsync(Req, HttpCompletionOption.ResponseHeadersRead, Cts.Token).GetAwaiter().GetResult()
                        If Not Resp.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(Resp.StatusCode))
                        Dim ContentLength = Resp.Content.Headers.ContentLength
                        If ContentLength.HasValue AndAlso ContentLength.Value > CfpaMaxDownloadBytes Then Throw New Exception("文件过大")
                        Using S = Resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                            Using Fs As New IO.FileStream(LocalPath, IO.FileMode.Create, IO.FileAccess.Write, IO.FileShare.None)
                                Dim Buffer(65535) As Byte
                                Dim Total As Long = 0
                                Do
                                    Token.ThrowIfCancellationRequested()
                                    Dim ReadCount = S.ReadAsync(Buffer, 0, Buffer.Length, Cts.Token).GetAwaiter().GetResult()
                                    If ReadCount <= 0 Then Exit Do
                                    Total += ReadCount
                                    If Total > CfpaMaxDownloadBytes Then Throw New Exception("文件过大")
                                    Fs.Write(Buffer, 0, ReadCount)
                                Loop
                            End Using
                        End Using
                    End Using
                End Using
            Catch ex As OperationCanceledException
                If Token.IsCancellationRequested Then Throw New OperationCanceledException("已停止", Token)
                Throw New TimeoutException("下载超时")
            End Try
        End Using
    End Sub

    Private Function ExtractMd5(Text As String) As String
        If String.IsNullOrWhiteSpace(Text) Then Return ""
        Dim M = Regex.Match(Text, "[0-9a-fA-F]{32}")
        Return If(M.Success, M.Value.ToUpperInvariant(), "")
    End Function

    Private Function ComputeMd5(FilePath As String) As String
        Using Hash = Security.Cryptography.MD5.Create()
            Using Fs = IO.File.OpenRead(FilePath)
                Return BitConverter.ToString(Hash.ComputeHash(Fs)).Replace("-", "").ToUpperInvariant()
            End Using
        End Using
    End Function

#End Region

#Region "资源包与缓存"

    Private Function LoadExistingPackFiles(PackPath As String) As Dictionary(Of String, Byte())
        Dim Files As New Dictionary(Of String, Byte())(StringComparer.OrdinalIgnoreCase)
        Try
            If Not IO.File.Exists(PackPath) Then Return Files
            Using Zip As ZipArchive = ZipFile.OpenRead(PackPath)
                For Each Entry In Zip.Entries
                    If Entry.FullName.EndsWith("/") Then Continue For
                    Dim EntryName = Entry.FullName.Replace("\"c, "/"c)
                    If EntryName.Equals("pack.mcmeta", StringComparison.OrdinalIgnoreCase) OrElse
                       EntryName.Equals("pack.png", StringComparison.OrdinalIgnoreCase) Then Continue For
                    Using S = Entry.Open()
                        Using Ms As New IO.MemoryStream()
                            S.CopyTo(Ms)
                            Files(EntryName) = Ms.ToArray()
                        End Using
                    End Using
                Next
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "读取旧翻译资源包失败")
        End Try
        Return Files
    End Function

    Private Function EnumerateReusePacks(ReuseDir As String, PackPath As String) As List(Of String)
        Dim Result As New List(Of String)
        Try
            If String.IsNullOrWhiteSpace(ReuseDir) OrElse Not IO.Directory.Exists(ReuseDir) Then Return Result
            For Each F In IO.Directory.EnumerateFiles(ReuseDir, "*.zip")
                If F.Equals(PackPath, StringComparison.OrdinalIgnoreCase) Then Continue For
                Result.Add(F)
            Next
            For Each D In IO.Directory.EnumerateDirectories(ReuseDir)
                Result.Add(D)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "扫描已有汉化资源包失败")
        End Try
        Return Result
    End Function

    Private Function LoadReusableForNamespace(NsName As String, PackFiles As Dictionary(Of String, Byte()),
                                             ReusePacks As List(Of String)) As Dictionary(Of String, String)
        Dim Result As New Dictionary(Of String, String)(StringComparer.Ordinal)

        '1. 之前生成的统一资源包（当前待写回的 PackFiles）
        Dim OwnCandidates = {"assets/" & NsName & "/lang/zh_cn.json", "assets/" & NsName & "/lang/zh_CN.lang"}
        For Each Candidate In OwnCandidates
            Dim Bytes As Byte() = Nothing
            If PackFiles.TryGetValue(Candidate, Bytes) Then
                Dim Text = Encoding.UTF8.GetString(Bytes)
                Dim Dict = If(Candidate.EndsWith(".json", StringComparison.OrdinalIgnoreCase), ParseLangJson(Text), ParseLangText(Text))
                MergeMissing(Result, Dict)
                Exit For
            End If
        Next

        '2. 实例里其他已有汉化资源包
        For Each Pack In ReusePacks
            Try
                If IO.Directory.Exists(Pack) Then
                    For Each Ext In {"zh_cn.json", "zh_CN.json", "zh_CN.lang", "zh_cn.lang"}
                        Dim F = IO.Path.Combine(Pack, "assets", NsName, "lang", Ext)
                        If Not IO.File.Exists(F) Then Continue For
                        Dim Text = IO.File.ReadAllText(F, Encoding.UTF8)
                        Dim Dict = If(Ext.ToLowerInvariant().EndsWith(".json"), ParseLangJson(Text), ParseLangText(Text))
                        MergeMissing(Result, Dict)
                        Exit For
                    Next
                ElseIf IO.File.Exists(Pack) AndAlso Pack.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then
                    Using Zip As ZipArchive = ZipFile.OpenRead(Pack)
                        For Each Ext In {"zh_cn.json", "zh_CN.json", "zh_CN.lang", "zh_cn.lang"}
                            Dim Entry = FindZipEntryIgnoreCase(Zip, "assets/" & NsName & "/lang/" & Ext)
                            If Entry Is Nothing Then Continue For
                            Dim Text = ReadZipText(Entry)
                            Dim Dict = If(Ext.ToLowerInvariant().EndsWith(".json"), ParseLangJson(Text), ParseLangText(Text))
                            MergeMissing(Result, Dict)
                            Exit For
                        Next
                    End Using
                End If
            Catch ex As Exception
                '单个资源包损坏时忽略，不影响其他包
            End Try
        Next
        Return Result
    End Function

    Private Sub MergeMissing(Target As Dictionary(Of String, String), Source As Dictionary(Of String, String))
        If Source Is Nothing Then Return
        For Each Kv In Source
            If Not String.IsNullOrWhiteSpace(Kv.Value) AndAlso Not HasText(Target, Kv.Key) Then
                Target(Kv.Key) = Kv.Value
            End If
        Next
    End Sub

    Private Function BuildPackMeta(PackFormat As Integer) As Byte()
        Dim Meta As New JObject From {
            {"pack", New JObject From {
                {"pack_format", PackFormat},
                {"supported_formats", New JArray(1, 999)},
                {"min_format", 1},
                {"max_format", 999},
                {"description", "缘启模组翻译资源包"}
            }}
        }
        Return New UTF8Encoding(False).GetBytes(Meta.ToString(Formatting.Indented))
    End Function

    Private Sub SavePack(PackPath As String, PackFiles As Dictionary(Of String, Byte()), PackFormat As Integer)
        Dim Dir = IO.Path.GetDirectoryName(PackPath)
        IO.Directory.CreateDirectory(Dir)
        Dim TempPath = PackPath & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Try
            Using Fs As New IO.FileStream(TempPath, IO.FileMode.Create, IO.FileAccess.ReadWrite, IO.FileShare.None)
                Using Zip As New ZipArchive(Fs, ZipArchiveMode.Create, True, New UTF8Encoding(False))
                    WriteZipEntry(Zip, "pack.mcmeta", BuildPackMeta(PackFormat))
                    Dim IconBytes = GetPackIconBytes()
                    If IconBytes.Length > 0 Then WriteZipEntry(Zip, "pack.png", IconBytes)
                    For Each Pair In PackFiles.OrderBy(Function(K) K.Key, StringComparer.OrdinalIgnoreCase)
                        If Pair.Key.Equals("pack.png", StringComparison.OrdinalIgnoreCase) Then Continue For
                        WriteZipEntry(Zip, Pair.Key, Pair.Value)
                    Next
                End Using
            End Using
            If IO.File.Exists(PackPath) Then
                IO.File.Replace(TempPath, PackPath, Nothing)
            Else
                IO.File.Move(TempPath, PackPath)
            End If
            InvalidatePackLanguageIndex()
        Catch
            Try
                If IO.File.Exists(TempPath) Then IO.File.Delete(TempPath)
            Catch
            End Try
            Throw
        End Try
    End Sub

    Private _PackIconLock As New Object()
    Private _PackIconBytes As Byte() = Nothing

    ''' <summary>读取内置的启动器图标（YQL.png）作为资源包 pack.png。</summary>
    Private Function GetPackIconBytes() As Byte()
        SyncLock _PackIconLock
            If _PackIconBytes IsNot Nothing Then Return _PackIconBytes
            Try
                Dim Rm As New System.Resources.ResourceManager("YuanQi Launcher.g", GetType(ModTranslate).Assembly)
                Using S = TryCast(Rm.GetObject("images/yql.png"), IO.Stream)
                    If S IsNot Nothing Then
                        Using Ms As New IO.MemoryStream()
                            S.CopyTo(Ms)
                            _PackIconBytes = Ms.ToArray()
                        End Using
                    End If
                End Using
            Catch ex As Exception
                Logger.Warn(ex, "读取启动器图标失败")
            End Try
            If _PackIconBytes Is Nothing Then _PackIconBytes = New Byte() {}
            Return _PackIconBytes
        End SyncLock
    End Function

    ''' <summary>旧版生成的资源包里还没有图标时，补上启动器图标 pack.png，文件内容保持不变。</summary>
    Public Sub EnsurePackIcon(PackPath As String)
        If String.IsNullOrWhiteSpace(PackPath) OrElse Not IO.File.Exists(PackPath) Then Return
        SyncLock _PackLock
            EnsurePackIconNoLock(PackPath)
        End SyncLock
    End Sub

    Private Sub EnsurePackIconNoLock(PackPath As String)
        If String.IsNullOrWhiteSpace(PackPath) OrElse Not IO.File.Exists(PackPath) Then Return
        Dim IconBytes = GetPackIconBytes()
        If IconBytes.Length = 0 Then Return
        Try
            Dim Existing As New List(Of KeyValuePair(Of String, Byte()))()
            Dim HasSame As Boolean = False
            Using Zip As ZipArchive = ZipFile.OpenRead(PackPath)
                For Each Entry In Zip.Entries
                    If Entry.FullName.EndsWith("/") Then Continue For
                    Dim Name = Entry.FullName.Replace("\"c, "/"c)
                    Using S = Entry.Open()
                        Using Ms As New IO.MemoryStream()
                            S.CopyTo(Ms)
                            Dim Bytes = Ms.ToArray()
                            If Name.Equals("pack.png", StringComparison.OrdinalIgnoreCase) Then
                                If Bytes.Length = IconBytes.Length AndAlso Bytes.SequenceEqual(IconBytes) Then HasSame = True
                                Continue For
                            End If
                            Existing.Add(New KeyValuePair(Of String, Byte())(Name, Bytes))
                        End Using
                    End Using
                Next
            End Using
            If HasSame Then Return

            Dim TempPath = PackPath & "." & Guid.NewGuid().ToString("N") & ".tmp"
            Try
                Using Fs As New IO.FileStream(TempPath, IO.FileMode.Create, IO.FileAccess.ReadWrite, IO.FileShare.None)
                    Using Zip As New ZipArchive(Fs, ZipArchiveMode.Create, True, New UTF8Encoding(False))
                        WriteZipEntry(Zip, "pack.png", IconBytes)
                        For Each Pair In Existing.OrderBy(Function(K) K.Key, StringComparer.OrdinalIgnoreCase)
                            If Pair.Key.Equals("pack.png", StringComparison.OrdinalIgnoreCase) Then Continue For
                            WriteZipEntry(Zip, Pair.Key, Pair.Value)
                        Next
                    End Using
                End Using
                IO.File.Replace(TempPath, PackPath, Nothing)
                InvalidatePackLanguageIndex()
            Catch
                Try
                    If IO.File.Exists(TempPath) Then IO.File.Delete(TempPath)
                Catch
                End Try
                Throw
            End Try
        Catch ex As Exception
            Logger.Warn(ex, "补充资源包图标失败")
        End Try
    End Sub

    Private Sub WriteZipEntry(Zip As ZipArchive, Name As String, Bytes As Byte())
        Dim Entry = Zip.CreateEntry(Name, CompressionLevel.Optimal)
        Using S = Entry.Open()
            S.Write(Bytes, 0, Bytes.Length)
        End Using
    End Sub

    Private Function GetPackStateFilePath(PackPath As String) As String
        Dim Full = NormalizeFullPath(PackPath).ToLowerInvariant()
        Using Sha = System.Security.Cryptography.SHA256.Create()
            Dim Hash = Sha.ComputeHash(Encoding.UTF8.GetBytes(Full))
            Dim Sb As New Text.StringBuilder()
            For i = 0 To 7
                Sb.Append(Hash(i).ToString("x2"))
            Next
            Return IO.Path.Combine(PathCache, "ModTranslate", "PackState", Sb.ToString() & ".json")
        End Using
    End Function

    ''' <summary>读取某个资源包的排除列表与移出条目的暂存备份（调用方需持有 _PackLock）。</summary>
    Private Function LoadPackStateNoLock(PackPath As String) As PackExclusionState
        Dim Result As New PackExclusionState()
        If String.IsNullOrWhiteSpace(PackPath) Then Return Result
        Try
            Dim P = GetPackStateFilePath(PackPath)
            If Not IO.File.Exists(P) Then Return Result
            Dim Obj = TryParseJObject(IO.File.ReadAllText(P, Encoding.UTF8))
            If Obj Is Nothing Then Return Result
            Dim Excl = TryCast(Obj("excluded"), JArray)
            If Excl IsNot Nothing Then
                For Each Tok In Excl
                    Dim F = NormalizeFullPath(Convert.ToString(Tok))
                    If F <> "" Then Result.Excluded.Add(F)
                Next
            End If
            Dim Entries = TryCast(Obj("entries"), JObject)
            If Entries IsNot Nothing Then
                For Each Prop In Entries.Properties
                    If Prop.Value.Type <> JTokenType.String Then Continue For
                    Try
                        Dim Bytes = Convert.FromBase64String(Prop.Value.ToString())
                        If Bytes.Length > 0 Then Result.Entries(Prop.Name) = Bytes
                    Catch
                    End Try
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取模组翻译资源包状态失败")
        End Try
        Return Result
    End Function

    Private Sub SavePackStateNoLock(PackPath As String, State As PackExclusionState)
        Try
            If String.IsNullOrWhiteSpace(PackPath) Then Return
            Dim P = GetPackStateFilePath(PackPath)
            If State.Excluded.Count = 0 AndAlso State.Entries.Count = 0 Then
                If IO.File.Exists(P) Then IO.File.Delete(P)
                InvalidatePackLanguageIndex()
                Return
            End If
            IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(P))
            Dim ExclArr As New JArray()
            For Each E In State.Excluded.OrderBy(Function(X) X, StringComparer.OrdinalIgnoreCase)
                ExclArr.Add(E)
            Next
            Dim EntriesObj As New JObject()
            For Each Kv In State.Entries
                EntriesObj(Kv.Key) = Convert.ToBase64String(Kv.Value)
            Next
            Dim Obj As New JObject From {
                {"excluded", ExclArr},
                {"entries", EntriesObj}
            }
            Dim Temp = P & "." & Guid.NewGuid().ToString("N") & ".tmp"
            IO.File.WriteAllText(Temp, Obj.ToString(Formatting.None), New UTF8Encoding(False))
            If IO.File.Exists(P) Then
                IO.File.Replace(Temp, P, Nothing)
            Else
                IO.File.Move(Temp, P)
            End If
            InvalidatePackLanguageIndex()
        Catch ex As Exception
            Logger.Warn(ex, "保存模组翻译资源包状态失败")
        End Try
    End Sub

    Private Sub InvalidatePackLanguageIndex()
        SyncLock _PackLanguageIndexLock
            _PackLanguageIndexVersion += 1
        End SyncLock
    End Sub

    Private Function CountEntryTranslationKeys(NsInfo As ModTranslateNamespaceInfo, Bytes As Byte()) As Integer
        If NsInfo Is Nothing OrElse Bytes Is Nothing OrElse Bytes.Length = 0 Then Return 0
        Dim Text = Encoding.UTF8.GetString(Bytes)
        Dim Dict = If(NsInfo.Kind = 0, ParseLangJson(Text), ParseLangText(Text))
        Dim Count As Integer = 0
        For Each Kv In NsInfo.English
            If HasText(Dict, Kv.Key) Then Count += 1
        Next
        Return Count
    End Function

    Private Function CountBackupTranslationKeys(State As PackExclusionState, Info As ModTranslateFileInfo) As Integer
        If State Is Nothing OrElse Info Is Nothing Then Return 0
        Dim Count As Integer = 0
        For Each NsInfo In Info.Namespaces
            Dim EntryPath = GetZhEntryPath(NsInfo.NsName, NsInfo.Kind)
            Dim Bytes As Byte() = Nothing
            If State.Entries.TryGetValue(EntryPath, Bytes) Then
                Count += CountEntryTranslationKeys(NsInfo, Bytes)
            End If
        Next
        Return Count
    End Function

    ''' <summary>翻译完成一个模组后写入结果：正常模组写入资源包；被排除的模组只写入暂存备份，不进入资源包。</summary>
    Private Function CommitModPackWrites(PackPath As String, PackFormat As Integer, FilePath As String,
                                         PendingWrites As List(Of KeyValuePair(Of String, Byte())),
                                         ByRef PackFiles As Dictionary(Of String, Byte())) As Boolean
        Dim Full = NormalizeFullPath(FilePath)
        SyncLock _PackLock
            Dim Exclusion = LoadPackStateNoLock(PackPath)
            If Exclusion.Excluded.Contains(Full) Then
                For Each Entry In PendingWrites
                    Exclusion.Entries(Entry.Key) = Entry.Value
                Next
                Dim Current = LoadExistingPackFiles(PackPath)
                If PendingWrites.Count > 0 Then
                    For Each Entry In PendingWrites
                        Current.Remove(Entry.Key)
                    Next
                    SavePack(PackPath, Current, PackFormat)
                End If
                SavePackStateNoLock(PackPath, Exclusion)
                For Each Entry In PendingWrites
                    PackFiles(Entry.Key) = Entry.Value
                Next
                Return False
            End If
            If PendingWrites.Count = 0 Then Return True
            Dim Rest = LoadExistingPackFiles(PackPath)
            Dim StateChanged As Boolean = False
            For Each Entry In PendingWrites
                Rest(Entry.Key) = Entry.Value
                If Exclusion.Entries.Remove(Entry.Key) Then StateChanged = True
            Next
            SavePack(PackPath, Rest, PackFormat)
            If StateChanged Then SavePackStateNoLock(PackPath, Exclusion)
            PackFiles = Rest
            '其余被排除模组的暂存译文继续留作后续复用
            For Each Kv In Exclusion.Entries
                If Not PackFiles.ContainsKey(Kv.Key) Then PackFiles(Kv.Key) = Kv.Value
            Next
            Return True
        End SyncLock
    End Function

    ''' <summary>列出资源包里包含（或被排除、仍保留暂存译文）的模组，用于右侧“包含的模组译文”管理。</summary>
    Public Function GetPackMods(PackPath As String, Infos As List(Of ModTranslateFileInfo)) As List(Of ModTranslatePackMod)
        Dim Result As New List(Of ModTranslatePackMod)
        If Infos Is Nothing Then Return Result
        Dim Exclusion As PackExclusionState
        SyncLock _PackLock
            Exclusion = LoadPackStateNoLock(PackPath)
        End SyncLock
        For Each Info In Infos
            If Info Is Nothing OrElse Info.TotalKeys <= 0 Then Continue For
            Dim Full = NormalizeFullPath(Info.FilePath)
            Dim IsExcluded = Exclusion.Excluded.Contains(Full)
            Dim Keys As Integer = If(IsExcluded, CountBackupTranslationKeys(Exclusion, Info), Info.PackEntryKeys)
            If Keys <= 0 Then Continue For
            Result.Add(New ModTranslatePackMod With {
                .FilePath = Full,
                .DisplayName = If(String.IsNullOrWhiteSpace(Info.DisplayName), Info.FileName, Info.DisplayName),
                .FileName = Info.FileName,
                .Included = Not IsExcluded,
                .Keys = Keys,
                .TotalKeys = Info.TotalKeys
            })
        Next
        Result.Sort(Function(A As ModTranslatePackMod, B As ModTranslatePackMod) As Integer
                        If A.Keys <> B.Keys Then Return B.Keys.CompareTo(A.Keys)
                        Return StringComparer.CurrentCultureIgnoreCase.Compare(A.DisplayName, B.DisplayName)
                    End Function)
        Return Result
    End Function

    ''' <summary>把单个模组的译文从资源包移出，或重新加入资源包。被移出的译文会暂存在缓存目录，随时可以恢复。</summary>
    Public Function SetModPackIncluded(PackPath As String, FilePath As String, Include As Boolean,
                                       PackFormat As Integer, Optional Info As ModTranslateFileInfo = Nothing) As Boolean
        If String.IsNullOrWhiteSpace(PackPath) OrElse String.IsNullOrWhiteSpace(FilePath) Then Return False
        Dim Full = NormalizeFullPath(FilePath)
        Try
            If Info Is Nothing Then Info = InspectModFile(Full)
            If Info Is Nothing OrElse Info.Namespaces.Count = 0 Then
                EmitLog("无法修改资源包：这个模组没有可用的中文语言文件。", LogWarn)
                Return False
            End If
            Dim Title = If(String.IsNullOrWhiteSpace(Info.DisplayName), Info.FileName, Info.DisplayName)
            Dim Count As Integer = 0
            SyncLock _PackLock
                Dim Exclusion = LoadPackStateNoLock(PackPath)
                Dim Current = LoadExistingPackFiles(PackPath)
                Count = 0
                Dim Changed As Boolean = False
                If Not Include Then
                    Exclusion.Excluded.Add(Full)
                    For Each NsInfo In Info.Namespaces
                        Dim EntryPath = GetZhEntryPath(NsInfo.NsName, NsInfo.Kind)
                        Dim Bytes As Byte() = Nothing
                        If Current.TryGetValue(EntryPath, Bytes) Then
                            Exclusion.Entries(EntryPath) = Bytes
                            Current.Remove(EntryPath)
                            Count += CountEntryTranslationKeys(NsInfo, Bytes)
                            Changed = True
                        End If
                    Next
                    If Changed Then SavePack(PackPath, Current, PackFormat)
                    SavePackStateNoLock(PackPath, Exclusion)
                Else
                    Exclusion.Excluded.Remove(Full)
                    For Each NsInfo In Info.Namespaces
                        Dim EntryPath = GetZhEntryPath(NsInfo.NsName, NsInfo.Kind)
                        Dim Bytes As Byte() = Nothing
                        If Exclusion.Entries.TryGetValue(EntryPath, Bytes) Then
                            Current(EntryPath) = Bytes
                            Exclusion.Entries.Remove(EntryPath)
                            Count += CountEntryTranslationKeys(NsInfo, Bytes)
                            Changed = True
                        End If
                    Next
                    If Changed Then SavePack(PackPath, Current, PackFormat)
                    SavePackStateNoLock(PackPath, Exclusion)
                End If
            End SyncLock
            If Not Include Then
                EmitLog("已从资源包排除：" & Title & If(Count > 0, "（" & Count & " 条译文已暂存）", "") & "。", LogWarn)
            Else
                EmitLog("已将 " & Title & " 的译文加入资源包" & If(Count > 0, "（" & Count & " 条）", "") & "。", LogSuccess)
            End If
            Return True
        Catch ex As Exception
            EmitLog("修改资源包内容失败：" & ex.Message, LogError)
            Return False
        End Try
    End Function

    Private Function GetCachePath() As String
        Return IO.Path.Combine(PathCache, "ModTranslate", "Cache.json")
    End Function

    Private Function LoadCache() As Dictionary(Of String, String)
        Dim Result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Try
            Dim P = GetCachePath()
            If Not IO.File.Exists(P) Then Return Result
            Dim Text = IO.File.ReadAllText(P, Encoding.UTF8)
            Dim Obj = TryParseJObject(Text)
            If Obj Is Nothing Then Return Result
            For Each Prop In Obj.Properties
                If Prop.Value.Type = JTokenType.String Then Result(Prop.Name) = Prop.Value.ToString()
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取模组翻译缓存失败")
        End Try
        Return Result
    End Function

    Private Sub SaveCache(Cache As Dictionary(Of String, String))
        Try
            If Cache Is Nothing Then Return
            Dim P = GetCachePath()
            IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(P))
            Dim Obj As New JObject()
            For Each Kv In Cache
                Obj(Kv.Key) = Kv.Value
            Next
            Dim Temp = P & "." & Guid.NewGuid().ToString("N") & ".tmp"
            IO.File.WriteAllText(Temp, Obj.ToString(Formatting.None), New UTF8Encoding(False))
            If IO.File.Exists(P) Then
                IO.File.Replace(Temp, P, Nothing)
            Else
                IO.File.Move(Temp, P)
            End If
        Catch ex As Exception
            Logger.Warn(ex, "保存模组翻译缓存失败")
        End Try
    End Sub

    Public Function GetResourcePackFormat(Instance As McInstance) As Integer
        Try
            If Instance Is Nothing Then Return 15
            Dim Jv = Instance.JsonVersion
            If Jv IsNot Nothing Then
                Dim Pv = Jv("pack_version")
                If Pv IsNot Nothing Then
                    If TypeOf Pv Is JObject Then
                        Dim O = DirectCast(Pv, JObject)
                        Dim Major = Val(Convert.ToString(O("resource_major")))
                        If Major > 0 Then Return CInt(Major)
                        Dim Resource = Val(Convert.ToString(O("resource")))
                        If Resource > 0 Then Return CInt(Resource)
                    Else
                        Dim V = Val(Convert.ToString(Pv))
                        If V > 0 Then Return CInt(V)
                    End If
                End If
            End If
            If Instance.Version IsNot Nothing Then
                Dim Ver = Instance.Version.Vanilla
                Select Case Ver.Major
                    Case 13, 14 : Return 4
                    Case 15 : Return 5
                    Case 16 : Return If(Ver.Build <= 1, 5, 6)
                    Case 17 : Return 7
                    Case 18 : Return 8
                    Case 19 : Return If(Ver.Build >= 4, 13, If(Ver.Build = 3, 12, 9))
                    Case 20 : Return If(Ver.Build >= 5, 32, If(Ver.Build >= 3, 22, If(Ver.Build >= 2, 18, 15)))
                    Case 21 : Return If(Ver.Build >= 5, 55, If(Ver.Build >= 4, 46, If(Ver.Build >= 2, 42, 34)))
                End Select
            End If
        Catch ex As Exception
            Logger.Warn(ex, "识别资源包格式版本失败")
        End Try
        Return 15
    End Function

#End Region

#Region "自动启用资源包"

    Private Function IsBuiltinPack(Id As String) As Boolean
        If String.IsNullOrEmpty(Id) Then Return False
        Select Case Id.ToLowerInvariant()
            Case "vanilla", "fabric", "mod_resources", "forge", "neoforge"
                Return True
        End Select
        Return False
    End Function

    Public Function IsGameRunning() As Boolean
        Try
            Return McLaunchProcess IsNot Nothing AndAlso Not McLaunchProcess.HasExited
        Catch
            Return False
        End Try
    End Function

    Public Function IsResourcePackEnabled(Instance As McInstance) As Boolean
        If Instance Is Nothing Then Return False
        Try
            Dim OptionsPath = IO.Path.Combine(Instance.PathIndie, "options.txt")
            If Not IO.File.Exists(OptionsPath) Then Return False
            Dim PackId = "file/" & PackName
            For Each Line In IO.File.ReadAllLines(OptionsPath, Encoding.UTF8)
                If Not Line.StartsWith("resourcePacks:", StringComparison.OrdinalIgnoreCase) Then Continue For
                Try
                    Dim Arr = JArray.Parse(Line.Substring("resourcePacks:".Length).Trim())
                    For Each Tok In Arr
                        If String.Equals(Convert.ToString(Tok), PackId, StringComparison.OrdinalIgnoreCase) Then Return True
                    Next
                Catch
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取资源包启用状态失败")
        End Try
        Return False
    End Function

    ''' <summary>资源包管理面板顶部的启用开关：直接修改当前版本的 options.txt，不会删除资源包文件。</summary>
    Public Function SetResourcePackEnabled(Instance As McInstance, Enabled As Boolean) As Boolean
        If Instance Is Nothing Then Return False
        If IsGameRunning() Then
            EmitLog("检测到游戏正在运行，无法修改资源包启用状态，请退出游戏后再试。", LogWarn)
            Return False
        End If
        If Enabled Then
            Dim PackPath = IO.Path.Combine(Instance.PathIndie, "resourcepacks", PackName)
            If Not IO.File.Exists(PackPath) Then
                EmitLog("资源包还没有生成，请先翻译至少一个模组。", LogWarn)
                Return False
            End If
            EnableResourcePack(Instance.PathIndie, PackName)
            Return IsResourcePackEnabled(Instance)
        Else
            DisableResourcePack(Instance.PathIndie, PackName)
            Return Not IsResourcePackEnabled(Instance)
        End If
    End Function

    Private Sub DisableResourcePack(IndiePath As String, SpackName As String)
        Try
            Dim OptionsPath = IO.Path.Combine(IndiePath, "options.txt")
            If Not IO.File.Exists(OptionsPath) Then
                EmitLog("未找到 options.txt，无法修改资源包启用状态。", LogWarn)
                Return
            End If
            Dim PackId = "file/" & SpackName
            Dim Original = IO.File.ReadAllText(OptionsPath, Encoding.UTF8)
            Dim Lines As New List(Of String)(Original.Replace(vbCrLf, vbLf).Split(ChrW(10)))
            Dim Changed As Boolean = False
            Dim FoundLine As Boolean = False
            For i = 0 To Lines.Count - 1
                Dim Line = Lines(i)
                If Not Line.StartsWith("resourcePacks:", StringComparison.OrdinalIgnoreCase) Then Continue For
                FoundLine = True
                Try
                    Dim Arr = JArray.Parse(Line.Substring("resourcePacks:".Length).Trim())
                    Dim Removed As Boolean = False
                    For j = Arr.Count - 1 To 0 Step -1
                        If String.Equals(Convert.ToString(Arr(j)), PackId, StringComparison.OrdinalIgnoreCase) Then
                            Arr.RemoveAt(j)
                            Removed = True
                        End If
                    Next
                    If Removed Then
                        Lines(i) = "resourcePacks:" & Arr.ToString(Formatting.None)
                        Changed = True
                    End If
                Catch
                End Try
            Next
            If Not Changed Then
                If FoundLine Then EmitLog("资源包当前没有启用，无需停用。", LogInfo)
                Return
            End If
            Dim TempPath = OptionsPath & "." & Guid.NewGuid().ToString("N") & ".tmp"
            IO.File.WriteAllText(TempPath, String.Join(vbCrLf, Lines), New UTF8Encoding(False))
            IO.File.Replace(TempPath, OptionsPath, Nothing)
            EmitLog("已停用资源包：" & SpackName & "（译文和资源包文件仍保留，随时可以重新开启）。", LogSuccess)
        Catch ex As Exception
            EmitLog("停用资源包失败：" & ex.Message, LogWarn)
        End Try
    End Sub

    Private Sub EnableResourcePack(IndiePath As String, PackName As String)
        Try
            Dim GameRunning As Boolean = IsGameRunning()
            If GameRunning Then
                EmitLog("检测到游戏正在运行，资源包已生成；为免退出时配置被覆盖，未自动修改 options.txt，请在游戏内手动启用「" & PackName & "」。", LogWarn)
                Return
            End If
            Dim OptionsPath = IO.Path.Combine(IndiePath, "options.txt")
            If Not IO.File.Exists(OptionsPath) Then
                EmitLog("未找到 options.txt，无法自动启用资源包，请进入游戏手动启用。", LogWarn)
                Return
            End If
            Dim PackId = "file/" & PackName
            Dim Original = IO.File.ReadAllText(OptionsPath, Encoding.UTF8)
            Dim Lines As New List(Of String)(Original.Replace(vbCrLf, vbLf).Split(ChrW(10)))
            Dim Found As Boolean = False
            Dim HadResourceLine As Boolean = False
            Dim Changed As Boolean = False

            For i = 0 To Lines.Count - 1
                Dim Line = Lines(i)
                If Line.StartsWith("resourcePacks:", StringComparison.OrdinalIgnoreCase) Then
                    HadResourceLine = True
                    Dim Raw = Line.Substring("resourcePacks:".Length).Trim()
                    Dim Values As New List(Of String)
                    Try
                        Dim Arr = JArray.Parse(Raw)
                        For Each Tok In Arr
                            Values.Add(Convert.ToString(Tok))
                        Next
                    Catch
                    End Try
                    If Values.Any(Function(V) String.Equals(V, PackId, StringComparison.OrdinalIgnoreCase)) Then
                        Found = True
                    Else
                        If Values.Count = 0 Then Values.Add("vanilla")
                        Dim InsertAt As Integer = 0
                        While InsertAt < Values.Count AndAlso IsBuiltinPack(Values(InsertAt))
                            InsertAt += 1
                        End While
                        Values.Insert(InsertAt, PackId)
                        Lines(i) = "resourcePacks:" & NewStringArray(Values).ToString(Formatting.None)
                        Changed = True
                    End If
                ElseIf Line.StartsWith("incompatibleResourcePacks:", StringComparison.OrdinalIgnoreCase) Then
                    Try
                        Dim Raw = Line.Substring("incompatibleResourcePacks:".Length).Trim()
                        Dim Arr = JArray.Parse(Raw)
                        Dim Removed = False
                        For j = Arr.Count - 1 To 0 Step -1
                            If String.Equals(Convert.ToString(Arr(j)), PackId, StringComparison.OrdinalIgnoreCase) Then
                                Arr.RemoveAt(j)
                                Removed = True
                            End If
                        Next
                        If Removed Then
                            Lines(i) = "incompatibleResourcePacks:" & Arr.ToString(Formatting.None)
                            Changed = True
                        End If
                    Catch
                    End Try
                End If
            Next

            If Not Found AndAlso Not HadResourceLine Then
                Dim NewLine = "resourcePacks:" & NewStringArray({"vanilla", PackId}).ToString(Formatting.None)
                If Lines.Count > 0 AndAlso Lines(Lines.Count - 1) = "" Then
                    Lines.Insert(Lines.Count - 1, NewLine)
                Else
                    Lines.Add(NewLine)
                End If
                Changed = True
            End If
            If Not Changed Then
                If Found Then EmitLog("资源包已经在选项中最底层启用，进入游戏后生效。", LogSuccess)
                Return
            End If

            Dim NewText = String.Join(vbCrLf, Lines)
            Dim TempPath = OptionsPath & "." & Guid.NewGuid().ToString("N") & ".tmp"
            IO.File.WriteAllText(TempPath, NewText, New UTF8Encoding(False))
            IO.File.Replace(TempPath, OptionsPath, Nothing)
            If Found Then
                EmitLog("资源包已在选项中最底层启用，进入游戏后生效。", LogSuccess)
            Else
                EmitLog("已把资源包放到选项最底层并自动启用，进入游戏后生效。", LogSuccess)
            End If
        Catch ex As Exception
            EmitLog("自动启用资源包失败：" & ex.Message & "（可在游戏内手动启用「" & PackName & "」）", LogWarn)
        End Try
    End Sub

#End Region

End Module