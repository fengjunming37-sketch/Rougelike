#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 扫描 Resources/UnitParts 下的所有 Sprite，生成/更新 UnitPartTable.asset 和 UnitPartTable.csv。
/// 已存在的条目按路径保留原 ID，新加的 Sprite 追加到所属分类区间末尾。
/// </summary>
public static class UnitPartTableGenerator
{
    private const string SpriteRoot = "Assets/Resources/UnitParts";
    private const string TablePath = "Assets/Resources/UnitPartTable.asset";
    private const string CsvPath = "Assets/UnitPartTable.csv";
    private const string ResourcesPrefix = "Assets/Resources/";
    private const int CategorySpan = 500;

    private static readonly string[] Categories =
    {
        "Body", "Hair", "Eyes", "FaceHair", "Cloth", "Pant", "Helmet", "Armor", "Back",
        "Weapons/Sword", "Weapons/Axe", "Weapons/Bow", "Weapons/Shield", "Weapons/Spear",
        "Weapons/Wand", "Weapons/Hammer", "Weapons/Dagger", "Weapons/Mace", "Weapons/Others",
        "Mount/Body"
    };

    [MenuItem("Tools/Unit/生成部件表")]
    public static void Generate()
    {
        if (!Directory.Exists(SpriteRoot))
        {
            Debug.LogError("找不到目录：" + SpriteRoot);
            return;
        }

        UnitPartTable table = AssetDatabase.LoadAssetAtPath<UnitPartTable>(TablePath);
        if (table == null)
        {
            table = ScriptableObject.CreateInstance<UnitPartTable>();
            AssetDatabase.CreateAsset(table, TablePath);
        }

        // 旧 ID：按路径保留
        Dictionary<string, int> oldIds = new Dictionary<string, int>();
        if (table.entries != null)
        {
            for (int i = 0; i < table.entries.Count; i++)
            {
                UnitPartTable.Entry old = table.entries[i];
                if (old != null && !string.IsNullOrEmpty(old.path)) oldIds[old.path] = old.id;
            }
        }

        // 扫描 Sprite
        string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { SpriteRoot, ResourcesPrefix + "Weapon" });
        List<UnitPartTable.Entry> found = new List<UnitPartTable.Entry>();
        HashSet<string> seenPaths = new HashSet<string>();

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!assetPath.ToLowerInvariant().EndsWith(".png")) continue;
            if (!assetPath.StartsWith(ResourcesPrefix, StringComparison.Ordinal)) continue;

            string rel = assetPath.Substring(ResourcesPrefix.Length);              // UnitParts/Armor/ChosunSet/x.png
            string dir = Path.GetDirectoryName(rel);
            if (dir == null) continue;
            dir = dir.Replace('\\', '/');
            string[] segs = dir.Split('/');

            string category, pack;
            if (!Classify(segs, out category, out pack))
            {
                Debug.LogWarning("未识别的部件目录：" + assetPath);
                continue;
            }

            string resPath = rel.Substring(0, rel.Length - 4);                      // 去掉 .png
            if (!seenPaths.Add(resPath)) continue;

            found.Add(new UnitPartTable.Entry
            {
                name = Path.GetFileNameWithoutExtension(assetPath),
                path = resPath,
                category = category,
                pack = pack
            });
        }

        // 按分类分组
        Dictionary<string, List<UnitPartTable.Entry>> grouped = new Dictionary<string, List<UnitPartTable.Entry>>();
        for (int i = 0; i < found.Count; i++)
        {
            UnitPartTable.Entry e = found[i];
            List<UnitPartTable.Entry> list;
            if (!grouped.TryGetValue(e.category, out list))
            {
                list = new List<UnitPartTable.Entry>();
                grouped[e.category] = list;
            }
            list.Add(e);
        }

        List<UnitPartTable.Entry> result = new List<UnitPartTable.Entry>(found.Count);

        for (int c = 0; c < Categories.Length; c++)
        {
            string category = Categories[c];
            List<UnitPartTable.Entry> list;
            if (!grouped.TryGetValue(category, out list) || list.Count == 0) continue;

            list.Sort(CompareEntry);

            int baseId = UnitPartTable.GetCategoryBase(category);
            HashSet<int> used = new HashSet<int>();

            // 1) 保留旧 ID
            for (int i = 0; i < list.Count; i++)
            {
                UnitPartTable.Entry e = list[i];
                int oldId;
                if (oldIds.TryGetValue(e.path, out oldId) &&
                    oldId >= baseId && oldId < baseId + CategorySpan && used.Add(oldId))
                {
                    e.id = oldId;
                }
            }

            // 2) 新条目取区间内下一个空位
            int next = baseId;
            for (int i = 0; i < list.Count; i++)
            {
                UnitPartTable.Entry e = list[i];
                if (e.id != 0) continue;

                while (used.Contains(next) && next < baseId + CategorySpan) next++;
                if (next >= baseId + CategorySpan)
                {
                    Debug.LogError("分类 " + category + " 的 ID 区间已用完（" + CategorySpan + " 个）");
                    break;
                }

                e.id = next;
                used.Add(next);
            }

            result.AddRange(list);
        }

        result.Sort((a, b) => a.id.CompareTo(b.id));

        table.entries = result;
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        WriteCsv(result);
        Debug.Log("部件表已生成：" + result.Count + " 条 → " + TablePath + " / " + CsvPath);
    }

    private static bool Classify(string[] segs, out string category, out string pack)
    {
        category = null;
        pack = null;

        if (segs.Length == 3 && segs[0] == "Weapon")
        {
            category = "Weapons/" + segs[2];
            pack = segs[1];
            return true;
        }

        if (segs.Length < 3 || segs[0] != "UnitParts") return false;

        if (segs[1] == "Weapons" && segs.Length >= 4)
        {
            category = "Weapons/" + segs[2];
            pack = segs[3];
            return true;
        }

        if (segs[1] == "Mount")
        {
            category = "Mount/Body";
            pack = segs.Length >= 4 ? segs[3] : "";
            return true;
        }

        category = segs[1];
        pack = segs[2];
        return true;
    }

    private static int CompareEntry(UnitPartTable.Entry a, UnitPartTable.Entry b)
    {
        int c = string.CompareOrdinal(a.pack, b.pack);
        return c != 0 ? c : string.CompareOrdinal(a.name, b.name);
    }

    private static void WriteCsv(List<UnitPartTable.Entry> list)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("ID,分类,包,名称,Resources路径");
        for (int i = 0; i < list.Count; i++)
        {
            UnitPartTable.Entry e = list[i];
            sb.Append(e.id).Append(',')
              .Append(Escape(e.category)).Append(',')
              .Append(Escape(e.pack)).Append(',')
              .Append(Escape(e.name)).Append(',')
              .Append(Escape(e.path)).AppendLine();
        }

        File.WriteAllText(CsvPath, sb.ToString(), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(CsvPath);
    }

    private static string Escape(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\n') >= 0)
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
#endif
