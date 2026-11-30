using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Lobby 界面主控：接入各个入口按钮 + 悬停 Focus 反馈
///   · 自动接入：按名字找 PveBtn / HeroBtn / PvpBtn / CardBtn / StoreBtn（检查器留空即可），
///     节点上没有 Button 组件会自动补一个（transition=None，表现统一交给 Focus 动画）
///   · 悬停 Focus：每个按钮自动挂 UIButtonFocus，鼠标移入播放 Focus 弹出动画、移出收回
///   · 点击：统一走 OnXxx() 方法（可被其它脚本调用），检查器的 UnityEvent 还能再挂补充逻辑
///   · 重复调用 BindAll() 不会重复挂点击回调
/// </summary>
public class LobbyCS : MonoBehaviour
{
    [Header("入口按钮（留空按名字自动查找 / 自动补 Button）")]
    public Button PveBtn;
    public Button HeroBtn;
    public Button PvpBtn;
    public Button CardBtn;
    public Button StoreBtn;

    [Header("点击可选目标")]
    [Tooltip("商店面板，点击 StoreBtn 打开；留空自动找场景里名为 ShopPanel 的节点")]
    public GameObject shopPanel;

    [Header("悬停 Focus 动画")]
    [Tooltip("悬停时按钮本体放大的倍率（1 = 不放大）")]
    public float hoverButtonScale = 1.05f;

    [Tooltip("Focus 弹入动画时长（秒）")]
    public float focusAnimTime = 0.15f;

    [Header("额外点击回调（可选，在 OnXxx() 之后触发）")]
    public UnityEvent onPveClick;
    public UnityEvent onHeroClick;
    public UnityEvent onPvpClick;
    public UnityEvent onCardClick;
    public UnityEvent onStoreClick;

    bool bound;

    void Start()
    {
        BindAll();
    }

    /// <summary>接入所有按钮（找引用 → 补 Button → 挂 Focus 动画 → 挂点击回调）</summary>
    [ContextMenu("接入按钮")]
    public void BindAll()
    {
        if (bound) return;
        bound = true;

        PveBtn = BindButton(PveBtn, "PveBtn", null, OnPveBtn);
        HeroBtn = BindButton(HeroBtn, "HeroBtn", null, OnHeroBtn);
        PvpBtn = BindButton(PvpBtn, "PvpBtn", null, OnPvpBtn);
        CardBtn = BindButton(CardBtn, "CardBtn", null, OnCardBtn);
        // 场景里的商店按钮节点叫 "StoreBtm"（拼写如此），两个名字都认
        StoreBtn = BindButton(StoreBtn, "StoreBtn", "StoreBtm", OnStoreBtn);
    }

    // ---------------- 点击处理（外部可直接调用） ----------------

    /// <summary>PVE 入口</summary>
    public void OnPveBtn()
    {
        Debug.Log("[Lobby] PVE 入口：TODO 进入关卡选择 / 开始战斗", this);
        onPveClick?.Invoke();
    }

    /// <summary>英雄入口</summary>
    public void OnHeroBtn()
    {
        Debug.Log("[Lobby] 英雄入口：TODO 打开英雄界面", this);
        onHeroClick?.Invoke();
    }

    /// <summary>PVP 入口</summary>
    public void OnPvpBtn()
    {
        Debug.Log("[Lobby] PVP 入口：TODO 进入 PVP", this);
        onPvpClick?.Invoke();
    }

    /// <summary>卡牌入口</summary>
    public void OnCardBtn()
    {
        Debug.Log("[Lobby] 卡牌入口：TODO 打开卡牌界面", this);
        onCardClick?.Invoke();
    }

    /// <summary>商店入口：默认打开 ShopPanel</summary>
    public void OnStoreBtn()
    {
        if (shopPanel == null) shopPanel = FindShopPanel();

        if (shopPanel != null)
        {
            shopPanel.SetActive(true);
        }
        else
        {
            Debug.LogWarning("[Lobby] 没找到 ShopPanel，商店入口未生效", this);
        }

        onStoreClick?.Invoke();
    }

    GameObject FindShopPanel()
    {
        // 先在 Lobby 子树里找，找不到再全局找
        Transform t = UIButtonFocus.FindDeepChild(transform, "ShopPanel");
        if (t != null) return t.gameObject;

        GameObject go = GameObject.Find("ShopPanel");
        return go;
    }

    // ---------------- 接入 ----------------

    Button BindButton(Button btn, string primaryName, string fallbackName, UnityAction onClick)
    {
        // 1. 找节点（检查器没拖就按名字深搜）
        if (btn == null)
        {
            Transform t = UIButtonFocus.FindDeepChild(transform, primaryName);
            if (t == null && !string.IsNullOrEmpty(fallbackName))
                t = UIButtonFocus.FindDeepChild(transform, fallbackName);

            if (t == null)
            {
                Debug.LogWarning($"[Lobby] 没找到按钮节点「{primaryName}」，跳过接入", this);
                return null;
            }

            // 2. 没有 Button 组件就补一个（表现交给 Focus，transition 关掉）
            btn = t.GetComponent<Button>();
            if (btn == null)
            {
                btn = t.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
            }
        }

        // 3. 点击回调（先移除再加，重复 BindAll 不会触发两次）
        btn.onClick.RemoveListener(onClick);
        btn.onClick.AddListener(onClick);

        // 4. 悬停 Focus 动画
        UIButtonFocus focus = btn.GetComponent<UIButtonFocus>();
        if (focus == null) focus = btn.gameObject.AddComponent<UIButtonFocus>();
        focus.buttonScale = hoverButtonScale;
        focus.enterDuration = focusAnimTime;

        return btn;
    }
}
