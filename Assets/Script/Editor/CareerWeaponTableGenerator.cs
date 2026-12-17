#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 按 Resources/Weapon/{职业}/{类型}/ 下的武器图，生成五个职业的武器装备，写进装备表（EquipmentTable）。
///   Warrior / Samurai / Ranger / Mage / Summoner 五个文件夹 → 只能该职业装备的武器
///   Shared/Shield → 所有职业都能用的盾牌（暂时关闭，见 IncludeShields）
///   Props（啤酒、笔记本之类的道具）不生成
///
/// 装备 ID 按职业分段，同一张图重新生成时保留原 ID（存档只存 ID）：
///   战士 1000 / 武士 2000 / 游侠 3000 / 法师 4000 / 召唤师 5000 / 盾牌 6000
/// 这些区间以外的装备（手工建的头盔、护甲等）不会被改动。
///
/// 品质按同类武器的文件名顺序分五档（普通→传说），数值 = 类型基础值 × 品质倍率。
/// 生成后可以在 Tools/Unit/装备编辑器 里逐件微调；重新生成会覆盖这些区间里的数值。
/// 同时导出 Assets/CareerWeaponTable.csv 方便查看。
/// </summary>
public static class CareerWeaponTableGenerator
{
    private const string TablePath = "Assets/Resources/EquipmentTable.asset";
    private const string CsvPath = "Assets/CareerWeaponTable.csv";

    private const int ManagedMin = 1000;
    private const int ManagedMax = 7000;   // 不含
    private const int BlockSize = 1000;
    private const int ShieldBlock = 6000;

    // 盾牌暂时不用。要恢复：改成 true 再执行一次菜单，装备 ID 和原来一样（6001 起）
    private static readonly bool IncludeShields = false;

    private static readonly string[] TierNames = { "普通", "精良", "稀有", "史诗", "传说" };
    private static readonly float[] TierScale = { 1f, 1.5f, 2f, 2.5f, 3f };

    /// <summary>一个职业文件夹：对应的职业和装备 ID 起点</summary>
    private class CareerFolder
    {
        public string pack;
        public CareerType career;
        public int block;
        public CareerFolder(string pack, CareerType career, int block) { this.pack = pack; this.career = career; this.block = block; }
    }

    /// <summary>某职业的某类武器：名字和基础数值</summary>
    private class WeaponKind
    {
        public string label;
        public int hp, attack, defense;
        public WeaponKind(string label, int hp, int attack, int defense) { this.label = label; this.hp = hp; this.attack = attack; this.defense = defense; }
    }

    // 顺序也是表里的排列顺序
    private static readonly CareerFolder[] Careers =
    {
        new CareerFolder("Warrior", CareerType.Warrior, 1000),
        new CareerFolder("Samurai", CareerType.Samurai, 2000),
        new CareerFolder("Ranger", CareerType.Ranger, 3000),
        new CareerFolder("Mage", CareerType.Mage, 4000),
        new CareerFolder("Summoner", CareerType.Summoner, 5000),
    };

    // 类型顺序（同一职业内按这个顺序排）
    private static readonly string[] CategoryOrder =
    {
        "Weapons/Sword", "Weapons/Axe", "Weapons/Hammer", "Weapons/Mace",
        "Weapons/Spear", "Weapons/Bow", "Weapons/Dagger", "Weapons/Wand"
    };

    // key = 职业文件夹 + "|" + 部件分类；数值是「普通」品质的基础值
    private static readonly Dictionary<string, WeaponKind> Kinds = new Dictionary<string, WeaponKind>
    {
        { "Warrior|Weapons/Sword",  new WeaponKind("长剑",   0,  8, 2) },
        { "Warrior|Weapons/Axe",    new WeaponKind("战斧",   0, 11, 0) },
        { "Warrior|Weapons/Hammer", new WeaponKind("战锤",  10, 12, 0) },
        { "Warrior|Weapons/Mace",   new WeaponKind("钉锤",   0,  9, 3) },
        { "Samurai|Weapons/Sword",  new WeaponKind("武士刀", 0, 10, 0) },
        { "Samurai|Weapons/Spear",  new WeaponKind("长枪",  10,  9, 0) },
        { "Ranger|Weapons/Bow",     new WeaponKind("长弓",   0,  9, 0) },
        { "Ranger|Weapons/Dagger",  new WeaponKind("匕首",   0,  7, 1) },
        { "Mage|Weapons/Wand",      new WeaponKind("法杖",   0, 10, 0) },
        { "Summoner|Weapons/Wand",  new WeaponKind("召唤杖", 15, 7, 0) },
    };

