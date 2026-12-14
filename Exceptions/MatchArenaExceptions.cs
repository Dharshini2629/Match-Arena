
using System;

namespace MatchArena.Exceptions
{
    public class PlayerNotFoundException : Exception
    {
        public PlayerNotFoundException(string message)
            : base(message) { }
    }

    public class PlayerAlreadyQueuedException : Exception
    {
        public PlayerAlreadyQueuedException(string message)
            : base(message) { }
    }

    public class PlayerBannedException : Exception
    {
        public PlayerBannedException(string message)
            : base(message) { }
    }

    public class InvalidMatchStateException : Exception
    {
        public InvalidMatchStateException(string message)
            : base(message) { }
    }

    public class MatchResultAlreadySubmittedException : Exception
    {
        public MatchResultAlreadySubmittedException(string message)
            : base(message) { }
    }

    public class InvalidMatchResultException : Exception
    {
        public InvalidMatchResultException(string message)
            : base(message) { }
    }
}
