
using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Entities;

namespace MatchArena.Strategies
{
    public abstract class MatchmakingStrategy
    {
        // Strategy name
        public abstract string StrategyName { get; }

        // New property name
        public abstract int SkillBandLimit { get; }

        // Backward-compatible property for existing Sprint 3 files
        public int SkillDifferenceLimit
        {
            get { return SkillBandLimit; }
        }

        public virtual int InitialSkillDifferenceLimit
        {
            get { return SkillDifferenceLimit; }
        }

        // Matchmaking using Player objects
        public abstract bool CanMatch(Player player1, Player player2);

        // Matchmaking using MatchmakingQueue objects
        public virtual bool CanMatch(
            MatchmakingQueue queue1,
            MatchmakingQueue queue2)
        {
            return CanMatch(queue1, queue2, SkillDifferenceLimit);
        }

        public virtual bool CanMatch(
            MatchmakingQueue queue1,
            MatchmakingQueue queue2,
            int allowedSkillDifference)
        {
            if (queue1 == null || queue2 == null)
                return false;

            long difference = Math.Abs(
                (long)queue1.SkillRating - queue2.SkillRating);

            return difference <= allowedSkillDifference;
        }

        // Form matches using Player objects
        public virtual List<List<Player>> FormMatches(List<Player> players)
        {
            List<List<Player>> matches = new List<List<Player>>();

            if (players == null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            List<Player> availablePlayers = players
                .Where(p => p != null)
                .OrderBy(p => p.SkillRating)
                .ToList();

            while (availablePlayers.Count >= 2)
            {
                List<Player> currentMatch = new List<Player>();

                Player firstPlayer = availablePlayers[0];

                currentMatch.Add(firstPlayer);
                availablePlayers.RemoveAt(0);

                for (int i = 0; i < availablePlayers.Count;)
                {
                    Player nextPlayer = availablePlayers[i];

                    if (CanMatch(firstPlayer, nextPlayer))
                    {
                        currentMatch.Add(nextPlayer);
                        availablePlayers.RemoveAt(i);
                    }
                    else
                    {
                        i++;
                    }
                }

                if (currentMatch.Count >= 2)
                {
                    matches.Add(currentMatch);
                }
            }

            return matches;
        }
    }
}