    private static readonly WeaponKind ShieldKind = new WeaponKind("盾牌", 10, 0, 4);

    [MenuItem("Tools/Unit/生成职业武器表")]
    public static void Generate()
    {
        UnitPartTable parts = AssetDatabase.LoadAssetAtPath<UnitPartTable>("Assets/Resources/UnitPartTable.asset");
        if (parts == null || parts.entries == null)
        {
            Debug.LogError("找不到部件表，先执行 Tools/Unit/生成部件表");
            return;
        }

        EquipmentTable table = AssetDatabase.LoadAssetAtPath<EquipmentTable>(TablePath);
        if (table == null)
        {
            table = ScriptableObject.CreateInstance<EquipmentTable>();
            AssetDatabase.CreateAsset(table, TablePath);
        }
        if (table.items == null) table.items = new List<EquipmentData>();

        Undo.RecordObject(table, "生成职业武器表");

        // 旧的武器装备：部件 ID → 装备 ID（保留 ID）
        Dictionary<int, int> oldIdByPart = new Dictionary<int, int>();
        List<EquipmentData> kept = new List<EquipmentData>();
        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            if (item == null) continue;
            if (item.id >= ManagedMin && item.id < ManagedMax)
            {
                int partId = item.IconPartId;
                if (partId > 0 && !oldIdByPart.ContainsKey(partId)) oldIdByPart.Add(partId, item.id);
            }
            else
            {
                kept.Add(item);
            }
        }

        List<EquipmentData> generated = new List<EquipmentData>();
        List<string[]> csvRows = new List<string[]>();

        // 五个职业
        for (int c = 0; c < Careers.Length; c++)
        {
            CareerFolder career = Careers[c];
            List<List<UnitPartTable.Entry>> groups = new List<List<UnitPartTable.Entry>>();
            List<WeaponKind> groupKinds = new List<WeaponKind>();

            for (int k = 0; k < CategoryOrder.Length; k++)
            {
                WeaponKind kind;
                if (!Kinds.TryGetValue(career.pack + "|" + CategoryOrder[k], out kind)) continue;
                List<UnitPartTable.Entry> list = Collect(parts, career.pack, CategoryOrder[k]);
                if (list.Count == 0) continue;
                groups.Add(list);
                groupKinds.Add(kind);
            }

            WarnUnknown(parts, career.pack);
            Build(groups, groupKinds, career.block, UnitNodeType.Weapon, career.career, true,
                  CareerTypeUtil.GetDisplayName(career.career), oldIdByPart, generated, csvRows);
        }

        // 通用盾牌
        if (IncludeShields)
        {
            List<UnitPartTable.Entry> shields = Collect(parts, "Shared", "Weapons/Shield");
            Build(new List<List<UnitPartTable.Entry>> { shields }, new List<WeaponKind> { ShieldKind }, ShieldBlock,
                  UnitNodeType.Shield, CareerType.Warrior, false, "通用", oldIdByPart, generated, csvRows);
        }

        kept.AddRange(generated);
        kept.Sort((a, b) => a.id.CompareTo(b.id));
        table.items = kept;
        table.Invalidate();

        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();

