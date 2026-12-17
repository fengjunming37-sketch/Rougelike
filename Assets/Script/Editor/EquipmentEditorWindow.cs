#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 装备编辑器（Tools/Unit/装备编辑器）：编辑 Resources/EquipmentTable.asset。
/// 左边装备列表（搜索 / 按职业筛选），右边编辑选中装备的图片、可穿戴职业、数值。
/// 图片从部件表（UnitPartTable）里选：可以直接拖 Sprite，也可以点「从部件表选」按分类挑。
/// </summary>
public class EquipmentEditorWindow : EditorWindow
{
    const string TablePath = "Assets/Resources/EquipmentTable.asset";
    const float ListWidth = 270f;
    const float RowHeight = 44f;

    EquipmentTable table;
    int selected = -1;
    string search = "";
    int careerFilter;          // 0 = 全部，其余 = 职业序号 + 1
    Vector2 listScroll;
    Vector2 detailScroll;

    static UnitNodeType[] nodeTypes;
    static string[] nodeTypeNames;
    static CareerType[] careerTypes;
    static string[] careerFilterNames;

    [MenuItem("Tools/Unit/装备编辑器")]
    public static void Open()
    {
        EquipmentEditorWindow window = GetWindow<EquipmentEditorWindow>("装备编辑器");
        window.minSize = new Vector2(760f, 460f);
        window.Show();
    }

    void OnEnable()
    {
        BuildNames();
        LoadTable();
        Undo.undoRedoPerformed += OnUndoRedo;
    }

