using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 게이지바 상단에 남은 탄환을 세로 그래픽으로 표시하는 컴포넌트입니다.
/// 발사 시 가장 왼쪽 총알이 반짝인 뒤 사라지고, 오른쪽 총알들이 왼쪽으로 한 칸씩 부드럽게 이동합니다.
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
    [SerializeField] private float flashScaleMultiplier = 1.24f;
    [SerializeField] private float flashDuration = 0.065f;
    [SerializeField] private float vanishDuration = 0.055f;
    [SerializeField] private float slideDelay = 0.055f;
    [SerializeField] private float slideDuration = 0.11f;

    private readonly List<BulletSlot> _pool = new List<BulletSlot>();
    private readonly List<BulletSlot> _activeBullets = new List<BulletSlot>();
    private readonly List<FlashingBullet> _flashingBullets = new List<FlashingBullet>();
    private readonly List<int> _roundBuffer = new List<int>(64);

    private float _defaultBoxWidth = 430f;
    private int _lastTotalAmmo = -1;
    private int _lastWeaponId = -1;
    private bool _isSubscribedToShooter;

    private void Awake()
    {
        if (boxContainer == null)
        {
            boxContainer = transform as RectTransform;
        }

        if (boxContainer != null)
        {
            _defaultBoxWidth = boxContainer.sizeDelta.x;
        }

        RegisterExistingPreviewChildren();
    }

    private void OnEnable()
    {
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
        RebuildImmediate();
    }

    private void OnDisable()
    {
        if (visualConfig != null)
        {
            visualConfig.OnConfigChanged -= HandleConfigChanged;
        }

        UnsubscribeShooter();
    }

    public void SetShooter(Shooter newShooter)
    {
        if (shooter != newShooter)
        {
            UnsubscribeShooter();
            shooter = newShooter;
        }

        _lastWeaponId = shooter != null && shooter.CurrentAmmoData != null ? shooter.CurrentAmmoData.id : -1;
        _lastTotalAmmo = -1;

        if (isActiveAndEnabled)
        {
            SubscribeShooter();
        }

        RebuildImmediate();
    }

    public void RebuildImmediate()
    {
        SyncAmmo(allowFireAnimation: false);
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

    private void HandleConfigChanged()
    {
        RebuildImmediate();
    }

    private void HandleWeaponChanged(AmmoData ammoData)
    {
        SyncAmmo(allowFireAnimation: false);
    }

    private void HandleAmmoChanged(int currentAmmo, int maxAmmo)
    {
        SyncAmmo(allowFireAnimation: true);
    }

    private void HandleChamberListChanged(NetworkListEvent<AmmoGroup> changeEvent)
    {
        SyncAmmo(allowFireAnimation: true);
    }

    private void RegisterExistingPreviewChildren()
    {
        if (bulletViewport == null) return;

        for (int i = 0; i < bulletViewport.childCount; i++)
        {
            Transform child = bulletViewport.GetChild(i);
            Image img = child.GetComponent<Image>();
            if (img == null) continue;

            img.gameObject.SetActive(false);
            _pool.Add(new BulletSlot
            {
                image = img,
                rect = img.rectTransform,
                baseColor = img.color
            });
        }
    }

    private void CollectChamberRounds(List<int> buffer)
    {
        buffer.Clear();
        if (shooter == null) return;

        int limit = Mathf.Max(1, maxPooledBullets);

        // Shooter.PerformShoot() consumes from the end of chamberAmmoQueue (LIFO),
        // so reverse iteration puts the next-to-fire round at index 0 (leftmost).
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

        if (buffer.Count == 0 && shooter.CurrentAmmo > 0 && shooter.CurrentAmmoData != null)
        {
            int fallbackCount = Mathf.Min(shooter.CurrentAmmo, limit);
            int fallbackId = shooter.CurrentAmmoData.id;
            for (int i = 0; i < fallbackCount; i++)
            {
                buffer.Add(fallbackId);
            }
        }
    }

    private AmmoVisualConfig.AmmoVisualEntry ResolveStyle(int ammoId)
    {
        if (visualConfig != null)
        {
            return visualConfig.GetStyle(ammoId);
        }

        return null;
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

    private void SyncAmmo(bool allowFireAnimation)
    {
        if (bulletViewport == null) return;

        if (shooter == null)
        {
            ClearAllBullets();
            _lastTotalAmmo = -1;
            _lastWeaponId = -1;
            return;
        }

        CollectChamberRounds(_roundBuffer);

        int weaponId = shooter.CurrentAmmoData != null ? shooter.CurrentAmmoData.id : -1;
        int totalAmmo = shooter.CurrentAmmo;
        int primaryAmmoId = _roundBuffer.Count > 0 ? _roundBuffer[0] : weaponId;

        ApplyBoxWidth(primaryAmmoId);

        bool canAnimateFire = allowFireAnimation
            && _lastWeaponId >= 0
            && weaponId == _lastWeaponId
            && totalAmmo < _lastTotalAmmo
            && _activeBullets.Count > 0;

        if (canAnimateFire)
        {
            int shotsFired = Mathf.Min(_lastTotalAmmo - totalAmmo, _activeBullets.Count);
            for (int s = 0; s < shotsFired; s++)
            {
                BulletSlot popped = _activeBullets[0];
                _activeBullets.RemoveAt(0);
                StartFlash(popped);
            }

            float rightSpawnX = leftPadding;
            if (_activeBullets.Count > 0)
            {
                BulletSlot last = _activeBullets[_activeBullets.Count - 1];
                int lastRoundId = _roundBuffer.Count > 0 ? _roundBuffer[Mathf.Min(_activeBullets.Count - 1, _roundBuffer.Count - 1)] : primaryAmmoId;
                GetDimensions(lastRoundId, out float lw, out _, out float ls);
                rightSpawnX = last.currentX + lw + ls;
            }

            while (_activeBullets.Count > _roundBuffer.Count)
            {
                int removeIdx = _activeBullets.Count - 1;
                ReturnSlotToPool(_activeBullets[removeIdx]);
                _activeBullets.RemoveAt(removeIdx);
            }

            while (_activeBullets.Count < _roundBuffer.Count)
            {
                int roundIdx = _activeBullets.Count;
                BulletSlot added = RentSlot();
                ApplyStyle(added, _roundBuffer[roundIdx]);
                added.currentX = rightSpawnX;
                added.slideStartX = rightSpawnX;
                added.rect.anchoredPosition = new Vector2(rightSpawnX, 0f);
                GetDimensions(_roundBuffer[roundIdx], out float aw, out _, out float aspace);
                rightSpawnX += aw + aspace;
                _activeBullets.Add(added);
            }

            float cursorX = leftPadding;
            for (int i = 0; i < _activeBullets.Count; i++)
            {
                BulletSlot slot = _activeBullets[i];
                int ammoId = _roundBuffer[i];
                ApplyStyle(slot, ammoId);
                slot.slideStartX = slot.currentX;
                slot.targetX = cursorX;
                slot.slideTimer = -slideDelay;
                GetDimensions(ammoId, out float w, out _, out float spacing);
                cursorX += w + spacing;
            }
        }
        else
        {
            ClearFlashingBullets();

            while (_activeBullets.Count > _roundBuffer.Count)
            {
                int removeIdx = _activeBullets.Count - 1;
                ReturnSlotToPool(_activeBullets[removeIdx]);
                _activeBullets.RemoveAt(removeIdx);
            }

            while (_activeBullets.Count < _roundBuffer.Count)
            {
                _activeBullets.Add(RentSlot());
            }

            float cursorX = leftPadding;
            for (int i = 0; i < _activeBullets.Count; i++)
            {
                BulletSlot slot = _activeBullets[i];
                int ammoId = _roundBuffer[i];
                ApplyStyle(slot, ammoId);
                slot.currentX = cursorX;
                slot.slideStartX = cursorX;
                slot.targetX = cursorX;
                slot.slideTimer = slideDuration;
                slot.rect.anchoredPosition = new Vector2(cursorX, 0f);
                GetDimensions(ammoId, out float w, out _, out float spacing);
                cursorX += w + spacing;
            }
        }

        _lastTotalAmmo = totalAmmo;
        _lastWeaponId = weaponId;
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

    private void ApplyStyle(BulletSlot slot, int ammoId)
    {
        AmmoVisualConfig.AmmoVisualEntry style = ResolveStyle(ammoId);
        Sprite sprite = style != null && style.bulletSprite != null ? style.bulletSprite : fallbackBulletSprite;
        Color tint = style != null ? style.tintColor : new Color(0.96f, 0.78f, 0.42f, 1f);
        GetDimensions(ammoId, out float width, out float height, out _);

        slot.image.sprite = sprite;
        slot.image.enabled = sprite != null;
        slot.image.preserveAspect = false;
        slot.image.raycastTarget = false;
        slot.image.color = tint;
        slot.baseColor = tint;

        slot.rect.anchorMin = new Vector2(0f, 0.5f);
        slot.rect.anchorMax = new Vector2(0f, 0.5f);
        slot.rect.pivot = new Vector2(0f, 0.5f);
        slot.rect.localRotation = Quaternion.identity;
        slot.rect.localScale = Vector3.one;
        slot.rect.sizeDelta = new Vector2(width, height);
    }

    private void StartFlash(BulletSlot slot)
    {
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
            pooled.rect.SetAsLastSibling();
            pooled.rect.localScale = Vector3.one;
            pooled.image.gameObject.SetActive(true);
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
            baseColor = Color.white
        };
    }

    private void ReturnSlotToPool(BulletSlot slot)
    {
        if (slot == null || slot.image == null) return;
        slot.rect.localScale = Vector3.one;
        slot.image.color = slot.baseColor;
        slot.image.gameObject.SetActive(false);
        _pool.Add(slot);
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

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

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
                c.a = 1f - t;
                fx.slot.image.color = c;
                fx.slot.rect.localScale = new Vector3(
                    Mathf.Lerp(1.05f, 0.35f, t),
                    Mathf.Lerp(1.05f, 0.85f, t),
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
            if (Mathf.Approximately(slot.currentX, slot.targetX)) continue;

            slot.slideTimer += dt;
            if (slot.slideTimer < 0f)
            {
                slot.currentX = slot.slideStartX;
                slot.rect.anchoredPosition = new Vector2(slot.currentX, 0f);
                continue;
            }

            float u = slideDuration > 0.001f ? Mathf.Clamp01(slot.slideTimer / slideDuration) : 1f;
            float eased = 1f - Mathf.Pow(1f - u, 3f);
            slot.currentX = Mathf.Lerp(slot.slideStartX, slot.targetX, eased);
            slot.rect.anchoredPosition = new Vector2(slot.currentX, 0f);
        }
    }
}
