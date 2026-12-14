using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using MatchArena.Analytics;
using MatchArena.dao;
using MatchArena.Entities;
using MatchArena.Notifications;
using MatchArena.Pipeline;
using MatchArena.Services;
using MatchArena.Strategies;
using MatchArena.Tests;
using MatchArena.Util;
using static System.Console;

namespace MatchArena.main
{
    public static class MainModule
    {
        private static MatchArenaServiceImpl? _service;
        private static RealTimeMatchmakingEngine? _realtimeEngine;
        private static MatchmakingPipeline? _realtimePipeline;
        private static int? _lastCreatedPlayerId;
        private static long? _lastCreatedQueueEntryId;
        private static int? _lastFormedMatchId;

        public static async Task RunAsync()
        {
            bool running = true;

            try
            {
                await RunLiveRealtimeDemo();

                while (running)
                {
                    ShowMenu();
                    Console.Write("Select an option: ");

                    try
                    {
                        switch (Console.ReadLine())
                        {
                            case "1":
                                AddPlayer();
                                break;
                            case "2":
                                EnqueuePlayer();
                                break;
                            case "3":
                                DequeuePlayer();
                                break;
                            case "4":
                                FormMatch();
                                break;
                            case "5":
                                SubmitMatchResult();
                                break;
                            case "6":
                                UpdateRating();
                                break;
                            case "7":
                                ShowLeaderboard();
                                break;
                            case "8":
                                ManagePlayerBan();
                                break;
                            case "9":
                                RaiseMatchAlert();
                                break;
                            case "0":
                                running = false;
                                break;
                            default:
                                Console.WriteLine("Invalid option. Choose 0-9.");
                                break;
                        }
                    }
                    catch (Exception exception)
                    {
                        Console.WriteLine("Operation failed: " + exception.Message);
                    }

                    if (running)
                    {
                        Console.WriteLine();
                    }
                }
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(
                    "Application startup or shutdown failed: " + exception);
            }
            finally
            {
                try
                {
                    if (_realtimePipeline != null)
                        await _realtimePipeline.StopAsync();
                }
                finally
                {
                    _service?.Dispose();
                }
            }
        }

        private static void ShowMenu()
        {
            Console.WriteLine();
            Console.WriteLine("========== MATCH ARENA ==========");
            Console.WriteLine("1. Add player");
            Console.WriteLine("2. Enqueue player (required before matching)");
            Console.WriteLine("3. Dequeue player");
            Console.WriteLine("4. Form match from the queue");
            Console.WriteLine("5. Submit match result");
            Console.WriteLine("6. Update player rating");
            Console.WriteLine("7. Show regional leaderboard");
            Console.WriteLine("8. Ban or unban player");
            Console.WriteLine("9. Raise match alert");
            Console.WriteLine("0. Exit");
        }

        private static MatchArenaServiceImpl GetService()
        {
            return _service ??= new MatchArenaServiceImpl();
        }

        private static void AddPlayer()
        {
            Console.Write("Username: ");
            string username = ReadRequiredText();
            Console.Write("Place (Chennai/Mumbai/Banglore): ");
            string region = ReadRequiredText();
            int rating = ReadInt("Starting skill rating: ");

            Player player = new Player(0, username, region, rating, "Online");
            GetService().AddPlayer(player);
            _lastCreatedPlayerId = player.PlayerID;
            Console.WriteLine("Created player ID: " + player.PlayerID);
            Console.WriteLine("Next: choose option 2 to enqueue this player.");
        }

        private static void EnqueuePlayer()
        {
            string prompt = _lastCreatedPlayerId.HasValue
                ? "Player ID (Enter for last created " +
                    _lastCreatedPlayerId.Value + "): "
                : "Player ID: ";
            Console.Write(prompt);
            string? playerIdInput = Console.ReadLine();
            int playerId;
            if (string.IsNullOrWhiteSpace(playerIdInput) &&
                _lastCreatedPlayerId.HasValue)
            {
                playerId = _lastCreatedPlayerId.Value;
            }
            else if (!int.TryParse(playerIdInput, out playerId))
            {
                throw new FormatException("Enter a valid player ID.");
            }

            Console.Write("Queue place (Chennai/Mumbai/Banglore): ");
            string region = ReadRequiredText();
            long queueEntryId = GetService()
                .EnqueuePlayerAndGetQueueEntryId(playerId, region);
            _lastCreatedQueueEntryId = queueEntryId;
            Console.WriteLine("Player queued. Queue entry ID: " + queueEntryId);
            Console.WriteLine(
                "Queue at least two compatible players in the same region, " +
                "then choose option 4 to form a match.");
        }

