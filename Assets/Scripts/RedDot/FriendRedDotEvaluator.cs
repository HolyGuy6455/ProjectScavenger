using System.Collections.Generic;

namespace Scavenger.RedDot
{
    public sealed class FriendRedDotEvaluator : IRedDotEvaluator
    {
        public RedDotCategory Category => RedDotCategory.Friend;

        public void Evaluate(IDictionary<RedDotNodeKey, int> leafCounts)
        {
            if (!FriendManager.HasInstance || !FriendManager.Instance.HasLoadedOverview)
                return;

            var incoming = FriendManager.Instance.IncomingRequests;
            for (int i = 0; i < incoming.Count; i++)
            {
                var entry = incoming[i];
                if (entry == null || entry.userId <= 0) continue;

                leafCounts[RedDotNodeKey.ForTarget(RedDotCategory.Friend, 0, entry.userId)] = 1;
            }
        }
    }
}
