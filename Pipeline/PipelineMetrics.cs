using System.Collections.Concurrent;

namespace MatchArena.Pipeline;

public sealed record PlayerMatchLatency(
    int PlayerID,
    int MatchID,
    TimeSpan Latency);

public sealed class PipelineMetrics
{
    private const int _MaximumLatencySamples = 10000;
    private readonly ConcurrentQueue<PlayerMatchLatency> _playerLatencies = new();

    public void RecordPlayerMatch(
        int playerId,
        int matchId,
        TimeSpan latency)
    {
        if (playerId <= 0)
            throw new ArgumentOutOfRangeException(nameof(playerId));
        if (matchId <= 0)
            throw new ArgumentOutOfRangeException(nameof(matchId));
        if (latency < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(latency));

        _playerLatencies.Enqueue(new PlayerMatchLatency(
            playerId,
            matchId,
            latency));
        while (_playerLatencies.Count > _MaximumLatencySamples)
            _playerLatencies.TryDequeue(out _);
    }

    public IReadOnlyList<PlayerMatchLatency> GetPlayerLatencies()
    {
        return Array.AsReadOnly(_playerLatencies.ToArray());
    }
}
