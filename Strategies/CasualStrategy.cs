
using System;
using MatchArena.Entities;

namespace MatchArena.Strategies
{
    public class CasualStrategy : MatchmakingStrategy
    {
        public override string StrategyName
        {
            get { return "Casual Strategy"; }
        }

        public override int SkillBandLimit
        {
            get { return 500; }
        }

        public override bool CanMatch(Player player1, Player player2)
        {
            if (player1 == null || player2 == null)
                return false;

            return Math.Abs(player1.SkillRating - player2.SkillRating)
                   <= SkillBandLimit;
        }
    }
}
