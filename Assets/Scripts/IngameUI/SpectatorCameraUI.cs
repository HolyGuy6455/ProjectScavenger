using System;
using System.Collections.Generic;
using Scavenger.Manager;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 로컬 플레이어가 완전히 전멸했을 때 생존 파티원을 관전하도록 카메라, 미니맵, 하단 관전 바 UI를 제어한다.
    /// </summary>
    public class SpectatorCameraUI : MonoBehaviour
    {
        private static readonly Color NormalHpColor = new Color(0.133f, 0.773f, 0.369f, 1f);
        private static readonly Color WarningHpColor = new Color(0.961f, 0.620f, 0.043f, 1f);
        private static readonly Color CriticalHpColor = new Color(0.937f, 0.267f, 0.267f, 1f);

        [Header("Spectator Bar References")]
        [SerializeField] private GameObject spectatorBarRoot;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text playerNameText;
        [SerializeField] private Image hpFillImage;
        [SerializeField] private TMP_Text hpValueText;
        [SerializeField] private Button prevButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private KeyPromptBadge prevKeyBadge;
        [SerializeField] private KeyPromptBadge nextKeyBadge;

        [Header("HUD & Tracking References")]
        [SerializeField] private GameObject[] hudObjectsToHide;
        [SerializeField] private MinimapUI minimapUI;

        private readonly List<PlayerController> _candidates = new List<PlayerController>(4);
        private bool[] _savedHudActiveStates;
        private bool _isSpectating;
        private PlayerController _currentTarget;
        private Health _currentTargetHealth;
        private int _lastAliveCount = -1;
        private int _lastTotalCount = -1;
        private string _lastDisplayedName;
        private int _lastRoundedHp = -1;
        private int _lastRoundedMaxHp = -1;
        private bool _forceVisualRefresh;

        public bool IsSpectating => _isSpectating;
        public PlayerController CurrentTarget => _currentTarget;

        private void Awake()
        {
            if (prevButton != null)
            {
                prevButton.onClick.RemoveListener(HandlePrevClicked);
                prevButton.onClick.AddListener(HandlePrevClicked);
            }
            if (nextButton != null)
            {
                nextButton.onClick.RemoveListener(HandleNextClicked);
                nextButton.onClick.AddListener(HandleNextClicked);
            }
            if (spectatorBarRoot != null)
            {
                spectatorBarRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
            if (_isSpectating)
            {
                ExitSpectating(restoreHud: false, local: PlayerController.LocalInstance);
            }
        }

        private void OnDestroy()
        {
            if (prevButton != null) prevButton.onClick.RemoveListener(HandlePrevClicked);
            if (nextButton != null) nextButton.onClick.RemoveListener(HandleNextClicked);
        }

        private void Update()
        {
            bool gameOngoing = GameFlowManager.Instance == null
                || GameFlowManager.Instance.CurrentState == GameResultState.None;
            PlayerController local = PlayerController.LocalInstance;
            bool localEliminated = local != null && local.IsEliminated;

            CollectCandidates(local, out int aliveCount, out int totalCount);
            bool shouldSpectate = gameOngoing && localEliminated && _candidates.Count > 0;

            if (!shouldSpectate)
            {
                if (_isSpectating)
                {
                    ExitSpectating(restoreHud: gameOngoing, local: local);
                }
                return;
            }

            if (!_isSpectating)
            {
                EnterSpectating(_candidates[0], aliveCount, totalCount);
            }
            else if (_currentTarget == null || !_currentTarget.isActiveAndEnabled || _currentTarget.IsEliminated
                || !_candidates.Contains(_currentTarget))
            {
                BindTarget(_candidates[0]);
            }

            bool canCycle = _candidates.Count > 1;
            if (canCycle && (MenuToggleController.Instance == null || !MenuToggleController.Instance.IsMenuOpen))
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.aKey.wasPressedThisFrame) CycleTarget(-1);
                    else if (kb.dKey.wasPressedThisFrame) CycleTarget(1);
                }
            }

            UpdateCycleControls(canCycle);
            UpdateSpectatorVisuals(aliveCount, totalCount);
        }

        public void CycleTarget(int step)
        {
            if (!_isSpectating || _candidates.Count <= 1 || step == 0) return;

            int currentIndex = _candidates.IndexOf(_currentTarget);
            if (currentIndex < 0) currentIndex = 0;

            int nextIndex = (currentIndex + step) % _candidates.Count;
            if (nextIndex < 0) nextIndex += _candidates.Count;

            BindTarget(_candidates[nextIndex]);
            UpdateSpectatorVisuals(_lastAliveCount >= 0 ? _lastAliveCount : _candidates.Count,
                _lastTotalCount >= 0 ? _lastTotalCount : PlayerController.ActivePlayers.Count);
        }

        private void HandlePrevClicked() => CycleTarget(-1);
        private void HandleNextClicked() => CycleTarget(1);

        private void HandleLanguageChanged()
        {
            if (!_isSpectating) return;
            _forceVisualRefresh = true;
            UpdateSpectatorVisuals(_lastAliveCount >= 0 ? _lastAliveCount : _candidates.Count,
                _lastTotalCount >= 0 ? _lastTotalCount : PlayerController.ActivePlayers.Count);
        }

        private void CollectCandidates(PlayerController local, out int aliveCount, out int totalCount)
        {
            _candidates.Clear();
            aliveCount = 0;
            totalCount = 0;

            var players = PlayerController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerController player = players[i];
                if (player == null || !player.isActiveAndEnabled) continue;

                totalCount++;
                if (player.IsEliminated) continue;

                aliveCount++;
                if (!ReferenceEquals(player, local))
                {
                    _candidates.Add(player);
                }
            }

            if (_candidates.Count > 1)
            {
                _candidates.Sort(ComparePlayersByClientId);
            }
        }

        private static int ComparePlayersByClientId(PlayerController a, PlayerController b)
        {
            return a.OwnerClientId.CompareTo(b.OwnerClientId);
        }

        private void EnterSpectating(PlayerController initialTarget, int aliveCount, int totalCount)
        {
            _isSpectating = true;
            SnapshotAndHideHud();

            if (spectatorBarRoot != null)
            {
                spectatorBarRoot.SetActive(true);
            }

            _forceVisualRefresh = true;
            BindTarget(initialTarget);
            UpdateCycleControls(_candidates.Count > 1);
            UpdateSpectatorVisuals(aliveCount, totalCount);
        }

        private void ExitSpectating(bool restoreHud, PlayerController local = null)
        {
            _isSpectating = false;
            _currentTarget = null;
            _currentTargetHealth = null;
            _lastAliveCount = -1;
            _lastTotalCount = -1;
            _lastDisplayedName = null;
            _lastRoundedHp = -1;
            _lastRoundedMaxHp = -1;
            _forceVisualRefresh = false;

            if (spectatorBarRoot != null)
            {
                spectatorBarRoot.SetActive(false);
            }

            if (minimapUI != null)
            {
                minimapUI.TargetOverride = null;
            }

            CameraFollow camFollow = CameraFollow.ResolveActive();
            if (camFollow != null)
            {
                camFollow.SetSpectateTarget(null);
                if (local != null)
                {
                    camFollow.SetTarget(local.transform);
                }
            }

            if (restoreHud)
            {
                RestoreHud();
            }
            _savedHudActiveStates = null;
        }

        private void BindTarget(PlayerController target)
        {
            _currentTarget = target;
            _currentTargetHealth = target != null ? target.GetComponent<Health>() : null;
            _forceVisualRefresh = true;

            Transform targetTransform = target != null ? target.transform : null;
            CameraFollow camFollow = CameraFollow.ResolveActive();
            if (camFollow != null)
            {
                camFollow.SetSpectateTarget(targetTransform);
            }

            if (minimapUI != null)
            {
                minimapUI.TargetOverride = targetTransform;
            }
        }

        private void UpdateCycleControls(bool canCycle)
        {
            if (prevButton != null && prevButton.interactable != canCycle)
            {
                prevButton.interactable = canCycle;
            }
            if (nextButton != null && nextButton.interactable != canCycle)
            {
                nextButton.interactable = canCycle;
            }
            prevKeyBadge?.SetContextVisible(canCycle);
            nextKeyBadge?.SetContextVisible(canCycle);
        }

        private void UpdateSpectatorVisuals(int aliveCount, int totalCount)
        {
            if (_forceVisualRefresh || _lastAliveCount != aliveCount || _lastTotalCount != totalCount)
            {
                _lastAliveCount = aliveCount;
                _lastTotalCount = totalCount;
                if (statusText != null)
                {
                    statusText.text = ResolveStatusText(aliveCount, totalCount);
                }
            }

            string targetName = _currentTarget != null ? _currentTarget.GetDisplayName() : string.Empty;
            if (_forceVisualRefresh || !string.Equals(_lastDisplayedName, targetName, StringComparison.Ordinal))
            {
                _lastDisplayedName = targetName;
                if (playerNameText != null)
                {
                    playerNameText.text = targetName;
                }
            }

            float rawMaxHp = _currentTargetHealth != null ? Mathf.Max(1f, _currentTargetHealth.MaxHealth) : 100f;
            float rawCurHp = _currentTargetHealth != null ? Mathf.Clamp(_currentTargetHealth.CurrentHealth, 0f, rawMaxHp) : 0f;
            int roundedHp = Mathf.CeilToInt(rawCurHp);
            int roundedMaxHp = Mathf.Max(1, Mathf.CeilToInt(rawMaxHp));

            if (_forceVisualRefresh || _lastRoundedHp != roundedHp || _lastRoundedMaxHp != roundedMaxHp)
            {
                _lastRoundedHp = roundedHp;
                _lastRoundedMaxHp = roundedMaxHp;
                float ratio = Mathf.Clamp01(rawCurHp / rawMaxHp);

                if (hpFillImage != null)
                {
                    hpFillImage.fillAmount = ratio;
                    hpFillImage.color = ResolveHpColor(ratio);
                }
                if (hpValueText != null)
                {
                    hpValueText.text = $"{roundedHp} / {roundedMaxHp}";
                }
            }

            _forceVisualRefresh = false;
        }

        private static string ResolveStatusText(int aliveCount, int totalCount)
        {
            string localized = LocalizationManager.Get("UI_SPECTATOR_STATUS_FORMAT", aliveCount, totalCount);
            return !string.IsNullOrEmpty(localized) && !localized.StartsWith("#", StringComparison.Ordinal)
                ? localized
                : $"관전 중 · 생존 {aliveCount}/{totalCount}";
        }

        private static Color ResolveHpColor(float ratio)
        {
            if (ratio <= 0.25f) return CriticalHpColor;
            if (ratio <= 0.50f) return WarningHpColor;
            return NormalHpColor;
        }

        private void SnapshotAndHideHud()
        {
            if (hudObjectsToHide == null || hudObjectsToHide.Length == 0)
            {
                _savedHudActiveStates = null;
                return;
            }

            if (_savedHudActiveStates == null || _savedHudActiveStates.Length != hudObjectsToHide.Length)
            {
                _savedHudActiveStates = new bool[hudObjectsToHide.Length];
            }

            for (int i = 0; i < hudObjectsToHide.Length; i++)
            {
                GameObject hud = hudObjectsToHide[i];
                if (hud == null)
                {
                    _savedHudActiveStates[i] = false;
                    continue;
                }

                _savedHudActiveStates[i] = hud.activeSelf;
                if (hud.activeSelf)
                {
                    hud.SetActive(false);
                }
            }
        }

        private void RestoreHud()
        {
            if (hudObjectsToHide == null || _savedHudActiveStates == null) return;

            int len = Mathf.Min(hudObjectsToHide.Length, _savedHudActiveStates.Length);
            for (int i = 0; i < len; i++)
            {
                GameObject hud = hudObjectsToHide[i];
                if (hud != null && hud.activeSelf != _savedHudActiveStates[i])
                {
                    hud.SetActive(_savedHudActiveStates[i]);
                }
            }
        }
    }
}
