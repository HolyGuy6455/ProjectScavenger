using System.Collections.Generic;
using Scavenger.Audio;
using Scavenger.UI;

public enum LobbyDialogueType
{
    TimeMorning = 0,
    TimeNoon = 1,
    TimeEvening = 2,
    TimeNight = 3,
    RedDotQuest = 4,
    RedDotStory = 5,
    RedDotFriend = 6,
    Touch = 7,
    TouchSpam = 8,
    Casual = 9
}

/// <summary>
/// Data entry for interactive character lines shown in SelectOperationPanel.
/// charId == 0 acts as a common fallback when a character has no override for a type.
/// </summary>
[System.Serializable]
public class LobbyDialogueData : IData
{
    public int id;
    public int charId;
    public LobbyDialogueType type;
    public string textKey;
    public string expression;
    public CharacterMotionPreset motion;
    public SoundKey soundKey;

    public int GetId() => id;

    public string GetLocalizedText()
    {
        return string.IsNullOrEmpty(textKey) ? string.Empty : LocalizationManager.Get(textKey);
    }
}

[System.Serializable]
public class LobbyDialogueDataList : IDataList<LobbyDialogueData>
{
    public List<LobbyDialogueData> dialogues = new List<LobbyDialogueData>();

    public List<LobbyDialogueData> GetList() => dialogues;
}
