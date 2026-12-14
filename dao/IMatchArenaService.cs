using System;
using System.Collections.Generic;
using MatchArena.Entities;

namespace MatchArena.dao
{
    public interface IMatchArenaService
    {
        bool EnqueuePlayer(int playerId, string region);
        long EnqueuePlayerAndGetQueueEntryId(int playerId, string region);
        bool DequeuePlayer(long queueEntryId);
        Matche? FormMatch(string region);
        void SubmitMatchResult(int matchId, string winningTeam);
        void UpdateRating(int playerId, int matchId);
        List<LeaderboardEntry> GetLeaderboardSnapshot(string region, int topN);
        bool BanPlayer(int playerId, TimeSpan duration, string reason);
        bool UnbanPlayer(int playerId);
    }
}