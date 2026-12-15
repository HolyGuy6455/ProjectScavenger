using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Scavenger.Story;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

public class DataManager : MonoBehaviour
{
    public static DataManager Instance { get; private set; }
    [SerializeField] private bool loadOnAwake = true;
    private bool initialLoadStarted;
    private CancellationTokenSource _loadCts;

    // 카테고리별로 데이터를 분리하여 저장하는 이중 딕셔너리
    // 구조: <Category, <ID, IData>>
    private Dictionary<string, Dictionary<int, IData>> categoryDataMap = new Dictionary<string, Dictionary<int, IData>>();

    // 몹 스폰 그룹 데이터 리스트 (JSON)
    private List<MobGroupData> allMobGroups = new List<MobGroupData>();

    private readonly Dictionary<(int charId, int level), CharLvlData> _charLvlLookup = new Dictionary<(int, int), CharLvlData>();
    private readonly Dictionary<int, int> _charMaxLevelMap = new Dictionary<int, int>();

    public bool IsDataLoaded { get; private set; } = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        // 로그인 씬에서는 패치를 마친 뒤 호출하고, 서버/테스트 씬에서는 자동 로드합니다.
        if (loadOnAwake) BeginInitialDataLoad();
    }

    private void OnDestroy()
    {
        CancelAndDisposeCts(ref _loadCts);
    }

    public void BeginInitialDataLoad()
    {
        if (initialLoadStarted || IsDataLoaded) return;
        initialLoadStarted = true;
        CancelAndDisposeCts(ref _loadCts);
        _loadCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
        RunInitialDataLoadAsync(_loadCts.Token);
    }

    private async void RunInitialDataLoadAsync(CancellationToken ct)
    {
        try
        {
            await LoadAllInitialDataAsync(ct);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
        }
    }

    /// <summary>
    /// 게임 시작에 필요한 초기 데이터들을 일괄 비동기 로드하는 매서드입니다.
    /// </summary>
    public async Awaitable LoadAllInitialDataAsync(CancellationToken ct = default)
    {
        using var linkedCts = LinkDestroyToken(ct, out CancellationToken effectiveCt);
        IsDataLoaded = false;

        // 어드레서블 주소(Address)는 에디터에서 세팅한 주소(보통 확장자가 빠진 이름)를 사용합니다.
        await LocalizationManager.LoadLanguageAsync(LocalizationManager.CurrentLanguage, effectiveCt);
        await LoadDataAsync<AmmoDataList, AmmoData>("Ammo", "AmmoData", effectiveCt);
        await LoadDataAsync<BuffDataList, BuffData>("Buff", "BuffData", effectiveCt);
        await LoadDataAsync<ItemDataList, ItemData>("Item", "ItemData", effectiveCt);
        await LoadDataAsync<UserCurrencyDataList, UserCurrencyData>("UserCurrency", "UserCurrencyData", effectiveCt);
        await LoadDataAsync<CharDataList, CharData>("Char", "CharData", effectiveCt);
        await LoadDataAsync<SkillDataList, SkillData>("Skill", "SkillData", effectiveCt);
        await LoadDataAsync<LootDataList, LootData>("Loot", "LootData", effectiveCt);
        await LoadDataAsync<EnemyDataList, EnemyData>("Enemy", "EnemyData", effectiveCt);
        await LoadDataAsync<ObstacleDataList, ObstacleData>("Obstacle", "ObstacleData", effectiveCt);
        await LoadDataAsync<LevelDataList, LevelData>("Level", "LevelData", effectiveCt);
        await LoadDataAsync<CharLvlDataList, CharLvlData>("CharLvl", "CharLvlData", effectiveCt);
        await LoadDataAsync<QuestDataList, QuestData>("Quest", "QuestData", effectiveCt);
        await LoadDataAsync<StageDataList, StageData>("Stage", "StageData", effectiveCt);
        await LoadDataAsync<StoryDataList, StoryData>("Story", "StoryData", effectiveCt);
        await LoadDataAsync<ShopDialogueDataList, ShopDialogueData>("ShopDialogue", "ShopDialogueData", effectiveCt);
        await LoadDataAsync<LobbyDialogueDataList, LobbyDialogueData>("LobbyDialogue", "LobbyDialogueData", effectiveCt);

        // 몹 그룹 데이터 로드 (하나로 합쳐진 어드레서블 'MobGroupData' 파일 사용)
        await LoadMobGroupsAsync(effectiveCt);

        InjectDataRelations();

        IsDataLoaded = true;
        Debug.Log("[DataManager] All Initial Data Loaded Successfully via Addressables.");
    }

    private void InjectDataRelations()
    {
        BuildCharLvlLookup();

        // 2. 스킬 데이터 주입
        foreach (var skillData in GetAllData<SkillData>("Skill"))
        {
            var charData = GetData<CharData>("Char", skillData.charId);
            if (charData != null)
            {
                charData.skill.Add(skillData.id);
                if (skillData.func == 1)
                {
                    charData.ultimateSkill = skillData.id;
                }
            }
        }
        
        Debug.Log("[DataManager] Data Relations Injected Successfully.");
    }

    private void BuildCharLvlLookup()
    {
        _charLvlLookup.Clear();
        _charMaxLevelMap.Clear();

        foreach (var entry in GetAllData<CharLvlData>("CharLvl"))
        {
            if (entry == null || entry.charId <= 0 || entry.level <= 0) continue;
            _charLvlLookup[(entry.charId, entry.level)] = entry;
            if (!_charMaxLevelMap.TryGetValue(entry.charId, out int currentMax) || entry.level > currentMax)
            {
                _charMaxLevelMap[entry.charId] = entry.level;
            }
        }
    }

    public int GetCharMaxLevel(int charId)
    {
        if (_charLvlLookup.Count == 0)
        {
            BuildCharLvlLookup();
        }

        if (_charMaxLevelMap.TryGetValue(charId, out int maxLevel) && maxLevel > 0)
        {
            return maxLevel;
        }

        int fallbackMax = 1;
        foreach (var levelData in GetAllData<LevelData>("Level"))
        {
            if (levelData != null && levelData.level > fallbackMax)
            {
                fallbackMax = levelData.level;
            }
        }
        return fallbackMax;
    }

    public CharLvlData GetCharLvlData(int charId, int level)
    {
        if (charId <= 0) return null;
        if (_charLvlLookup.Count == 0)
        {
            BuildCharLvlLookup();
        }

        if (_charLvlLookup.TryGetValue((charId, level), out var exact))
        {
            return exact;
        }

        int maxLevel = GetCharMaxLevel(charId);
        int clampedLevel = Mathf.Clamp(level, 1, Mathf.Max(1, maxLevel));
        return _charLvlLookup.TryGetValue((charId, clampedLevel), out var clamped) ? clamped : null;
    }

    /// <summary>
    /// 어드레서블 "MobGroupData" 파일을 비동기로 로드하고 복호화하여 파싱합니다.
    /// </summary>
    public async Awaitable LoadMobGroupsAsync(CancellationToken ct = default)
    {
        allMobGroups.Clear();
        using var linkedCts = LinkDestroyToken(ct, out CancellationToken effectiveCt);

        var handle = Addressables.LoadAssetAsync<TextAsset>("MobGroupData");
        try
        {
            await WaitForHandleAsync(handle, effectiveCt);

            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
            {
                try
                {
                    string decryptedJson = CryptoUtility.Decrypt(handle.Result.bytes);
                    MobGroupDataList dataList = JsonUtility.FromJson<MobGroupDataList>(decryptedJson);

                    if (dataList != null && dataList.Groups != null)
                    {
                        allMobGroups = dataList.Groups;
                        Debug.Log($"[DataManager] Successfully loaded {allMobGroups.Count} Mob Groups from Addressables.");
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[DataManager] Failed to parse MobGroupData: {e.Message}");
                }
            }
            else
            {
                Debug.LogWarning("[DataManager] Failed to load MobGroupData via Addressables.");
            }
        }
        finally
        {
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }
    }

    /// <summary>
    /// 후보 GroupID 목록 중 유효한 몹 그룹 하나를 무작위로 뽑아서 반환합니다.
    /// </summary>
    public MobGroupData GetRandomMobGroupFromIds(IReadOnlyList<string> candidateGroupIds)
    {
        if (allMobGroups.Count == 0)
        {
            Debug.LogWarning("[DataManager] No mob groups loaded!");
            return null;
        }

        if (candidateGroupIds == null || candidateGroupIds.Count == 0)
        {
            Debug.LogWarning("[DataManager] Candidate group ID list is empty!");
            return null;
        }

        var validGroups = new List<MobGroupData>(candidateGroupIds.Count);
        for (int i = 0; i < candidateGroupIds.Count; i++)
        {
            string rawId = candidateGroupIds[i];
            if (string.IsNullOrWhiteSpace(rawId)) continue;

            MobGroupData group = GetMobGroupById(rawId);
            if (group != null)
            {
                validGroups.Add(group);
            }
        }

        if (validGroups.Count == 0)
        {
            Debug.LogWarning("[DataManager] No valid mob group found in candidate list.");
            return null;
        }

        int randomIndex = UnityEngine.Random.Range(0, validGroups.Count);
        return validGroups[randomIndex];
    }

    /// <summary>
    /// GroupID와 정확히 일치하는 몹 그룹 데이터를 반환합니다.
    /// </summary>
    public MobGroupData GetMobGroupById(string groupId)
    {
        if (string.IsNullOrWhiteSpace(groupId) || allMobGroups.Count == 0) return null;
        string trimmedId = groupId.Trim();
        for (int i = 0; i < allMobGroups.Count; i++)
        {
            if (allMobGroups[i] != null && allMobGroups[i].GroupID == trimmedId)
                return allMobGroups[i];
        }
        Debug.LogWarning($"[DataManager] MobGroup not found for GroupID: {trimmedId}");
        return null;
    }

    /// <summary>
    /// 어드레서블을 이용해 데이터를 비동기 로드합니다.
    /// </summary>
    public async Awaitable LoadDataAsync<TList, TData>(string category, string address, CancellationToken ct = default)
        where TList : IDataList<TData>
        where TData : class, IData
    {
        using var linkedCts = LinkDestroyToken(ct, out CancellationToken effectiveCt);

        var handle = Addressables.LoadAssetAsync<TextAsset>(address);
        try
        {
            await WaitForHandleAsync(handle, effectiveCt);

            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
            {
                ParseEncryptedData<TList, TData>(category, handle.Result.bytes);
            }
            else
            {
                Debug.LogError($"[DataManager] Addressable load failed for address: {address}");
            }
        }
        finally
        {
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }
    }

    /// <summary>
    /// 어드레서블에서 개별 스토리 스크립트("StoryScript_{scriptId}")를 비동기로 로드 및 복호화합니다.
    /// </summary>
    public async Awaitable<StoryScriptData> LoadStoryScriptAsync(string scriptId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(scriptId))
        {
            Debug.LogWarning("[DataManager] LoadStoryScriptAsync called with empty scriptId.");
            return null;
        }

        using var linkedCts = LinkDestroyToken(ct, out CancellationToken effectiveCt);

        string address = $"StoryScript_{scriptId}";
        var handle = Addressables.LoadAssetAsync<TextAsset>(address);
        try
        {
            await WaitForHandleAsync(handle, effectiveCt);

            StoryScriptData script = null;
            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
            {
                try
                {
                    string decryptedJson = CryptoUtility.Decrypt(handle.Result.bytes);
                    script = JsonUtility.FromJson<StoryScriptData>(decryptedJson);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[DataManager] Failed to parse story script '{address}': {e.Message}");
                }
            }
            else
            {
                Debug.LogError($"[DataManager] Addressable load failed for story script: {address}");
            }

            return script;
        }
        finally
        {
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }
    }

    private CancellationTokenSource LinkDestroyToken(CancellationToken ct, out CancellationToken effectiveCt)
    {
        if (!ct.CanBeCanceled)
        {
            effectiveCt = destroyCancellationToken;
            return null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, destroyCancellationToken);
        effectiveCt = linked.Token;
        return linked;
    }

    private static async Awaitable WaitForHandleAsync(AsyncOperationHandle<TextAsset> handle, CancellationToken ct)
    {
        while (!handle.IsDone)
        {
            await Awaitable.NextFrameAsync(ct);
        }
        ct.ThrowIfCancellationRequested();
    }

    private static void CancelAndDisposeCts(ref CancellationTokenSource cts)
    {
        var old = cts;
        cts = null;
        if (old == null) return;
        old.Cancel();
        old.Dispose();
    }

    private void ParseEncryptedData<TList, TData>(string category, byte[] encryptedBytes)
        where TList : IDataList<TData>
        where TData : class, IData
    {
        try
        {
            // 1. 복호화
            string decryptedJson = CryptoUtility.Decrypt(encryptedBytes);
            
            // 2. JSON 파싱
            TList dataList = JsonUtility.FromJson<TList>(decryptedJson);

            // 3. 맵 초기화 및 데이터 캐싱
            if (!categoryDataMap.ContainsKey(category))
            {
                categoryDataMap[category] = new Dictionary<int, IData>();
            }
            
            Dictionary<int, IData> targetMap = categoryDataMap[category];
            targetMap.Clear(); // 새로운 데이터 파일 로드 시 해당 카테고리 데이터 초기화

            if (dataList != null && dataList.GetList() != null)
            {
                foreach (TData data in dataList.GetList())
                {
                    // Older remote Addressables tables may still contain filename-only sprite keys.
                    SpriteResourcePaths.Normalize(data);
                    targetMap[data.GetId()] = data;
                }
                Debug.Log($"[DataManager] Successfully loaded {targetMap.Count} '{category}' datas.");
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[DataManager] Failed to parse data for category '{category}': {e.Message}");
        }
    }

    /// <summary>
    /// 특정 카테고리와 ID를 가진 데이터를 제네릭 형태로 가져옵니다.
    /// 사용 예: GunData myGun = DataManager.Instance.GetData<GunData>("Gun", 2);
    /// </summary>
    public T GetData<T>(string category, int id) where T : class, IData
    {
        if (categoryDataMap.TryGetValue(category, out var dataMap))
        {
            if (dataMap.TryGetValue(id, out IData data))
            {
                return data as T;
            }
        }
        
        Debug.LogWarning($"[DataManager] Data not found - Category: {category}, ID: {id}");
        return null;
    }

    /// <summary>
    /// 특정 카테고리의 모든 데이터를 리스트 형태로 가져옵니다.
    /// </summary>
    public List<T> GetAllData<T>(string category) where T : class, IData
    {
        List<T> list = new List<T>();
        if (categoryDataMap.TryGetValue(category, out var dataMap))
        {
            foreach (var data in dataMap.Values)
            {
                if (data is T tData)
                {
                    list.Add(tData);
                }
            }
        }
        return list;
    }

    /// <summary>
    /// 지정한 태그를 포함하고 있는 모든 아이템(ItemData) 리스트를 반환합니다.
    /// </summary>
    public List<ItemData> GetItemsByTag(string tag)
    {
        List<ItemData> allItems = GetAllData<ItemData>("Item");
        if (allItems == null) return new List<ItemData>();

        return allItems.Where(item => item.tags != null && item.tags.Contains(tag)).ToList();
    }
}
