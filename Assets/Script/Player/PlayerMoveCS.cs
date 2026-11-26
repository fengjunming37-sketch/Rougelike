using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家移动（俯视角 2D）：
///   · Rigidbody2D 物理移动，斜向自动归一化，不会比直走快
///   · 平滑加 / 减速，手感更稳
///   · 左右朝向翻转（整体缩放翻转 / SpriteRenderer.flipX 两种方式）
///   · 动画参数自动识别：兼容 Speed/Xspeed/Yspeed、IsMoving/Direction、SPUM 1_Move 等多套命名
///   · 动作接口：TriggerAttack / TriggerDamaged / TriggerDeath / SetDeathState / SetDebuff
///   · 冲刺闪避（带冷却）、奔跑加速、受击击退
///   · 对外接口：SetCanMove / SetMoveSpeed / Knockback / Dash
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

    [Tooltip("是否在移动 Bool。留空自动匹配：IsMoving / 1_Move / Move / Moving")]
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

    [Tooltip("其他动作 Trigger。留空自动匹配：5_Other / 6_Other / Other")]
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

    // 参数名(小写) -> 参数信息；只在绑定时构建一次，避免每帧重复分配 Animator.parameters
    private readonly Dictionary<string, AnimatorControllerParameter> paramLookup
        = new Dictionary<string, AnimatorControllerParameter>();

    // 候选参数名（大小写不敏感，按优先级排列）
    private static readonly string[] SpeedAliases = { "Speed", "MoveSpeed", "Velocity", "RunSpeed" };
    private static readonly string[] XSpeedAliases = { "Xspeed", "XSpeed", "Horizontal", "MoveX", "X" };
    private static readonly string[] YSpeedAliases = { "Yspeed", "YSpeed", "Vertical", "MoveY", "Y" };
    private static readonly string[] IsMovingAliases = { "IsMoving", "1_Move", "Move", "Moving", "Walk", "Run" };
    private static readonly string[] DirectionAliases = { "Direction", "Dir", "Facing", "DirIndex" };
    private static readonly string[] DashAliases = { "IsDashing", "Dash", "Dodge", "Roll", "IsDodging" };
    private static readonly string[] AttackAliases = { "2_Attack", "Attack", "Atk" };
    private static readonly string[] DamagedAliases = { "3_Damaged", "Damaged", "Hurt", "Hit", "Damage" };
    private static readonly string[] DeathAliases = { "4_Death", "Death", "Die" };
    private static readonly string[] DeathStateAliases = { "isDeath", "IsDeath", "Dead", "IsDead" };
    private static readonly string[] DebuffAliases = { "5_Debuff", "Debuff" };
    private static readonly string[] OtherAliases = { "5_Other", "6_Other", "Other" };

    /// <summary>当前速度（只读）</summary>
    public Vector2 Velocity => velocity;

    /// <summary>是否正在移动（含击退 / 闪避）</summary>
    public bool IsMoving => velocity.sqrMagnitude > 0.01f;

    /// <summary>是否正在闪避</summary>
    public bool IsDashing => isDashing;

    /// <summary>闪避是否可用</summary>
    public bool CanDash => enableDash && dashCooldownTimer <= 0f && !isDashing && canMove;

    void Awake()
    {
        AutoGetComponents();

        if (rb != null)
        {
            rb.gravityScale = 0f;      // 俯视角无重力
            rb.freezeRotation = true;  // 防止碰撞时角色旋转
        }

       
    }

    void Start()
    {
        // 万一 Awake 时组件还没就绪，Start 再兜底一次
        AutoGetComponents();
       
    }

    void Update()
    {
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

 

    bool HasParam(int hash, AnimatorControllerParameterType type)
    {
        if (Animator == null) return false;

        AnimatorControllerParameter[] parameters = Animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == type && parameters[i].nameHash == hash)
                return true;
        }
        return false;
    }

    // ---------------- 输入 ----------------

    void ReadInput()
    {
        if (!canMove || isDashing || knockbackTimer > 0f)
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
        if (!canMove)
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
            float speed = moveSpeed;
            if (enableSprint && Input.GetKey(sprintKey)) speed *= sprintMultiplier;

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
        if (Animator == null) return;

        // Speed 用 0~1 的标准化强度，方便动画混合树使用
        float maxSpeed = moveSpeed * (enableSprint && Input.GetKey(sprintKey) ? sprintMultiplier : 1f);
        float normalizedSpeed = maxSpeed > 0f ? Mathf.Clamp01(velocity.magnitude / maxSpeed) : 0f;

        bool moving = IsMoving || isDashing;

    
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
            // 多节点角色用整体缩放翻转，所有子节点一起翻转
            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * (shouldFlip ? -1f : 1f);
            transform.localScale = scale;
        }
    }

    // ---------------- 对外接口 ----------------

    /// <summary>外部（受击、剧情、UI 等）控制移动开关</summary>
    public void SetCanMove(bool value)
    {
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

        // 运行中改参数时刷新动画参数缓存
     
    }
}
