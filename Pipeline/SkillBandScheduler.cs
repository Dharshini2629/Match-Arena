using System;
using System.Threading;
using System.Threading.Tasks;
using MatchArena.Services;

namespace MatchArena.Pipeline;

public sealed class SkillBandScheduler
{
    private readonly RealTimeMatchmakingEngine _matchmakingEngine;

    public SkillBandScheduler(RealTimeMatchmakingEngine matchmakingEngine)
    {
        this._matchmakingEngine = matchmakingEngine ??
            throw new ArgumentNullException(nameof(matchmakingEngine));
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer =
            new PeriodicTimer(TimeSpan.FromSeconds(10));

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken)
                .ConfigureAwait(false))
            {
                _matchmakingEngine.WidenWaitingPlayerSkillBands();
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}
