using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家逻辑状态（PlayerManagerCS 的状态机，优先级从高到低）：
/// Dead &gt; Controlled &gt; Debuff &gt; Battle &gt; Normal
/// </summary>
public enum PlayerStateType
{
    Normal,       // 正常
    Battle,       // 战斗中
    Debuff,       // 减益中
    Controlled,   // 被控制（眩晕 / 冰冻等，无法行动）
    Dead,         // 死亡
}

/// <summary>Buff 类型</summary>
public enum BuffType
{
    Buff,     // 增益
    Debuff,   // 减益
}

/// <summary>一个 Buff / Debuff 的运行时数据（duration 由管理终端每帧倒数）</summary>
[Serializable]
public class BuffData
{
    [Tooltip("唯一标识：同 id 视为同一个 Buff，重复添加 = 刷新时间 + 叠层")]
    public string id;

    [Tooltip("显示名（UI 图标上的文字，留空用 id）")]
    public string displayName;

    public BuffType type;

    [Tooltip("剩余秒数；<= 0 表示永久")]
    public float duration;

    [Tooltip("层数")]
    public int stack = 1;

    [Tooltip("控制类：存在期间玩家进入 Controlled 状态并锁移动")]
    public bool control;

    [Tooltip("表现用图标，UI 读取；留空用模板默认图")]
    public Sprite icon;
}

/// <summary>
/// 玩家状态管理终端（数据层 + 状态机 + 事件总线）：
///   · 唯一的状态权威：生命 / 金币 / Buff 列表都在这里，其它脚本不要自己记状态
///   · 状态机：Normal / Battle / Debuff / Controlled / Dead（优先级见 PlayerStateType）
///   · 事件通知表现层：UIPlayerStateCS 只订阅事件刷新，不修改任何数据
///   · 下发指令给 PlayerMoveCS：受击动画、击退、死亡、减益、移动锁
///   · 存档联动：金币可手动写回 PlayerDataCS（不自动存）
/// 用法：场景里放一个挂本组件的物体，通过 PlayerManagerCS.Instance 全局访问；
///       本组件 DefaultExecutionOrder(-50)，保证 UI 的 OnEnable 时 Instance 已就绪。
/// </summary>
[DefaultExecutionOrder(-50)]
public class PlayerManagerCS : MonoBehaviour
{
    // ---------------- 单例 ----------------

    static PlayerManagerCS instance;

    /// <summary>全局访问点；找不到时回退到场景查找（动态生成场景也不怕）</summary>
    public static PlayerManagerCS Instance
    {
        get
        {
            if (instance == null) instance = FindObjectOfType<PlayerManagerCS>();
            return instance;
        }
    }

    // ---------------- 检查器配置 ----------------

    [Header("基础属性")]
    [Tooltip("最大生命")]
    public int maxHp = 100;

    [Tooltip("初始生命（运行时会被钳制在 0 ~ maxHp）")]
    public int hp = 100;

    [Tooltip("攻击力（战斗系统读取）")]
    public int attack = 10;

    [Tooltip("防御力（战斗系统读取）")]
    public int defense = 0;

    [Header("金币")]
    [Tooltip("勾选后 Awake 时从存档（PlayerDataCS）读取金币")]
    public bool initGoldFromSave = true;

    [Header("受击保护")]
    [Tooltip("受击后的无敌时间（秒），0 = 不启用")]
    public float invincibleTime = 0.5f;

    [Header("表现联动（留空自动查找）")]
    [Tooltip("玩家移动 / 动画组件：受击、击退、死亡、减益、移动锁都由本终端下发")]
    public PlayerMoveCS playerMove;

    [Header("给 UI 用的阈值")]
    [Tooltip("低血量比例（0~1），血条变红的阈值，UI 留空时读这里")]
    [Range(0f, 1f)] public float lowHpRatio = 0.3f;

    // ---------------- 运行时状态 ----------------

    readonly List<BuffData> buffs = new List<BuffData>();
    PlayerStateType state = PlayerStateType.Normal;
    float invincibleTimer;
    bool inBattle;
    bool moveLockedByTerminal;   // 本终端是否锁过移动（解锁时只解自己锁的，不抢对话等外部锁）

    /// <summary>当前生命</summary>
    public int Hp => hp;

    /// <summary>最大生命</summary>
    public int MaxHp => maxHp;

