#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 按 Resources/UnitParts/Armor/{类别}/ 和 Resources/UnitParts/Helmet/{类别}/ 下的图生成护甲、头盔，写进装备表（EquipmentTable）。
/// 菜单：Tools/Unit/生成护甲和头盔装备
///
///   · 类别 = 图片所在的文件夹名（ChosunSet / Elf / Legacy …），不限职业
///   · 护甲：一张切成 Body / Left / Right 的图 = 一件；
///     分开存的 Armor_Body_x / Armor_Left_x / Armor_Right_x 三张图合成一件
///   · 头盔：一张图 = 一件
///   · 装备 ID：护甲 8000–8499 = 部件表 ID；头盔 9000–9499 = 部件表 ID + 2000
///     （不直接用 7000 段：删掉的旧职业装备用过，旧存档里可能还有）。和武器（1000–6999）不冲突
///
/// 已经生成过的重新生成时只更新图片和类别，名称 / 描述 / 职业 / 数值 / 隐藏头发保留手工修改；
/// 图被删掉的会从表里移除。区间外的装备不动。
/// 同时导出 Assets/ArmorEquipmentTable.csv、Assets/HelmetEquipmentTable.csv 方便查看。
/// </summary>
public static class WearEquipmentGenerator
{
    private const string TablePath = "Assets/Resources/EquipmentTable.asset";
    private const string PartTablePath = "Assets/Resources/UnitPartTable.asset";
    private const int IdSpan = 500;   // 和部件表每个分类的 ID 区间一样大

    /// <summary>一类装备：部件分类、装备位、ID 区间、新装备的占位数值（之后在装备编辑器里逐件调）</summary>
    private class Kind
    {
        public string category;
        public UnitNodeType slot;
        public UnitNodeType[] nodes;
        public int firstId;
        public EquipStats stats;
        public string csvPath;
    }

    private static readonly Kind[] Kinds =
    {
        new Kind
        {
            category = "Armor", slot = UnitNodeType.Armor, firstId = 8000,
            nodes = new[] { UnitNodeType.Armor, UnitNodeType.ShoulderLeft, UnitNodeType.ShoulderRight },
            stats = new EquipStats { maxHp = 10, attack = 0, defense = 3 },
            csvPath = "Assets/ArmorEquipmentTable.csv"
        },
        new Kind
        {
            category = "Helmet", slot = UnitNodeType.Helmet, firstId = 9000,
            nodes = new[] { UnitNodeType.Helmet },
            stats = new EquipStats { maxHp = 5, attack = 0, defense = 2 },
            csvPath = "Assets/HelmetEquipmentTable.csv"
        },
    };

    [MenuItem("Tools/Unit/生成护甲和头盔装备")]
    public static void Generate()
    {
        UnitPartTable parts = AssetDatabase.LoadAssetAtPath<UnitPartTable>(PartTablePath);
        EquipmentTable table = AssetDatabase.LoadAssetAtPath<EquipmentTable>(TablePath);
        if (parts == null || table == null)
        {
            Debug.LogError("护甲和头盔装备：找不到部件表或装备表（" + PartTablePath + " / " + TablePath + "）");
            return;
        }
        parts.BuildIndex();
        if (table.items == null) table.items = new List<EquipmentData>();

        Undo.RecordObject(table, "生成护甲和头盔装备");

        string summary = "";
        for (int k = 0; k < Kinds.Length; k++)
        {
            Kind kind = Kinds[k];
            List<EquipmentData> generated = GenerateKind(table, parts, kind);
            WriteCsv(kind, generated, parts);
            summary += UnitNodeTypeUtil.GetDisplayName(kind.slot) + " " + generated.Count + " 件 ";
        }

        table.items.Sort((a, b) => a.id.CompareTo(b.id));
        table.Invalidate();
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();

        Debug.Log("护甲和头盔装备已生成：" + summary + "→ " + TablePath);
    }

    // 重新生成一类装备，换掉表里这个 ID 区间的内容
    private static List<EquipmentData> GenerateKind(EquipmentTable table, UnitPartTable parts, Kind kind)
    {
        Dictionary<int, EquipmentData> old = new Dictionary<int, EquipmentData>();
        List<EquipmentData> result = new List<EquipmentData>();
        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            if (item == null) continue;
            if (item.id >= kind.firstId && item.id < kind.firstId + IdSpan) old[item.id] = item;
            else result.Add(item);
        }

