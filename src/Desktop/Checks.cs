using TaskbarStats.Mac;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

static partial class Checks
{
    static partial void Prepare(Sampler sampler)
    {
        sampler.IsWatched = true;
        sampler.WatchTraffic = true;
    }

    static partial void Prepare(View view) => view.Unit = 1;

    /// <summary>nettop only sees programs that are still running: this one takes its time.</summary>
    static partial void Talk() => Task.Run(() => Tool.Do("/usr/bin/curl", "-q", "--silent", "--location", "--limit-rate", "200k", "--max-time", "6",
        "--output", "/dev/null", "https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS.dmg"));
}
