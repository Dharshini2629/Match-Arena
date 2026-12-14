using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MatchArena.Analytics;

public sealed class RegionalAggregator
{
    public Task<RegionalDashboardSnapshot[]> AggregateAsync(
        IEnumerable<string> regions,
        Func<string, RegionalDashboardSnapshot> aggregateRegion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(aggregateRegion);

        return Task.WhenAll(regions.Select(region =>
            Task.Run(
                () => aggregateRegion(region),
                cancellationToken)));
    }
}
