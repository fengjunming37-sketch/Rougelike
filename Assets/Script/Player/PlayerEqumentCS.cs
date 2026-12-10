using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public enum EqumentType
{
    Helmet,
    Armor,
    Weapon
}
[System.Serializable]
public class EquipmentNode
{
    public EqumentType eType;
    public SpriteRenderer NodeSprite;
}
public class PlayerEqumentCS : MonoBehaviour
{   
    public EquipmentNode WeaponNode;

    public EquipmentNode HelmetNode;

    public EquipmentNode AromrNode;

    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
