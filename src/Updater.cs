using System.Diagnostics;
using TaskbarStats.UI;

namespace TaskbarStats;

/// <summary>Installs the latest release when the user asks. The new copy replaces this one.</summary>
public sealed partial class Updater
{
#if TEST_UPDATE
    const string Releases = "http://127.0.0.1:8765/releases";
#else
    const string Releases = "https://github.com/DarkArena44/TaskbarStats/releases";
#endif

    volatile bool _busy;
    string _said = "MAJ";

    /// <summary>What the button says.</summary>
    public string Label { get; private set; } = "MAJ";
    public event Action? Changed;

    public void Run()
    {
        if (_busy) return;
        _busy = true;
        Background.Run(() =>
        {
            try
            {
                Say("Recherche…");
                string? result = Update();
                if (result is not null)
                {
                    Say(result);
                    Thread.Sleep(4000);
                    Say("MAJ");
                }
                else Say("Réessayer"); // it is installed and this copy still runs
            }
            catch (Exception e)
            {
                Trace.WriteLine(e);
                Say("Réessayer");
            }
            finally { _busy = false; }
        });
    }

    string? Update()
    {
        // This address leads to the page of the latest release, whose name ends with the version.
        string tag;
        using (var page = Web.Get(Releases + "/latest", 100))
        {
            if (page.Status != 200) throw new IOException($"Status {page.Status}");
            tag = page.Address[(page.Address.LastIndexOf('/') + 1)..];
        }
        if (!Version.TryParse(tag.TrimStart('v'), out var latest)) throw new IOException($"Unknown version {tag}");
        var current = typeof(Updater).Assembly.GetName().Version!;
        if (latest <= new Version(current.Major, current.Minor, current.Build)) return "À jour";

        using var file = Web.Get($"{Releases}/download/{tag}/{Installer}", 30);
        if (file.Status == 404) return "Bientôt prête"; // GitHub is still building it
        if (file.Status != 200) throw new IOException($"Status {file.Status}");
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, Installer);
        Download(file, path);

        Say("Installation…");
        Install(path);
        return null;
    }

    void Download(Web source, string file)
    {
        using var target = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 0);
        long done = 0, total = source.Length ?? throw new IOException("Unknown size");
        var buffer = new byte[1 << 16];
        while (source.Read(buffer) is > 0 and var read)
        {
            target.Write(buffer, 0, read);
            done += read;
            Say($"{done * 100 / total}%");
        }
        if (done != total) throw new IOException("Incomplete download");
    }

    /// <summary>Deletes the installer that brought this version, once it has ended.</summary>
    public void CleanUp()
    {
        if (!Directory.Exists(Folder)) return;
        Background.Run(() =>
        {
            Thread.Sleep(TimeSpan.FromMinutes(1));
            if (!_busy) Directory.Delete(Folder, recursive: true);
        });
    }

    void Say(string label)
    {
        if (label == _said) return;
        _said = label;
        Ui.Post(() =>
        {
            Label = label;
            Changed?.Invoke();
        });
    }
}
