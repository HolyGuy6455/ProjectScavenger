using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Scavenger.Environment;

namespace Scavenger.UI
{
    public class ExtractionUI : MonoBehaviour
    {
        [Header("UI References")]
        public GameObject exitProgressBarGroup;
        public Image progressBarFill;
        public TextMeshProUGUI exitText;

        private ExtractionZone currentZone;
        private int _lastWaitInZone = -1;
        private int _lastWaitRequired = -1;
        private LanguageCode _lastWaitLanguage = (LanguageCode)(-1);

        private void Start()
        {
            if (exitProgressBarGroup != null)
            {
                exitProgressBarGroup.SetActive(false);
            }
            
            if (Manager.GameFlowManager.Instance != null)
            {
                Manager.GameFlowManager.Instance.OnExtractionStateChanged += HandleExtractionStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (Manager.GameFlowManager.Instance != null)
            {
                Manager.GameFlowManager.Instance.OnExtractionStateChanged -= HandleExtractionStateChanged;
            }
        }

        private void HandleExtractionStateChanged(ExtractionZone zone, bool isExtracting)
        {
            if (isExtracting)
            {
                currentZone = zone;
            }
            else if (currentZone == zone)
            {
                currentZone = null;
            }
        }

        private ExtractionZone FindActiveExtractingZone()
        {
            if (currentZone != null && currentZone.IsExtracting)
                return currentZone;

            var zones = ExtractionZone.Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i] != null && zones[i].IsExtracting)
                    return zones[i];
            }
            return null;
        }

        private static ExtractionZone FindWaitingZone()
        {
            ExtractionZone best = null;
            var zones = ExtractionZone.Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                var zone = zones[i];
                if (zone == null || !zone.IsWaitingForPlayers) continue;
                if (best == null || zone.PlayersInZoneCount > best.PlayersInZoneCount)
                    best = zone;
            }
            return best;
        }

        private void Update()
        {
            if (Manager.GameFlowManager.Instance != null
                && Manager.GameFlowManager.Instance.CurrentState != Manager.GameResultState.None)
            {
                _lastWaitInZone = -1;
                if (exitProgressBarGroup != null && exitProgressBarGroup.activeSelf)
                    exitProgressBarGroup.SetActive(false);
                return;
            }

            ExtractionZone extractingZone = FindActiveExtractingZone();
            if (extractingZone != null)
            {
                _lastWaitInZone = -1;
                if (exitProgressBarGroup != null && !exitProgressBarGroup.activeSelf)
                {
                    exitProgressBarGroup.SetActive(true);
                }

                float timer = extractingZone.CurrentExtractionTimer;
                float totalTime = extractingZone.extractionTime;
                
                if (progressBarFill != null)
                {
                    progressBarFill.fillAmount = totalTime > 0f ? timer / totalTime : 1f;
                }

                if (exitText != null)
                {
                    float remainingTime = Mathf.Max(0, totalTime - timer);
                    LocalizedText.ApplyFont(exitText);
                    exitText.text = LocalizationManager.Get("UI_INGAME_EXTRACTING_FORMAT", remainingTime.ToString("F1"));
                }
                return;
            }

            ExtractionZone waitingZone = FindWaitingZone();
            if (waitingZone != null)
            {
                if (exitProgressBarGroup != null && !exitProgressBarGroup.activeSelf)
                {
                    exitProgressBarGroup.SetActive(true);
                }

                if (progressBarFill != null)
                {
                    progressBarFill.fillAmount = 0f;
                }

                if (exitText != null
                    && (waitingZone.PlayersInZoneCount != _lastWaitInZone
                        || waitingZone.RequiredPlayersCount != _lastWaitRequired
                        || LocalizationManager.CurrentLanguage != _lastWaitLanguage))
                {
                    _lastWaitInZone = waitingZone.PlayersInZoneCount;
                    _lastWaitRequired = waitingZone.RequiredPlayersCount;
                    _lastWaitLanguage = LocalizationManager.CurrentLanguage;
                    LocalizedText.ApplyFont(exitText);
                    exitText.text = LocalizationManager.Get(
                        "UI_INGAME_EXTRACTING_WAIT_FORMAT",
                        _lastWaitInZone,
                        _lastWaitRequired);
                }
                return;
            }

            _lastWaitInZone = -1;
            if (exitProgressBarGroup != null && exitProgressBarGroup.activeSelf)
            {
                exitProgressBarGroup.SetActive(false);
            }
        }
    }
}