    /// <summary>生命比例 0~1</summary>
    public float HpRatio => maxHp > 0 ? (float)hp / maxHp : 0f;

    /// <summary>当前金币（运行时值，写回存档用 PersistGoldToSave）</summary>
    public int Gold { get; private set; }

    /// <summary>当前状态</summary>
    public PlayerStateType State => state;

    /// <summary>是否死亡</summary>
    public bool IsDead => state == PlayerStateType.Dead;

    /// <summary>是否处于无敌帧</summary>
    public bool IsInvincible => invincibleTimer > 0f;

    /// <summary>是否可行动（没死也没被控制）</summary>
    public bool CanAct => !IsDead && !HasControlBuff();

    /// <summary>Buff 列表（只读遍历，UI 显示用）</summary>
    public IReadOnlyList<BuffData> Buffs => buffs;

    // ---------------- 事件（UI 只订阅，不改数据）----------------

    /// <summary>生命变化（当前, 上限）</summary>
    public event Action<int, int> OnHpChanged;

    /// <summary>受到伤害（伤害值, 受击后生命）</summary>
    public event Action<int, int> OnDamaged;

    /// <summary>状态切换</summary>
    public event Action<PlayerStateType> OnStateChanged;

    /// <summary>Buff 加入或刷新（同一个实例，倒计时已重置）</summary>
    public event Action<BuffData> OnBuffAdded;

    /// <summary>Buff 移除（到期 / 被驱散）</summary>
    public event Action<BuffData> OnBuffRemoved;

    /// <summary>金币变化</summary>
    public event Action<int> OnGoldChanged;

    /// <summary>死亡</summary>
    public event Action OnDead;

    /// <summary>复活</summary>
    public event Action OnRevived;

