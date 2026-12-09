using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 角色面板（UI 显示规范：继承 UIPanelBase）
/// 打开时：摄像机拉近角色 -> 读取 UnitPlayer 的 Unit 节点 -> 在 NodeList 生成 NodePanel 列表
/// 点击 NodePanel 上的特定按钮：点亮 Spriteview -> Spriteview 生成可替换的部件（SpriteIcon）
/// 点选部件：替换该节点的 Sprite
/// 节点列表和部件图标都通过 UIcol 对象池生成 / 回收
/// </summary>
public class UiPlayerPanelcs : UIPanelBase
{
    [Header("节点列表")]
    [Tooltip("NodePanel 预制体（挂 NodePanelcs）")]
    public NodePanelcs nodePanelPrefab;

    [Tooltip("节点列表生成节点（NodeList/Viewport/Content），留空自动查找")]
    public Transform content;

    [Tooltip("要读取的角色，留空自动查找场景中的 UnitPlayer")]
    public UnitPlayer unitPlayer;

    [Header("摄像机拉近")]
    [Tooltip("拉近后的正交 size（场景摄像机原本是 40，数字越小越近）")]
    public float zoomSize = 8f;

    [Tooltip("摄像机相对角色的偏移")]
    public Vector3 cameraOffset = new Vector3(0, 0, -10);

    [Tooltip("打开期间摄像机是否跟随角色")]
    public bool followWhileOpen = true;

    [Header("Spriteview（可替换部件）")]
    [Tooltip("Spriteview 节点，留空自动查找（点击 NodePanel 按钮时点亮）")]
    public GameObject spriteView;

    [Tooltip("部件生成节点（Spriteview/Viewport/Content），留空自动查找")]
    public Transform spriteViewContent;

    [Tooltip("部件图标模板（SpriteIcon 预制体），留空取 Content 下第一个子物体")]
    public GameObject spriteIconTemplate;

    [Tooltip("可替换部件来源：Resources 下的文件夹路径")]
    public string spriteResourcePath = "UnitParts";

    [Header("颜色调节")]
    [Tooltip("是否允许在 NodePanel 上调节节点颜色（打开/关闭该功能）")]
    public bool colorPickerEnabled = true;

    // 颜色面板运行时对象（滑条在所有条目之间共用一份，打开时移动到对应 ColorPanel 里）
    RectTransform colorControlsRoot;
    NodePanelcs colorTarget;
    Image colorPreviewImage;
    Slider colorRSlider;
    Slider colorGSlider;
    Slider colorBSlider;
    Color pickerColor = Color.white;

    // 运行时数据
    readonly List<NodePanelcs> items = new List<NodePanelcs>();
    readonly List<GameObject> spriteIcons = new List<GameObject>();
    NodePanelcs pickedItem;
    UnitNodeType builtType = UnitNodeType.None;
    bool spriteViewBuilt;

    // 摄像机还原
    Camera cam;
    Vector3 savedCamPos;
    float savedCamSize;
    bool camSaved;

    void Start()
    {
        // 如果挂在 PlayerStartPanel 下，开关统一由 PlayerStartPanel 控制，这里不再自己打开
        if (GetComponentInParent<PlayerStartPanelCS>() != null) return;

        // 独立使用时：场景启动时面板已是打开状态的话，补一次打开流程
        if (IsShowing) OnShow();
    }

    protected override void OnShow()
    {
        CloseColorPicker();
        EnsureRefs();
        ZoomCameraToUnit();
        RefreshNodes();
        HideSpriteView();   // Spriteview 先不点亮
    }

    protected override void OnHide()
    {
        CloseColorPicker();
        HideSpriteView();
        RestoreCamera();
        SaveEquipment();   // 颜色是拖滑条改的，关面板时统一存一次
    }

    void Update()
    {
        // 打开期间摄像机跟随角色
        if (!IsShowing || !followWhileOpen || cam == null || unitPlayer == null) return;

        cam.transform.position = unitPlayer.transform.position + cameraOffset;
    }

    // ---------------- 摄像机拉近 ----------------

    void ZoomCameraToUnit()
    {
        if (cam == null) cam = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();
        if (cam == null) return;

        // 打开时缓存原机位，关闭时还原
        if (!camSaved)
        {
            savedCamPos = cam.transform.position;
            savedCamSize = cam.orthographicSize;
            camSaved = true;
        }

        if (unitPlayer != null)
        {
            cam.transform.position = unitPlayer.transform.position + cameraOffset;
        }
        if (cam.orthographic)
        {
            cam.orthographicSize = zoomSize;
        }
    }

    void RestoreCamera()
    {
        if (!camSaved || cam == null) return;

        cam.transform.position = savedCamPos;
        if (cam.orthographic) cam.orthographicSize = savedCamSize;
        camSaved = false;
    }

