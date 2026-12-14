
using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Entities;

namespace MatchArena.Matchmaking
{
    public class SkillBandManager
    {
        public const int DefaultSkillBand = 50;
        public const int WideningStep = 50;
        public const int MaximumSkillBand = 500;
        public static readonly TimeSpan WideningInterval =
            TimeSpan.FromSeconds(10);

        public int GetAllowedSkillDifference(
            TimeSpan waitingTime,
            int startingSkillBand = DefaultSkillBand)
        {
            if (waitingTime < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(waitingTime));

            if (startingSkillBand < 0 ||
                startingSkillBand > MaximumSkillBand)
                throw new ArgumentOutOfRangeException(
                    nameof(startingSkillBand));

            long wideningSteps =
                waitingTime.Ticks / WideningInterval.Ticks;
            long widenedBand =
                startingSkillBand + wideningSteps * WideningStep;

            return (int)Math.Min(MaximumSkillBand, widenedBand);
        }

        public List<Player> SelectCompatiblePlayers(
            List<MatchmakingQueue> regionalQueue,
            List<Player> availablePlayers)
        {
            ArgumentNullException.ThrowIfNull(regionalQueue);
            ArgumentNullException.ThrowIfNull(availablePlayers);

            List<MatchmakingQueue> waitingEntries = regionalQueue
                .Where(entry => entry != null &&
                                string.Equals(
                                    entry.Status,
                                    "Waiting",
                                    StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.JoinedAt)
                .ToList();

            if (waitingEntries.Count == 0 ||
                availablePlayers.Count < 2)
                return new List<Player>();

            foreach (MatchmakingQueue anchorEntry in waitingEntries)
            {
                Player? anchorPlayer = availablePlayers.FirstOrDefault(
                    player => player.PlayerID == anchorEntry.PlayerID);
                if (anchorPlayer == null)
                    continue;

                TimeSpan waitingTime =
                    DateTime.UtcNow - anchorEntry.JoinedAt.ToUniversalTime();
                int allowedDifference =
                    GetAllowedSkillDifference(waitingTime);

                List<Player> selectedPlayers = availablePlayers
                    .Where(player =>
                        Math.Abs(
                            (long)player.SkillRating -
                            anchorPlayer.SkillRating) <= allowedDifference)
                    .OrderBy(player => player.SkillRating)
                    .ToList();

                if (selectedPlayers.Count >= 2)
                    return selectedPlayers;
            }

            return new List<Player>();
        }
    }
}
