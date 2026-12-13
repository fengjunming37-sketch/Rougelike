using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 玩家状态表现 UI（HUD）：
///   · 只订阅 PlayerManagerCS 的事件刷新表现，绝不修改状态数据（表现 / 数据分层）
///   · 生命条（Slider，value = 当前生命）+ 生命文本（受击闪烁、低血量变红）
///   · 当前状态文本（正常 / 战斗中 / 减益 / 被控制 / 死亡）+ 死亡遮罩
///   · 金币文本
///   · Buff / Debuff 图标列表（模板生成，自动倒计时 + 叠层显示）
///   · 管理终端比 UI 晚创建时会自动重连（动态生成场景也安全）
/// 挂在 HUD 节点上即可（Canvas 下的常驻部件，不需要独立 Canvas）。
/// </summary>
public class UIPlayerStateCS : MonoBehaviour
{
    [Header("生命")]
    [Tooltip("血条 Slider：value 直接等于当前生命，范围自动同步为 0 ~ maxHp（0~1 或 0~100 的旧配置都会被纠正）；低血量给 fillRect 变红，受击闪白")]
    public Slider hpBar;

    [Tooltip("生命文本，如 75/100；留空不显示")]
    public TMP_Text hpText;

    [Tooltip("正常血量的血条颜色")]
    public Color hpNormalColor = new Color(0.29f, 0.78f, 0.31f);

    [Tooltip("低血量的血条颜色")]
    public Color hpLowColor = new Color(0.89f, 0.22f, 0.22f);

    [Tooltip("低血量阈值（0~1）；-1 = 用管理终端的 lowHpRatio")]
    public float lowHpRatio = -1f;

    [Tooltip("受击时血条闪烁次数")]
    public int hitFlashTimes = 3;

    [Tooltip("受击闪烁间隔（秒）")]
    public float hitFlashInterval = 0.05f;

    [Header("状态")]
    [Tooltip("当前状态文本；留空不显示")]
    public TMP_Text stateText;

    [Tooltip("死亡时显示的节点（图标 / 遮罩），留空不使用")]
    public GameObject deadOverlay;

    [Header("金币")]
    [Tooltip("金币文本；留空不显示")]
    public TMP_Text goldText;

    [Header("Buff 图标")]
    [Tooltip("图标生成的父节点")]
    public Transform buffRoot;

    [Tooltip("图标模板：自带 Image（图标）+ 可选子物体 TMP_Text（倒计时 / 层数），生成时自动隐藏")]
    public GameObject buffIconTemplate;

    // ---------------- 运行时 ----------------

    PlayerManagerCS mgr;
    bool subscribed;
    Coroutine flashRoutine;
    int lastHp = -1;
    float lastRatio;        // 上次的生命比例（闪烁结束后用来恢复正确颜色）
    bool boundLogged;   // 找不到管理终端只警告一次

    readonly List<BuffIconRef> icons = new List<BuffIconRef>();

    /// <summary>一个图标和它对应的数据（BuffData 是引用，倒计时由管理终端维护）</summary>
    class BuffIconRef
    {
        public BuffData buff;
        public GameObject go;
        public TMP_Text label;
        public string lastLabel;
    }

    void OnEnable()
    {
        TrySubscribe();
    }

