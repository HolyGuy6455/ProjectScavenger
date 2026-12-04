using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Preview-only driver for FriendPreview.unity so FriendPanelView and PartyInvitePopupView
    /// can be inspected and interacted with locally without server APIs.
    /// </summary>
    public class FriendPanelPreviewDriver : MonoBehaviour
    {
        [SerializeField] private FriendPanelView panelView;
        [SerializeField] private PartyInvitePopupView invitePopupView;
        [SerializeField] private Sprite[] sampleAvatars;

        private readonly List<FriendCardViewModel> _friends = new List<FriendCardViewModel>();
        private readonly List<FriendCardViewModel> _incoming = new List<FriendCardViewModel>();
        private readonly List<FriendCardViewModel> _outgoing = new List<FriendCardViewModel>();
        private readonly List<FriendCardViewModel> _recommendations = new List<FriendCardViewModel>();
        private bool _eventsBound;

        public void BindViews(FriendPanelView panel, PartyInvitePopupView invitePopup, Sprite[] avatars = null)
        {
            panelView = panel;
            invitePopupView = invitePopup;
            if (avatars != null) sampleAvatars = avatars;
        }

        private void Awake()
        {
            if (Application.isPlaying)
            {
                PopulatePreview();
            }
        }

        public void PopulatePreview(FriendTabType initialTab = FriendTabType.Friends, bool showSampleSearch = false, bool showInvitePopup = false)
        {
            if (panelView == null) return;

            BindEventsOnce();
            SeedMockData();

            panelView.SetMyUid(10042);
            panelView.RenderFriends(_friends, 50);
            panelView.RenderRequests(_incoming, _outgoing, 30);
            panelView.RenderRecommendations(_recommendations);

            if (showSampleSearch)
            {
                panelView.SetSearchInputText("20481");
                panelView.SetSearchResult(new FriendCardViewModel
                {
                    UserId = 20481,
                    Username = "재수학원총무",
                    Level = 19,
                    IsOnline = true,
                    Mode = FriendCardMode.Addable,
                    AvatarSpriteOverride = PickAvatar(3)
                });
            }
            else
            {
                panelView.ClearSearchResult();
            }

            panelView.SetActiveTab(initialTab);
            ShowPreviewInvitePopup(showInvitePopup);
        }

        public void ShowPreviewInvitePopup(bool show)
        {
            if (invitePopupView == null) return;

            if (!show)
            {
                invitePopupView.Hide();
                return;
            }

            invitePopupView.Show(new PartyInviteViewModel
            {
                InviteId = "preview-invite-1",
                InviterUserId = 10018,
                InviterUsername = "소나",
                InviterLevel = 24,
                StageDisplayName = "제3구역 폐교 운동장",
                StageTypeLabel = "일반 작전",
                ExpiresInSeconds = 30,
                QueueIndex = 1,
                QueueTotal = 2,
                AvatarSpriteOverride = PickAvatar(0)
            }, Application.isPlaying ? (float?)null : 22f);
        }

        private void SeedMockData()
        {
            _friends.Clear();
            _incoming.Clear();
            _outgoing.Clear();
            _recommendations.Clear();

            _friends.Add(new FriendCardViewModel { UserId = 10018, Username = "소나", Level = 24, IsOnline = true, InParty = false, Mode = FriendCardMode.Friend, AvatarSpriteOverride = PickAvatar(0) });
            _friends.Add(new FriendCardViewModel { UserId = 10025, Username = "입시반장", Level = 21, IsOnline = true, InParty = true, Mode = FriendCardMode.Friend, AvatarSpriteOverride = PickAvatar(1) });
            _friends.Add(new FriendCardViewModel { UserId = 10031, Username = "오답노트", Level = 18, IsOnline = true, InParty = false, Mode = FriendCardMode.Friend, AvatarSpriteOverride = PickAvatar(2) });
            _friends.Add(new FriendCardViewModel { UserId = 10009, Username = "도서관지박령", Level = 27, IsOnline = false, InParty = false, Mode = FriendCardMode.Friend, AvatarSpriteOverride = PickAvatar(3) });
            _friends.Add(new FriendCardViewModel { UserId = 10054, Username = "모의고사9등급", Level = 14, IsOnline = false, InParty = false, Mode = FriendCardMode.Friend, AvatarSpriteOverride = PickAvatar(4) });
            _friends.Add(new FriendCardViewModel { UserId = 10063, Username = "매점단골", Level = 11, IsOnline = false, InParty = false, Mode = FriendCardMode.Friend, AvatarSpriteOverride = PickAvatar(5) });

            _incoming.Add(new FriendCardViewModel { UserId = 10102, Username = "토익만점지망생", Level = 16, Mode = FriendCardMode.IncomingRequest, AvatarSpriteOverride = PickAvatar(2) });
            _incoming.Add(new FriendCardViewModel { UserId = 10119, Username = "도로주행합격자", Level = 12, Mode = FriendCardMode.IncomingRequest, AvatarSpriteOverride = PickAvatar(4) });

            _outgoing.Add(new FriendCardViewModel { UserId = 10205, Username = "자습실야간경비", Level = 20, Mode = FriendCardMode.OutgoingRequest, AvatarSpriteOverride = PickAvatar(1) });
            _outgoing.Add(new FriendCardViewModel { UserId = 10218, Username = "기출문제수집가", Level = 15, Mode = FriendCardMode.OutgoingRequest, AvatarSpriteOverride = PickAvatar(5) });

            _recommendations.Add(new FriendCardViewModel { UserId = 10301, Username = "우유감별사", Level = 17, IsOnline = true, Mode = FriendCardMode.Addable, AvatarSpriteOverride = PickAvatar(0) });
            _recommendations.Add(new FriendCardViewModel { UserId = 10304, Username = "줄자측정기사", Level = 13, IsOnline = false, Mode = FriendCardMode.Addable, AvatarSpriteOverride = PickAvatar(1) });
            _recommendations.Add(new FriendCardViewModel { UserId = 10309, Username = "멧돼지사냥꾼", Level = 22, IsOnline = true, Mode = FriendCardMode.Addable, AvatarSpriteOverride = PickAvatar(2) });
            _recommendations.Add(new FriendCardViewModel { UserId = 10315, Username = "오렌지주스100", Level = 19, IsOnline = false, Mode = FriendCardMode.Addable, AvatarSpriteOverride = PickAvatar(3) });
            _recommendations.Add(new FriendCardViewModel { UserId = 10322, Username = "칠판지우개털이", Level = 9, IsOnline = false, Mode = FriendCardMode.Addable, AvatarSpriteOverride = PickAvatar(4) });
            _recommendations.Add(new FriendCardViewModel { UserId = 10330, Username = "분실물보관함", Level = 14, IsOnline = true, Mode = FriendCardMode.Addable, AvatarSpriteOverride = PickAvatar(5) });
        }

        private void BindEventsOnce()
        {
            if (_eventsBound || panelView == null) return;
            _eventsBound = true;

            panelView.OnAcceptRequestClicked += uid =>
            {
                int idx = _incoming.FindIndex(x => x.UserId == uid);
                if (idx < 0) return;
                var item = _incoming[idx];
                _incoming.RemoveAt(idx);
                item.Mode = FriendCardMode.Friend;
                _friends.Insert(0, item);
                panelView.RenderFriends(_friends, 50);
                panelView.RenderRequests(_incoming, _outgoing, 30);
            };

            panelView.OnRejectRequestClicked += uid =>
            {
                _incoming.RemoveAll(x => x.UserId == uid);
                panelView.RenderRequests(_incoming, _outgoing, 30);
            };

            panelView.OnCancelRequestClicked += uid =>
            {
                _outgoing.RemoveAll(x => x.UserId == uid);
                panelView.RenderRequests(_incoming, _outgoing, 30);
            };

            panelView.OnRemoveFriendClicked += uid =>
            {
                _friends.RemoveAll(x => x.UserId == uid);
                panelView.RenderFriends(_friends, 50);
            };

            panelView.OnSendRequestClicked += uid =>
            {
                int idx = _recommendations.FindIndex(x => x.UserId == uid);
                if (idx >= 0)
                {
                    _recommendations[idx].Mode = FriendCardMode.RequestSent;
                    _outgoing.Insert(0, new FriendCardViewModel
                    {
                        UserId = _recommendations[idx].UserId,
                        Username = _recommendations[idx].Username,
                        Level = _recommendations[idx].Level,
                        ProfileIconId = _recommendations[idx].ProfileIconId,
                        Mode = FriendCardMode.OutgoingRequest,
                        AvatarSpriteOverride = _recommendations[idx].AvatarSpriteOverride
                    });
                    panelView.RenderRecommendations(_recommendations);
                    panelView.RenderRequests(_incoming, _outgoing, 30);
                }
            };

            panelView.OnSearchUidSubmitted += raw =>
            {
                if (!int.TryParse(raw?.Trim(), out int uid) || uid <= 0)
                {
                    panelView.SetSearchNotFound("올바른 숫자 UID를 입력해 주세요.");
                    return;
                }

                if (uid == 10042)
                {
                    panelView.SetSearchResult(new FriendCardViewModel
                    {
                        UserId = 10042,
                        Username = "나 (단원)",
                        Level = 25,
                        Mode = FriendCardMode.Self,
                        AvatarSpriteOverride = PickAvatar(0)
                    });
                    return;
                }

                panelView.SetSearchResult(new FriendCardViewModel
                {
                    UserId = uid,
                    Username = $"탐사대원_{uid}",
                    Level = (uid % 25) + 1,
                    Mode = FriendCardMode.Addable,
                    AvatarSpriteOverride = PickAvatar(uid)
                });
            };

            if (invitePopupView != null)
            {
                invitePopupView.OnAcceptClicked += _ => invitePopupView.Hide();
                invitePopupView.OnDeclineClicked += _ => invitePopupView.Hide();
                invitePopupView.OnExpired += _ => invitePopupView.Hide();
            }
        }

        private Sprite PickAvatar(int index)
        {
            if (sampleAvatars == null || sampleAvatars.Length == 0) return null;
            int safe = Mathf.Abs(index) % sampleAvatars.Length;
            return sampleAvatars[safe];
        }
    }
}
