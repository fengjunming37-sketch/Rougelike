using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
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
///   · 中间的展示模特（displayPlayer）始终照搬面板外角色的外观：职业武器、皮肤、装备都一致；
///     穿脱装备改的是面板外的角色和存档，模特下一帧自动跟上，所以两边永远同步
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

    [Tooltip("装备图标在格子里的最大边长（按图案实际大小等比缩放，不含透明边）")]
    public float equipIconSize = 110f;

    [Tooltip("装备格的 Canvas（Group_Slot），画在展示模特前面，图标才不会被模特手里的武器挡住")]
    public Canvas slotCanvas;

    [Header("面板引用")]
    [Tooltip("装备选择面板（子物体 WeaponPanel，挂 WeaponPanelCS），留空自动查找")]
    public WeaponPanelCS weaponPanel;

    [Header("展示模特")]
    [Tooltip("面板中间展示的角色（UnitPlayer），外观跟着面板外的玩家走；留空自动在子物体里找第一个")]
    public UnitPlayer displayPlayer;

    PlayerEquipment subscribedEquip;
    UnitPlayer scenePlayer;          // 面板外的玩家（外观来源）
    SortingGroup displaySorting;
    readonly Dictionary<Image, Vector2> addIconSizes = new Dictionary<Image, Vector2>();   // 占位加号的原始大小

    protected override void Awake()
    {
        base.Awake();

        // 自动找 WeaponPanel（一般是本面板的子物体，可能未激活）
        if (weaponPanel == null)
        {
            weaponPanel = GetComponentInChildren<WeaponPanelCS>(true);
        }

        if (displayPlayer == null) displayPlayer = GetComponentInChildren<UnitPlayer>(true);
        if (displayPlayer != null) displaySorting = displayPlayer.GetComponentInChildren<SortingGroup>(true);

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
        TrySubscribe();
        RefreshIcons();
        SyncDisplay();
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

    // ---------------- 展示模特 ----------------

    // 模特照搬面板外角色现在的外观，并保证画在本面板的底图前面
    void SyncDisplay()
    {
        if (displayPlayer == null) return;

        if (scenePlayer != null) displayPlayer.CopyLookFrom(scenePlayer);

        // 模特是 SpriteRenderer，排序值比面板低会被底图挡住；面板的排序值运行时才分配，所以跟着改
        if (displaySorting != null)
        {
            int order = Canvas.sortingOrder + 1;
            if (displaySorting.sortingOrder != order) displaySorting.sortingOrder = order;
            if (displaySorting.sortingLayerID != Canvas.sortingLayerID) displaySorting.sortingLayerID = Canvas.sortingLayerID;
        }

        // 装备格再往前一层
        if (slotCanvas != null)
        {
            int order = Canvas.sortingOrder + 2;
            if (!slotCanvas.overrideSorting) slotCanvas.overrideSorting = true;
            if (slotCanvas.sortingOrder != order) slotCanvas.sortingOrder = order;
            if (slotCanvas.sortingLayerID != Canvas.sortingLayerID) slotCanvas.sortingLayerID = Canvas.sortingLayerID;
        }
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

        // 装备列表要压在本面板、展示模特和装备格上面。本面板可能用对象池指定的固定排序值，
        // 按层级自动分配的值不一定比它大，所以跟着本面板算
        weaponPanel.SetFixedSortingOrder(Canvas.sortingOrder + 3);
        weaponPanel.ShowForSlot(slot);
    }

    // ---------------- 装备位图标 ----------------

    /// <summary>按当前穿着刷新 6 个装备位的图标：穿了显示装备图，没穿显示 ADDicon</summary>
    public void RefreshIcons()
    {
        RefreshSlotIcon(WeaponBtn, 0);
        RefreshSlotIcon(HelmetBtn, 0);
        RefreshSlotIcon(ArmorBtn, 0);

        // 三个饰品格共用一个装备位：第几格显示穿着的第几件，没有那么多件的格子显示加号
        RefreshSlotIcon(firstBtn, 0);
        RefreshSlotIcon(SecondBtn, 1);
        RefreshSlotIcon(ThirdBtn, 2);
    }

    void RefreshSlotIcon(EquipBtn btn, int index)
    {
        if (btn == null || btn.icon == null) return;

        Image icon = btn.icon;
        if (!addIconSizes.ContainsKey(icon)) addIconSizes[icon] = icon.rectTransform.sizeDelta;

        EquipmentData item = FindEquippedInSlot(btn.slot, index);
        Sprite sprite = item != null ? item.GetIcon() : null;

        if (sprite != null)
        {
            icon.sprite = sprite;
            FitIcon(icon, sprite);
        }
        else
        {
            icon.sprite = ADDicon;
            icon.rectTransform.sizeDelta = addIconSizes[icon];
            icon.rectTransform.anchoredPosition = Vector2.zero;
        }
        icon.enabled = icon.sprite != null;
    }

    // 装备图大小不一、四周还可能留透明边：按图案实际范围等比缩放并居中（图标锚点在格子中心）
    void FitIcon(Image icon, Sprite sprite)
    {
        Vector2[] vertices = sprite.vertices;
        if (vertices.Length == 0) return;

        Vector2 min = vertices[0];
        Vector2 max = vertices[0];
        for (int i = 1; i < vertices.Length; i++)
        {
            min = Vector2.Min(min, vertices[i]);
            max = Vector2.Max(max, vertices[i]);
        }

        // 顶点是相对轴心的单位坐标，换算成整张图内的像素坐标
        float ppu = sprite.pixelsPerUnit;
        Vector2 size = (max - min) * ppu;
        Vector2 center = (min + max) * 0.5f * ppu + sprite.pivot;

        float longest = Mathf.Max(size.x, size.y);
        if (longest <= 0f) return;

        float scale = equipIconSize / longest;
        icon.rectTransform.sizeDelta = sprite.rect.size * scale;
        icon.rectTransform.anchoredPosition = (sprite.rect.size * 0.5f - center) * scale;
    }

    // 该装备位上穿着的第 index 件装备（从 0 数），没有返回 null。
    // 换职业后当前职业不能用的装备不生效，列表里也不显示，这里一样当作没穿
    EquipmentData FindEquippedInSlot(UnitNodeType slot, int index)
    {
        CharacterSaveData data = GetCharacterSaveData();
        EquipmentTable table = EquipmentTable.Instance;
        if (data == null || data.equippedItems == null || table == null) return null;

        for (int i = 0; i < data.equippedItems.Count; i++)
        {
            EquipmentData item = table.Get(data.equippedItems[i]);
            if (item == null || item.slot != slot) continue;
            if (subscribedEquip != null && !subscribedEquip.CanEquip(item)) continue;
            if (index-- == 0) return item;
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

    // ---------------- 装备变化订阅 ----------------

    // 不管是在本面板还是在面板外换的装备，图标和打开着的装备列表都刷新
    void HandleEquipmentChanged()
    {
        RefreshIcons();
        if (weaponPanel != null && weaponPanel.IsShowing) weaponPanel.RefreshList();
    }

    // 玩家是动态生成的，OnShow 时可能还没有，Update 里会再试
    void TrySubscribe()
    {
        PlayerEquipment equip = PlayerEquipment.FindScenePlayer();
        if (equip == null || equip == subscribedEquip) return;

        Unsubscribe();
        subscribedEquip = equip;
        subscribedEquip.OnEquipmentChanged += HandleEquipmentChanged;
        scenePlayer = equip.GetComponent<UnitPlayer>();
    }

    void Unsubscribe()
    {
        if (subscribedEquip != null)
        {
            subscribedEquip.OnEquipmentChanged -= HandleEquipmentChanged;
            subscribedEquip = null;
        }
        scenePlayer = null;
    }

    void Update()
    {
        // 玩家晚于面板生成时也能接上订阅
        if (subscribedEquip != null) return;

        TrySubscribe();
        if (subscribedEquip != null) RefreshIcons();
    }

    void LateUpdate()
    {
        SyncDisplay();
    }

    void OnDestroy()
    {
        Unsubscribe();
    }
}

