using MatchArena.Entities;
using MatchArena.dao;

namespace MatchArena.Tests.TestHelpers;

internal static class TestDataFactory
{
    public static Player CreatePlayer(
        int id,
        string region = "Asia",
        int rating = 1000,
        string status = "Online")
    {
        return new Player(id, "player-" + id, region, rating, status);
    }

    public static MatchmakingQueue CreateQueueEntry(
        long queueId,
        int playerId,
        string region,
        int rating = 1000,
        DateTime? joinedAt = null)
    {
        return new MatchmakingQueue(
            queueId,
            playerId,
            region,
            rating,
            joinedAt ?? DateTime.UtcNow,
            "Waiting");
    }

    public static RatingMatchData CreateRatingMatchData(
        int playerOneRating = 1000,
        int playerTwoRating = 1000)
    {
        return new RatingMatchData(
            "Team A",
            new[]
            {
                new RatingMatchParticipant(
                    1, "Team A", playerOneRating, "player-1", "Asia", "Online"),
                new RatingMatchParticipant(
                    2, "Team B", playerTwoRating, "player-2", "Asia", "Online")
            });
    }
}
