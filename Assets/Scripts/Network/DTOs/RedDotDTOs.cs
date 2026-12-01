using System;
using System.Collections.Generic;

namespace Scavenger.Network.DTOs
{
    [Serializable]
    public class RedDotSeenStateDto
    {
        public string category;
        public int targetId;
        public string lastSeenAtUtc;
    }

    [Serializable]
    public class RedDotStateListResponse
    {
        public string serverUtcNow;
        public string dailyResetUtc;
        public string weeklyResetUtc;
        public List<RedDotSeenStateDto> states;
    }

    [Serializable]
    public class RedDotSeenItemRequest
    {
        public string category;
        public int targetId;
    }

    [Serializable]
    public class MarkRedDotSeenRequest
    {
        public List<RedDotSeenItemRequest> items;
    }

    [Serializable]
    public class MarkRedDotSeenResponse
    {
        public string serverUtcNow;
        public List<RedDotSeenStateDto> updatedStates;
    }
}
