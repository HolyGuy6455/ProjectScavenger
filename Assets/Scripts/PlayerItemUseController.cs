using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 플레이어의 소비 아이템 상체 모션 재생, 무기 숨김, ItemMount 빌보드 표시 및 지연 효과 발동을 관리합니다.
/// </summary>
public class PlayerItemUseController : NetworkBehaviour
{
    [Header("Settings")]
    [SerializeField, Range(0.1f, 1f)] private float moveSpeedMultiplier = 0.75f;
    [SerializeField] private float fallbackUseDuration = 2.0f;
    [SerializeField] private float itemSpriteWorldSize = 0.42f;

    private static readonly string[] WeaponNameKeywords =
    {
        "weapon", "magazine", "gun", "shotgun", "rifle", "grenadelauncher", "launcher_rails"
    };

    private readonly List<(Renderer renderer, bool wasEnabled)> _hiddenWeaponRenderers = new List<(Renderer, bool)>();

    private PlayerController _playerController;
    private PlayerInventory _inventory;
    private PlayerSkillController _skillController;
    private Shooter _shooter;
    private ItemMountBillboardVisual _billboardVisual;
    private Coroutine _useRoutine;
    private int _useGeneration;

    public bool IsUsingItem { get; private set; }
    public float MoveSpeedMultiplier => IsUsingItem ? moveSpeedMultiplier : 1f;

    public event Action<bool> OnItemUseStateChanged;

    private void Awake()
    {
        CacheComponents();
    }

    public override void OnNetworkDespawn()
    {
        base.OnNetworkDespawn();
        CancelItemUseInternal(notifyNetwork: false);
    }

    private void OnDisable()
    {
        CancelItemUseInternal(notifyNetwork: false);
    }

    private void CacheComponents()
    {
        if (_playerController == null) _playerController = GetComponent<PlayerController>();
        if (_inventory == null) _inventory = GetComponent<PlayerInventory>();
        if (_skillController == null) _skillController = GetComponent<PlayerSkillController>();
        if (_shooter == null) _shooter = GetComponent<Shooter>();
        if (_billboardVisual == null)
        {
            _billboardVisual = GetComponent<ItemMountBillboardVisual>()
                ?? gameObject.AddComponent<ItemMountBillboardVisual>();
        }
    }

    public bool TryBeginUseSlot(int slotIndex)
    {
        CacheComponents();

        if (IsSpawned && !IsOwner) return false;
        if (IsUsingItem) return false;
        if (_playerController == null || _inventory == null) return false;
        if (_playerController.IsInputLocked || _playerController.IsRolling) return false;

        GameObject activeModel = _playerController.GetActiveCharacterModel();
        CharacterAnimationPresenter presenter = CharacterAnimationPresenter.GetOrCreate(activeModel);
        if (presenter != null && (presenter.IsDeathPresented || presenter.IsFullBodyPlaying)) return false;

        if (slotIndex < 0 || slotIndex >= PlayerInventory.MaxSlots) return false;
        InventoryItem item = _inventory.Items[slotIndex];
        if (item == null || item.IsEmpty || item.Data == null) return false;
        if (!item.Data.HasInGameUsage()) return false;

        if (ItemUsageManager.Instance == null || !ItemUsageManager.Instance.CanExecuteItemUsage(item, gameObject))
        {
            return false;
        }

        if (_shooter != null)
        {
            _shooter.SetTrigger(false);
            _shooter.CancelReload();
        }
        _skillController?.CancelActiveActions();

        ItemUseAnimType animType = item.Data.UseAnim;
        if (animType == ItemUseAnimType.None)
        {
            animType = ItemUseAnimType.Eat;
        }

        if (_useRoutine != null)
        {
            StopCoroutine(_useRoutine);
        }

        _useRoutine = StartCoroutine(RunItemUseRoutine(slotIndex, item.Data.id, item.Data.uiResource, animType));
        return true;
    }

    public void CancelItemUse()
    {
        CancelItemUseInternal(notifyNetwork: true);
    }

    private void CancelItemUseInternal(bool notifyNetwork)
    {
        bool wasUsing = IsUsingItem;
        if (_useRoutine != null)
        {
            StopCoroutine(_useRoutine);
            _useRoutine = null;
        }
        ++_useGeneration;

        RestorePresentation(resetUpperBody: wasUsing);

        if (wasUsing)
        {
            IsUsingItem = false;
            OnItemUseStateChanged?.Invoke(false);
            if (notifyNetwork && IsSpawned && IsOwner)
            {
                NotifyItemUseEndedServerRpc(true);
            }
        }
    }

