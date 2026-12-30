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
}