        private static void DequeuePlayer()
        {
            string prompt = _lastCreatedQueueEntryId.HasValue
                ? "Queue entry ID (Enter for last created " +
                    _lastCreatedQueueEntryId.Value + "): "
                : "Queue entry ID: ";
            long queueEntryId = ReadLongOrDefault(
                prompt,
                _lastCreatedQueueEntryId);
            bool dequeued = GetService().DequeuePlayer(queueEntryId);
            Console.WriteLine(dequeued ? "Player dequeued." : "Waiting queue entry not found.");
        }

        private static void FormMatch()
        {
            Console.Write("Region: ");
            string region = ReadRequiredText();
            Matche? match = GetService().FormMatch(region);
            if (match == null)
            {
                Console.WriteLine(
                    "No match formed. At least two compatible Online players " +
                    "must be waiting in " + region + ". Ranked starts with a " +
                    "50-point skill band and widens by 50 points every 10 " +
                    "seconds.");
                return;
            }

            _lastFormedMatchId = match.MatchID;
            Console.WriteLine("Match formed. Match ID: " + match.MatchID);
            foreach (MatchParticipant participant in
                     GetService().GetMatchParticipants(match.MatchID))
            {
                Console.WriteLine(
                    "  Player " + participant.PlayerID + " - " +
                    participant.Team);
            }
        }

        private static void SubmitMatchResult()
        {
            string prompt = _lastFormedMatchId.HasValue
                ? "Match ID (Enter for last formed " +
                    _lastFormedMatchId.Value + "): "
                : "Match ID: ";
            int matchId = ReadIntOrDefault(prompt, _lastFormedMatchId);
            Console.Write("Winning team (Team A / Team B): ");
            string winningTeam = ReadRequiredText();
            GetService().SubmitMatchResult(matchId, winningTeam);
        }

        private static void UpdateRating()
        {
            int playerId = ReadInt("Player ID (see participants from option 7): ");
            string prompt = _lastFormedMatchId.HasValue
                ? "Match ID (Enter for last formed " +
                    _lastFormedMatchId.Value + "): "
                : "Match ID: ";
            int matchId = ReadIntOrDefault(prompt, _lastFormedMatchId);
            GetService().UpdateRating(playerId, matchId);
        }

        private static void EditOperationalRecords()
        {
            Console.WriteLine("Record types:");
            Console.WriteLine("1. Player profiles");
            Console.WriteLine("2. Waiting queue entries");
            Console.WriteLine("3. Active matches");
            Console.WriteLine("4. Active player bans");
            Console.WriteLine("5. Match alerts");

            int recordTypeInput = ReadInt("Choose a record type (0 to cancel): ");
            if (recordTypeInput == 0)
                return;
            if (!Enum.IsDefined(typeof(EditableRecordType), recordTypeInput))
                throw new ArgumentOutOfRangeException(
                    nameof(recordTypeInput),
                    "Choose a record type from 1 to 5.");

            EditableRecordType recordType =
                (EditableRecordType)recordTypeInput;
            IReadOnlyList<EditableRecord> records =
                GetService().GetEditableRecords(recordType);
            if (records.Count == 0)
            {
                Console.WriteLine("No editable records of that type were found.");
                return;
            }

            Console.WriteLine("Available records:");
            foreach (EditableRecord record in records)
            {
                Console.WriteLine(record.Id + ". " + record.Summary);
                foreach (EditableField field in record.Fields)
                {
                    Console.WriteLine(
                        "   " + field.Name + ": " + field.Value +
                        (field.CanEdit ? string.Empty : " (read-only)"));
                }
            }

            Console.Write("Enter record ID to edit: ");
            string recordId = ReadRequiredText();
            EditableRecord? selectedRecord = records.FirstOrDefault(
                record => record.Id.Equals(
                    recordId,
                    StringComparison.Ordinal));
            if (selectedRecord == null)
                throw new KeyNotFoundException(
                    "The selected record was not in the displayed list.");

            List<EditableField> editableFields = selectedRecord.Fields
                .Where(field => field.CanEdit)
                .ToList();
            foreach (int index in Enumerable.Range(0, editableFields.Count))
            {
                EditableField field = editableFields[index];
                Console.WriteLine(
                    (index + 1) + ". " + field.Name +
                    " (current: " + field.Value + ")");
            }

            int fieldNumber = ReadInt("Choose a field to change: ");
            if (fieldNumber < 1 || fieldNumber > editableFields.Count)
                throw new ArgumentOutOfRangeException(
                    nameof(fieldNumber),
                    "Choose one of the displayed editable fields.");

            EditableField selectedField = editableFields[fieldNumber - 1];
            Console.Write("New " + selectedField.Name + ": ");
            string newValue = ReadRequiredText();
            GetService().UpdateEditableRecord(
                recordType,
                selectedRecord.Id,
                selectedField.Name,
                newValue);
            Console.WriteLine("Record updated successfully.");
        }

