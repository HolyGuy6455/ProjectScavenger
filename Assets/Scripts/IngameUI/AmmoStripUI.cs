using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 게이지바 상단에 남은 탄환을 세로 그래픽으로 표시하는 컴포넌트입니다.
/// 발사 시 가장 왼쪽 총알이 반짝인 뒤 사라지고 오른쪽 총알들이 왼쪽으로 이동하며,
/// 단발 삽입 및 탄창 재장전 시에는 이에 대칭되는 삽입·플래시 연출을 재생합니다.
/// </summary>
public class AmmoStripUI : MonoBehaviour
{
    private class BulletSlot
    {
        public Image image;
        public RectTransform rect;
        public float currentX;
        public float slideStartX;
        public float targetX;
        public float slideTimer;
        public float slideActiveDuration;
        public float popTimer;
        public float popDuration;
        public float popStartScale;
        public float popStartY;
        public Color baseColor;
    }

    private class FlashingBullet
    {
        public BulletSlot slot;
        public float elapsed;
        public Color startColor;
    }

    [Header("Config & References")]
    [SerializeField] private AmmoVisualConfig visualConfig;
    [SerializeField] private Shooter shooter;
    [SerializeField] private RectTransform boxContainer;
    [SerializeField] private RectTransform bulletViewport;
    [SerializeField] private Sprite fallbackBulletSprite;

    [Header("Layout")]
    [SerializeField] private float leftPadding = 12f;
    [SerializeField] private int maxPooledBullets = 60;

    [Header("Fire Animation")]
    [SerializeField] private Color flashColor = Color.white;
    [SerializeField] private float flashScaleMultiplier = 1.22f;
    [SerializeField] private float flashDuration = 0.03f;
    [SerializeField] private float vanishDuration = 0.045f;
    [SerializeField] private float slideDelay = 0.13f;
    [SerializeField] private float slideDuration = 0.24f;
    [SerializeField] private float slideStaggerPerBullet = 0.007f;
    [SerializeField] private float slideMaxStagger = 0.055f;

    [Header("Reload Animation")]
    [SerializeField] private float reloadSlideDuration = 0.16f;
    [SerializeField] private float reloadInsertOffsetX = 12f;
    [SerializeField] private float reloadPopScale = 1.22f;
    [SerializeField] private float reloadPopOffsetY = 4.5f;
    [SerializeField] private float reloadPopDuration = 0.18f;
    [SerializeField] private float singleReloadKickY = 2.2f;
    [SerializeField] private float singleReloadShakeDuration = 0.085f;
    [SerializeField, Range(0f, 1.5f)] private float singleReloadFlashScale = 0.38f;
    [SerializeField] private float singleReloadFlashDuration = 0.075f;
    [SerializeField] private float fullReloadKickY = 3.5f;
    [SerializeField] private float fullReloadShakeDuration = 0.11f;
    [SerializeField, Range(0f, 1.5f)] private float fullReloadFlashScale = 1.0f;
    [SerializeField] private float fullReloadFlashDuration = 0.13f;

    [Header("Viewport Recoil & Flash")]
    [SerializeField] private Image viewportFlashImage;
    [SerializeField] private Color viewportFlashColor = new Color(1f, 1f, 1f, 0.38f);
    [SerializeField, Range(0f, 1f)] private float viewportBulletFlashStrength = 0.35f;
    [SerializeField] private float viewportFlashDuration = 0.10f;
    [SerializeField] private float viewportShakeOffsetY = 6.5f;
    [SerializeField] private float viewportShakeDuration = 0.11f;

    private readonly List<BulletSlot> _pool = new List<BulletSlot>();
    private readonly List<BulletSlot> _activeBullets = new List<BulletSlot>();
    private readonly List<FlashingBullet> _flashingBullets = new List<FlashingBullet>();
    private readonly List<int> _roundBuffer = new List<int>(64);
    private readonly List<int> _displayedRounds = new List<int>(64);

    private bool _initialized;
    private float _defaultBoxWidth = 430f;
    private int _displayedWeaponId = -1;
    private bool _isSubscribedToShooter;
    private bool _isDirty;
    private bool _staticRebuildPending;
    private bool _chamberClearedPending;
    private bool _wasClearedToEmpty;

    private Vector2 _viewportBasePos;
    private bool _hasCachedViewportBasePos;
    private float _viewportShakeElapsed = -1f;
    private float _viewportFlashElapsed = -1f;
    private float _activeShakePeakY = -6.5f;
    private float _activeShakeDuration = 0.11f;
    private Color _activeViewportFlashColor = new Color(1f, 1f, 1f, 0.38f);
    private float _activeFlashDuration = 0.10f;
    private float _activeBulletFlashStrength = 0.35f;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        EnsureInitialized();

