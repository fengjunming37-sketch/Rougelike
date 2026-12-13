using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// PlayerMoveCS 的动画部分（partial，与 PlayerMoveCS.cs 同属一个类）：
///   · 参数绑定：把语义（移动 / 攻击 / 死亡…）解析成控制器里真实存在的参数 hash，
///     只写存在的参数，绑定结果在 Console 打印（logAnimationBinding）
///   · 每帧写入：只在数值变化时 SetXXX，避免无谓开销
///   · 状态 / 动作接口：TriggerAttack / TriggerDamaged / TriggerDeath /
///     SetDeathState / SetDebuff / TriggerOther
///   · 攻击片段按武器类型切换：挂了 PlayerAttackAnim 时由它选招（PlayerAttackAnim.cs）
///   · 想接新的 AnimatorController：改下面的别名数组即可（大小写不敏感，按优先级排列），
///     不需要在检查器里逐个填参数名
/// </summary>
public partial class PlayerMoveCS
{
    // ---------------- 检查器（动画相关，只有 2 个） ----------------

    [Header("动画")]
    [Tooltip("勾选后在 Console 输出参数绑定结果，方便排查动画对接问题")]
    public bool logAnimationBinding = true;

    [Tooltip("八方向索引偏移：用于对齐不同美术资源的方向顺序（0~7）")]
    [Range(0, 7)] public int directionOffset = 0;

    // ---------------- 绑定结构 ----------------

    private struct AnimBinding
    {
        public int hash;
        public bool exists;
        public string paramName;
        public AnimatorControllerParameterType type;
    }

    private AnimBinding bSpeed, bXSpeed, bYSpeed, bIsMoving, bDirection, bDash;
    private AnimBinding bAttack, bDamaged, bDeath, bDeathState, bDebuff, bOther;

    private bool animBound;          // 是否完成过一次绑定

    private PlayerAttackAnim attackAnim;   // 可选：按武器类型换攻击片段

    // 上一次写入 Animator 的值：只有变化时才写
    private float lastSpeed = -1f;
    private float lastXSpeed = float.NaN;
    private float lastYSpeed = float.NaN;
    private int lastDirection = int.MinValue;
    private bool lastIsMoving;
    private bool lastIsDashing;

    // 参数名(小写) -> 参数信息；只在绑定时构建一次，避免每帧重复分配 Animator.parameters
    private readonly Dictionary<string, AnimatorControllerParameter> paramLookup
        = new Dictionary<string, AnimatorControllerParameter>();

    // ---- 候选参数名（大小写不敏感，按优先级排列；SPUM 的 1_Move 排最前）----
    // 接新控制器时改这里
    private static readonly string[] SpeedAliases = { "Speed", "MoveSpeed", "Velocity", "RunSpeed" };
    private static readonly string[] XSpeedAliases = { "Xspeed", "XSpeed", "Horizontal", "MoveX", "X" };
    private static readonly string[] YSpeedAliases = { "Yspeed", "YSpeed", "Vertical", "MoveY", "Y" };
    private static readonly string[] IsMovingAliases = { "1_Move", "IsMoving", "Move", "Moving", "Walk", "Run" };
    private static readonly string[] DirectionAliases = { "Direction", "Dir", "Facing", "DirIndex" };
    private static readonly string[] DashAliases = { "IsDashing", "Dash", "Dodge", "Roll", "IsDodging" };
    private static readonly string[] AttackAliases = { "2_Attack", "Attack", "Atk" };
    private static readonly string[] DamagedAliases = { "3_Damaged", "Damaged", "Hurt", "Hit", "Damage" };
    private static readonly string[] DeathAliases = { "4_Death", "Death", "Die" };
    private static readonly string[] DeathStateAliases = { "isDeath", "IsDeath", "Dead", "IsDead" };
    private static readonly string[] DebuffAliases = { "5_Debuff", "Debuff" };
    private static readonly string[] OtherAliases = { "6_Other", "5_Other", "Other" };

    // ---------------- 参数绑定 ----------------

