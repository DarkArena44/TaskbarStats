using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;

namespace TaskbarStats;

/// <summary>Installs the latest release when the user asks. The installer closes this copy and starts the new one.</summary>
public sealed class Updater
{
    const string Releases = "https://github.com/DarkArena44/TaskbarStats/releases", Installer = "TaskbarStats-Setup.exe";
    static readonly string Folder = Path.Combine(Path.GetTempPath(), "TaskbarStats-update");

    readonly HttpClient _http = new();
    bool _busy;

    /// <summary>What the button says.</summary>
    public string Label { get; private set; } = "MAJ";
    public event Action? Changed;

    public async void Run()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            Say("Recherche…");
            string? result = await Update();
            if (result is not null)
            {
                Say(result);
                await Task.Delay(4000);
                Say("MAJ");
            }
            else Say("Réessayer"); // the installer has ended and this copy still runs
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or Win32Exception or UnauthorizedAccessException)
        {
            Trace.WriteLine(e);
            Say("Réessayer");
        }
        finally { _busy = false; }
    }

    async Task<string?> Update()
    {
        // This address leads to the page of the latest release, whose name ends with the version.
        string tag;
        using (var page = await _http.GetAsync(Releases + "/latest", HttpCompletionOption.ResponseHeadersRead))
        {
            page.EnsureSuccessStatusCode();
            tag = page.RequestMessage!.RequestUri!.Segments[^1];
        }
        if (!Version.TryParse(tag.TrimStart('v'), out var latest)) throw new IOException($"Unknown version {tag}");
        var current = typeof(Updater).Assembly.GetName().Version!;
        if (latest <= new Version(current.Major, current.Minor, current.Build)) return "À jour";

        using var response = await _http.GetAsync($"{Releases}/download/{tag}/{Installer}", HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode == HttpStatusCode.NotFound) return "Bientôt prête"; // GitHub is still building it
        response.EnsureSuccessStatusCode();
        Directory.CreateDirectory(Folder);
        string file = Path.Combine(Folder, Installer);
        await Download(response, file);

        Say("Installation…");
        using var setup = Process.Start(new ProcessStartInfo(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") { WorkingDirectory = Folder })!;
        await setup.WaitForExitAsync();
        return null;
    }

    async Task Download(HttpResponseMessage response, string file)
    {
        using var source = await response.Content.ReadAsStreamAsync();
        using var target = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        using var stalled = new CancellationTokenSource();
        long done = 0, total = response.Content.Headers.ContentLength ?? throw new IOException("Unknown size");
        var buffer = new byte[1 << 17];
        while (true)
        {
            stalled.CancelAfter(TimeSpan.FromSeconds(30));
            int read = await source.ReadAsync(buffer, stalled.Token);
            if (read == 0) break;
            await target.WriteAsync(buffer.AsMemory(0, read));
            done += read;
            Say($"{done * 100 / total}%");
        }
        if (done != total) throw new IOException("Incomplete download");
    }

    /// <summary>Deletes the installer that brought this version, once it has ended.</summary>
    public async void CleanUp()
    {
        await Task.Delay(TimeSpan.FromMinutes(1));
        if (_busy) return;
        try { Directory.Delete(Folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* nothing there, or next time */ }
    }

    void Say(string label)
    {
        if (label == Label) return;
        Label = label;
        Changed?.Invoke();
    }
}
