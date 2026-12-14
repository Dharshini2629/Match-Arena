
using System;
using Microsoft.Data.SqlClient;

namespace MatchArena.Util
{
    public class MatchAlertService
    {
        public void RaiseAlert(
            int matchId,
            string alertType,
            string message,
            string newMatchStatus)
        {
            if (string.IsNullOrWhiteSpace(alertType))
                throw new ArgumentException(
                    "Alert type is required.");

            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException(
                    "Alert message is required.");

            if (message.Length > 500)
                throw new ArgumentException(
                    "Alert message cannot exceed 500 characters.");

            if (string.IsNullOrWhiteSpace(newMatchStatus))
                throw new ArgumentException(
                    "Match status is required.");

            using (SqlConnection connection =
                   new SqlConnection(
                       PropertyUtil.getPropertyString()))
            {
                connection.Open();

                using (SqlTransaction transaction =
                       connection.BeginTransaction())
                {
                    try
                    {
                        // Step 1: Insert alert
                        using (SqlCommand alertCommand =
                               new SqlCommand(
                                   @"INSERT INTO MatchAlert
                                     (MatchID, AlertType, Message, CreatedAt)
                                     VALUES
                                     (@MatchID, @AlertType, @Message, @CreatedAt)",
                                   connection,
                                   transaction))
                        {
                            alertCommand.Parameters.Add(
                                "@MatchID",
                                System.Data.SqlDbType.Int
                            ).Value = matchId;

                            alertCommand.Parameters.Add(
                                "@AlertType",
                                System.Data.SqlDbType.NVarChar,
                                50
                            ).Value = alertType;

                            alertCommand.Parameters.Add(
                                "@Message",
                                System.Data.SqlDbType.NVarChar,
                                500
                            ).Value = message;

                            alertCommand.Parameters.Add(
                                "@CreatedAt",
                                System.Data.SqlDbType.DateTime2
                            ).Value = DateTime.Now;

                            alertCommand.ExecuteNonQuery();
                        }

                        // Step 2: Update match status
                        using (SqlCommand updateCommand =
                               new SqlCommand(
                                   @"UPDATE Matche
                                     SET Status = @Status
                                     WHERE MatchID = @MatchID",
                                   connection,
                                   transaction))
                        {
                            updateCommand.Parameters.Add(
                                "@Status",
                                System.Data.SqlDbType.NVarChar,
                                20
                            ).Value = newMatchStatus;

                            updateCommand.Parameters.Add(
                                "@MatchID",
                                System.Data.SqlDbType.Int
                            ).Value = matchId;

                            int rows =
                                updateCommand.ExecuteNonQuery();

                            if (rows != 1)
                            {
                                throw new InvalidOperationException(
                                    "Match not found. Alert cancelled.");
                            }
                        }

                        transaction.Commit();

                        Console.WriteLine(
                            "Alert raised successfully!");

                        Console.WriteLine(
                            "Match status updated successfully.");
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
                                "The alert operation and transaction rollback " +
                                "both failed.",
                                operationException,
                                rollbackException);
                        }

                        throw;
                    }
                }
            }
        }
    }
}