    /// <summary>把候选参数名解析成 hash：按别名顺序找第一个存在且类型一致的参数</summary>
    void BindAnimationParameters()
    {
        paramLookup.Clear();
        animBound = false;

        if (Animator == null)
        {
            if (logAnimationBinding)
                Debug.LogWarning($"{name} : 没找到 Animator，动画参数未绑定", this);
            return;
        }

        AnimatorControllerParameter[] parameters = Animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
            paramLookup[parameters[i].name.ToLowerInvariant()] = parameters[i];

        bSpeed     = ResolveBinding("速度 Float",     SpeedAliases,     AnimatorControllerParameterType.Float);
        bXSpeed    = ResolveBinding("水平速度 Float", XSpeedAliases,    AnimatorControllerParameterType.Float);
        bYSpeed    = ResolveBinding("垂直速度 Float", YSpeedAliases,    AnimatorControllerParameterType.Float);
        bIsMoving  = ResolveBinding("移动 Bool",      IsMovingAliases,  AnimatorControllerParameterType.Bool);
        bDirection = ResolveBinding("方向 Int",       DirectionAliases, AnimatorControllerParameterType.Int);
        bDash      = ResolveBinding("闪避 Bool",      DashAliases,      AnimatorControllerParameterType.Bool);

        bAttack     = ResolveBinding("攻击 Trigger",  AttackAliases,     AnimatorControllerParameterType.Trigger);
        bDamaged    = ResolveBinding("受击 Trigger",  DamagedAliases,    AnimatorControllerParameterType.Trigger);
        bDeath      = ResolveBinding("死亡 Trigger",  DeathAliases,      AnimatorControllerParameterType.Trigger);
        bDeathState = ResolveBinding("死亡状态 Bool", DeathStateAliases, AnimatorControllerParameterType.Bool);
        bDebuff     = ResolveBinding("减益 Bool",     DebuffAliases,     AnimatorControllerParameterType.Bool);
        bOther      = ResolveBinding("其他 Trigger",  OtherAliases,      AnimatorControllerParameterType.Trigger);

        // 让缓存失效，下一帧把当前状态完整写一次
        lastSpeed = -1f;
        lastXSpeed = float.NaN;
        lastYSpeed = float.NaN;
        lastDirection = int.MinValue;
        lastIsMoving = !(!isDead && (IsMoving || isDashing));
        lastIsDashing = !isDashing;

        animBound = true;
    }

    AnimBinding ResolveBinding(string label, string[] aliases, AnimatorControllerParameterType type)
    {
        AnimBinding binding = new AnimBinding
        {
            exists = false,
            hash = 0,
            paramName = string.Empty,
            type = type
        };

        for (int i = 0; i < aliases.Length; i++)
        {
            AnimatorControllerParameter p = FindParameter(aliases[i]);
            if (p != null && p.type == type)
            {
                binding.exists = true;
                binding.hash = p.nameHash;
                binding.paramName = p.name;
                break;
            }
        }

        if (logAnimationBinding)
        {
            Debug.Log(binding.exists
                ? $"{name} : 动画参数 {label} → 「{binding.paramName}」"
                : $"{name} : 动画参数 {label} → 控制器里没有对应参数，已跳过", this);
        }

        return binding;
    }

    AnimatorControllerParameter FindParameter(string paramName)
    {
        if (string.IsNullOrEmpty(paramName)) return null;
        paramLookup.TryGetValue(paramName.ToLowerInvariant(), out AnimatorControllerParameter parameter);
        return parameter;
    }

    // ---------------- 每帧写入 ----------------

    void UpdateAnimator()
    {
        if (!animBound || Animator == null) return;

        // 速度强度 0~1（混合树用）；没有该参数的控制器直接跳过
        if (bSpeed.exists)
        {
            float maxSpeed = CurrentMaxSpeed;
            float normalized = maxSpeed > 0f ? Mathf.Clamp01(velocity.magnitude / maxSpeed) : 0f;
            if (!Mathf.Approximately(normalized, lastSpeed))
            {
                Animator.SetFloat(bSpeed.hash, normalized);
                lastSpeed = normalized;
            }
        }

        if (bXSpeed.exists && !Mathf.Approximately(input.x, lastXSpeed))
        {
            Animator.SetFloat(bXSpeed.hash, input.x);
            lastXSpeed = input.x;
        }

        if (bYSpeed.exists && !Mathf.Approximately(input.y, lastYSpeed))
        {
            Animator.SetFloat(bYSpeed.hash, input.y);
            lastYSpeed = input.y;
        }

        // 移动状态：SPUMController 是 Bool 型 1_Move（闪避中也按移动处理）
        bool moving = !isDead && (IsMoving || isDashing);
        if (bIsMoving.exists && moving != lastIsMoving)
        {
            Animator.SetBool(bIsMoving.hash, moving);
            lastIsMoving = moving;
        }

        // 八方向索引；静止时 GetDirectionIndex 返回 -1，保持原朝向
        if (bDirection.exists)
        {
            int dir = GetDirectionIndex();
            if (dir >= 0 && dir != lastDirection)
            {
                Animator.SetInteger(bDirection.hash, dir);
                lastDirection = dir;
            }
        }

        if (bDash.exists && isDashing != lastIsDashing)
        {
            Animator.SetBool(bDash.hash, isDashing);
            lastIsDashing = isDashing;
        }
    }

