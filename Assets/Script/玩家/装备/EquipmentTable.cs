using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>装备提供的数值加成（加到 PlayerManagerCS 的基础属性上）</summary>
[Serializable]
public struct EquipStats
{
    [Tooltip("最大生命")] public int maxHp;
    [Tooltip("攻击力")] public int attack;
    [Tooltip("防御力")] public int defense;

    public bool IsZero => maxHp == 0 && attack == 0 && defense == 0;

    public static EquipStats operator +(EquipStats a, EquipStats b)
    {
        return new EquipStats { maxHp = a.maxHp + b.maxHp, attack = a.attack + b.attack, defense = a.defense + b.defense };
    }

    public static EquipStats operator -(EquipStats a, EquipStats b)
    {
        return new EquipStats { maxHp = a.maxHp - b.maxHp, attack = a.attack - b.attack, defense = a.defense - b.defense };
    }
}

/// <summary>装备的一张图：穿到哪种节点上、用部件表里的哪个部件</summary>
[Serializable]
public class EquipPart
{
    [Tooltip("穿到哪种换装节点上（和 UnitPlayer.unitNodes 的节点类型对应）")]
    public UnitNodeType nodeType = UnitNodeType.None;

    [Tooltip("部件表 ID（UnitPartTable）")]
    public int partId;
}

/// <summary>一件装备</summary>
[Serializable]
public class EquipmentData
{
    [Tooltip("装备 ID（唯一，存档只存这个）")]
    public int id;

    public string displayName;

    [TextArea(2, 4)]
    public string description;

    [Tooltip("类别；护甲暂时用图片所在的文件夹名（UnitParts/Armor/{类别}/），武器不填")]
    public string category;

    [Tooltip("装备位：同一个装备位只能穿一件")]
    public UnitNodeType slot = UnitNodeType.None;

    [Tooltip("装备图片：穿上后换到角色节点上的图。鞋 / 袖套这类分左右的装备配两条")]
    public List<EquipPart> parts = new List<EquipPart>();

    [Tooltip("只对头盔有效：戴上后隐藏头发（全包的头盔用；草帽、头带这类露头发的不要勾）")]
    public bool hideHair;

    [Tooltip("可穿戴的职业；留空 = 所有职业都能穿")]
    public List<CareerType> careers = new List<CareerType>();

    [Tooltip("穿上后的数值加成")]
    public EquipStats stats;

    /// <summary>这个职业能不能穿</summary>
    public bool IsUsableBy(CareerType career)
    {
        return careers == null || careers.Count == 0 || careers.Contains(career);
    }

    /// <summary>图标用的部件 ID：第一张有效的图</summary>
    public int IconPartId
    {
        get
        {
            if (parts == null) return 0;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i] != null && parts[i].partId > 0) return parts[i].partId;
            }
            return 0;
        }
    }

    /// <summary>图标（从部件表取第一张有效的图）</summary>
    public Sprite GetIcon()
    {
        UnitPartTable table = UnitPartTable.Instance;
        if (table == null || parts == null) return null;

        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i] != null && parts[i].partId > 0) return table.GetSprite(parts[i].partId, parts[i].nodeType);
        }
        return null;
    }
}

/// <summary>
/// 装备表：所有装备的图片、可穿戴职业、数值。
/// 资产位置：Resources/EquipmentTable.asset，用 Tools/Unit/装备编辑器 编辑。
/// 图片不直接引用 Sprite，只记部件表 ID，装备表本身很小，不会把图都带进内存。
/// </summary>
[CreateAssetMenu(fileName = "EquipmentTable", menuName = "Unit/装备表")]
public class EquipmentTable : ScriptableObject
{
    public const string ResourcePath = "EquipmentTable";

    public List<EquipmentData> items = new List<EquipmentData>();

    private Dictionary<int, EquipmentData> byId;

    private static EquipmentTable instance;

    public static EquipmentTable Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<EquipmentTable>(ResourcePath);
            return instance;
        }
    }

    private void OnEnable()
    {
        byId = null;
    }

    /// <summary>编辑器里改完条目后调用，让下次查询重建索引</summary>
    public void Invalidate()
    {
        byId = null;
    }

    public EquipmentData Get(int id)
    {
        if (byId == null)
        {
            byId = new Dictionary<int, EquipmentData>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && !byId.ContainsKey(items[i].id)) byId.Add(items[i].id, items[i]);
                }
            }
        }

        EquipmentData data;
        return byId.TryGetValue(id, out data) ? data : null;
    }

    /// <summary>某个职业能穿的全部装备（slot = None 不限装备位）</summary>
    public List<EquipmentData> GetUsable(CareerType career, UnitNodeType slot = UnitNodeType.None)
    {
        List<EquipmentData> list = new List<EquipmentData>();
        if (items == null) return list;

        for (int i = 0; i < items.Count; i++)
        {
            EquipmentData item = items[i];
            if (item == null || !item.IsUsableBy(career)) continue;
            if (slot != UnitNodeType.None && item.slot != slot) continue;
            list.Add(item);
        }
        return list;
    }

    /// <summary>下一个没用过的 ID</summary>
    public int NextId()
    {
        int max = 0;
        if (items != null)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].id > max) max = items[i].id;
            }
        }
        return max + 1;
    }
}
