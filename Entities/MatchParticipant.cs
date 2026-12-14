
using System;

namespace MatchArena.Entities
{
    public class MatchParticipant
    {
        private int _participantID;
        private int _matchID;
        private int _playerID;
        private string _team;

        public MatchParticipant()
        {
            _participantID = 0;
            _matchID = 0;
            _playerID = 0;
            _team = string.Empty;
        }

        public MatchParticipant(int participantID, int matchID,
                                int playerID, string team)
        {
            ParticipantID = participantID;
            MatchID = matchID;
            PlayerID = playerID;
            Team = team;
        }

        public int ParticipantID
        {
            get { return _participantID; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Participant ID cannot be negative.");
                _participantID = value;
            }
        }

        public int MatchID
        {
            get { return _matchID; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Match ID cannot be negative.");
                _matchID = value;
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

        public string Team
        {
            get { return _team; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Team cannot be empty.");
                _team = value;
            }
        }
    }
}
