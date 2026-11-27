using System;
using System.Collections.Generic;

namespace Scavenger.Network.DTOs
{
    [Serializable]
    public class ClaimedPendingRewardGroupDto
    {
        public string sourceType;
        public int sourceId;
        public string messageKey;
        public List<QuestRewardDto> rewards;
    }

    [Serializable]
    public class ClaimPendingRewardsResponse
    {
        public string message;
        public bool hasClaimed;
        public List<ClaimedPendingRewardGroupDto> claimedGroups;
        public List<QuestRewardDto> grantedRewards;
        public List<UserCurrencyDto> addedItems;
        public List<UserCurrencyDto> addedGameItems;
    }
}
