using System;
using System.Collections.Generic;

namespace Scavenger.RedDot
{
    /// <summary>
    /// Lights up the Shop red dot once per daily reset (05:00 KST) until the player opens the shop.
    /// </summary>
    public sealed class ShopRedDotEvaluator : IRedDotEvaluator
    {
        public RedDotCategory Category => RedDotCategory.Shop;

        public void Evaluate(IDictionary<RedDotNodeKey, int> leafCounts)
        {
            if (!RedDotManager.HasInstance) return;

            IRedDotSeenStore seenStore = RedDotManager.Instance.SeenStore;
            if (seenStore == null || !seenStore.HasLoaded || seenStore.DailyResetUtc == default)
                return;

            DateTime effectiveDailyResetUtc = seenStore.DailyResetUtc;
            DateTime serverNowUtc = seenStore.ServerUtcNow;
            while (serverNowUtc >= effectiveDailyResetUtc.AddDays(1))
            {
                effectiveDailyResetUtc = effectiveDailyResetUtc.AddDays(1);
            }

            if (!seenStore.HasSeenSince(RedDotCategory.Shop, 0, effectiveDailyResetUtc))
            {
                leafCounts[RedDotNodeKey.ForCategory(RedDotCategory.Shop)] = 1;
            }
        }
    }
}