    // ---------------- 节点列表 ----------------

    // 读取 UnitPlayer 的 Unit 节点，在 NodeList 生成 NodePanel 列表
    void RefreshNodes()
    {
        // 角色可能是运行时由 PlayerBorn 生成的，这里再找一次
        if (unitPlayer == null) unitPlayer = FindObjectOfType<UnitPlayer>();

        if (unitPlayer == null || nodePanelPrefab == null || content == null)
        {
            Debug.LogWarning($"{name} : 缺少 UnitPlayer / NodePanel / NodeList Content，无法生成节点列表");
            return;
        }

        UIcol col = UIcol.Instance;
        if (col != null) col.RecycleChildren(content);
        else
        {
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
        }
        items.Clear();

        // 只取检查器里已经指定 Transform 的节点（手动添加的那些）
        foreach (UnitNode node in unitPlayer.GetValidNodes())
        {
            NodePanelcs item = col != null
                ? col.Spawn(nodePanelPrefab, content)
                : Instantiate(nodePanelPrefab, content);
            if (item == null) continue;   // 被 UIcol 打开规则拒绝时跳过

            item.Setup(this, node);
            items.Add(item);
        }
    }

    // ---------------- Spriteview：可替换部件 ----------------

    /// <summary>
    /// 点击 NodePanel 的特定按钮：点亮 Spriteview 生成可替换部件
    /// 再次点击同一个节点的按钮则收起
    /// </summary>
    public void OnNodeClicked(NodePanelcs item)
    {
        EnsureRefs();

        if (pickedItem == item && spriteView != null && spriteView.activeSelf)
        {
            HideSpriteView();
            return;
        }

        pickedItem = item;
        ShowSpriteView();
    }

    // 点亮 Spriteview：按节点类型生成对应的部件图标
    void ShowSpriteView()
    {
        if (spriteView == null || spriteViewContent == null)
        {
            Debug.LogWarning($"{name} : 没有找到 Spriteview，无法生成可替换部件");
            return;
        }

        UnitNodeType type = UnitNodeType.None;
        if (pickedItem != null && pickedItem.Node != null) type = pickedItem.Node.NodeType;

        BuildSpriteView(type);
        spriteView.SetActive(true);
    }

    void HideSpriteView()
    {
        pickedItem = null;
        if (spriteView != null) spriteView.SetActive(false);
    }

    // 用 SpriteIcon 模板生成部件图标；类型相同就复用，类型不同重建
    void BuildSpriteView(UnitNodeType type)
    {
        // 模板：检查器配置的，或 Content 下第一个子物体
        if (spriteIconTemplate == null && spriteViewContent.childCount > 0)
        {
            spriteIconTemplate = spriteViewContent.GetChild(0).gameObject;
        }
        if (spriteIconTemplate == null)
        {
            Debug.LogWarning($"{name} : Spriteview 的 Content 下没有 SpriteIcon 模板，无法生成可替换部件");
            return;
        }
        spriteIconTemplate.SetActive(false); // 模板本身不显示

        if (spriteViewBuilt && builtType == type) return;

        ClearSpriteIcons();
        builtType = type;
        spriteViewBuilt = true;

        UnitPartTable table = UnitPartTable.Instance;
        if (table == null)
        {
            // 没有部件表时兜底：直接加载整个文件夹
            LoadIconsFromFolder();
            return;
        }

        string[] categories = UnitNodeTypeUtil.GetPartCategories(type);
        List<UnitPartTable.Entry> entries = new List<UnitPartTable.Entry>();

        if (categories == null || categories.Length == 0)
        {
            // None：显示全部部件
            entries.AddRange(table.entries);
        }
        else
        {
            for (int i = 0; i < categories.Length; i++)
            {
                entries.AddRange(table.GetCategory(categories[i]));
            }
            entries.Sort((a, b) => a.id.CompareTo(b.id));
        }

        // 袖套 / 鞋子这类需要分左右的部件，在分类内部再按 Sprite 名筛一次
        entries.RemoveAll(e => !UnitNodeTypeUtil.MatchesName(type, e == null ? null : e.name));

        if (entries.Count == 0)
        {
            Debug.LogWarning($"{name} : 类型「{UnitNodeTypeUtil.GetDisplayName(type)}」没有找到匹配的部件");
        }

        for (int i = 0; i < entries.Count; i++)
        {
            UnitPartTable.Entry entry = entries[i];
            Sprite sprite = table.GetSprite(entry);
            if (sprite != null) CreateIcon(sprite, entry.id);
        }
    }

