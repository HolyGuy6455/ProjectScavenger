using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

namespace Scavenger.UI
{
    public class UI_SystemActions : MonoBehaviour
    {
        private const string QuitConfirmKey = "UI_COMMON_QUIT_CONFIRM";
        private const string DefaultQuitConfirmMessage = "정말 종료하시겠어요?";
        private const string ReturnLobbyConfirmKey = "UI_COMMON_RETURN_LOBBY_CONFIRM";
        private const string DefaultReturnLobbyConfirmMessage = "로비로 돌아가시겠어요?";
        private const string ConfirmPopupResourcePath = "UIPrefabs/Popups/DefaultConfirmPopup";

        private static DefaultConfirmPopup _ingameConfirmPopup;

        public static bool TryCancelConfirmPopup()
        {
            if (_ingameConfirmPopup == null || !_ingameConfirmPopup.isActiveAndEnabled)
                return false;

            _ingameConfirmPopup.Cancel();
            return true;
        }

        /// <summary>
        /// 메인 메뉴(OutgameScene)로 복귀하는 버튼 클릭 시 호출
        /// </summary>
        public void ReturnToMainMenu()
        {
            ShowConfirmPopup(ReturnLobbyConfirmKey, DefaultReturnLobbyConfirmMessage, ConfirmReturnToMainMenu);
        }

        private void ConfirmReturnToMainMenu()
        {
            // 클리어 연출 대기 중인 경우도 매니저가 먼저 취소한 뒤 이탈하도록 넘깁니다.
            if (Scavenger.Manager.GameFlowManager.Instance != null && 
                (Scavenger.Manager.GameFlowManager.Instance.CurrentState == Scavenger.Manager.GameResultState.None ||
                 Scavenger.Manager.GameFlowManager.Instance.CurrentState == Scavenger.Manager.GameResultState.Clear))
            {
                Scavenger.Manager.GameFlowManager.Instance.OnGameExited();
                return;
            }

            DoReturnToMainMenu();
        }

        public void DoReturnToMainMenu()
        {
            Scavenger.Network.SessionLifecycleManager.Instance?.MarkIntentionalMatchExit();

            // 현재 게임 서버(Netcode)와 연결되어 있다면 연결을 안전하게 해제
            if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }

            // 로그인을 안 한 상태라면(테스트 씬을 통해 진입) IngameTestScene으로 돌아감
            if (Scavenger.Network.NetworkAuthManager.Instance == null || 
                string.IsNullOrEmpty(Scavenger.Network.NetworkAuthManager.Instance.AuthToken))
            {
                Scavenger.Core.SceneTransitionManager.LoadSceneWithIntent(Scavenger.Core.LoadingIntent.ReturnToIngameTest);
            }
            else
            {
                Scavenger.Core.SceneTransitionManager.LoadSceneWithIntent(Scavenger.Core.LoadingIntent.ReturnToLobby);
            }
        }

        /// <summary>
        /// 게임 종료 버튼 클릭 시 호출
        /// </summary>
        public void QuitGame()
        {
            ShowConfirmPopup(QuitConfirmKey, DefaultQuitConfirmMessage, DoQuitGame);
        }

        private void ShowConfirmPopup(string localizationKey, string fallbackMessage, Action onConfirm)
        {
            string message = LocalizationManager.HasKey(localizationKey)
                ? LocalizationManager.Get(localizationKey)
                : fallbackMessage;

            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ShowDefaultConfirmPopup(message, onConfirm);
                return;
            }

            if (_ingameConfirmPopup == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                if (canvas == null) canvas = FindFirstObjectByType<Canvas>();

                GameObject prefab = Resources.Load<GameObject>(ConfirmPopupResourcePath);
                if (canvas != null && prefab != null)
                {
                    GameObject popupObj = Instantiate(prefab, canvas.rootCanvas.transform, false);
                    if (popupObj.transform is RectTransform rect)
                    {
                        rect.anchoredPosition = Vector2.zero;
                        rect.localScale = Vector3.one;
                    }
                    _ingameConfirmPopup = popupObj.GetComponent<DefaultConfirmPopup>();
                }
            }

            if (_ingameConfirmPopup != null)
            {
                _ingameConfirmPopup.Open(message, onConfirm);
                _ingameConfirmPopup.transform.SetAsLastSibling();
                return;
            }

            onConfirm?.Invoke();
        }

        private void DoQuitGame()
        {
            Debug.Log("[System] 게임을 종료합니다.");
            Scavenger.Network.NetworkPartyManager.Instance?.ShutdownConnectionForQuit();
            if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }
            Application.Quit();

#if UNITY_EDITOR
            // 유니티 에디터 환경에서는 플레이 모드 종료
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
