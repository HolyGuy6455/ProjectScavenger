using System.Collections.Generic;
using Scavenger.Story;

namespace Scavenger.RedDot
{
    public sealed class StoryRedDotEvaluator : IRedDotEvaluator
    {
        public RedDotCategory Category => RedDotCategory.Story;

        public void Evaluate(IDictionary<RedDotNodeKey, int> leafCounts)
        {
            if (!StoryProgressManager.HasInstance) return;
            StoryProgressManager progress = StoryProgressManager.Instance;
            if (progress == null || !progress.HasLoaded) return;

            var dataMgr = DataManager.Instance;
            if (dataMgr == null) return;

            List<StoryData> allStories = dataMgr.GetAllData<StoryData>("Story");
            if (allStories == null) return;

            for (int i = 0; i < allStories.Count; i++)
            {
                StoryData story = allStories[i];
                if (story == null || story.id <= 0) continue;

                bool canUnlock = progress.CanUnlock(story);
                bool canReadForReward = progress.IsUnlocked(story) && !progress.IsRead(story.id);
                if (!canUnlock && !canReadForReward) continue;

                int groupId = story.chapterId > 0 ? story.chapterId : 0;
                leafCounts[RedDotNodeKey.ForTarget(RedDotCategory.Story, groupId, story.id)] = 1;
            }
        }
    }
}
