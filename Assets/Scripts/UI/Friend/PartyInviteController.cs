using System;
using System.Collections.Generic;
using UnityEngine;
using Scavenger.Network;
using Scavenger.Network.DTOs;

namespace Scavenger.UI
{
    public class PartyInviteController : MonoBehaviour
    {
        private sealed class PendingInviteEntry
        {
            public PartyInviteDto Invite;
            public float ExpiresAtUnscaled;
        }

        private readonly List<PendingInviteEntry> _queue = new List<PendingInviteEntry>();
        private NetworkPartyManager _boundPartyManager;
        private PartyInvitePopupView _activePopupView;
        private string _displayedInviteId;
        private bool _isResponding;

        private void Start()
        {
            EnsureBound();
        }

        private void Update()
        {
            if (_boundPartyManager == null && NetworkPartyManager.HasInstance)
            {
                EnsureBound();
            }

            PruneExpiredBackgroundInvites();
        }

        private void OnDestroy()
        {
            UnbindPartyManager();
            UnbindPopupView();
        }

        public void EnsureBound()
        {
            var partyManager = NetworkPartyManager.Instance;
            if (partyManager == null) return;
            if (_boundPartyManager == partyManager) return;

            UnbindPartyManager();
            _boundPartyManager = partyManager;
            _boundPartyManager.OnPartyInviteReceived += HandlePartyInviteReceived;
            _boundPartyManager.OnPartyInviteAccepted += HandlePartyInviteAccepted;
            _boundPartyManager.OnPartyInviteDeclined += HandlePartyInviteDeclined;
            _boundPartyManager.OnFriendStateChanged += HandleFriendStateChanged;
        }

        private void UnbindPartyManager()
        {
            if (_boundPartyManager == null) return;
            _boundPartyManager.OnPartyInviteReceived -= HandlePartyInviteReceived;
            _boundPartyManager.OnPartyInviteAccepted -= HandlePartyInviteAccepted;
            _boundPartyManager.OnPartyInviteDeclined -= HandlePartyInviteDeclined;
            _boundPartyManager.OnFriendStateChanged -= HandleFriendStateChanged;
            _boundPartyManager = null;
        }

        private void HandlePartyInviteReceived(PartyInviteDto invite)
        {
            if (invite == null || string.IsNullOrEmpty(invite.inviteId)) return;

            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Invite.inviteId == invite.inviteId) return;
            }

            float ttl = invite.expiresInSeconds > 0 ? invite.expiresInSeconds : 30f;
            _queue.Add(new PendingInviteEntry
            {
                Invite = invite,
                ExpiresAtUnscaled = Time.unscaledTime + ttl
            });

