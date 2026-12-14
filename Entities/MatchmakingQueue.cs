
using System;

namespace MatchArena.Entities
{
    public class MatchmakingQueue
    {
        private long _queueEntryID;
        private int _playerID;
        private string _region;
        private int _skillRating;
        private DateTime _joinedAt;
        private string _status;

        public MatchmakingQueue()
        {
            _queueEntryID = 0;
            _playerID = 0;
            _region = string.Empty;
            _skillRating = 1000;
            _joinedAt = DateTime.Now;
            _status = "Waiting";
        }

        public MatchmakingQueue(long queueEntryID, int playerID,
            string region, int skillRating, DateTime joinedAt, string status)
        {
            QueueEntryID = queueEntryID;
            PlayerID = playerID;
            Region = region;
            SkillRating = skillRating;
            JoinedAt = joinedAt;
            Status = status;
        }

        public long QueueEntryID
        {
            get { return _queueEntryID; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Queue entry ID cannot be negative.");
                _queueEntryID = value;
            }
        }

        public int PlayerID
        {
            get { return _playerID; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Player ID cannot be negative.");
                _playerID = value;
            }
        }

        public string Region
        {
            get { return _region; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Region cannot be empty.");
                _region = value;
            }
        }

        public int SkillRating
        {
            get { return _skillRating; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Skill rating cannot be negative.");
                _skillRating = value;
            }
        }

        public DateTime JoinedAt
        {
            get { return _joinedAt; }
            set { _joinedAt = value; }
        }

        public string Status
        {
            get { return _status; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Status cannot be empty.");
                _status = value;
            }
        }
    }
}
