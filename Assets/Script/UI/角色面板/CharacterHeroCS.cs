using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>一个装备位按钮：按钮 + 它对应的装备位类型</summary>
[System.Serializable]
public class EquipBtn
{
    [Tooltip("这个按钮代表哪个装备位（武器 / 头盔 / 护甲 / 饰品）")]
    public UnitNodeType slot = UnitNodeType.None;

    [Tooltip("按钮本体（点击后打开 WeaponPanel 并加载该装备位）")]
    public Button equipBtn;

    [Tooltip("装备位图标（可选）：穿上装备后显示装备图，没穿时显示 ADDicon")]
    public Image icon;
}

/// <summary>
/// 角色装备面板（Character_Hero）：
///   · 6 个装备位按钮：武器 / 头盔 / 护甲 / 饰品 1 / 饰品 2 / 饰品 3
///   · 点击任意一个 → 唤醒 WeaponPanel 并按按钮的装备位类型加载装备列表
///   · 装备位图标：穿了装备显示装备图，没穿显示 ADDicon
///   · 继承 UIPanelBase：通过 UIcol 对象池生成 / 回收时自动走 Show / Hide 流程
///
/// 注意：三个饰品按钮的 slot 都是 Accessory，对应装备表里"同槽位互斥"的规则
/// 由 PlayerEquipment.EquipItem 自己处理（穿一件会替换掉同 slot 的另一件）。
/// 如果需要"饰品 1 / 饰品 2 / 饰品 3"是 3 个独立格子，需要把 UnitNodeType 拆成
/// Accessory1/2/3，目前的简化版本共用 Accessory 一个枚举。
/// </summary>
public class CharacterHeroCS : UIPanelBase
{
    [Header("装备位按钮")]
    public EquipBtn WeaponBtn;
    public EquipBtn HelmetBtn;
    public EquipBtn ArmorBtn;
    public EquipBtn firstBtn;     // 饰品 1
    public EquipBtn SecondBtn;    // 饰品 2
    public EquipBtn ThirdBtn;     // 饰品 3
    [Header("属性栏")]
    public TMP_Text Hptext;
    public TMP_Text Deftext;
    public TMP_Text AtkText;
    public TMP_Text MtkText;
    public TMP_Text MovespeedText;
    public TMP_Text AttackSpeedText;

    [Header("图标")]
    [Tooltip("槽位没穿装备时的占位图（加号）")]
    public Sprite ADDicon;

    [Header("面板引用")]
    [Tooltip("装备选择面板（子物体 WeaponPanel，挂 WeaponPanelCS），留空自动查找")]
    public WeaponPanelCS weaponPanel;

    PlayerEquipment subscribedEquip;

    protected override void Awake()
    {
        base.Awake();

        // 自动找 WeaponPanel（一般是本面板的子物体，可能未激活）
        if (weaponPanel == null)
        {
            weaponPanel = GetComponentInChildren<WeaponPanelCS>(true);
        }

        // 装备位默认值（防止忘记在检查器里配）
        ApplyDefaultSlot(WeaponBtn, UnitNodeType.Weapon);
        ApplyDefaultSlot(HelmetBtn, UnitNodeType.Helmet);
        ApplyDefaultSlot(ArmorBtn, UnitNodeType.Armor);
        ApplyDefaultSlot(firstBtn, UnitNodeType.Accessory);
        ApplyDefaultSlot(SecondBtn, UnitNodeType.Accessory);
        ApplyDefaultSlot(ThirdBtn, UnitNodeType.Accessory);

        BindClick(WeaponBtn);
        BindClick(HelmetBtn);
        BindClick(ArmorBtn);
        BindClick(firstBtn);
        BindClick(SecondBtn);
        BindClick(ThirdBtn);
    }

    protected override void OnShow()
    {
        RefreshIcons();
        TrySubscribe();
    }

    protected override void OnHide()
    {
        Unsubscribe();
    }

    static void ApplyDefaultSlot(EquipBtn btn, UnitNodeType type)
    {
        if (btn != null && btn.slot == UnitNodeType.None) btn.slot = type;
    }

    void BindClick(EquipBtn btn)
    {
        if (btn == null || btn.equipBtn == null) return;

        UnitNodeType slot = btn.slot;
        btn.equipBtn.onClick.AddListener(() => OpenWeaponPanel(slot));
    }

    // ---------------- 点击装备位 ----------------

    /// <summary>打开 WeaponPanel 并加载指定装备位的装备</summary>
    public void OpenWeaponPanel(UnitNodeType slot)
    {
        if (weaponPanel == null)
        {
            Debug.LogWarning("[CharacterHero] 没找到 WeaponPanelCS", this);
            return;
        }
        weaponPanel.ShowForSlot(slot);
    }

    // ---------------- 装备位图标 ----------------

    /// <summary>按当前穿着刷新 6 个装备位的图标</summary>
    public void RefreshIcons()
    {
        PlayerEquipment equip = FindPlayerEquipment();
        EquipmentTable table = EquipmentTable.Instance;

        RefreshSlotIcon(WeaponBtn, equip, table);
        RefreshSlotIcon(HelmetBtn, equip, table);
        RefreshSlotIcon(ArmorBtn, equip, table);
        RefreshSlotIcon(firstBtn, equip, table);
        RefreshSlotIcon(SecondBtn, equip, table);
        RefreshSlotIcon(ThirdBtn, equip, table);
    }

    void RefreshSlotIcon(EquipBtn btn, PlayerEquipment equip, EquipmentTable table)
    {
        if (btn == null || btn.icon == null) return;

        Sprite sprite = ADDicon;

        if (equip != null && table != null)
        {
            EquipmentData equippedItem = FindEquippedInSlot(equip, table, btn.slot);
            if (equippedItem != null)
            {
                Sprite itemIcon = equippedItem.GetIcon();
                if (itemIcon != null) sprite = itemIcon;
            }
        }

        btn.icon.sprite = sprite;
        btn.icon.enabled = sprite != null;
    }

    // 该装备位当前穿着的装备（按 slot 匹配的第一件）
    static EquipmentData FindEquippedInSlot(PlayerEquipment equip, EquipmentTable table, UnitNodeType slot)
    {
        CharacterSaveData data = GetCharacterSaveData();
        if (data == null || data.equippedItems == null) return null;

        for (int i = 0; i < data.equippedItems.Count; i++)
        {
            EquipmentData item = table.Get(data.equippedItems[i]);
            if (item != null && item.slot == slot) return item;
        }
        return null;
    }

    static CharacterSaveData GetCharacterSaveData()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return null;
        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        return data.playerSaveDataNow.character;
    }

    static PlayerEquipment FindPlayerEquipment()
    {
        UnitPlayer player = FindObjectOfType<UnitPlayer>();
        return player != null ? player.GetComponent<PlayerEquipment>() : null;
    }

    // ---------------- 装备变化订阅 ----------------

    // 玩家装备变化时刷新图标（玩家是动态生成的，先在 Update 里懒订阅）
    void TrySubscribe()
    {
        PlayerEquipment equip = FindPlayerEquipment();
        if (equip == null || equip == subscribedEquip) return;

        Unsubscribe();
        subscribedEquip = equip;
        subscribedEquip.OnEquipmentChanged += RefreshIcons;
    }

    void Unsubscribe()
    {
        if (subscribedEquip != null)
        {
            subscribedEquip.OnEquipmentChanged -= RefreshIcons;
            subscribedEquip = null;
        }
    }

    void Update()
    {
        // 玩家晚于面板生成时也能接上订阅
        if (subscribedEquip == null) TrySubscribe();
    }
}

