using System.Threading;
using System.Threading.Tasks;
using MatchArena.Entities;

namespace MatchArena.Notifications
{
    public interface IMatchFoundNotifier
    {
        Task NotifyAsync(
            Matche match,
            Player player,
            CancellationToken cancellationToken);
    }

    public sealed class ConsoleMatchFoundNotifier : IMatchFoundNotifier
    {
        public Task NotifyAsync(
            Matche match,
            Player player,
            CancellationToken cancellationToken)
        {
            return Task.Run(
                () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Console.WriteLine(
                        "Match " + match.MatchID + " found for " +
                        player.Username + " (" + player.PlayerID + ")");
                },
                cancellationToken);
        }
    }

    public sealed class NullMatchFoundNotifier : IMatchFoundNotifier
    {
        public Task NotifyAsync(
            Matche match,
            Player player,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
}
