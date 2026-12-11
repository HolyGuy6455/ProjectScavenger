using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public class UI_EnemyInfoButton : MonoBehaviour
    {
        [Tooltip("표시할 Enemy 데이터의 ID입니다. 0이면 적 정보 버튼을 비활성화합니다.")]
        [SerializeField, Min(0)] private int enemyId;

        private Button _button;

        public int EnemyId => enemyId;

        private void OnEnable()
        {
            if (_button == null) _button = GetComponent<Button>();
            _button.onClick.RemoveListener(OnClick);
            _button.onClick.AddListener(OnClick);
            RefreshInteractable();
        }

        private void OnDisable()
        {
            if (_button != null) _button.onClick.RemoveListener(OnClick);
        }

        public void SetEnemyId(int value)
        {
            enemyId = Mathf.Max(0, value);
            RefreshInteractable();
        }

        public void OnClick()
        {
            if (!isActiveAndEnabled || enemyId <= 0) return;
            OutGameUIManager.Instance?.ShowEnemyInfoPopup(enemyId);
        }

        private void RefreshInteractable()
        {
            if (_button == null) _button = GetComponent<Button>();
            if (!isActiveAndEnabled) return;
            _button.interactable = enemyId > 0;
        }
    }
}
