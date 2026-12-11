using System;
using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.UI
{
    public static class CharacterExpressionIds
    {
        public const string Default = "default";
        public const string Smile = "smile";
        public const string Angry = "angry";
        public const string Sad = "sad";
        public const string Surprised = "surprised";
        public const string Serious = "serious";
        public const string Blink = "blink";

        public static readonly string[] StandardIds =
        {
            Default,
            Smile,
            Angry,
            Sad,
            Surprised,
            Serious
        };

        public static string Normalize(string id)
        {
            return string.IsNullOrWhiteSpace(id) ? Default : id.Trim();
        }

        public static bool IsDefault(string id)
        {
            return string.IsNullOrWhiteSpace(id)
                || string.Equals(id.Trim(), Default, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Serializable]
    public class CharacterExpressionEntry
    {
        [Tooltip("표정 ID (예: smile, angry, smug, 101 등 자유로운 문자열/숫자)")]
        public string expressionId;

        [Tooltip("이 캐릭터 고유 표정이 어떤 표정인지 기록하는 메모")]
        [TextArea(1, 3)]
        public string memo;

        [Tooltip("얼굴 파츠 오버레이 스프라이트 (비워두면 spriteResourcePath 또는 자동 네이밍 경로 시도)")]
        public Sprite overlaySprite;

        [Tooltip("Resources 기준 오버레이 경로 (예: char/char_001_face_smile 또는 char/npc_shop_face_smile)")]
        public string spriteResourcePath;

        [Tooltip("켜면 캐릭터 기본 faceNormalizedRect 대신 아래 커스텀 영역을 사용합니다.")]
        public bool overrideFaceRect;

        public Rect customFaceNormalizedRect = new Rect(0f, 0f, 1f, 1f);
    }

    [Serializable]
    public class CharacterExpressionProfile
    {
        [Tooltip("고유 프로필 ID (플레이어블: char_001 / NPC: npc_shop 등 임의 문자열)")]
        public string profileId;

        [Tooltip("UI·에디터 표시용 이름 (커스텀 화자명이 비었을 때 폴백 이름으로도 사용)")]
        public string displayName;

        [Tooltip("캐릭터별 표정/연출 메모")]
        [TextArea(1, 3)]
        public string characterMemo;

        [Tooltip("기본 전신 스탠딩 스프라이트 (미지정 시 Resources/char/{profileId}_stand 폴백)")]
        public Sprite defaultStandSprite;

        [Tooltip("표정 오버레이 표시 시 기본 스탠딩 대신 깔 바디 베이스 스프라이트 (머리 제거본 등, 미지정 시 기본 스탠딩 유지)")]
        public Sprite expressionBaseStandSprite;

        [Tooltip("기본 스탠딩 이미지 기준 얼굴 오버레이 정규화 영역 (동일 캔버스 투명 PNG면 0,0,1,1 / 크롭 패치면 x,y,w,h 지정)")]
        public Rect faceNormalizedRect = new Rect(0f, 0f, 1f, 1f);

        [Header("Default Expression Blink")]
        [Tooltip("기본 표정(default)일 때 주기적으로 깜빡일 감은 눈 파츠 오버레이")]
        public Sprite blinkOverlaySprite;

        [Tooltip("Resources 기준 눈 감김 파츠 경로 (예: char/char_001_face_blink)")]
        public string blinkResourcePath;

        [Min(0.4f)] public float blinkIntervalMin = 2.6f;
        [Min(0.4f)] public float blinkIntervalMax = 5.2f;
        [Min(0.03f)] public float blinkCloseDuration = 0.11f;
        [Range(0f, 1f)] public float doubleBlinkChance = 0.22f;

        [Header("Expression Entries & Memos")]
        public List<CharacterExpressionEntry> expressions = new List<CharacterExpressionEntry>();
    }

    [CreateAssetMenu(fileName = "CharacterExpressionDatabase", menuName = "Scavenger/Character Expression Database")]
    public class CharacterExpressionDatabase : ScriptableObject
    {
        public const string ResourcePath = "Data/CharacterExpressionDatabase";
        private static CharacterExpressionDatabase _cachedInstance;

        public static CharacterExpressionDatabase Instance
        {
            get
            {
                if (_cachedInstance == null)
                {
                    _cachedInstance = Resources.Load<CharacterExpressionDatabase>(ResourcePath);
                }
                return _cachedInstance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cachedInstance = null;
        }

        public List<CharacterExpressionProfile> profiles = new List<CharacterExpressionProfile>();

        public static string ToPlayableProfileId(int charId)
        {
            return charId > 0 ? $"char_{charId:D3}" : string.Empty;
        }

        public static string NormalizeProfileId(string profileId)
        {
            return string.IsNullOrWhiteSpace(profileId) ? string.Empty : profileId.Trim();
        }

        public CharacterExpressionProfile GetProfile(int charId)
        {
            return GetProfile(ToPlayableProfileId(charId));
        }

        public CharacterExpressionProfile GetProfile(string profileId)
        {
            string normalized = NormalizeProfileId(profileId);
            if (string.IsNullOrEmpty(normalized) || profiles == null) return null;

            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                if (p != null && string.Equals(NormalizeProfileId(p.profileId), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }
            return null;
        }

        public Sprite ResolveDefaultStandSprite(int charId)
        {
            return ResolveDefaultStandSprite(ToPlayableProfileId(charId));
        }

        public Sprite ResolveDefaultStandSprite(string profileId)
        {
            string normalized = NormalizeProfileId(profileId);
            if (string.IsNullOrEmpty(normalized)) return null;

            var profile = GetProfile(normalized);
            if (profile != null && profile.defaultStandSprite != null)
            {
                return profile.defaultStandSprite;
            }

            return Resources.Load<Sprite>($"char/{normalized}_stand");
        }

        public Sprite ResolveExpressionBaseStandSprite(string profileId)
        {
            var profile = GetProfile(profileId);
            return profile != null ? profile.expressionBaseStandSprite : null;
        }

        public bool TryResolveExpression(int charId, string expressionId, out Sprite sprite, out Rect normalizedRect)
        {
            return TryResolveExpression(ToPlayableProfileId(charId), expressionId, out sprite, out normalizedRect);
        }

        public bool TryResolveExpression(string profileId, string expressionId, out Sprite sprite, out Rect normalizedRect)
        {
            sprite = null;
            normalizedRect = new Rect(0f, 0f, 1f, 1f);

            string normalizedExpr = CharacterExpressionIds.Normalize(expressionId);
            if (CharacterExpressionIds.IsDefault(normalizedExpr))
            {
                return false;
            }

            string normalizedProfile = NormalizeProfileId(profileId);
            var profile = GetProfile(normalizedProfile);
            if (profile != null)
            {
                normalizedRect = SanitizeRect(profile.faceNormalizedRect);
                var entry = FindEntry(profile, normalizedExpr);
                if (entry != null)
                {
                    if (entry.overrideFaceRect)
                    {
                        normalizedRect = SanitizeRect(entry.customFaceNormalizedRect);
                    }

                    sprite = entry.overlaySprite;
                    if (sprite == null && !string.IsNullOrWhiteSpace(entry.spriteResourcePath))
                    {
                        sprite = Resources.Load<Sprite>(entry.spriteResourcePath.Trim());
                    }
                }
            }

            if (sprite == null && !string.IsNullOrEmpty(normalizedProfile))
            {
                sprite = Resources.Load<Sprite>($"char/{normalizedProfile}_face_{normalizedExpr}");
                if (sprite == null)
                {
                    sprite = Resources.Load<Sprite>($"char/{normalizedProfile}_face_{normalizedExpr.ToLowerInvariant()}");
                }
            }

            return sprite != null;
        }

        public bool TryResolveBlink(
            int charId,
            out Sprite blinkSprite,
            out Rect normalizedRect,
            out float minInterval,
            out float maxInterval,
            out float closeDuration,
            out float doubleBlinkChance)
        {
            return TryResolveBlink(
                ToPlayableProfileId(charId),
                out blinkSprite,
                out normalizedRect,
                out minInterval,
                out maxInterval,
                out closeDuration,
                out doubleBlinkChance);
        }

        public bool TryResolveBlink(
            string profileId,
            out Sprite blinkSprite,
            out Rect normalizedRect,
            out float minInterval,
            out float maxInterval,
            out float closeDuration,
            out float doubleBlinkChance)
        {
            blinkSprite = null;
            normalizedRect = new Rect(0f, 0f, 1f, 1f);
            minInterval = 2.6f;
            maxInterval = 5.2f;
            closeDuration = 0.11f;
            doubleBlinkChance = 0.22f;

            string normalizedProfile = NormalizeProfileId(profileId);
            var profile = GetProfile(normalizedProfile);
            if (profile != null)
            {
                normalizedRect = SanitizeRect(profile.faceNormalizedRect);
                minInterval = Mathf.Max(0.4f, profile.blinkIntervalMin);
                maxInterval = Mathf.Max(minInterval, profile.blinkIntervalMax);
                closeDuration = Mathf.Max(0.03f, profile.blinkCloseDuration);
                doubleBlinkChance = Mathf.Clamp01(profile.doubleBlinkChance);

                blinkSprite = profile.blinkOverlaySprite;
                if (blinkSprite == null && !string.IsNullOrWhiteSpace(profile.blinkResourcePath))
                {
                    blinkSprite = Resources.Load<Sprite>(profile.blinkResourcePath.Trim());
                }
            }

            if (blinkSprite == null && !string.IsNullOrEmpty(normalizedProfile))
            {
                blinkSprite = Resources.Load<Sprite>($"char/{normalizedProfile}_face_{CharacterExpressionIds.Blink}");
            }

            return blinkSprite != null;
        }

        public bool TryGetMemo(int charId, string expressionId, out string memo)
        {
            return TryGetMemo(ToPlayableProfileId(charId), expressionId, out memo);
        }

        public bool TryGetMemo(string profileId, string expressionId, out string memo)
        {
            memo = string.Empty;
            string normalizedExpr = CharacterExpressionIds.Normalize(expressionId);

            var profile = GetProfile(profileId);
            if (profile != null)
            {
                var entry = FindEntry(profile, normalizedExpr);
                if (entry != null && !string.IsNullOrWhiteSpace(entry.memo))
                {
                    memo = entry.memo;
                    return true;
                }
            }

            if (CharacterExpressionIds.IsDefault(normalizedExpr))
            {
                memo = "기본 표정 (주기적 눈 깜빡임 적용)";
                return true;
            }

            return false;
        }

        private static CharacterExpressionEntry FindEntry(CharacterExpressionProfile profile, string normalizedId)
        {
            if (profile == null || profile.expressions == null) return null;
            for (int i = 0; i < profile.expressions.Count; i++)
            {
                var e = profile.expressions[i];
                if (e == null || string.IsNullOrWhiteSpace(e.expressionId)) continue;
                if (string.Equals(e.expressionId.Trim(), normalizedId, StringComparison.OrdinalIgnoreCase))
                {
                    return e;
                }
            }
            return null;
        }

        private static Rect SanitizeRect(Rect r)
        {
            if (r.width <= 0.001f || r.height <= 0.001f)
            {
                return new Rect(0f, 0f, 1f, 1f);
            }
            return r;
        }
    }
}
