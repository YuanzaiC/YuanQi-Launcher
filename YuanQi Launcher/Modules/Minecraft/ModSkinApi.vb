Imports System.Net
Imports Newtonsoft.Json.Linq

''' <summary>
''' 微软正版档案接口：上传皮肤、切换披风。
''' <para/>
''' 这里只做「发请求 + 把结果说清楚」，按钮状态、动画、提示都归界面层管。
''' 所有方法都可以在后台线程调用；令牌失效时返回 NeedRelogin，由调用方决定要不要重登。
''' </summary>
Public Module ModSkinApi

#Region "结果"

    Public Structure SkinOpOutcome
        ''' <summary>这次操作是否成功。</summary>
        Public Ok As Boolean
        ''' <summary>给用户看的一句话；成功时为空。</summary>
        Public Message As String
        ''' <summary>令牌失效，需要重新走一次微软登录。</summary>
        Public NeedRelogin As Boolean
        ''' <summary>操作之后最新的玩家档案 JSON（用来刷新缓存与披风列表）。</summary>
        Public ProfileJson As String
    End Structure

    ''' <summary>一个披风条目。</summary>
    Public Class CapeInfo
        Public Id As String
        ''' <summary>微软给的原名（alias），没收录中文时直接显示它。</summary>
        Public AliasName As String
        ''' <summary>显示名（中文映射后的）。</summary>
        Public Name As String
        Public Url As String
        Public Active As Boolean
    End Class

#End Region

#Region "披风名"

    ''' <summary>
    ''' 微软的披风 alias 并不统一（有连字符、有空格、有大小写差异），
    ''' 这张表按 alias 原文精确匹配，没收录的显示原名。
    ''' </summary>
    Private ReadOnly CapeNames As New Dictionary(Of String, String) From {
        {"Migrator", "迁移者披风"}, {"MapMaker", "Realms 地图制作者披风"}, {"Moderator", "Mojira 管理员披风"},
        {"Translator-Chinese", "Crowdin 中文翻译者披风"}, {"Translator", "Crowdin 翻译者披风"}, {"Cobalt", "Cobalt 披风"},
        {"Vanilla", "原版披风"}, {"Minecon2011", "Minecon 2011 参与者披风"}, {"Minecon2012", "Minecon 2012 参与者披风"},
        {"Minecon2013", "Minecon 2013 参与者披风"}, {"Minecon2015", "Minecon 2015 参与者披风"},
        {"Minecon2016", "Minecon 2016 参与者披风"}, {"Cherry Blossom", "樱花披风"},
        {"15th Anniversary", "15 周年纪念披风"}, {"Purple Heart", "紫色心形披风"}, {"Follower's", "追随者披风"},
        {"MCC 15th Year", "MCC 15 周年披风"}, {"Minecraft Experience", "村民救援披风"},
        {"Mojang Office", "Mojang 办公室披风"}, {"Home", "家园披风"}, {"Menace", "入侵披风"}, {"Yearn", "渴望披风"},
        {"Common", "普通披风"}, {"Pan", "薄煎饼披风"}, {"Founder's", "创始人披风"}, {"Copper", "铜披风"},
        {"Zombie Horse", "僵尸马披风"}, {"Builder", "建造者披风"}, {"Crafter", "工匠披风"}, {"Aurora", "极光披风"},
        {"Mojang", "Mojang 披风"}, {"Realms", "Realms 披风"}, {"PurpleHeart", "紫色心形披风"},
        {"Sniffer", "嗅探兽披风"}, {"MinecraftFestival", "Minecraft 节披风"}
    }

    ''' <summary>把 alias 翻成中文；没有收录时返回原名。</summary>
    Public Function CapeDisplayName(CapeAlias As String) As String
        If String.IsNullOrWhiteSpace(CapeAlias) Then Return "披风"
        Dim Hit As String = Nothing
        If CapeNames.TryGetValue(CapeAlias, Hit) Then Return Hit
        '有些 alias 大小写或连字符不一致，宽松再找一次
        Dim Key As String = CapeAlias.Replace(" ", "").Replace("-", "").ToLowerInvariant()
        For Each Pair In CapeNames
            If Pair.Key.Replace(" ", "").Replace("-", "").ToLowerInvariant() = Key Then Return Pair.Value
        Next
        Return CapeAlias
    End Function

#End Region

