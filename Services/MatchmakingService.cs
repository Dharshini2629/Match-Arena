using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Entities;
using MatchArena.Strategies;

namespace MatchArena.Services
{
    public class MatchmakingService
    {
        private int _nextMatchId = 1;
        private int _nextParticipantId = 1;

        public (List<Matche> Matches, List<MatchParticipant> Participants)
            FormMatches(
                IEnumerable<MatchmakingQueue> queueEntries,
                MatchmakingStrategy strategy)
        {
            ArgumentNullException.ThrowIfNull(queueEntries);
            ArgumentNullException.ThrowIfNull(strategy);

            List<MatchmakingQueue> waitingEntries = queueEntries
                .Where(entry => entry != null &&
                                string.Equals(
                                    entry.Status,
                                    "Waiting",
                                    StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.JoinedAt)
                .ToList();

            List<Matche> matches = new List<Matche>();
            List<MatchParticipant> participants =
                new List<MatchParticipant>();

            for (int i = 0; i < waitingEntries.Count; i++)
            {
                MatchmakingQueue first = waitingEntries[i];
                if (!string.Equals(
                        first.Status,
                        "Waiting",
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                for (int j = i + 1; j < waitingEntries.Count; j++)
                {
                    MatchmakingQueue second = waitingEntries[j];

                    if (!strategy.CanMatch(first, second))
                        continue;

                    Matche match = new Matche(
                        _nextMatchId++,
                        first.Region,
                        DateTime.UtcNow,
                        "Formed");

                    matches.Add(match);
                    participants.Add(new MatchParticipant(
                        _nextParticipantId++,
                        match.MatchID,
                        first.PlayerID,
                        "Team A"));
                    participants.Add(new MatchParticipant(
                        _nextParticipantId++,
                        match.MatchID,
                        second.PlayerID,
                        "Team B"));

                    first.Status = "Matched";
                    second.Status = "Matched";
                    break;
                }
            }

            return (matches, participants);
        }
    }
}
