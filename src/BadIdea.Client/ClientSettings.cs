using System.Text.Json;

namespace BadIdea.Client;

/// <summary>The settings that stay between starts. The file is in the application data folder of the user.</summary>
public class ClientSettings
{
    public string ServerAddress { get; set; } = "http://localhost:5080";

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "BadIdeaClient", "settings.json");

    public static ClientSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(FilePath)) ?? new();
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
    }
}
