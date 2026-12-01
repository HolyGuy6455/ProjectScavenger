using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.Story
{
    public readonly struct StoryDialogueLogEntry
    {
        public readonly string SpeakerName;
        public readonly string BodyText;
        public readonly bool IsNarration;

        public StoryDialogueLogEntry(string speakerName, string bodyText, bool isNarration)
        {
            SpeakerName = speakerName ?? string.Empty;
            BodyText = bodyText ?? string.Empty;
            IsNarration = isNarration;
        }
    }

    /// <summary>
    /// 스토리 재생 중 누적된 대사·나레이션 로그를 지연 렌더링으로 표시하는 오버레이 뷰입니다.
    /// </summary>
    public class StoryDialogueLogView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Button backdropCloseButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private GameObject itemTemplate;
        [SerializeField] private GameObject emptyStateObject;

        private readonly List<StoryDialogueLogEntry> _entries = new List<StoryDialogueLogEntry>();
        private readonly List<GameObject> _spawnedItems = new List<GameObject>();
        private int _renderedCount;
        private TMP_FontAsset _speakerOrigFont;
        private TMP_FontAsset _bodyOrigFont;
        private bool _fontsCached;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        public int EntryCount => _entries.Count;

        public event Action<bool> OnVisibilityChanged;

        private void Awake()
        {
            CacheTemplateFonts();
            if (itemTemplate != null && itemTemplate.activeSelf)
            {
                itemTemplate.SetActive(false);
            }
            if (backdropCloseButton != null) backdropCloseButton.onClick.AddListener(Close);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
        }

        private void OnDestroy()
        {
            if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(Close);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
        }

        public void BindReferences(
            GameObject root,
            Button backdropClose,
            Button closeBtn,
            ScrollRect scroll,
            RectTransform content,
            GameObject template,
            GameObject emptyObj = null)
        {
            panelRoot = root;
            backdropCloseButton = backdropClose;
            closeButton = closeBtn;
            scrollRect = scroll;
            contentRoot = content;
            itemTemplate = template;
            emptyStateObject = emptyObj;
            _fontsCached = false;
            CacheTemplateFonts();
        }

        public void Clear()
        {
            for (int i = 0; i < _spawnedItems.Count; i++)
            {
                if (_spawnedItems[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(_spawnedItems[i]);
                    }
                    else
                    {
                        DestroyImmediate(_spawnedItems[i]);
                    }
                }
            }
            _spawnedItems.Clear();
            _entries.Clear();
            _renderedCount = 0;
            UpdateEmptyState();
        }

        public void AddEntry(string speakerName, string bodyText, bool isNarration)
        {
            if (string.IsNullOrWhiteSpace(bodyText)) return;
            _entries.Add(new StoryDialogueLogEntry(speakerName, bodyText, isNarration));
            if (IsOpen)
            {
                RenderPendingEntries();
                UpdateEmptyState();
                ScrollToBottom();
            }
        }

        public void Open()
        {
            GameObject root = panelRoot != null ? panelRoot : gameObject;
            if (!root.activeSelf)
            {
                root.SetActive(true);
            }
            if (itemTemplate != null && itemTemplate.activeSelf)
            {
                itemTemplate.SetActive(false);
            }

            RenderPendingEntries();
            UpdateEmptyState();
            ScrollToBottom();
            OnVisibilityChanged?.Invoke(true);
        }

        public void Close()
        {
            GameObject root = panelRoot != null ? panelRoot : gameObject;
            if (!root.activeSelf) return;
            root.SetActive(false);
            OnVisibilityChanged?.Invoke(false);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        private void RenderPendingEntries()
        {
            if (itemTemplate == null || contentRoot == null) return;
            CacheTemplateFonts();

            for (int i = _renderedCount; i < _entries.Count; i++)
            {
                StoryDialogueLogEntry entry = _entries[i];
                GameObject row = Instantiate(itemTemplate, contentRoot, false);
                row.name = $"LogItem_{i:D3}";

                TMP_Text speakerTmp = FindChildText(row.transform, "SpeakerNameText");
                Transform bodyRow = row.transform.Find("BodyRow");
                Transform quoteBar = bodyRow != null ? bodyRow.Find("QuoteBar") : row.transform.Find("QuoteBar");
                TMP_Text bodyTmp = bodyRow != null
                    ? FindChildText(bodyRow, "BodyText")
                    : FindChildText(row.transform, "BodyText");

                bool showSpeaker = !entry.IsNarration && !string.IsNullOrWhiteSpace(entry.SpeakerName);
                if (speakerTmp != null)
                {
                    speakerTmp.gameObject.SetActive(showSpeaker);
                    if (showSpeaker)
                    {
                        ApplyLocalizedFont(speakerTmp, _speakerOrigFont);
                        speakerTmp.text = entry.SpeakerName;
                    }
                }

                if (quoteBar != null)
                {
                    quoteBar.gameObject.SetActive(entry.IsNarration);
                }

                if (bodyTmp != null)
                {
                    ApplyLocalizedFont(bodyTmp, _bodyOrigFont);
                    bodyTmp.text = entry.BodyText;
                }

                row.SetActive(true);
                _spawnedItems.Add(row);
            }

            _renderedCount = _entries.Count;
        }

        private void ScrollToBottom()
        {
            Canvas.ForceUpdateCanvases();
            if (contentRoot != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
            }
            if (scrollRect != null)
            {
                scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void UpdateEmptyState()
        {
            if (emptyStateObject != null)
            {
                emptyStateObject.SetActive(_entries.Count == 0);
            }
        }

        private void CacheTemplateFonts()
        {
            if (_fontsCached || itemTemplate == null) return;
            TMP_Text speakerTmp = FindChildText(itemTemplate.transform, "SpeakerNameText");
            Transform bodyRow = itemTemplate.transform.Find("BodyRow");
            TMP_Text bodyTmp = bodyRow != null
                ? FindChildText(bodyRow, "BodyText")
                : FindChildText(itemTemplate.transform, "BodyText");
            if (speakerTmp != null) _speakerOrigFont = speakerTmp.font;
            if (bodyTmp != null) _bodyOrigFont = bodyTmp.font;
            _fontsCached = true;
        }

        private static TMP_Text FindChildText(Transform root, string childName)
        {
            Transform child = root.Find(childName);
            return child != null ? child.GetComponent<TMP_Text>() : null;
        }

        private static void ApplyLocalizedFont(TMP_Text text, TMP_FontAsset originalFont)
        {
            if (text == null || originalFont == null) return;
            TMP_FontAsset resolved = LocalizationManager.ResolveFont(originalFont);
            if (resolved != null && text.font != resolved)
            {
                text.font = resolved;
            }
        }
    }
}
