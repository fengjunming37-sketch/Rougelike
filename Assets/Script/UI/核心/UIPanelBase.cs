using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI 层级：决定面板的 sortingOrder，数值越大越靠前显示
/// 排序值由 UIcol 的"UI 层级配置"统一管理
/// </summary>
public enum UILayer
{
    Background,  // 背景层：全屏背景、底图
    Normal,      // 普通层：常规面板、列表
    Popup,       // 弹窗层：弹窗、对话框、商店
    Top,         // 置顶层：提示、飘字、引导
}

/// <summary>
/// UI 面板基类（UI 显示规范）：
/// 1. 所有面板继承本类；层级在检查器的 Layer 字段选择，显示时自动设置 Canvas sortingOrder
/// 2. 显示 / 隐藏统一走 Show() / Hide()，不要在外部直接 SetActive
/// 3. 子类重写 OnShow() / OnHide() 写刷新、清理逻辑，不要重写 Show / Hide
/// 4. 显示时默认同层级置顶（Bring To Front On Show），压过同层级已显示的面板
/// 5. 配合 UIcol 对象池：Spawn 自动 Show，Recycle 自动 Hide
/// 6. 面板根节点会自动带 Canvas(overrideSorting) + GraphicRaycaster，无需手动配置
/// </summary>
[RequireComponent(typeof(Canvas), typeof(GraphicRaycaster))]
public class UIPanelBase : MonoBehaviour, IPoolableUI
{
    [Header("UI 显示规范")]
    [Tooltip("所属层级，显示时按层级自动设置 sortingOrder")]
    [SerializeField] UILayer layer = UILayer.Normal;

    [Tooltip("显示时是否同层级置顶（提升 sortingOrder 压过同层级面板）")]
    [SerializeField] bool bringToFrontOnShow = true;

    /// <summary>所属层级</summary>
    public UILayer Layer { get { return layer; } }

    /// <summary>是否正在显示</summary>
    public bool IsShowing { get; private set; }

    Canvas cachedCanvas;
    /// <summary>面板根节点的 Canvas（负责层级排序）</summary>
    public Canvas Canvas
    {
        get
        {
            if (cachedCanvas == null) cachedCanvas = EnsureSortingCanvas();
            return cachedCanvas;
        }
    }

    // 固定排序值（由 UIcol 池配置的 sortingOrder 具体数字设置），设置后不再按层级自动分配
    [System.NonSerialized] bool hasFixedOrder;
    [System.NonSerialized] int fixedOrder;

    protected virtual void Awake()
    {
        EnsureSortingCanvas();
        IsShowing = gameObject.activeSelf;

        // 初始按层级基础排序值显示，Show() 时再置顶
        ApplySorting(false);
    }

    /// <summary>
    /// 显示面板：激活 + 应用层级排序 + 置顶，然后回调 OnShow()
    /// </summary>
    public void Show()
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);

        ApplySorting(bringToFrontOnShow);

        IsShowing = true;
        OnShow();
    }

    /// <summary>
    /// 隐藏面板：回调 OnHide() 后关闭显示
    /// </summary>
    public void Hide()
    {
        if (!IsShowing) return;

        IsShowing = false;
        OnHide();
        gameObject.SetActive(false);
    }

    /// <summary>显示 / 隐藏切换</summary>
    public void Toggle()
    {
        if (IsShowing) Hide();
        else Show();
    }

    /// <summary>
    /// 仅置顶：不改变显示状态，提升 sortingOrder 压过同层级面板
    /// （固定排序值模式下不生效，保持固定数字）
    /// </summary>
    public void BringToFront()
    {
        ApplySorting(true);
    }

    /// <summary>
    /// 运行时切换层级并重新应用排序
    /// </summary>
    public void SetLayer(UILayer newLayer)
    {
        layer = newLayer;
        ApplySorting(false);
    }

    /// <summary>
    /// 固定排序值：设置具体数字后，Show / 置顶都不再改变 sortingOrder
    /// （UIcol 池配置里填了 sortingOrder 具体数字时会自动调用）
    /// </summary>
    public void SetFixedSortingOrder(int order)
    {
        hasFixedOrder = true;
        fixedOrder = order;
        Canvas.overrideSorting = true;
        Canvas.sortingOrder = order;
    }

    /// <summary>
    /// 取消固定排序值，恢复按层级自动分配
    /// </summary>
    public void ClearFixedSortingOrder()
    {
        hasFixedOrder = false;
        ApplySorting(false);
    }

    // 应用排序：固定排序值优先，否则按层级分配
    void ApplySorting(bool bringToFront)
    {
        if (hasFixedOrder)
        {
            Canvas.overrideSorting = true;
            Canvas.sortingOrder = fixedOrder;
            return;
        }

        if (UIcol.Instance != null)
        {
            UIcol.Instance.ApplyLayerSorting(Canvas, layer, bringToFront);
        }
    }

    /// <summary>显示时的刷新逻辑（子类重写）</summary>
    protected virtual void OnShow() { }

    /// <summary>隐藏时的清理逻辑（子类重写）</summary>
    protected virtual void OnHide() { }

    // ---- IPoolableUI：配合 UIcol 对象池自动显示 / 隐藏 ----

    /// <summary>生成时默认直接显示；嵌在别的面板里、要等点击才打开的子面板可以重写</summary>
    public virtual void OnSpawned()
    {
        Show();
    }

    public void OnRecycled()
    {
        if (!IsShowing) return;

        IsShowing = false;
        OnHide();
    }

    // 确保根节点有 Canvas（overrideSorting）和 GraphicRaycaster
    Canvas EnsureSortingCanvas()
    {
        cachedCanvas = GetComponent<Canvas>();
        if (cachedCanvas == null) cachedCanvas = gameObject.AddComponent<Canvas>();
        cachedCanvas.overrideSorting = true;

        if (GetComponent<GraphicRaycaster>() == null)
        {
            gameObject.AddComponent<GraphicRaycaster>();
        }
        return cachedCanvas;
    }
}
