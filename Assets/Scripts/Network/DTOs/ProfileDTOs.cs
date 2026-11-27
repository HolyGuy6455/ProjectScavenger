using System;

namespace Scavenger.Network.DTOs
{
    [Serializable]
    public class ProfileResponse
    {
        public int userId;
        public string username;
        public int level;
        public int exp;
        public int nextLevelExp;
        public int profileIconId;
        public int[] showcaseCharIds;
        public string createdAtUtc;
        public int ownedCharCount;
        public int totalCharCount;
        public long stageClearCount;
        public long killMonsterCount;
        public int readStoryCount;
        public int totalStoryCount;
    }

    // 서버 NicknameErrorCode와 숫자를 맞춰 유지합니다.
    public enum NicknameErrorCode
    {
        None = 0,
        InvalidToken = 1,
        InvalidLength = 2,
        InvalidCharacters = 3,
        ContainsProfanity = 4,
        UserNotFound = 5
    }

    [Serializable]
    public class UpdateNicknameRequest
    {
        public string username;
    }

    [Serializable]
    public class UpdateShowcaseRequest
    {
        public int[] showcaseCharIds;
    }

    [Serializable]
    public class UpdateProfileIconRequest
    {
        public int profileIconId;
    }
}