    void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
    }

    void OnUndoRedo()
    {
        if (table != null) table.Invalidate();
        Repaint();
    }

    static void BuildNames()
    {
        if (nodeTypes != null) return;

        nodeTypes = (UnitNodeType[])Enum.GetValues(typeof(UnitNodeType));
        nodeTypeNames = new string[nodeTypes.Length];
        for (int i = 0; i < nodeTypes.Length; i++) nodeTypeNames[i] = UnitNodeTypeUtil.GetDisplayName(nodeTypes[i]);

        careerTypes = (CareerType[])Enum.GetValues(typeof(CareerType));
        careerFilterNames = new string[careerTypes.Length + 1];
        careerFilterNames[0] = "全部职业";
        for (int i = 0; i < careerTypes.Length; i++) careerFilterNames[i + 1] = CareerTypeUtil.GetDisplayName(careerTypes[i]);
    }

    void LoadTable()
    {
        table = AssetDatabase.LoadAssetAtPath<EquipmentTable>(TablePath);
        if (table != null) return;

        string[] guids = AssetDatabase.FindAssets("t:EquipmentTable");
        if (guids.Length > 0)
            table = AssetDatabase.LoadAssetAtPath<EquipmentTable>(AssetDatabase.GUIDToAssetPath(guids[0]));
    }

    // ---------------- 界面 ----------------

    void OnGUI()
    {
        BuildNames();

        if (table == null)
        {
            EditorGUILayout.HelpBox("还没有装备表。点下面的按钮创建 " + TablePath, MessageType.Info);
            if (GUILayout.Button("创建装备表", GUILayout.Height(30f))) CreateTable();
            return;
        }

        if (table.items == null) table.items = new List<EquipmentData>();
        if (selected >= table.items.Count) selected = table.items.Count - 1;

        DrawToolbar();

        EditorGUILayout.BeginHorizontal();
        DrawList();
        DrawDetail();
        EditorGUILayout.EndHorizontal();
    }

    void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (GUILayout.Button("新建", EditorStyles.toolbarButton, GUILayout.Width(50f))) AddItem(null);

        using (new EditorGUI.DisabledScope(Selected == null))
        {
            if (GUILayout.Button("复制", EditorStyles.toolbarButton, GUILayout.Width(50f))) AddItem(Selected);
            if (GUILayout.Button("删除", EditorStyles.toolbarButton, GUILayout.Width(50f))) DeleteSelected();
        }

        GUILayout.FlexibleSpace();
        GUILayout.Label("共 " + table.items.Count + " 件", EditorStyles.miniLabel);

        if (GUILayout.Button("定位资产", EditorStyles.toolbarButton, GUILayout.Width(64f))) EditorGUIUtility.PingObject(table);
        if (GUILayout.Button("保存", EditorStyles.toolbarButton, GUILayout.Width(50f))) AssetDatabase.SaveAssets();

        EditorGUILayout.EndHorizontal();
    }

    EquipmentData Selected
    {
        get { return table != null && selected >= 0 && selected < table.items.Count ? table.items[selected] : null; }
    }

    // ---------------- 左：列表 ----------------

    void DrawList()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(ListWidth));

        search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
        careerFilter = EditorGUILayout.Popup(careerFilter, careerFilterNames);

        listScroll = EditorGUILayout.BeginScrollView(listScroll, "box");

        string key = string.IsNullOrEmpty(search) ? null : search.Trim().ToLowerInvariant();
        int shown = 0;

        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            if (item == null || !MatchesFilter(item, key)) continue;

            shown++;
            Rect row = GUILayoutUtility.GetRect(10f, RowHeight, GUILayout.ExpandWidth(true));

            if (i == selected) EditorGUI.DrawRect(row, new Color(0.24f, 0.48f, 0.9f, 0.45f));
            else if (shown % 2 == 0) EditorGUI.DrawRect(row, new Color(1f, 1f, 1f, 0.03f));

            Rect iconRect = new Rect(row.x + 4f, row.y + 4f, RowHeight - 8f, RowHeight - 8f);
            EditorGUI.DrawRect(iconRect, new Color(0f, 0f, 0f, 0.25f));
            DrawSprite(iconRect, item.GetIcon());

            Rect nameRect = new Rect(iconRect.xMax + 6f, row.y + 4f, row.width - iconRect.width - 14f, 18f);
            GUI.Label(nameRect, item.id + "  " + (string.IsNullOrEmpty(item.displayName) ? "（未命名）" : item.displayName), EditorStyles.boldLabel);

            Rect infoRect = new Rect(nameRect.x, nameRect.yMax, nameRect.width, 16f);
            GUI.Label(infoRect, UnitNodeTypeUtil.GetDisplayName(item.slot) + " · " +
                (string.IsNullOrEmpty(item.category) ? "" : item.category + " · ") + CareersText(item) +
                (item.slot == UnitNodeType.Helmet && item.hideHair ? " · 隐藏头发" : ""), EditorStyles.miniLabel);

            if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition))
            {
                selected = i;
                GUI.FocusControl(null);
                Event.current.Use();
                Repaint();
            }
        }

        if (shown == 0) GUILayout.Label(table.items.Count == 0 ? "还没有装备，点左上角「新建」" : "没有符合筛选的装备", EditorStyles.centeredGreyMiniLabel);

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    bool MatchesFilter(EquipmentData item, string key)
    {
        if (careerFilter > 0 && !item.IsUsableBy(careerTypes[careerFilter - 1])) return false;
        if (key == null) return true;

        if (item.id.ToString().Contains(key)) return true;
        if (!string.IsNullOrEmpty(item.category) && item.category.ToLowerInvariant().Contains(key)) return true;
        return !string.IsNullOrEmpty(item.displayName) && item.displayName.ToLowerInvariant().Contains(key);
    }

    static string CareersText(EquipmentData item)
    {
        if (item.careers == null || item.careers.Count == 0) return "全职业";

        string text = "";
        for (int i = 0; i < item.careers.Count; i++)
        {
            if (i > 0) text += " / ";
            text += CareerTypeUtil.GetDisplayName(item.careers[i]);
        }
        return text;
    }

    // ---------------- 右：详情 ----------------

    void DrawDetail()
    {
        EditorGUILayout.BeginVertical();
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);

        EquipmentData item = Selected;
        if (item == null)
        {
            GUILayout.Label("在左边选一件装备，或者点「新建」", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
            return;
        }

        if (item.parts == null) item.parts = new List<EquipPart>();
        if (item.careers == null) item.careers = new List<CareerType>();

        Undo.RecordObject(table, "编辑装备");
        EditorGUI.BeginChangeCheck();

        DrawBasic(item);
        EditorGUILayout.Space(8f);
        DrawParts(item);
        EditorGUILayout.Space(8f);
        DrawCareers(item);
        EditorGUILayout.Space(8f);
        DrawStats(item);

        if (EditorGUI.EndChangeCheck()) MarkDirty();

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    void DrawBasic(EquipmentData item)
    {
        GUILayout.Label("基本信息", EditorStyles.boldLabel);

        item.id = EditorGUILayout.IntField("装备 ID", item.id);
        if (item.id <= 0) EditorGUILayout.HelpBox("装备 ID 要大于 0", MessageType.Error);
        else if (IsDuplicateId(item)) EditorGUILayout.HelpBox("装备 ID 和别的装备重复了，存档按 ID 记装备，必须唯一", MessageType.Error);

        item.displayName = EditorGUILayout.TextField("名称", item.displayName);
        item.category = EditorGUILayout.TextField("类别", item.category);

        EditorGUILayout.LabelField("描述");
        item.description = EditorGUILayout.TextArea(item.description, GUILayout.MinHeight(40f));

        item.slot = NodeTypePopup("装备位", item.slot);
        if (item.slot == UnitNodeType.None) EditorGUILayout.HelpBox("没有指定装备位：同一个装备位只能穿一件，不指定就不会和其它装备互相替换", MessageType.Warning);

        if (item.slot == UnitNodeType.Helmet)
        {
            item.hideHair = EditorGUILayout.Toggle(new GUIContent("戴上后隐藏头发", "全包的头盔勾上；草帽、头带这类会露出头发的不要勾"), item.hideHair);
        }
    }

    void DrawParts(EquipmentData item)
    {
        GUILayout.Label("装备图片", EditorStyles.boldLabel);

        UnitPartTable partTable = UnitPartTable.Instance;
        if (partTable == null)
        {
            EditorGUILayout.HelpBox("找不到部件表 Resources/UnitPartTable，先执行 Tools/Unit/生成部件表", MessageType.Error);
            return;
        }

        int remove = -1;

        for (int i = 0; i < item.parts.Count; i++)
        {
            EquipPart part = item.parts[i];
            if (part == null) { item.parts[i] = part = new EquipPart(); }

            UnitPartTable.Entry entry = part.partId > 0 ? partTable.GetEntry(part.partId) : null;
            Sprite sprite = entry != null ? partTable.GetSprite(part.partId, part.nodeType) : null;

            EditorGUILayout.BeginHorizontal("box");

            Rect preview = GUILayoutUtility.GetRect(72f, 72f, GUILayout.Width(72f), GUILayout.Height(72f));
            EditorGUI.DrawRect(preview, new Color(0f, 0f, 0f, 0.25f));
            DrawSprite(preview, sprite);

            EditorGUILayout.BeginVertical();

            part.nodeType = NodeTypePopup("穿到节点", part.nodeType);

            Sprite picked = (Sprite)EditorGUILayout.ObjectField("图片", sprite, typeof(Sprite), false);
            if (picked != sprite)
            {
                if (picked == null)
                {
                    part.partId = 0;
                }
                else
                {
                    UnitPartTable.Entry pickedEntry = partTable.FindBySprite(picked);
                    if (pickedEntry != null) part.partId = pickedEntry.id;
                    else ShowNotification(new GUIContent("这张图不在部件表里：放进 Resources/UnitParts 后执行 Tools/Unit/生成部件表"));
                }
            }

            if (part.partId > 0 && entry == null)
                EditorGUILayout.HelpBox("部件 " + part.partId + " 在部件表里找不到（图被删了或部件表没更新）", MessageType.Error);
            else
                EditorGUILayout.LabelField(" ", entry != null ? "部件 " + entry.id + " · " + entry.category + " / " + entry.pack : "还没选图", EditorStyles.miniLabel);

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("从部件表选…", GUILayout.Width(100f)))
            {
                EquipPart target = part;
                EquipmentPartPicker.Open(part.nodeType, part.partId, id =>
                {
                    if (table == null) return;
                    Undo.RecordObject(table, "选择装备图片");
                    target.partId = id;
                    MarkDirty();
                    Repaint();
                });
            }
            if (GUILayout.Button("删除", GUILayout.Width(50f))) remove = i;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        if (remove >= 0) item.parts.RemoveAt(remove);

        if (item.parts.Count == 0) EditorGUILayout.HelpBox("还没有图片：穿上这件装备不会改变角色外观", MessageType.Info);

        if (GUILayout.Button("添加图片", GUILayout.Width(100f)))
        {
            item.parts.Add(new EquipPart { nodeType = NextPartType(item) });
        }
    }

    // 新加一张图时默认穿到哪种节点：先用装备位，已经有了就补左右对应的另一边
    static UnitNodeType NextPartType(EquipmentData item)
    {
        if (!HasPartType(item, item.slot)) return item.slot;

        UnitNodeType pair = PairOf(item.slot);
        return pair != UnitNodeType.None && !HasPartType(item, pair) ? pair : item.slot;
    }

    static bool HasPartType(EquipmentData item, UnitNodeType type)
    {
        for (int i = 0; i < item.parts.Count; i++)
        {
            if (item.parts[i] != null && item.parts[i].nodeType == type) return true;
        }
        return false;
    }

    static UnitNodeType PairOf(UnitNodeType type)
    {
        switch (type)
        {
            case UnitNodeType.ShoeLeft: return UnitNodeType.ShoeRight;
            case UnitNodeType.ShoeRight: return UnitNodeType.ShoeLeft;
            case UnitNodeType.SleeveLeft: return UnitNodeType.SleeveRight;
            case UnitNodeType.SleeveRight: return UnitNodeType.SleeveLeft;
            case UnitNodeType.ShoulderLeft: return UnitNodeType.ShoulderRight;
            case UnitNodeType.ShoulderRight: return UnitNodeType.ShoulderLeft;
            default: return UnitNodeType.None;
        }
    }

    void DrawCareers(EquipmentData item)
    {
        GUILayout.Label("可穿戴职业", EditorStyles.boldLabel);

        bool all = item.careers.Count == 0;
        bool newAll = EditorGUILayout.ToggleLeft("所有职业都能穿", all);

        if (newAll != all)
        {
            item.careers.Clear();
            if (!newAll) item.careers.AddRange(careerTypes);   // 取消「所有职业」：先全勾上，再把不要的去掉
            all = newAll;
        }

        using (new EditorGUI.DisabledScope(all))
        {
            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < careerTypes.Length; i++)
            {
                bool has = all || item.careers.Contains(careerTypes[i]);
                bool now = EditorGUILayout.ToggleLeft(CareerTypeUtil.GetDisplayName(careerTypes[i]), has, GUILayout.Width(80f));

                if (now == has || all) continue;
                if (now) item.careers.Add(careerTypes[i]);
                else item.careers.Remove(careerTypes[i]);
            }
            EditorGUILayout.EndHorizontal();
        }

        // 一个都不勾 = 回到「所有职业」，上面的开关会跟着勾上
    }

    void DrawStats(EquipmentData item)
    {
        GUILayout.Label("数值加成（穿上后加到玩家基础属性上，可以填负数）", EditorStyles.boldLabel);

        EquipStats stats = item.stats;
        stats.maxHp = EditorGUILayout.IntField("最大生命", stats.maxHp);
        stats.attack = EditorGUILayout.IntField("攻击力", stats.attack);
        stats.defense = EditorGUILayout.IntField("防御力", stats.defense);
        item.stats = stats;
    }

    static UnitNodeType NodeTypePopup(string label, UnitNodeType value)
    {
        int index = Mathf.Max(0, Array.IndexOf(nodeTypes, value));
        index = EditorGUILayout.Popup(label, index, nodeTypeNames);
        return nodeTypes[index];
    }

    // ---------------- 增删 ----------------

    void CreateTable()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");

        table = CreateInstance<EquipmentTable>();
        AssetDatabase.CreateAsset(table, TablePath);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(table);
    }

    void AddItem(EquipmentData source)
    {
        Undo.RecordObject(table, source == null ? "新建装备" : "复制装备");

        EquipmentData item = new EquipmentData { id = table.NextId(), displayName = "新装备" };

        if (source != null)
        {
            item.displayName = source.displayName + " 副本";
            item.description = source.description;
            item.category = source.category;
            item.slot = source.slot;
            item.hideHair = source.hideHair;
            item.stats = source.stats;
            if (source.careers != null) item.careers.AddRange(source.careers);
            if (source.parts != null)
            {
                for (int i = 0; i < source.parts.Count; i++)
                {
                    if (source.parts[i] != null)
                        item.parts.Add(new EquipPart { nodeType = source.parts[i].nodeType, partId = source.parts[i].partId });
                }
            }
        }

        table.items.Add(item);
        selected = table.items.Count - 1;
        search = "";
        careerFilter = 0;
        MarkDirty();
        GUI.FocusControl(null);
    }

    void DeleteSelected()
    {
        EquipmentData item = Selected;
        if (item == null) return;

        if (!EditorUtility.DisplayDialog("删除装备",
                "删除「" + item.id + " " + item.displayName + "」？\n已经穿着它的存档读档时会忽略这件装备。", "删除", "取消"))
            return;

        Undo.RecordObject(table, "删除装备");
        table.items.RemoveAt(selected);
        selected = Mathf.Min(selected, table.items.Count - 1);
        MarkDirty();
        GUIUtility.ExitGUI();
    }

    bool IsDuplicateId(EquipmentData item)
    {
        for (int i = 0; i < table.items.Count; i++)
        {
            if (table.items[i] != null && table.items[i] != item && table.items[i].id == item.id) return true;
        }
        return false;
    }

    void MarkDirty()
    {
        table.Invalidate();
        EditorUtility.SetDirty(table);
    }

    // ---------------- 画 Sprite ----------------

    /// <summary>在矩形里按比例居中画一个 Sprite</summary>
    public static void DrawSprite(Rect rect, Sprite sprite)
    {
        if (sprite == null || sprite.texture == null) return;

        Texture2D tex = sprite.texture;
        Rect tr = sprite.textureRect;
        if (tr.width <= 0f || tr.height <= 0f) return;

        Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

        float scale = Mathf.Min(rect.width / tr.width, rect.height / tr.height);
        float w = tr.width * scale, h = tr.height * scale;
        Rect draw = new Rect(rect.x + (rect.width - w) * 0.5f, rect.y + (rect.height - h) * 0.5f, w, h);

        GUI.DrawTextureWithTexCoords(draw, tex, uv);
    }
}