    void OnDisable()
    {
        Unsubscribe();
        ClearIcons();
        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            flashRoutine = null;
        }
    }

    void Update()
    {
        // 管理终端可能晚于本 UI 创建（动态生成），持续尝试重连
        if (!subscribed) TrySubscribe();

        // 图标上的倒计时 / 层数（只有变化时才写文本）
        for (int i = 0; i < icons.Count; i++)
        {
            BuffIconRef icon = icons[i];
            if (icon.label == null) continue;

            string text = FormatBuffLabel(icon.buff);
            if (text != icon.lastLabel)
            {
                icon.label.text = text;
                icon.lastLabel = text;
            }
        }
    }

    /// <summary>强制刷新全部表现（管理终端重建 / 换局后可手动调用）</summary>
    public void Refresh()
    {
        RefreshHp();
        RefreshState();
        RefreshGold();
        RebuildIcons();
    }

    // ---------------- 订阅管理终端 ----------------

    void TrySubscribe()
    {
        if (subscribed) return;

        mgr = PlayerManagerCS.Instance;
        if (mgr == null)
        {
            if (!boundLogged)
            {
                Debug.LogWarning($"{name} : 场景里没有 PlayerManagerCS，状态 UI 等待重连", this);
                boundLogged = true;
            }
            return;
        }

        mgr.OnHpChanged += HandleHp;
        mgr.OnStateChanged += HandleState;
        mgr.OnBuffAdded += HandleBuffAdded;
        mgr.OnBuffRemoved += HandleBuffRemoved;
        mgr.OnGoldChanged += HandleGold;
        mgr.OnDead += HandleDead;
        mgr.OnRevived += HandleRevived;

        subscribed = true;
        Refresh();
    }

    void Unsubscribe()
    {
        if (!subscribed || mgr == null) return;

        mgr.OnHpChanged -= HandleHp;
        mgr.OnStateChanged -= HandleState;
        mgr.OnBuffAdded -= HandleBuffAdded;
        mgr.OnBuffRemoved -= HandleBuffRemoved;
        mgr.OnGoldChanged -= HandleGold;
        mgr.OnDead -= HandleDead;
        mgr.OnRevived -= HandleRevived;

        subscribed = false;
        mgr = null;
    }

    // ---------------- 事件处理 ----------------

    void HandleHp(int current, int max)
    {
        float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
        lastRatio = ratio;

        if (hpBar != null)
        {
            // 范围自动同步：value 语义 = 当前生命（无论原来配的是 0~1 还是 0~100）
            if (hpBar.minValue != 0f) hpBar.minValue = 0f;
            if (hpBar.maxValue != max) hpBar.maxValue = max;
            hpBar.value = current;

            ApplyHpColor(ratio);
        }

        if (hpText != null) hpText.text = current + "/" + max;

        // 掉血才闪，加血不闪
        if (lastHp >= 0 && current < lastHp) StartFlash();
        lastHp = current;
    }

    /// <summary>血条着色目标：优先 Slider 的 fillRect 上的 Image（填充图），其次 targetGraphic</summary>
    Graphic HpColorTarget
    {
        get
        {
            if (hpBar == null) return null;

            if (hpBar.fillRect != null)
            {
                Image fill = hpBar.fillRect.GetComponent<Image>();
                if (fill != null) return fill;
            }
            return hpBar.targetGraphic;
        }
    }

    /// <summary>按生命比例给血条上色（正常 / 低血量）</summary>
    void ApplyHpColor(float ratio)
    {
        Graphic target = HpColorTarget;
        if (target == null) return;
        target.color = ratio < LowThreshold() ? hpLowColor : hpNormalColor;
    }

    void HandleState(PlayerStateType newState)
    {
        if (stateText != null) stateText.text = StateName(newState);
        if (deadOverlay != null) deadOverlay.SetActive(newState == PlayerStateType.Dead);
    }

    void HandleGold(int gold)
    {
        if (goldText != null) goldText.text = gold.ToString();
    }

    void HandleDead()
    {
        if (deadOverlay != null) deadOverlay.SetActive(true);
        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            flashRoutine = null;
        }
    }

    void HandleRevived()
    {
        if (deadOverlay != null) deadOverlay.SetActive(false);
        RefreshHp();
    }

    void HandleBuffAdded(BuffData buff)
    {
        RebuildIcons();
    }

    void HandleBuffRemoved(BuffData buff)
    {
        RebuildIcons();
    }

    // ---------------- 刷新 ----------------

    void RefreshHp()
    {
        if (mgr == null) return;
        HandleHp(mgr.Hp, mgr.MaxHp);
        lastHp = mgr.Hp;
    }

    void RefreshState()
    {
        if (mgr == null) return;
        HandleState(mgr.State);
    }

    void RefreshGold()
    {
        if (mgr == null) return;
        HandleGold(mgr.Gold);
    }

    float LowThreshold()
    {
        if (lowHpRatio >= 0f) return lowHpRatio;
        return mgr != null ? mgr.lowHpRatio : 0.3f;
    }

    /// <summary>受击时血条闪白</summary>
    void StartFlash()
    {
        if (HpColorTarget == null) return;
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(FlashRoutine());
    }

    IEnumerator FlashRoutine()
    {
        Graphic target = HpColorTarget;
        if (target == null)
        {
            flashRoutine = null;
            yield break;
        }

        Color flashColor = Color.white;

        for (int i = 0; i < Mathf.Max(1, hitFlashTimes); i++)
        {
            target.color = flashColor;
            yield return new WaitForSeconds(hitFlashInterval);

            ApplyHpColor(lastRatio);   // 每次恢复都按当前血量比例上色，阈值变了也不会恢复成旧颜色
            yield return new WaitForSeconds(hitFlashInterval);
        }

        ApplyHpColor(lastRatio);
        flashRoutine = null;
    }

    // ---------------- Buff 图标 ----------------

    void RebuildIcons()
    {
        ClearIcons();

        if (mgr == null || buffRoot == null || buffIconTemplate == null) return;

        IReadOnlyList<BuffData> buffs = mgr.Buffs;
        for (int i = 0; i < buffs.Count; i++)
        {
            BuffData buff = buffs[i];
            if (buff == null) continue;

            GameObject go = Instantiate(buffIconTemplate, buffRoot);
            go.SetActive(true);
            go.name = "Buff_" + buff.id;

            Image iconImage = go.GetComponent<Image>();
            if (iconImage != null && buff.icon != null) iconImage.sprite = buff.icon;

            TMP_Text label = go.GetComponentInChildren<TMP_Text>(true);

            icons.Add(new BuffIconRef
            {
                buff = buff,
                go = go,
                label = label,
                lastLabel = null   // 下一帧 Update 写入首次文本
            });
        }
    }

    void ClearIcons()
    {
        for (int i = 0; i < icons.Count; i++)
        {
            if (icons[i].go != null) Destroy(icons[i].go);
        }
        icons.Clear();
    }

    static string FormatBuffLabel(BuffData buff)
    {
        if (buff == null) return string.Empty;

        if (buff.duration > 0f) return Mathf.CeilToInt(buff.duration) + "s";
        if (buff.stack > 1) return "x" + buff.stack;
        return string.IsNullOrEmpty(buff.displayName) ? buff.id : buff.displayName;
    }

    // ---------------- 工具 ----------------

    static string StateName(PlayerStateType state)
    {
        switch (state)
        {
            case PlayerStateType.Normal: return "正常";
            case PlayerStateType.Battle: return "战斗中";
            case PlayerStateType.Debuff: return "减益";
            case PlayerStateType.Controlled: return "被控制";
            case PlayerStateType.Dead: return "死亡";
            default: return state.ToString();
        }
    }
}
