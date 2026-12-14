
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MatchArena.Entities;

namespace MatchArena.Notifications
{
    public class MatchNotificationService : IMatchFoundNotifier
    {
        private long _notificationsSent;

        public long NotificationsSent => Interlocked.Read(ref _notificationsSent);

        public async Task NotifyAsync(
            Matche match,
            Player player,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(match);
            ArgumentNullException.ThrowIfNull(player);

            await Task.Delay(
                TimeSpan.FromMilliseconds(1),
                cancellationToken).ConfigureAwait(false);
            Interlocked.Increment(ref _notificationsSent);
        }

        public void NotifyMatchFound(
            Matche match,
            List<Player> selectedPlayers)
        {
            if (match == null)
                throw new ArgumentNullException(nameof(match));

            if (selectedPlayers == null)
                throw new ArgumentNullException(
                    nameof(selectedPlayers));

            Console.WriteLine();
            Console.WriteLine("===== MATCH FOUND NOTIFICATIONS =====");

            foreach (Player player in selectedPlayers)
            {
                Console.WriteLine(
                    "Notification sent to " + player.Username);

                Console.WriteLine(
                    "Match ID: " + match.MatchID);
            }

            Console.WriteLine(
                "Total notifications: " + selectedPlayers.Count);
        }

    }
}
