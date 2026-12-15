using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using Scavenger.UI;

public class TrainCharacterPanel : MonoBehaviour
{
    [SerializeField] private Transform leftCharacterRack;
    [SerializeField] private GameObject polaroidPrefab;
    
    [Header("Character Detail UI")]
    [SerializeField] private TextMeshProUGUI charNameText;
    [SerializeField] private Image characterImage;
    [SerializeField] private TextMeshProUGUI levelAmountText;
    [SerializeField] private Image xpFill;
    [SerializeField] private TextMeshProUGUI xpRatioText;
    [SerializeField] private GameObject[] roleTags; // 0: Infiltrator, 1: Striker, 2: Anchor, 3: Suppressor
    
    [Header("Skills UI")]
    [SerializeField] private TrainCharacterSkillNode[] skillNodes; // 4 nodes

    [Header("Stats UI")]
    [SerializeField] private TextMeshProUGUI hpLabelText;
    [SerializeField] private TextMeshProUGUI hpValueText;
    [SerializeField] private TextMeshProUGUI atkLabelText;
    [SerializeField] private TextMeshProUGUI atkValueText;

    private List<GameObject> _spawnedPolaroids = new List<GameObject>();
    private readonly float[] _polaroidRotations = { 2f, -3f, 1.5f, -2f };
    private int _selectedCharId = -1;
    private int _characterIdOnNextOpen = -1;
    
    [Header("Level Up UI")]
    [SerializeField] private Button levelUpButton;
    [SerializeField] private TextMeshProUGUI levelUpButtonText;

    private void Awake()
    {
        if (skillNodes != null)
        {
            foreach (var node in skillNodes)
            {
                if (node != null)
                {
                    node.OnNodeClicked += HandleSkillNodeClicked;
                }
            }
        }
    }

    private void Start()
    {
        if (_selectedCharId > 0)
        {
            SelectCharacter(_selectedCharId);
        }
    }

    private void OnEnable()
    {
        if (_characterIdOnNextOpen >= 0)
        {
            _selectedCharId = _characterIdOnNextOpen;
            _characterIdOnNextOpen = -1;
        }

        LocalizationManager.OnLanguageChanged += RefreshUI;

        if (UserDataManager.Instance != null)
        {
            UserDataManager.Instance.OnCharacterDataUpdated += RefreshUI;
            // 만약 이미 데이터가 로드되어 있다면 바로 UI 갱신
            if (UserDataManager.Instance.OwnedCharacters.Count > 0)
            {
                RefreshUI();
            }
        }
    }

    private void OnDisable()
    {
        LocalizationManager.OnLanguageChanged -= RefreshUI;
        _selectedCharId = -1;
        if (UserDataManager.Instance != null)
        {
            UserDataManager.Instance.OnCharacterDataUpdated -= RefreshUI;
        }
    }

    private void RefreshUI()
    {
        ClearRack();

        if (UserDataManager.Instance == null || DataManager.Instance == null) return;

        var ownedCharacters = UserDataManager.Instance.OwnedCharacters;
        
        UserCharacterDto charToSelect = null;
        
        foreach (var charDto in ownedCharacters)
        {
            CharData masterData = DataManager.Instance.GetData<CharData>("Char", charDto.charId);
            if (masterData != null)
            {
                SpawnPolaroid(charDto, masterData);
                
                if (charToSelect == null)
                {
                    charToSelect = charDto;
                }
                
                if (charDto.charId == _selectedCharId)
                {
                    charToSelect = charDto;
                }
            }
        }
        
        if (charToSelect != null)
        {
            CharData masterData = DataManager.Instance.GetData<CharData>("Char", charToSelect.charId);
            ApplyCharacterSelection(charToSelect, masterData);
        }
    }

    private void ClearRack()
    {
        foreach (var obj in _spawnedPolaroids)
        {
            if (obj != null) Destroy(obj);
        }
        _spawnedPolaroids.Clear();

        // 에디터에서 미리 만들어둔 더미 오브젝트가 있다면 삭제
        foreach (Transform child in leftCharacterRack)
        {
            Destroy(child.gameObject);
        }
    }

    private void SpawnPolaroid(UserCharacterDto charDto, CharData masterData)
    {
        if (polaroidPrefab == null || leftCharacterRack == null) return;

        GameObject obj = Instantiate(polaroidPrefab, leftCharacterRack);
        
        float zRot = _polaroidRotations[_spawnedPolaroids.Count % _polaroidRotations.Length];
        obj.transform.localRotation = Quaternion.Euler(0, 0, zRot);

        _spawnedPolaroids.Add(obj);

        TrainCharacterPolaroid polaroid = obj.GetComponent<TrainCharacterPolaroid>();
        if (polaroid != null)
        {
            Sprite icon = SpriteManager.Instance.LoadSprite(masterData.resourceSlot);
            polaroid.Setup(charDto, masterData, icon);
            polaroid.OnPolaroidClicked += HandlePolaroidClicked;
        }
    }

    private void HandlePolaroidClicked(UserCharacterDto charDto, CharData masterData)
    {
        ApplyCharacterSelection(charDto, masterData);
    }

    public void SetCharacterForNextOpen(int charId)
    {
        _characterIdOnNextOpen = charId;
    }

    public void SelectCharacter(int charId)
    {
        // 보유 캐릭터 데이터가 늦게 도착해도 RefreshUI에서 이 선택을 사용합니다.
        _selectedCharId = charId;
        if (UserDataManager.Instance == null || DataManager.Instance == null) return;

        var charDto = UserDataManager.Instance.GetCharacter(charId);
        var masterData = charDto != null ? DataManager.Instance.GetData<CharData>("Char", charId) : null;
        if (charDto != null && masterData != null)
        {
            ApplyCharacterSelection(charDto, masterData);
        }
        else
        {
            // 0은 특정 캐릭터 지정 없음. 미보유 캐릭터도 기본 보유 캐릭터를 표시합니다.
            RefreshUI();
        }
    }

