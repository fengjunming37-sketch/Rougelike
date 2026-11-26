using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
public class CreatEDATAPanelCS : MonoBehaviour
{
    public TMP_InputField inputFiled;
    public Button CreateBtn;
    
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
    private void OnDisable()
    {
        Destroy(this.gameObject);
    }
}
