using System.Collections;
using System.Collections.Generic;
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

    public PlayerSaveData PlayerData { get; private set; }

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
        PlayerData = new PlayerSaveData
        {
            PlayerName = PlayerNameNow,
            gold = gold,
            lastLoginTime = System.DateTime.Now.ToString("o"),
            saveFileName = PlayerSaveStore.NewFileName(),
            cards = cards ?? new List<CardCountData>()
        };

        SavePlayerData(PlayerData);
        return PlayerData;
    }

    /// <summary>读最近的一个存档；一个都没有就新建</summary>
    public PlayerSaveData LoadPlayerSave()
    {
        PlayerData = PlayerSaveStore.LoadLatest() ?? CreatePlayerSave();
        return PlayerData;
    }

    public List<PlayerSaveData> LoadAllPlayerSaves()
    {
        return PlayerSaveStore.LoadAll();
    }

    public void SavePlayerData(PlayerSaveData data)
    {
        PlayerSaveStore.Save(data);
    }

    public bool DeletePlayerSave(PlayerSaveData data)
    {
        if (!PlayerSaveStore.Delete(data)) return false;

        if (PlayerData != null && PlayerData.saveFileName == data.saveFileName)
        {
            PlayerData = null;
        }

        return true;
    }
}
