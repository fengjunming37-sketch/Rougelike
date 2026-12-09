using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerDataCS : MonoBehaviour
{
    public static PlayerDataCS playerDataNow;
    public string playerName;
    public PlayerSaveData playerSaveDataNow;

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
        PlayerSaveStore.Normalize(saveData);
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
        PlayerSaveStore.Save(playerSaveDataNow);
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
}
