using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using MatchArena.Entities;
using MatchArena.Services;

namespace MatchArena.Pipeline;

public sealed class QueueWorker
{
    private readonly RealTimeMatchmakingEngine _matchmakingEngine;

    public QueueWorker(RealTimeMatchmakingEngine matchmakingEngine)
    {
        this._matchmakingEngine = matchmakingEngine ??
            throw new ArgumentNullException(nameof(matchmakingEngine));
    }

    public async Task RunAsync(
        ChannelReader<Player> reader,
        ChannelWriter<Player> writer,
        CancellationToken cancellationToken,
        Action onPlayerEnqueued)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(onPlayerEnqueued);

        try
        {
            await foreach (Player player in reader
                .ReadAllAsync(cancellationToken)
                .ConfigureAwait(false))
            {
                await _matchmakingEngine.EnqueuePlayerAsync(
                    player,
                    cancellationToken).ConfigureAwait(false);
                onPlayerEnqueued();
            }
        }
        catch (Exception exception)
        {
            writer.TryComplete(exception);
            throw;
        }
    }
}
