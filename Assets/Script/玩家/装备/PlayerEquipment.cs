using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家穿戴的装备 ↔ 存档。挂在玩家根物体上（和 UnitPlayer 同一个物体；PlayerBorn 生成角色时没挂会自动补）。
///
/// 装备槽位 = UnitPlayer.unitNodes 里登记的换装节点（头发 / 上衣 / 鞋 / 袖套 / 背部 …）。
/// 想让武器、盾也进存档，把 R_Weapon / L_Weapon / R_Shield / L_Shield 加进 unitNodes 即可；
/// 没登记时武器 / 盾的外观 = 穿着的装备（equippedItems），没穿就用职业自带的。
/// 头盔 / 护甲同理：穿在头发 / 衣服外面的头盔、护甲、肩甲节点上，外观只看 equippedItems，没穿就是空的。
///
/// 存档里每个槽位记：槽位路径 + 部件表 ID（UnitPartTable）+ 颜色，
/// 位置在 PlayerSaveData.character.equipment。
///
/// 装备表（EquipmentTable）里的装备用 EquipItem / UnequipItem 穿脱：换外观 + 数值加成，
/// 穿着的装备 ID 记在 PlayerSaveData.character.equippedItems；只能穿背包（PlayerInventory）里有的。
///
/// 开局顺序：职业先套自己的武器（PlayerCareer），再用存档里的装备覆盖（存档优先）。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-40)]   // 排在 PlayerCareer(-50) 之后
public class PlayerEquipment : MonoBehaviour
{
    [Tooltip("开局把存档里的装备穿到角色身上")]
    public bool applyOnStart = true;

    [Tooltip("节点颜色也一起存 / 读")]
    public bool saveColors = true;

    [Tooltip("装备数值是否加进 PlayerManagerCS（UI 展示模特要关掉，避免给玩家重复加成）")]
    public bool affectStats = true;

    public bool logApply = false;

    private UnitPlayer unitPlayer;
    private PlayerCareer career;
    private EquipStats appliedStats;   // 已经加到 PlayerManagerCS 上的装备加成

    /// <summary>穿着的装备或数值加成变化后触发</summary>
    public event System.Action OnEquipmentChanged;

    // ---------------- 生命周期 ----------------

    void Awake()
    {
        unitPlayer = GetComponent<UnitPlayer>();
        career = GetComponent<PlayerCareer>();

        if (career != null) career.OnCareerChanged += OnCareerChanged;
    }

    void OnDestroy()
    {
        if (career != null) career.OnCareerChanged -= OnCareerChanged;

        // 角色销毁：把加到玩家状态终端上的装备加成退回去，下一个角色重新加，不会叠两次
        PlayerManagerCS manager = PlayerManagerCS.Instance;
        if (manager != null && affectStats && !appliedStats.IsZero)
        {
            manager.attack -= appliedStats.attack;
            manager.defense -= appliedStats.defense;
            if (appliedStats.maxHp != 0) manager.SetMaxHp(manager.maxHp - appliedStats.maxHp);
        }
    }

    void Start()
    {
        if (applyOnStart) ApplySaved();
        RefreshStats();
    }

    // 玩家切职业：职业可能换掉了登记在 unitNodes 里的武器，把结果记进存档数据。
    // 这里只改内存，写盘由 PlayerCareer 按它的 save 开关统一做。
    void OnCareerChanged(CareerBase oldCareer, CareerBase newCareer)
    {
        // 开局还原存档职业时不记：那时装备还没读回来，记了会把存档里的装备冲掉
        if (career != null && career.IsRestoring) return;

        ApplyOverlayItems();   // 新职业刚套上自带武器，穿着的武器 / 盾 / 头盔 / 护甲能用的话再换回来
        Capture();
        RefreshStats();   // 换了职业，有的装备可能不再生效
    }

    // ---------------- 对外接口 ----------------

    /// <summary>
    /// 场景里真正的玩家（面板外的角色）身上的装备组件；角色还没生成时返回 null。
    /// UI 面板里的展示模特也是 UnitPlayer，直接 FindObjectOfType 可能拿到模特，所以统一从这里取。
    /// </summary>
    public static PlayerEquipment FindScenePlayer()
    {
        PlayerBorn born = FindObjectOfType<PlayerBorn>();
        if (born != null && born.Player != null) return born.Player.GetComponent<PlayerEquipment>();

        foreach (PlayerEquipment candidate in FindObjectsOfType<PlayerEquipment>())
        {
            if (candidate.GetComponentInParent<Canvas>() == null) return candidate;
        }
        return null;
    }

    /// <summary>把存档里的装备穿到角色身上；返回实际换了几个槽位</summary>
    public int ApplySaved()
    {
        int applied = ApplySavedNodes() + ApplyOverlayItems();
        if (logApply) Debug.Log($"{name} : 已从存档穿上 {applied} 件装备", this);
        return applied;
    }

