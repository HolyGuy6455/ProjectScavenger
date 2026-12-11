using UnityEngine;

/// <summary>
/// 월드에 드랍된 FieldItem 바닥에 희귀도별 글로우와 희귀·전설 차등 반짝임 파티클을 표시합니다.
/// 일반(Common)이거나 드래그/비행 중일 때는 비활성화되어 추가 갱신 비용이 들지 않습니다.
/// </summary>
public class FieldItemRarityVisual : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject visualRoot;
    [SerializeField] private MeshRenderer groundGlowRenderer;
    [SerializeField] private ParticleSystem sparkleParticles;

    [Header("Pulse")]
    [SerializeField] private float pulseSpeed = 2.4f;
    [SerializeField] private float pulseScaleAmplitude = 0.05f;
    [SerializeField] private float pulseAlphaAmplitude = 0.12f;

    private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropId = Shader.PropertyToID("_Color");

    private bool _suppressed;
    private bool _hasAccent;
    private Color _baseGlowColor;
    private float _baseGlowScale;
    private float _sparkleRate;
    private float _pulsePhase;
    private MaterialPropertyBlock _glowPropBlock;

    private void Awake()
    {
        RefreshVisibility();
    }

    public void ApplyRarity(ItemRarity? rarity)
    {
        if (!rarity.HasValue || !ItemRarityPalette.TryGetBorderColor(rarity.Value, out Color accentColor))
        {
            _hasAccent = false;
            _sparkleRate = 0f;
            RefreshVisibility();
            return;
        }

        _hasAccent = true;
        GetTierVisualSettings(
            rarity.Value,
            out _baseGlowScale,
            out float glowAlpha,
            out _sparkleRate);

        _baseGlowColor = new Color(accentColor.r, accentColor.g, accentColor.b, glowAlpha);

        if (sparkleParticles != null)
        {
            var main = sparkleParticles.main;
            Color brightColor = Color.Lerp(accentColor, Color.white, 0.45f);
            main.startColor = new ParticleSystem.MinMaxGradient(accentColor, brightColor);

            var emission = sparkleParticles.emission;
            emission.rateOverTime = _sparkleRate;
        }

        ApplyStaticTransformsAndColors(1f, 1f);
        RefreshVisibility();
    }

    public void SetSuppressed(bool suppressed)
    {
        if (_suppressed == suppressed) return;
        _suppressed = suppressed;
        RefreshVisibility();
    }

    private void Update()
    {
        if (!_hasAccent || _suppressed) return;

        _pulsePhase += Time.deltaTime * pulseSpeed;
        float wave = Mathf.Sin(_pulsePhase);
        float scaleMul = 1f + wave * pulseScaleAmplitude;
        float alphaMul = 1f + wave * pulseAlphaAmplitude;
        ApplyStaticTransformsAndColors(scaleMul, alphaMul);
    }

    private void RefreshVisibility()
    {
        bool shouldShow = _hasAccent && !_suppressed;

        if (visualRoot != null && visualRoot.activeSelf != shouldShow)
        {
            visualRoot.SetActive(shouldShow);
        }

        enabled = shouldShow;

        if (sparkleParticles != null)
        {
            bool playParticles = shouldShow && _sparkleRate > 0f;
            if (sparkleParticles.gameObject.activeSelf != playParticles)
            {
                sparkleParticles.gameObject.SetActive(playParticles);
            }

            if (playParticles)
            {
                if (!sparkleParticles.isPlaying)
                {
                    sparkleParticles.Play();
                }
            }
            else if (sparkleParticles.isPlaying)
            {
                sparkleParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }

    private void ApplyStaticTransformsAndColors(float scaleMul, float alphaMul)
    {
        if (groundGlowRenderer != null)
        {
            float glowScale = _baseGlowScale * scaleMul;
            groundGlowRenderer.transform.localScale = new Vector3(glowScale, glowScale, 1f);

            if (_glowPropBlock == null)
            {
                _glowPropBlock = new MaterialPropertyBlock();
            }

            Color glowColor = _baseGlowColor;
            glowColor.a = Mathf.Clamp01(_baseGlowColor.a * alphaMul);

            groundGlowRenderer.GetPropertyBlock(_glowPropBlock);
            _glowPropBlock.SetColor(BaseColorPropId, glowColor);
            _glowPropBlock.SetColor(ColorPropId, glowColor);
            groundGlowRenderer.SetPropertyBlock(_glowPropBlock);
        }
    }

    private static void GetTierVisualSettings(
        ItemRarity rarity,
        out float glowScale,
        out float glowAlpha,
        out float sparkleRate)
    {
        switch (rarity)
        {
            case ItemRarity.Uncommon:
                glowScale = 1.15f;
                glowAlpha = 0.56f;
                sparkleRate = 0f;
                break;
            case ItemRarity.Rare:
                glowScale = 1.32f;
                glowAlpha = 0.68f;
                sparkleRate = 3.5f;
                break;
            case ItemRarity.Legendary:
                glowScale = 1.50f;
                glowAlpha = 0.80f;
                sparkleRate = 9.0f;
                break;
            default:
                glowScale = 1.0f;
                glowAlpha = 0f;
                sparkleRate = 0f;
                break;
        }
    }
}