/// <summary>从部件表里按分类挑一张图（装备编辑器用）</summary>
public class EquipmentPartPicker : EditorWindow
{
    const float Cell = 72f;

    UnitNodeType nodeType;
    int current;
    Action<int> onPick;
    string search = "";
    Vector2 scroll;
    bool allCategories;

    readonly List<UnitPartTable.Entry> entries = new List<UnitPartTable.Entry>();

    public static void Open(UnitNodeType nodeType, int current, Action<int> onPick)
    {
        EquipmentPartPicker window = CreateInstance<EquipmentPartPicker>();
        window.titleContent = new GUIContent("选择图片 - " + UnitNodeTypeUtil.GetDisplayName(nodeType));
        window.nodeType = nodeType;
        window.current = current;
        window.onPick = onPick;
        window.minSize = new Vector2(420f, 360f);
        window.Rebuild();
        window.ShowUtility();
    }

    void Rebuild()
    {
        entries.Clear();

        UnitPartTable table = UnitPartTable.Instance;
        if (table == null || table.entries == null) return;

        string[] categories = allCategories ? null : UnitNodeTypeUtil.GetPartCategories(nodeType);
        string key = string.IsNullOrEmpty(search) ? null : search.Trim().ToLowerInvariant();

        for (int i = 0; i < table.entries.Count; i++)
        {
            UnitPartTable.Entry e = table.entries[i];
            if (e == null) continue;

            if (categories != null && categories.Length > 0)
            {
                if (Array.IndexOf(categories, e.category) < 0) continue;
                if (!UnitNodeTypeUtil.MatchesName(nodeType, e.name)) continue;
            }

            if (key != null)
            {
                bool hit = e.id.ToString().Contains(key) ||
                           (e.name != null && e.name.ToLowerInvariant().Contains(key)) ||
                           (e.pack != null && e.pack.ToLowerInvariant().Contains(key));
                if (!hit) continue;
            }

            entries.Add(e);
        }
    }

