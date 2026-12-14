
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Data.SqlClient;

namespace MatchArena.Util
{
    public class EventBatchWriter
    {
        private readonly List<MatchEvent> _eventBuffer =
            new List<MatchEvent>();

        private readonly object _bufferLock = new object();
        private readonly object _flushLock = new object();

        private const int _BatchSize = 100;
        private const int _MaximumAttempts = 3;

        public void RecordEvent(MatchEvent matchEvent)
        {
            if (matchEvent == null)
                throw new ArgumentNullException(nameof(matchEvent));

            if (string.IsNullOrWhiteSpace(matchEvent.EventType))
                throw new ArgumentException("Event type is required.");

            lock (_bufferLock)
            {
                _eventBuffer.Add(matchEvent);
            }
        }

        public int GetBufferedEventCount()
        {
            lock (_bufferLock)
            {
                return _eventBuffer.Count;
            }
        }

        public void FlushEvents()
        {
            lock (_flushLock)
            {
                List<MatchEvent> pendingEvents;

                lock (_bufferLock)
                {
                    if (_eventBuffer.Count == 0)
                        return;

                    pendingEvents = new List<MatchEvent>(_eventBuffer);
                }

                for (int attempt = 1; ; attempt++)
                {
                    bool commitAttempted = false;
                    bool safeToRetry = false;
                    try
                    {
                        FlushPendingEvents(
                            pendingEvents,
                            () => commitAttempted = true,
                            () => safeToRetry = true);
                        break;
                    }
                    catch (SqlException exception)
                        when (exception.IsTransient &&
                              safeToRetry &&
                              !commitAttempted &&
                              attempt < _MaximumAttempts)
                    {
                        Thread.Sleep(TimeSpan.FromMilliseconds(100 * attempt));
                    }
                }

                lock (_bufferLock)
                {
                    _eventBuffer.RemoveRange(0, pendingEvents.Count);
                }

                Console.WriteLine(
                    pendingEvents.Count + " events recorded successfully.");
            }
        }

        private void FlushPendingEvents(
            List<MatchEvent> pendingEvents,
            Action markCommitAttempted,
            Action markSafeToRetry)
        {
            using SqlConnection connection =
                new SqlConnection(PropertyUtil.GetPropertyString());
            try
            {
                connection.Open();
                EnsureEventKeyColumn(connection);
            }
            catch (SqlException exception) when (exception.IsTransient)
            {
                markSafeToRetry();
                throw;
            }

            SqlTransaction transaction;
            try
            {
                transaction = connection.BeginTransaction();
            }
            catch (SqlException exception) when (exception.IsTransient)
            {
                markSafeToRetry();
                throw;
            }

            using (transaction)
            {
                try
                {
                    for (int i = 0; i < pendingEvents.Count; i += _BatchSize)
                    {
                        List<MatchEvent> batch = pendingEvents
                            .Skip(i)
                            .Take(_BatchSize)
                            .ToList();
                        InsertBatch(connection, transaction, batch);
                    }

                    markCommitAttempted();
                    transaction.Commit();
                }
                catch
                {
                    try
                    {
                        transaction.Rollback();
                        markSafeToRetry();
                    }
                    catch (Exception rollbackException)
                    {
                        Console.Error.WriteLine(
                            "Event batch rollback failed: " +
                            rollbackException.Message);
                    }

                    throw;
                }
            }
        }

        private static void EnsureEventKeyColumn(SqlConnection connection)
        {
            using SqlCommand command = connection.CreateCommand();
            command.CommandText =
                @"IF COL_LENGTH(N'dbo.MatchEvent', N'EventKey') IS NULL
                  BEGIN
                      ALTER TABLE dbo.MatchEvent
                          ADD EventKey uniqueidentifier NOT NULL
                              CONSTRAINT DF_MatchEvent_EventKey
                              DEFAULT (NEWID()) WITH VALUES;
                  END;

                  IF NOT EXISTS
                  (
                      SELECT 1
                      FROM sys.indexes
                      WHERE object_id = OBJECT_ID(N'dbo.MatchEvent')
                        AND name = N'UQ_MatchEvent_EventKey'
                  )
                  BEGIN
                      CREATE UNIQUE INDEX UQ_MatchEvent_EventKey
                          ON dbo.MatchEvent(EventKey);
                  END;";
            command.ExecuteNonQuery();
        }

        private void InsertBatch(
            SqlConnection connection,
            SqlTransaction transaction,
            List<MatchEvent> events)
        {
            List<string> valueRows = new List<string>();

            using (SqlCommand command =
                   connection.CreateCommand())
            {
                command.Transaction = transaction;

                for (int i = 0; i < events.Count; i++)
                {
                    string eventKey = "@key" + i;
                    string eventType = "@type" + i;
                    string playerID = "@player" + i;
                    string matchID = "@match" + i;
                    string eventData = "@data" + i;

                    valueRows.Add(
                        $"({eventKey}, {eventType}, {playerID}, " +
                        $"{matchID}, {eventData})");

                    command.Parameters.Add(
                        eventKey,
                        System.Data.SqlDbType.UniqueIdentifier).Value =
                        events[i].EventKey;
                    command.Parameters.Add(
                        eventType,
                        System.Data.SqlDbType.NVarChar,
                        50).Value = events[i].EventType;

                    command.Parameters.Add(
                        playerID,
                        System.Data.SqlDbType.Int).Value =
                        (object?)events[i].PlayerID ?? DBNull.Value;

                    command.Parameters.Add(
                        matchID,
                        System.Data.SqlDbType.Int).Value =
                        (object?)events[i].MatchID ?? DBNull.Value;

                    command.Parameters.Add(
                        eventData,
                        System.Data.SqlDbType.NVarChar,
                        1000).Value =
                        (object?)events[i].EventData ?? DBNull.Value;
                }

                command.CommandText =
                    @"INSERT INTO dbo.MatchEvent
                          (EventKey, EventType, PlayerID, MatchID, EventData)
                      SELECT incoming.EventKey, incoming.EventType,
                             incoming.PlayerID, incoming.MatchID,
                             incoming.EventData
                      FROM (VALUES " + string.Join(", ", valueRows) + @")
                          AS incoming
                              (EventKey, EventType, PlayerID, MatchID, EventData)
                      WHERE NOT EXISTS
                      (
                          SELECT 1
                          FROM dbo.MatchEvent AS existing
                               WITH (UPDLOCK, HOLDLOCK)
                          WHERE existing.EventKey = incoming.EventKey
                      )";

                command.ExecuteNonQuery();
            }
        }
    }
}
