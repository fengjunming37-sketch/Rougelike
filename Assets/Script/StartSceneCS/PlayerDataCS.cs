using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class PlayerDataCS : MonoBehaviour
{
    public static PlayerDataCS playerDataNow;
    public string playerName;
    public PlayerSaveData playerSaveDataNow;
    private const string SaveFileName = "player_save.json";

    private void Awake()
    {
        playerDataNow = this;
    }
    // Start is called before the first frame update
    void Start()
    {
        DontDestroyOnLoad(this);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void SetPlayDataNow(PlayerSaveData saveData)
    {
        if (saveData == null)
            return;
        playerSaveDataNow = saveData;
        playerName = playerSaveDataNow.PlayerName;
    }

    public void SavePlayDataNow()
    {
        if (playerSaveDataNow == null)
        {
            Debug.Log("No player save data to save.");
            return;
        }

        playerSaveDataNow.PlayerName = playerName;
        playerSaveDataNow.lastLoginTime = System.DateTime.Now.ToString("o");
        SavePlayerDataToFile(playerSaveDataNow);
    }

    public void SavePlayDataNow(int gold, List<CardCountData> cards)
    {
        if (playerSaveDataNow == null)
        {
            Debug.Log("No player save data to save.");
            return;
        }

        playerSaveDataNow.gold = gold;
        playerSaveDataNow.cards = cards ?? new List<CardCountData>();
        SavePlayDataNow();
    }

    private void SavePlayerDataToFile(PlayerSaveData saveData)
    {
        if (saveData == null)
        {
            return;
        }

        if (saveData.cards == null)
        {
            saveData.cards = new List<CardCountData>();
        }

        if (string.IsNullOrEmpty(saveData.saveFileName))
        {
            saveData.saveFileName = SaveFileName;
        }

        string saveFileName = Path.GetFileName(saveData.saveFileName);
        string savePath = Path.Combine(Application.persistentDataPath, saveFileName);
        string json = JsonUtility.ToJson(saveData, true);

        try
        {
            File.WriteAllText(savePath, json);
        }
        catch (IOException exception)
        {
            Debug.Log("Save player data failed: " + exception.Message);
        }
        catch (System.UnauthorizedAccessException exception)
        {
            Debug.Log("Save player data failed: " + exception.Message);
        }
    }
    
}
