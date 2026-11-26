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

        // 动画参数
        if (Animator != null)
        {
            Animator.SetFloat("Speed", input.sqrMagnitude);
            Animator.SetFloat("Yspeed", input.y);
            Animator.SetFloat("Xspeed", input.x);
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
