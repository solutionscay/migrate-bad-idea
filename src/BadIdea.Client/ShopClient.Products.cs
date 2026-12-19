using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The calls of Part Entry and of its brake and blast profile dialogs. Each command answers with the part.</summary>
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
}