        if (visualConfig != null)
        {
            visualConfig.OnConfigChanged -= HandleConfigChanged;
            visualConfig.OnConfigChanged += HandleConfigChanged;
        }

        if (shooter == null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            if (NetworkManager.Singleton.LocalClient != null && NetworkManager.Singleton.LocalClient.PlayerObject != null)
            {
                shooter = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<Shooter>();
            }
        }

        SubscribeShooter();
        RequestStaticSync();
        FlushPendingSync();
    }

    private void OnDisable()
    {
        if (visualConfig != null)
        {
            visualConfig.OnConfigChanged -= HandleConfigChanged;
        }

        UnsubscribeShooter();
        ResetViewportFeedbackImmediate();
    }

    public void SetShooter(Shooter newShooter)
    { 
        if (shooter != newShooter)
        {
            UnsubscribeShooter();
            shooter = newShooter;
        }

        _displayedWeaponId = -1;
        _displayedRounds.Clear();
        RequestStaticSync();

        if (!isActiveAndEnabled) return;

        EnsureInitialized();
        SubscribeShooter();
        FlushPendingSync();
    }

    public void RebuildImmediate()
    {
        RequestStaticSync();
        if (!isActiveAndEnabled) return;

        EnsureInitialized();
        FlushPendingSync();
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        if (boxContainer == null)
        {
            boxContainer = transform as RectTransform;
        }

        if (boxContainer != null)
        {
            _defaultBoxWidth = boxContainer.sizeDelta.x;
        }

        CacheViewportBasePos();
        RegisterExistingPreviewChildren();
        ResetViewportFeedbackImmediate();
    }

    private void SubscribeShooter()
    {
        if (shooter == null || _isSubscribedToShooter) return;

        shooter.OnAmmoChanged += HandleAmmoChanged;
        shooter.OnWeaponChanged += HandleWeaponChanged;
        if (shooter.chamberAmmoQueue != null)
        {
            shooter.chamberAmmoQueue.OnListChanged += HandleChamberListChanged;
        }
        _isSubscribedToShooter = true;
    }

    private void UnsubscribeShooter()
    {
        if (!_isSubscribedToShooter) return;

        if (shooter != null)
        {
            shooter.OnAmmoChanged -= HandleAmmoChanged;
            shooter.OnWeaponChanged -= HandleWeaponChanged;
            if (shooter.chamberAmmoQueue != null)
            {
                shooter.chamberAmmoQueue.OnListChanged -= HandleChamberListChanged;
            }
        }

        _isSubscribedToShooter = false;
    }

    private void RequestStaticSync()
    {
        _staticRebuildPending = true;
        _chamberClearedPending = false;
        _wasClearedToEmpty = false;
        _isDirty = true;
    }

    private void HandleConfigChanged() => RequestStaticSync();

    private void HandleWeaponChanged(AmmoData ammoData) => RequestStaticSync();

    private void HandleAmmoChanged(int currentAmmo, int maxAmmo)
    {
        if (!isActiveAndEnabled) return;
        if (_displayedWeaponId < 0)
        {
            RequestStaticSync();
        }
        else
        {
            _isDirty = true;
        }
    }

    private void HandleChamberListChanged(NetworkListEvent<AmmoGroup> changeEvent)
    {
        if (shooter != null && shooter.IsHandlingEquipListChange)
        {
            RequestStaticSync();
            return;
        }

        if (changeEvent.Type == NetworkListEvent<AmmoGroup>.EventType.Clear)
        {
            _chamberClearedPending = true;
        }

        _isDirty = true;
    }

    private void RegisterExistingPreviewChildren()
    {
        if (bulletViewport == null) return;

        for (int i = 0; i < bulletViewport.childCount; i++)
        {
            Image img = bulletViewport.GetChild(i).GetComponent<Image>();
            if (img == null || img == viewportFlashImage || IsImageTracked(img)) continue;

            img.gameObject.SetActive(false);
            _pool.Add(new BulletSlot
            {
                image = img,
                rect = img.rectTransform,
                baseColor = img.color
            });
        }
    }

    private bool IsImageTracked(Image img)
    {
        for (int i = 0; i < _pool.Count; i++)
        {
            if (_pool[i].image == img) return true;
        }
        for (int i = 0; i < _activeBullets.Count; i++)
        {
            if (_activeBullets[i].image == img) return true;
        }
        for (int i = 0; i < _flashingBullets.Count; i++)
        {
            if (_flashingBullets[i].slot != null && _flashingBullets[i].slot.image == img) return true;
        }
        return false;
    }

    private void CollectChamberRounds(List<int> buffer)
    {
        buffer.Clear();
        if (shooter == null) return;

        int limit = Mathf.Max(1, maxPooledBullets);
        if (shooter.chamberAmmoQueue != null)
        {
            for (int g = shooter.chamberAmmoQueue.Count - 1; g >= 0 && buffer.Count < limit; g--)
            {
                AmmoGroup group = shooter.chamberAmmoQueue[g];
                int take = Mathf.Min(group.count, limit - buffer.Count);
                for (int c = 0; c < take; c++)
                {
                    buffer.Add(group.ammoId);
                }
            }
        }

        if (buffer.Count == 0 && !shooter.IsSpawned && shooter.CurrentAmmoData != null)
        {
            int fallbackCount = Mathf.Min(shooter.CurrentAmmoData.maxAmmo, limit);
            for (int i = 0; i < fallbackCount; i++)
            {
                buffer.Add(shooter.CurrentAmmoData.id);
            }
        }
    }

    private AmmoVisualConfig.AmmoVisualEntry ResolveStyle(int ammoId)
    {
        return visualConfig != null ? visualConfig.GetStyle(ammoId) : null;
    }

    private void ApplyBoxWidth(int primaryAmmoId)
    {
        if (boxContainer == null) return;

        AmmoVisualConfig.AmmoVisualEntry style = ResolveStyle(primaryAmmoId);
        float targetWidth = style != null && style.boxWidthOverride > 0f
            ? style.boxWidthOverride
            : _defaultBoxWidth;

        Vector2 size = boxContainer.sizeDelta;
        if (!Mathf.Approximately(size.x, targetWidth))
        {
            size.x = targetWidth;
            boxContainer.sizeDelta = size;
        }
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt > 0f)
        {
            StepAnimation(dt);
        }

        FlushPendingSync();
    }

    private void FlushPendingSync()
    {
        if (!_isDirty || !isActiveAndEnabled || bulletViewport == null) return;

        if (shooter != null && shooter.IsAwaitingEquipSync)
        {
            _staticRebuildPending = true;
            _chamberClearedPending = false;
            _isDirty = true;
            return;
        }

        bool staticSync = _staticRebuildPending;
        bool chamberCleared = _chamberClearedPending;
        _isDirty = false;
        _staticRebuildPending = false;
        _chamberClearedPending = false;

        EnsureInitialized();

        if (shooter == null)
        {
            ClearAllBullets();
            ResetViewportFeedbackImmediate();
            _displayedWeaponId = -1;
            _displayedRounds.Clear();
            _wasClearedToEmpty = false;
            return;
        }

        CollectChamberRounds(_roundBuffer);
        int weaponId = shooter.CurrentAmmoData != null ? shooter.CurrentAmmoData.id : -1;
        int primaryAmmoId = _roundBuffer.Count > 0 ? _roundBuffer[0] : weaponId;
        bool forceStatic = staticSync || _displayedWeaponId < 0 || weaponId != _displayedWeaponId;

        ApplyBoxWidth(primaryAmmoId);

        if (forceStatic)
        {
            RebuildStatic(_roundBuffer);
            ResetViewportFeedbackImmediate();
            _wasClearedToEmpty = false;
        }
        else if (!AreRoundsEqual(_roundBuffer, _displayedRounds) || chamberCleared)
        {
            bool treatAsFullReload = chamberCleared || _wasClearedToEmpty;
            if (treatAsFullReload)
            {
                if (_roundBuffer.Count > 0)
                {
                    AnimateFullReload(_roundBuffer);
                    _wasClearedToEmpty = false;
                }
                else
                {
                    ClearAllBullets();
                    ResetViewportFeedbackImmediate();
                    _wasClearedToEmpty = true;
                }
            }
            else if (_roundBuffer.Count > _displayedRounds.Count)
            {
                AnimateSingleReload(_roundBuffer, _roundBuffer.Count - _displayedRounds.Count);
            }
            else if (_roundBuffer.Count < _displayedRounds.Count && _activeBullets.Count > 0)
            {
                AnimateFire(_roundBuffer, _displayedRounds.Count - _roundBuffer.Count);
            }
            else
            {
                RebuildStatic(_roundBuffer);
                ResetViewportFeedbackImmediate();
            }
        }

        _displayedWeaponId = weaponId;
        _displayedRounds.Clear();
        for (int i = 0; i < _roundBuffer.Count; i++)
        {
            _displayedRounds.Add(_roundBuffer[i]);
        }
    }

    private void AnimateFire(IReadOnlyList<int> rounds, int ammoDelta)
    {
        int shotsFired = Mathf.Min(ammoDelta, _activeBullets.Count);
        for (int s = 0; s < shotsFired; s++)
        {
            BulletSlot popped = _activeBullets[0];
            _activeBullets.RemoveAt(0);
            StartFlash(popped);
        }

        TrimExcessSlots(rounds.Count);
        AppendReserveSlotsAtRight(rounds, 0, rounds.Count, slideDuration);

        float cursorX = leftPadding;
        for (int i = 0; i < _activeBullets.Count; i++)
        {
            BulletSlot slot = _activeBullets[i];
            int ammoId = rounds[i];
            ApplyStyle(slot, ammoId, preserveTransformAndColor: true);
            BeginSlide(slot, cursorX, slideDuration, slideDelay + Mathf.Min(i * slideStaggerPerBullet, slideMaxStagger));

            GetDimensions(ammoId, out float w, out _, out float spacing);
            cursorX += w + spacing;
        }

        TriggerViewportFeedback(-viewportShakeOffsetY, viewportShakeDuration, 1f, viewportFlashDuration, viewportBulletFlashStrength);
    }

    private void AnimateSingleReload(IReadOnlyList<int> rounds, int addedCount)
    {
        ClearFlashingBullets();

        int insertCount = Mathf.Clamp(addedCount, 1, rounds.Count);
        int keptTarget = rounds.Count - insertCount;
        TrimExcessSlots(keptTarget);
        AppendReserveSlotsAtRight(rounds, insertCount, keptTarget, reloadSlideDuration);

        for (int i = 0; i < insertCount; i++)
        {
            _activeBullets.Insert(i, RentSlot());
        }

        float cursorX = leftPadding;
        for (int i = 0; i < _activeBullets.Count; i++)
        {
            BulletSlot slot = _activeBullets[i];
            int ammoId = rounds[i];
            GetDimensions(ammoId, out float w, out _, out float spacing);

            if (i < insertCount)
            {
                ApplyStyle(slot, ammoId);
                float insertOffset = Mathf.Min(w + spacing, Mathf.Max(0f, reloadInsertOffsetX));
                float startX = cursorX - insertOffset;
                float insertStagger = i * 0.015f;

                slot.currentX = startX;
                slot.slideStartX = startX;
                slot.targetX = cursorX;
                slot.slideActiveDuration = reloadSlideDuration;
                slot.slideTimer = -insertStagger;

                slot.rect.SetAsLastSibling();
                BeginPop(slot, reloadPopScale, -reloadPopOffsetY, reloadPopDuration, -insertStagger);
            }
            else
            {
                ApplyStyle(slot, ammoId, preserveTransformAndColor: true);
                BeginSlide(slot, cursorX, reloadSlideDuration, Mathf.Min((i - insertCount) * 0.005f, 0.025f));
            }

            cursorX += w + spacing;
        }

        TriggerViewportFeedback(singleReloadKickY, singleReloadShakeDuration, singleReloadFlashScale, singleReloadFlashDuration, 0.08f);
    }

    private void AnimateFullReload(IReadOnlyList<int> rounds)
    {
        ClearFlashingBullets();
        MatchSlotCount(rounds.Count);

        float cursorX = leftPadding;
        for (int i = 0; i < _activeBullets.Count; i++)
        {
            BulletSlot slot = _activeBullets[i];
            int ammoId = rounds[i];
            ApplyStyle(slot, ammoId);

            slot.currentX = cursorX;
            slot.slideStartX = cursorX;
            slot.targetX = cursorX;
            slot.slideActiveDuration = reloadSlideDuration;
            slot.slideTimer = reloadSlideDuration;

            float stagger = Mathf.Min(i * 0.004f, 0.05f);
            BeginPop(slot, 1.14f, -reloadPopOffsetY, 0.15f, -stagger);

            GetDimensions(ammoId, out float w, out _, out float spacing);
            cursorX += w + spacing;
        }

        TriggerViewportFeedback(fullReloadKickY, fullReloadShakeDuration, fullReloadFlashScale, fullReloadFlashDuration, 0.45f);
    }

    private void RebuildStatic(IReadOnlyList<int> rounds)
    {
        ClearFlashingBullets();
        MatchSlotCount(rounds.Count);

        float cursorX = leftPadding;
        for (int i = 0; i < _activeBullets.Count; i++)
        {
            BulletSlot slot = _activeBullets[i];
            int ammoId = rounds[i];
            ApplyStyle(slot, ammoId);

            slot.currentX = cursorX;
            slot.slideStartX = cursorX;
            slot.targetX = cursorX;
            slot.slideActiveDuration = slideDuration;
            slot.slideTimer = slideDuration;
            slot.rect.anchoredPosition = new Vector2(cursorX, 0f);

            GetDimensions(ammoId, out float w, out _, out float spacing);
            cursorX += w + spacing;
        }
    }

    private void TrimExcessSlots(int targetCount)
    {
        while (_activeBullets.Count > targetCount)
        {
            int removeIdx = _activeBullets.Count - 1;
            ReturnSlotToPool(_activeBullets[removeIdx]);
            _activeBullets.RemoveAt(removeIdx);
        }
    }

    private void MatchSlotCount(int targetCount)
    {
        TrimExcessSlots(targetCount);
        while (_activeBullets.Count < targetCount)
        {
            _activeBullets.Add(RentSlot());
        }
    }

    private void AppendReserveSlotsAtRight(IReadOnlyList<int> rounds, int indexOffset, int targetSlotCount, float activeSlideDur)
    {
        if (_activeBullets.Count >= targetSlotCount) return;

        float rightSpawnX = leftPadding;
        if (_activeBullets.Count > 0 && rounds.Count > 0)
        {
            BulletSlot last = _activeBullets[_activeBullets.Count - 1];
            int lastRoundId = rounds[Mathf.Min(indexOffset + _activeBullets.Count - 1, rounds.Count - 1)];
            GetDimensions(lastRoundId, out float lw, out _, out float ls);
            rightSpawnX = last.currentX + lw + ls;
        }

        while (_activeBullets.Count < targetSlotCount)
        {
            int roundIdx = Mathf.Min(indexOffset + _activeBullets.Count, rounds.Count - 1);
            int ammoId = rounds[roundIdx];
            BulletSlot added = RentSlot();
            ApplyStyle(added, ammoId);
            added.currentX = rightSpawnX;
            added.slideStartX = rightSpawnX;
            added.targetX = rightSpawnX;
            added.slideActiveDuration = activeSlideDur;
            added.rect.anchoredPosition = new Vector2(rightSpawnX, 0f);
            GetDimensions(ammoId, out float aw, out _, out float aspace);
            rightSpawnX += aw + aspace;
            _activeBullets.Add(added);
        }
    }

    private static void BeginSlide(BulletSlot slot, float targetX, float duration, float idleDelay)
    {
        bool wasIdle = Mathf.Approximately(slot.currentX, slot.targetX);
        slot.slideStartX = slot.currentX;
        slot.targetX = targetX;
        slot.slideActiveDuration = duration;
        if (wasIdle)
        {
            slot.slideTimer = -idleDelay;
        }
        else if (slot.slideTimer >= 0f)
        {
            slot.slideTimer = 0f;
        }
    }

    private void BeginPop(BulletSlot slot, float startScale, float startY, float duration, float timerStart)
    {
        slot.popStartScale = startScale;
        slot.popStartY = startY;
        slot.popDuration = Mathf.Max(0.01f, duration);
        slot.popTimer = timerStart;

        slot.rect.anchoredPosition = new Vector2(slot.currentX, startY);
        slot.rect.localScale = Vector3.one * startScale;
        slot.image.color = flashColor;
    }

    private void GetDimensions(int ammoId, out float width, out float height, out float spacing)
    {
        AmmoVisualConfig.AmmoVisualEntry style = ResolveStyle(ammoId);
        if (style != null)
        {
            width = Mathf.Max(2f, style.bulletWidth);
            height = Mathf.Max(6f, style.bulletHeight);
            spacing = style.spacing;
            return;
        }

        width = 10f;
        height = 32f;
        spacing = 4f;
    }

    private void ApplyStyle(BulletSlot slot, int ammoId, bool preserveTransformAndColor = false)
    {
        AmmoVisualConfig.AmmoVisualEntry style = ResolveStyle(ammoId);
        Sprite sprite = style != null && style.bulletSprite != null ? style.bulletSprite : fallbackBulletSprite;
        Color tint = style != null ? style.tintColor : new Color(0.96f, 0.78f, 0.42f, 1f);
        GetDimensions(ammoId, out float width, out float height, out _);

        slot.image.sprite = sprite;
        slot.image.enabled = sprite != null;
        slot.image.preserveAspect = false;
        slot.image.raycastTarget = false;
        slot.baseColor = tint;

        slot.rect.anchorMin = new Vector2(0f, 0.5f);
        slot.rect.anchorMax = new Vector2(0f, 0.5f);
        slot.rect.pivot = new Vector2(0f, 0.5f);
        slot.rect.localRotation = Quaternion.identity;
        slot.rect.sizeDelta = new Vector2(width, height);

        if (!preserveTransformAndColor)
        {
            slot.image.color = tint;
            slot.rect.localScale = Vector3.one;
            slot.popDuration = 0f;
            slot.popTimer = 0f;
        }
        else if (slot.popDuration <= 0f)
        {
            slot.rect.localScale = Vector3.one;
            if (_viewportFlashElapsed < 0f)
            {
                slot.image.color = tint;
            }
        }
    }

    private void StartFlash(BulletSlot slot)
    {
        slot.popDuration = 0f;
        slot.popTimer = 0f;
        slot.rect.anchoredPosition = new Vector2(slot.currentX, 0f);
        slot.rect.SetAsLastSibling();
        slot.image.color = flashColor;
        slot.rect.localScale = Vector3.one * flashScaleMultiplier;

        _flashingBullets.Add(new FlashingBullet
        {
            slot = slot,
            elapsed = 0f,
            startColor = flashColor
        });
    }

    private BulletSlot RentSlot()
    {
        if (_pool.Count > 0)
        {
            int idx = _pool.Count - 1;
            BulletSlot pooled = _pool[idx];
            _pool.RemoveAt(idx);
            ResetSlotState(pooled, active: true);
            pooled.rect.SetAsLastSibling();
            return pooled;
        }

        GameObject go = new GameObject("BulletIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = bulletViewport.gameObject.layer;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(bulletViewport, false);
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);

        Image img = go.GetComponent<Image>();
        img.raycastTarget = false;

        return new BulletSlot
        {
            image = img,
            rect = rt,
            popStartScale = 1f,
            baseColor = Color.white
        };
    }

    private void ReturnSlotToPool(BulletSlot slot)
    {
        if (slot == null || slot.image == null) return;
        ResetSlotState(slot, active: false);
        slot.image.color = slot.baseColor;
        _pool.Add(slot);
    }

    private static void ResetSlotState(BulletSlot slot, bool active)
    {
        slot.currentX = 0f;
        slot.slideStartX = 0f;
        slot.targetX = 0f;
        slot.slideTimer = 0f;
        slot.slideActiveDuration = 0f;
        slot.popTimer = 0f;
        slot.popDuration = 0f;
        slot.popStartScale = 1f;
        slot.popStartY = 0f;
        slot.rect.localScale = Vector3.one;
        slot.rect.anchoredPosition = Vector2.zero;
        if (slot.image.gameObject.activeSelf != active)
        {
            slot.image.gameObject.SetActive(active);
        }
    }

    private void ClearFlashingBullets()
    {
        for (int i = 0; i < _flashingBullets.Count; i++)
        {
            ReturnSlotToPool(_flashingBullets[i].slot);
        }
        _flashingBullets.Clear();
    }

    private void ClearAllBullets()
    {
        ClearFlashingBullets();
        for (int i = 0; i < _activeBullets.Count; i++)
        {
            ReturnSlotToPool(_activeBullets[i]);
        }
        _activeBullets.Clear();
    }

    private static bool AreRoundsEqual(IReadOnlyList<int> a, IReadOnlyList<int> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    private void CacheViewportBasePos()
    {
        if (bulletViewport == null) return;

        if (!_hasCachedViewportBasePos)
        {
            _viewportBasePos = bulletViewport.anchoredPosition;
            _hasCachedViewportBasePos = true;
        }

        if (viewportFlashImage == null)
        {
            viewportFlashImage = bulletViewport.GetComponent<Image>();
        }
    }

    private void TriggerViewportFeedback(float signedPeakY, float shakeDur, float flashScale, float flashDur, float bulletFlashStrength)
    {
        CacheViewportBasePos();
        _activeShakePeakY = signedPeakY;
        _activeShakeDuration = Mathf.Max(0.001f, shakeDur);
        _viewportShakeElapsed = Mathf.Abs(signedPeakY) > 0.001f && shakeDur > 0.001f ? 0f : -1f;

        Color scaledFlash = viewportFlashColor;
        scaledFlash.a = Mathf.Clamp01(viewportFlashColor.a * flashScale);
        _activeViewportFlashColor = scaledFlash;
        _activeFlashDuration = Mathf.Max(0.001f, flashDur);
        _activeBulletFlashStrength = Mathf.Clamp01(bulletFlashStrength);
        _viewportFlashElapsed = (scaledFlash.a > 0.001f || _activeBulletFlashStrength > 0.001f) && flashDur > 0.001f ? 0f : -1f;

        if (_hasCachedViewportBasePos && bulletViewport != null && _viewportShakeElapsed >= 0f)
        {
            bulletViewport.anchoredPosition = _viewportBasePos + new Vector2(0f, signedPeakY * 0.85f);
        }

        if (viewportFlashImage != null)
        {
            if (_viewportFlashElapsed >= 0f && scaledFlash.a > 0.001f)
            {
                viewportFlashImage.enabled = true;
                viewportFlashImage.color = scaledFlash;
            }
            else
            {
                viewportFlashImage.color = new Color(1f, 1f, 1f, 0f);
                viewportFlashImage.enabled = false;
            }
        }

        if (_activeBulletFlashStrength > 0f && _viewportFlashElapsed >= 0f)
        {
            for (int i = 0; i < _activeBullets.Count; i++)
            {
                BulletSlot slot = _activeBullets[i];
                if (slot.image != null && slot.popDuration <= 0f)
                {
                    slot.image.color = Color.Lerp(slot.baseColor, flashColor, _activeBulletFlashStrength);
                }
            }
        }
    }

    private void ResetViewportFeedbackImmediate()
    {
        _viewportShakeElapsed = -1f;
        _viewportFlashElapsed = -1f;

        if (_hasCachedViewportBasePos && bulletViewport != null)
        {
            bulletViewport.anchoredPosition = _viewportBasePos;
        }

        if (viewportFlashImage != null)
        {
            viewportFlashImage.color = new Color(1f, 1f, 1f, 0f);
            viewportFlashImage.enabled = false;
        }

        for (int i = 0; i < _activeBullets.Count; i++)
        {
            BulletSlot slot = _activeBullets[i];
            if (slot.image != null && slot.popDuration <= 0f)
            {
                slot.image.color = slot.baseColor;
            }
        }
    }

    private void StepAnimation(float dt)
    {
        if (dt <= 0f) return;

        if (_viewportShakeElapsed >= 0f && bulletViewport != null)
        {
            _viewportShakeElapsed += dt;
            float shakeU = _activeShakeDuration > 0.001f ? _viewportShakeElapsed / _activeShakeDuration : 1f;
            if (shakeU >= 1f)
            {
                _viewportShakeElapsed = -1f;
                if (_hasCachedViewportBasePos)
                {
                    bulletViewport.anchoredPosition = _viewportBasePos;
                }
            }
            else
            {
                float offsetY;
                if (shakeU < 0.22f)
                {
                    offsetY = _activeShakePeakY * Mathf.Lerp(0.85f, 1f, shakeU / 0.22f);
                }
                else if (shakeU < 0.68f)
                {
                    float t = (shakeU - 0.22f) / 0.46f;
                    float s = t * t * (3f - 2f * t);
                    offsetY = Mathf.Lerp(_activeShakePeakY, -_activeShakePeakY * 0.22f, s);
                }
                else
                {
                    float t = (shakeU - 0.68f) / 0.32f;
                    float s = t * t * (3f - 2f * t);
                    offsetY = Mathf.Lerp(-_activeShakePeakY * 0.22f, 0f, s);
                }

                if (_hasCachedViewportBasePos)
                {
                    bulletViewport.anchoredPosition = _viewportBasePos + new Vector2(0f, offsetY);
                }
            }
        }

        bool viewportFlashActiveOrJustEnded = false;
        float globalBulletWhite = 0f;
        if (_viewportFlashElapsed >= 0f)
        {
            viewportFlashActiveOrJustEnded = true;
            _viewportFlashElapsed += dt;
            float flashU = _activeFlashDuration > 0.001f ? _viewportFlashElapsed / _activeFlashDuration : 1f;
            if (flashU >= 1f)
            {
                _viewportFlashElapsed = -1f;
                globalBulletWhite = 0f;
                if (viewportFlashImage != null)
                {
                    viewportFlashImage.color = new Color(1f, 1f, 1f, 0f);
                    viewportFlashImage.enabled = false;
                }
            }
            else
            {
                float intensity = Mathf.Pow(1f - Mathf.Clamp01(flashU), 2.2f);
                if (viewportFlashImage != null && _activeViewportFlashColor.a > 0.001f)
                {
                    viewportFlashImage.enabled = true;
                    Color c = _activeViewportFlashColor;
                    c.a *= intensity;
                    viewportFlashImage.color = c;
                }

                globalBulletWhite = intensity * _activeBulletFlashStrength;
            }
        }

        for (int i = _flashingBullets.Count - 1; i >= 0; i--)
        {
            FlashingBullet fx = _flashingBullets[i];
            fx.elapsed += dt;

            if (fx.elapsed < flashDuration)
            {
                float t = flashDuration > 0f ? Mathf.Clamp01(fx.elapsed / flashDuration) : 1f;
                float scale = Mathf.Lerp(flashScaleMultiplier, 1.05f, t);
                fx.slot.rect.localScale = Vector3.one * scale;
                fx.slot.image.color = fx.startColor;
            }
            else
            {
                float vanishElapsed = fx.elapsed - flashDuration;
                float t = vanishDuration > 0f ? Mathf.Clamp01(vanishElapsed / vanishDuration) : 1f;
                Color c = fx.startColor;
                c.a = (1f - t) * (1f - t);
                fx.slot.image.color = c;
                fx.slot.rect.anchoredPosition = new Vector2(fx.slot.currentX, Mathf.Lerp(0f, 6f, t));
                fx.slot.rect.localScale = new Vector3(
                    Mathf.Lerp(1.05f, 0f, t),
                    Mathf.Lerp(1.05f, 0.75f, t),
                    1f
                );

                if (t >= 1f)
                {
                    ReturnSlotToPool(fx.slot);
                    _flashingBullets.RemoveAt(i);
                }
            }
        }

        for (int i = 0; i < _activeBullets.Count; i++)
        {
            BulletSlot slot = _activeBullets[i];
            bool needsSlide = !Mathf.Approximately(slot.currentX, slot.targetX);
            bool needsPop = slot.popDuration > 0f;

            if (!needsSlide && !needsPop && !viewportFlashActiveOrJustEnded)
            {
                continue;
            }

            if (needsSlide)
            {
                slot.slideTimer += dt;
                if (slot.slideTimer < 0f)
                {
                    slot.currentX = slot.slideStartX;
                }
                else
                {
                    float activeSlideDuration = slot.slideActiveDuration > 0.001f ? slot.slideActiveDuration : slideDuration;
                    float u = activeSlideDuration > 0.001f ? Mathf.Clamp01(slot.slideTimer / activeSlideDuration) : 1f;
                    float smooth = u * u * (3f - 2f * u);
                    float quadOut = 1f - (1f - u) * (1f - u);
                    float eased = Mathf.Lerp(smooth, quadOut, 0.35f);
                    slot.currentX = Mathf.Lerp(slot.slideStartX, slot.targetX, eased);
                }
            }

            float currentY = 0f;
            float popScale = 1f;
            float bulletPopWhite = 0f;
            if (needsPop)
            {
                slot.popTimer += dt;
                if (slot.popTimer <= 0f)
                {
                    currentY = slot.popStartY;
                    popScale = slot.popStartScale;
                    bulletPopWhite = 1f;
                }
                else
                {
                    float p = Mathf.Clamp01(slot.popTimer / slot.popDuration);
                    float cubicOut = 1f - Mathf.Pow(1f - p, 3f);
                    currentY = Mathf.Lerp(slot.popStartY, 0f, cubicOut);
                    popScale = Mathf.Lerp(slot.popStartScale, 1f, cubicOut);
                    bulletPopWhite = Mathf.Pow(1f - p, 2.2f);

                    if (p >= 1f)
                    {
                        slot.popDuration = 0f;
                        slot.popTimer = 0f;
                        currentY = 0f;
                        popScale = 1f;
                        bulletPopWhite = 0f;
                    }
                }
            }

            slot.rect.anchoredPosition = new Vector2(slot.currentX, currentY);
            if (needsPop)
            {
                slot.rect.localScale = Vector3.one * popScale;
            }

            if (slot.image != null && (needsPop || viewportFlashActiveOrJustEnded))
            {
                float whiteBlend = Mathf.Max(globalBulletWhite, bulletPopWhite);
                slot.image.color = Color.Lerp(slot.baseColor, flashColor, whiteBlend);
            }
        }
    }
}
