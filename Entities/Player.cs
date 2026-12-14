using System;
namespace MatchArena.Entities
{
    public class Player
    {
        private int _playerID;
        private string _username;
        private string _region;
        private int _skillRating;
        private string _status;

        public Player()
        {
            _playerID = 0;
            _username = string.Empty;
            _region = string.Empty;
            _skillRating = 1000;
            _status = "Offline";
        }

        public Player(int playerID, string username, string region,
                      int skillRating, string status)
        {
            PlayerID = playerID;
            Username = username;
            Region = region;
            SkillRating = skillRating;
            Status = status;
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

        public string Username
        {
            get { return _username; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Username cannot be empty.");
                _username = value;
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

        public override string ToString()
        {
            return $"{Username} | {Region} | Rating: {SkillRating} | {Status}";
        }
    }
}
