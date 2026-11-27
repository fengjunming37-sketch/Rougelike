using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerMove : MonoBehaviour
{
    [Header("组件引用")]
    public Animator Animator;
    [SerializeField] private Rigidbody2D rb;
    [SerializeField] private SpriteRenderer spriteRenderer;

    [Header("移动设置")]
    public float moveSpeed = 5f;        // 移动速度
    public bool canMove = true;         // 是否允许移动（受击/对话时可临时关闭）

    [Header("翻转设置")]
    public bool useFlipX = true;        // 用 SpriteRenderer.flipX 做左右翻转
    public bool facingRight = true;     // 当前朝向

    private Vector2 input;
    private Vector2 moveDir;

    // 动画参数绑定结果：只在 Start 检查一次，之后每帧直接用，避免重复遍历 Animator.parameters
    private bool bindSpeed, bindXSpeed, bindYSpeed, bindMove;

    static readonly int HashSpeed = Animator.StringToHash("Speed");
    static readonly int HashXSpeed = Animator.StringToHash("Xspeed");
    static readonly int HashYSpeed = Animator.StringToHash("Yspeed");
    static readonly int HashSpumMove = Animator.StringToHash("1_Move");   // SPUMController 的移动 Bool

    void Start()
    {
        // 自动获取未手动拖入的组件
        if (rb == null) rb = GetComponent<Rigidbody2D>();
        if (Animator == null) Animator = GetComponentInChildren<Animator>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (rb != null)
        {
            rb.gravityScale = 0f;       // 俯视角游戏关闭重力
            rb.freezeRotation = true;   // 防止碰撞时角色旋转
        }

        BindAnimatorParams();
    }

    // 只写当前控制器里真实存在的参数，避免往 SPUMController 里写不存在的 Speed/Xspeed
    void BindAnimatorParams()
    {
        if (Animator == null) return;

        bindSpeed = HasParam(HashSpeed, AnimatorControllerParameterType.Float);
        bindXSpeed = HasParam(HashXSpeed, AnimatorControllerParameterType.Float);
        bindYSpeed = HasParam(HashYSpeed, AnimatorControllerParameterType.Float);
        bindMove = HasParam(HashSpumMove, AnimatorControllerParameterType.Bool);
    }

    bool HasParam(int nameHash, AnimatorControllerParameterType type)
    {
        AnimatorControllerParameter[] parameters = Animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == type && parameters[i].nameHash == nameHash)
                return true;
        }
        return false;
    }

    void Update()
    {
        ReadInput();
    }

    void FixedUpdate()
    {
        MoveFixed();
    }

    // 读取输入并更新动画参数
    public void MoveUpdate()
    {
        ReadInput();
    }

    private void ReadInput()
    {
        if (!canMove)
        {
            input = Vector2.zero;
        }
        else
        {
            input.x = Input.GetAxisRaw("Horizontal");
            input.y = Input.GetAxisRaw("Vertical");
        }

        // 动画参数（只写绑定成功的，未匹配到的一律跳过）
        if (Animator != null)
        {
            if (bindSpeed) Animator.SetFloat(HashSpeed, input.sqrMagnitude);
            if (bindXSpeed) Animator.SetFloat(HashXSpeed, input.x);
            if (bindYSpeed) Animator.SetFloat(HashYSpeed, input.y);
            // SPUMController（1_Move Bool）：有输入就算移动中
            if (bindMove) Animator.SetBool(HashSpumMove, input.sqrMagnitude > 0.01f);
        }

        // 归一化，保证斜向移动速度和对角一致
        moveDir = input.sqrMagnitude > 1f ? input.normalized : input;

        // 左右翻转
        if (input.x != 0)
        {
            facingRight = input.x > 0;
            Flip(facingRight);
        }
    }

    private void MoveFixed()
    {
        if (rb == null) return;
        rb.velocity = moveDir * moveSpeed;
    }

    private void Flip(bool faceRight)
    {
        if (useFlipX)
        {
            if (spriteRenderer != null)
                spriteRenderer.flipX = !faceRight;
        }
        else
        {
            // 通过缩放翻转（某些动画依赖 scale 时使用）
            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * (faceRight ? 1f : -1f);
            transform.localScale = scale;
        }
    }

    // 外部（受击、剧情等）控制移动开关
    public void SetCanMove(bool value)
    {
        canMove = value;
        if (!value && rb != null) rb.velocity = Vector2.zero;
    }
}