#Region "令牌与档案"

    ''' <summary>取当前微软账户的 Minecraft AccessToken；没有就返回空串。</summary>
    Public Function CurrentMsToken() As String
        Dim Token As String = ""
        Try
            Token = McLoginMsLoader.Output.AccessToken
        Catch ex As Exception
        End Try
        If String.IsNullOrWhiteSpace(Token) Then Token = Settings.Get(Of String)("CacheMsV2Access")
        Return If(Token, "").Trim
    End Function

    ''' <summary>取一份最新的玩家档案 JSON；失败返回空串。</summary>
    Public Function GetProfileJson() As String
        Try
            Dim Token As String = CurrentMsToken()
            If Token = "" Then Return ""
            Return NetRequestByClientMultiple("https://api.minecraftservices.com/minecraft/profile",
                ContentType:="application/json", ThreadCount:=2,
                Headers:={{"Authorization", "Bearer " & Token}}, RequireJson:=True)
        Catch ex As Exception
            Logger.Warn(ex, "读取玩家档案失败")
            Return ""
        End Try
    End Function

    ''' <summary>把档案 JSON 里的角色名解析出来；解析不到返回空串。</summary>
    Public Function GetProfileName(ProfileJson As String) As String
        Try
            If String.IsNullOrWhiteSpace(ProfileJson) Then Return ""
            Dim Root As JObject = ProfileJson.DeserializeJson()
            If Root Is Nothing Then Return ""
            Return If(Root("name")?.ToString, "").Trim
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>把档案 JSON 里的披风列表解析出来（按接口返回顺序）。</summary>
    Public Function ParseCapes(ProfileJson As String) As List(Of CapeInfo)
        Dim Result As New List(Of CapeInfo)
        Try
            If String.IsNullOrWhiteSpace(ProfileJson) Then Return Result
            Dim Root As JObject = ProfileJson.DeserializeJson()
            If Root Is Nothing OrElse Root("capes") Is Nothing Then Return Result
            For Each Node As JToken In Root("capes")
                Dim CapeAlias As String = If(Node("alias")?.ToString, "").Trim
                Result.Add(New CapeInfo With {
                    .Id = If(Node("id")?.ToString, "").Trim,
                    .AliasName = CapeAlias,
                    .Name = CapeDisplayName(CapeAlias),
                    .Url = If(Node("url")?.ToString, "").Trim,
                    .Active = String.Equals(If(Node("state")?.ToString, ""), "ACTIVE", StringComparison.OrdinalIgnoreCase)
                })
            Next
        Catch ex As Exception
            Logger.Warn(ex, "解析披风列表失败")
        End Try
        Return Result
    End Function

    ''' <summary>重新走一次微软登录（令牌过期时用）。返回是否成功。</summary>
    Public Function Relogin() As Boolean
        Try
            McLoginMsLoader.Start(PageLoginMsSkin.GetLoginData(), IsForceRestart:=True)
            McLoginMsLoader.WaitForExit()
            Return McLoginMsLoader.State = LoadState.Finished
        Catch ex As Exception
            Logger.Warn(ex, "重新登录失败")
            Return False
        End Try
    End Function

#End Region

#Region "上传皮肤"

    ''' <summary>
    ''' 上传皮肤。<paramref name="File"/> 必须是 64×64 或 64×32 的 PNG。
    ''' <para/>服务端有内容审核：返回成功只代表「已提交」，不代表游戏内立刻生效。
    ''' </summary>
    Public Function UploadSkin(File As String, IsSlim As Boolean) As SkinOpOutcome
        Dim Result As New SkinOpOutcome
        Try
            If Not FileUtils.Exists(File) Then
                Result.Message = "找不到皮肤文件"
                Return Result
            End If
            Dim Token As String = CurrentMsToken()
            If Token = "" Then
                Result.NeedRelogin = True
                Result.Message = "登录状态已失效"
                Return Result
            End If

            Dim Content As New Net.Http.MultipartFormDataContent From {
                {New Net.Http.StringContent(If(IsSlim, "slim", "classic")), "variant"},
                {New Net.Http.ByteArrayContent(FileUtils.ReadAsBytes(File)), "file", PathUtils.GetLastPart(File)}
            }
            Dim Text As String = NetRequestByClientRetry("https://api.minecraftservices.com/minecraft/profile/skins",
                HttpMethod.Post,
                Content:=Content,
                Headers:={{"Authorization", "Bearer " & Token}, {"Accept", "*/*"}, {"User-Agent", "MojangSharp/0.1"}})

            Dim Json As JObject = Nothing
            Try
                Json = Text.DeserializeJson()
            Catch ex As Exception
            End Try
            If Json Is Nothing Then
                Result.Message = "服务端返回了无法解析的内容"
                Return Result
            End If
            If Json("errorMessage") IsNot Nothing Then
                Result.Message = Json("errorMessage").ToString
                Return Result
            End If
            If Json("error") IsNot Nothing Then
                Result.Message = Json("error").ToString
                Return Result
            End If

            Result.Ok = True
            Result.ProfileJson = Text
            Return Result
        Catch ex As Exception
            Return Translate(ex)
        End Try
    End Function

