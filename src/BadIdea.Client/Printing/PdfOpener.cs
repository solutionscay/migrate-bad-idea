using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BadIdea.Client.Printing;

/// <summary>
/// Opens a PDF file in the PDF program of the system; the person prints from there. The Avalonia version of the client
/// has no print function (decision of #12).
/// </summary>
public static class PdfOpener
{
    /// <summary>Windows: the program that the system has for .pdf. macOS: open. Linux and other systems: xdg-open.</summary>
    public static ProcessStartInfo StartInfo(string path, OSPlatform system)
    {
        if (system == OSPlatform.Windows) return new ProcessStartInfo(path) { UseShellExecute = true };
        var info = new ProcessStartInfo(system == OSPlatform.OSX ? "open" : "xdg-open") { UseShellExecute = false };
        info.ArgumentList.Add(path);
        return info;
    }

    public static OSPlatform CurrentSystem =>
        OperatingSystem.IsWindows() ? OSPlatform.Windows : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux;

    public static Task<bool> OpenAsync(string path) => OpenAsync(StartInfo(path, CurrentSystem));

    /// <returns>
    /// False when no program opened the file: the program is missing, or it ended with an error (xdg-open and open end
    /// with an error when no program can show a PDF). True when it ended without an error, or still runs after some seconds.
    /// </returns>
    public static async Task<bool> OpenAsync(ProcessStartInfo info, int waitSeconds = 10)
    {
        try
        {
            using var process = Process.Start(info);
            if (process is null) return info.UseShellExecute; // the system gave the file to a program that already runs
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(waitSeconds));
            try
            {
                await process.WaitForExitAsync(wait.Token);
                return process.ExitCode == 0;
            }
            catch (OperationCanceledException)
            {
                return true; // it shows the file and has not ended
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
