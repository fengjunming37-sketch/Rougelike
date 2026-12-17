using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 武器 / 装备选择面板（UI 显示规范：继承 UIPanelBase）。
///
/// 流程：
///   1. CharacterHeroCS 上的装备位按钮被点击 → 调 ShowForSlot(UnitNodeType)
///   2. 面板 Show，根据装备位类型只加载背包（PlayerInventory）里拥有、且当前职业能穿的装备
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
    [Tooltip("只列出背包里拥有的装备；取消勾选 = 列出装备表全部（没有的置灰，不能穿）")]
    public bool onlyOwned = true;

    [Tooltip("只列出当前职业可穿戴的装备")]
    public bool filterByCareer = true;

    [Tooltip("职业不符的装备是否以置灰形式列出；不勾选 = 不加载、不显示")]
    public bool showUnusableAsDisabled = false;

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
        PlayerInventory.OnChanged -= HandleInventoryChanged;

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

    // 角色面板从池里生成时会连子面板一起通知；装备列表只在点装备格（ShowForSlot）时才打开
    public override void OnSpawned()
    {
        Hide();
        gameObject.SetActive(false);   // 上次可能没走 Hide 就跟着角色面板一起关掉了
    }

    protected override void OnShow()
    {
        // 同一个面板可能连续 Show（切装备位），先退订避免重复
        PlayerInventory.OnChanged -= HandleInventoryChanged;
        PlayerInventory.OnChanged += HandleInventoryChanged;
        RefreshList();
    }

    protected override void OnHide()
    {
        PlayerInventory.OnChanged -= HandleInventoryChanged;
        ClearList();
    }

    // 面板开着时获得 / 失去装备：刷新列表
    void HandleInventoryChanged(int itemId, int count)
    {
        EquipmentTable table = EquipmentTable.Instance;
        EquipmentData item = table != null ? table.Get(itemId) : null;
        if (item != null && item.slot == currentSlot) RefreshList();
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

        // 拉装备：当前槽位 + 背包里有的 + （可选）当前职业能穿的
        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            if (item == null) continue;
            if (item.slot != currentSlot) continue;

            bool owned = PlayerInventory.Has(item.id);
            if (onlyOwned && !owned) continue;

            bool usable = owned && (!filterByCareer || item.IsUsableBy(career));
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

        // 已穿着 → 脱下；未穿着 → 穿上。
        // 穿脱成功会触发 OnEquipmentChanged，由 CharacterHeroCS 统一刷新图标和本列表
        if (playerEquip.IsEquipped(itemId))
        {
            playerEquip.UnequipItem(itemId);
        }
        else
        {
            playerEquip.EquipItem(itemId);
        }
    }

    // ---------------- 玩家查询 ----------------

    static PlayerEquipment FindPlayerEquipment()
    {
        // 玩家是动态生成的（PlayerBorn），每次用时再找，不缓存
        return PlayerEquipment.FindScenePlayer();
    }

    static CareerType GetCurrentCareer(PlayerEquipment equip)
    {
        if (equip == null) return CareerType.Warrior;
        PlayerCareer career = equip.GetComponent<PlayerCareer>();
        return career != null ? career.CurrentType : CareerType.Warrior;
    }
}

