using UnityEngine;

namespace Scavenger.UI
{
    public enum FriendTabType
    {
        Friends = 0,
        Requests = 1,
        Add = 2
    }

    public enum FriendCardMode
    {
        Friend = 0,
        IncomingRequest = 1,
        OutgoingRequest = 2,
        Addable = 3,
        RequestSent = 4,
        AlreadyFriend = 5,
        Self = 6
    }

    public sealed class FriendCardViewModel
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public int Level { get; set; } = 1;
        public int ProfileIconId { get; set; } = ProfileIconHelper.DefaultProfileIconId;
        public bool IsOnline { get; set; }
        public bool InParty { get; set; }
        public FriendCardMode Mode { get; set; } = FriendCardMode.Friend;
        public Sprite AvatarSpriteOverride { get; set; }
    }

    public sealed class PartyInviteViewModel
    {
        public string InviteId { get; set; } = string.Empty;
        public int InviterUserId { get; set; }
        public string InviterUsername { get; set; } = string.Empty;
        public int InviterLevel { get; set; } = 1;
        public int InviterProfileIconId { get; set; } = ProfileIconHelper.DefaultProfileIconId;
        public string StageDisplayName { get; set; } = string.Empty;
        public string StageTypeLabel { get; set; } = string.Empty;
        public int ExpiresInSeconds { get; set; } = 30;
        public int QueueIndex { get; set; } = 1;
        public int QueueTotal { get; set; } = 1;
        public Sprite AvatarSpriteOverride { get; set; }
    }
}
