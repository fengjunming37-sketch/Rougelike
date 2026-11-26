using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 节点条目（NodePanel 预制体）：显示 UnitPlayer 的一个 Unit 节点
/// 显示节点名 + 节点当前 Sprite
/// 点击条目上的特定按钮（子节点 Button）会点亮 Spriteview，用于生成可替换的部件
/// </summary>
public class NodePanelcs : MonoBehaviour
{
    [Header("节点显示")]
    [Tooltip("节点名文本（子节点 NodeName）")]
    public TextMeshProUGUI nodeNameText;

    [Tooltip("节点当前 Sprite 显示图（子节点 Image）")]
    public Image icon;

    [Tooltip("特定按钮（子节点 Button）：点击点亮 Spriteview")]
    public Button openViewButton;

    [Header("颜色调节")]
    [Tooltip("颜色按钮（留空自动在右侧生成一个色块按钮）")]
    public Button colorButton;

    [Tooltip("颜色预览图（留空自动找子节点 ColorImage）")]
    public Image colorPreview;

    [Header("颜色面板")]
    [Tooltip("颜色调节面板（子节点 ColorPanel），留空自动查找")]
    public GameObject colorPanel;

    [Tooltip("颜色面板关闭按钮（ColorPanel 下的 CloseBtn），留空自动查找")]
    public Button colorCloseButton;

    UiPlayerPanelcs owner;
    UnitNode node;

    /// <summary>本条目对应的 Unit 节点</summary>
    public UnitNode Node { get { return node; } }

    void Awake()
    {
        AutoWire();
        EnsureColorButton();

        if (openViewButton != null) openViewButton.onClick.AddListener(OnClick);
        else Debug.LogWarning($"{name} : 没有找到特定按钮（子节点 Button），点击无法点亮 Spriteview");

        if (colorCloseButton != null) colorCloseButton.onClick.AddListener(OnCloseColorPanelClick);
        HideColorPanel();
    }

    // 检查器里没配字段时按预制体子节点名自动找
    void AutoWire()
    {
        if (nodeNameText == null) nodeNameText = FindChild<TextMeshProUGUI>("NodeName");

        if (icon == null)
        {
            icon = FindChild<Image>("HairImage");
            if (icon == null) icon = FindChild<Image>("Image");
        }

        if (openViewButton == null)
        {
            Transform child = transform.Find("Button");
            if (child != null) openViewButton = child.GetComponent<Button>();
        }

        // 颜色预览块（ColorImage）/ 颜色按钮（Button (1)）
        if (colorPreview == null)
        {
            colorPreview = FindChild<Image>("ColorImage");
            if (colorPreview == null) colorPreview = FindChild<Image>("Panel");
        }

        if (colorButton == null)
        {
            Transform child = transform.Find("Button (1)");
            if (child != null) colorButton = child.GetComponent<Button>();
        }

        // 颜色面板（ColorPanel）与它的关闭按钮（CloseBtn）
        if (colorPanel == null)
        {
            Transform child = transform.Find("ColorPanel");
            if (child != null) colorPanel = child.gameObject;
        }

        if (colorCloseButton == null && colorPanel != null)
        {
            Transform child = colorPanel.transform.Find("CloseBtn");
            if (child != null) colorCloseButton = child.GetComponent<Button>();
        }
    }

    T FindChild<T>(string childName) where T : Component
    {
        Transform child = transform.Find(childName);
        return child != null ? child.GetComponent<T>() : null;
    }

    // 预制体上没有颜色按钮时，运行时在条目右侧生成一个色块按钮
    void EnsureColorButton()
    {
        if (colorButton == null)
        {
            GameObject go = new GameObject("ColorButton", typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(transform, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(52f, 52f);
            rt.anchoredPosition = new Vector2(125f, 0f);

            Image img = go.GetComponent<Image>();
            img.color = Color.white;

            // 深色描边，避免白色色块融进背景
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;

            colorButton = btn;
            if (colorPreview == null) colorPreview = img;
        }
        else if (colorPreview == null)
        {
            colorPreview = colorButton.GetComponent<Image>();
        }

        colorButton.onClick.AddListener(OnColorButtonClick);

        // 色块本身也可以点：没有按钮就补一个（不改颜色，只用来打开调色面板）
        if (colorPreview != null && colorPreview.GetComponent<Button>() == null)
        {
            Button swatchBtn = colorPreview.gameObject.AddComponent<Button>();
            swatchBtn.transition = Selectable.Transition.None;
            swatchBtn.targetGraphic = colorPreview;
            swatchBtn.onClick.AddListener(OnColorButtonClick);
        }
    }

    /// <summary>刷新色块显示当前节点颜色</summary>
    public void RefreshColor()
    {
        if (colorPreview == null || node == null) return;

        Color c = node.NodeColor;
        c.a = 1f;   // 色块只显示颜色，不显示透明度
        colorPreview.color = c;
    }

    // 点击色块：打开颜色调节面板（由所属面板处理）
    void OnColorButtonClick()
    {
        if (owner != null) owner.OpenColorPicker(this);
    }

    // ---------------- 颜色面板（ColorPanel） ----------------

    /// <summary>颜色面板是否正在显示</summary>
    public bool IsColorPanelOpen { get { return colorPanel != null && colorPanel.activeSelf; } }

    /// <summary>颜色面板容器：RGB 控件会生成／移动到它里面</summary>
    public Transform ColorPanelTransform { get { return colorPanel != null ? colorPanel.transform : null; } }

    /// <summary>显示颜色面板</summary>
    public void ShowColorPanel()
    {
        if (colorPanel == null) return;

        colorPanel.SetActive(true);
        colorPanel.transform.SetAsLastSibling();   // 盖在条目其它内容上面
    }

    /// <summary>隐藏颜色面板</summary>
    public void HideColorPanel()
    {
        if (colorPanel != null) colorPanel.SetActive(false);
    }

    void OnCloseColorPanelClick()
    {
        if (owner != null) owner.CloseColorPicker();   // 顺便让面板清掉当前目标
        HideColorPanel();
    }

    /// <summary>初始化条目：绑定所属面板和 Unit 节点，刷新显示</summary>
    public void Setup(UiPlayerPanelcs owner, UnitNode node)
    {
        this.owner = owner;
        this.node = node;

        HideColorPanel();   // 池对象复用时先收起颜色面板

        if (node == null) return;

        if (nodeNameText != null) nodeNameText.text = node.NodeName;
        if (icon != null)
        {
            icon.sprite = node.NodeSprite;
            icon.color = node.NodeColor;
        }
        RefreshColor();
    }

    /// <summary>替换该节点的 Sprite：同步节点数据、场景 SpriteRenderer 和条目图标</summary>
    public void SetSprite(Sprite sprite)
    {
        if (node != null) node.SetSprite(sprite);
        if (icon != null) icon.sprite = sprite;
    }

    /// <summary>设置该节点的颜色：同步节点数据、场景 SpriteRenderer 和条目图标</summary>
    public void SetColor(Color color)
    {
        if (node != null) node.SetColor(color);
        if (icon != null) icon.color = color;
        RefreshColor();
    }

    // 点击特定按钮：点亮 Spriteview（由面板处理）
    void OnClick()
    {
        if (owner != null) owner.OnNodeClicked(this);
    }
}
