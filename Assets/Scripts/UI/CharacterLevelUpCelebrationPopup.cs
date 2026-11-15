using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using Scavenger.Audio;

public class CharacterLevelUpCelebrationPopup : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI levelAmount;
    [SerializeField] private Image characterStandingImage;
    [SerializeField] private Button closeButton;

    private Action _onCloseCallback;

    private void Awake()
    {
        if (closeButton != null)
        {
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
        }
    }

    public void Open(int newLevel, CharData charData, Action onCloseCallback = null)
    {
        if (charData == null) return;
        
        _onCloseCallback = onCloseCallback;

        if (levelAmount != null)
        {
            levelAmount.text = newLevel.ToString(); // 혹은 기획에 맞춰 "Lv. " + newLevel 로 표시
        }

        if (characterStandingImage != null)
        {
            Sprite loadedSprite = SpriteManager.Instance.LoadSprite(charData.resourceStand);

            if (loadedSprite != null)
            {
                characterStandingImage.sprite = loadedSprite;
                characterStandingImage.enabled = true;
            }
            else
            {
                characterStandingImage.enabled = false;
            }
        }

        gameObject.SetActive(true);
        SoundManager.Play(SoundKey.LevelUpCelebration);
    }

    private void OnCloseClicked()
    {
        if (Scavenger.UI.OutGameUIManager.Instance != null)
        {
            Scavenger.UI.OutGameUIManager.Instance.ClosePopup(gameObject);
        }
        else
        {
            gameObject.SetActive(false);
        }
        _onCloseCallback?.Invoke();
    }
}
