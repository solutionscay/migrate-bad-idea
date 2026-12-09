using System.Net.Http.Json;
using BadIdea.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Client;

/// <summary>The server refused a command. The message is the reason, for the operator.</summary>
public class RefusedException(string message, JobDetail? current) : Exception(message)
{
    public JobDetail? Current => current;
}

/// <summary>One connection to one server: HTTP for data and commands, SignalR for change events.</summary>
public sealed class ShopClient : IAsyncDisposable
{
    private readonly HttpClient _http;
    private readonly HubConnection _hub;

    public ShopClient(Uri server)
    {
        _http = new HttpClient { BaseAddress = server, Timeout = TimeSpan.FromSeconds(15) };
        _hub = new HubConnectionBuilder()
            .WithUrl(new Uri(server, ApiRoutes.Hub))
            .AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions))
            .WithAutomaticReconnect(new KeepTrying())
            .Build();
        _hub.On<QueueChanged>(ApiRoutes.QueueChanged, _ => Changed?.Invoke());
        _hub.Reconnecting += _ => { ConnectionChanged?.Invoke(false); return Task.CompletedTask; };
        _hub.Reconnected += _ => { ConnectionChanged?.Invoke(true); return Task.CompletedTask; };
    }

    /// <summary>A job changed on the server. Runs on a background thread.</summary>
    public event Action? Changed;

    /// <summary>The live connection was lost (false) or is back (true). Runs on a background thread.</summary>
    public event Action<bool>? ConnectionChanged;

    public Task StartAsync(CancellationToken cancel) => _hub.StartAsync(cancel);

    /// <summary>Asks the server for its operators. This uses no existing connection and changes nothing.</summary>
    /// <returns>Null if the server is good, else the reason.</returns>
    public static async Task<string?> TestAsync(Uri server)
    {
        using var http = new HttpClient { BaseAddress = server, Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            await http.GetFromJsonAsync<List<Operator>>($"{ApiRoutes.Base}/lookups/operators", ApiJson.Options);
            return null;
        }
        catch (Exception e) when (e is HttpRequestException { StatusCode: not null } or System.Text.Json.JsonException)
        {
            return $"A program answers at {server}, but it is not a Bad Idea server.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            return $"No server answers at {server}.";
        }
    }

    public Task<List<Operator>> OperatorsAsync() => GetAsync<List<Operator>>("lookups/operators");

    public Task<List<string>> OrderStatusesAsync() => GetAsync<List<string>>("lookups/order-statuses");

    public Task<JobDetail> JobAsync(int jobId) => GetAsync<JobDetail>($"jobs/{jobId}");

    public Task<byte[]> FileAsync(long id) => _http.GetByteArrayAsync($"{ApiRoutes.Base}/files/{id}");

    public Task<List<LaserQueueRow>> LaserQueueAsync(string? jobId, string? product, string? status, bool showCompleted) =>
        GetAsync<List<LaserQueueRow>>($"laser-queue?q={Escape(jobId)}&product={Escape(product)}&status={Escape(status)}" +
                                      $"&show_completed={(showCompleted ? "true" : "false")}");

    public async Task<JobDetail> RunAsync(string action, int jobId, LaserCommand command)
    {
        using var response = await _http.PostAsJsonAsync($"{ApiRoutes.Base}/jobs/{jobId}/laser/{action}", command, ApiJson.Options);
        if (response.IsSuccessStatusCode)
            return (await response.Content.ReadFromJsonAsync<JobDetail>(ApiJson.Options))!;
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblem>(ApiJson.Options);
            throw new RefusedException(problem?.Detail ?? "The server refused the request.", problem?.Current);
        }
        throw new HttpRequestException($"The server gave the status {(int)response.StatusCode}.");
    }

    public async ValueTask DisposeAsync()
    {
        await _hub.DisposeAsync();
        _http.Dispose();
    }

    private async Task<T> GetAsync<T>(string path) =>
        (await _http.GetFromJsonAsync<T>($"{ApiRoutes.Base}/{path}", ApiJson.Options))!;

    private static string Escape(string? value) => Uri.EscapeDataString(value ?? "");

    private class KeepTrying : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext context) =>
            TimeSpan.FromSeconds(context.PreviousRetryCount == 0 ? 0 : 3);
    }
}
