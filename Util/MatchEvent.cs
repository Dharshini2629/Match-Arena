using System;

namespace MatchArena.Util
{
    public sealed class MatchEvent
    {
        public Guid EventKey { get; }
        public string EventType { get; }
        public int? PlayerID { get; }
        public int? MatchID { get; }
        public string? EventData { get; }

        public MatchEvent(
            string eventType,
            int? playerId,
            int? matchId,
            string? eventData)
        {
            if (string.IsNullOrWhiteSpace(eventType))
                throw new ArgumentException("Event type is required.", nameof(eventType));

            EventKey = Guid.NewGuid();
            EventType = eventType;
            PlayerID = playerId;
            MatchID = matchId;
            EventData = eventData;
        }
    }
}
