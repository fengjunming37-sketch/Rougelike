using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerDataLoad : MonoBehaviour
{
    public TMP_Text PlayerNameNow;
   
    public TMP_Text CardCount;
    public TMP_Text CoinCount;
    public TMP_Text LastTime;
    public Button DeleteButton;

    public PlayerSaveData SaveData { get; private set; }

    private void Awake()
    {
        if (DeleteButton == null)
        {
            Transform deleteButtonTransform = transform.Find("Button (1)");
            if (deleteButtonTransform != null)
            {
                DeleteButton = deleteButtonTransform.GetComponent<Button>();
            }
        }

        if (DeleteButton != null)
        {
            DeleteButton.onClick.AddListener(DeleteData);
        }
    }

    private void OnDestroy()
    {
        if (DeleteButton != null)
        {
            DeleteButton.onClick.RemoveListener(DeleteData);
        }
    }

    public void InitData(PlayerSaveData saveData)
    {
        SaveData = saveData;

        if (saveData == null)
        {
            return;
        }
        PlayerNameNow.text = saveData.PlayerName;
        if (CardCount != null)
        {
            CardCount.text = GetTotalCardCount(saveData).ToString();
        }

        if (CoinCount != null)
        {
            CoinCount.text = saveData.gold.ToString();
        }

        if (LastTime != null)
        {
            LastTime.text = FormatLastLoginTime(saveData.lastLoginTime);
        }
    }

    public void InitData()
    {
        InitData(SaveData);
    }

    public void DeleteData()
    {
        if (SaveData == null)
        {
            return;
        }

        bool deleted = PlayerDataManager.DeleteSave(SaveData);
        if (!deleted)
        {
            Debug.Log("Save data delete failed: " + SaveData.saveFileName);
            return;
        }

        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private int GetTotalCardCount(PlayerSaveData saveData)
    {
        if (saveData.cards == null)
        {
            return 0;
        }

        int totalCount = 0;
        for (int i = 0; i < saveData.cards.Count; i++)
        {
            totalCount += saveData.cards[i].count;
        }

        return totalCount;
    }

    private string FormatLastLoginTime(string lastLoginTime)
    {
        System.DateTime dateTime;
        if (System.DateTime.TryParse(lastLoginTime, out dateTime))
        {
            return dateTime.ToString("yyyy-MM-dd HH:mm");
        }

        return lastLoginTime;
    }
    public void ReadSaveToGO()
    {
        PlayerDataCS.playerDataNow.SetPlayDataNow(SaveData);
        SceneLoadCS.sneneLoad.LoadReadyGame();
    }
}
