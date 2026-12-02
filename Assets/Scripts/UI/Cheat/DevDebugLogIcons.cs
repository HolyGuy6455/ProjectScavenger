#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Scavenger.UI
{
    public enum DevDebugLogIconKind
    {
        Spinner,
        Check,
        Cross,
        Speaker,
        Info
    }

    /// <summary>
    /// 디버그 로그 스트립에 표시할 32x32 프로시저럴 아이콘 스프라이트를 생성/캐시합니다.
    /// </summary>
    internal static class DevDebugLogIcons
    {
        private const int IconSize = 32;
        private static readonly Sprite[] Cache = new Sprite[5];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            for (int i = 0; i < Cache.Length; i++)
            {
                Sprite sprite = Cache[i];
                Cache[i] = null;
                if (sprite == null) continue;
                Texture2D tex = sprite.texture;
                Object.DestroyImmediate(sprite);
                if (tex != null) Object.DestroyImmediate(tex);
            }
        }

        public static Sprite Get(DevDebugLogIconKind kind)
        {
            int index = (int)kind;
            if (index < 0 || index >= Cache.Length) index = (int)DevDebugLogIconKind.Info;
            if (Cache[index] != null) return Cache[index];

            Texture2D tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false)
            {
                name = $"DevDebugLogIcon_{kind}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32[] pixels = new Color32[IconSize * IconSize];
            for (int y = 0; y < IconSize; y++)
            {
                for (int x = 0; x < IconSize; x++)
                {
                    float alpha = SampleAlpha(kind, x + 0.5f, y + 0.5f);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[y * IconSize + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, IconSize, IconSize), new Vector2(0.5f, 0.5f), 32f);
            sprite.name = $"DevDebugLogSprite_{kind}";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[index] = sprite;
            return sprite;
        }

        private static float SampleAlpha(DevDebugLogIconKind kind, float x, float y)
        {
            switch (kind)
            {
                case DevDebugLogIconKind.Spinner: return SampleSpinner(x, y);
                case DevDebugLogIconKind.Check: return SampleCheck(x, y);
                case DevDebugLogIconKind.Cross: return SampleCross(x, y);
                case DevDebugLogIconKind.Speaker: return SampleSpeaker(x, y);
                default: return SampleInfo(x, y);
            }
        }

        private static float SampleSpinner(float x, float y)
        {
            float dx = x - 16f;
            float dy = y - 16f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float ringAlpha = SmoothStep(7.5f, 8.7f, r) * (1f - SmoothStep(11.8f, 13.0f, r));
            if (ringAlpha <= 0f) return 0f;

            // 270도 원호(90도 빈 틈)를 남겨 회전이 뚜렷하게 보이도록 구성
            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            if (angle < 0f) angle += 360f;
            float gapAlpha = angle <= 270f ? 1f : 0f;
            return ringAlpha * gapAlpha;
        }

        private static float SampleCheck(float x, float y)
        {
            float d1 = DistanceToSegment(x, y, 7f, 15.5f, 13f, 9.5f);
            float d2 = DistanceToSegment(x, y, 13f, 9.5f, 25f, 22.5f);
            return CoverageFromDistance(Mathf.Min(d1, d2), 2.1f);
        }

        private static float SampleCross(float x, float y)
        {
            float d1 = DistanceToSegment(x, y, 9f, 9f, 23f, 23f);
            float d2 = DistanceToSegment(x, y, 9f, 23f, 23f, 9f);
            return CoverageFromDistance(Mathf.Min(d1, d2), 2.1f);
        }

        private static float SampleSpeaker(float x, float y)
        {
            float bodyAlpha = 0f;
            if (x >= 6f && x <= 11.5f && y >= 11.5f && y <= 20.5f)
            {
                bodyAlpha = 1f;
            }
            else if (x > 11.5f && x <= 17.5f)
            {
                float t = (x - 11.5f) / 6f;
                float halfH = Mathf.Lerp(4.5f, 10.5f, t);
                float dist = Mathf.Abs(y - 16f) - halfH;
                bodyAlpha = Mathf.Clamp01(0.8f - dist);
            }

            float dx = x - 16.5f;
            float dy = y - 16f;
            float waveAlpha = 0f;
            if (dx >= 1.5f && Mathf.Abs(dy) <= dx * 1.15f)
            {
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float w1 = 1f - SmoothStep(1.2f, 2.2f, Mathf.Abs(r - 5.5f));
                float w2 = 1f - SmoothStep(1.2f, 2.2f, Mathf.Abs(r - 9.2f));
                waveAlpha = Mathf.Max(w1, w2);
            }

            return Mathf.Max(bodyAlpha, waveAlpha);
        }

        private static float SampleInfo(float x, float y)
        {
            float dx = x - 16f;
            float dy = y - 16f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            return CoverageFromDistance(r, 8.5f);
        }

        private static float DistanceToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float abx = bx - ax;
            float aby = by - ay;
            float lenSq = abx * abx + aby * aby;
            float t = lenSq > 0.0001f
                ? Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby) / lenSq)
                : 0f;
            float cx = ax + abx * t;
            float cy = ay + aby * t;
            float dx = px - cx;
            float dy = py - cy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static float CoverageFromDistance(float dist, float radius)
        {
            return 1f - SmoothStep(radius - 0.8f, radius + 0.8f, dist);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
#endif
