
using System;

namespace MatchArena.Entities
{
    public class LeaderboardEntry
    {
        private int _entryID;
        private int _playerID;
        private int _skillRating;
        private DateTime _updatedAt;

        public LeaderboardEntry()
        {
            _entryID = 0;
            _playerID = 0;
            _skillRating = 1000;
            _updatedAt = DateTime.Now;
        }

        public LeaderboardEntry(int entryID, int playerID,
                                int skillRating, DateTime updatedAt)
        {
            EntryID = entryID;
            PlayerID = playerID;
            SkillRating = skillRating;
            UpdatedAt = updatedAt;
        }

        public int EntryID
        {
            get { return _entryID; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Entry ID cannot be negative.");
                _entryID = value;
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

        public DateTime UpdatedAt
        {
            get { return _updatedAt; }
            set { _updatedAt = value; }
        }
    }
}
