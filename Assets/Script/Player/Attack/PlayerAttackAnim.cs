using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 按武器类型出不同攻击动画（挂在玩家根物体上，和 PlayerMoveCS 放一起）。
///   · 每次攻击前读右 / 左手武器节点的 Sprite → 查部件表得到武器大类（剑 / 斧 / 弓 / 矛…）
///   · 从 PlayerAttackAnimSet 里按连段 / 随机挑一招，用 AnimatorOverrideController
///     把 SPUMController 的 ATTACK 片段换成这一招，再触发 2_Attack
///   · 左手拿武器时自动换成镜像片段
///   · 连段：招式播到 comboOpen 之后可以接下一招，提前按的会缓存；停手超过 comboResetTime 回到第一招
///   · OnAttackStart / OnAttackHit 事件给战斗逻辑用（命中时间点在映射表里配）
/// 外部调用 PlayerMoveCS.TriggerAttack() 也会走这里选招；想要连段缓存请调 Attack()。
/// </summary>
[DisallowMultipleComponent]
public class PlayerAttackAnim : MonoBehaviour
{
    public struct AttackInfo
    {
        public WeaponAttackType weaponType;
        public int comboIndex;          // 本组招式里的第几招（从 0 开始）
        public AttackMove move;
        public AnimationClip clip;
        public bool leftHand;
        public float duration;          // 秒（已计入 Animator.speed）
    }

    [Header("配置")]
    [Tooltip("武器 → 招式映射表；留空自动加载 Resources/PlayerAttackAnimSet")]
    public PlayerAttackAnimSet animSet;

    [Header("输入")]
    [Tooltip("勾选后由本组件读取攻击按键")]
    public bool enableAttackInput = true;

    [Tooltip("攻击按键")]
    public KeyCode attackKey = KeyCode.J;

    [Tooltip("鼠标左键也能攻击")]
    public bool mouseAttack = false;

    [Tooltip("提前按下的攻击缓存多久（秒）")]
    public float inputBufferTime = 0.3f;

    [Header("武器节点（留空自动查找 R_Weapon / L_Weapon）")]
    public SpriteRenderer rightWeapon;
    public SpriteRenderer leftWeapon;

    [Header("调试")]
    [Tooltip("勾选后无视手上的武器，固定用 forcedType 的招式")]
    public bool forceWeaponType;
    public WeaponAttackType forcedType = WeaponAttackType.Sword;

    [Tooltip("在 Console 打印每次出招")]
    public bool logAttack;

    /// <summary>出招时（片段已替换、2_Attack 已触发）</summary>
    public event Action<AttackInfo> OnAttackStart;

    /// <summary>到达命中时间点；第二个参数是第几个命中点（多段攻击）</summary>
    public event Action<AttackInfo, int> OnAttackHit;

    /// <summary>招式播完</summary>
    public event Action<AttackInfo> OnAttackEnd;

    // ---------------- 运行时 ----------------

    private PlayerMoveCS playerMove;
    private Animator animator;
    private AnimatorOverrideController overrideCtrl;
    private RuntimeAnimatorController baseCtrl;      // overrideCtrl 包住的原控制器
    private AnimationClip slotClip;

    private bool attacking;
    private float attackStartTime;
    private float lastAttackEndTime = -999f;
    private int nextHitIndex;
    private float bufferedUntil = -1f;
    private int comboIndex = -1;
    private int lastRandomIndex = -1;
    private WeaponAttackType lastWeaponType;
    private AttackInfo current;

    private readonly List<KeyValuePair<AnimationClip, AnimationClip>> overrideBuffer
        = new List<KeyValuePair<AnimationClip, AnimationClip>>();

    private struct ParamSnapshot
    {
        public int hash;
        public AnimatorControllerParameterType type;
        public float f;
        public int i;
        public bool b;
    }
    private readonly List<ParamSnapshot> paramSnapshot = new List<ParamSnapshot>();

    public bool IsAttacking => attacking;