    // 部件表缺失时的兜底：直接读取 Resources 文件夹
    void LoadIconsFromFolder()
    {
        Sprite[] sprites = Resources.LoadAll<Sprite>(spriteResourcePath);
        if (sprites.Length == 0)
        {
            Debug.LogWarning($"{name} : Resources/{spriteResourcePath} 下没有找到 Sprite");
        }

        for (int i = 0; i < sprites.Length; i++) CreateIcon(sprites[i], 0);
    }

    // 生成一个部件图标
    void CreateIcon(Sprite sprite, int partId)
    {
        UIcol col = UIcol.Instance;
        GameObject go = col != null
            ? col.Spawn(spriteIconTemplate, spriteViewContent)
            : Instantiate(spriteIconTemplate, spriteViewContent);
        if (go == null) return;   // 被 UIcol 打开规则拒绝时跳过

        go.SetActive(true);
        go.name = partId > 0 ? $"Icon_{partId}_{sprite.name}" : "Icon_" + sprite.name;

        Image img = go.GetComponent<Image>();
        if (img != null) img.sprite = sprite;

        Button btn = go.GetComponent<Button>();
        if (btn != null)
        {
            btn.onClick.RemoveAllListeners();   // 池对象复用时清掉上一次的监听

            if (partId > 0)
            {
                int capturedId = partId;
                btn.onClick.AddListener(() => OnCandidateClick(capturedId));
            }
            else
            {
                Sprite captured = sprite;
                btn.onClick.AddListener(() => OnCandidateClick(captured));
            }
        }

        spriteIcons.Add(go);
    }

    // 回收当前显示的部件图标
    void ClearSpriteIcons()
    {
        UIcol col = UIcol.Instance;
        for (int i = spriteIcons.Count - 1; i >= 0; i--)
        {
            GameObject go = spriteIcons[i];
            if (go == null) continue;

            if (col != null) col.Recycle(go);
            else Destroy(go);
        }
        spriteIcons.Clear();
    }

    // 点选部件（按部件表 ID）
    void OnCandidateClick(int partId)
    {
        UnitPartTable table = UnitPartTable.Instance;
        if (table == null) return;

        Sprite sprite = table.GetSprite(partId);
        if (sprite != null) OnCandidateClick(sprite);
    }

    // 点选部件：替换该节点的 Sprite（Spriteview 保持点亮，方便连续换）
    void OnCandidateClick(Sprite sprite)
    {
        if (pickedItem == null || sprite == null) return;

        // NodePanelcs.SetSprite 内部会同步 UnitNode 数据和场景里的 SpriteRenderer
        pickedItem.SetSprite(sprite);
        SaveEquipment();
    }

    // 把角色身上现在的装备写进存档（内容没变不会写盘）
    void SaveEquipment()
    {
        if (unitPlayer == null) return;

        PlayerEquipment equipment = unitPlayer.GetComponent<PlayerEquipment>();
        if (equipment != null) equipment.Save();
    }

    // ---------------- 颜色调节 ----------------