    private void ApplyCharacterSelection(UserCharacterDto charDto, CharData masterData)
    {
        _selectedCharId = charDto.charId;
        Debug.Log($"[TrainCharacterPanel] 캐릭터 선택됨: {masterData.name} (Lv.{charDto.level})");
        
        if (charNameText != null)
        {
            Scavenger.UI.LocalizedText.ApplyFont(charNameText);
            charNameText.text = masterData.GetLocalizedName();
        }
        if (levelAmountText != null) levelAmountText.text = charDto.level.ToString();
        
        if (characterImage != null)
        {
            Sprite standSprite = SpriteManager.Instance.LoadSprite(masterData.resourceStand);
            if (standSprite != null)
            {
                characterImage.sprite = standSprite;
                characterImage.enabled = true;
            }
            else
            {
                characterImage.enabled = false;
            }
        }
        
        if (roleTags != null && roleTags.Length > 0)
        {
            for (int i = 0; i < roleTags.Length; i++)
            {
                if (roleTags[i] != null)
                {
                    // CharRole enum: Infiltrator=1, Striker=2, Anchor=3, Suppressor=4
                    roleTags[i].SetActive((int)masterData.role == (i + 1));
                }
            }
        }
        
        if (skillNodes != null && charDto.equippedSkills != null)
        {
            for (int i = 0; i < skillNodes.Length; i++)
            {
                if (skillNodes[i] != null)
                {
                    if (i < charDto.equippedSkills.Length && charDto.equippedSkills[i] != 0)
                    {
                        int skillId = charDto.equippedSkills[i];
                        SkillData skillData = DataManager.Instance.GetData<SkillData>("Skill", skillId);
                        skillNodes[i].Setup(skillData, i);
                    }
                    else
                    {
                        skillNodes[i].Setup(null, i);
                    }
                }
            }
        }
        
        RefreshStatsAndLevelUpButton(charDto);

        if (xpFill != null || xpRatioText != null)
        {
            var levelData = DataManager.Instance.GetData<LevelData>("Level", charDto.level);
            if (levelData != null && levelData.requiredExp > 0)
            {
                float ratio = (float)charDto.exp / levelData.requiredExp;
                if (xpFill != null) xpFill.fillAmount = ratio;
                if (xpRatioText != null) xpRatioText.text = $"{charDto.exp} / {levelData.requiredExp}";
            }
            else
            {
                if (xpFill != null) xpFill.fillAmount = 1f;
                if (xpRatioText != null) xpRatioText.text = "MAX";
            }
        }
    }

    private void RefreshStatsAndLevelUpButton(UserCharacterDto charDto)
    {
        if (charDto == null || DataManager.Instance == null) return;

        var statData = DataManager.Instance.GetCharLvlData(charDto.charId, charDto.level);

        if (hpLabelText != null)
        {
            LocalizedText.ApplyFont(hpLabelText);
            hpLabelText.text = LocalizationManager.HasKey("UI_STAT_HP") ? LocalizationManager.Get("UI_STAT_HP") : "체력";
        }
        if (atkLabelText != null)
        {
            LocalizedText.ApplyFont(atkLabelText);
            atkLabelText.text = LocalizationManager.HasKey("UI_STAT_ATK") ? LocalizationManager.Get("UI_STAT_ATK") : "공격력";
        }
        if (hpValueText != null)
        {
            LocalizedText.ApplyFont(hpValueText);
            hpValueText.text = statData != null ? statData.hp.ToString("N0") : "-";
        }
        if (atkValueText != null)
        {
            LocalizedText.ApplyFont(atkValueText);
            atkValueText.text = statData != null ? statData.atk.ToString("N0") : "-";
        }

        int maxLevel = DataManager.Instance.GetCharMaxLevel(charDto.charId);
        bool isMaxLevel = charDto.level >= maxLevel;

        if (levelUpButton != null)
        {
            levelUpButton.interactable = !isMaxLevel;
        }
        if (levelUpButtonText != null)
        {
            LocalizedText.ApplyFont(levelUpButtonText);
            if (isMaxLevel)
                levelUpButtonText.text = LocalizationManager.HasKey("UI_COMMON_MAX") ? LocalizationManager.Get("UI_COMMON_MAX") : "MAX";
            else
                levelUpButtonText.text = LocalizationManager.HasKey("UI_TRAIN_BTN_LEVELUP") ? LocalizationManager.Get("UI_TRAIN_BTN_LEVELUP") : "레벨업";
        }
    }

    private void HandleSkillNodeClicked(int slotIndex)
    {
        if (_selectedCharId != -1)
        {
            var popup = OutGameUIManager.Instance.ShowPopup<SelectSkillPopup>(OutGamePopupType.SelectSkill);
            if (popup != null)
            {
                popup.Open(_selectedCharId, slotIndex);
            }
        }
    }

    public void OnClickLevelUp()
    {
        if (_selectedCharId <= 0 || UserDataManager.Instance == null || DataManager.Instance == null) return;

        var userChar = UserDataManager.Instance.GetCharacter(_selectedCharId);
        int maxLevel = DataManager.Instance.GetCharMaxLevel(_selectedCharId);
        if (userChar == null || userChar.level >= maxLevel) return;

        if (OutGameUIManager.Instance == null) return;
        var popup = OutGameUIManager.Instance.ShowPopup<CharacterLevelUpPopup>(OutGamePopupType.CharacterLevelUp);
        if (popup != null)
        {
            popup.Open(_selectedCharId);
        }
    }
}