    /// <summary>当前真正使用的控制器（不含本组件套的 Override 外壳）</summary>
    public RuntimeAnimatorController BaseController
    {
        get
        {
            Animator anim = GetAnimator();
            if (anim == null) return null;
            RuntimeAnimatorController rac = anim.runtimeAnimatorController;
            return overrideCtrl != null && rac == overrideCtrl ? baseCtrl : rac;
        }
    }
    public AttackInfo CurrentAttack => current;

    /// <summary>当前手上武器对应的攻击大类</summary>
    public WeaponAttackType CurrentWeaponType
    {
        get
        {
            DetectWeapon(out WeaponAttackType type, out _);
            return type;
        }
    }

    // ---------------- 生命周期 ----------------

    void Awake()
    {
        playerMove = GetComponent<PlayerMoveCS>();
        if (animSet == null) animSet = PlayerAttackAnimSet.LoadDefault();
        FindWeaponRenderers();
    }

    void Start()
    {
        // 开局就把控制器包好，避免第一次攻击时才替换控制器（会重置 Animator）
        EnsureOverrideController();
    }

    void Update()
    {
        if (enableAttackInput && (Input.GetKeyDown(attackKey) || (mouseAttack && Input.GetMouseButtonDown(0))))
        {
            Attack();
        }

        UpdateCurrentAttack();

        if (bufferedUntil > 0f)
        {
            if (Time.time > bufferedUntil) bufferedUntil = -1f;
            else if (CanStartNext()) { bufferedUntil = -1f; StartAttack(); }
        }
    }

    // ---------------- 对外接口 ----------------

    /// <summary>请求攻击：能出招就立刻出，否则缓存到可接招时再出。返回是否立即出招。</summary>
    public bool Attack()
    {
        if (CanStartNext())
        {
            bufferedUntil = -1f;
            return StartAttack();
        }

        bufferedUntil = Time.time + inputBufferTime;
        return false;
    }

    /// <summary>
    /// 换攻击映射表（职业切换时由 PlayerCareer 调用）。
    /// 会打断当前攻击，并按新映射表重新给当前控制器套 Override。
    /// </summary>
    public void SetAnimSet(PlayerAttackAnimSet set)
    {
        CancelAttack();
        animSet = set;

        // 还套着旧的 Override：先还原成原控制器，再按新映射表重新套
        Animator anim = GetAnimator();
        if (anim != null && overrideCtrl != null && anim.runtimeAnimatorController == overrideCtrl && baseCtrl != null)
            anim.runtimeAnimatorController = baseCtrl;

        overrideCtrl = null;
        baseCtrl = null;
        slotClip = null;
        EnsureOverrideController();
    }

    /// <summary>打断当前攻击（受击 / 死亡时调用），连段归零</summary>
    public void CancelAttack()
    {
        attacking = false;
        bufferedUntil = -1f;
        comboIndex = -1;
        lastAttackEndTime = -999f;
    }

    /// <summary>
    /// 由 PlayerMoveCS.TriggerAttack 在 SetTrigger 之前调用：选招并替换 ATTACK 片段。
    /// 不要直接调，想攻击请用 Attack() 或 PlayerMoveCS.TriggerAttack()。
    /// </summary>
    public void PrepareAttackClip()
    {
        if (animSet == null) return;

        DetectWeapon(out WeaponAttackType type, out bool leftHand);
        List<AttackMove> moves = animSet.GetMoves(type);
        if (moves == null || moves.Count == 0) return;

        int index = PickMoveIndex(moves, type);
        if (index < 0) return;

        AttackMove move = moves[index];
        AnimationClip clip = move.GetClip(leftHand);
        if (clip == null) return;

        if (!SwapAttackClip(clip)) return;

        float speed = animator != null && animator.speed > 0.01f ? animator.speed : 1f;

        // 连段接招时上一招还没播完：先补发结束事件
        if (attacking) OnAttackEnd?.Invoke(current);

        current = new AttackInfo
        {
            weaponType = type,
            comboIndex = index,
            move = move,
            clip = clip,
            leftHand = leftHand,
            duration = clip.length / speed
        };

        lastWeaponType = type;
        attacking = true;
        attackStartTime = Time.time;
        nextHitIndex = 0;

        if (logAttack)
        {
            Debug.Log($"{name} : 攻击 [{WeaponAttackTypeUtil.GetDisplayName(type)}] 第 {index + 1} 招「{move.displayName}」" +
                      $"{(leftHand ? "（左手）" : "")} → {clip.name}", this);
        }

        OnAttackStart?.Invoke(current);
    }

