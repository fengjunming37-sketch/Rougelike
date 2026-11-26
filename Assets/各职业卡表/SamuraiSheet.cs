using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SamuraiSheetEntity
{
    /// <summary>
    /// 编号
    /// </summary>
    public int id;
    /// <summary>
    /// 卡牌名
    /// </summary>
    public string name;
    /// <summary>
    /// 效果
    /// </summary>
    public string effect;
    /// <summary>
    /// 消耗能量
    /// </summary>
    public int cost;
    /// <summary>
    /// 职业类型
    /// </summary>
    public int type;
    /// <summary>
    /// 商店价格
    /// </summary>
    public int price;
}


[ExcelAsset]
public class SamuraiSheet : ScriptableObject
{
    public List<SamuraiSheetEntity> CardSheet;
}
