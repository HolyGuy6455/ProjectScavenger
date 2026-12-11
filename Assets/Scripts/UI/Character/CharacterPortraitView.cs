using System;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 어느 UI 패널에서도 재사용 가능한 공용 캐릭터 스탠딩·얼굴 파츠 오버레이·눈 깜빡임·모션 뷰입니다.
    /// </summary>
    public class CharacterPortraitView : MonoBehaviour
    {
        [Header("Hierarchy References")]
        [SerializeField] private RectTransform animPivot;
        [SerializeField] private Image portraitImage;
        [SerializeField] private Image faceOverlayImage;
        [SerializeField] private GameObject emoteBadgeRoot;
        [SerializeField] private TMP_Text emoteText;

        [Header("Blink Options")]
        [SerializeField] private bool enableBlink = true;

        private CancellationTokenSource _motionCts;
        private CancellationTokenSource _blinkCts;
        private Rect _currentOverlayNormalizedRect = new Rect(0f, 0f, 1f, 1f);
        private string _currentExpression = CharacterExpressionIds.Default;
        private Color _currentTint = Color.white;
        private Sprite _baseStandSprite;
        private Sprite _expressionBaseStandSprite;

        public string ProfileId { get; private set; } = string.Empty;
        public string CurrentExpression => _currentExpression;
        public RectTransform AnimPivot => animPivot;
        public Image PortraitImage => portraitImage;
        public Image FaceOverlayImage => faceOverlayImage;

        private void OnEnable()
        {
            if (!string.IsNullOrEmpty(ProfileId) && CharacterExpressionIds.IsDefault(_currentExpression))
            {
                RestartBlinkIfNeeded();
            }
        }

        private void OnDisable()
        {
            CancelMotions();
            StopBlink();
        }

        private void OnDestroy()
        {
            CancelMotions();
            StopBlink();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (faceOverlayImage != null && faceOverlayImage.enabled)
            {
                ApplyFaceOverlayRect(_currentOverlayNormalizedRect);
            }
        }

        public void BindReferences(
            RectTransform pivot,
            Image portrait,
            Image faceOverlay,
            GameObject emoteRoot = null,
            TMP_Text emoteLabel = null)
        {
            animPivot = pivot;
            portraitImage = portrait;
            faceOverlayImage = faceOverlay;
            if (emoteRoot != null) emoteBadgeRoot = emoteRoot;
            if (emoteLabel != null) emoteText = emoteLabel;
            EnsureFaceOverlayImage();
        }

        public void SetCharacter(
            int charId,
            Sprite baseStandSprite = null,
            string expressionId = null,
            bool flipX = false)
        {
            SetPortrait(
                CharacterExpressionDatabase.ToPlayableProfileId(charId),
                baseStandSprite,
                expressionId,
                flipX);
        }

        public void SetPortrait(
            string profileId,
            Sprite baseStandSprite = null,
            string expressionId = null,
            bool flipX = false)
        {
            ProfileId = CharacterExpressionDatabase.NormalizeProfileId(profileId);

            var db = CharacterExpressionDatabase.Instance;
            Sprite defaultStand = (!string.IsNullOrEmpty(ProfileId) && db != null)
                ? db.ResolveDefaultStandSprite(ProfileId)
                : null;

            if (baseStandSprite == null)
            {
                baseStandSprite = defaultStand;
            }

            _baseStandSprite = baseStandSprite;
            _expressionBaseStandSprite = (!string.IsNullOrEmpty(ProfileId) && db != null && baseStandSprite != null && baseStandSprite == defaultStand)
                ? db.ResolveExpressionBaseStandSprite(ProfileId)
                : null;

            if (portraitImage != null)
            {
                portraitImage.sprite = baseStandSprite;
                portraitImage.enabled = baseStandSprite != null;
                portraitImage.preserveAspect = true;
                portraitImage.color = _currentTint;
                SetFlipX(flipX);
            }

            EnsureFaceOverlayImage();
            SetExpression(expressionId);
        }

        public void SetExpression(string expressionId)
        {
            _currentExpression = CharacterExpressionIds.Normalize(expressionId);
            StopBlink();

            EnsureFaceOverlayImage();
            if (faceOverlayImage == null) return;

            if (CharacterExpressionIds.IsDefault(_currentExpression))
            {
                HideFaceOverlay();
                RestartBlinkIfNeeded();
                return;
            }

            var db = CharacterExpressionDatabase.Instance;
            if (db != null && !string.IsNullOrEmpty(ProfileId)
                && db.TryResolveExpression(ProfileId, _currentExpression, out Sprite overlaySprite, out Rect normalizedRect))
            {
                ApplyFaceOverlaySprite(overlaySprite, normalizedRect);
            }
            else
            {
                HideFaceOverlay();
            }
        }

        public void SetTint(Color color)
        {
            _currentTint = color;
            if (portraitImage != null) portraitImage.color = color;
            if (faceOverlayImage != null) faceOverlayImage.color = color;
        }

        public void SetFlipX(bool flipX)
        {
            if (portraitImage == null) return;
            portraitImage.rectTransform.localScale = new Vector3(flipX ? -1f : 1f, 1f, 1f);
        }

        public void SetEmote(CharacterEmoteType emote)
        {
            if (emoteBadgeRoot == null || emoteText == null) return;

            string symbol = emote switch
            {
                CharacterEmoteType.Exclamation => "!",
                CharacterEmoteType.Question => "?",
                CharacterEmoteType.Sweat => ";;",
                CharacterEmoteType.Anger => "#",
                CharacterEmoteType.Heart => "♥",
                _ => string.Empty
            };

            bool active = !string.IsNullOrEmpty(symbol);
            emoteBadgeRoot.SetActive(active);
            if (active) emoteText.text = symbol;
        }

        public void PlayMotion(CharacterMotionPreset preset, float duration = 0.35f)
        {
            if (preset == CharacterMotionPreset.None || !Application.isPlaying || !isActiveAndEnabled) return;
            RunMotionFireAndForgetAsync(preset, duration);
        }

        public async Awaitable PlayMotionAsync(
            CharacterMotionPreset preset,
            float duration,
            CancellationToken externalCt = default)
        {
            if (animPivot == null || preset == CharacterMotionPreset.None) return;

            CancelAndDisposeCts(ref _motionCts);
            _motionCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt, destroyCancellationToken);
            await UICharacterMotion.PlayMotionPresetAsync(animPivot, preset, duration, _motionCts.Token);
        }

        public void CancelMotions()
        {
            CancelAndDisposeCts(ref _motionCts);
            if (animPivot != null)
            {
                animPivot.anchoredPosition = Vector2.zero;
                animPivot.localRotation = Quaternion.identity;
            }
        }

        public void StopBlink()
        {
            CancelAndDisposeCts(ref _blinkCts);
            if (CharacterExpressionIds.IsDefault(_currentExpression))
            {
                HideFaceOverlay();
            }
        }

        private async void RunMotionFireAndForgetAsync(CharacterMotionPreset preset, float duration)
        {
            try
            {
                await PlayMotionAsync(preset, duration, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void RestartBlinkIfNeeded()
        {
            StopBlink();

            if (!Application.isPlaying || !isActiveAndEnabled || !enableBlink) return;
            if (string.IsNullOrEmpty(ProfileId) || !CharacterExpressionIds.IsDefault(_currentExpression)) return;

            var db = CharacterExpressionDatabase.Instance;
            if (db == null || !db.TryResolveBlink(
                ProfileId,
                out Sprite blinkSprite,
                out Rect normalizedRect,
                out float minInterval,
                out float maxInterval,
                out float closeDuration,
                out float doubleBlinkChance))
            {
                return;
            }

            _blinkCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunBlinkLoopAsync(blinkSprite, normalizedRect, minInterval, maxInterval, closeDuration, doubleBlinkChance, _blinkCts.Token);
        }

        private async void RunBlinkLoopAsync(
            Sprite blinkSprite,
            Rect normalizedRect,
            float minInterval,
            float maxInterval,
            float closeDuration,
            float doubleBlinkChance,
            CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested && this != null && isActiveAndEnabled && CharacterExpressionIds.IsDefault(_currentExpression))
                {
                    float waitSec = UnityEngine.Random.Range(minInterval, maxInterval);
                    await Awaitable.WaitForSecondsAsync(waitSec, ct);

                    if (ct.IsCancellationRequested || this == null || !CharacterExpressionIds.IsDefault(_currentExpression))
                        break;

                    ApplyFaceOverlaySprite(blinkSprite, normalizedRect);
                    await Awaitable.WaitForSecondsAsync(closeDuration, ct);
                    HideFaceOverlay();

                    if (doubleBlinkChance > 0f && UnityEngine.Random.value < doubleBlinkChance)
                    {
                        await Awaitable.WaitForSecondsAsync(0.09f, ct);
                        if (ct.IsCancellationRequested || this == null || !CharacterExpressionIds.IsDefault(_currentExpression))
                            break;

                        ApplyFaceOverlaySprite(blinkSprite, normalizedRect);
                        await Awaitable.WaitForSecondsAsync(closeDuration * 0.85f, ct);
                        HideFaceOverlay();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            finally
            {
                if (this != null && CharacterExpressionIds.IsDefault(_currentExpression))
                {
                    HideFaceOverlay();
                }
            }
        }

        private void EnsureFaceOverlayImage()
        {
            if (faceOverlayImage != null || portraitImage == null) return;

            Transform existing = portraitImage.transform.Find("FaceOverlay");
            if (existing != null)
            {
                faceOverlayImage = existing.GetComponent<Image>();
            }

            if (faceOverlayImage == null)
            {
                var go = new GameObject("FaceOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(portraitImage.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                faceOverlayImage = go.GetComponent<Image>();
                faceOverlayImage.raycastTarget = false;
                faceOverlayImage.preserveAspect = false;
                faceOverlayImage.enabled = false;
            }
        }

        private void ApplyFaceOverlaySprite(Sprite sprite, Rect normalizedRect)
        {
            EnsureFaceOverlayImage();
            if (faceOverlayImage == null) return;

            if (portraitImage != null && sprite != null && _expressionBaseStandSprite != null)
            {
                portraitImage.sprite = _expressionBaseStandSprite;
            }

            _currentOverlayNormalizedRect = normalizedRect;
            ApplyFaceOverlayRect(normalizedRect);
            faceOverlayImage.sprite = sprite;
            faceOverlayImage.color = _currentTint;
            faceOverlayImage.preserveAspect = false;
            faceOverlayImage.enabled = sprite != null;
        }

        private void HideFaceOverlay()
        {
            if (faceOverlayImage != null)
            {
                faceOverlayImage.sprite = null;
                faceOverlayImage.enabled = false;
            }

            if (portraitImage != null && _baseStandSprite != null && portraitImage.sprite != _baseStandSprite)
            {
                portraitImage.sprite = _baseStandSprite;
            }
        }

        private void ApplyFaceOverlayRect(Rect normalizedRect)
        {
            if (faceOverlayImage == null) return;
            RectTransform overlayRt = faceOverlayImage.rectTransform;

            if (portraitImage == null || portraitImage.sprite == null)
            {
                overlayRt.anchorMin = new Vector2(normalizedRect.xMin, normalizedRect.yMin);
                overlayRt.anchorMax = new Vector2(normalizedRect.xMax, normalizedRect.yMax);
                overlayRt.offsetMin = Vector2.zero;
                overlayRt.offsetMax = Vector2.zero;
                return;
            }

            Rect containerRect = portraitImage.rectTransform.rect;
            if (containerRect.width <= 0.001f || containerRect.height <= 0.001f)
            {
                overlayRt.anchorMin = new Vector2(normalizedRect.xMin, normalizedRect.yMin);
                overlayRt.anchorMax = new Vector2(normalizedRect.xMax, normalizedRect.yMax);
                overlayRt.offsetMin = Vector2.zero;
                overlayRt.offsetMax = Vector2.zero;
                return;
            }

            Rect spriteRect = portraitImage.sprite.rect;
            float spriteAspect = spriteRect.width / Mathf.Max(1f, spriteRect.height);
            float containerAspect = containerRect.width / containerRect.height;

            float normDrawnW;
            float normDrawnH;
            if (spriteAspect > containerAspect)
            {
                normDrawnW = 1f;
                normDrawnH = (containerRect.width / spriteAspect) / containerRect.height;
            }
            else
            {
                normDrawnH = 1f;
                normDrawnW = (containerRect.height * spriteAspect) / containerRect.width;
            }

            Vector2 pivot = portraitImage.rectTransform.pivot;
            float drawnXMin = (1f - normDrawnW) * pivot.x;
            float drawnYMin = (1f - normDrawnH) * pivot.y;

            overlayRt.anchorMin = new Vector2(
                drawnXMin + normDrawnW * normalizedRect.xMin,
                drawnYMin + normDrawnH * normalizedRect.yMin);
            overlayRt.anchorMax = new Vector2(
                drawnXMin + normDrawnW * normalizedRect.xMax,
                drawnYMin + normDrawnH * normalizedRect.yMax);
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
        }

        private static void CancelAndDisposeCts(ref CancellationTokenSource cts)
        {
            var old = cts;
            cts = null;
            if (old == null) return;
            old.Cancel();
            old.Dispose();
        }
    }
}