    /// <summary>
    /// 把移动方向换算成 0~7 的八方向索引。
    /// 默认以右为 0、逆时针递增，可通过 directionOffset 对齐不同资源的顺序。
    /// </summary>
    int GetDirectionIndex()
    {
        Vector2 dir = isDashing ? dashDir : moveDir;
        if (dir.sqrMagnitude < 0.0001f) return -1;  // 静止时不改变原朝向

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        if (angle < 0f) angle += 360f;

        int index = Mathf.RoundToInt(angle / 45f) % 8;
        return (index + directionOffset) % 8;
    }

    // ---------------- 状态 / 动作接口（驱动 SPUMController）----------------

    /// <summary>攻击：触发 2_Attack。死亡时无效。挂了 PlayerAttackAnim 时先按武器类型换片段。</summary>
    public bool TriggerAttack()
    {
        if (isDead || !bAttack.exists) return false;
        if (attackAnim != null) attackAnim.PrepareAttackClip();
        Animator.SetTrigger(bAttack.hash);
        return true;
    }

    /// <summary>受击：触发 3_Damaged，并打断当前闪避</summary>
    public bool TriggerDamaged()
    {
        if (isDead || !bDamaged.exists) return false;

        isDashing = false;
        dashTimer = 0f;
        if (attackAnim != null) attackAnim.CancelAttack();

        Animator.SetTrigger(bDamaged.hash);
        return true;
    }

    /// <summary>死亡：触发 4_Death，并把 isDeath 置 true（同时锁死移动）</summary>
    public bool TriggerDeath()
    {
        if (isDead || !bDeath.exists) return false;

        Animator.SetTrigger(bDeath.hash);
        SetDeathState(true);
        return true;
    }

    /// <summary>
    /// 死亡状态开关（isDeath Bool）。
    /// 打开：停手、锁死移动、清掉减益表现；关闭：复位速度，恢复正常控制。
    /// </summary>
    public void SetDeathState(bool dead)
    {
        if (isDead == dead) return;
        isDead = dead;
        if (dead && attackAnim != null) attackAnim.CancelAttack();

        if (bDeathState.exists) Animator.SetBool(bDeathState.hash, dead);
        if (dead && bDebuff.exists) Animator.SetBool(bDebuff.hash, false);   // 死亡时不保留减益表现

        input = Vector2.zero;
        moveDir = Vector2.zero;
        velocity = Vector2.zero;
        isDashing = false;
        dashTimer = 0f;
        knockbackTimer = 0f;
        knockbackVelocity = Vector2.zero;
        if (rb != null) rb.velocity = Vector2.zero;
    }

    /// <summary>减益状态（5_Debuff Bool）：由管理终端的 buff 系统驱动</summary>
    public void SetDebuff(bool value)
    {
        if (!bDebuff.exists) return;
        if (Animator.GetBool(bDebuff.hash) != value) Animator.SetBool(bDebuff.hash, value);
    }

    /// <summary>其他动作：触发 6_Other。死亡时无效。</summary>
    public bool TriggerOther()
    {
        if (isDead || !bOther.exists) return false;
        Animator.SetTrigger(bOther.hash);
        return true;
    }

    /// <summary>运行时换了 AnimatorController（SPUM 换装等）后重新绑定参数</summary>
    public void RebindAnimation()
    {
        BindAnimationParameters();
    }
}
