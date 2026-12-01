using System.Collections.Generic;
using Scavenger.Network.DTOs;

namespace Scavenger.RedDot
{
    public sealed class QuestRedDotEvaluator : IRedDotEvaluator
    {
        public RedDotCategory Category => RedDotCategory.Quest;

        public void Evaluate(IDictionary<RedDotNodeKey, int> leafCounts)
        {
            var userData = UserDataManager.Instance;
            if (userData == null || !userData.HasLoadedQuestData || userData.CachedQuests == null)
                return;

            var dataMgr = DataManager.Instance;
            if (dataMgr == null) return;

            var quests = userData.CachedQuests;
            for (int i = 0; i < quests.Count; i++)
            {
                UserQuestDto quest = quests[i];
                if (quest == null || !quest.isCompleted || quest.isRewarded) continue;

                QuestData master = dataMgr.GetData<QuestData>("Quest", quest.questId);
                if (master == null) continue;

                int groupId = QuestRedDotGroup.FromCycleType(master.CycleType);
                leafCounts[RedDotNodeKey.ForTarget(RedDotCategory.Quest, groupId, quest.questId)] = 1;
            }
        }
    }
}
