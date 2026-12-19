using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The calls of Part Entry, its tabs and its brake and blast profile dialogs. Each command answers with the part.</summary>
public sealed partial class ShopClient
{
    public Task<List<ProductRow>> ProductsAsync() => GetAsync<List<ProductRow>>("products");

    public Task<ProductDetail> ProductAsync(long id) => GetAsync<ProductDetail>($"products/{id}");

    public Task<ProductChoices> ProductChoicesAsync() => GetAsync<ProductChoices>("products/choices");

    public Task<ProductDetail> CreateProductAsync(NewProduct body) => SendAsync<ProductDetail>(HttpMethod.Post, "products", Json(body));

    public Task<ProductDetail> EditProductAsync(long id, ProductEdit body) => SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}", Json(body));

    public Task<ProductDetail> SetProductImageAsync(long id, ProductImageEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Put, $"products/{id}/image", Json(body));

    public Task<ProductDetail> SetBrakeProfileAsync(long id, ProfileLink body) =>
        SendAsync<ProductDetail>(HttpMethod.Put, $"products/{id}/brake-profile", Json(body));

    public Task<ProductDetail> NewBrakeProfileAsync(long id, NewBrakeProfile body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/brake-profile", Json(body));

    public Task<ProductDetail> EditBrakeProfileAsync(long id, BrakeProfileEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}/brake-profile", Json(body));

    public Task<ProductDetail> AddBrakeStepAsync(long id, NewBrakeStep body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/brake-profile/steps", Json(body));

    public Task<ProductDetail> EditBrakeStepAsync(long id, long stepId, BrakeStepEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}/brake-profile/steps/{stepId}", Json(body));

    public Task<ProductDetail> RemoveBrakeStepAsync(long id, long stepId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/brake-profile/steps/{stepId}?version={version}", null);

    public Task<ProductDetail> SetBlastProfileAsync(long id, ProfileLink body) =>
        SendAsync<ProductDetail>(HttpMethod.Put, $"products/{id}/blast-profile", Json(body));

    public Task<ProductDetail> NewBlastProfileAsync(long id, NewBlastProfile body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/blast-profile", Json(body));

    public Task<ProductDetail> EditBlastProfileAsync(long id, BlastProfileEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}/blast-profile", Json(body));

    // Weld, Tap and Finishing tabs (OP-PROD-04)

    public Task<ProductDetail> LinkWeldProfileAsync(long id, NewWeldLink body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/weld-profiles", Json(body));

    public Task<ProductDetail> EditWeldLinkAsync(long id, long linkId, LinkEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}/weld-profiles/{linkId}", Json(body));

    public Task<ProductDetail> UnlinkWeldProfileAsync(long id, long linkId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/weld-profiles/{linkId}?version={version}", null);

    public Task<ProductDetail> AddWeldSpecAsync(long id, long linkId, NewWeldSpec body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/weld-profiles/{linkId}/specs", Json(body));

    public Task<ProductDetail> EditWeldSpecAsync(long id, long linkId, long specId, WeldSpecEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}/weld-profiles/{linkId}/specs/{specId}", Json(body));

    public Task<ProductDetail> RemoveWeldSpecAsync(long id, long linkId, long specId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/weld-profiles/{linkId}/specs/{specId}?version={version}", null);

    public Task<ProductDetail> AddWeldImageAsync(long id, long linkId, NewImage body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/weld-profiles/{linkId}/images", Json(body));

    public Task<ProductDetail> RemoveWeldImageAsync(long id, long linkId, long imageId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/weld-profiles/{linkId}/images/{imageId}?version={version}", null);

    public Task<ProductDetail> LinkTapToolingAsync(long id, NewTapLink body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/tap-tooling", Json(body));

    public Task<ProductDetail> EditTapLinkAsync(long id, long linkId, LinkEdit body) =>
        SendAsync<ProductDetail>(HttpMethod.Patch, $"products/{id}/tap-tooling/{linkId}", Json(body));

    public Task<ProductDetail> UnlinkTapToolingAsync(long id, long linkId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/tap-tooling/{linkId}?version={version}", null);

    public Task<ProductDetail> AddTapImageAsync(long id, long linkId, NewImage body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/tap-tooling/{linkId}/images", Json(body));

    public Task<ProductDetail> RemoveTapImageAsync(long id, long linkId, long imageId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/tap-tooling/{linkId}/images/{imageId}?version={version}", null);

    public Task<ProductDetail> AddFinishingImageAsync(long id, NewImage body) =>
        SendAsync<ProductDetail>(HttpMethod.Post, $"products/{id}/finishing-images", Json(body));

    public Task<ProductDetail> RemoveFinishingImageAsync(long id, long imageId, int version) =>
        SendAsync<ProductDetail>(HttpMethod.Delete, $"products/{id}/finishing-images/{imageId}?version={version}", null);
}
