using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadIdea.Client;

/// <summary>The settings that stay between starts. The file is in the application data folder of the user.</summary>
public class ClientSettings
{
    public string ServerAddress { get; set; } = "http://localhost:5080";

    /// <summary>False on the first start: no person has selected a server yet.</summary>
    [JsonIgnore] public bool IsSaved { get; internal set; }

    public static Uri? ParseAddress(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var server) && server.Scheme is "http" or "https" ? server : null;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "BadIdeaClient", "settings.json");

    public static ClientSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(FilePath)) ?? new();
            if (ParseAddress(settings.ServerAddress) is null) return new();
            settings.IsSaved = true;
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(); // first start, or a damaged file: use the defaults
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        IsSaved = true;
    }
}
