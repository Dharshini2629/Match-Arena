
using System;

namespace MatchArena.Entities
{
    public class Matche
    {
        private int _matchID;
        private string _region;
        private DateTime _formedAt;
        private string _status;

        public Matche()
        {
            _matchID = 0;
            _region = string.Empty;
            _formedAt = DateTime.Now;
            _status = "Pending";
        }

        public Matche(int matchID, string region,
                      DateTime formedAt, string status)
        {
            MatchID = matchID;
            Region = region;
            FormedAt = formedAt;
            Status = status;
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

        public DateTime FormedAt
        {
            get { return _formedAt; }
            set { _formedAt = value; }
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
