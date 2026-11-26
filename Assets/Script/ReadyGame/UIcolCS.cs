using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class UIcolCS : MonoBehaviour
{   
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
    public void SaveBtnWork()
    {
        PlayerDataCS.playerDataNow.SavePlayDataNow();
    }
}
