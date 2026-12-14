
using System;

namespace MatchArena.Entities
{
    public class MatchResult
    {
        private int _resultID;
        private int _matchID;
        private string _winningTeam;
        private DateTime _recordedAt;

        public MatchResult()
        {
            _resultID = 0;
            _matchID = 0;
            _winningTeam = string.Empty;
            _recordedAt = DateTime.Now;
        }

        public MatchResult(int resultID, int matchID,
                           string winningTeam, DateTime recordedAt)
        {
            ResultID = resultID;
            MatchID = matchID;
            WinningTeam = winningTeam;
            RecordedAt = recordedAt;
        }

        public int ResultID
        {
            get { return _resultID; }
            set
            {
                if (value < 0)
                    throw new ArgumentException("Result ID cannot be negative.");
                _resultID = value;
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

        public string WinningTeam
        {
            get { return _winningTeam; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Winning team cannot be empty.");
                _winningTeam = value;
            }
        }

        public DateTime RecordedAt
        {
            get { return _recordedAt; }
            set { _recordedAt = value; }
        }
    }
}