    private IEnumerator RunItemUseRoutine(int slotIndex, int itemId, string uiResource, ItemUseAnimType animType)
    {
        int myGen = ++_useGeneration;
        IsUsingItem = true;
        OnItemUseStateChanged?.Invoke(true);

        StartPresentation(uiResource, animType, out float duration);
        if (IsSpawned && IsOwner)
        {
            NotifyItemUseStartedServerRpc(itemId, (int)animType);
        }

        float waitDuration = duration > 0f ? duration : fallbackUseDuration;
        yield return new WaitForSeconds(waitDuration);

        if (myGen != _useGeneration) yield break;

        _useRoutine = null;
        RestorePresentation(resetUpperBody: false);
        IsUsingItem = false;
        OnItemUseStateChanged?.Invoke(false);

        if (IsSpawned && IsOwner)
        {
            NotifyItemUseEndedServerRpc(false);
        }

        if (_playerController != null && !_playerController.IsInputLocked && _inventory != null)
        {
            _inventory.CommitUseItem(slotIndex, itemId);
        }
    }

    private void StartPresentation(string uiResource, ItemUseAnimType animType, out float clipDuration)
    {
        CacheComponents();
        clipDuration = fallbackUseDuration;

        GameObject activeModel = _playerController != null ? _playerController.GetActiveCharacterModel() : null;
        if (activeModel == null) return;

        HideActiveWeaponRenderers(activeModel);

        Transform itemMount = FindChildRecursive(activeModel.transform, "ItemMount");
        Sprite itemSprite = !string.IsNullOrEmpty(uiResource) && SpriteManager.Instance != null
            ? SpriteManager.Instance.LoadSprite(uiResource)
            : null;
        if (itemMount != null && itemSprite != null && _billboardVisual != null)
        {
            _billboardVisual.Show(itemMount, itemSprite, itemSpriteWorldSize);
        }

        CharacterAnimationPresenter presenter = CharacterAnimationPresenter.GetOrCreate(activeModel);
        if (presenter != null && presenter.PlayUpperBodyItemUse(animType, out float resolvedDuration))
        {
            clipDuration = resolvedDuration;
        }
    }

    private void RestorePresentation(bool resetUpperBody)
    {
        for (int i = 0; i < _hiddenWeaponRenderers.Count; i++)
        {
            var entry = _hiddenWeaponRenderers[i];
            if (entry.renderer != null)
            {
                entry.renderer.enabled = entry.wasEnabled;
            }
        }
        _hiddenWeaponRenderers.Clear();

        if (_billboardVisual != null)
        {
            _billboardVisual.Hide();
        }

        if (resetUpperBody && _playerController != null)
        {
            GameObject activeModel = _playerController.GetActiveCharacterModel();
            CharacterAnimationPresenter presenter = CharacterAnimationPresenter.GetOrCreate(activeModel);
            presenter?.CancelUpperBodyItemUse();
        }
    }

    private void HideActiveWeaponRenderers(GameObject model)
    {
        RestorePresentation(resetUpperBody: false);
        if (model == null) return;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            if (r is SpriteRenderer || r is ParticleSystemRenderer || r is TrailRenderer) continue;

            if (ShouldHideWeaponRenderer(r.transform, model.transform))
            {
                _hiddenWeaponRenderers.Add((r, r.enabled));
                r.enabled = false;
            }
        }
    }

    private static bool ShouldHideWeaponRenderer(Transform target, Transform stopAt)
    {
        Transform cur = target;
        while (cur != null && cur != stopAt)
        {
            string lower = cur.name.ToLowerInvariant();
            for (int i = 0; i < WeaponNameKeywords.Length; i++)
            {
                if (lower.Contains(WeaponNameKeywords[i]))
                {
                    return true;
                }
            }
            cur = cur.parent;
        }
        return false;
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == targetName) return child;
            Transform nested = FindChildRecursive(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }

    [ServerRpc]
    private void NotifyItemUseStartedServerRpc(int itemId, int animTypeValue)
    {
        NotifyItemUseStartedClientRpc(itemId, animTypeValue);
    }

    [ClientRpc]
    private void NotifyItemUseStartedClientRpc(int itemId, int animTypeValue)
    {
        if (IsOwner) return;
        ItemData data = DataManager.Instance != null ? DataManager.Instance.GetData<ItemData>("Item", itemId) : null;
        string uiResource = data != null ? data.uiResource : null;
        StartPresentation(uiResource, (ItemUseAnimType)animTypeValue, out _);
    }

    [ServerRpc]
    private void NotifyItemUseEndedServerRpc(bool cancelled)
    {
        NotifyItemUseEndedClientRpc(cancelled);
    }

    [ClientRpc]
    private void NotifyItemUseEndedClientRpc(bool cancelled)
    {
        if (IsOwner) return;
        RestorePresentation(resetUpperBody: cancelled);
    }
}
