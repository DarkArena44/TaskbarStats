using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

/// <summary>Gives memory back when the user asks: ends what remains of closed programs, and takes back what the others do not use at the moment.</summary>
public sealed partial class Cleaner
{
    /// <summary>"Home" is the program that a process belongs to, null when it must never be ended.</summary>
    internal sealed record Running(int Pid, int Parent, long Created, string? Home, bool InUse)
    {
        public ProcessStat? Program { get; init; }
    }

    volatile bool _busy;

    /// <summary>What the button says.</summary>
    public string Label { get; private set; } = "Nettoyer";
    public event Action? Changed;

    public void Run()
    {
        if (_busy || Samples.Demo) return;
        _busy = true;
        Background.Run(() =>
        {
            try
            {
                Say("Nettoyage…");
                Say(Clean());
                Thread.Sleep(5000);
            }
            finally
            {
                Say("Nettoyer");
                _busy = false;
            }
        });
    }

    static string Clean()
    {
        double before = Used();
        var ended = Leftovers(Look()).Where(p => Tasks.End(p.Program!)).Select(p => p.Home).Distinct().Count();
        Squeeze();
        double freed = before - Used();
        string closed = ended switch { 0 => "", 1 => "1 logiciel fermé", _ => $"{ended} logiciels fermés" };
        string size = freed >= 20 << 20 ? Format.ProcessMemory(freed) + " libérés" : "";
        return closed == "" && size == "" ? "Déjà propre" : closed == "" || size == "" ? closed + size : $"{closed}, {size}";
    }

    /// <summary>The programs without any process in use, as long as they neither work for another one nor have another one work for them.</summary>
    internal static List<Running> Leftovers(List<Running> all)
    {
        var known = all.ToDictionary(p => p.Pid);
        var kept = all.Where(p => p.InUse).Select(p => p.Home).ToHashSet();
        foreach (var p in all)
            // An older process: a newer one only has the identifier of a parent that ended.
            if (known.TryGetValue(p.Parent, out var parent) && parent.Created <= p.Created && parent.Home != p.Home)
            {
                kept.Add(p.Home);
                kept.Add(parent.Home);
            }
        return [.. all.Where(p => p.Home is not null && !kept.Contains(p.Home))];
    }

    /// <summary>The processes of this instant, watched for a second to know which ones work.</summary>
    internal static partial List<Running> Look();

    static bool Works(Proc p) => p.Cpu > 1 || p.ReadRate + p.WriteRate > 50e3;

    /// <summary>In bytes, for the whole computer.</summary>
    private static partial double Used();

    private static partial void Squeeze();

    void Say(string label) => Ui.Post(() =>
    {
        Label = label;
        Changed?.Invoke();
    });
}
