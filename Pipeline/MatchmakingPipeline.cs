using System;
using System.Threading;
using System.Threading.Tasks;
using MatchArena.Services;

namespace MatchArena.Pipeline;

public sealed class MatchmakingPipeline
{
    private readonly object _syncRoot = new();
    private readonly SkillBandScheduler _skillBandScheduler;
    private CancellationTokenSource? _cancellation;
    private Task? _matcherTask;
    private Task? _schedulerTask;

    public RealTimeMatchmakingEngine Engine { get; }
    public QueueJoinProducer Producer { get; }
    public bool IsRunning
    {
        get
        {
            lock (_syncRoot)
                return _matcherTask != null;
        }
    }

    public MatchmakingPipeline(
        RealTimeMatchmakingEngine engine,
        QueueJoinProducer? producer = null)
    {
        Engine = engine ?? throw new ArgumentNullException(nameof(engine));
        Producer = producer ?? new QueueJoinProducer(engine);
        _skillBandScheduler = new SkillBandScheduler(engine);
    }

    public void Start()
    {
        lock (_syncRoot)
        {
            if (_matcherTask != null)
                throw new InvalidOperationException(
                    "The matchmaking pipeline is already running.");

            _cancellation = new CancellationTokenSource();
            _matcherTask = Engine.RunContinuouslyAsync(
                TimeSpan.FromSeconds(1),
                _cancellation.Token);
            _schedulerTask = _skillBandScheduler.RunAsync(_cancellation.Token);
        }
    }

    public async Task StopAsync()
    {
        Task[] runningTasks;
        CancellationTokenSource? activeCancellation;

        lock (_syncRoot)
        {
            activeCancellation = _cancellation;
            runningTasks = new[] { _matcherTask, _schedulerTask }
                .Where(task => task != null)
                .Cast<Task>()
                .ToArray();

            if (activeCancellation == null)
                return;

            activeCancellation.Cancel();
        }

        try
        {
            await Task.WhenAll(runningTasks).ConfigureAwait(false);
        }
        finally
        {
            lock (_syncRoot)
            {
                activeCancellation.Dispose();
                _cancellation = null;
                _matcherTask = null;
                _schedulerTask = null;
            }
        }
    }
}
