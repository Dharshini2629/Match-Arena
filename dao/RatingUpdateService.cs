using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Exceptions;

namespace MatchArena.dao
{
    public sealed class RatingMatchParticipant
    {
        public int PlayerID { get; }
        public string Team { get; }
        public int SkillRating { get; }
        public string Username { get; }
        public string Region { get; }
        public string Status { get; }

        public RatingMatchParticipant(
            int playerId,
            string team,
            int skillRating,
            string username,
            string region,
            string status)
        {
            PlayerID = playerId;
            Team = team;
            SkillRating = skillRating;
            Username = username;
            Region = region;
            Status = status;
        }
    }

    public sealed class RatingMatchData
    {
        public string WinningTeam { get; }
        public IReadOnlyList<RatingMatchParticipant> Participants { get; }

        public RatingMatchData(
            string winningTeam,
            IReadOnlyList<RatingMatchParticipant> participants)
        {
            WinningTeam = winningTeam;
            Participants = participants;
        }
    }

    public sealed class RatingUpdateResult
    {
        public int NewRating { get; }
        public RatingMatchParticipant Player { get; }

        public RatingUpdateResult(
            int newRating,
            RatingMatchParticipant player)
        {
            NewRating = newRating;
            Player = player;
        }
    }

    public interface IRatingUpdateDao
    {
        int ExecuteRatingUpdate(
            int playerId,
            int matchId,
            Func<RatingMatchData, int> calculateNewRating);
    }

    public sealed class RatingUpdateService
    {
        private readonly IRatingUpdateDao _ratingDao;
        private readonly Dictionary<int, Dictionary<int, int>> _ratingSnapshots =
            new Dictionary<int, Dictionary<int, int>>();
        private readonly HashSet<(int PlayerId, int MatchId)> _completedUpdates =
            new HashSet<(int, int)>();
        private readonly object _syncRoot = new object();

        public RatingUpdateService(IRatingUpdateDao ratingDao)
        {
            this._ratingDao = ratingDao ??
                throw new ArgumentNullException(nameof(ratingDao));
        }

        public RatingUpdateResult UpdateRating(int playerId, int matchId)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (matchId <= 0)
                throw new ArgumentOutOfRangeException(nameof(matchId));

            lock (_syncRoot)
            {
                if (_completedUpdates.Contains((playerId, matchId)))
                    throw new InvalidMatchStateException(
                        "Player rating already updated for this match.");

                Dictionary<int, int>? newSnapshot = null;
                RatingMatchParticipant? updatedPlayer = null;
                int newRating = _ratingDao.ExecuteRatingUpdate(
                    playerId,
                    matchId,
                    matchData =>
                    {
                        RatingMatchParticipant? participant =
                            matchData.Participants.FirstOrDefault(item =>
                                item.PlayerID == playerId);
                        if (participant == null)
                            throw new InvalidMatchStateException(
                                "Player did not participate in this match.");

                        List<RatingMatchParticipant> opponents =
                            matchData.Participants
                                .Where(item => !string.Equals(
                                    item.Team,
                                    participant.Team,
                                    StringComparison.OrdinalIgnoreCase))
                                .ToList();
                        if (opponents.Count == 0)
                            throw new InvalidMatchStateException(
                                "No opponents were recorded for this match.");

                        if (!_ratingSnapshots.TryGetValue(
                                matchId,
                                out Dictionary<int, int>? originalRatings))
                        {
                            newSnapshot = matchData.Participants
                                .GroupBy(item => item.PlayerID)
                                .ToDictionary(
                                    group => group.Key,
                                    group => group.First().SkillRating);
                            originalRatings = newSnapshot;
                        }

                        if (!originalRatings.TryGetValue(
                                playerId,
                                out int playerRating))
                            throw new InvalidMatchStateException(
                                "Player rating snapshot is missing.");

                        int[] opponentRatings = opponents
                            .Select(opponent =>
                            {
                                if (!originalRatings.TryGetValue(
                                        opponent.PlayerID,
                                        out int rating))
                                    throw new InvalidMatchStateException(
                                        "Opponent rating snapshot is missing.");
                                return rating;
                            })
                            .ToArray();

                        double opponentAverage = opponentRatings.Average();
                        bool won = string.Equals(
                            participant.Team,
                            matchData.WinningTeam,
                            StringComparison.OrdinalIgnoreCase);
                        updatedPlayer = participant;
                        return EloRatingCalculator.Calculate(
                            playerRating,
                            opponentAverage,
                            won);
                    });

                if (updatedPlayer == null)
                    throw new InvalidOperationException(
                        "Rating DAO did not evaluate the match rating.");

                if (newSnapshot != null)
                    _ratingSnapshots.Add(matchId, newSnapshot);
                _completedUpdates.Add((playerId, matchId));

                return new RatingUpdateResult(newRating, updatedPlayer);
            }
        }
    }

    public static class EloRatingCalculator
    {
        public static int Calculate(
            int playerRating,
            double opponentAverage,
            bool won)
        {
            if (playerRating < 0)
                throw new ArgumentOutOfRangeException(nameof(playerRating));
            if (double.IsNaN(opponentAverage) ||
                double.IsInfinity(opponentAverage) ||
                opponentAverage < 0)
                throw new ArgumentOutOfRangeException(nameof(opponentAverage));

            double expectedScore = 1.0 /
                (1.0 + Math.Pow(
                    10,
                    (opponentAverage - playerRating) / 400.0));
            double actualScore = won ? 1.0 : 0.0;

            return Math.Max(
                0,
                (int)Math.Round(
                    playerRating + 32 * (actualScore - expectedScore)));
        }
    }
}
