using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 玩家职业管理：挂在玩家根物体上（和 PlayerMoveCS 同一个物体）。
/// 职业按需加载：每个职业是一个预制体 Resources/Careers/{职业类型名}.prefab（如 Samurai.prefab），
/// 上面挂对应的 CareerBase 子类并配好控制器 / 映射表 / 武器。选中该职业时才加载并实例化到玩家下面，
/// 切走时销毁 —— 没选中的职业脚本、控制器、武器图都不会进内存。
/// 切换职业时：
///   1. 加载新职业预制体，实例化为玩家子物体
///   2. 换 Animator 控制器（职业没配就用预制体原来的）
///   3. 换攻击动画映射表（PlayerAttackAnim），并重新套 AnimatorOverrideController
///   4. 换武器 / 盾的 Sprite（同步到 UnitPlayer 的换装节点数据）
///   5. 旧职业 OnExitCareer → 新职业 OnEnterCareer → OnCareerChanged 事件 → 销毁旧职业实例
///   6. 可选写入存档（PlayerSaveData.character.careerId）
/// 开局按「存档 > defaultCareer」自动套用。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]   // 比 PlayerAttackAnim 等先 Start，开局只重置一次 Animator
public class PlayerCareer : MonoBehaviour
{
    public const string DefaultFolder = "Careers";

    [Header("职业")]
    [Tooltip("存档里没有职业记录时使用")]
    public CareerType defaultCareer = CareerType.Warrior;

    [Tooltip("职业预制体在 Resources 下的目录；文件名 = 职业类型名（Warrior / Samurai / …）")]
    public string resourcesFolder = DefaultFolder;

    [Tooltip("开局自动套用职业（存档 > 默认）")]
    public bool applyOnStart = true;

    [Tooltip("切换职业时写入当前存档")]
    public bool saveOnSwitch = true;

    [Tooltip("切走后卸载旧职业不再使用的资源（控制器、武器图等）。会有一次短暂卡顿，职业切换不频繁时可以打开")]
    public bool unloadUnusedOnSwitch = false;

    [Header("调试")]
    [Tooltip("按下后循环切换职业（None = 关闭）")]
    public KeyCode debugCycleKey = KeyCode.None;

    public bool logSwitch = true;

    /// <summary>职业切换后：(旧职业, 新职业)。旧职业实例在本帧结束时销毁，开局时为空</summary>
    public event Action<CareerBase, CareerBase> OnCareerChanged;

    /// <summary>当前职业实例</summary>
    public CareerBase Current { get; private set; }

    /// <summary>正在做开局还原（按存档 / 默认套职业），不是玩家主动切换</summary>
    public bool IsRestoring { get; private set; }

    public CareerType CurrentType => Current != null ? Current.careerType : defaultCareer;

    private PlayerMoveCS playerMove;
    private PlayerAttackAnim attackAnim;
    private UnitPlayer unitPlayer;
    private Animator animator;
    private RuntimeAnimatorController defaultController;
    private PlayerAttackAnimSet defaultAttackSet;
    private SpriteRenderer rightWeapon, leftWeapon, rightShield, leftShield;

    // ---------------- 生命周期 ----------------

    void Awake()
    {
        playerMove = GetComponent<PlayerMoveCS>();
        attackAnim = GetComponent<PlayerAttackAnim>();
        unitPlayer = GetComponent<UnitPlayer>();

        animator = playerMove != null && playerMove.Animator != null ? playerMove.Animator : GetComponentInChildren<Animator>();
        if (animator != null) defaultController = animator.runtimeAnimatorController;
        defaultAttackSet = attackAnim != null && attackAnim.animSet != null ? attackAnim.animSet : PlayerAttackAnimSet.LoadDefault();

        rightWeapon = FindRenderer(transform, "R_Weapon");
        leftWeapon = FindRenderer(transform, "L_Weapon");
        rightShield = FindRenderer(transform, "R_Shield");
        leftShield = FindRenderer(transform, "L_Shield");

        // 旧做法（职业组件直接挂在玩家预制体上）留下的组件：不再使用
        CareerBase[] legacy = GetComponents<CareerBase>();
        if (legacy.Length > 0)
        {
            foreach (CareerBase c in legacy) c.enabled = false;
            Debug.LogWarning($"{name} : 玩家身上直接挂着 {legacy.Length} 个职业组件，现在职业改为按需加载预制体，" +
                             "请执行 Tools/Unit/职业：生成职业预制体（会把配置迁移过去并移除这些组件）", this);
        }
    }

    void Start()
    {
        if (!applyOnStart) return;

        IsRestoring = true;
        CareerType? saved = GetSavedCareer();
        bool ok = (saved.HasValue && TrySwitch(saved.Value, false, true)) || TrySwitch(defaultCareer, false, true);
        IsRestoring = false;

        if (!ok)
            Debug.LogWarning($"{name} : 默认职业「{CareerTypeUtil.GetDisplayName(defaultCareer)}」的预制体不存在，职业系统未生效", this);

        // 职业的武器套好之后，再用存档里穿戴的装备覆盖（存档优先）
        PlayerEquipment equipment = GetComponent<PlayerEquipment>();
        if (equipment != null && equipment.applyOnStart) equipment.ApplySaved();
    }

    void Update()
    {
        if (debugCycleKey != KeyCode.None && Input.GetKeyDown(debugCycleKey)) CycleCareer();
    }

    // ---------------- 对外接口 ----------------

    /// <summary>切换职业；是否写存档跟随 saveOnSwitch</summary>
    public bool SwitchCareer(CareerType type)
    {
        return TrySwitch(type, saveOnSwitch, true);
    }

