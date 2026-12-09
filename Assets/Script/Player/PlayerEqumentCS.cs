using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public enum EqumentType
{
    armor
}
public class EquipmentNode
{
    public EqumentType eType;
    public Sprite NodeSprite;
}
public class PlayerEqumentCS : MonoBehaviour
{
    public EquipmentNode HeadNode; 

    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
