using BadIdea.Contracts;

namespace BadIdea.Client;

/// <summary>The job sheet (OP-SYS-01, A#28).</summary>
public sealed partial class ShopClient
{
    public Task<JobSheet> JobSheetAsync(int jobId) => GetAsync<JobSheet>($"jobs/{jobId}/sheet");
}
