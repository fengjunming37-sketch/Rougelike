using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
public class PlayerDataManager : MonoBehaviour
{
    public static PlayerDataManager Instance;
    public GameObject DataLIST;
    public GameObject CreatDataPanel;
    public Transform lSITtransform;
    public TMP_InputField DataNAme;
    public string PlayerNameNow;
    private const string SaveFileName = "player_save.json";
    private const string SaveFilePrefix = "player_save_";
    private const string SaveFileExtension = ".json";

    public PlayerSaveData PlayerData { get; private set; }

    private string SavePath
    {
        get { return Path.Combine(Application.persistentDataPath, SaveFileName); }
    }

    private string SaveSearchPattern
    {
        get { return SaveFilePrefix + "*" + SaveFileExtension; }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        
    }
    //创建存档
    public void CreateNewDATA()
    {   if (DataNAme.text == "")
        {
            Debug.Log("未输入");
            return;
        }    
        


        PlayerNameNow = DataNAme.text.ToString();
        PlayerSaveData data = PlayerDataManager.CreateNewSave();
        PlayerDataCS.playerDataNow.SetPlayDataNow(data);
        SceneLoadCS.sneneLoad.LoadReadyGame();
    }
    public void CreateDataPanel()
    {
        GameObject panel =  Instantiate(CreatDataPanel, lSITtransform);
        CreatEDATAPanelCS panelcs = panel.GetComponent<CreatEDATAPanelCS>();
        DataNAme = panelcs.inputFiled;
        panelcs.CreateBtn.onClick.AddListener(CreateNewDATA);

    }
    public void LookAllData()
    {
        Instantiate(DataLIST, lSITtransform);
    }
    public static PlayerSaveData CreateNewSave(int gold = 0, List<CardCountData> cards = null)
    {
        return GetInstance().CreatePlayerSave(gold, cards);
    }

    public static PlayerSaveData ReadSave()
    {
        return GetInstance().LoadPlayerSave();
    }

    public static List<PlayerSaveData> ReadAllSaves()
    {
        return GetInstance().LoadAllPlayerSaves();
    }

    public static bool DeleteSave(PlayerSaveData saveData)
    {
        return GetInstance().DeletePlayerSave(saveData);
    }

    private static PlayerDataManager GetInstance()
    {
        if (Instance != null)
        {
            return Instance;
        }

        Instance = FindObjectOfType<PlayerDataManager>();
        if (Instance != null)
        {
            return Instance;
        }

        GameObject managerObject = new GameObject("PlayerDataManager");
        Instance = managerObject.AddComponent<PlayerDataManager>();
        return Instance;
    }

    public PlayerSaveData CreatePlayerSave(int gold = 0, List<CardCountData> cards = null)
    {
        string saveFileName = SaveFilePrefix + System.DateTime.Now.ToString("yyyyMMddHHmmssfff") + SaveFileExtension;

        PlayerData = new PlayerSaveData
        { PlayerName = PlayerNameNow,
            gold = gold,
            lastLoginTime = System.DateTime.Now.ToString("o"),
            saveFileName = saveFileName,
            cards = cards ?? new List<CardCountData>()
        };

        SavePlayerData(PlayerData);
        Debug.Log("work");
        return PlayerData;
    }

    public PlayerSaveData LoadPlayerSave()
    {
        string savePath = GetLatestSavePath();
        if (string.IsNullOrEmpty(savePath))
        {
            return CreatePlayerSave();
        }

        string json = File.ReadAllText(savePath);
        PlayerData = JsonUtility.FromJson<PlayerSaveData>(json);

        if (PlayerData == null)
        {
            PlayerData = CreatePlayerSave();
        }
        else if (string.IsNullOrEmpty(PlayerData.saveFileName))
        {
            PlayerData.saveFileName = Path.GetFileName(savePath);
        }

        if (PlayerData.cards == null)
        {
            PlayerData.cards = new List<CardCountData>();
        }

        return PlayerData;
    }

    public List<PlayerSaveData> LoadAllPlayerSaves()
    {
        List<PlayerSaveData> saves = new List<PlayerSaveData>();
        List<string> savePaths = GetAllSavePaths();

        for (int i = 0; i < savePaths.Count; i++)
        {
            string json = File.ReadAllText(savePaths[i]);
            PlayerSaveData saveData = JsonUtility.FromJson<PlayerSaveData>(json);

            if (saveData == null)
            {
                continue;
            }

            if (string.IsNullOrEmpty(saveData.saveFileName))
            {
                saveData.saveFileName = Path.GetFileName(savePaths[i]);
            }

            if (saveData.cards == null)
            {
                saveData.cards = new List<CardCountData>();
            }

            saves.Add(saveData);
        }

        saves.Sort((left, right) => string.Compare(right.lastLoginTime, left.lastLoginTime, System.StringComparison.Ordinal));
        return saves;
    }

    public void SavePlayerData(PlayerSaveData data)
    {
        if (data == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(data.saveFileName))
        {
            data.saveFileName = SaveFileName;
        }

        string json = JsonUtility.ToJson(data, true);
        File.WriteAllText(GetSavePath(data.saveFileName), json);
    }

    public bool DeletePlayerSave(PlayerSaveData data)
    {
        if (data == null || string.IsNullOrEmpty(data.saveFileName))
        {
            return false;
        }

        string saveFileName = Path.GetFileName(data.saveFileName);
        string savePath = GetSavePath(saveFileName);

        if (!File.Exists(savePath))
        {
            return false;
        }

        try
        {
            File.Delete(savePath);
        }
        catch (IOException exception)
        {
            Debug.LogWarning("Delete save file failed: " + exception.Message);
            return false;
        }
        catch (System.UnauthorizedAccessException exception)
        {
            Debug.LogWarning("Delete save file failed: " + exception.Message);
            return false;
        }

        if (PlayerData != null && PlayerData.saveFileName == data.saveFileName)
        {
            PlayerData = null;
        }

        return true;
    }

    private string GetSavePath(string saveFileName)
    {
        return Path.Combine(Application.persistentDataPath, saveFileName);
    }

    private string GetLatestSavePath()
    {
        List<string> savePaths = GetAllSavePaths();
        if (savePaths.Count == 0)
        {
            return null;
        }

        savePaths.Sort((left, right) => File.GetLastWriteTimeUtc(right).CompareTo(File.GetLastWriteTimeUtc(left)));
        return savePaths[0];
    }

    private List<string> GetAllSavePaths()
    {
        List<string> savePaths = new List<string>();

        if (File.Exists(SavePath))
        {
            savePaths.Add(SavePath);
        }

        string[] slotSavePaths = Directory.GetFiles(Application.persistentDataPath, SaveSearchPattern);
        for (int i = 0; i < slotSavePaths.Length; i++)
        {
            if (!savePaths.Contains(slotSavePaths[i]))
            {
                savePaths.Add(slotSavePaths[i]);
            }
        }

        return savePaths;
    }
}

[System.Serializable]
public class PlayerSaveData
{
    public string PlayerName;
    public int gold;
    public string lastLoginTime;
    public string saveFileName;
    public List<CardCountData> cards = new List<CardCountData>();
    public string skinId;
}

[System.Serializable]
public class CardCountData
{
    public int id;
    public int count;
}
