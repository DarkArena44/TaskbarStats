using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

static partial class Checks
{
    static partial void Prepare(Sampler sampler) => sampler.IsWatched = true;

    static partial void PreparePictures() => Letters.OnScreen = false;
}
