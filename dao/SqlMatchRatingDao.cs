using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.SqlClient;
using MatchArena.Exceptions;

namespace MatchArena.dao
{
    public sealed class SqlMatchRatingDao : IRatingUpdateDao
    {
        private readonly Func<SqlConnection> _getConnection;

        public SqlMatchRatingDao(Func<SqlConnection> getConnection)
        {
            this._getConnection = getConnection ??
                throw new ArgumentNullException(nameof(getConnection));
        }

        public int ExecuteRatingUpdate(
            int playerId,
            int matchId,
            Func<RatingMatchData, int> calculateNewRating)
        {
            ArgumentNullException.ThrowIfNull(calculateNewRating);

            SqlConnection connection = _getConnection();
            using SqlTransaction transaction = connection.BeginTransaction();

            try
            {
                string winningTeam;
                using (SqlCommand resultCommand = new SqlCommand(
                    @"SELECT WinningTeam
                      FROM MatchResult WITH (UPDLOCK, ROWLOCK)
                      WHERE MatchID = @MatchID",
                    connection,
                    transaction))
                {
                    AddParameter(
                        resultCommand,
                        "@MatchID",
                        SqlDbType.Int,
                        matchId);
                    object? result = resultCommand.ExecuteScalar();
                    if (result == null || result == DBNull.Value)
                        throw new InvalidMatchStateException(
                            "Match result has not been submitted.");

                    winningTeam = Convert.ToString(result)!;
                }

                List<RatingMatchParticipant> participants =
                    new List<RatingMatchParticipant>();
                using (SqlCommand participantsCommand = new SqlCommand(
                    @"SELECT mp.PlayerID, mp.Team, p.SkillRating,
                             p.Username, p.Region, p.Status
                      FROM MatchParticipant AS mp WITH (UPDLOCK, ROWLOCK)
                      INNER JOIN Player AS p ON p.PlayerID = mp.PlayerID
                      WHERE mp.MatchID = @MatchID",
                    connection,
                    transaction))
                {
                    AddParameter(
                        participantsCommand,
                        "@MatchID",
                        SqlDbType.Int,
                        matchId);

                    using SqlDataReader reader =
                        participantsCommand.ExecuteReader();
                    while (reader.Read())
                    {
                        participants.Add(new RatingMatchParticipant(
                            reader.GetInt32(0),
                            reader.GetString(1),
                            reader.GetInt32(2),
                            reader.GetString(3),
                            reader.GetString(4),
                            reader.GetString(5)));
                    }
                }

                RatingMatchData data =
                    new RatingMatchData(winningTeam, participants);
                RatingMatchParticipant? targetPlayer =
                    participants.Find(item => item.PlayerID == playerId);
                if (targetPlayer == null)
                    throw new InvalidMatchStateException(
                        "Player did not participate in this match.");

                int newRating = calculateNewRating(data);

                using (SqlCommand updatePlayer = new SqlCommand(
                    @"UPDATE Player
                      SET SkillRating = @SkillRating
                      WHERE PlayerID = @PlayerID",
                    connection,
                    transaction))
                {
                    AddParameter(
                        updatePlayer,
                        "@SkillRating",
                        SqlDbType.Int,
                        newRating);
                    AddParameter(
                        updatePlayer,
                        "@PlayerID",
                        SqlDbType.Int,
                        playerId);

                    if (updatePlayer.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException(
                            "Player rating update failed.");
                }

                using (SqlCommand insertLeaderboard = new SqlCommand(
                    @"INSERT INTO LeaderboardEntry
                          (PlayerID, SkillRating, UpdatedAt)
                      VALUES
                          (@PlayerID, @SkillRating, @UpdatedAt)",
                    connection,
                    transaction))
                {
                    AddParameter(
                        insertLeaderboard,
                        "@PlayerID",
                        SqlDbType.Int,
                        playerId);
                    AddParameter(
                        insertLeaderboard,
                        "@SkillRating",
                        SqlDbType.Int,
                        newRating);
                    AddParameter(
                        insertLeaderboard,
                        "@UpdatedAt",
                        SqlDbType.DateTime2,
                        DateTime.Now);
                    insertLeaderboard.ExecuteNonQuery();
                }

                using (SqlCommand insertHistory = new SqlCommand(
                    @"INSERT INTO RatingHistory
                          (PlayerID, MatchID, OldSkillRating,
                           NewSkillRating, UpdatedAt)
                      VALUES
                          (@PlayerID, @MatchID, @OldSkillRating,
                           @NewSkillRating, @UpdatedAt)",
                    connection,
                    transaction))
                {
                    AddParameter(
                        insertHistory,
                        "@PlayerID",
                        SqlDbType.Int,
                        playerId);
                    AddParameter(
                        insertHistory,
                        "@MatchID",
                        SqlDbType.Int,
                        matchId);
                    AddParameter(
                        insertHistory,
                        "@OldSkillRating",
                        SqlDbType.Int,
                        targetPlayer.SkillRating);
                    AddParameter(
                        insertHistory,
                        "@NewSkillRating",
                        SqlDbType.Int,
                        newRating);
                    AddParameter(
                        insertHistory,
                        "@UpdatedAt",
                        SqlDbType.DateTime2,
                        DateTime.UtcNow);
                    insertHistory.ExecuteNonQuery();
                }

                transaction.Commit();
                return newRating;
            }
            catch (Exception operationException)
            {
                try
                {
                    transaction.Rollback();
                }
                catch (Exception rollbackException)
                {
                    throw new AggregateException(
                        "The rating update and transaction rollback both failed.",
                        operationException,
                        rollbackException);
                }

                throw;
            }
        }

        private static void AddParameter(
            SqlCommand command,
            string name,
            SqlDbType type,
            object value)
        {
            command.Parameters.Add(name, type).Value = value;
        }
    }
}