    // 登记在 unitNodes 里的节点：按存档里记的部件还原
    int ApplySavedNodes()
    {
        CharacterSaveData save = GetCharacterSave();
        if (save == null || save.equipment == null || save.equipment.Count == 0) return 0;
        if (unitPlayer == null) return 0;

        UnitPartTable table = UnitPartTable.Instance;
        List<UnitNode> nodes = unitPlayer.GetValidNodes();
        int applied = 0;

        for (int i = 0; i < nodes.Count; i++)
        {
            UnitNode node = nodes[i];
            EquipSlotData data = save.GetEquip(GetSlotKey(node));
            if (data == null) continue;   // 存档里没有这个槽位（存档之后新加的节点）：保持预制体原样

            if (data.partId == EquipSlotData.Empty)
            {
                node.SetSprite(null);
                applied++;
            }
            else if (data.partId > 0)
            {
                Sprite sprite = table != null ? table.GetSprite(data.partId) : null;
                if (sprite != null)
                {
                    node.SetSprite(sprite);
                    applied++;
                }
                else
                {
                    Debug.LogWarning($"{name} : 存档里槽位「{node.NodeName}」的部件 {data.partId} 在部件表里找不到，保持原样", this);
                }
            }
            // Unknown：存的时候那张图就不在部件表里，保持原样

            if (saveColors && !string.IsNullOrEmpty(data.color) &&
                ColorUtility.TryParseHtmlString("#" + data.color, out Color color))
            {
                node.SetColor(color);
            }
        }

        return applied;
    }

    /// <summary>把角色身上现在的装备记进存档数据（只改内存，不写盘）；返回是否有变化</summary>
    public bool Capture()
    {
        CharacterSaveData save = GetCharacterSave();
        if (save == null || unitPlayer == null) return false;

        UnitPartTable table = UnitPartTable.Instance;
        List<UnitNode> nodes = unitPlayer.GetValidNodes();
        bool changed = false;

        for (int i = 0; i < nodes.Count; i++)
        {
            UnitNode node = nodes[i];
            string key = GetSlotKey(node);
            if (string.IsNullOrEmpty(key)) continue;

            SpriteRenderer sr = node.GetRenderer();
            Sprite sprite = sr != null ? sr.sprite : node.NodeSprite;

            int partId;
            if (sprite == null)
            {
                partId = EquipSlotData.Empty;
            }
            else
            {
                UnitPartTable.Entry entry = table != null ? table.FindBySprite(sprite) : null;
                partId = entry != null ? entry.id : EquipSlotData.Unknown;
            }

            string color = saveColors ? ColorUtility.ToHtmlStringRGBA(node.NodeColor) : string.Empty;

            if (save.SetEquip(key, partId, color)) changed = true;
        }

        return changed;
    }