        private static void ShowLeaderboard()
        {
            Console.Write("Region: ");
            string region = ReadRequiredText();
            int topN = ReadInt("Number of entries: ");

            var entries = GetService().GetLeaderboardSnapshot(region, topN);
            if (entries.Count == 0)
            {
                Console.WriteLine("No leaderboard entries found.");
                return;
            }

            foreach (LeaderboardEntry entry in entries)
            {
                Console.WriteLine(
                    entry.EntryID + ". Player " + entry.PlayerID +
                    " - rating " + entry.SkillRating);
            }
        }

        private static void BanPlayer()
        {
            int playerId = ReadInt("Player ID: ");
            int minutes = ReadInt("Ban duration in minutes: ");
            Console.Write("Reason: ");
            string reason = ReadRequiredText();
            bool banned = GetService().BanPlayer(
                playerId, TimeSpan.FromMinutes(minutes), reason);
            Console.WriteLine(banned ? "Player banned." : "Ban was not applied.");
        }

        private static void ManagePlayerBan()
        {
            Console.WriteLine("1. Ban player");
            Console.WriteLine("2. Unban player");
            Console.Write("Choose an action (0 to cancel): ");
            switch (Console.ReadLine())
            {
                case "1":
                    BanPlayer();
                    break;
                case "2":
                    UnbanPlayer();
                    break;
                case "0":
                    return;
                default:
                    throw new ArgumentOutOfRangeException(
                        "action",
                        "Choose 0, 1, or 2.");
            }
        }

        private static void UnbanPlayer()
        {
            int playerId = ReadInt("Player ID: ");
            bool unbanned = GetService().UnbanPlayer(playerId);
            Console.WriteLine(unbanned ? "Player unbanned." : "No active ban found.");
        }

        private static void ShowDatabaseAnalytics()
        {
            MatchArenaAnalytics analytics = GetService().GetAnalyticsSnapshot();
            Console.WriteLine("Players: " + analytics.TotalPlayers);
            Console.WriteLine("Waiting players: " + analytics.WaitingPlayers);
            Console.WriteLine("Matches: " + analytics.TotalMatches);
            Console.WriteLine("Completed matches: " + analytics.CompletedMatches);
            Console.WriteLine("In-progress matches: " + analytics.InProgressMatches);
            Console.WriteLine("Match results: " + analytics.TotalMatchResults);
            Console.WriteLine("Active bans: " + analytics.ActiveBans);

            foreach (var region in analytics.WaitingPlayersByRegion)
            {
                Console.WriteLine(
                    region.Key + " queue depth: " + region.Value);
            }
        }

        private static void FlushEvents()
        {
            GetService().FlushEventRecords();
        }

        private static void RaiseMatchAlert()
        {
            int matchId = ReadInt("Match ID: ");
            Console.Write("Alert type: ");
            string alertType = ReadRequiredText();
            Console.Write("Message: ");
            string message = ReadRequiredText();
            Console.Write("New match status: ");
            string newStatus = ReadRequiredText();
            GetService().RaiseMatchAlert(
                matchId, alertType, message, newStatus);
        }

        private static void RunDatabaseTests()
        {
            Sprint4DatabaseTests.TestDatabaseConnection();
            Sprint4DatabaseTests.TestBatchEventRecording();
            Sprint4DatabaseTests.TestAlertTransaction();
            Sprint4DatabaseTests.TestAlertTransactionRollback();
            Sprint4DatabaseTests.TestCompleteMatchmakingWorkflow();
            Sprint4DatabaseTests.TestDatabasePlayerExceptions();
            Sprint4DatabaseTests.TestDatabaseEnqueueAndDequeue();
        }