    /// <summary>切换职业；save = 是否写入存档</summary>
    public bool SwitchCareer(CareerType type, bool save)
    {
        return TrySwitch(type, save, true);
    }

    /// <summary>按职业类型顺序切到下一个有预制体的职业</summary>
    public bool CycleCareer()
    {
        int count = Enum.GetValues(typeof(CareerType)).Length;
        int start = Current != null ? (int)Current.careerType : -1;

        for (int k = 1; k <= count; k++)
        {
            CareerType next = (CareerType)((start + k + count) % count);
            if (TrySwitch(next, saveOnSwitch, false)) return true;
        }
        return false;
    }

    /// <summary>职业预制体的 Resources 路径</summary>
    public string GetResourcePath(CareerType type)
    {
        string folder = string.IsNullOrEmpty(resourcesFolder) ? DefaultFolder : resourcesFolder.TrimEnd('/');
        return folder + "/" + type;
    }

    // ---------------- 切换 ----------------

    bool TrySwitch(CareerType type, bool save, bool warnIfMissing)
    {
        if (Current != null && Current.careerType == type) return true;

        string path = GetResourcePath(type);
        CareerBase prefab = Resources.Load<CareerBase>(path);
        if (prefab == null)
        {
            if (warnIfMissing)
                Debug.LogWarning($"{name} : 找不到职业预制体 Resources/{path}（预制体上要挂 CareerBase 子类）", this);
            return false;
        }

        CareerBase career = Instantiate(prefab, transform);
        career.name = prefab.name;
        career.transform.localPosition = Vector3.zero;
        career.transform.localRotation = Quaternion.identity;
        career.enabled = false;   // Enter 时才启用

        if (career.careerType != type)
        {
            Debug.LogWarning($"{name} : 预制体 {path} 上的职业类型是「{CareerTypeUtil.GetDisplayName(career.careerType)}」，" +
                             $"和文件名「{type}」对不上，按文件名处理", career);
            career.careerType = type;
        }

        SwitchTo(career, save);
        return true;
    }

    void SwitchTo(CareerBase career, bool save)
    {
        CareerBase old = Current;
        if (old != null) old.Exit();

        ApplyAnimation(career);
        ApplyWeapons(career.weapons);

        Current = career;
        career.Enter(this);

        if (logSwitch)
        {
            Debug.Log($"{name} : 职业 {(old != null ? old.DisplayName : "无")} → {career.DisplayName}" +
                      $"（控制器 {(career.animatorController != null ? career.animatorController.name : "默认")}）", this);
        }

        OnCareerChanged?.Invoke(old, career);

        // 放在事件之后：PlayerEquipment 在事件里把换好的武器记进存档数据，这里一次写盘
        if (save) SaveCareer(career.careerType);

        if (old != null)
        {
            Destroy(old.gameObject);
            if (unloadUnusedOnSwitch) StartCoroutine(UnloadNextFrame());
        }
    }

    IEnumerator UnloadNextFrame()
    {
        yield return null;   // 等旧职业实例真正销毁
        yield return Resources.UnloadUnusedAssets();
    }

    // ---------------- 应用 ----------------

    void ApplyAnimation(CareerBase career)
    {
        RuntimeAnimatorController target = career.animatorController != null ? career.animatorController : defaultController;
        bool controllerChanged = false;

        if (animator != null && target != null)
        {
            // PlayerAttackAnim 会在原控制器外面套一层 Override，比较时要看它包住的那个
            RuntimeAnimatorController currentBase = attackAnim != null ? attackAnim.BaseController : animator.runtimeAnimatorController;
            if (currentBase != target)
            {
                animator.runtimeAnimatorController = target;
                controllerChanged = true;
            }
        }

        if (attackAnim != null)
        {
            // 换映射表并重新套 Override（内部会让 PlayerMoveCS 重新绑定参数）
            attackAnim.SetAnimSet(career.attackSet != null ? career.attackSet : defaultAttackSet);
        }
        else if (controllerChanged && playerMove != null)
        {
            playerMove.RebindAnimation();
        }
    }

    void ApplyWeapons(CareerWeaponLoadout loadout)
    {
        if (loadout == null || !loadout.applyOnEnter) return;

        SetPart(rightWeapon, loadout.rightWeapon);
        SetPart(leftWeapon, loadout.leftWeapon);
        SetPart(rightShield, loadout.rightShield);
        SetPart(leftShield, loadout.leftShield);
    }

    void SetPart(SpriteRenderer sr, Sprite sprite)
    {
        if (sr == null) return;

        // 走 UnitPlayer 的节点接口，换装界面里看到的数据也一起更新
        UnitNode node = unitPlayer != null ? (unitPlayer.GetNode(sr.transform) ?? unitPlayer.GetBodyNode(sr.transform)) : null;
        if (node != null) node.SetSprite(sprite);
        else sr.sprite = sprite;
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

    // ---------------- 存档 ----------------

    static PlayerSaveData GetSaveData()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return null;

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        return data.playerSaveDataNow;
    }

    static CareerType? GetSavedCareer()
    {
        PlayerSaveData data = GetSaveData();
        if (data == null || string.IsNullOrEmpty(data.character.careerId)) return null;
        return Enum.TryParse(data.character.careerId, out CareerType type) ? type : (CareerType?)null;
    }

    static void SaveCareer(CareerType type)
    {
        PlayerSaveData data = GetSaveData();
        if (data == null) return;

        data.character.careerId = type.ToString();
        PlayerDataCS.playerDataNow.SavePlayDataNow();
    }

    // ---------------- 调试 ----------------

    [ContextMenu("调试：切到下一个职业")]
    void DebugCycle()
    {
        if (Application.isPlaying) CycleCareer();
    }
}
