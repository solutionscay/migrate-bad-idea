using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>
/// The server refused a request of a master data screen. The message is the reason, for the person. Current is the
/// record as it is now, when the server sent it (a 409).
/// </summary>
public class ServerRefusedException(string message, string code, JsonElement? current) : Exception(message)
{
    public string Code => code;

    public T? CurrentAs<T>() where T : class =>
        current is { ValueKind: JsonValueKind.Object } value ? value.Deserialize<T>(ApiJson.Options) : null;
}

/// <summary>The calls of Cut Sheet Entry and the image upload that the master data screens share.</summary>
public sealed partial class ShopClient
{
    public Task<List<CutSheetRow>> CutSheetsAsync() => GetAsync<List<CutSheetRow>>("cut-sheets");

    public Task<CutSheetDetail> CutSheetAsync(long id) => GetAsync<CutSheetDetail>($"cut-sheets/{id}");

    public Task<CutSheetChoices> CutSheetChoicesAsync() => GetAsync<CutSheetChoices>("cut-sheets/choices");

    public Task<CutSheetDetail> CreateCutSheetAsync(NewCutSheet body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Post, "cut-sheets", Json(body));

    public Task<CutSheetDetail> EditCutSheetAsync(long id, CutSheetEdit body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Patch, $"cut-sheets/{id}", Json(body));

    public Task<CutSheetDetail> SetCutSheetImageAsync(long id, CutSheetImageEdit body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Put, $"cut-sheets/{id}/image", Json(body));

    public Task<CutSheetDetail> AddCutSheetPartAsync(long id, NewCutSheetPart body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Post, $"cut-sheets/{id}/products", Json(body));

    public Task<CutSheetDetail> EditCutSheetPartAsync(long id, long partId, CutSheetPartEdit body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Patch, $"cut-sheets/{id}/products/{partId}", Json(body));

    public Task<CutSheetDetail> RemoveCutSheetPartAsync(long id, long partId, int version) =>
        SendAsync<CutSheetDetail>(HttpMethod.Delete, $"cut-sheets/{id}/products/{partId}?version={version}", null);

    public Task<CutSheetDetail> AddProgramFileAsync(long id, NewProgramFile body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Post, $"cut-sheets/{id}/files", Json(body));

    public Task<CutSheetDetail> EditProgramFileAsync(long id, long fileId, ProgramFileEdit body) =>
        SendAsync<CutSheetDetail>(HttpMethod.Patch, $"cut-sheets/{id}/files/{fileId}", Json(body));

    public Task<CutSheetDetail> RemoveProgramFileAsync(long id, long fileId, int version) =>
        SendAsync<CutSheetDetail>(HttpMethod.Delete, $"cut-sheets/{id}/files/{fileId}?version={version}", null);

    /// <summary>POST /files: stores an image on the server. The server checks the type and the size.</summary>
    public Task<StoredFileInfo> UploadImageAsync(string name, byte[] content)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, UploadLimits.FormField, name);
        return SendAsync<StoredFileInfo>(HttpMethod.Post, "files", form);
    }

    private static JsonContent Json<T>(T body) => JsonContent.Create(body, options: ApiJson.Options);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, $"{ApiRoutes.Base}/{path}") { Content = content };
        using var response = await _http.SendAsync(request);
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem<JsonElement?>>(ApiJson.Options);
            throw new ServerRefusedException(problem?.Detail ?? "The server refused the request.", problem?.Code ?? "", problem?.Current);
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }
}