    // ---------------- 出招 ----------------

    bool StartAttack()
    {
        if (playerMove != null)
        {
            // PlayerMoveCS 负责死亡判断和触发 2_Attack，它会回调 PrepareAttackClip
            return playerMove.TriggerAttack();
        }

        // 没有 PlayerMoveCS（展示用角色等）：自己选招并触发
        if (!EnsureOverrideController()) return false;
        PrepareAttackClip();
        animator.SetTrigger("2_Attack");
        return true;
    }

    bool CanStartNext()
    {
        if (!attacking) return true;
        float open = current.move != null ? current.move.comboOpen : 1f;
        return Time.time - attackStartTime >= open * current.duration;
    }

    void UpdateCurrentAttack()
    {
        if (!attacking) return;

        float elapsed = Time.time - attackStartTime;
        List<float> hits = current.move != null ? current.move.hitTimes : null;

        while (hits != null && nextHitIndex < hits.Count && elapsed >= hits[nextHitIndex] * current.duration)
        {
            OnAttackHit?.Invoke(current, nextHitIndex);
            nextHitIndex++;
        }

        if (elapsed >= current.duration)
        {
            attacking = false;
            lastAttackEndTime = Time.time;
            OnAttackEnd?.Invoke(current);
        }
    }

    int PickMoveIndex(List<AttackMove> moves, WeaponAttackType type)
    {
        int count = moves.Count;

        // 换了武器、或停手太久：连段从头开始
        bool reset = type != lastWeaponType ||
                     (!attacking && Time.time - lastAttackEndTime > animSet.comboResetTime);

        if (animSet.pickMode == AttackPickMode.Random)
        {
            int tries = 8;
            int pick;
            do
            {
                pick = UnityEngine.Random.Range(0, count);
                tries--;
            } while (tries > 0 && ((pick == lastRandomIndex && count > 1) || !IsUsable(moves[pick])));

            if (!IsUsable(moves[pick])) pick = FirstUsable(moves, 0);
            lastRandomIndex = pick;
            comboIndex = pick;
            return pick;
        }

        int start = reset ? 0 : comboIndex + 1;
        comboIndex = FirstUsable(moves, start);
        return comboIndex;
    }

    static bool IsUsable(AttackMove m) => m != null && m.clip != null;

    static int FirstUsable(List<AttackMove> moves, int start)
    {
        int count = moves.Count;
        for (int k = 0; k < count; k++)
        {
            int i = ((start % count) + count + k) % count;
            if (IsUsable(moves[i])) return i;
        }
        return -1;
    }

    // ---------------- 武器识别 ----------------

    void FindWeaponRenderers()
    {
        if (rightWeapon == null) rightWeapon = FindRenderer(transform, "R_Weapon");
        if (leftWeapon == null) leftWeapon = FindRenderer(transform, "L_Weapon");
    }

    static SpriteRenderer FindRenderer(Transform root, string childName)
    {
        if (root.name == childName) return root.GetComponent<SpriteRenderer>();
        for (int i = 0; i < root.childCount; i++)
        {
            SpriteRenderer sr = FindRenderer(root.GetChild(i), childName);
            if (sr != null) return sr;
        }
        return null;
    }

    /// <summary>右手优先；右手没武器再看左手；都没有就是空手</summary>
    void DetectWeapon(out WeaponAttackType type, out bool leftHand)
    {
        leftHand = false;

        if (forceWeaponType)
        {
            type = forcedType;
            return;
        }

        if (IsShowing(rightWeapon) && WeaponAttackTypeUtil.TryFromSprite(rightWeapon.sprite, out type))
            return;

        if (IsShowing(leftWeapon) && WeaponAttackTypeUtil.TryFromSprite(leftWeapon.sprite, out type))
        {
            leftHand = true;
            return;
        }

        type = WeaponAttackType.Unarmed;
    }

    static bool IsShowing(SpriteRenderer sr)
    {
        return sr != null && sr.sprite != null && sr.enabled && sr.gameObject.activeInHierarchy;
    }

