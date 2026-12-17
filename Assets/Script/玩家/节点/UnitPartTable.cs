using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 换装部件表：每个部件 Sprite 对应一个固定的数字 ID。
/// 资产位置：Resources/UnitPartTable.asset（由 Tools/Unit/生成部件表 重新生成）
///
/// ID 采用"分类区间"：
///   Body 1000 / Hair 2000 / Eyes 3000 / FaceHair 4000 / Cloth 5000
///   Pant 6000 / Helmet 7000 / Armor 8000 / Back 9000
///   Weapons/Sword 10000 / Axe 10500 / Bow 11000 / Shield 11500
///   Spear 12000 / Wand 12500 / Hammer 13000 / Dagger 13500
///   Mace 14000 / Others 14500 / Mount/Body 20000
/// </summary>
[CreateAssetMenu(fileName = "UnitPartTable", menuName = "Unit/部件表")]
public class UnitPartTable : ScriptableObject
{
    [System.Serializable]
    public class Entry
    {
        public int id;            // 数字 ID（存档只存这个）
        public string name;       // Sprite 名
        public string path;       // Resources 相对路径（不含扩展名）
        public string category;   // Body / Hair / ... / Weapons/Sword
        public string pack;       // ChosunSet / Elf / Legacy ...
    }

    public List<Entry> entries = new List<Entry>();

    private Dictionary<int, Entry> byId;
    private Dictionary<string, Entry> byPath;
    private Dictionary<string, List<Entry>> byName;
    private Dictionary<int, Sprite> spriteCache;
    private Dictionary<int, Sprite[]> sheetCache;

    private static UnitPartTable instance;

    public static UnitPartTable Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<UnitPartTable>("UnitPartTable");
                if (instance != null) instance.BuildIndex();
            }
            return instance;
        }
    }

    private void OnEnable()
    {
        BuildIndex();
    }

    /// <summary>重建 ID / 路径索引。</summary>
    public void BuildIndex()
    {
        if (entries == null) entries = new List<Entry>();

        byId = new Dictionary<int, Entry>(entries.Count);
        byPath = new Dictionary<string, Entry>(entries.Count);
        byName = new Dictionary<string, List<Entry>>(entries.Count);
        spriteCache = new Dictionary<int, Sprite>(entries.Count);
        sheetCache = new Dictionary<int, Sprite[]>();

        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e == null) continue;

            if (!byId.ContainsKey(e.id)) byId.Add(e.id, e);
            if (!string.IsNullOrEmpty(e.path) && !byPath.ContainsKey(e.path)) byPath.Add(e.path, e);

            if (!string.IsNullOrEmpty(e.name))
            {
                List<Entry> sameName;
                if (!byName.TryGetValue(e.name, out sameName))
                {
                    sameName = new List<Entry>(1);
                    byName.Add(e.name, sameName);
                }
                sameName.Add(e);
            }
        }
    }

    /// <summary>按数字 ID 取条目。</summary>
    public Entry GetEntry(int id)
    {
        if (byId == null) BuildIndex();
        Entry e;
        return byId.TryGetValue(id, out e) ? e : null;
    }

    /// <summary>按 Resources 路径取条目。</summary>
    public Entry FindByPath(string path)
    {
        if (byPath == null) BuildIndex();
        Entry e;
        return (!string.IsNullOrEmpty(path) && byPath.TryGetValue(path, out e)) ? e : null;
    }

    /// <summary>
    /// 由 Sprite 反查条目（存档记录身上穿的是哪个部件时用）。
    /// 不同包里有同名 Sprite，所以先按名字找候选，再比对是不是同一张图；不在部件表里返回 null。
    /// </summary>
    public Entry FindBySprite(Sprite sprite)
    {
        if (sprite == null) return null;
        if (byName == null) BuildIndex();

        List<Entry> candidates;
        if (!byName.TryGetValue(sprite.name, out candidates)) return null;

        for (int i = 0; i < candidates.Count; i++)
        {
            if (GetSprite(candidates[i]) == sprite) return candidates[i];
        }
        return null;
    }

    /// <summary>按数字 ID 取 Sprite（带缓存）。</summary>
    public Sprite GetSprite(int id)
    {
        Entry e = GetEntry(id);
        return e == null ? null : GetSprite(e);
    }

    /// <summary>取条目对应的 Sprite（带缓存）。</summary>
    public Sprite GetSprite(Entry e)
    {
        if (e == null || string.IsNullOrEmpty(e.path)) return null;
        if (spriteCache == null) spriteCache = new Dictionary<int, Sprite>();

        Sprite sprite;
        if (spriteCache.TryGetValue(e.id, out sprite)) return sprite;

        sprite = Resources.Load<Sprite>(e.path);
        if (sprite == null)
            Debug.LogWarning("UnitPartTable: 找不到 Sprite " + e.path + "（id=" + e.id + "）");

        spriteCache[e.id] = sprite;
        return sprite;
    }

    /// <summary>
    /// 按数字 ID 取穿到某种节点上的 Sprite。
    /// 护甲图大多是一张图切成 Body / Left / Right 三块，护甲取 Body，左右肩甲取 Left / Right；
    /// 这张图里没有对应的块返回 null。没切块的图和其它节点类型等同 GetSprite(id)。
    /// </summary>
    public Sprite GetSprite(int id, UnitNodeType nodeType)
    {
        string block;
        switch (nodeType)
        {
            case UnitNodeType.Armor: block = "Body"; break;
            case UnitNodeType.ShoulderLeft: block = "Left"; break;
            case UnitNodeType.ShoulderRight: block = "Right"; break;
            default: return GetSprite(id);
        }

        Entry e = GetEntry(id);
        if (e == null || string.IsNullOrEmpty(e.path)) return null;
        if (sheetCache == null) sheetCache = new Dictionary<int, Sprite[]>();

        Sprite[] sheet;
        if (!sheetCache.TryGetValue(id, out sheet))
        {
            sheet = Resources.LoadAll<Sprite>(e.path);
            sheetCache[id] = sheet;
        }

        for (int i = 0; i < sheet.Length; i++)
        {
            if (sheet[i].name == block) return sheet[i];
        }

        // 没切块的单图：Sprite 名就是文件名
        return sheet.Length == 1 && sheet[0].name == e.name ? sheet[0] : null;
    }

    /// <summary>取某个分类下的所有条目。</summary>
    public List<Entry> GetCategory(string category)
    {
        List<Entry> list = new List<Entry>();
        if (string.IsNullOrEmpty(category)) return list;

        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e != null && e.category == category) list.Add(e);
        }
        return list;
    }

    /// <summary>取某分类的起始 ID（区间判断用）。</summary>
    public static int GetCategoryBase(string category)
    {
        switch (category)
        {
            case "Body": return 1000;
            case "Hair": return 2000;
            case "Eyes": return 3000;
            case "FaceHair": return 4000;
            case "Cloth": return 5000;
            case "Pant": return 6000;
            case "Helmet": return 7000;
            case "Armor": return 8000;
            case "Back": return 9000;
            case "Weapons/Sword": return 10000;
            case "Weapons/Axe": return 10500;
            case "Weapons/Bow": return 11000;
            case "Weapons/Shield": return 11500;
            case "Weapons/Spear": return 12000;
            case "Weapons/Wand": return 12500;
            case "Weapons/Hammer": return 13000;
            case "Weapons/Dagger": return 13500;
            case "Weapons/Mace": return 14000;
            case "Weapons/Others": return 14500;
            case "Mount/Body": return 20000;
            default: return 30000;
        }
    }
}
