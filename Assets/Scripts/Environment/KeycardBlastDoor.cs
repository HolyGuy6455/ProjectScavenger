using System;
using System.Collections;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Scavenger.Environment
{
    /// <summary>
    /// Keycard-unlocked blast door that exposes a trigger interaction zone for IWorldInteractable,
    /// verifies/consumes the active character's keycard, syncs open state across Netcode,
    /// and drives either a Blender-authored Animator or a placeholder whitebox visual.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class KeycardBlastDoor : NetworkBehaviour, IWorldInteractable
    {
        [Header("Keycard Settings")]
        [SerializeField] private int requiredItemId = 3;
        [SerializeField] private bool consumeKeycard = true;
        [SerializeField] private float fallbackInteractRadius = 3f;

        [Header("Prompt & Feedback")]
        [SerializeField] private string usePromptKey = "UI_INGAME_USE_KEYCARD";
        [SerializeField] private string usePromptFallback = "{0} 사용하기";
        [SerializeField] private string lockedPromptKey = "UI_INGAME_NEED_KEYCARD";
        [SerializeField] private string lockedPromptFallback = "{0} 필요";
        [SerializeField] private SoundKey unlockSound = SoundKey.UseItem;

        [Header("Door Object & Blender Animation Hook")]
        [SerializeField] private Animator doorAnimator;
        [SerializeField] private string openAnimatorParam = "IsOpen";
        [SerializeField] private GameObject placeholderVisualRoot;
        [SerializeField] private Transform placeholderBasePart;
        [SerializeField] private Transform placeholderUpperPart;
        [SerializeField, Min(0.05f)] private float placeholderBaseHeight = 0.35f;
        [SerializeField] private Collider[] blockingColliders;
        [SerializeField] private NavMeshObstacle navObstacle;
        [SerializeField] private BoxCollider interactionZone;
        [SerializeField, Min(0f)] private float colliderDisableDelay = 0f;
        [SerializeField] private bool applySizeToPlaceholder = true;

        public NetworkVariable<bool> IsOpen = new NetworkVariable<bool>(false);
        public NetworkVariable<Vector3> SyncedSize = new NetworkVariable<Vector3>(new Vector3(6f, 3.0f, 0.5f));
        public NetworkVariable<int> SyncedRequiredItemId = new NetworkVariable<int>(3);
        public NetworkVariable<bool> SyncedConsumeKeycard = new NetworkVariable<bool>(true);

        public event Action OnDoorOpened;

        private bool _isOpenLocal;
        private bool _unlockPending;
        private float _unlockPendingUntil;
        private Coroutine _colliderDisableCoroutine;

        private static bool IsNetworkListening =>
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        public bool IsOpened => (IsNetworkListening && IsSpawned) ? IsOpen.Value : _isOpenLocal;
        public int RequiredItemId => (IsNetworkListening && IsSpawned) ? SyncedRequiredItemId.Value : requiredItemId;
        public bool ConsumeKeycard => (IsNetworkListening && IsSpawned) ? SyncedConsumeKeycard.Value : consumeKeycard;
        private bool IsUnlockPending => _unlockPending && Time.unscaledTime < _unlockPendingUntil;

        public bool IsInteractableActive =>
            isActiveAndEnabled && !IsOpened && !IsUnlockPending && (!IsNetworkListening || IsSpawned);

        public bool CanInteract =>
            IsInteractableActive
            && PlayerInventory.Instance != null
            && PlayerInventory.Instance.HasItem(RequiredItemId, 1);

        private void Start()
        {
            // Offline/non-spawned fallback initialization
            if (!IsNetworkListening || !IsSpawned)
            {
                ApplyOpenState(_isOpenLocal, playFeedback: false);
            }
        }

        /// <summary>
        /// Server-side configuration called by MapSpawner before NetworkObject.Spawn().
        /// </summary>
        public void ConfigureServer(Vector3 size, int keycardItemId, bool consume)
        {
            requiredItemId = keycardItemId;
            consumeKeycard = consume;
            SyncedSize.Value = size;
            SyncedRequiredItemId.Value = keycardItemId;
            SyncedConsumeKeycard.Value = consume;
            ApplyDimensions(size);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _unlockPending = false;
            _unlockPendingUntil = 0f;

            IsOpen.OnValueChanged += HandleIsOpenChanged;
            SyncedSize.OnValueChanged += HandleSizeChanged;

            ApplyDimensions(SyncedSize.Value);
            ApplyOpenState(IsOpen.Value, playFeedback: false);
        }

        public override void OnNetworkDespawn()
        {
            IsOpen.OnValueChanged -= HandleIsOpenChanged;
            SyncedSize.OnValueChanged -= HandleSizeChanged;
            StopColliderDisableCoroutine();
            _unlockPending = false;
            _unlockPendingUntil = 0f;
            base.OnNetworkDespawn();
        }

        public string GetInteractPrompt()
        {
            string itemName = GetKeycardDisplayName();
            bool hasCard = CanInteract;
            string key = hasCard ? usePromptKey : lockedPromptKey;
            string fallback = hasCard ? usePromptFallback : lockedPromptFallback;

            if (!string.IsNullOrEmpty(key) && LocalizationManager.HasKey(key))
            {
                return LocalizationManager.Get(key, itemName);
            }

            return string.Format(fallback, itemName);
        }

        public Sprite GetInteractIcon()
        {
            if (DataManager.Instance == null || SpriteManager.Instance == null) return null;

            ItemData data = DataManager.Instance.GetData<ItemData>("Item", RequiredItemId);
            if (data == null || string.IsNullOrEmpty(data.uiResource)) return null;

            return SpriteManager.Instance.LoadSprite(data.uiResource);
        }

        public bool IsWithinInteractRange(Vector3 playerPosition, float defaultRadius)
        {
            if (interactionZone != null)
            {
                Vector3 localPos = interactionZone.transform.InverseTransformPoint(playerPosition) - interactionZone.center;
                Vector3 halfSize = interactionZone.size * 0.5f;
                return Mathf.Abs(localPos.x) <= halfSize.x
                    && Mathf.Abs(localPos.y) <= halfSize.y + 1.5f
                    && Mathf.Abs(localPos.z) <= halfSize.z;
            }

            return Vector3.Distance(playerPosition, transform.position) <= Mathf.Max(fallbackInteractRadius, defaultRadius);
        }

        public ulong GetInteractSortId()
        {
            if (IsSpawned && NetworkObject != null)
                return NetworkObject.NetworkObjectId;

            return (ulong)(uint)GetInstanceID();
        }

        public bool TryInteract()
        {
            if (!CanInteract) return false;

            if (!IsNetworkListening || !IsSpawned)
            {
                if (ConsumeKeycard && !PlayerInventory.Instance.TryConsumeItem(RequiredItemId, 1))
                {
                    return false;
                }

                _isOpenLocal = true;
                ApplyOpenState(true, playFeedback: true);
                return true;
            }

            _unlockPending = true;
            _unlockPendingUntil = Time.unscaledTime + 1.5f;
            RequestUnlockServerRpc();
            return true;
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestUnlockServerRpc(ServerRpcParams rpcParams = default)
        {
            if (!IsServer || !IsSpawned) return;

            var targetRpcParams = new ClientRpcParams
            {
                Send = new ClientRpcSendParams
                {
                    TargetClientIds = new[] { rpcParams.Receive.SenderClientId }
                }
            };

            if (IsOpen.Value)
            {
                UnlockResultClientRpc(false, targetRpcParams);
                return;
            }

            IsOpen.Value = true;
            UnlockResultClientRpc(true, targetRpcParams);
        }

        [ClientRpc]
        private void UnlockResultClientRpc(bool accepted, ClientRpcParams clientRpcParams = default)
        {
            _unlockPending = false;
            _unlockPendingUntil = 0f;

            if (accepted && ConsumeKeycard && PlayerInventory.Instance != null)
            {
                PlayerInventory.Instance.TryConsumeItem(RequiredItemId, 1);
            }
        }

        private void HandleIsOpenChanged(bool previousValue, bool newValue)
        {
            ApplyOpenState(newValue, playFeedback: !previousValue && newValue);
        }

        private void HandleSizeChanged(Vector3 previousValue, Vector3 newValue)
        {
            ApplyDimensions(newValue);
        }

        private void ApplyDimensions(Vector3 size)
        {
            float w = Mathf.Max(0.1f, size.x);
            float h = Mathf.Max(0.2f, size.y);
            float t = Mathf.Max(0.05f, size.z);

            if (blockingColliders != null && blockingColliders.Length > 0 && blockingColliders[0] is BoxCollider boxCol)
            {
                boxCol.center = new Vector3(0f, h * 0.5f, 0f);
                boxCol.size = new Vector3(w, h, t);
            }

            if (navObstacle != null)
            {
                navObstacle.shape = NavMeshObstacleShape.Box;
                navObstacle.carving = true;
                navObstacle.carveOnlyStationary = false;
                navObstacle.center = new Vector3(0f, h * 0.5f, 0f);
                navObstacle.size = new Vector3(w, h, t);
                navObstacle.enabled = !IsOpened;
            }

            if (interactionZone != null)
            {
                interactionZone.isTrigger = true;
                interactionZone.center = new Vector3(0f, 1.5f, 0f);
                interactionZone.size = new Vector3(w, 3.0f, Mathf.Max(4.5f, t + 4.0f));
                interactionZone.enabled = !IsOpened;
            }

            if (applySizeToPlaceholder)
            {
                float bh = Mathf.Min(placeholderBaseHeight, h * 0.5f);
                float uh = Mathf.Max(0.05f, h - bh);

                if (placeholderBasePart != null)
                {
                    placeholderBasePart.localScale = new Vector3(w, bh, t);
                    placeholderBasePart.localPosition = new Vector3(0f, bh * 0.5f, 0f);
                }

                if (placeholderUpperPart != null)
                {
                    placeholderUpperPart.localScale = new Vector3(w, uh, t);
                    placeholderUpperPart.localPosition = new Vector3(0f, bh + uh * 0.5f, 0f);
                }
            }
        }

        private void ApplyOpenState(bool opened, bool playFeedback)
        {
            StopColliderDisableCoroutine();

            if (interactionZone != null)
            {
                interactionZone.enabled = !opened;
            }

            if (opened)
            {
                if (playFeedback && unlockSound != SoundKey.None)
                {
                    SoundManager.PlayAt(unlockSound, transform.position);
                }

                if (doorAnimator != null)
                {
                    TriggerAnimatorOpen(true);
                }
                else if (placeholderVisualRoot != null)
                {
                    placeholderVisualRoot.SetActive(false);
                }

                if (colliderDisableDelay > 0f && playFeedback)
                {
                    _colliderDisableCoroutine = StartCoroutine(DisablePassBlockingDelayedRoutine(colliderDisableDelay));
                }
                else
                {
                    SetPassBlockingEnabled(false);
                }

                OnDoorOpened?.Invoke();
            }
            else
            {
                SetPassBlockingEnabled(true);

                if (doorAnimator != null)
                {
                    TriggerAnimatorOpen(false);
                }
                else if (placeholderVisualRoot != null)
                {
                    placeholderVisualRoot.SetActive(true);
                }
            }
        }

        private void TriggerAnimatorOpen(bool opened)
        {
            if (doorAnimator == null || string.IsNullOrEmpty(openAnimatorParam)) return;

            AnimatorControllerParameter[] parameters = doorAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter p = parameters[i];
                if (p.name != openAnimatorParam) continue;

                if (p.type == AnimatorControllerParameterType.Bool)
                {
                    doorAnimator.SetBool(openAnimatorParam, opened);
                    return;
                }

                if (p.type == AnimatorControllerParameterType.Trigger && opened)
                {
                    doorAnimator.SetTrigger(openAnimatorParam);
                    return;
                }
            }
        }

        private IEnumerator DisablePassBlockingDelayedRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);
            _colliderDisableCoroutine = null;
            if (IsOpened)
            {
                SetPassBlockingEnabled(false);
            }
        }

        private void StopColliderDisableCoroutine()
        {
            if (_colliderDisableCoroutine != null)
            {
                StopCoroutine(_colliderDisableCoroutine);
                _colliderDisableCoroutine = null;
            }
        }

        private void SetPassBlockingEnabled(bool blocking)
        {
            if (blockingColliders != null)
            {
                for (int i = 0; i < blockingColliders.Length; i++)
                {
                    if (blockingColliders[i] != null)
                    {
                        blockingColliders[i].enabled = blocking;
                    }
                }
            }

            if (navObstacle != null)
            {
                navObstacle.enabled = blocking;
            }
        }

        private string GetKeycardDisplayName()
        {
            if (DataManager.Instance != null)
            {
                ItemData data = DataManager.Instance.GetData<ItemData>("Item", RequiredItemId);
                if (data != null)
                {
                    string localized = data.GetLocalizedName();
                    if (!string.IsNullOrEmpty(localized))
                    {
                        return localized;
                    }
                }
            }

            return "카드키";
        }
    }
}
