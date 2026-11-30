using System.Threading;
using UnityEngine;

namespace Scavenger.UI
{
    public enum CharacterMotionPreset
    {
        None = 0,
        Bounce = 1,
        Shake = 2,
        Nod = 3,
        Jump = 4,
        Tilt = 5
    }

    public enum CharacterEmoteType
    {
        None = 0,
        Exclamation = 1,
        Question = 2,
        Sweat = 3,
        Anger = 4,
        Heart = 5
    }

    /// <summary>
    /// 공용 2D 캐릭터 초상/스탠딩 뷰의 모션 프리셋을 재생합니다.
    /// </summary>
    public static class UICharacterMotion
    {
        public static async Awaitable PlayMotionPresetAsync(
            RectTransform animPivot,
            CharacterMotionPreset preset,
            float duration,
            CancellationToken ct)
        {
            if (animPivot == null || preset == CharacterMotionPreset.None) return;

            try
            {
                float dur = Mathf.Max(0.15f, duration);
                float elapsed = 0f;
                while (elapsed < dur)
                {
                    ct.ThrowIfCancellationRequested();
                    if (animPivot == null) return;
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / dur);

                    switch (preset)
                    {
                        case CharacterMotionPreset.Bounce:
                        {
                            float y = Mathf.Sin(t * Mathf.PI) * 28f;
                            animPivot.anchoredPosition = new Vector2(0f, y);
                            break;
                        }
                        case CharacterMotionPreset.Jump:
                        {
                            float y = Mathf.Sin(t * Mathf.PI) * 58f;
                            animPivot.anchoredPosition = new Vector2(0f, y);
                            break;
                        }
                        case CharacterMotionPreset.Nod:
                        {
                            float wave = Mathf.Sin(t * Mathf.PI * 2f);
                            float y = wave > 0f ? -wave * 18f : -Mathf.Abs(wave) * 10f;
                            animPivot.anchoredPosition = new Vector2(0f, y);
                            break;
                        }
                        case CharacterMotionPreset.Shake:
                        {
                            float damper = 1f - t;
                            float x = Mathf.Sin(t * Mathf.PI * 8f) * 20f * damper;
                            animPivot.anchoredPosition = new Vector2(x, 0f);
                            break;
                        }
                        case CharacterMotionPreset.Tilt:
                        {
                            float z = Mathf.Sin(t * Mathf.PI) * 5.5f;
                            animPivot.localRotation = Quaternion.Euler(0f, 0f, z);
                            break;
                        }
                    }

                    await Awaitable.NextFrameAsync(ct);
                }
            }
            finally
            {
                if (animPivot != null)
                {
                    animPivot.anchoredPosition = Vector2.zero;
                    animPivot.localRotation = Quaternion.identity;
                }
            }
        }
    }
}
