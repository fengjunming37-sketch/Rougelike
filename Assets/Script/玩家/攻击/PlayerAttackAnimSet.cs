using System.Collections.Generic;
using UnityEngine;

/// <summary>一招攻击：一段动画 + 命中时间点 + 可接下一招的时间点</summary>
[System.Serializable]
public class AttackMove
{
    [Tooltip("招式名（日志 / 调试显示用）")]
    public string displayName;

    [Tooltip("右手持武器时播放的片段")]
    public AnimationClip clip;

    [Tooltip("左手持武器时播放的片段；留空则沿用右手片段")]
    public AnimationClip clipLeftHand;

    [Tooltip("命中时间点（0~1，按片段长度归一化），到点触发 PlayerAttackAnim.OnAttackHit；多段攻击填多个")]
    public List<float> hitTimes = new List<float> { 0.45f };

    [Tooltip("播到这个进度（0~1）后可以接下一招；之前按下的攻击会被缓存")]
    [Range(0f, 1f)] public float comboOpen = 0.6f;

    public AnimationClip GetClip(bool leftHand)
    {
        return leftHand && clipLeftHand != null ? clipLeftHand : clip;
    }
}

/// <summary>一种武器对应的一组招式（按顺序就是连段顺序）</summary>
[System.Serializable]
public class WeaponAttackEntry
{
    public WeaponAttackType type;
    public List<AttackMove> moves = new List<AttackMove>();
}

public enum AttackPickMode
{
    [InspectorName("连段（按顺序循环）")] Combo,
    [InspectorName("随机（不连续重复）")] Random,
}

/// <summary>
/// 武器类型 → 攻击招式 的映射表。
/// 默认资产：Resources/PlayerAttackAnimSet.asset（Tools/Unit/生成武器攻击动画 会自动创建）。
/// </summary>
[CreateAssetMenu(fileName = "PlayerAttackAnimSet", menuName = "Unit/攻击动画映射表")]
public class PlayerAttackAnimSet : ScriptableObject
{
    public const string ResourcesPath = "PlayerAttackAnimSet";

    [Header("控制器")]
    [Tooltip("SPUMController 里 ATTACK 状态原本挂的片段（运行时被替换的那一个）")]
    public AnimationClip attackSlotClip;

    [Tooltip("找不到上面的引用时按名字找")]
    public string attackSlotClipName = "ShotSwordAttack_1";

    [Header("出招")]
    public AttackPickMode pickMode = AttackPickMode.Combo;

    [Tooltip("上一招结束后超过这个时间（秒）没再攻击，连段回到第一招")]
    public float comboResetTime = 0.6f;

    [Header("武器 → 招式")]
    public List<WeaponAttackEntry> entries = new List<WeaponAttackEntry>();

    /// <summary>取某种武器的招式；没配就依次退回（武士刀→剑）「其他」「空手」</summary>
    public List<AttackMove> GetMoves(WeaponAttackType type)
    {
        List<AttackMove> moves = FindMoves(type);
        if (moves == null && type == WeaponAttackType.Katana) moves = FindMoves(WeaponAttackType.Sword);
        if (moves == null && type != WeaponAttackType.Unarmed) moves = FindMoves(WeaponAttackType.Other);
        if (moves == null) moves = FindMoves(WeaponAttackType.Unarmed);
        return moves;
    }

    List<AttackMove> FindMoves(WeaponAttackType type)
    {
        if (entries == null) return null;
        for (int i = 0; i < entries.Count; i++)
        {
            WeaponAttackEntry e = entries[i];
            if (e == null || e.type != type || e.moves == null) continue;
            for (int m = 0; m < e.moves.Count; m++)
            {
                if (e.moves[m] != null && e.moves[m].clip != null) return e.moves;
            }
        }
        return null;
    }

    public static PlayerAttackAnimSet LoadDefault()
    {
        return Resources.Load<PlayerAttackAnimSet>(ResourcesPath);
    }

    void OnValidate()
    {
        comboResetTime = Mathf.Max(0f, comboResetTime);
    }
}
