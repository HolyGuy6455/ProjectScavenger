using System;
using System.Collections.Generic;

namespace Scavenger.Network.DTOs
{
    // 서버 ScavengerServer.DTOs.FriendErrorCode와 숫자를 맞춰 유지합니다.
    public enum FriendErrorCode
    {
        None = 0,
        InvalidToken = 1,
        InvalidUserId = 2,
        UserNotFound = 3,
        CannotTargetSelf = 4,
        AlreadyFriends = 5,
        RequestAlreadySent = 6,
        RequestNotFound = 7,
        FriendshipNotFound = 8,
        FriendLimitReached = 9,
        TargetFriendLimitReached = 10,
        PendingRequestLimitReached = 11,
        TargetPendingRequestLimitReached = 12
    }

    // 서버 ScavengerServer.DTOs.FriendRelationStatus와 숫자를 맞춰 유지합니다.
    public enum FriendRelationStatus
    {
        None = 0,
        Friend = 1,
        OutgoingRequest = 2,
        IncomingRequest = 3,
        Self = 4
    }

    // 서버 ScavengerServer.DTOs.PartyInviteErrorCode와 숫자를 맞춰 유지합니다.
    public enum PartyInviteErrorCode
    {
        None = 0,
        NotConnected = 1,
        InvalidTarget = 2,
        NotFriends = 3,
        TargetOffline = 4,
        TargetAlreadyInParty = 5,
        PartyFull = 6,
        AlreadyInvited = 7,
        InviteNotFound = 8,
        InviteExpired = 9,
        InviterUnavailable = 10,
        AlreadyInParty = 11,
        TargetInMatch = 12,
        CallerInMatch = 13
    }

    [Serializable]
    public class FriendEntryDto
    {
        public int userId;
        public string username;
        public int level = 1;
        public int profileIconId = 10001;
        public bool isOnline;
        public bool inParty;
        public string timestampUtc;
    }

    [Serializable]
    public class FriendOverviewResponse
    {
        public int maxFriends;
        public int maxPendingRequests;
        public List<FriendEntryDto> friends = new List<FriendEntryDto>();
        public List<FriendEntryDto> incomingRequests = new List<FriendEntryDto>();
        public List<FriendEntryDto> outgoingRequests = new List<FriendEntryDto>();
    }

    [Serializable]
    public class FriendSearchResponse
    {
        public bool found;
        public FriendRelationStatus relationStatus;
        public FriendEntryDto user;
    }

    [Serializable]
    public class FriendTargetRequest
    {
        public int targetUserId;
    }

    [Serializable]
    public class FriendActionResponse
    {
        public FriendRelationStatus relationStatus;
        public bool autoAccepted;
        public FriendEntryDto target;
    }

    [Serializable]
    public class FriendRecommendationsResponse
    {
        public List<FriendEntryDto> recommendations = new List<FriendEntryDto>();
    }

    [Serializable]
    public class PartyInviteDto
    {
        public string inviteId;
        public int inviterUserId;
        public string inviterUsername;
        public int inviterLevel = 1;
        public int inviterProfileIconId;
        public int stageId = 1;
        public int stageType;
        public int expiresInSeconds;
        public string expiresAtUtc;
    }

    [Serializable]
    public class PartyInviteResultDto
    {
        public bool success;
        public PartyInviteErrorCode errorCode;
        public string message;
        public string inviteId;
        public int targetUserId;
        public int expiresInSeconds;
        public string expiresAtUtc;
    }

    [Serializable]
    public class PartyInviteAcceptedDto
    {
        public string inviteId;
        public string partyId;
        public int stageId = 1;
        public int stageType;
    }

    [Serializable]
    public class PartyInviteDeclinedDto
    {
        public string inviteId;
        public int targetUserId;
        public string targetUsername;
        public string reason;
    }

    [Serializable]
    public class FriendStateChangedDto
    {
        public string eventType;
        public int actorUserId;
        public string actorUsername;
    }

    [Serializable]
    public class ActiveMatchAssignedDto
    {
        public string matchId;
        public string mode;
        public int stageId;
    }

    [Serializable]
    public class MatchStartRejectedDto
    {
        public string code;
        public string message;
        public bool canAbandonSingle;
        public string conflictMatchId;
    }
}
