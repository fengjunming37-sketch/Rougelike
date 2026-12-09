using UnityEngine;

/// <summary>职业的武器套装：切到该职业时套到角色手上（留空 = 那只手 / 盾位清空）</summary>
[System.Serializable]
public class CareerWeaponLoadout
{
    [Tooltip("切到该职业时是否替换武器；不勾选则保留角色当前手上的东西")]
    public bool applyOnEnter = true;

    [Tooltip("右手武器（R_Weapon）")]
    public Sprite rightWeapon;

    [Tooltip("左手武器（L_Weapon）")]
    public Sprite leftWeapon;

    [Tooltip("右手盾（R_Shield）")]
    public Sprite rightShield;

    [Tooltip("左手盾（L_Shield）")]
    public Sprite leftShield;
}

/// <summary>
/// 职业基类：每个职业做成一个预制体 Resources/Careers/{职业类型名}.prefab，上面挂对应子类。
/// 玩家选中该职业时 PlayerCareer 才加载并实例化到玩家下面（Owner.transform 是玩家），切走时销毁。
///   · 配置：职业类型、名字 / 图标、动画控制器、攻击动画映射表、武器套装
///   · 只在选中期间存在，职业专属的 Update / 协程随实例创建和销毁
///   · 子类重写 OnEnterCareer / OnExitCareer 写职业专属逻辑（加 buff、换属性、开技能等）
/// 切换职业请调用 PlayerCareer.SwitchCareer，不要直接改 enabled。
/// </summary>
public class CareerBase : MonoBehaviour
{
    [Header("职业信息")]
    public CareerType careerType = CareerType.Warrior;

    [Tooltip("显示名；留空使用职业类型的中文名")]
    public string displayName;

    public Sprite icon;

    [TextArea(2, 4)]
    public string description;

    [Header("动画")]
    [Tooltip("该职业的 AnimatorController；留空沿用预制体上原本的控制器。\n" +
             "参数名不用和 SPUMController 完全一样，PlayerMoveCS 会按别名自动匹配（1_Move / 2_Attack / …）")]
    public RuntimeAnimatorController animatorController;

    [Tooltip("该职业的「武器 → 攻击招式」映射表；留空使用默认的 Resources/PlayerAttackAnimSet。\n" +
             "用了自己的控制器时，记得在映射表里把 attackSlotClip 指向该控制器 ATTACK 状态的片段")]
    public PlayerAttackAnimSet attackSet;

    [Header("武器")]
    public CareerWeaponLoadout weapons = new CareerWeaponLoadout();

    /// <summary>当前持有该职业的玩家（还没切到过时为空）</summary>
    public PlayerCareer Owner { get; private set; }

    /// <summary>是否为玩家当前职业</summary>
    public bool IsActive => Owner != null && Owner.Current == this;

    public string DisplayName => string.IsNullOrEmpty(displayName) ? CareerTypeUtil.GetDisplayName(careerType) : displayName;

    /// <summary>该职业对应的卡牌职业类型</summary>
    public CardType CardType => careerType.ToCardType();

    // ---------------- 由 PlayerCareer 调用 ----------------

    internal void Enter(PlayerCareer owner)
    {
        Owner = owner;
        enabled = true;
        OnEnterCareer();
    }

    internal void Exit()
    {
        OnExitCareer();
        enabled = false;
    }

    // ---------------- 子类扩展点 ----------------

    /// <summary>切到该职业后调用（此时动画控制器、攻击映射表、武器都已换好）</summary>
    protected virtual void OnEnterCareer() { }

    /// <summary>从该职业切走前调用</summary>
    protected virtual void OnExitCareer() { }

    /// <summary>编辑器里添加组件时的默认值；子类在这里设置 careerType</summary>
    protected virtual void Reset()
    {
        if (string.IsNullOrEmpty(displayName)) displayName = CareerTypeUtil.GetDisplayName(careerType);
    }
}