    /// <summary>记录当前装备并写盘（内容没变就不写）；换装界面改完装备后调用</summary>
    public void Save()
    {
        if (!Capture()) return;

        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data != null) data.SavePlayDataNow();
    }

    /// <summary>给一个槽位换上部件表里的部件（partId = 0 脱下）；save = 同时写盘</summary>
    public bool Equip(UnitNode node, int partId, bool save = true)
    {
        if (node == null) return false;

        Sprite sprite = null;
        if (partId > 0)
        {
            UnitPartTable table = UnitPartTable.Instance;
            sprite = table != null ? table.GetSprite(partId) : null;
            if (sprite == null) return false;
        }

        node.SetSprite(sprite);

        if (save) Save();
        else Capture();
        return true;
    }

    // ---------------- 装备表里的装备 ----------------

    /// <summary>当前职业；没有职业组件时为空</summary>
    CareerType? CurrentCareer
    {
        get { return career != null ? career.CurrentType : (CareerType?)null; }
    }

    /// <summary>这件装备现在能不能穿（职业限制）</summary>
    public bool CanEquip(EquipmentData item)
    {
        if (item == null) return false;

        CareerType? type = CurrentCareer;
        return !type.HasValue || item.IsUsableBy(type.Value);
    }

    /// <summary>有没有穿着这件装备</summary>
    public bool IsEquipped(int itemId)
    {
        CharacterSaveData save = GetCharacterSave();
        return save != null && save.equippedItems.Contains(itemId);
    }

    /// <summary>
    /// 穿上装备表里的一件装备：换外观、加数值、记进存档（save = 同时写盘）。
    /// 同一个装备位已经穿着别的装备时先替换掉。职业不符、背包里没有或 ID 不存在返回 false。
    /// </summary>
    public bool EquipItem(int itemId, bool save = true)
    {
        EquipmentTable table = EquipmentTable.Instance;
        EquipmentData item = table != null ? table.Get(itemId) : null;
        if (item == null)
        {
            Debug.LogWarning($"{name} : 装备表里没有 ID {itemId}", this);
            return false;
        }

        if (!CanEquip(item))
        {
            Debug.LogWarning($"{name} : 当前职业不能穿「{item.displayName}」", this);
            return false;
        }

        CharacterSaveData data = GetCharacterSave();
        if (data == null) return false;

        if (!PlayerInventory.Has(itemId))
        {
            Debug.LogWarning($"{name} : 背包里没有「{item.displayName}」", this);
            return false;
        }

        // 同装备位只留一件
        if (item.slot != UnitNodeType.None)
        {
            data.equippedItems.RemoveAll(id =>
            {
                EquipmentData other = table.Get(id);
                return other == null || other.slot == item.slot;
            });
        }
        if (!data.equippedItems.Contains(itemId)) data.equippedItems.Add(itemId);

        ApplyItemLook(item);
        Capture();
        RefreshStats();

        if (save) WriteSave();
        return true;
    }

    /// <summary>
    /// 脱下一件装备：去掉数值加成。武器 / 盾换回职业自带的，头盔 / 护甲清空；
    /// 其它部位外观保持，想换回别的图用换装界面或再穿一件。
    /// </summary>
    public bool UnequipItem(int itemId, bool save = true)
    {
        CharacterSaveData data = GetCharacterSave();
        if (data == null || !data.equippedItems.Remove(itemId)) return false;

        EquipmentTable table = EquipmentTable.Instance;
        EquipmentData item = table != null ? table.Get(itemId) : null;
        if (item != null && IsWearType(item.slot)) ClearWearLook(item.slot);
        else if (item != null && IsHandType(item.slot)) RestoreHandLook(item.slot);

        RefreshStats();

        if (save) WriteSave();
        return true;
    }

    /// <summary>穿着的、且当前职业能用的装备的数值加成总和</summary>
    public EquipStats GetTotalStats()
    {
        EquipStats total = new EquipStats();

        CharacterSaveData data = GetCharacterSave();
        EquipmentTable table = EquipmentTable.Instance;
        if (data == null || table == null) return total;

        for (int i = 0; i < data.equippedItems.Count; i++)
        {
            EquipmentData item = table.Get(data.equippedItems[i]);
            if (item != null && CanEquip(item)) total += item.stats;
        }
        return total;
    }

    /// <summary>把装备加成同步到 PlayerManagerCS（只加减差值，不动基础属性本身）</summary>
    public void RefreshStats()
    {
        PlayerManagerCS manager = PlayerManagerCS.Instance;
        if (manager == null)
        {
            // 没有玩家状态终端的场景（大厅等）：数值下次有的时候再加，但穿着变了要通知 UI
            OnEquipmentChanged?.Invoke();
            return;
        }
        if (!affectStats)
        {
            appliedStats = GetTotalStats();    // 展示模特不影响数值，但记录当前装备避免恢复后重复加
            OnEquipmentChanged?.Invoke();
            return;
        }

        EquipStats total = GetTotalStats();
        EquipStats delta = total - appliedStats;
        appliedStats = total;

        if (!delta.IsZero)
        {
            manager.attack += delta.attack;
            manager.defense += delta.defense;
            if (delta.maxHp != 0) manager.SetMaxHp(manager.maxHp + delta.maxHp);
        }

        OnEquipmentChanged?.Invoke();
    }

    // 把装备的图换到对应类型的节点上
    void ApplyItemLook(EquipmentData item)
    {
        if (unitPlayer == null || item.parts == null) return;

        UnitPartTable partTable = UnitPartTable.Instance;
        if (partTable == null) return;

        List<UnitNode> nodes = unitPlayer.GetValidNodes();

        // 不是每件护甲都有胸甲和两边肩甲，先清掉上一件留下的
        if (IsWearType(item.slot)) ClearWearLook(item.slot);
        if (item.slot == UnitNodeType.Helmet) SetHairVisible(!item.hideHair);

        for (int p = 0; p < item.parts.Count; p++)
        {
            EquipPart part = item.parts[p];
            if (part == null || part.partId <= 0) continue;

            Sprite sprite = partTable.GetSprite(part.partId, part.nodeType);
            if (sprite == null) continue;

            bool found = false;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].NodeType != part.nodeType) continue;

                nodes[i].SetSprite(sprite);
                // 装备图自带配色：清掉节点原有的染色（比如头发节点的发色），否则头盔会被染成发色
                nodes[i].SetColor(Color.white);
                found = true;
            }

            // 武器 / 盾 / 头盔 / 护甲没登记在 unitNodes 里：直接换对应渲染器上的图
            if (!found) found = SetOverlaySprite(part.nodeType, sprite);

            if (!found)
            {
                Debug.LogWarning($"{name} : 装备「{item.displayName}」要穿到「{UnitNodeTypeUtil.GetDisplayName(part.nodeType)}」节点，" +
                                 "但玩家的 unitNodes 里没有这种类型的节点", this);
            }
        }
    }

    // ---------------- 武器 / 盾 / 头盔 / 护甲（不在 unitNodes 里的部位） ----------------

    static bool IsHandType(UnitNodeType type)
    {
        return type == UnitNodeType.Weapon || type == UnitNodeType.Shield;
    }

    // 穿在头发 / 衣服外面的装备位：没穿时对应节点是空的
    static bool IsWearType(UnitNodeType type)
    {
        return type == UnitNodeType.Helmet || type == UnitNodeType.Armor;
    }

    // 穿着的武器 / 盾 / 头盔 / 护甲换到身上；没穿（或当前职业不能用）的武器和盾保持职业自带的，头盔和护甲清空。返回换了几件
    int ApplyOverlayItems()
    {
        CharacterSaveData data = GetCharacterSave();
        EquipmentTable table = EquipmentTable.Instance;
        if (data == null || table == null) return 0;

        ClearWearLook(UnitNodeType.Helmet);
        ClearWearLook(UnitNodeType.Armor);

        int applied = 0;
        for (int i = 0; i < data.equippedItems.Count; i++)
        {
            EquipmentData item = table.Get(data.equippedItems[i]);
            if (item == null || !CanEquip(item)) continue;
            if (!IsHandType(item.slot) && !IsWearType(item.slot)) continue;

            ApplyItemLook(item);
            applied++;
        }
        return applied;
    }

    // 脱下武器 / 盾后换回职业自带的
    void RestoreHandLook(UnitNodeType type)
    {
        if (career == null || career.Current == null) return;

        CareerWeaponLoadout loadout = career.Current.weapons;
        if (loadout == null || !loadout.applyOnEnter) return;

        SetOverlaySprite(type, type == UnitNodeType.Weapon ? loadout.rightWeapon : loadout.leftShield);
    }

    void ClearWearLook(UnitNodeType slot)
    {
        SetOverlaySprite(slot, null);
        if (slot == UnitNodeType.Helmet) SetHairVisible(true);
        if (slot != UnitNodeType.Armor) return;

        SetOverlaySprite(UnitNodeType.ShoulderLeft, null);
        SetOverlaySprite(UnitNodeType.ShoulderRight, null);
    }

    // 只开关渲染器，不动头发的图：存档里记的发型不变，脱下头盔就恢复
    void SetHairVisible(bool visible)
    {
        if (unitPlayer == null) return;

        List<UnitNode> nodes = unitPlayer.GetValidNodes();
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].NodeType != UnitNodeType.Hair) continue;

            SpriteRenderer sr = nodes[i].GetRenderer();
            if (sr != null) sr.enabled = visible;
        }
    }

    // 各部位在角色骨架里的渲染器名；武器拿右手、盾拿左手（和职业自带的一致）
    static string GetOverlayNodeName(UnitNodeType type)
    {
        switch (type)
        {
            case UnitNodeType.Weapon: return "R_Weapon";
            case UnitNodeType.Shield: return "L_Shield";
            case UnitNodeType.Helmet: return "11_Helmet1";
            case UnitNodeType.Armor: return "BodyArmor";
            case UnitNodeType.ShoulderLeft: return "25_L_Shoulder";
            case UnitNodeType.ShoulderRight: return "-15_R_Shoulder";
            default: return null;
        }
    }

    bool SetOverlaySprite(UnitNodeType type, Sprite sprite)
    {
        string nodeName = GetOverlayNodeName(type);
        if (nodeName == null) return false;

        foreach (SpriteRenderer sr in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr.name != nodeName) continue;

            UnitNode node = unitPlayer != null ? unitPlayer.GetNode(sr.transform) : null;
            if (node != null) node.SetSprite(sprite);
            else sr.sprite = sprite;
            return true;
        }
        return false;
    }

    static void WriteSave()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data != null) data.SavePlayDataNow();
    }

    // ---------------- 内部 ----------------

    /// <summary>槽位 key：节点相对玩家根物体的路径（节点名有重名，路径才唯一）</summary>
    string GetSlotKey(UnitNode node)
    {
        if (node == null || node.NodeTransform == null) return null;

        Transform t = node.NodeTransform;
        if (t == transform) return ".";

        string path = t.name;
        for (Transform p = t.parent; p != null && p != transform; p = p.parent)
        {
            path = p.name + "/" + path;
        }
        return path;
    }

    static CharacterSaveData GetCharacterSave()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return null;

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        return data.playerSaveDataNow.character;
    }
}