    /// <summary>打开节点自带的 ColorPanel（点击色块 / 颜色按钮时调用）</summary>
    public void OpenColorPicker(NodePanelcs item)
    {
        if (!colorPickerEnabled || item == null) return;

        // 同一个条目再点一次 = 关闭
        if (colorTarget == item && item.IsColorPanelOpen)
        {
            CloseColorPicker();
            return;
        }

        // 同时只开一个：其它条目的颜色面板先关掉
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != item) items[i].HideColorPanel();
        }

        Transform panel = item.ColorPanelTransform;
        if (panel == null)
        {
            Debug.LogWarning($"{name} : NodePanel 上没有 ColorPanel，无法调节颜色");
            return;
        }

        colorTarget = item;
        pickerColor = item.Node != null ? item.Node.NodeColor : Color.white;
        pickerColor.a = 1f;

        BuildColorControls(panel);
        SyncColorControls();

        item.ShowColorPanel();
    }

    /// <summary>关闭颜色面板</summary>
    public void CloseColorPicker()
    {
        if (colorTarget != null) colorTarget.HideColorPanel();
        colorTarget = null;
    }

    // 滑块拖动：实时把颜色应用到选中的节点
    void OnColorSliderChanged(float value)
    {
        if (colorRSlider == null) return;

        pickerColor = new Color(colorRSlider.value, colorGSlider.value, colorBSlider.value, 1f);
        UpdateColorPreview();

        if (colorTarget != null) colorTarget.SetColor(pickerColor);
    }

    void SyncColorControls()
    {
        if (colorRSlider == null) return;

        colorRSlider.SetValueWithoutNotify(pickerColor.r);
        colorGSlider.SetValueWithoutNotify(pickerColor.g);
        colorBSlider.SetValueWithoutNotify(pickerColor.b);
        UpdateColorPreview();
    }

    void UpdateColorPreview()
    {
        if (colorPreviewImage != null) colorPreviewImage.color = pickerColor;
    }

    // 颜色控件（预览 + RGB 滑条）只生成一份，打开时移动到对应节点的 ColorPanel 里
    void BuildColorControls(Transform panel)
    {
        if (colorControlsRoot == null)
        {
            GameObject root = new GameObject("ColorControls", typeof(RectTransform));
            RectTransform rt = root.GetComponent<RectTransform>();
            colorControlsRoot = rt;

            // 当前颜色预览（左上角）
            GameObject preview = new GameObject("Preview", typeof(RectTransform), typeof(Image));
            RectTransform previewRt = preview.GetComponent<RectTransform>();
            previewRt.SetParent(rt, false);
            previewRt.anchorMin = new Vector2(0f, 1f);
            previewRt.anchorMax = new Vector2(0f, 1f);
            previewRt.pivot = new Vector2(0f, 1f);
            previewRt.sizeDelta = new Vector2(64f, 64f);
            previewRt.anchoredPosition = new Vector2(16f, -12f);

            colorPreviewImage = preview.GetComponent<Image>();
            colorPreviewImage.raycastTarget = false;

            Outline previewOutline = preview.AddComponent<Outline>();
            previewOutline.effectColor = new Color(1f, 1f, 1f, 0.35f);
            previewOutline.effectDistance = new Vector2(2f, -2f);

            // R / G / B 三条滑块
            colorRSlider = CreateColorSlider(rt, new Color(0.9f, 0.25f, 0.25f), -88f);
            colorGSlider = CreateColorSlider(rt, new Color(0.25f, 0.8f, 0.3f), -124f);
            colorBSlider = CreateColorSlider(rt, new Color(0.3f, 0.45f, 0.95f), -160f);

            colorRSlider.onValueChanged.AddListener(OnColorSliderChanged);
            colorGSlider.onValueChanged.AddListener(OnColorSliderChanged);
            colorBSlider.onValueChanged.AddListener(OnColorSliderChanged);
        }

        // 移动到当前打开条目的 ColorPanel 里，并铺满它
        colorControlsRoot.SetParent(panel, false);
        colorControlsRoot.anchorMin = Vector2.zero;
        colorControlsRoot.anchorMax = Vector2.one;
        colorControlsRoot.offsetMin = Vector2.zero;
        colorControlsRoot.offsetMax = Vector2.zero;
        colorControlsRoot.SetAsLastSibling();
    }

    // 生成一条颜色滑块（无手柄，点击/拖动整条即可调值）
    Slider CreateColorSlider(Transform parent, Color tint, float y)
    {
        GameObject go = new GameObject("Slider", typeof(RectTransform), typeof(Image), typeof(Slider));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(-32f, 28f);
        rt.anchoredPosition = new Vector2(0f, y);

        Image bg = go.GetComponent<Image>();
        bg.color = new Color(0.28f, 0.28f, 0.32f, 1f);

        GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
        RectTransform fillAreaRt = fillArea.GetComponent<RectTransform>();
        fillAreaRt.SetParent(rt, false);
        fillAreaRt.anchorMin = Vector2.zero;
        fillAreaRt.anchorMax = Vector2.one;
        fillAreaRt.offsetMin = new Vector2(3f, 3f);
        fillAreaRt.offsetMax = new Vector2(-3f, -3f);

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        RectTransform fillRt = fill.GetComponent<RectTransform>();
        fillRt.SetParent(fillAreaRt, false);
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;

        Image fillImg = fill.GetComponent<Image>();
        fillImg.color = tint;
        fillImg.raycastTarget = false;

        Slider slider = go.GetComponent<Slider>();
        slider.transition = Selectable.Transition.None;
        slider.targetGraphic = bg;
        slider.fillRect = fillRt;
        slider.handleRect = null;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;

        return slider;
    }

    // ---------------- 引用查找 ----------------

    void EnsureRefs()
    {
        if (unitPlayer == null) unitPlayer = FindObjectOfType<UnitPlayer>();
        if (cam == null) cam = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();

        if (content == null)
        {
            Transform nodeList = FindDeepChild(transform, "NodeList");
            if (nodeList != null) content = FindDeepChild(nodeList, "Content");
            if (content == null) content = FindDeepChild(transform, "Content");
        }

        if (spriteView == null)
        {
            Transform t = FindDeepChild(transform, "Spriteview");
            if (t != null) spriteView = t.gameObject;
        }

        if (spriteViewContent == null && spriteView != null)
        {
            spriteViewContent = FindDeepChild(spriteView.transform, "Content");
        }
    }

    static Transform FindDeepChild(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;

            Transform found = FindDeepChild(child, childName);
            if (found != null) return found;
        }
        return null;
    }
}
