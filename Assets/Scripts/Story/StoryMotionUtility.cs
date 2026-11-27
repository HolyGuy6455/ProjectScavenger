using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.Story
{
    /// <summary>
    /// Lightweight Unity Awaitable tweening and character motion presets with cancellation-safe cleanup.
    /// </summary>
    public static class StoryMotionUtility
    {
        public static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
        }

        public static async Awaitable LerpAnchoredPositionAsync(
            RectTransform target,
            Vector2 to,
            float duration,
            CancellationToken ct)
        {
            if (target == null) return;
            try
            {
                if (duration > 0.001f)
                {
                    Vector2 from = target.anchoredPosition;
                    float elapsed = 0f;
                    while (elapsed < duration)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (target == null) return;
                        elapsed += Time.deltaTime;
                        target.anchoredPosition = Vector2.LerpUnclamped(from, to, EaseOutCubic(elapsed / duration));
                        await Awaitable.NextFrameAsync(ct);
                    }
                }
            }
            finally
            {
                if (target != null) target.anchoredPosition = to;
            }
        }

        public static async Awaitable LerpCanvasGroupAlphaAsync(
            CanvasGroup target,
            float to,
            float duration,
            CancellationToken ct)
        {
            if (target == null) return;
            try
            {
                if (duration > 0.001f)
                {
                    float from = target.alpha;
                    float elapsed = 0f;
                    while (elapsed < duration)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (target == null) return;
                        elapsed += Time.deltaTime;
                        target.alpha = Mathf.Lerp(from, to, EaseInOutCubic(elapsed / duration));
                        await Awaitable.NextFrameAsync(ct);
                    }
                }
            }
            finally
            {
                if (target != null) target.alpha = to;
            }
        }

        public static async Awaitable LerpImageColorAsync(
            Image target,
            Color to,
            float duration,
            CancellationToken ct)
        {
            if (target == null) return;
            try
            {
                if (duration > 0.001f)
                {
                    Color from = target.color;
                    float elapsed = 0f;
                    while (elapsed < duration)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (target == null) return;
                        elapsed += Time.deltaTime;
                        target.color = Color.Lerp(from, to, EaseInOutCubic(elapsed / duration));
                        await Awaitable.NextFrameAsync(ct);
                    }
                }
            }
            finally
            {
                if (target != null) target.color = to;
            }
        }

        public static async Awaitable ShakeRectTransformAsync(
            RectTransform target,
            Vector2 basePos,
            float duration,
            float strength,
            CancellationToken ct,
            float frequency = 28f)
        {
            if (target == null) return;
            try
            {
                float dur = Mathf.Max(0.05f, duration);
                float elapsed = 0f;
                while (elapsed < dur)
                {
                    ct.ThrowIfCancellationRequested();
                    if (target == null) return;
                    elapsed += Time.deltaTime;
                    float damper = 1f - Mathf.Clamp01(elapsed / dur);
                    float angle = elapsed * frequency;
                    Vector2 offset = new Vector2(Mathf.Sin(angle * 1.3f), Mathf.Cos(angle * 1.9f)) * (strength * damper);
                    target.anchoredPosition = basePos + offset;
                    await Awaitable.NextFrameAsync(ct);
                }
            }
            finally
            {
                if (target != null) target.anchoredPosition = basePos;
            }
        }

        public static async Awaitable PlayCharAnimPresetAsync(
            RectTransform animPivot,
            StoryCharAnimPreset preset,
            float duration,
            CancellationToken ct)
        {
            if (animPivot == null || preset == StoryCharAnimPreset.None) return;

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
                        case StoryCharAnimPreset.Bounce:
                        {
                            float y = Mathf.Sin(t * Mathf.PI) * 28f;
                            animPivot.anchoredPosition = new Vector2(0f, y);
                            break;
                        }
                        case StoryCharAnimPreset.Jump:
                        {
                            float y = Mathf.Sin(t * Mathf.PI) * 58f;
                            animPivot.anchoredPosition = new Vector2(0f, y);
                            break;
                        }
                        case StoryCharAnimPreset.Nod:
                        {
                            float wave = Mathf.Sin(t * Mathf.PI * 2f);
                            float y = wave > 0f ? -wave * 18f : -Mathf.Abs(wave) * 10f;
                            animPivot.anchoredPosition = new Vector2(0f, y);
                            break;
                        }
                        case StoryCharAnimPreset.Shake:
                        {
                            float damper = 1f - t;
                            float x = Mathf.Sin(t * Mathf.PI * 8f) * 20f * damper;
                            animPivot.anchoredPosition = new Vector2(x, 0f);
                            break;
                        }
                        case StoryCharAnimPreset.Tilt:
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