        private static async Task RunRealtimeSimulation()
        {
            const int sessionCount = 2000;

            RealTimeMatchmakingEngine engine = GetRealtimeEngine();
            EnsureRealtimeMatcherIsRunning(engine);
            string[] regions = { "Asia", "Europe", "North America", "South America", "Oceania" };
            QueueJoinProducer producer = GetRealtimePipeline().Producer;
            long previousParticipantCount =
                engine.GetMatchedPlayerCount();
            long previousMatchCount =
                (await engine.GetDashboardSnapshotAsync()).TotalMatchesFormed;
            int firstPlayerId = checked(
                100000 + (int)previousParticipantCount);
            Stopwatch stopwatch = Stopwatch.StartNew();

            int queued = await producer.ProduceSessionsAsync(
                sessionCount,
                regions,
                (index, region) => new Player(
                    firstPlayerId + index,
                    "sim-player-" + (firstPlayerId + index),
                    region,
                    Random.Shared.Next(990, 1011),
                    "Online"),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(250));

            while (engine.GetMatchedPlayerCount() <
                       previousParticipantCount + sessionCount &&
                   stopwatch.Elapsed < TimeSpan.FromSeconds(15))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20));
            }
            stopwatch.Stop();

            IReadOnlyList<MatchParticipant> participants =
                engine.GetAllMatchParticipants()
                    .Where(item =>
                        item.PlayerID >= firstPlayerId &&
                        item.PlayerID < firstPlayerId + sessionCount)
                    .ToList();
            MatchmakingDashboardSnapshot snapshot =
                await engine.GetDashboardSnapshotAsync();

            if (participants.Count != sessionCount ||
                participants.Select(item => item.PlayerID).Distinct().Count()
                    != sessionCount)
                throw new InvalidOperationException(
                    "The acceptance run did not match every player exactly once.");

            if (stopwatch.Elapsed >= TimeSpan.FromSeconds(15) ||
                snapshot.MaximumMatchLatency >= TimeSpan.FromSeconds(15))
                throw new TimeoutException(
                    "Matchmaking latency exceeded the 15-second acceptance limit.");

            Console.WriteLine(
                "PASS: " + queued + " concurrent sessions across " +
                regions.Length + " regions; " +
                (snapshot.TotalMatchesFormed - previousMatchCount) +
                " matches formed.");
            Console.WriteLine(
                "Matched players: " + participants.Count +
                " | Duplicate assignments: 0");
            Console.WriteLine(
                "Elapsed: " + stopwatch.Elapsed.TotalSeconds.ToString("F2") +
                " s | Max match latency: " +
                snapshot.MaximumMatchLatency.TotalMilliseconds.ToString("F0") +
                " ms | Matches/minute: " +
                snapshot.MatchesFormedLastMinute);

            foreach (RegionalDashboardSnapshot region in snapshot.Regions)
            {
                Console.WriteLine(
                    region.Region + ": queue=" + region.QueueDepth +
                    ", average wait=" +
                    region.AverageWaitingTime.TotalMilliseconds.ToString("F0") +
                    " ms, top players=" + region.TopPlayers.Count);
            }
        }

        private static async Task RunLiveRealtimeDemo()
        {
            const int playersPerBatch = 20;
            string[] regions =
            {
                "Asia", "Europe", "North America", "South America", "Oceania"
            };
            RealTimeMatchmakingEngine engine = GetRealtimeEngine();
            EnsureRealtimeMatcherIsRunning(engine);
            using CancellationTokenSource cancellation =
                new CancellationTokenSource();

            long nextPlayerId = 1_000_000;
            Task producerTask = ProduceLiveSessionsAsync(
                GetRealtimePipeline().Producer,
                regions,
                playersPerBatch,
                () => Interlocked.Add(ref nextPlayerId, playersPerBatch)
                    - playersPerBatch + 1,
                cancellation.Token);
            Task dashboardTask = RefreshDashboardAsync(
                engine,
                cancellation.Token);

            Console.WriteLine(
                "Live simulated players are joining across " +
                regions.Length +
                " regions. Press Enter to stop and open the main menu.");
            Console.ReadLine();
            cancellation.Cancel();
            await Task.WhenAll(producerTask, dashboardTask);
        }

        private static async Task ProduceLiveSessionsAsync(
            QueueJoinProducer producer,
            string[] regions,
            int playersPerBatch,
            Func<long> nextPlayerId,
            CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    int firstPlayerId = checked((int)nextPlayerId());
                    await producer.ProduceSessionsAsync(
                        playersPerBatch,
                        regions,
                        (index, region) => new Player(
                            checked(firstPlayerId + index),
                            "live-player-" + (firstPlayerId + index),
                            region,
                            Random.Shared.Next(950, 1051),
                            "Online"),
                        TimeSpan.Zero,
                        TimeSpan.FromMilliseconds(250),
                        cancellationToken);
                    await Task.Delay(
                        TimeSpan.FromMilliseconds(500),
                        cancellationToken);
                }
            }
            catch (OperationCanceledException) when (
                cancellationToken.IsCancellationRequested)
            {
            }
        }

        private static void TestDatabaseConnection()
        {
            SqlConnection? databaseConnection = null;
            try
            {
                databaseConnection = DBConnection.GetConnection();
                Console.WriteLine("Database connection succeeded.");
                Console.WriteLine("Database: " + databaseConnection.Database);
                Console.WriteLine("Server: " + databaseConnection.DataSource);
                Console.WriteLine("State: " + databaseConnection.State);
            }
            catch (Exception exception)
            {
                Console.WriteLine("Database connection failed: " +
                    exception.Message);
            }
            finally
            {
                if (databaseConnection != null)
                    DBConnection.CloseConnection(databaseConnection);
            }
        }

        private static async Task RefreshDashboardAsync(
            RealTimeMatchmakingEngine engine,
            CancellationToken cancellationToken)
        {
            try
            {
                while (true)
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(3),
                        cancellationToken);
                    MatchmakingDashboardSnapshot snapshot =
                        await engine.GetDashboardSnapshotAsync(
                            cancellationToken);

                    PrintDashboard(snapshot);
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
            }
        }

        private static void PrintDashboard(
            MatchmakingDashboardSnapshot snapshot)
        {
            Console.WriteLine();
            Console.WriteLine(
                "LIVE MATCHMAKING DASHBOARD - " +
                snapshot.CapturedAt.ToLocalTime().ToString("T"));
            Console.WriteLine("1. Queue depth and average wait time");

            foreach (RegionalDashboardSnapshot region in snapshot.Regions)
            {
                Console.WriteLine(
                    "  " + region.Region + ": queue=" + region.QueueDepth +
                    ", average wait=" +
                    region.AverageWaitingTime.TotalSeconds
                        .ToString("F1") + " s");
            }

            Console.WriteLine(
                "2. Matches formed in last minute: " +
                snapshot.MatchesFormedLastMinute);
            Console.WriteLine(
                "Total matches: " + snapshot.TotalMatchesFormed +
                " | Average match latency: " +
                snapshot.AverageMatchLatency.TotalMilliseconds
                    .ToString("F0") + " ms | Max: " +
                snapshot.MaximumMatchLatency.TotalMilliseconds.ToString("F0") +
                " ms | P95: " +
                snapshot.Percentile95MatchLatency.TotalMilliseconds
                    .ToString("F0") + " ms");
            Console.WriteLine("3. Current top-10 regional leaderboard");

            foreach (RegionalDashboardSnapshot region in snapshot.Regions)
            {
                Console.WriteLine(
                    "  " + region.Region + ": " +
                    (region.TopPlayers.Count == 0
                        ? "No players"
                        : string.Join(
                            ", ",
                            region.TopPlayers.Select(player =>
                                player.Username + " (" +
                                player.SkillRating + ")"))));
            }

            Console.WriteLine(
                "4. Manual ban/unban: use main-menu options 11 and 12 " +
                "after stopping the live dashboard.");
        }

        private static RealTimeMatchmakingEngine GetRealtimeEngine()
        {
            return _realtimeEngine ??= new RealTimeMatchmakingEngine(
                new RankedStrategy(),
                new MatchNotificationService());
        }

        private static MatchmakingPipeline GetRealtimePipeline()
        {
            return _realtimePipeline ??= new MatchmakingPipeline(
                GetRealtimeEngine());
        }

        private static void EnsureRealtimeMatcherIsRunning(
            RealTimeMatchmakingEngine engine)
        {
            MatchmakingPipeline pipeline = GetRealtimePipeline();
            if (!ReferenceEquals(pipeline.Engine, engine))
                throw new InvalidOperationException(
                    "The pipeline is configured with a different engine.");
            if (!pipeline.IsRunning)
                pipeline.Start();
        }

        private static int ReadInt(string prompt)
        {
            Console.Write(prompt);
            if (!int.TryParse(Console.ReadLine(), out int value))
            {
                throw new FormatException("Enter a valid whole number.");
            }

            return value;
        }

        private static long ReadLongOrDefault(
            string prompt,
            long? defaultValue)
        {
            Console.Write(prompt);
            string? input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input) && defaultValue.HasValue)
                return defaultValue.Value;
            if (!long.TryParse(input, out long value))
            {
                throw new FormatException("Enter a valid whole number.");
            }

            return value;
        }

        private static int ReadIntOrDefault(
            string prompt,
            int? defaultValue)
        {
            Console.Write(prompt);
            string? input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input) && defaultValue.HasValue)
                return defaultValue.Value;
            if (!int.TryParse(input, out int value))
                throw new FormatException("Enter a valid whole number.");

            return value;
        }

        private static string ReadRequiredText()
        {
            string? value = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("This value cannot be empty.");
            }

            return value.Trim();
        }
    }
}
