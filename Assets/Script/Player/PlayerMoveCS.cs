using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家移动（俯视角 2D）+ SPUM 动画控制：
///   · Rigidbody2D 物理移动，斜向自动归一化，不会比直走快
///   · 平滑加 / 减速，手感更稳
///   · 左右朝向翻转（整体缩放翻转 / SpriteRenderer.flipX 两种方式）
///   · 动画参数自动识别：手动指定的参数名不存在时自动回退到别名匹配，
///     默认兼容 SPUMController（1_Move / 2_Attack / 3_Damaged / 4_Death /
///     5_Debuff / 6_Other / isDeath）以及 Speed / IsMoving / Direction 等常见命名
///   · 动画参数只在数值变化时写入，避免每帧重复 SetXXX
///   · 动作接口：TriggerAttack / TriggerDamaged / TriggerDeath / SetDeathState / SetDebuff / TriggerOther
///   · 冲刺闪避（带冷却）、奔跑加速、受击击退
///   · 对外接口：SetCanMove / SetMoveSpeed / SetFacing / RebindAnimation / Knockback / Dash
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerMoveCS : MonoBehaviour
{
    [Header("组件引用（留空自动获取）")]
    [Tooltip("角色身上的 Animator，通常挂在子物体上")]
    public Animator Animator;

    [SerializeField, Tooltip("角色的 Rigidbody2D，留空自动获取")]
    private Rigidbody2D rb;

    [SerializeField, Tooltip("用于 flipX 翻转的 SpriteRenderer（useFlipX 勾选时才需要）")]
    private SpriteRenderer spriteRenderer;

    [Header("移动设置")]
    [Tooltip("基础移动速度（单位 / 秒）")]
    public float moveSpeed = 5f;

    [Tooltip("加速到目标速度的速率；越大越跟手，越小越平滑")]
    public float acceleration = 20f;

    [Tooltip("松开按键后的减速速率；0 = 与加速相同")]
    public float deceleration = 0f;

    [Tooltip("是否允许移动（受击 / 对话 / 打开面板时临时关闭）")]
    public bool canMove = true;

    [Header("奔跑（按住按键加速）")]
    [Tooltip("勾选后启用奔跑")]
    public bool enableSprint = true;

    [Tooltip("奔跑按键")]
    public KeyCode sprintKey = KeyCode.LeftShift;

    [Tooltip("奔跑时的速度倍率")]
    public float sprintMultiplier = 1.6f;

    [Header("闪避冲刺（按下按键瞬移一小段）")]
    [Tooltip("勾选后启用闪避冲刺")]
    public bool enableDash = true;

    [Tooltip("闪避按键")]
    public KeyCode dashKey = KeyCode.Space;

    [Tooltip("闪避距离（单位）")]
    public float dashDistance = 2.2f;

    [Tooltip("闪避持续时间（秒），越短越有冲击感")]
    public float dashDuration = 0.16f;

    [Tooltip("闪避冷却时间（秒）")]
    public float dashCooldown = 0.6f;

    [Tooltip("闪避期间忽略移动输入，按当前朝向 / 输入方向冲刺")]
    public bool dashIgnoreInput = true;

    [Header("朝向翻转")]
    [Tooltip("勾选 = 用 SpriteRenderer.flipX 翻转；取消 = 用整体缩放翻转（多节点角色推荐取消）")]
    public bool useFlipX = false;

    [Tooltip("美术素材本身是不是朝右画的。你的角色朝左画，所以保持不勾选；如果换成朝右的素材就勾上")]
    public bool spriteFacesRight = false;

    [Tooltip("当前是否朝右")]
    public bool facingRight = true;

    [Header("动画参数自动识别")]
    [Tooltip("勾选后在 Console 输出识别结果，方便排查动画对接问题")]
    public bool logAnimationBinding = true;

    [Header("移动动画参数名（留空 = 自动匹配）")]
    [Tooltip("速度强度 Float(0~1)。留空自动匹配：Speed / MoveSpeed / Velocity")]
    public string speedParam = "";

    [Tooltip("水平速度 Float。留空自动匹配：Xspeed / XSpeed / Horizontal / MoveX")]
    public string xSpeedParam = "";

    [Tooltip("垂直速度 Float。留空自动匹配：Yspeed / YSpeed / Vertical / MoveY")]
    public string ySpeedParam = "";

    [Tooltip("是否在移动 Bool。留空自动匹配：1_Move / IsMoving / Move / Moving")]
    public string isMovingParam = "";

    [Tooltip("八方向索引 Int。留空自动匹配：Direction / Dir / Facing")]
    public string directionParam = "";

    [Tooltip("是否在闪避 Bool。留空自动匹配：IsDashing / Dash / Dodge / Roll")]
    public string dashParam = "";

    [Tooltip("方向索引偏移：用于对齐不同美术资源的方向顺序（0~7）")]
    [Range(0, 7)] public int directionOffset = 0;

    [Header("动作动画参数名（留空 = 自动匹配）")]
    [Tooltip("攻击 Trigger。留空自动匹配：2_Attack / Attack / Atk")]
    public string attackParam = "";

    [Tooltip("受击 Trigger。留空自动匹配：3_Damaged / Damaged / Hurt / Hit")]
    public string damagedParam = "";

    [Tooltip("死亡 Trigger。留空自动匹配：4_Death / Death / Die")]
    public string deathParam = "";

    [Tooltip("死亡状态 Bool。留空自动匹配：isDeath / IsDeath / Dead")]
    public string deathStateParam = "";

    [Tooltip("减益 Bool。留空自动匹配：5_Debuff / Debuff")]
    public string debuffParam = "";

    [Tooltip("其他动作 Trigger。留空自动匹配：6_Other / 5_Other / Other")]
    public string otherParam = "";

    // ---- 运行时状态 ----
    private Vector2 input;          // 本帧原始输入
    private Vector2 moveDir;        // 归一化后的移动方向
    private Vector2 velocity;       // 当前实际速度

    private bool isDashing;
    private float dashTimer;         // 闪避剩余时间
    private float dashCooldownTimer; // 闪避冷却剩余时间
    private Vector2 dashDir;

    private float knockbackTimer;
    private Vector2 knockbackVelocity;

    private bool isDead;             // 死亡状态（锁死移动，只受 SetDeathState 控制）
    private bool sprintHeld;         // Update 里缓存的奔跑按键，避免在 FixedUpdate 里轮询输入

    // ---- 动画参数绑定（运行时按语义自动解析，兼容多套命名）----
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

    // 上一次写入 Animator 的值：只有变化时才写，避免每帧重复 SetXXX
    private float lastSpeed = -1f;
    private float lastXSpeed = float.NaN;
    private float lastYSpeed = float.NaN;
    private int lastDirection = int.MinValue;
    private bool lastIsMoving;
    private bool lastIsDashing;

    // 参数名(小写) -> 参数信息；只在绑定时构建一次，避免每帧重复分配 Animator.parameters
    private readonly Dictionary<string, AnimatorControllerParameter> paramLookup
        = new Dictionary<string, AnimatorControllerParameter>();

    // 候选参数名（大小写不敏感，按优先级排列；SPUM 的 1_Move 排最前）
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

    /// <summary>当前速度（只读）</summary>
    public Vector2 Velocity => velocity;

    /// <summary>是否正在移动（含击退 / 闪避）</summary>
    public bool IsMoving => velocity.sqrMagnitude > 0.01f;

    /// <summary>是否正在闪避</summary>
    public bool IsDashing => isDashing;

    /// <summary>是否已死亡</summary>
    public bool IsDead => isDead;

    /// <summary>闪避是否可用</summary>
    public bool CanDash => enableDash && dashCooldownTimer <= 0f && !isDashing && !isDead && canMove;

    /// <summary>当前能达到的最大速度（含奔跑），用于动画 Speed 归一化</summary>
    float CurrentMaxSpeed => moveSpeed * (enableSprint && sprintHeld ? sprintMultiplier : 1f);

    void Awake()
    {
        AutoGetComponents();
        SetupRigidbody();
    }

    void Start()
    {
        // 万一 Awake 时组件还没就绪，Start 再兜底一次
        AutoGetComponents();
        SetupRigidbody();

        BindAnimationParameters();
        Flip(facingRight);   // 初始朝向与序列化值保持一致（PlayerBorn 之后还会再 SetFacing 一次）
    }

    void Update()
    {
        // 奔跑按键只在 Update 里读一次，FixedUpdate / 动画都用这份缓存
        sprintHeld = enableSprint && Input.GetKey(sprintKey);

        ReadInput();
        UpdateTimers();
        UpdateAnimator();
    }

    void FixedUpdate()
    {
        MoveFixed();
    }

    // ---------------- 组件与参数 ----------------

    void AutoGetComponents()
    {
        if (rb == null) rb = GetComponent<Rigidbody2D>();
        if (Animator == null) Animator = GetComponentInChildren<Animator>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
    }

    void SetupRigidbody()
    {
        if (rb == null) return;
        rb.gravityScale = 0f;       // 俯视角无重力
        rb.freezeRotation = true;   // 防止碰撞时角色旋转
        // 平滑 50Hz 物理步进：消除角色"一格一格跳"的顿挫感（不用动预制体）
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
    }

    /// <summary>
    /// 把动画参数名解析成 hash：先用手动指定的名字（必须存在且类型一致），
    /// 无效时回退到别名自动匹配，最后都不存在就跳过（不写入不存在的参数）。
    /// </summary>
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

        bSpeed     = ResolveBinding("速度 Float",     speedParam,      SpeedAliases,     AnimatorControllerParameterType.Float);
        bXSpeed    = ResolveBinding("水平速度 Float", xSpeedParam,     XSpeedAliases,    AnimatorControllerParameterType.Float);
        bYSpeed    = ResolveBinding("垂直速度 Float", ySpeedParam,     YSpeedAliases,    AnimatorControllerParameterType.Float);
        bIsMoving  = ResolveBinding("移动 Bool",      isMovingParam,   IsMovingAliases,  AnimatorControllerParameterType.Bool);
        bDirection = ResolveBinding("方向 Int",       directionParam,  DirectionAliases, AnimatorControllerParameterType.Int);
        bDash      = ResolveBinding("闪避 Bool",      dashParam,       DashAliases,      AnimatorControllerParameterType.Bool);

        bAttack     = ResolveBinding("攻击 Trigger",  attackParam,     AttackAliases,     AnimatorControllerParameterType.Trigger);
        bDamaged    = ResolveBinding("受击 Trigger",  damagedParam,    DamagedAliases,    AnimatorControllerParameterType.Trigger);
        bDeath      = ResolveBinding("死亡 Trigger",  deathParam,      DeathAliases,      AnimatorControllerParameterType.Trigger);
        bDeathState = ResolveBinding("死亡状态 Bool", deathStateParam, DeathStateAliases, AnimatorControllerParameterType.Bool);
        bDebuff     = ResolveBinding("减益 Bool",     debuffParam,     DebuffAliases,     AnimatorControllerParameterType.Bool);
        bOther      = ResolveBinding("其他 Trigger",  otherParam,      OtherAliases,      AnimatorControllerParameterType.Trigger);

        // 让缓存失效，下一帧把当前状态完整写一次
        lastSpeed = -1f;
        lastXSpeed = float.NaN;
        lastYSpeed = float.NaN;
        lastDirection = int.MinValue;
        lastIsMoving = !(!isDead && (IsMoving || isDashing));
        lastIsDashing = !isDashing;

        animBound = true;
    }

    AnimBinding ResolveBinding(string label, string explicitName, string[] aliases, AnimatorControllerParameterType type)
    {
        AnimBinding binding = new AnimBinding
        {
            exists = false,
            hash = 0,
            paramName = string.Empty,
            type = type
        };

        // 1) 手动指定的参数名：存在且类型一致才采用
        bool explicitMissing = false;
        if (!string.IsNullOrEmpty(explicitName))
        {
            AnimatorControllerParameter p = FindParameter(explicitName);
            if (p != null && p.type == type)
            {
                binding.exists = true;
                binding.hash = p.nameHash;
                binding.paramName = p.name;
            }
            else
            {
                explicitMissing = true;
                if (p != null && logAnimationBinding)
                    Debug.LogWarning($"{name} : 动画参数「{explicitName}」类型是 {p.type}，这里需要 {type}，已改为自动匹配", this);
            }
        }

        // 2) 手动名无效 / 留空 → 按别名自动匹配（大小写不敏感）
        if (!binding.exists)
        {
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

            if (explicitMissing && logAnimationBinding)
            {
                Debug.LogWarning(binding.exists
                    ? $"{name} : 手动指定的动画参数「{explicitName}」在控制器里不存在，已自动匹配到「{binding.paramName}」"
                    : $"{name} : 手动指定的动画参数「{explicitName}」在控制器里不存在，也没有可匹配的别名，该项已跳过", this);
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

    // ---------------- 输入 ----------------

    void ReadInput()
    {
        if (!canMove || isDead || isDashing || knockbackTimer > 0f)
        {
            input = Vector2.zero;
        }
        else
        {
            input.x = Input.GetAxisRaw("Horizontal");
            input.y = Input.GetAxisRaw("Vertical");

            // 归一化，保证斜向移动速度与直走一致
            moveDir = input.sqrMagnitude > 1f ? input.normalized : input;

            // 朝向：只在有水平输入时翻转
            if (input.x != 0f)
            {
                facingRight = input.x > 0f;
                Flip(facingRight);
            }

            // 闪避
            if (enableDash && CanDash && Input.GetKeyDown(dashKey))
            {
                Dash();
            }
        }

        // 闪避 / 击退期间保持方向不被输入清空
        if (isDashing || knockbackTimer > 0f) return;
        if (!canMove || isDead)
        {
            moveDir = Vector2.zero;
        }
    }

    void UpdateTimers()
    {
        if (dashCooldownTimer > 0f) dashCooldownTimer -= Time.deltaTime;

        if (isDashing)
        {
            dashTimer -= Time.deltaTime;
            if (dashTimer <= 0f) isDashing = false;
        }

        if (knockbackTimer > 0f)
        {
            knockbackTimer -= Time.deltaTime;
            if (knockbackTimer <= 0f) knockbackVelocity = Vector2.zero;
        }
    }

    // ---------------- 移动 ----------------

    void MoveFixed()
    {
        if (rb == null) return;

        // 0. 死亡：钉死在原地
        if (isDead)
        {
            velocity = Vector2.zero;
            rb.velocity = Vector2.zero;
            return;
        }

        // 1. 闪避：固定速度冲刺
        if (isDashing)
        {
            float dashSpeed = dashDuration > 0f ? dashDistance / dashDuration : dashDistance / 0.16f;
            velocity = dashDir * dashSpeed;
        }
        // 2. 击退：给外力一个短暂的独立速度，之后回到正常移动
        else if (knockbackTimer > 0f)
        {
            velocity = knockbackVelocity;
            knockbackVelocity = Vector2.MoveTowards(knockbackVelocity, Vector2.zero, acceleration * Time.fixedDeltaTime);
        }
        // 3. 正常移动：朝目标速度平滑加 / 减速
        else
        {
            float speed = CurrentMaxSpeed;

            Vector2 targetVelocity = moveDir * speed;
            float rate = (targetVelocity.sqrMagnitude > 0.0001f) ? acceleration
                        : (deceleration > 0f ? deceleration : acceleration);

            velocity = Vector2.MoveTowards(velocity, targetVelocity, rate * Time.fixedDeltaTime);
        }

        rb.velocity = velocity;
    }

    // ---------------- 动画 ----------------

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

    // ---------------- 朝向 ----------------

    void Flip(bool faceRight)
    {
        // 只有「当前朝向」和「素材原朝向」不一致时才需要翻转
        bool shouldFlip = faceRight != spriteFacesRight;

        if (useFlipX)
        {
            if (spriteRenderer != null) spriteRenderer.flipX = shouldFlip;
        }
        else
        {
            // 多节点角色用整体缩放翻转，所有子节点一起翻转（保留原有缩放大小）
            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * (shouldFlip ? -1f : 1f);
            transform.localScale = scale;
        }
    }

    /// <summary>
    /// 设置朝向并立即翻转。素材原生朝向由 spriteFacesRight 决定，
    /// 外部（PlayerBorn 等）请用这个接口，不要自己翻缩放。
    /// </summary>
    public void SetFacing(bool faceRight)
    {
        facingRight = faceRight;
        Flip(faceRight);
    }

    // ---------------- 动作动画接口（驱动 SPUMController）----------------

    /// <summary>攻击：触发 2_Attack。死亡时无效。</summary>
    public bool TriggerAttack()
    {
        if (isDead || !bAttack.exists) return false;
        Animator.SetTrigger(bAttack.hash);
        return true;
    }

    /// <summary>受击：触发 3_Damaged，并打断当前闪避</summary>
    public bool TriggerDamaged()
    {
        if (isDead || !bDamaged.exists) return false;

        isDashing = false;
        dashTimer = 0f;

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
    /// 打开：停手、锁死移动；关闭：复位速度，恢复正常控制。
    /// </summary>
    public void SetDeathState(bool dead)
    {
        if (isDead == dead) return;
        isDead = dead;

        if (bDeathState.exists) Animator.SetBool(bDeathState.hash, dead);

        input = Vector2.zero;
        moveDir = Vector2.zero;
        velocity = Vector2.zero;
        isDashing = false;
        dashTimer = 0f;
        knockbackTimer = 0f;
        knockbackVelocity = Vector2.zero;
        if (rb != null) rb.velocity = Vector2.zero;
    }

    /// <summary>减益状态（5_Debuff Bool）：由 SPUMController 的 DEBUFF 状态进出</summary>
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

    // ---------------- 对外接口 ----------------

    /// <summary>外部（受击、剧情、UI 等）控制移动开关；死亡期间强制为 false</summary>
    public void SetCanMove(bool value)
    {
        if (isDead) value = false;

        canMove = value;
        if (!value)
        {
            input = Vector2.zero;
            moveDir = Vector2.zero;
            velocity = Vector2.zero;
            if (rb != null) rb.velocity = Vector2.zero;
        }
    }

    /// <summary>运行时修改基础移动速度</summary>
    public void SetMoveSpeed(float value)
    {
        moveSpeed = Mathf.Max(0f, value);
    }

    /// <summary>手动触发一次闪避（返回是否成功）</summary>
    public bool Dash()
    {
        if (!CanDash) return false;

        dashDir = moveDir.sqrMagnitude > 0.0001f ? moveDir.normalized
                : (facingRight ? Vector2.right : Vector2.left);

        isDashing = true;
        dashTimer = dashDuration;
        dashCooldownTimer = dashCooldown;

        if (dashIgnoreInput) moveDir = Vector2.zero;

        return true;
    }

    /// <summary>
    /// 受击击退：direction 为击退方向（自动归一化），force 为初速度大小，duration 为持续时间。
    /// </summary>
    public void Knockback(Vector2 direction, float force = 6f, float duration = 0.2f)
    {
        if (isDead) return;
        if (direction.sqrMagnitude < 0.0001f) return;

        knockbackVelocity = direction.normalized * force;
        knockbackTimer = duration;

        // 击退打断闪避
        isDashing = false;
        dashTimer = 0f;
    }

    /// <summary>兼容旧调用：手动驱动一次输入读取</summary>
    public void MoveUpdate()
    {
        ReadInput();
        UpdateAnimator();
    }

    // ---------------- 编辑器校验 ----------------

    void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);
        acceleration = Mathf.Max(0.01f, acceleration);
        deceleration = Mathf.Max(0f, deceleration);
        sprintMultiplier = Mathf.Max(0.1f, sprintMultiplier);
        dashDistance = Mathf.Max(0f, dashDistance);
        dashDuration = Mathf.Max(0.01f, dashDuration);
        dashCooldown = Mathf.Max(0f, dashCooldown);

        // 运行中改参数名时刷新动画参数缓存
        if (Application.isPlaying && Animator != null) BindAnimationParameters();
    }
}
