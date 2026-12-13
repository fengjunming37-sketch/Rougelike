using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 装备列表条目（WeaponItem 预制体）：
/// 只负责显示一件装备的图标 + 转发点击事件，状态由 WeaponPanelCS 控制。
///
/// 预制体结构（已在 Project 里做好）：
///   WeaponItem (根，挂本脚本 + Button)
///   ├── Normal   普通状态底图
///   ├── Disable  置灰状态（已穿着 / 不可装备时显示）
///   ├── Icon     装备图标（按 EquipmentData.GetIcon() 换图）
///   └── Focus    选中框（当前穿着的装备显示）
///
/// 字段留空时会自动按名字找子物体，不必逐个手动拖。
/// </summary>
[DisallowMultipleComponent]
public class WeaponItem : MonoBehaviour
{
    [Header("子物体引用（留空自动按名字查找）")]
    [Tooltip("装备图标 Image（子节点 Icon）")]
    public Image icon;

    [Tooltip("普通状态根节点（子节点 Normal）")]
    public GameObject normalRoot;

    [Tooltip("置灰状态根节点（子节点 Disable）")]
    public GameObject disableRoot;

    [Tooltip("选中框根节点（子节点 Focus）")]
    public GameObject focusRoot;

    [Tooltip("点击按钮（根节点 Button 组件，留空自动获取）")]
    public Button button;

    /// <summary>当前绑定的装备；未绑定时为 null</summary>
    public EquipmentData Data { get; private set; }

    /// <summary>点击回调（参数为装备 ID）</summary>
    public event Action<int> OnClicked;

    void Awake()
    {
        AutoWire();
        if (button != null)
        {
            button.onClick.AddListener(HandleClick);
        }
    }

    void OnDestroy()
    {
        if (button != null)
        {
            button.onClick.RemoveListener(HandleClick);
        }
    }

    // 按名字自动接线，免手动拖
    void AutoWire()
    {
        if (button == null) button = GetComponent<Button>();
        if (icon == null)
        {
            Transform t = transform.Find("Icon");
            if (t != null) icon = t.GetComponent<Image>();
        }
        if (normalRoot == null)
        {
            Transform t = transform.Find("Normal");
            if (t != null) normalRoot = t.gameObject;
        }
        if (disableRoot == null)
        {
            Transform t = transform.Find("Disable");
            if (t != null) disableRoot = t.gameObject;
        }
        if (focusRoot == null)
        {
            Transform t = transform.Find("Focus");
            if (t != null) focusRoot = t.gameObject;
        }
    }

    /// <summary>
    /// 绑定装备数据并刷新显示：
    ///   icon      装备图标（EquipmentData.GetIcon()）
    ///   disable   是否置灰（不可装备时）
    ///   focus     是否显示选中框（当前穿着时）
    /// </summary>
    public void Bind(EquipmentData data, bool isEquipped, bool isUsable)
    {
        Data = data;

        if (icon != null)
        {
            Sprite sprite = data != null ? data.GetIcon() : null;
            icon.sprite = sprite;
            icon.enabled = sprite != null;

            // 源图像素不一时保持纵横比缩到 SizeDelta 内，超出范围的大图不会撑爆容器
            icon.preserveAspect = true;

            // 兜底：RectTransform 被外部改过缩放时，强制归位，避免叠加放大
            RectTransform rt = icon.rectTransform;
            if (rt != null && rt.localScale != Vector3.one)
            {
                rt.localScale = Vector3.one;
            }
        }

        if (normalRoot != null) normalRoot.SetActive(isUsable);
        if (disableRoot != null) disableRoot.SetActive(!isUsable);
        if (focusRoot != null) focusRoot.SetActive(isEquipped);
    }

    /// <summary>清空绑定（回收进池前调，避免残留状态）</summary>
    public void Clear()
    {
        Data = null;
        if (icon != null)
        {
            icon.sprite = null;
            icon.enabled = false;
        }
        if (normalRoot != null) normalRoot.SetActive(true);
        if (disableRoot != null) disableRoot.SetActive(false);
        if (focusRoot != null) focusRoot.SetActive(false);
    }

    void HandleClick()
    {
        if (Data == null) return;
        OnClicked?.Invoke(Data.id);
    }
}