    void OnGUI()
    {
        UnitPartTable table = UnitPartTable.Instance;
        if (table == null)
        {
            EditorGUILayout.HelpBox("找不到部件表 Resources/UnitPartTable", MessageType.Error);
            return;
        }

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        EditorGUI.BeginChangeCheck();
        search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
        allCategories = GUILayout.Toggle(allCategories, "显示全部分类", EditorStyles.toolbarButton, GUILayout.Width(90f));
        if (EditorGUI.EndChangeCheck()) Rebuild();
        GUILayout.Label(entries.Count + " 张", EditorStyles.miniLabel, GUILayout.Width(50f));
        EditorGUILayout.EndHorizontal();

        if (entries.Count == 0)
        {
            GUILayout.Label("这个节点类型下没有图，可以勾「显示全部分类」", EditorStyles.centeredGreyMiniLabel);
            return;
        }

        int columns = Mathf.Max(1, Mathf.FloorToInt((position.width - 20f) / Cell));
        int rows = Mathf.CeilToInt(entries.Count / (float)columns);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        Rect area = GUILayoutUtility.GetRect(columns * Cell, rows * Cell);

        // 只画看得见的行：图是用到才从 Resources 读的，几百张不用一次全读
        float viewHeight = position.height - 24f;
        int firstRow = Mathf.Max(0, Mathf.FloorToInt(scroll.y / Cell));
        int lastRow = Mathf.Min(rows - 1, Mathf.CeilToInt((scroll.y + viewHeight) / Cell));

        for (int r = firstRow; r <= lastRow; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                int index = r * columns + c;
                if (index >= entries.Count) break;

                UnitPartTable.Entry e = entries[index];
                Rect cell = new Rect(area.x + c * Cell + 2f, area.y + r * Cell + 2f, Cell - 4f, Cell - 4f);

                EditorGUI.DrawRect(cell, e.id == current ? new Color(0.24f, 0.48f, 0.9f, 0.6f) : new Color(0f, 0f, 0f, 0.25f));
                EquipmentEditorWindow.DrawSprite(new Rect(cell.x + 3f, cell.y + 3f, cell.width - 6f, cell.height - 18f), table.GetSprite(e));
                GUI.Label(new Rect(cell.x, cell.yMax - 14f, cell.width, 14f), new GUIContent(e.id.ToString(), e.name + "\n" + e.category + " / " + e.pack), EditorStyles.centeredGreyMiniLabel);

                if (Event.current.type == EventType.MouseDown && cell.Contains(Event.current.mousePosition))
                {
                    Event.current.Use();
                    Action<int> callback = onPick;
                    int id = e.id;
                    Close();
                    if (callback != null) callback(id);
                    GUIUtility.ExitGUI();
                }
            }
        }

        EditorGUILayout.EndScrollView();
    }
}
#endif