    // ---------------- 控制器 / 片段替换 ----------------

    Animator GetAnimator()
    {
        if (animator != null) return animator;
        if (playerMove != null && playerMove.Animator != null) animator = playerMove.Animator;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        return animator;
    }

    /// <summary>
    /// 给 Animator 套一层自己的 AnimatorOverrideController（不改原控制器资产）。
    /// 别的系统（换装 / SPUM）换掉了控制器时会重新套。
    /// </summary>
    bool EnsureOverrideController()
    {
        Animator anim = GetAnimator();
        if (anim == null) return false;

        RuntimeAnimatorController rac = anim.runtimeAnimatorController;
        if (rac == null) return false;
        if (overrideCtrl != null && rac == overrideCtrl) return slotClip != null;

        baseCtrl = rac;
        overrideCtrl = new AnimatorOverrideController(rac) { name = rac.name + " (Attack)" };
        slotClip = FindSlotClip();

        anim.runtimeAnimatorController = overrideCtrl;

        // 换控制器会重置 Animator 参数：让 PlayerMoveCS 重新绑定并完整写一次当前状态
        if (playerMove != null) playerMove.RebindAnimation();

        if (slotClip == null)
            Debug.LogWarning($"{name} : 控制器「{rac.name}」里找不到 ATTACK 片段（{animSet?.attackSlotClipName}），攻击动画不会切换", this);

        return slotClip != null;
    }

    AnimationClip FindSlotClip()
    {
        overrideBuffer.Clear();
        overrideCtrl.GetOverrides(overrideBuffer);

        AnimationClip byName = null;
        AnimationClip byKeyword = null;

        for (int i = 0; i < overrideBuffer.Count; i++)
        {
            AnimationClip original = overrideBuffer[i].Key;
            if (original == null) continue;

            if (animSet != null && animSet.attackSlotClip != null && original == animSet.attackSlotClip) return original;
            if (animSet != null && byName == null && original.name == animSet.attackSlotClipName) byName = original;
            if (byKeyword == null && original.name.ToLowerInvariant().Contains("attack")) byKeyword = original;
        }

        return byName != null ? byName : byKeyword;
    }

    bool SwapAttackClip(AnimationClip clip)
    {
        if (!EnsureOverrideController()) return false;
        if (overrideCtrl[slotClip] == clip) return true;

        // 改 override 可能让 Animator 重置参数：先存后还，保证移动 / 死亡 / 减益状态不丢
        SnapshotParams();
        overrideCtrl[slotClip] = clip;
        RestoreParams();
        return true;
    }

    void SnapshotParams()
    {
        paramSnapshot.Clear();
        AnimatorControllerParameter[] ps = animator.parameters;
        for (int i = 0; i < ps.Length; i++)
        {
            AnimatorControllerParameter p = ps[i];
            if (p.type == AnimatorControllerParameterType.Trigger) continue;
            ParamSnapshot s = new ParamSnapshot { hash = p.nameHash, type = p.type };
            switch (p.type)
            {
                case AnimatorControllerParameterType.Float: s.f = animator.GetFloat(p.nameHash); break;
                case AnimatorControllerParameterType.Int: s.i = animator.GetInteger(p.nameHash); break;
                case AnimatorControllerParameterType.Bool: s.b = animator.GetBool(p.nameHash); break;
            }
            paramSnapshot.Add(s);
        }
    }

    void RestoreParams()
    {
        for (int i = 0; i < paramSnapshot.Count; i++)
        {
            ParamSnapshot s = paramSnapshot[i];
            switch (s.type)
            {
                case AnimatorControllerParameterType.Float: animator.SetFloat(s.hash, s.f); break;
                case AnimatorControllerParameterType.Int: animator.SetInteger(s.hash, s.i); break;
                case AnimatorControllerParameterType.Bool: animator.SetBool(s.hash, s.b); break;
            }
        }
    }

    void OnValidate()
    {
        inputBufferTime = Mathf.Max(0f, inputBufferTime);
    }

    [ContextMenu("测试：攻击一次")]
    void DebugAttack()
    {
        if (Application.isPlaying) Attack();
    }
}