        int idOffset = kind.firstId - UnitPartTable.GetCategoryBase(kind.category);
        List<EquipmentData> generated = new List<EquipmentData>();
        List<UnitPartTable.Entry> entries = parts.GetCategory(kind.category);
        for (int i = 0; i < entries.Count; i++)
        {
            UnitPartTable.Entry entry = entries[i];

            // 单独的肩甲图并进同编号的 Armor_Body_x，不单独成一件
            if (FindSibling(parts, entry, "_Left_", "_Body_") != null || FindSibling(parts, entry, "_Right_", "_Body_") != null) continue;

            List<EquipPart> equipParts = BuildParts(parts, entry, kind);
            if (equipParts.Count == 0)
            {
                Debug.LogWarning("护甲和头盔装备：" + entry.path + " 里没有可用的图，已跳过");
                continue;
            }

            int id = entry.id + idOffset;
            EquipmentData item;
            if (!old.TryGetValue(id, out item))
            {
                item = new EquipmentData
                {
                    id = id,
                    displayName = MakeName(entry),
                    description = "【" + entry.pack + "】" + UnitNodeTypeUtil.GetDisplayName(kind.slot),
                    stats = kind.stats
                };
            }
            item.slot = kind.slot;
            item.category = entry.pack;
            item.parts = equipParts;
            generated.Add(item);
        }

        result.AddRange(generated);
        table.items = result;
        return generated;
    }

    // 头盔只有一块；护甲是胸甲 + 左右肩甲，图里没有的部位不加
    private static List<EquipPart> BuildParts(UnitPartTable parts, UnitPartTable.Entry entry, Kind kind)
    {
        UnitPartTable.Entry left = FindSibling(parts, entry, "_Body_", "_Left_");
        UnitPartTable.Entry right = FindSibling(parts, entry, "_Body_", "_Right_");
        bool separate = entry.name.Contains("_Body_");   // 分开存的图：肩甲只认同编号的 Left / Right

        List<EquipPart> list = new List<EquipPart>();
        for (int n = 0; n < kind.nodes.Length; n++)
        {
            UnitNodeType node = kind.nodes[n];
            UnitPartTable.Entry source = entry;
            if (separate && node == UnitNodeType.ShoulderLeft) source = left;
            else if (separate && node == UnitNodeType.ShoulderRight) source = right;

            if (source == null || parts.GetSprite(source.id, node) == null) continue;
            // 没切块的单图只当胸甲
            if (!separate && node != kind.slot && parts.GetSprite(source.id, node) == parts.GetSprite(source.id, kind.slot)) continue;

            list.Add(new EquipPart { nodeType = node, partId = source.id });
        }
        return list;
    }

    // 同一文件夹里把文件名中的 from 换成 to 的那张图；没有返回 null
    private static UnitPartTable.Entry FindSibling(UnitPartTable parts, UnitPartTable.Entry entry, string from, string to)
    {
        if (!entry.name.Contains(from)) return null;
        string folder = entry.path.Substring(0, entry.path.Length - entry.name.Length);
        return parts.FindByPath(folder + entry.name.Replace(from, to));
    }

    // ChosunSet/Armor_Body_001 → "ChosunSet 001"；RetroHeroes/Armor_Archer_1 → "RetroHeroes Archer 1"
    private static string MakeName(UnitPartTable.Entry entry)
    {
        string text = Regex.Replace(entry.name, "Armor|Helmet|Body|New|Normal", "");
        StringBuilder sb = new StringBuilder(entry.pack);
        foreach (string token in text.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries))
        {
            // 和类别重复的词（Elf / Orc …）不再写一遍
            if (token.Length >= 3 && entry.pack.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) continue;
            sb.Append(' ').Append(token);
        }
        return sb.ToString();
    }

    private static void WriteCsv(Kind kind, List<EquipmentData> items, UnitPartTable parts)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("装备ID,类别,名称,最大生命,攻击力,防御力,部位,Resources路径");
        for (int i = 0; i < items.Count; i++)
        {
            EquipmentData item = items[i];
            List<string> nodes = new List<string>();
            for (int p = 0; p < item.parts.Count; p++) nodes.Add(UnitNodeTypeUtil.GetDisplayName(item.parts[p].nodeType));

            sb.AppendLine(string.Join(",", new[]
            {
                item.id.ToString(), item.category, item.displayName.Replace(',', '，'),
                item.stats.maxHp.ToString(), item.stats.attack.ToString(), item.stats.defense.ToString(),
                string.Join(" ", nodes.ToArray()), parts.GetEntry(item.IconPartId).path
            }));
        }
        File.WriteAllText(kind.csvPath, sb.ToString(), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(kind.csvPath);
    }
}
#endif
