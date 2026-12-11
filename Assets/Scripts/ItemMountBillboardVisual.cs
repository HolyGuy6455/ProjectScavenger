using UnityEngine;

/// <summary>
/// ItemMount 소켓 하위에서 소비 아이템 스프라이트를 카메라 정면 빌보드로 표시합니다.
/// </summary>
public sealed class ItemMountBillboardVisual : MonoBehaviour
{
    private const string BillboardObjectName = "ItemMountSprite";
    private const int DefaultSortingOrder = 10;

    private GameObject _spriteRoot;
    private SpriteRenderer _spriteRenderer;

    public void Show(Transform itemMount, Sprite sprite, float targetWorldSize = 0.42f)
    {
        if (itemMount == null || sprite == null)
        {
            Hide();
            return;
        }

        EnsureSpriteRenderer();
        _spriteRoot.transform.SetParent(itemMount, false);
        _spriteRoot.transform.localPosition = Vector3.zero;
        _spriteRoot.transform.localRotation = Quaternion.identity;

        Vector2 spriteSize = sprite.bounds.size;
        float maxDimension = Mathf.Max(spriteSize.x, spriteSize.y);
        float desiredScale = maxDimension > 0.0001f ? targetWorldSize / maxDimension : 1f;

        Vector3 parentLossy = itemMount.lossyScale;
        float sx = Mathf.Abs(parentLossy.x) > 0.0001f ? Mathf.Abs(parentLossy.x) : 1f;
        float sy = Mathf.Abs(parentLossy.y) > 0.0001f ? Mathf.Abs(parentLossy.y) : 1f;
        float sz = Mathf.Abs(parentLossy.z) > 0.0001f ? Mathf.Abs(parentLossy.z) : 1f;
        _spriteRoot.transform.localScale = new Vector3(desiredScale / sx, desiredScale / sy, desiredScale / sz);

        _spriteRenderer.sprite = sprite;
        _spriteRoot.SetActive(true);
        UpdateBillboardRotation();
    }

    public void Hide()
    {
        if (_spriteRenderer != null)
        {
            _spriteRenderer.sprite = null;
        }
        if (_spriteRoot != null)
        {
            _spriteRoot.SetActive(false);
            if (_spriteRoot.transform.parent != transform)
            {
                _spriteRoot.transform.SetParent(transform, false);
            }
        }
    }

    private void LateUpdate()
    {
        if (_spriteRoot == null || !_spriteRoot.activeSelf) return;
        UpdateBillboardRotation();
    }

    private void UpdateBillboardRotation()
    {
        Camera cam = Camera.main;
        if (cam != null && _spriteRoot != null)
        {
            _spriteRoot.transform.rotation = cam.transform.rotation;
        }
    }

    private void EnsureSpriteRenderer()
    {
        if (_spriteRoot == null)
        {
            _spriteRoot = new GameObject(BillboardObjectName);
            _spriteRoot.transform.SetParent(transform, false);
            _spriteRenderer = _spriteRoot.AddComponent<SpriteRenderer>();
            _spriteRenderer.sortingOrder = DefaultSortingOrder;
            _spriteRoot.SetActive(false);
        }
        else if (_spriteRenderer == null)
        {
            _spriteRenderer = _spriteRoot.GetComponent<SpriteRenderer>() ?? _spriteRoot.AddComponent<SpriteRenderer>();
            _spriteRenderer.sortingOrder = DefaultSortingOrder;
        }
    }

    private void OnDestroy()
    {
        if (_spriteRoot != null)
        {
            Destroy(_spriteRoot);
            _spriteRoot = null;
            _spriteRenderer = null;
        }
    }
}
