using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SavadataListCS : MonoBehaviour
{
    public Transform PreafabTrasnform;
    public GameObject DataPrefab;

    void Start()
    {
        LoadData();
    }

    public void LoadData()
    {
        if (DataPrefab == null || PreafabTrasnform == null)
        {
            Debug.LogWarning("Save data list is missing prefab or parent transform.");
            return;
        }

        for (int i = PreafabTrasnform.childCount - 1; i >= 0; i--)
        {
            Destroy(PreafabTrasnform.GetChild(i).gameObject);
        }

        List<PlayerSaveData> saveDatas = PlayerDataManager.ReadAllSaves();
        for (int i = 0; i < saveDatas.Count; i++)
        {
            GameObject dataObject = Instantiate(DataPrefab, PreafabTrasnform);
            PlayerDataLoad playerDataLoad = dataObject.GetComponent<PlayerDataLoad>();

            if (playerDataLoad != null)
            {
                playerDataLoad.InitData(saveDatas[i]);
            }
        }

    }
}
