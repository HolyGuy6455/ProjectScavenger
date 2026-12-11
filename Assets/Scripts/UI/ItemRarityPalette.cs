using UnityEngine;
using UnityEngine.UI;
using UnityFigmaBridge.Runtime.UI;

/// <summary>
/// FigmaImage 기반 UI 프레임의 원본 색상/테두리 두께를 보관하는 백업 구조체입니다.
/// </summary>
public struct FigmaFrameVisualBackup
{
    public bool Captured;
    public Color StrokeColor;
    public Color FillColor;
    public float StrokeWidth;

    public void CaptureIfNeeded(FigmaImage frame)
    {
        if (Captured || frame == null) return;

        StrokeColor = frame.StrokeColor;
        FillColor = frame.FillColor;
        StrokeWidth = frame.StrokeWidth;
        Captured = true;
    }
}

/// <summary>
/// 일반 UnityEngine.UI.Image 기반 테두리·배경 프레임의 원본 색상을 보관하는 백업 구조체입니다.
/// </summary>
public struct ImageFrameVisualBackup
{
    public bool Captured;
    public Color BorderColor;
    public Color BackgroundColor;

    public void CaptureIfNeeded(Image borderImage, Image backgroundImage)
    {
        if (Captured) return;

        if (borderImage != null) BorderColor = borderImage.color;
        if (backgroundImage != null) BackgroundColor = backgroundImage.color;
        Captured = borderImage != null || backgroundImage != null;
    }
}

/// <summary>
/// 아이템 희귀도별 UI 테두리·배경 틴트 색상을 중앙에서 관리합니다.
/// 일반(Common)은 강조 색상을 적용하지 않고 원본 스타일을 유지합니다.
/// </summary>
public static class ItemRarityPalette
{
    public const float DefaultFillTintStrength = 0.20f;
    public const float DefaultAccentedStrokeWidth = 2.0f;

    private static readonly Color UncommonBorderColor = new Color(0.29f, 0.62f, 1.00f, 0.92f);
    private static readonly Color UncommonTintColor = new Color(0.22f, 0.52f, 0.95f, 1f);

    private static readonly Color RareBorderColor = new Color(0.71f, 0.44f, 1.00f, 0.94f);
    private static readonly Color RareTintColor = new Color(0.62f, 0.34f, 0.95f, 1f);

    private static readonly Color LegendaryBorderColor = new Color(1.00f, 0.80f, 0.24f, 0.96f);
    private static readonly Color LegendaryTintColor = new Color(0.98f, 0.75f, 0.18f, 1f);

    public static bool HasAccent(ItemRarity rarity)
    {
        return rarity != ItemRarity.Common;
    }

    public static bool TryGetBorderColor(ItemRarity rarity, out Color color)
    {
        switch (rarity)
        {
            case ItemRarity.Uncommon:
                color = UncommonBorderColor;
                return true;
            case ItemRarity.Rare:
                color = RareBorderColor;
                return true;
            case ItemRarity.Legendary:
                color = LegendaryBorderColor;
                return true;
            default:
                color = default;
                return false;
        }
    }

    public static Color GetTintedFillColor(ItemRarity rarity, Color baseFillColor, float tintStrength = DefaultFillTintStrength)
    {
        if (!TryGetTintColor(rarity, out Color tintColor))
        {
            return baseFillColor;
        }

        Color blended = Color.Lerp(baseFillColor, tintColor, Mathf.Clamp01(tintStrength));
        blended.a = baseFillColor.a;
        return blended;
    }

    public static bool TryGetItemRarity(int itemId, out ItemRarity rarity)
    {
        if (itemId <= 0 || DataManager.Instance == null)
        {
            rarity = ItemRarity.Common;
            return false;
        }

        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
        if (data == null)
        {
            rarity = ItemRarity.Common;
            return false;
        }

        rarity = data.Rarity;
        return true;
    }

    public static void ApplyToFigmaFrame(
        FigmaImage frame,
        ref FigmaFrameVisualBackup backup,
        ItemRarity? rarity,
        float accentedStrokeWidth = DefaultAccentedStrokeWidth,
        float fillTintStrength = DefaultFillTintStrength)
    {
        if (frame == null) return;

        backup.CaptureIfNeeded(frame);

        if (!rarity.HasValue || !TryGetBorderColor(rarity.Value, out Color borderColor))
        {
            frame.StrokeColor = backup.StrokeColor;
            frame.FillColor = backup.FillColor;
            frame.StrokeWidth = backup.StrokeWidth;
            return;
        }

        frame.StrokeColor = borderColor;
        frame.FillColor = GetTintedFillColor(rarity.Value, backup.FillColor, fillTintStrength);
        frame.StrokeWidth = Mathf.Max(backup.StrokeWidth, accentedStrokeWidth);
    }

    public static void ApplyToImageFrame(
        Image borderImage,
        Image backgroundImage,
        ref ImageFrameVisualBackup backup,
        ItemRarity? rarity,
        float fillTintStrength = DefaultFillTintStrength)
    {
        if (borderImage == null && backgroundImage == null) return;

        backup.CaptureIfNeeded(borderImage, backgroundImage);

        if (!rarity.HasValue || !TryGetBorderColor(rarity.Value, out Color borderColor))
        {
            if (borderImage != null) borderImage.color = backup.BorderColor;
            if (backgroundImage != null) backgroundImage.color = backup.BackgroundColor;
            return;
        }

        if (borderImage != null) borderImage.color = borderColor;
        if (backgroundImage != null) backgroundImage.color = GetTintedFillColor(rarity.Value, backup.BackgroundColor, fillTintStrength);
    }

    private static bool TryGetTintColor(ItemRarity rarity, out Color color)
    {
        switch (rarity)
        {
            case ItemRarity.Uncommon:
                color = UncommonTintColor;
                return true;
            case ItemRarity.Rare:
                color = RareTintColor;
                return true;
            case ItemRarity.Legendary:
                color = LegendaryTintColor;
                return true;
            default:
                color = default;
                return false;
        }
    }
}