            if (string.IsNullOrEmpty(_displayedInviteId))
            {
                ShowFrontInvite();
            }
            else
            {
                RefreshCurrentPopupQueueBadge();
            }
        }

        private void HandlePartyInviteAccepted(PartyInviteAcceptedDto accepted)
        {
            _isResponding = false;
            ClearQueueAndClosePopup();

            if (OutGameUIManager.Instance != null && accepted != null)
            {
                int stageId = accepted.stageId > 0 ? accepted.stageId : 1;
                StageType stageType = accepted.stageType > 0 ? (StageType)accepted.stageType : StageType.Normal;
                OutGameUIManager.Instance.OpenStageInfo(stageId, stageType);
            }
        }

        private void HandlePartyInviteDeclined(PartyInviteDeclinedDto declined)
        {
            if (declined == null) return;

            int myUserId = NetworkAuthManager.Instance != null ? NetworkAuthManager.Instance.UserId : 0;
            bool removedFromQueue = RemoveInviteFromQueue(declined.inviteId);

            if (removedFromQueue)
            {
                if (_displayedInviteId == declined.inviteId)
                {
                    _displayedInviteId = null;
                    _isResponding = false;
                    ShowToast(declined.reason == "expired"
                        ? LocalizationManager.Get("UI_PARTY_INVITE_TOAST_EXPIRED")
                        : LocalizationManager.Get("UI_PARTY_INVITE_TOAST_CANCELED"));
                    ShowFrontInvite();
                }
                else
                {
                    RefreshCurrentPopupQueueBadge();
                }
                return;
            }

            if (declined.targetUserId != myUserId && !string.IsNullOrEmpty(declined.targetUsername))
            {
                string message = declined.reason == "expired"
                    ? LocalizationManager.Get("UI_PARTY_INVITE_TOAST_TARGET_EXPIRED", declined.targetUsername)
                    : LocalizationManager.Get("UI_PARTY_INVITE_TOAST_TARGET_DECLINED", declined.targetUsername);
                ShowToast(message);
            }
        }

        private void HandleFriendStateChanged(FriendStateChangedDto changed)
        {
            if (changed == null) return;

            if (changed.eventType == "request_received" && !string.IsNullOrEmpty(changed.actorUsername))
            {
                ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_INCOMING_REQUEST", changed.actorUsername));
            }
            else if (changed.eventType == "request_accepted" && !string.IsNullOrEmpty(changed.actorUsername))
            {
                ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_BECAME_FRIEND", changed.actorUsername));
            }
        }

        private void PruneExpiredBackgroundInvites()
        {
            if (_queue.Count <= 1) return;

            float now = Time.unscaledTime;
            bool removedAny = false;
            for (int i = _queue.Count - 1; i >= 1; i--)
            {
                if (_queue[i].ExpiresAtUnscaled <= now)
                {
                    _queue.RemoveAt(i);
                    removedAny = true;
                }
            }

            if (removedAny)
            {
                RefreshCurrentPopupQueueBadge();
            }
        }

        private void ShowFrontInvite()
        {
            PruneAllExpired();

            if (_queue.Count == 0 || OutGameUIManager.Instance == null)
            {
                ClosePopup();
                return;
            }

            PendingInviteEntry entry = _queue[0];
            _displayedInviteId = entry.Invite.inviteId;
            _isResponding = false;

            float remaining = Mathf.Max(0.5f, entry.ExpiresAtUnscaled - Time.unscaledTime);
            PartyInviteViewModel vm = BuildViewModel(entry.Invite, 1, _queue.Count);

            if (_activePopupView != null && _activePopupView.gameObject.activeInHierarchy)
            {
                _activePopupView.ConfigureRuntime(vm, remaining);
                return;
            }

            _activePopupView = OutGameUIManager.Instance.ShowPopup<PartyInvitePopupView>(
                OutGamePopupType.PartyInvite,
                popupView =>
                {
                    BindPopupView(popupView);
                    popupView.ConfigureRuntime(vm, remaining);
                });
        }

        private void RefreshCurrentPopupQueueBadge()
        {
            if (_activePopupView == null || !_activePopupView.gameObject.activeInHierarchy || _queue.Count == 0)
            {
                return;
            }

            PendingInviteEntry front = _queue[0];
            if (front.Invite.inviteId != _displayedInviteId) return;

            float remaining = Mathf.Max(0.5f, front.ExpiresAtUnscaled - Time.unscaledTime);
            PartyInviteViewModel vm = BuildViewModel(front.Invite, 1, _queue.Count);
            _activePopupView.ConfigureRuntime(vm, remaining);
        }

        private void BindPopupView(PartyInvitePopupView popupView)
        {
            if (_activePopupView == popupView) return;
            UnbindPopupView();

            _activePopupView = popupView;
            if (_activePopupView != null)
            {
                _activePopupView.OnAcceptClicked += HandlePopupAcceptClicked;
                _activePopupView.OnDeclineClicked += HandlePopupDeclineClicked;
                _activePopupView.OnExpired += HandlePopupExpired;
            }
        }

        private void UnbindPopupView()
        {
            if (_activePopupView == null) return;
            _activePopupView.OnAcceptClicked -= HandlePopupAcceptClicked;
            _activePopupView.OnDeclineClicked -= HandlePopupDeclineClicked;
            _activePopupView.OnExpired -= HandlePopupExpired;
            _activePopupView = null;
        }

        private void HandlePopupAcceptClicked(string inviteId)
        {
            if (_isResponding || string.IsNullOrEmpty(inviteId) || NetworkPartyManager.Instance == null) return;

            _isResponding = true;
            NetworkPartyManager.Instance.RespondPartyInvite(inviteId, true, result =>
            {
                if (this == null) return;
                _isResponding = false;

                if (result != null && result.success)
                {
                    ClearQueueAndClosePopup();
                }
                else
                {
                    RemoveInviteFromQueue(inviteId);
                    _displayedInviteId = null;
                    ShowToast(NetworkPartyManager.GetInviteErrorMessage(result));
                    ShowFrontInvite();
                }
            });
        }

        private void HandlePopupDeclineClicked(string inviteId)
        {
            if (_isResponding || string.IsNullOrEmpty(inviteId) || NetworkPartyManager.Instance == null) return;

            _isResponding = true;
            NetworkPartyManager.Instance.RespondPartyInvite(inviteId, false, result =>
            {
                if (this == null) return;
                _isResponding = false;
                RemoveInviteFromQueue(inviteId);
                _displayedInviteId = null;
                ShowFrontInvite();
            });
        }

        private void HandlePopupExpired(string inviteId)
        {
            RemoveInviteFromQueue(inviteId);
            if (_displayedInviteId == inviteId)
            {
                _displayedInviteId = null;
                _isResponding = false;
                ShowToast(LocalizationManager.Get("UI_PARTY_INVITE_TOAST_EXPIRED"));
                ShowFrontInvite();
            }
        }

        private void ClearQueueAndClosePopup()
        {
            _queue.Clear();
            _displayedInviteId = null;
            _isResponding = false;
            ClosePopup();
        }

        private void ClosePopup()
        {
            _displayedInviteId = null;
            if (_activePopupView == null) return;

            _activePopupView.Hide();
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ClosePopup(_activePopupView.gameObject);
            }
        }

        private bool RemoveInviteFromQueue(string inviteId)
        {
            if (string.IsNullOrEmpty(inviteId)) return false;

            bool removed = false;
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (_queue[i].Invite.inviteId == inviteId)
                {
                    _queue.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        private void PruneAllExpired()
        {
            float now = Time.unscaledTime;
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (_queue[i].ExpiresAtUnscaled <= now)
                {
                    _queue.RemoveAt(i);
                }
            }
        }

        private static PartyInviteViewModel BuildViewModel(PartyInviteDto invite, int queueIndex, int queueTotal)
        {
            int stageId = invite.stageId > 0 ? invite.stageId : 1;
            StageData stageData = DataManager.Instance != null
                ? DataManager.Instance.GetData<StageData>("Stage", stageId)
                : null;

            string stageName = stageData != null
                ? stageData.GetLocalizedName()
                : LocalizationManager.Get("UI_PARTY_INVITE_STAGE_FORMAT", stageId);

            if (string.IsNullOrEmpty(stageName))
            {
                stageName = LocalizationManager.Get("UI_PARTY_INVITE_STAGE_FORMAT", stageId);
            }

            return new PartyInviteViewModel
            {
                InviteId = invite.inviteId ?? string.Empty,
                InviterUserId = invite.inviterUserId,
                InviterUsername = string.IsNullOrEmpty(invite.inviterUsername)
                    ? LocalizationManager.Get("UI_PARTY_INVITE_LEADER_FALLBACK")
                    : invite.inviterUsername,
                InviterLevel = invite.inviterLevel > 0 ? invite.inviterLevel : 1,
                InviterProfileIconId = invite.inviterProfileIconId > 0
                    ? invite.inviterProfileIconId
                    : ProfileIconHelper.DefaultProfileIconId,
                StageDisplayName = stageName,
                StageTypeLabel = GetStageTypeLabel((StageType)invite.stageType),
                ExpiresInSeconds = invite.expiresInSeconds > 0 ? invite.expiresInSeconds : 30,
                QueueIndex = queueIndex,
                QueueTotal = queueTotal
            };
        }

        private static string GetStageTypeLabel(StageType stageType)
        {
            switch (stageType)
            {
                case StageType.Currency:
                    return LocalizationManager.Get("UI_PARTY_INVITE_STAGE_TYPE_CURRENCY");
                case StageType.Event:
                    return LocalizationManager.Get("UI_PARTY_INVITE_STAGE_TYPE_EVENT");
                case StageType.Normal:
                default:
                    return LocalizationManager.Get("UI_PARTY_INVITE_STAGE_TYPE_FREE");
            }
        }

        private static void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            OutGameUIManager.Instance?.ShowToast(message);
        }
    }
}