    // ---------------- 生命周期 ----------------

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning($"{name} : 场景里有重复的 PlayerManagerCS，已销毁多余的一个", this);
            Destroy(gameObject);
            return;
        }

        instance = this;

        if (playerMove == null) playerMove = FindObjectOfType<PlayerMoveCS>();

        hp = Mathf.Clamp(hp, 0, maxHp);

        if (initGoldFromSave)
        {
            PlayerDataCS data = PlayerDataCS.playerDataNow;
            if (data != null && data.playerSaveDataNow != null)
                Gold = data.playerSaveDataNow.gold;
        }
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Update()
    {
        if (invincibleTimer > 0f) invincibleTimer -= Time.deltaTime;
        TickBuffs();
    }

    // ---------------- 生命 ----------------

    /// <summary>
    /// 造成伤害。hitDir 为击退方向（可空）。
    /// 返回 false = 没扣到血（死亡 / 无敌 / 伤害 &lt;= 0）。
    /// </summary>
    public bool Damage(int amount, Vector2? hitDir = null, float knockbackForce = 6f)
    {
        if (amount <= 0 || IsDead || IsInvincible) return false;

        hp = Mathf.Max(0, hp - amount);

        // 先下发表现指令，再派发事件（UI 可能同时收到受击闪烁和扣血）
        if (playerMove != null)
        {
            playerMove.TriggerDamaged();
            if (hitDir.HasValue && hitDir.Value.sqrMagnitude > 0.0001f)
                playerMove.Knockback(hitDir.Value, knockbackForce);
        }

        if (invincibleTime > 0f) invincibleTimer = invincibleTime;

        OnDamaged?.Invoke(amount, hp);

        if (hp <= 0) Die();   // Die 内部会派发 OnHpChanged(0)
        else OnHpChanged?.Invoke(hp, maxHp);

        return true;
    }

    /// <summary>治疗，返回是否生效</summary>
    public bool Heal(int amount)
    {
        if (amount <= 0 || IsDead || hp >= maxHp) return false;

        hp = Mathf.Min(maxHp, hp + amount);
        OnHpChanged?.Invoke(hp, maxHp);
        return true;
    }

    /// <summary>直接设置生命（读档 / 调试用），死亡状态下不会被救活</summary>
    public void SetHp(int value)
    {
        hp = Mathf.Clamp(value, 0, maxHp);
        OnHpChanged?.Invoke(hp, maxHp);
    }

    /// <summary>修改最大生命（并同步当前生命）</summary>
    public void SetMaxHp(int value)
    {
        maxHp = Mathf.Max(1, value);
        hp = Mathf.Min(hp, maxHp);
        OnHpChanged?.Invoke(hp, maxHp);
    }

    /// <summary>直接处决（等价于扣血到 0）</summary>
    public void Kill()
    {
        if (IsDead) return;
        Die();
    }

    void Die()
    {
        if (IsDead) return;

        hp = 0;
        SetState(PlayerStateType.Dead);

        if (playerMove != null) playerMove.SetDeathState(true);

        OnHpChanged?.Invoke(0, maxHp);
        OnDead?.Invoke();
    }

    /// <summary>复活。restoreHp &lt; 0 = 满血</summary>
    public void Revive(int restoreHp = -1)
    {
        if (!IsDead) return;

        hp = restoreHp < 0 ? maxHp : Mathf.Clamp(restoreHp, 1, maxHp);

        if (playerMove != null) playerMove.SetDeathState(false);

        RecalcState();   // 死亡解除，按 Buff / 战斗情况回到正常状态
        OnHpChanged?.Invoke(hp, maxHp);
        OnRevived?.Invoke();
    }

    // ---------------- 状态机 ----------------

    /// <summary>战斗系统调用：进入 / 离开战斗</summary>
    public void SetBattle(bool value)
    {
        if (inBattle == value) return;
        inBattle = value;
        RecalcState();
    }

    /// <summary>按当前情况重算状态（死亡只有 Revive 能解除）</summary>
    void RecalcState()
    {
        if (IsDead)
        {
            ApplyMoveLock();
            return;
        }

        PlayerStateType next;
        if (HasControlBuff()) next = PlayerStateType.Controlled;
        else if (HasDebuff()) next = PlayerStateType.Debuff;
        else if (inBattle) next = PlayerStateType.Battle;
        else next = PlayerStateType.Normal;

        SetState(next);

        // 减益表现同步到动画（SPUMController 的 5_Debuff；死亡时已由 SetDeathState 清掉）
        if (playerMove != null && !IsDead) playerMove.SetDebuff(HasDebuff());

        ApplyMoveLock();
    }

    void SetState(PlayerStateType next)
    {
        if (state == next) return;
        state = next;
        OnStateChanged?.Invoke(state);
    }

    /// <summary>
    /// 同步移动锁：死亡 / 被控制时锁住。
    /// 只解锁"本终端自己锁的"，不会把对话等外部 SetCanMove(false) 误打开。
    /// </summary>
    void ApplyMoveLock()
    {
        if (playerMove == null) return;

        bool shouldLock = IsDead || HasControlBuff();
        if (shouldLock)
        {
            playerMove.SetCanMove(false);
            moveLockedByTerminal = true;
        }
        else if (moveLockedByTerminal)
        {
            playerMove.SetCanMove(true);
            moveLockedByTerminal = false;
        }
    }

    // ---------------- Buff ----------------

    /// <summary>
    /// 添加（或刷新）一个 Buff。duration &lt;= 0 表示永久。
    /// 同 id 重复添加 = 刷新剩余时间 + 叠层。
    /// </summary>
    public BuffData AddBuff(string id, string displayName, BuffType type,
                            float duration, int stack = 1, Sprite icon = null, bool control = false)
    {
        if (string.IsNullOrEmpty(id))
        {
            Debug.LogWarning($"{name} : AddBuff 缺少 id，已忽略", this);
            return null;
        }

        BuffData exist = buffs.Find(b => b.id == id);
        if (exist != null)
        {
            // 同 id 重复添加 = 叠层（每次至少 +1）+ 刷新剩余时间
            exist.stack = Mathf.Max(1, exist.stack + Mathf.Max(1, stack));
            if (duration > 0f) exist.duration = duration;
            if (!string.IsNullOrEmpty(displayName)) exist.displayName = displayName;
            exist.control = exist.control || control;
            if (icon != null) exist.icon = icon;

            OnBuffAdded?.Invoke(exist);
            RecalcState();
            return exist;
        }

        BuffData buff = new BuffData
        {
            id = id,
            displayName = string.IsNullOrEmpty(displayName) ? id : displayName,
            type = type,
            duration = duration,
            stack = stack < 1 ? 1 : stack,
            control = control,
            icon = icon
        };

        buffs.Add(buff);
        OnBuffAdded?.Invoke(buff);
        RecalcState();
        return buff;
    }

    /// <summary>添加增益的简写</summary>
    public BuffData AddBuff(string id, string displayName, float duration, int stack = 1, Sprite icon = null)
    {
        return AddBuff(id, displayName, BuffType.Buff, duration, stack, icon, false);
    }

    /// <summary>添加减益的简写（control = true 表示控制类，会锁移动）</summary>
    public BuffData AddDebuff(string id, string displayName, float duration, bool control = false, Sprite icon = null)
    {
        return AddBuff(id, displayName, BuffType.Debuff, duration, 1, icon, control);
    }

    /// <summary>移除 Buff，返回是否存在</summary>
    public bool RemoveBuff(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;

        int index = buffs.FindIndex(b => b.id == id);
        if (index < 0) return false;

        BuffData removed = buffs[index];
        buffs.RemoveAt(index);

        OnBuffRemoved?.Invoke(removed);
        RecalcState();
        return true;
    }

    /// <summary>是否拥有指定 Buff</summary>
    public bool HasBuff(string id)
    {
        return !string.IsNullOrEmpty(id) && buffs.Exists(b => b.id == id);
    }

    /// <summary>取指定 Buff（没有返回 null）</summary>
    public BuffData GetBuff(string id)
    {
        return string.IsNullOrEmpty(id) ? null : buffs.Find(b => b.id == id);
    }

    /// <summary>是否处于减益状态</summary>
    public bool HasDebuff()
    {
        for (int i = 0; i < buffs.Count; i++)
            if (buffs[i].type == BuffType.Debuff) return true;
        return false;
    }

    /// <summary>是否处于控制状态（有控制类 Debuff）</summary>
    public bool HasControlBuff()
    {
        for (int i = 0; i < buffs.Count; i++)
            if (buffs[i].type == BuffType.Debuff && buffs[i].control) return true;
        return false;
    }

    /// <summary>清空所有 Buff（换局 / 回城）</summary>
    public void ClearBuffs()
    {
        if (buffs.Count == 0) return;

        // 倒序移除，逐个派发事件（UI 据此回收图标）
        for (int i = buffs.Count - 1; i >= 0; i--)
        {
            BuffData removed = buffs[i];
            buffs.RemoveAt(i);
            OnBuffRemoved?.Invoke(removed);
        }

        RecalcState();
    }

    void TickBuffs()
    {
        if (buffs.Count == 0) return;

        bool removedAny = false;
        for (int i = buffs.Count - 1; i >= 0; i--)
        {
            BuffData buff = buffs[i];
            if (buff.duration <= 0f) continue;   // 永久

            buff.duration -= Time.deltaTime;
            if (buff.duration <= 0f)
            {
                buffs.RemoveAt(i);
                OnBuffRemoved?.Invoke(buff);
                removedAny = true;
            }
        }

        if (removedAny) RecalcState();
    }

    // ---------------- 金币 ----------------

    /// <summary>加金币</summary>
    public void AddGold(int amount)
    {
        if (amount == 0) return;
        Gold += amount;
        if (Gold < 0) Gold = 0;
        OnGoldChanged?.Invoke(Gold);
    }

    /// <summary>花金币，余额不足返回 false 且不扣</summary>
    public bool SpendGold(int amount)
    {
        if (amount <= 0) return true;
        if (Gold < amount) return false;

        Gold -= amount;
        OnGoldChanged?.Invoke(Gold);
        return true;
    }

    /// <summary>直接设置金币（读档 / 调试）</summary>
    public void SetGold(int value)
    {
        Gold = Mathf.Max(0, value);
        OnGoldChanged?.Invoke(Gold);
    }

    /// <summary>把当前金币写回存档（手动调用，管理终端不自动存盘）</summary>
    public void PersistGoldToSave()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null)
        {
            Debug.LogWarning($"{name} : 没有可写入的存档（PlayerDataCS 未就绪），金币未保存", this);
            return;
        }

        data.SavePlayDataNow(Gold, data.playerSaveDataNow.cards);
    }

    // ---------------- 局外 ----------------

    /// <summary>肉鸽新一局：满血、清 Buff、回正常状态（金币保留）</summary>
    public void ResetForNewRun()
    {
        hp = maxHp;
        inBattle = false;
        invincibleTimer = 0f;
        moveLockedByTerminal = false;

        ClearBuffs();

        if (playerMove != null)
        {
            playerMove.SetDeathState(false);
            playerMove.SetCanMove(true);
        }

        SetState(PlayerStateType.Normal);
        OnHpChanged?.Invoke(hp, maxHp);
    }
}
