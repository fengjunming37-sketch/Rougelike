using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 武器 / 装备选择面板（UI 显示规范：继承 UIPanelBase）。
///
/// 流程：
///   1. CharacterHeroCS 上的装备位按钮被点击 → 调 ShowForSlot(UnitNodeType)
///   2. 面板 Show，根据装备位类型从 EquipmentTable 取当前职业能穿的装备
///   3. 用 UIcol 池在 Content 下生成 WeaponItem 列表
///   4. 点击某件装备 → 玩家角色 PlayerEquipment.EquipItem(id) → 刷新显示
///
/// 面板字段全部留空可自动按名字查找：
///   Content / ScrollRect / Text_Title / CloseBtn
/// </summary>
public class WeaponPanelCS : UIPanelBase
{
    [Header("列表")]
    [Tooltip("WeaponItem 预制体（挂 WeaponItem 脚本）")]
    public WeaponItem weaponItemPrefab;

    [Tooltip("条目生成父节点（ScrollRect/Viewport/Content），留空自动查找")]
    public Transform content;

    [Tooltip("整个 ScrollRect（可选，用于显示 / 隐藏空态）")]
    public ScrollRect scrollRect;

    [Header("标题与按钮")]
    [Tooltip("标题文本（Text_Title），自动显示当前装备位名")]
    public TextMeshProUGUI titleText;

    [Tooltip("关闭按钮（可选），点击关闭面板")]
    public Button closeButton;

    [Header("过滤")]
    [Tooltip("只列出当前职业可穿戴的装备")]
    public bool filterByCareer = true;

    [Tooltip("职业不符的装备是否以置灰形式列出（否则直接不显示）")]
    public bool showUnusableAsDisabled = true;

    // 当前装备位类型（ weapons / helmet / armor / accessory ... ）
    UnitNodeType currentSlot = UnitNodeType.None;

    // 已生成的条目（RecycleChildren 走 UIcol，无需手动维护，保留引用方便刷新）
    readonly List<WeaponItem> spawned = new List<WeaponItem>();

    protected override void Awake()
    {
        base.Awake();
        AutoWire();

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(Hide);
        }
    }

    void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(Hide);
        }
    }

    void AutoWire()
    {
        if (content == null)
        {
            Transform t = FindDeep(transform, "Content");
            if (t != null) content = t;
        }
        if (scrollRect == null) scrollRect = GetComponentInChildren<ScrollRect>(true);
        if (titleText == null)
        {
            Transform t = FindDeep(transform, "Text_Title");
            if (t != null) titleText = t.GetComponent<TextMeshProUGUI>();
        }
        if (closeButton == null)
        {
            Transform t = FindDeep(transform, "CloseBtn");
            if (t == null) t = FindDeep(transform, "Button_Close");
            if (t != null) closeButton = t.GetComponent<Button>();
        }
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        foreach (Transform child in root)
        {
            if (child.name == name) return child;
            Transform r = FindDeep(child, name);
            if (r != null) return r;
        }
        return null;
    }

    // ---------------- 对外接口 ----------------

    /// <summary>
    /// 打开面板并加载某个装备位类型的装备列表。
    /// 重复点击同一个装备位 = 刷新列表；不同装备位 = 切换并刷新。
    /// </summary>
    public void ShowForSlot(UnitNodeType slot)
    {
        currentSlot = slot;
        Show();
    }

    // ---------------- UIPanelBase ----------------

    protected override void OnShow()
    {
        RefreshList();
    }

    protected override void OnHide()
    {
        ClearList();
    }

    // ---------------- 列表刷新 ----------------

    /// <summary>重新拉装备表，刷新 WeaponItem 列表</summary>
    public void RefreshList()
    {
        if (content == null || weaponItemPrefab == null) return;

        // 标题
        if (titleText != null)
        {
            titleText.text = UnitNodeTypeUtil.GetDisplayName(currentSlot);
        }

        // 清掉旧的（进池复用）
        ClearList();

        EquipmentTable table = EquipmentTable.Instance;
        if (table == null || table.items == null) return;

        PlayerEquipment playerEquip = FindPlayerEquipment();
        CareerType career = GetCurrentCareer(playerEquip);

        // 拉装备：当前槽位 + （可选）当前职业能穿的
        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            if (item == null) continue;
            if (item.slot != currentSlot) continue;

            bool usable = !filterByCareer || item.IsUsableBy(career);
            if (!usable && !showUnusableAsDisabled) continue;

            WeaponItem entry = UIcol.Instance != null
                ? UIcol.Instance.Spawn(weaponItemPrefab, content)
                : Instantiate(weaponItemPrefab, content);

            if (entry == null) continue;

            bool equipped = playerEquip != null && playerEquip.IsEquipped(item.id);
            entry.Bind(item, equipped, usable);
            entry.OnClicked += HandleItemClicked;
            spawned.Add(entry);
        }
    }

    void ClearList()
    {
        for (int i = 0; i < spawned.Count; i++)
        {
            if (spawned[i] == null) continue;
            spawned[i].OnClicked -= HandleItemClicked;
            spawned[i].Clear();

            if (UIcol.Instance != null) UIcol.Instance.Recycle(spawned[i].gameObject);
            else Destroy(spawned[i].gameObject);
        }
        spawned.Clear();
    }

    // ---------------- 点击装备 ----------------

    void HandleItemClicked(int itemId)
    {
        PlayerEquipment playerEquip = FindPlayerEquipment();
        if (playerEquip == null)
        {
            Debug.LogWarning("[WeaponPanel] 场景里没有 PlayerEquipment", this);
            return;
        }

        // 已穿着 → 脱下；未穿着 → 穿上
        if (playerEquip.IsEquipped(itemId))
        {
            playerEquip.UnequipItem(itemId);
        }
        else
        {
            playerEquip.EquipItem(itemId);
        }

        RefreshList();
    }

    // ---------------- 玩家查询 ----------------

    static PlayerEquipment FindPlayerEquipment()
    {
        // 玩家是动态生成的（PlayerBorn），每次用时再找，不缓存
        UnitPlayer player = FindObjectOfType<UnitPlayer>();
        return player != null ? player.GetComponent<PlayerEquipment>() : null;
    }

    static CareerType GetCurrentCareer(PlayerEquipment equip)
    {
        if (equip == null) return CareerType.Warrior;
        PlayerCareer career = equip.GetComponent<PlayerCareer>();
        return career != null ? career.CurrentType : CareerType.Warrior;
    }
}

