#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// UnitPlayer 检查器扩展：
/// 在 Hierarchy 里选中节点（可多选）→ 点「添加选中节点」，手动维护 unitNodes 列表。
/// </summary>
[CustomEditor(typeof(UnitPlayer))]
public class UnitPlayerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        UnitPlayer player = (UnitPlayer)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("节点快捷操作", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("添加选中节点", GUILayout.Height(24)))
            {
                AddSelected(player, player.unitNodes, "unitNodes");
            }

            if (GUILayout.Button("同步数据", GUILayout.Height(24)))
            {
                Undo.RecordObject(player, "Sync UnitNodes");
                player.SyncNodes();
                EditorUtility.SetDirty(player);
            }
        }

        if (GUILayout.Button("清空列表"))
        {
            if (EditorUtility.DisplayDialog("清空节点列表", "确定要清空 unitNodes 吗？", "清空", "取消"))
            {
                Undo.RecordObject(player, "Clear UnitNodes");
                if (player.unitNodes == null) player.unitNodes = new List<UnitNode>();
                player.unitNodes.Clear();
                EditorUtility.SetDirty(player);
            }
        }

        if (GUILayout.Button("自动识别类型（未指定的）"))
        {
            Undo.RecordObject(player, "Guess UnitNodeTypes");
            int count = GuessTypes(player);
            EditorUtility.SetDirty(player);
            Debug.Log($"UnitPlayer：识别了 {count} 个节点类型", player);
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("身体节点快捷操作", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("添加选中身体节点", GUILayout.Height(24)))
            {
                AddSelected(player, player.bodyNodes, "bodyNodes");
            }

            if (GUILayout.Button("同步身体数据", GUILayout.Height(24)))
            {
                Undo.RecordObject(player, "Sync BodyNodes");
                player.SyncBodyNodes();
                EditorUtility.SetDirty(player);
            }
        }

        if (GUILayout.Button("清空身体列表"))
        {
            if (EditorUtility.DisplayDialog("清空身体节点列表", "确定要清空 bodyNodes 吗？", "清空", "取消"))
            {
                Undo.RecordObject(player, "Clear BodyNodes");
                if (player.bodyNodes == null) player.bodyNodes = new List<UnitNode>();
                player.bodyNodes.Clear();
                EditorUtility.SetDirty(player);
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "添加方式：在 Hierarchy 里选中节点（可按住 Ctrl 多选）→ 点对应列表的「添加」按钮。\n" +
            "unitNodes = 换装节点；bodyNodes = 身体节点（Body / Head / Eyes / Hair 等），两个列表分开管理。\n" +
            "只有带 SpriteRenderer 的节点会被加入；重复的会自动跳过。\n" +
            "列表顺序就是 NodeList 里的显示顺序，可直接拖拽调整。",
            MessageType.Info);
    }

    private static void AddSelected(UnitPlayer player, List<UnitNode> list, string listName)
    {
        if (list == null)
        {
            Debug.LogWarning($"UnitPlayer：{listName} 为空");
            return;
        }
        if (Selection.transforms == null || Selection.transforms.Length == 0)
        {
            Debug.LogWarning("没有选中任何物体：请先在 Hierarchy 里选中节点");
            return;
        }

        Undo.RecordObject(player, "Add " + listName);

        HashSet<Transform> exists = new HashSet<Transform>();
        for (int i = 0; i < list.Count; i++)
        {
            UnitNode node = list[i];
            if (node != null && node.NodeTransform != null) exists.Add(node.NodeTransform);
        }

        int added = 0;
        int skipped = 0;

        for (int i = 0; i < Selection.transforms.Length; i++)
        {
            Transform t = Selection.transforms[i];
            if (t == null || exists.Contains(t))
            {
                skipped++;
                continue;
            }

            SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                skipped++;
                continue;
            }

            UnitNode entry = new UnitNode
            {
                NodeName = t.name,
                NodeSprite = sr.sprite,
                NodeTransform = t
            };
            entry.SyncColor();   // 记录节点当前颜色

            list.Add(entry);

            exists.Add(t);
            added++;
        }

        EditorUtility.SetDirty(player);
        Debug.Log($"UnitPlayer：向 {listName} 添加 {added} 个节点，跳过 {skipped} 个（无 SpriteRenderer 或重复）", player);
    }

    private static int GuessTypes(UnitPlayer player)
    {
        if (player.unitNodes == null) return 0;

        int count = 0;
        for (int i = 0; i < player.unitNodes.Count; i++)
        {
            UnitNode node = player.unitNodes[i];
            if (node == null || node.NodeTransform == null) continue;
            if (node.NodeType != UnitNodeType.None) continue;

            UnitNodeType type = UnitNodeTypeUtil.GuessFromName(node.NodeTransform.name);
            if (type == UnitNodeType.None) continue;

            node.NodeType = type;
            count++;
        }
        return count;
    }
}
#endif