        WriteCsv(csvRows);
        Debug.Log("职业武器表已生成：" + generated.Count + " 件 → " + TablePath + " / " + CsvPath);
    }

    private static List<UnitPartTable.Entry> Collect(UnitPartTable parts, string pack, string category)
    {
        List<UnitPartTable.Entry> list = new List<UnitPartTable.Entry>();
        for (int i = 0; i < parts.entries.Count; i++)
        {
            UnitPartTable.Entry e = parts.entries[i];
            if (e == null || e.pack != pack || e.category != category) continue;
            if (string.IsNullOrEmpty(e.path) || !e.path.StartsWith("Weapon/", StringComparison.Ordinal)) continue;
            list.Add(e);
        }
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list;
    }

    private static void WarnUnknown(UnitPartTable parts, string pack)
    {
        HashSet<string> warned = new HashSet<string>();
        for (int i = 0; i < parts.entries.Count; i++)
        {
            UnitPartTable.Entry e = parts.entries[i];
            if (e == null || e.pack != pack || e.path == null || !e.path.StartsWith("Weapon/", StringComparison.Ordinal)) continue;
            if (Kinds.ContainsKey(pack + "|" + e.category) || !warned.Add(e.category)) continue;
            Debug.LogWarning("职业武器表：" + pack + " 下的 " + e.category + " 没有配置类型名和数值，已跳过（在 CareerWeaponTableGenerator.Kinds 里加一行）");
        }
    }

    private static void Build(List<List<UnitPartTable.Entry>> groups, List<WeaponKind> kinds, int block,
                              UnitNodeType slot, CareerType career, bool limitCareer, string careerLabel,
                              Dictionary<int, int> oldIdByPart, List<EquipmentData> output, List<string[]> csvRows)
    {
        // 先占住保留下来的旧 ID
        HashSet<int> used = new HashSet<int>();
        for (int g = 0; g < groups.Count; g++)
        {
            for (int i = 0; i < groups[g].Count; i++)
            {
                int oldId;
                if (oldIdByPart.TryGetValue(groups[g][i].id, out oldId) && oldId >= block && oldId < block + BlockSize)
                    used.Add(oldId);
            }
        }

        int next = block + 1;
        for (int g = 0; g < groups.Count; g++)
        {
            List<UnitPartTable.Entry> list = groups[g];
            WeaponKind kind = kinds[g];

            for (int i = 0; i < list.Count; i++)
            {
                UnitPartTable.Entry part = list[i];

                int id;
                if (!oldIdByPart.TryGetValue(part.id, out id) || id < block || id >= block + BlockSize)
                {
                    while (used.Contains(next)) next++;
                    if (next >= block + BlockSize)
                    {
                        Debug.LogError("职业武器表：" + careerLabel + " 的装备 ID 区间已用完");
                        return;
                    }
                    id = next;
                    used.Add(id);
                }

                int tier = list.Count <= 1 ? 0 : Mathf.Min(TierNames.Length - 1, i * TierNames.Length / list.Count);
                float scale = TierScale[tier];

                EquipmentData item = new EquipmentData
                {
                    id = id,
                    displayName = TierNames[tier] + careerLabel + kind.label + " " + (i + 1).ToString("00"),
                    description = "【" + TierNames[tier] + "】" + careerLabel + (slot == UnitNodeType.Shield ? "盾牌" : "武器") + " · " + kind.label,
                    slot = slot,
                    stats = new EquipStats
                    {
                        maxHp = Mathf.RoundToInt(kind.hp * scale),
                        attack = Mathf.RoundToInt(kind.attack * scale),
                        defense = Mathf.RoundToInt(kind.defense * scale),
                    }
                };
                item.parts.Add(new EquipPart { nodeType = slot, partId = part.id });
                if (limitCareer) item.careers.Add(career);

                output.Add(item);
                csvRows.Add(new[]
                {
                    item.id.ToString(), careerLabel, kind.label, TierNames[tier], item.displayName,
                    part.id.ToString(), slot == UnitNodeType.Shield ? "盾牌" : "武器",
                    item.stats.maxHp.ToString(), item.stats.attack.ToString(), item.stats.defense.ToString(), part.path
                });
            }
        }
    }

    private static void WriteCsv(List<string[]> rows)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("装备ID,职业,类型,品质,名称,部件ID,装备位,最大生命,攻击力,防御力,Resources路径");
        for (int i = 0; i < rows.Count; i++) sb.AppendLine(string.Join(",", rows[i]));
        File.WriteAllText(CsvPath, sb.ToString(), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(CsvPath);
    }
}
#endif
