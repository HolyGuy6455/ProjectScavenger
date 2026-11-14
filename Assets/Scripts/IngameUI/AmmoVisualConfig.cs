using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 탄약 ID(ammoId)별 세로 총알 스프라이트, 크기, 간격, 색상 및 선택적 박스 너비를 정의하는 설정 에셋입니다.
/// 플레이 모드 중 인스펙터에서 수정하면 AmmoStripUI에 실시간 반영됩니다.
/// </summary>
[CreateAssetMenu(fileName = "AmmoVisualConfig", menuName = "Scavenger/UI/Ammo Visual Config")]
public class AmmoVisualConfig : ScriptableObject
{
    [Serializable]
    public class AmmoVisualEntry
    {
        public int ammoId;
        public string label;
        public Sprite bulletSprite;
        public Color tintColor = new Color(0.96f, 0.78f, 0.42f, 1f);
        [Min(2f)] public float bulletWidth = 10f;
        [Min(6f)] public float bulletHeight = 32f;
        public float spacing = 4f;
        [Tooltip("0 이하면 기본 박스 폭을 유지하고, 양수이면 이 총기 장착 시 탄창 박스 폭을 덮어씁니다.")]
        public float boxWidthOverride = 0f;
    }

    [SerializeField]
    private AmmoVisualEntry defaultStyle = new AmmoVisualEntry
    {
        ammoId = 0,
        label = "Default",
        tintColor = new Color(0.96f, 0.78f, 0.42f, 1f),
        bulletWidth = 10f,
        bulletHeight = 32f,
        spacing = 4f,
        boxWidthOverride = 0f
    };

    [SerializeField]
    private List<AmmoVisualEntry> entries = new List<AmmoVisualEntry>();

    public event Action OnConfigChanged;

    public AmmoVisualEntry GetStyle(int ammoId)
    {
        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                AmmoVisualEntry entry = entries[i];
                if (entry != null && entry.ammoId == ammoId)
                {
                    return entry;
                }
            }
        }

        if (defaultStyle == null)
        {
            defaultStyle = new AmmoVisualEntry
            {
                ammoId = 0,
                label = "Default",
                tintColor = new Color(0.96f, 0.78f, 0.42f, 1f),
                bulletWidth = 10f,
                bulletHeight = 32f,
                spacing = 4f,
                boxWidthOverride = 0f
            };
        }

        return defaultStyle;
    }

    public void SetEntries(AmmoVisualEntry fallback, List<AmmoVisualEntry> list)
    {
        if (fallback != null)
        {
            defaultStyle = fallback;
        }

        entries = list ?? new List<AmmoVisualEntry>();
        OnConfigChanged?.Invoke();
    }

    private void OnValidate()
    {
        OnConfigChanged?.Invoke();
    }
}
