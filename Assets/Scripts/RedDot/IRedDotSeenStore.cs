using System;

namespace Scavenger.RedDot
{
    public interface IRedDotSeenStore
    {
        bool HasLoaded { get; }
        DateTime ServerUtcNow { get; }
        DateTime DailyResetUtc { get; }
        DateTime WeeklyResetUtc { get; }

        event Action OnSeenStatesUpdated;

        bool TryGetLastSeenUtc(RedDotCategory category, int targetId, out DateTime lastSeenUtc);
        bool HasSeenSince(RedDotCategory category, int targetId, DateTime boundaryUtc);
        void FetchSeenStates(Action<bool> onComplete = null, bool showLoading = false, bool showErrorToast = false);
        void MarkSeen(RedDotCategory category, int targetId = 0);
        void ClearCache();
    }
}
