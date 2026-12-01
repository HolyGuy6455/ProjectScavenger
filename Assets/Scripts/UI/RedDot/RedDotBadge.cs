using Scavenger.RedDot;
using TMPro;
using UnityEngine;

namespace Scavenger.UI
{
    public sealed class RedDotBadge : MonoBehaviour
    {
        [Header("Binding")]
        [SerializeField] private RedDotCategory category = RedDotCategory.None;
        [SerializeField] private int groupId;
        [SerializeField] private int targetId;

        [Header("Visual Targets")]
        [SerializeField] private GameObject badgeRoot;
        [SerializeField] private TMP_Text countText;
        [SerializeField] private bool showCount;

        private bool _isSubscribed;

        public GameObject BadgeRoot => badgeRoot;
        public TMP_Text CountText => countText;
        public RedDotNodeKey Key => new RedDotNodeKey(category, groupId, targetId);

        private void OnEnable()
        {
            Subscribe(true);
            RefreshVisual();
        }

        private void OnDisable()
        {
            Subscribe(false);
        }

        private void OnDestroy()
        {
            Subscribe(false);
        }

        public void Bind(RedDotCategory targetCategory, int targetGroupId = 0, int targetItemId = 0)
        {
            category = targetCategory;
            groupId = targetGroupId;
            targetId = targetItemId;

            if (isActiveAndEnabled)
            {
                Subscribe(true);
            }
            RefreshVisual();
        }

        public void Unbind()
        {
            category = RedDotCategory.None;
            groupId = 0;
            targetId = 0;
            SetVisualState(0);
        }

        public void RefreshVisual()
        {
            if (category == RedDotCategory.None || (!RedDotManager.HasInstance && !Application.isPlaying))
            {
                SetVisualState(0);
                return;
            }

            int count = RedDotManager.HasInstance
                ? RedDotManager.Instance.GetCount(Key)
                : 0;
            SetVisualState(count);
        }

        private void Subscribe(bool subscribe)
        {
            if (subscribe)
            {
                if (_isSubscribed || !Application.isPlaying) return;
                RedDotManager.Instance.OnNodeChanged += HandleNodeChanged;
                _isSubscribed = true;
            }
            else
            {
                if (!_isSubscribed) return;
                if (RedDotManager.HasInstance)
                {
                    RedDotManager.Instance.OnNodeChanged -= HandleNodeChanged;
                }
                _isSubscribed = false;
            }
        }

        private void HandleNodeChanged(RedDotNodeKey changedKey, int newCount)
        {
            if (category == RedDotCategory.None || changedKey != Key) return;
            SetVisualState(newCount);
        }

        private void SetVisualState(int count)
        {
            bool active = count > 0;
            if (badgeRoot != null)
            {
                badgeRoot.SetActive(active);
            }

            if (countText != null)
            {
                countText.gameObject.SetActive(active && showCount);
                if (active && showCount)
                {
                    countText.text = count > 99 ? "99+" : count.ToString();
                }
            }
        }
    }
}
