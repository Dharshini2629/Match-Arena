using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Channels;
using MatchArena.Entities;
using MatchArena.Pipeline;

namespace MatchArena.Services
{
    public sealed class QueueJoinProducer
    {
        private const int _ChannelCapacity = 512;
        private const int _ConsumerCount = 4;

        private readonly RealTimeMatchmakingEngine _matchmakingEngine;

        public QueueJoinProducer(RealTimeMatchmakingEngine matchmakingEngine)
        {
            this._matchmakingEngine = matchmakingEngine ??
                throw new ArgumentNullException(nameof(matchmakingEngine));
        }

        public async Task<int> ProduceSessionsAsync(
            int sessionCount,
            IReadOnlyList<string> regions,
            Func<int, string, Player> createPlayer,
            TimeSpan minimumJoinDelay,
            TimeSpan maximumJoinDelay,
            CancellationToken cancellationToken = default)
        {
            if (sessionCount < 0)
                throw new ArgumentOutOfRangeException(nameof(sessionCount));
            ArgumentNullException.ThrowIfNull(regions);
            ArgumentNullException.ThrowIfNull(createPlayer);
            if (regions.Count == 0 ||
                regions.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException(
                    "At least one non-empty region is required.",
                    nameof(regions));
            if (minimumJoinDelay < TimeSpan.Zero ||
                maximumJoinDelay < minimumJoinDelay)
                throw new ArgumentOutOfRangeException(
                    nameof(maximumJoinDelay));

            Channel<Player> channel =
                Channel.CreateBounded<Player>(
                    new BoundedChannelOptions(_ChannelCapacity)
                    {
                        FullMode = BoundedChannelFullMode.Wait,
                        SingleReader = false,
                        SingleWriter = false
                    });

            int produced = 0;
            QueueWorker worker = new QueueWorker(_matchmakingEngine);
            Task[] consumers = Enumerable.Range(0, _ConsumerCount)
                .Select(_ => worker.RunAsync(
                    channel.Reader,
                    channel.Writer,
                    cancellationToken,
                    () => Interlocked.Increment(ref produced)))
                .ToArray();

            Task[] sessions = Enumerable.Range(0, sessionCount)
                .Select(async sessionIndex =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    long minMilliseconds =
                        (long)minimumJoinDelay.TotalMilliseconds;
                    long maxMilliseconds =
                        (long)maximumJoinDelay.TotalMilliseconds;
                    long delayMilliseconds = maxMilliseconds == minMilliseconds
                        ? minMilliseconds
                        : Random.Shared.NextInt64(
                            minMilliseconds,
                            maxMilliseconds + 1);

                    if (delayMilliseconds > 0)
                    {
                        await Task.Delay(
                            TimeSpan.FromMilliseconds(delayMilliseconds),
                            cancellationToken).ConfigureAwait(false);
                    }

                    string region = regions[sessionIndex % regions.Count];
                    Player player = createPlayer(sessionIndex, region);
                    await channel.Writer.WriteAsync(
                        player,
                        cancellationToken).ConfigureAwait(false);
                })
                .ToArray();

            async Task ProduceAndCompleteAsync()
            {
                try
                {
                    await Task.WhenAll(sessions).ConfigureAwait(false);
                }
                finally
                {
                    channel.Writer.TryComplete();
                }
            }

            await Task.WhenAll(
                ProduceAndCompleteAsync(),
                Task.WhenAll(consumers)).ConfigureAwait(false);

            return produced;
        }
    }
}
