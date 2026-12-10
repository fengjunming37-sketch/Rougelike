using System.Collections;
using System.Collections.Generic;
using UnityEngine;
[System.Serializable]
public class EquipBtn
{
    public int EquipNode;
    public UnityEngine.UI.Button equipBtn;
}
[System.Serializable]
public class CharacterHeroCS : MonoBehaviour
{   
    public EquipBtn WeaponBtn;
    public EquipBtn HelmetBtn;
    public EquipBtn ArmorBtn;
    public EquipBtn firstBtn;
    public EquipBtn SecondBtn;
    public EquipBtn ThirdBtn;
    public Sprite ADDicon;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
