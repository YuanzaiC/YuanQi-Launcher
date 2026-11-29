Imports System.Collections.Concurrent
Imports System.Security.Cryptography
Imports Newtonsoft.Json.Linq

''' <summary>
''' 下载页社区资源的标题与简介翻译。只处理实际进入视口并已实例化的列表项，标题优先于简介。
''' 翻译结果同时保存在内存和 YQL\Cache\Net\Translation 中，原文不变时会直接复用。
''' </summary>
Friend Module ModResourceTranslation

    Private Const SettingEnabledKey As String = "ToolDownloadCommunityTranslate"
    Private Const LegacySettingModeKey As String = "ToolDownloadCommunityTranslateMode"
    Private Const LegacySettingTitleKey As String = "ToolDownloadCommunityTranslateTitle"
    Private Const LegacySettingDescriptionKey As String = "ToolDownloadCommunityTranslateDescription"
    Private Const SettingTitleModeKey As String = "ToolDownloadCommunityTranslateTitleMode"
    Private Const SettingDescriptionModeKey As String = "ToolDownloadCommunityTranslateDescriptionMode"
    Private Const SettingSplitMigrationKey As String = "ToolDownloadCommunityTranslateSplitModesMigrated"
    Private Const TranslateApi As String = "https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&from=en&to=zh-Hans"
    Private Const DebounceMilliseconds As Integer = 180
    Private Const TitleBatchSize As Integer = 24
    Private Const DescriptionBatchSize As Integer = 10
    Private Const BatchMaxCharacters As Integer = 14000
    Private Const SingleTextMaxCharacters As Integer = 9500
    Private Const MemoryCacheLimit As Integer = 512

    Private Enum TranslationField
        Title
        Description
    End Enum

    Private Enum TranslationMode
        [All] = 0
        HoverOnly = 1
        NonHoverOnly = 2
        None = 3
    End Enum

    Private NotInheritable Class TranslationRequest
        Friend ReadOnly Item As WeakReference(Of MyResourceItem)
        Friend ReadOnly Project As ResourceProject
        Friend ReadOnly Source As String
        Friend ReadOnly Field As TranslationField
        Friend ReadOnly Generation As Integer

        Friend Sub New(Item As MyResourceItem, Project As ResourceProject, Source As String, Field As TranslationField, Generation As Integer)
            Me.Item = New WeakReference(Of MyResourceItem)(Item)
            Me.Project = Project
            Me.Source = Source
            Me.Field = Field
            Me.Generation = Generation
        End Sub
    End Class

    Private ReadOnly PendingLock As New Object()
    Private ReadOnly TrackedLock As New Object()
    Private ReadOnly TitleQueue As New List(Of TranslationRequest)
    Private ReadOnly DescriptionQueue As New List(Of TranslationRequest)
    Private ReadOnly TrackedItems As New List(Of WeakReference(Of MyResourceItem))
    Private ReadOnly PendingSignal As New AutoResetEvent(False)
    Private ReadOnly MemoryCache As New ConcurrentDictionary(Of String, String)(StringComparer.Ordinal)
    Private WorkerStarted As Integer
    Private SettingsGeneration As Integer
    Private ReadOnly MigrationLock As New Object()
    Private MigrationChecked As Boolean

    ''' <summary>将已创建的列表项纳入翻译调度。未开启开关时只跟踪控件，不发起翻译。</summary>
    Friend Sub Queue(Item As MyResourceItem, Project As ResourceProject)
        If Item Is Nothing OrElse Project Is Nothing Then Return
        RunInUi(
        Sub()
            TrackItem(Item)
            EnsureSettingsMigrated()
            If Not IsEnabled() Then Return
            If Not ReferenceEquals(Item.Tag, Project) Then Return
            QueueTargetsOnUi(Item, Project)
        End Sub)
    End Sub

    ''' <summary>列表项鼠标进入或离开时，按当前翻译模式重新判断是否需要排队。</summary>
    Friend Sub OnItemPointerChanged(Item As MyResourceItem, IsHovered As Boolean)
        If Item Is Nothing Then Return
        RunInUi(
        Sub()
            TrackItem(Item)
            EnsureSettingsMigrated()
            Dim Project As ResourceProject = TryCast(Item.Tag, ResourceProject)
            If Project Is Nothing Then Return

            '先立即切换原文/缓存译文，再决定是否需要发请求；不能等网络结果回来才响应悬浮。
            UpdateItemTranslationDisplay(Item)
            If Not IsEnabled() Then
                CancelPendingForItem(Item, Project)
                SetAllItemLoading(Item, False)
                Return
            End If

            '名称和详情模式互相独立：一个字段因悬浮状态取消时，不能把另一个字段的请求一起取消。
            UpdateFieldQueueStateOnUi(Item, Project, TranslationField.Title, IsHovered)
            UpdateFieldQueueStateOnUi(Item, Project, TranslationField.Description, IsHovered)
        End Sub)
    End Sub

    ''' <summary>任一翻译设置改变时，作废旧请求并按新设置重新调度当前仍存在的列表项。</summary>
    Friend Sub OnSettingChanged(Value As Object)
        EnsureSettingsMigrated()
        Interlocked.Increment(SettingsGeneration)
        Dim Requests As List(Of TranslationRequest) = TakeAllPendingRequests()
        For Each Request In Requests
            SetLoading(Request, False)
        Next
        RunInUi(
        Sub()
            For Each Item In GetTrackedItems()
                If Item Is Nothing Then Continue For
                SetAllItemLoading(Item, False)
                If Not IsEnabled() Then
                    Item.SetTitleTranslationVisible(False)
                    Item.SetDescriptionTranslationVisible(False)
                    Continue For
                End If

                '先统一恢复原文，再按新模式决定哪些缓存译文可以显示。
                Item.SetTitleTranslationVisible(False)
                Item.SetDescriptionTranslationVisible(False)
                If Not IsFieldTargeted(TranslationField.Title) Then Item.ClearTitleTranslation()
                If Not IsFieldTargeted(TranslationField.Description) Then Item.ClearDescriptionTranslation()
                Dim Project As ResourceProject = TryCast(Item.Tag, ResourceProject)
                If Project Is Nothing Then Continue For
                QueueTargetsOnUi(Item, Project)
            Next
        End Sub)
    End Sub

    Private Function IsEnabled() As Boolean
        Try
            Return Settings.Get(Of Boolean)(SettingEnabledKey)
        Catch
            Return False
        End Try
    End Function

    ' <summary>把旧版「统一模式 + 名称/详情开关」一次性迁移成两个独立模式。</summary>
    Private Sub EnsureSettingsMigrated()
        SyncLock MigrationLock
            If MigrationChecked Then Return
            MigrationChecked = True
            Try
                If Settings.Get(Of Boolean)(SettingSplitMigrationKey) Then Return
                Dim LegacyMode As Integer = Convert.ToInt32(Settings.Get(Of Integer)(LegacySettingModeKey))
                If LegacyMode < 0 OrElse LegacyMode > CInt(TranslationMode.NonHoverOnly) Then LegacyMode = CInt(TranslationMode.All)
                Dim TitleMode As TranslationMode = If(Settings.Get(Of Boolean)(LegacySettingTitleKey), CType(LegacyMode, TranslationMode), TranslationMode.None)
                Dim DescriptionMode As TranslationMode = If(Settings.Get(Of Boolean)(LegacySettingDescriptionKey), CType(LegacyMode, TranslationMode), TranslationMode.None)
                Settings.Set(SettingTitleModeKey, CInt(TitleMode))
                Settings.Set(SettingDescriptionModeKey, CInt(DescriptionMode))
                Settings.Set(SettingSplitMigrationKey, True)
            Catch ex As Exception
                MigrationChecked = False
                Logger.Warn(ex, "迁移社区资源翻译模式失败")
            End Try
        End SyncLock
    End Sub

    Private Function GetMode(Field As TranslationField) As TranslationMode
        Try
            Dim Value As Integer = Convert.ToInt32(Settings.Get(Of Integer)(If(Field = TranslationField.Title, SettingTitleModeKey, SettingDescriptionModeKey)))
            Select Case Value
                Case 1
                    Return TranslationMode.HoverOnly
                Case 2
                    Return TranslationMode.NonHoverOnly
                Case 3
                    Return TranslationMode.None
                Case Else
                    Return TranslationMode.All
            End Select
        Catch
            Return TranslationMode.All
        End Try
    End Function

    Private Function IsFieldTargeted(Field As TranslationField) As Boolean
        Return GetMode(Field) <> TranslationMode.None
    End Function

    Private Function FieldMatchesMode(Field As TranslationField, IsHovered As Boolean) As Boolean
        Select Case GetMode(Field)
            Case TranslationMode.HoverOnly
                Return IsHovered
            Case TranslationMode.NonHoverOnly
                Return Not IsHovered
            Case TranslationMode.None
                Return False
            Case Else
                Return True
        End Select
    End Function

    Private Sub UpdateFieldQueueStateOnUi(Item As MyResourceItem, Project As ResourceProject, Field As TranslationField, IsHovered As Boolean)
        If IsFieldTargeted(Field) AndAlso FieldMatchesMode(Field, IsHovered) Then
            QueueField(Item, Project, Field, GetItemOriginalText(Item, Field))
        Else
            CancelPendingForItem(Item, Project, Field)
            SetItemLoading(Item, Field, False)
        End If
    End Sub

    Private Sub QueueTargetsOnUi(Item As MyResourceItem, Project As ResourceProject)
        If Not IsEnabled() OrElse Not ReferenceEquals(Item.Tag, Project) Then Return
        UpdateFieldQueueStateOnUi(Item, Project, TranslationField.Title, Item.TranslationHovered)
        UpdateFieldQueueStateOnUi(Item, Project, TranslationField.Description, Item.TranslationHovered)
    End Sub

    Private Sub QueueField(Item As MyResourceItem, Project As ResourceProject, Field As TranslationField, Text As String)
        If Not IsEnabled() OrElse Not IsFieldTargeted(Field) OrElse Not FieldMatchesMode(Field, Item.TranslationHovered) Then Return
        If String.IsNullOrWhiteSpace(Text) Then Return
        Dim Source As String = Text.Trim()
        If Source.Length > SingleTextMaxCharacters OrElse Not NeedsTranslation(Source) Then Return

        Dim Request As New TranslationRequest(Item, Project, Source, Field, SettingsGeneration)
        Dim Cached As String = GetCached(CacheKey(Request))
        If Cached <> "" Then
            ApplyTranslation(Request, Cached)
            Return
        End If
        If IsPending(Request) Then Return

        '先点亮标记再加入队列，避免工作线程恰好很快完成时把新标记重新点亮。
        SetLoading(Request, True)
        SyncLock PendingLock
            If IsPendingLocked(Request) Then Return
            If Field = TranslationField.Title Then
                TitleQueue.Add(Request)
            Else
                DescriptionQueue.Add(Request)
            End If
        End SyncLock
        EnsureWorker()
    End Sub

    Private Sub EnsureWorker()
        If Interlocked.CompareExchange(WorkerStarted, 1, 0) = 0 Then
            Dim Worker As New Thread(AddressOf WorkerLoop) With {
                .Name = "Community Resource Translator",
                .IsBackground = True
            }
            Worker.Start()
        End If
        PendingSignal.Set()
    End Sub

    Private Sub WorkerLoop()
        Do
            PendingSignal.WaitOne()
            Thread.Sleep(DebounceMilliseconds)
            Do
                '每一轮都重新检查标题队列，保证后续进入视口的标题仍排在旧简介之前。
                Dim Titles = TakeBatch(TranslationField.Title, TitleBatchSize)
                If Titles.Count > 0 Then
                    ProcessBatch(Titles)
                    Continue Do
                End If

                Dim Descriptions = TakeBatch(TranslationField.Description, DescriptionBatchSize)
                If Descriptions.Count > 0 Then
                    ProcessBatch(Descriptions)
                    Continue Do
                End If

                Exit Do
            Loop
        Loop
    End Sub

    Private Function TakeBatch(Field As TranslationField, MaxCount As Integer) As List(Of TranslationRequest)
        Dim Result As New List(Of TranslationRequest)
        SyncLock PendingLock
            Dim SourceQueue = If(Field = TranslationField.Title, TitleQueue, DescriptionQueue)
            Dim Characters As Integer = 0
            While SourceQueue.Count > 0 AndAlso Result.Count < MaxCount
                Dim Request As TranslationRequest = SourceQueue(0)
                If Result.Count > 0 AndAlso Characters + Request.Source.Length > BatchMaxCharacters Then Exit While
                SourceQueue.RemoveAt(0)
                Result.Add(Request)
                Characters += Request.Source.Length
            End While
        End SyncLock
        Return Result
    End Function

    Private Sub ProcessBatch(Requests As List(Of TranslationRequest))
        Dim Sources = Requests.Select(Function(R) R.Source).Distinct(StringComparer.Ordinal).ToList()
        Dim Results = RequestTranslations(Sources)
        For Each Request In Requests
            Dim Translation As String = Nothing
            If Results.TryGetValue(Request.Source, Translation) AndAlso Not String.IsNullOrWhiteSpace(Translation) Then
                PutCached(CacheKey(Request), Translation)
                ApplyTranslation(Request, Translation)
            Else
                SetLoading(Request, False)
            End If
        Next
    End Sub

    Private Function RequestTranslations(Sources As List(Of String)) As Dictionary(Of String, String)
        Dim Result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        If Sources Is Nothing OrElse Sources.Count = 0 Then Return Result

        Try
            Dim ApiKey As String = ModSecret.TranslatorApiKey
            If String.IsNullOrWhiteSpace(ApiKey) Then Return Result

            Dim RequestArray As New JArray
            For Each Source In Sources
                RequestArray.Add(New JObject From {{"Text", Source}})
            Next
            Dim Headers As String(,) = {{"Ocp-Apim-Subscription-Key", ApiKey}}
            Dim Raw As String = NetRequestByClient(TranslateApi, HttpMethod.Post, RequestArray.ToString(Newtonsoft.Json.Formatting.None),
                                                   "application/json; charset=UTF-8", "application/json", 18000, Headers,
                                                   RequireJson:=True, Encoding:=Encoding.UTF8, MakeLog:=False)
            Dim Response As JArray = JArray.Parse(Raw)
            For Index = 0 To Math.Min(Sources.Count, Response.Count) - 1
                Try
                    Dim Translated As String = Convert.ToString(Response(Index)("translations")(0)("text"))
                    If Not String.IsNullOrWhiteSpace(Translated) Then Result(Sources(Index)) = Translated.Trim()
                Catch
                    '某一项没有翻译结果时不影响同批次其他项目。
                End Try
            Next
        Catch ex As Exception
            '翻译失败时保留原文，不弹通知；异常中也不会记录请求头或密钥。
            Logger.Trace("社区资源微软翻译请求失败：" & ex.GetType().Name)
        End Try
        Return Result
    End Function

    Private Sub ApplyTranslation(Request As TranslationRequest, Translation As String)
        RunInUi(
        Sub()
            Dim Item As MyResourceItem = Nothing
            If Not Request.Item.TryGetTarget(Item) OrElse Item Is Nothing Then Return
            If Not ReferenceEquals(Item.Tag, Request.Project) Then Return

            SetItemLoading(Item, Request.Field, False)
            If String.IsNullOrWhiteSpace(Translation) Then Return

            Dim CurrentSource As String = GetItemOriginalText(Item, Request.Field).Trim()
            If Not IsEnabled() OrElse
               Request.Generation <> SettingsGeneration OrElse
               Not IsFieldTargeted(Request.Field) OrElse
               Not String.Equals(CurrentSource, Request.Source, StringComparison.Ordinal) Then Return

            If Request.Field = TranslationField.Title Then
                Item.SetTitleTranslation(Translation)
            Else
                Item.SetDescriptionTranslation(Translation)
            End If
            '即使请求完成时鼠标已经移开，也保留译文；这里只决定当前是否显示。
            UpdateItemTranslationDisplay(Item)
        End Sub)
    End Sub

    Private Sub SetLoading(Request As TranslationRequest, Loading As Boolean)
        RunInUi(
        Sub()
            Dim Item As MyResourceItem = Nothing
            If Not Request.Item.TryGetTarget(Item) OrElse Item Is Nothing Then Return
            If Not ReferenceEquals(Item.Tag, Request.Project) Then Return
            SetItemLoading(Item, Request.Field, Loading)
        End Sub)
    End Sub

    Private Sub SetItemLoading(Item As MyResourceItem, Field As TranslationField, Loading As Boolean)
        If Field = TranslationField.Title Then
            Item.SetTitleTranslating(Loading)
        Else
            Item.SetDescriptionTranslating(Loading)
        End If
    End Sub

    Private Sub SetAllItemLoading(Item As MyResourceItem, Loading As Boolean)
        SetItemLoading(Item, TranslationField.Title, Loading)
        SetItemLoading(Item, TranslationField.Description, Loading)
    End Sub

    ''' <summary>按当前开关、翻译目标和悬浮模式更新标题与详情的显示，不修改原文。</summary>
    Private Sub UpdateItemTranslationDisplay(Item As MyResourceItem)
        If Not IsEnabled() Then
            Item.SetTitleTranslationVisible(False)
            Item.SetDescriptionTranslationVisible(False)
            Return
        End If
        Item.SetTitleTranslationVisible(IsFieldTargeted(TranslationField.Title) AndAlso FieldMatchesMode(TranslationField.Title, Item.TranslationHovered))
        Item.SetDescriptionTranslationVisible(IsFieldTargeted(TranslationField.Description) AndAlso FieldMatchesMode(TranslationField.Description, Item.TranslationHovered))
    End Sub

    Private Function GetItemOriginalText(Item As MyResourceItem, Field As TranslationField) As String
        Return If(Field = TranslationField.Title, Item.OriginalTitle, Item.OriginalDescription)
    End Function

    Private Function CacheKey(Request As TranslationRequest) As String
        Return If(Request.Field = TranslationField.Title, "T|", "D|") & Request.Source
    End Function

    Private Function GetCached(Key As String) As String
        Dim Value As String = Nothing
        If MemoryCache.TryGetValue(Key, Value) Then Return Value
        Try
            Dim Path As String = CachePath(Key)
            If FileUtils.Exists(Path) Then
                Value = FileUtils.ReadAsString(Path, Encoding.UTF8).Trim()
                If Value <> "" Then
                    PutMemoryCache(Key, Value)
                    Return Value
                End If
            End If
        Catch
        End Try
        Return ""
    End Function

    Private Sub PutCached(Key As String, Value As String)
        If String.IsNullOrWhiteSpace(Value) Then Return
        PutMemoryCache(Key, Value)
        Try
            Dim Path As String = CachePath(Key)
            DirectoryUtils.Create(IO.Path.GetDirectoryName(Path))
            IO.File.WriteAllText(Path, Value, New UTF8Encoding(False))
            CacheManager.NoteNetCacheWrite()
        Catch
            '缓存写入失败不影响当前翻译结果。
        End Try
    End Sub

    Private Sub PutMemoryCache(Key As String, Value As String)
        If MemoryCache.Count >= MemoryCacheLimit Then MemoryCache.Clear()
        MemoryCache(Key) = Value
    End Sub

    Private Function CachePath(Key As String) As String
        Using Sha As SHA256 = SHA256.Create()
            Dim Hash As String = BitConverter.ToString(Sha.ComputeHash(Encoding.UTF8.GetBytes(Key))).Replace("-", "").ToLowerInvariant()
            Return PathCache & "Net\Translation\" & Hash & ".txt"
        End Using
    End Function

    Private Sub TrackItem(Item As MyResourceItem)
        SyncLock TrackedLock
            For Index = TrackedItems.Count - 1 To 0 Step -1
                Dim Target As MyResourceItem = Nothing
                If Not TrackedItems(Index).TryGetTarget(Target) Then
                    TrackedItems.RemoveAt(Index)
                ElseIf ReferenceEquals(Target, Item) Then
                    Return
                End If
            Next
            TrackedItems.Add(New WeakReference(Of MyResourceItem)(Item))
        End SyncLock
    End Sub

    Private Function GetTrackedItems() As List(Of MyResourceItem)
        Dim Result As New List(Of MyResourceItem)
        SyncLock TrackedLock
            For Index = TrackedItems.Count - 1 To 0 Step -1
                Dim Target As MyResourceItem = Nothing
                If TrackedItems(Index).TryGetTarget(Target) Then
                    Result.Add(Target)
                Else
                    TrackedItems.RemoveAt(Index)
                End If
            Next
        End SyncLock
        Return Result
    End Function

    Private Function TakeAllPendingRequests() As List(Of TranslationRequest)
        Dim Requests As New List(Of TranslationRequest)
        SyncLock PendingLock
            Requests.AddRange(TitleQueue)
            Requests.AddRange(DescriptionQueue)
            TitleQueue.Clear()
            DescriptionQueue.Clear()
        End SyncLock
        Return Requests
    End Function

    Private Sub CancelPendingForItem(Item As MyResourceItem, Project As ResourceProject, Optional Field As TranslationField? = Nothing)
        Dim Requests As New List(Of TranslationRequest)
        SyncLock PendingLock
            Dim PendingQueues As New List(Of List(Of TranslationRequest)) From {TitleQueue, DescriptionQueue}
            For Each PendingQueue As List(Of TranslationRequest) In PendingQueues
                For Index = PendingQueue.Count - 1 To 0 Step -1
                    Dim Target As MyResourceItem = Nothing
                    Dim Request As TranslationRequest = PendingQueue(Index)
                    If Field.HasValue AndAlso Request.Field <> Field.Value Then Continue For
                    If Request.Item.TryGetTarget(Target) AndAlso ReferenceEquals(Target, Item) AndAlso ReferenceEquals(Request.Project, Project) Then
                        Requests.Add(Request)
                        PendingQueue.RemoveAt(Index)
                    End If
                Next
            Next
        End SyncLock
        For Each Request In Requests
            SetLoading(Request, False)
        Next
    End Sub

    Private Function IsPending(Request As TranslationRequest) As Boolean
        SyncLock PendingLock
            Return IsPendingLocked(Request)
        End SyncLock
    End Function

    Private Function IsPendingLocked(Request As TranslationRequest) As Boolean
        Return IsSameRequestInQueue(TitleQueue, Request) OrElse IsSameRequestInQueue(DescriptionQueue, Request)
    End Function

    Private Function IsSameRequestInQueue(Queue As List(Of TranslationRequest), Request As TranslationRequest) As Boolean
        Dim Target As MyResourceItem = Nothing
        Dim RequestTarget As MyResourceItem = Nothing
        If Not Request.Item.TryGetTarget(RequestTarget) Then Return False
        For Each Existing In Queue
            If Existing.Field <> Request.Field OrElse Not String.Equals(Existing.Source, Request.Source, StringComparison.Ordinal) Then Continue For
            If Not ReferenceEquals(Existing.Project, Request.Project) Then Continue For
            If Existing.Item.TryGetTarget(Target) AndAlso ReferenceEquals(Target, RequestTarget) Then Return True
        Next
        Return False
    End Function

    ''' <summary>只要含有常用中文汉字就跳过该字段；没有汉字但有字母时才需要翻译。</summary>
    Private Function NeedsTranslation(Text As String) As Boolean
        Dim HasLetter As Boolean = False
        For Each Character In Text
            Dim Code As Integer = AscW(Character)
            If (Code >= &H3400 AndAlso Code <= &H4DBF) OrElse
               (Code >= &H4E00 AndAlso Code <= &H9FFF) OrElse
               (Code >= &HF900 AndAlso Code <= &HFAFF) Then Return False
            If Char.IsLetter(Character) Then HasLetter = True
        Next
        Return HasLetter
    End Function

End Module