#End Region

#Region "切换披风"

    ''' <summary>切换披风；<paramref name="CapeId"/> 传空串表示取消披风。</summary>
    Public Function SetCape(CapeId As String) As SkinOpOutcome
        Dim Result As New SkinOpOutcome
        Try
            Dim Token As String = CurrentMsToken()
            If Token = "" Then
                Result.NeedRelogin = True
                Result.Message = "登录状态已失效"
                Return Result
            End If

            Dim Text As String
            If String.IsNullOrWhiteSpace(CapeId) Then
                Text = NetRequestByClientRetry("https://api.minecraftservices.com/minecraft/profile/capes/active",
                    HttpMethod.Delete,
                    Headers:={{"Authorization", "Bearer " & Token}})
            Else
                Text = NetRequestByClientRetry("https://api.minecraftservices.com/minecraft/profile/capes/active",
                    HttpMethod.Put,
                    Content:=New JObject(New JProperty("capeId", CapeId)).ToString(0),
                    ContentType:="application/json",
                    Headers:={{"Authorization", "Bearer " & Token}})
            End If

            If Not String.IsNullOrWhiteSpace(Text) Then
                Try
                    Dim Json As JObject = Text.DeserializeJson()
                    If Json IsNot Nothing Then
                        If Json("errorMessage") IsNot Nothing Then
                            Result.Message = Json("errorMessage").ToString
                            Return Result
                        End If
                        If Json("error") IsNot Nothing Then
                            Result.Message = Json("error").ToString
                            Return Result
                        End If
                    End If
                Catch ex As Exception
                End Try
            End If

            Result.Ok = True
            '接口本身不回档案，切完再拉一次，界面才有新的 ACTIVE 状态
            Result.ProfileJson = GetProfileJson()
            Return Result
        Catch ex As Exception
            Return Translate(ex)
        End Try
    End Function

#End Region

#Region "错误翻译"

    Private Function Translate(ex As Exception) As SkinOpOutcome
        Dim Result As New SkinOpOutcome
        Try
            If TypeOf ex Is HttpRequestCodeException Then
                Dim H As HttpRequestCodeException = CType(ex, HttpRequestCodeException)
                '429 在 .NET Framework 的枚举里没有名字，只能按数值比
                If CInt(H.StatusCode) = 429 Then
                    Result.Message = "操作太频繁，请稍后再试"
                    Return Result
                End If
                Select Case H.StatusCode
                    Case HttpStatusCode.Unauthorized
                        Result.NeedRelogin = True
                        Result.Message = "登录状态已失效"
                        Return Result
                    Case HttpStatusCode.BadRequest
                        Result.Message = ReadServerMessage(If(H.Response, ""))
                        Return Result
                    Case HttpStatusCode.Forbidden
                        Result.Message = ReadServerMessage(If(H.Response, ""))
                        Return Result
                End Select
                Result.Message = "请求失败（HTTP " & CInt(H.StatusCode) & "）"
                Return Result
            End If
            If ex.IsBadNetwork Then
                Result.Message = "连接 Minecraft 服务超时"
                Return Result
            End If
            Result.Message = If(String.IsNullOrWhiteSpace(ex.Message), "未知错误", ex.Message)
        Catch inner As Exception
            Result.Message = "未知错误"
        End Try
        Return Result
    End Function

    ''' <summary>从服务端返回体里挑一句能给人看的话；挑不出来给一句中性的。</summary>
    Private Function ReadServerMessage(Body As String) As String
        If String.IsNullOrWhiteSpace(Body) Then Return "服务端拒绝了这次修改"
        Try
            Dim Json As JObject = Body.DeserializeJson()
            If Json IsNot Nothing Then
                If Json("errorMessage") IsNot Nothing Then Return Json("errorMessage").ToString
                If Json("error") IsNot Nothing Then Return Json("error").ToString
                If Json("details") IsNot Nothing Then Return Json("details").ToString
            End If
        Catch ex As Exception
        End Try
        Return "服务端拒绝了这次修改"
    End Function

#End Region

End Module
