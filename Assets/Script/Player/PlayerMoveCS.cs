using UnityEngine;

/// <summary>
/// 玩家移动（俯视角 2D）核心：物理、输入、朝向、对外接口。
///   · Rigidbody2D 平滑加 / 减速，斜向自动归一化，开插值消除顿挫
///   · 奔跑（按住加速）、闪避冲刺（带冷却）、受击击退
///   · 朝向统一走 SetFacing / Flip（整体缩放翻转，自动保留原缩放大小）
///   · 动画部分在 PlayerMoveCS.Anim.cs（参数绑定 + 状态 / 动作接口）
/// 检查器只有 15 个真正需要配的参数；动画参数名走自动匹配（见 Anim 文件顶部别名表）。
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public partial class PlayerMoveCS : MonoBehaviour
{
    // ---------------- 组件引用（留空自动获取） ----------------

    [Header("组件")]
    [Tooltip("角色身上的 Animator，通常挂在子物体上；留空自动查找")]
    public Animator Animator;

    // 非序列化：始终自动获取，不占检查器
    private Rigidbody2D rb;

    // ---------------- 移动 ----------------

    [Header("移动")]
    [Tooltip("基础移动速度（单位 / 秒）")]
    public float moveSpeed = 5f;

    [Tooltip("加速到目标速度的速率；越大越跟手（建议 60~100）")]
    public float acceleration = 70f;

    [Tooltip("松开按键后的减速速率；0 = 与加速相同（建议 80~120，比加速大更干脆）")]
    public float deceleration = 100f;

    [Header("奔跑")]
    [Tooltip("勾选后启用奔跑")]
    public bool enableSprint = true;

    [Tooltip("奔跑按键")]
    public KeyCode sprintKey = KeyCode.LeftShift;

    [Tooltip("奔跑时的速度倍率")]
    public float sprintMultiplier = 1.6f;

    [Header("闪避冲刺")]
    [Tooltip("勾选后启用闪避冲刺（按 dashKey 瞬移一小段，期间忽略移动输入）")]
    public bool enableDash = true;

    [Tooltip("闪避按键")]
    public KeyCode dashKey = KeyCode.Space;

    [Tooltip("闪避距离（单位）")]
    public float dashDistance = 2.2f;

    [Tooltip("闪避持续时间（秒），越短越有冲击感")]
    public float dashDuration = 0.16f;

    [Tooltip("闪避冷却时间（秒）")]
    public float dashCooldown = 0.6f;

    [Header("朝向")]
    [Tooltip("美术素材本身是不是朝右画的。素材朝左画就保持不勾选，换朝右的素材再勾上")]
    public bool spriteFacesRight = false;

    // ---------------- 运行时状态 ----------------

    private Vector2 input;          // 本帧原始输入
    private Vector2 moveDir;        // 归一化后的移动方向
    private Vector2 velocity;       // 当前实际速度
    private bool canMove = true;    // 是否允许移动（受击 / 对话 / 死亡时临时关闭）
    private bool facingRight = true;// 当前朝向

    private bool isDashing;
    private float dashTimer;         // 闪避剩余时间
    private float dashCooldownTimer; // 闪避冷却剩余时间
    private Vector2 dashDir;

    private float knockbackTimer;
    private Vector2 knockbackVelocity;

    private bool isDead;             // 死亡状态（锁死移动，只受 SetDeathState 控制）
    private bool sprintHeld;         // Update 里缓存的奔跑按键，避免在 FixedUpdate 里轮询输入

    /// <summary>当前速度（只读）</summary>
    public Vector2 Velocity => velocity;

    /// <summary>是否正在移动（含击退 / 闪避）</summary>
    public bool IsMoving => velocity.sqrMagnitude > 0.01f;

    /// <summary>是否正在闪避</summary>
    public bool IsDashing => isDashing;

    /// <summary>是否已死亡</summary>
    public bool IsDead => isDead;

    /// <summary>当前是否允许移动</summary>
    public bool CanMove => canMove;

    /// <summary>当前是否朝右</summary>
    public bool FacingRight => facingRight;

    /// <summary>闪避是否可用</summary>
    public bool CanDash => enableDash && dashCooldownTimer <= 0f && !isDashing && !isDead && canMove;

    /// <summary>当前能达到的最大速度（含奔跑），用于动画 Speed 归一化</summary>
    float CurrentMaxSpeed => moveSpeed * (enableSprint && sprintHeld ? sprintMultiplier : 1f);

    // ---------------- 生命周期 ----------------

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

        BindAnimationParameters();   // 动画参数绑定（PlayerMoveCS.Anim.cs）
        Flip(facingRight);           // 初始朝向与运行时状态一致（PlayerBorn 之后还会再 SetFacing 一次）
    }

    void Update()
    {
        // 奔跑按键只在 Update 里读一次，FixedUpdate / 动画都用这份缓存
        sprintHeld = enableSprint && Input.GetKey(sprintKey);

        ReadInput();
        UpdateTimers();
        UpdateAnimator();            // 动画写入（PlayerMoveCS.Anim.cs）
    }

    void FixedUpdate()
    {
        MoveFixed();
    }

    // ---------------- 组件 ----------------

    void AutoGetComponents()
    {
        if (rb == null) rb = GetComponent<Rigidbody2D>();
        if (Animator == null) Animator = GetComponentInChildren<Animator>();
        if (attackAnim == null) attackAnim = GetComponent<PlayerAttackAnim>();
    }

    void SetupRigidbody()
    {
        if (rb == null) return;
        rb.gravityScale = 0f;       // 俯视角无重力
        rb.freezeRotation = true;   // 防止碰撞时角色旋转
        // 平滑 50Hz 物理步进：消除角色"一格一格跳"的顿挫感
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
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

    // ---------------- 朝向 ----------------

    /// <summary>按素材原生朝向（spriteFacesRight）翻转角色，保留原缩放大小</summary>
    void Flip(bool faceRight)
    {
        bool shouldFlip = faceRight != spriteFacesRight;

        Vector3 scale = transform.localScale;
        scale.x = Mathf.Abs(scale.x) * (shouldFlip ? -1f : 1f);
        transform.localScale = scale;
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

        moveDir = Vector2.zero;   // 闪避期间忽略移动输入，按 dashDir 冲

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

        // 运行中改参数时刷新动画参数缓存（PlayerMoveCS.Anim.cs）
        if (Application.isPlaying && Animator != null) BindAnimationParameters();
    }
}
