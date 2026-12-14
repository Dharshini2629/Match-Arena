
using System;
using MatchArena.Entities;

namespace MatchArena.Strategies
{
    public class RankedStrategy : MatchmakingStrategy
    {
        public override string StrategyName
        {
            get { return "Ranked Strategy"; }
        }

        public override int SkillBandLimit
        {
            get { return 100; }
        }

        public override int InitialSkillDifferenceLimit
        {
            get { return 50; }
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
