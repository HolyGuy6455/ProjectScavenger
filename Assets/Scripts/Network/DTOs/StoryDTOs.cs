using System;
using System.Collections.Generic;

namespace Scavenger.Network.DTOs
{
    [Serializable]
    public class UserStoryDto
    {
        public int storyId;
        public bool isUnlocked;
        public bool isRead;
        public bool isRewarded;
    }

    [Serializable]
    public class StoryListResponse
    {
        public List<UserStoryDto> stories;
    }

    [Serializable]
    public class StoryIdRequest
    {
        public int storyId;
    }

    [Serializable]
    public class StoryUnlockResponse
    {
        public string message;
        public UserStoryDto story;
        public List<UserCurrencyDto> updatedCurrencies;
        public List<UserCurrencyDto> updatedGameItems;
    }

    [Serializable]
    public class StoryCompleteResponse
    {
        public string message;
        public UserStoryDto story;
        public bool hasPendingRewards;
    }
}
