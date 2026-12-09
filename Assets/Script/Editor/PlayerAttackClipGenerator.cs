#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 按武器类型生成玩家攻击动画（SPUM 骨骼）：
///   Tools/Unit/生成武器攻击动画
///     1. 从 UnitPlayer 预制体的 Animator 读 IDLE 片段作为静止姿势（所有招式都从这个姿势出发、回到这个姿势，切换不跳）
///     2. 按下面的招式表生成片段到 Assets/Animation/PlayerAttack/（右手版 + 左手镜像版 _L）
///     3. 创建 / 更新 Resources/PlayerAttackAnimSet.asset（武器 → 招式映射）
///     4. 给 UnitPlayer 预制体挂上 PlayerAttackAnim
/// 招式表里的数值都是「相对静止姿势的增量」：
///   旋转 Rot：度，负数 = 手臂往前 / 往上抬（角色默认朝左），正数 = 往后拉
///   位移 PosX：负数 = 往前；PosY：正数 = 往上
///   Lunge：整个角色（Root + 影子）前后移动
///   Aim：武器朝向（相对静止时）的增量，自动抵消手臂转动 → 用来做「刺」这种武器要保持水平的动作
/// 想调手感：改招式表里的数字后重新点菜单即可，片段 GUID 不变，映射表引用不会丢。
/// </summary>
public static class PlayerAttackClipGenerator
{
    private const string PrefabPath = "Assets/Prefabs/UnitPlayer/UnitPlayer.prefab";
    private const string ClipFolder = "Assets/Animation/PlayerAttack";
    private const string SetPath = "Assets/Resources/PlayerAttackAnimSet.asset";

    // SPUM 原有的攻击片段（起止姿势和 IDLE 一致的才拿来混用）
    private const string SpumAttackRoot = "Assets/角色素材/SPUM/Resources/Addons/Legacy/0_Unit/1_Animation/02_Attack/";
    private const string SpumBowClip = SpumAttackRoot + "01_LongRangeAttack/0_Attack_Bow.anim";
    private const string SpumMagicClip = SpumAttackRoot + "02_MagicAttack/0_Attack_Magic.anim";

    // ---------------- 骨骼 ----------------

    private enum Bone { Root, Body, Head, Back, W, O, WP, OP, FootL, FootR, Shadow }

    private const string P_Body = "Root/BodySet/P_Body";
    private const string P_ArmR = P_Body + "/ArmSet/ArmR/P_RArm";
    private const string P_ArmL = P_Body + "/ArmSet/ArmL/P_LArm";

    private static string BonePath(Bone bone, bool leftHand)
    {
        switch (bone)
        {
            case Bone.Root: return "Root";
            case Bone.Body: return P_Body;
            case Bone.Head: return P_Body + "/HeadSet/P_Head";
            case Bone.Back: return P_Body + "/P_Back";
            case Bone.W: return leftHand ? P_ArmL : P_ArmR;                       // 持武器的手臂
            case Bone.O: return leftHand ? P_ArmR : P_ArmL;                       // 另一只手臂
            case Bone.WP: return (leftHand ? P_ArmL : P_ArmR) + "/P_Weapon";      // 武器挂点
            case Bone.OP: return (leftHand ? P_ArmR : P_ArmL) + "/P_Weapon";
            case Bone.FootL: return "Root/P_LFoot";
            case Bone.FootR: return "Root/P_RFoot";
            case Bone.Shadow: return "Shadow";
        }
        return null;
    }

    private const string RotZ = "localEulerAnglesRaw.z";
    private const string PosX = "m_LocalPosition.x";
    private const string PosY = "m_LocalPosition.y";

    // ---------------- 招式描述 ----------------

    private class Track
    {
        public Bone bone;
        public string prop;     // RotZ / PosX / PosY，或 "aim"
        public float[] tv;      // t0, v0, t1, v1 ...（v 为相对静止姿势的增量）
    }

    private class MoveSpec
    {
        public string id;           // 文件名
        public string display;      // 中文招式名
        public float length;        // 秒
        public float[] hits;        // 命中时间（秒）
        public float comboOpen;     // 可接下一招的时间（秒）
        public readonly List<Track> tracks = new List<Track>();

        public MoveSpec(string id, string display, float length, float comboOpen, params float[] hits)
        {
            this.id = id;
            this.display = display;
            this.length = length;
            this.comboOpen = comboOpen;
            this.hits = hits;
        }

        public MoveSpec Rot(Bone b, params float[] tv) { tracks.Add(new Track { bone = b, prop = RotZ, tv = tv }); return this; }
        public MoveSpec X(Bone b, params float[] tv) { tracks.Add(new Track { bone = b, prop = PosX, tv = tv }); return this; }
        public MoveSpec Y(Bone b, params float[] tv) { tracks.Add(new Track { bone = b, prop = PosY, tv = tv }); return this; }
        public MoveSpec Aim(params float[] tv) { tracks.Add(new Track { bone = Bone.WP, prop = "aim", tv = tv }); return this; }

        /// <summary>整个角色前后移动（Root 和影子一起动）</summary>
        public MoveSpec Lunge(params float[] tv)
        {
            tracks.Add(new Track { bone = Bone.Root, prop = PosX, tv = tv });
            tracks.Add(new Track { bone = Bone.Shadow, prop = PosX, tv = tv });
            return this;
        }

        /// <summary>弓步：前脚 / 后脚反向转（数值给后脚，前脚自动取反）</summary>
        public MoveSpec Step(params float[] tv)
        {
            float[] neg = (float[])tv.Clone();
            for (int i = 1; i < neg.Length; i += 2) neg[i] = -neg[i];
            tracks.Add(new Track { bone = Bone.FootL, prop = RotZ, tv = tv });
            tracks.Add(new Track { bone = Bone.FootR, prop = RotZ, tv = neg });
            return this;
        }
    }

    // ---------------- 招式表 ----------------

    private static List<MoveSpec> BuildSpecs()
    {
        var list = new List<MoveSpec>();

        // ===== 剑：横斩 → 上撩 → 重劈 =====
        list.Add(new MoveSpec("Atk_Sword_1", "横斩", 0.40f, 0.24f, 0.17f)
            .Rot(Bone.W, 0.10f, 40, 0.17f, -110, 0.26f, -100)
            .X(Bone.W, 0.10f, 0.10f, 0.17f, -0.06f, 0.26f, -0.04f)
            .Y(Bone.W, 0.10f, 0.02f, 0.17f, 0.03f)
            .Rot(Bone.WP, 0.10f, -15, 0.17f, 25, 0.26f, 20)
            .Rot(Bone.O, 0.10f, -25, 0.17f, 30, 0.26f, 20)
            .Rot(Bone.Body, 0.10f, -6, 0.17f, 12, 0.26f, 8)
            .Rot(Bone.Head, 0.10f, 5, 0.17f, -10, 0.26f, -6)
            .Lunge(0.10f, 0.02f, 0.17f, -0.06f, 0.26f, -0.06f)
            .Step(0.17f, 25, 0.26f, 20));

        list.Add(new MoveSpec("Atk_Sword_2", "上撩", 0.42f, 0.27f, 0.20f)
            .Rot(Bone.W, 0.12f, -15, 0.20f, -175, 0.28f, -165)
            .X(Bone.W, 0.12f, 0.03f, 0.20f, -0.04f)
            .Y(Bone.W, 0.12f, -0.04f, 0.20f, 0.06f, 0.28f, 0.05f)
            .Rot(Bone.WP, 0.12f, 40, 0.20f, -10)
            .Rot(Bone.O, 0.12f, 20, 0.20f, -30)
            .Rot(Bone.Body, 0.12f, 10, 0.20f, -8, 0.28f, -6)
            .Y(Bone.Body, 0.12f, -0.03f, 0.20f, 0.02f)
            .Rot(Bone.Head, 0.12f, -8, 0.20f, 8)
            .Y(Bone.Root, 0.12f, -0.02f, 0.20f, 0.03f, 0.28f, 0.02f)
            .Step(0.12f, 15, 0.20f, 5));

        list.Add(new MoveSpec("Atk_Sword_3", "重劈", 0.55f, 0.40f, 0.27f)
            .Rot(Bone.W, 0.18f, -205, 0.27f, -35, 0.38f, -30)
            .X(Bone.W, 0.18f, 0.04f, 0.27f, -0.08f, 0.38f, -0.06f)
            .Y(Bone.W, 0.18f, 0.08f, 0.27f, -0.04f, 0.38f, -0.03f)
            .Rot(Bone.WP, 0.18f, -20, 0.27f, 25, 0.38f, 20)
            .Rot(Bone.O, 0.18f, -70, 0.27f, 35, 0.38f, 25)
            .Rot(Bone.Body, 0.18f, -10, 0.27f, 18, 0.38f, 14)
            .Y(Bone.Body, 0.18f, 0.03f, 0.27f, -0.04f, 0.38f, -0.03f)
            .Rot(Bone.Head, 0.18f, 8, 0.27f, -14, 0.38f, -10)
            .Y(Bone.Root, 0.27f, -0.02f, 0.38f, -0.02f)
            .Lunge(0.18f, 0.03f, 0.27f, -0.12f, 0.38f, -0.11f)
            .Step(0.27f, 40, 0.38f, 35));

        // ===== 武士刀：拔刀斩 → 袈裟斩 → 逆袈裟 → 居合·一闪 =====
        list.Add(new MoveSpec("Atk_Katana_1", "拔刀斩", 0.50f, 0.32f, 0.16f)
            .Rot(Bone.W, 0.08f, 55, 0.16f, -105, 0.30f, -100)
            .X(Bone.W, 0.08f, 0.08f, 0.16f, -0.08f, 0.30f, -0.06f)
            .Y(Bone.W, 0.08f, -0.04f, 0.16f, 0.02f)
            .Rot(Bone.WP, 0.08f, 30, 0.16f, 10, 0.30f, 8)
            .Rot(Bone.O, 0.08f, -30, 0.16f, 45, 0.30f, 40)
            .Rot(Bone.Body, 0.08f, 14, 0.16f, 10, 0.30f, 8)
            .Y(Bone.Body, 0.08f, -0.04f, 0.16f, -0.03f, 0.30f, -0.02f)
            .Rot(Bone.Head, 0.08f, -6, 0.16f, -4)
            .Y(Bone.Root, 0.08f, -0.03f, 0.16f, -0.02f)
            .Lunge(0.08f, 0.02f, 0.16f, -0.18f, 0.30f, -0.17f)
            .Step(0.08f, 15, 0.16f, 50, 0.30f, 45));

        list.Add(new MoveSpec("Atk_Katana_2", "袈裟斩", 0.42f, 0.30f, 0.19f)
            .Rot(Bone.W, 0.11f, -195, 0.19f, -40, 0.28f, -35)
            .X(Bone.W, 0.11f, 0.02f, 0.19f, -0.07f)
            .Y(Bone.W, 0.11f, 0.08f, 0.19f, -0.04f)
            .Rot(Bone.WP, 0.11f, -20, 0.19f, 30, 0.28f, 25)
            .Rot(Bone.O, 0.11f, -170, 0.19f, -50, 0.28f, -45)      // 双手握刀
            .X(Bone.O, 0.11f, -0.04f, 0.19f, -0.06f)
            .Rot(Bone.Body, 0.11f, -8, 0.19f, 16, 0.28f, 12)
            .Y(Bone.Body, 0.19f, -0.03f)
            .Rot(Bone.Head, 0.11f, 6, 0.19f, -10)
            .Lunge(0.19f, -0.08f, 0.28f, -0.07f)
            .Step(0.19f, 35, 0.28f, 30));

        list.Add(new MoveSpec("Atk_Katana_3", "逆袈裟", 0.40f, 0.28f, 0.17f)
            .Rot(Bone.W, 0.09f, 25, 0.17f, -160, 0.26f, -150)
            .X(Bone.W, 0.09f, 0.05f, 0.17f, -0.05f)
            .Y(Bone.W, 0.09f, -0.05f, 0.17f, 0.06f)
            .Rot(Bone.WP, 0.09f, 35, 0.17f, -15)
            .Rot(Bone.O, 0.09f, 30, 0.17f, -140, 0.26f, -130)
            .Rot(Bone.Body, 0.09f, 12, 0.17f, -8, 0.26f, -6)
            .Y(Bone.Body, 0.09f, -0.04f, 0.17f, 0.02f)
            .Y(Bone.Root, 0.09f, -0.02f, 0.17f, 0.03f, 0.26f, 0.02f)
            .Lunge(0.17f, -0.06f, 0.26f, -0.05f)
            .Step(0.09f, 20, 0.17f, 10));

        list.Add(new MoveSpec("Atk_Katana_4", "居合·一闪", 0.80f, 0.62f, 0.33f)
            // 0~0.26 压低身子蓄势 → 0.33 一闪冲出 → 0.55 保持残心 → 收刀
            .Rot(Bone.W, 0.20f, 60, 0.26f, 62, 0.33f, -110, 0.36f, -100, 0.55f, -95, 0.68f, -20)
            .X(Bone.W, 0.20f, 0.10f, 0.33f, -0.10f, 0.55f, -0.08f)
            .Y(Bone.W, 0.20f, -0.05f, 0.33f, 0.02f)
            .Rot(Bone.WP, 0.20f, 35, 0.33f, 10, 0.55f, 10, 0.68f, 40)
            .Rot(Bone.O, 0.20f, -35, 0.26f, -38, 0.33f, 50, 0.55f, 45, 0.68f, -20)
            .Rot(Bone.Body, 0.20f, 18, 0.26f, 20, 0.33f, 12, 0.55f, 10)
            .Y(Bone.Body, 0.20f, -0.06f, 0.26f, -0.06f, 0.33f, -0.03f, 0.55f, -0.03f)
            .Y(Bone.Root, 0.20f, -0.04f, 0.26f, -0.04f, 0.33f, -0.02f)
            .Rot(Bone.Head, 0.20f, -8, 0.33f, -4)
            .Lunge(0.20f, 0.04f, 0.26f, 0.04f, 0.33f, -0.26f, 0.55f, -0.24f, 0.70f, -0.05f)
            .Step(0.20f, 20, 0.33f, 55, 0.55f, 50));

        // ===== 匕首：快刺 → 反手刺 → 跳斩 =====
        list.Add(new MoveSpec("Atk_Dagger_1", "快刺", 0.26f, 0.15f, 0.11f)
            .Rot(Bone.W, 0.06f, 25, 0.11f, -80, 0.17f, -75)
            .X(Bone.W, 0.06f, 0.08f, 0.11f, -0.12f, 0.17f, -0.10f)
            .Aim(0.06f, -10, 0.11f, 30, 0.17f, 30)
            .Rot(Bone.O, 0.06f, -15, 0.11f, 20)
            .Rot(Bone.Body, 0.06f, -4, 0.11f, 8)
            .Lunge(0.11f, -0.04f, 0.17f, -0.04f)
            .Step(0.11f, 15));

        list.Add(new MoveSpec("Atk_Dagger_2", "反手刺", 0.28f, 0.17f, 0.12f)
            .Rot(Bone.W, 0.06f, 10, 0.12f, -105, 0.18f, -100)
            .X(Bone.W, 0.06f, 0.06f, 0.12f, -0.10f, 0.18f, -0.08f)
            .Y(Bone.W, 0.12f, 0.04f, 0.18f, 0.03f)
            .Aim(0.06f, 0, 0.12f, 45, 0.18f, 45)
            .Rot(Bone.O, 0.06f, -30, 0.12f, 15)
            .Rot(Bone.Body, 0.12f, 10)
            .Rot(Bone.Head, 0.12f, -8)
            .Lunge(0.12f, -0.05f, 0.18f, -0.05f)
            .Step(0.12f, 20));

        list.Add(new MoveSpec("Atk_Dagger_3", "跳斩", 0.45f, 0.34f, 0.24f)
            .Y(Bone.Root, 0.12f, 0.12f, 0.24f, -0.02f, 0.30f, 0f)
            .Lunge(0.12f, -0.04f, 0.24f, -0.10f, 0.34f, -0.09f)
            .Rot(Bone.W, 0.12f, -190, 0.24f, -30, 0.34f, -25)
            .Y(Bone.W, 0.12f, 0.06f, 0.24f, -0.03f)
            .Rot(Bone.WP, 0.12f, -20, 0.24f, 30)
            .Rot(Bone.O, 0.12f, -120, 0.24f, 30)
            .Rot(Bone.Body, 0.12f, -10, 0.24f, 16, 0.34f, 10)
            .Y(Bone.Body, 0.24f, -0.03f)
            .Rot(Bone.Head, 0.12f, 6, 0.24f, -12)
            .Step(0.12f, -20, 0.24f, 35, 0.34f, 25));

        // ===== 矛：突刺 → 连刺 → 横扫 =====
        list.Add(new MoveSpec("Atk_Spear_1", "突刺", 0.40f, 0.27f, 0.19f)
            .Rot(Bone.W, 0.12f, -55, 0.19f, -85, 0.28f, -82)
            .X(Bone.W, 0.12f, 0.14f, 0.19f, -0.16f, 0.28f, -0.13f)
            .Aim(0.12f, 30, 0.19f, 30, 0.28f, 30)
            .Rot(Bone.O, 0.12f, -65, 0.19f, -90, 0.28f, -85)
            .X(Bone.O, 0.12f, 0.06f, 0.19f, -0.08f)
            .Rot(Bone.Body, 0.12f, -6, 0.19f, 10, 0.28f, 8)
            .Lunge(0.12f, 0.03f, 0.19f, -0.10f, 0.28f, -0.09f)
            .Step(0.19f, 35, 0.28f, 30));

        list.Add(new MoveSpec("Atk_Spear_2", "连刺", 0.55f, 0.40f, 0.15f, 0.30f)
            .Rot(Bone.W, 0.08f, -55, 0.15f, -85, 0.22f, -55, 0.30f, -90, 0.40f, -85)
            .X(Bone.W, 0.08f, 0.12f, 0.15f, -0.14f, 0.22f, 0.08f, 0.30f, -0.17f, 0.40f, -0.14f)
            .Y(Bone.W, 0.30f, 0.03f)
            .Aim(0.08f, 30, 0.15f, 30, 0.22f, 30, 0.30f, 25, 0.40f, 25)
            .Rot(Bone.O, 0.08f, -65, 0.15f, -90, 0.22f, -65, 0.30f, -95, 0.40f, -90)
            .X(Bone.O, 0.15f, -0.06f, 0.22f, 0.03f, 0.30f, -0.08f)
            .Rot(Bone.Body, 0.15f, 8, 0.22f, 2, 0.30f, 12, 0.40f, 8)
            .Lunge(0.15f, -0.05f, 0.22f, -0.04f, 0.30f, -0.10f, 0.40f, -0.09f)
            .Step(0.15f, 20, 0.30f, 35, 0.40f, 30));

        list.Add(new MoveSpec("Atk_Spear_3", "横扫", 0.50f, 0.35f, 0.25f)
            .Rot(Bone.W, 0.15f, 45, 0.25f, -125, 0.35f, -115)
            .X(Bone.W, 0.15f, 0.10f, 0.25f, -0.08f)
            .Rot(Bone.WP, 0.15f, -25, 0.25f, 20)
            .Rot(Bone.O, 0.15f, -40, 0.25f, 35)
            .Rot(Bone.Body, 0.15f, -10, 0.25f, 14, 0.35f, 10)
            .Rot(Bone.Head, 0.15f, 6, 0.25f, -10)
            .Lunge(0.25f, -0.06f, 0.35f, -0.05f)
            .Step(0.25f, 30));

        // ===== 重武器（斧 / 锤 / 钉锤 / 其他）：蓄力下砸、横抡、跳劈 =====
        list.Add(new MoveSpec("Atk_Heavy_1", "蓄力下砸", 0.65f, 0.48f, 0.33f)
            .Rot(Bone.W, 0.25f, -210, 0.33f, -35, 0.45f, -30)
            .X(Bone.W, 0.25f, 0.04f, 0.33f, -0.07f, 0.45f, -0.05f)
            .Y(Bone.W, 0.25f, 0.10f, 0.33f, -0.06f, 0.45f, -0.05f)
            .Rot(Bone.WP, 0.25f, -25, 0.33f, 25, 0.45f, 20)
            .Rot(Bone.O, 0.25f, -160, 0.33f, -40, 0.45f, -35)
            .Rot(Bone.Body, 0.25f, -14, 0.33f, 22, 0.45f, 18)
            .Y(Bone.Body, 0.25f, 0.04f, 0.33f, -0.06f, 0.45f, -0.05f)
            .Rot(Bone.Head, 0.25f, 10, 0.33f, -18, 0.45f, -12)
            .Y(Bone.Root, 0.25f, 0.02f, 0.33f, -0.03f, 0.45f, -0.03f)
            .Lunge(0.25f, 0.04f, 0.33f, -0.08f, 0.45f, -0.08f)
            .Step(0.33f, 45, 0.45f, 40));

        list.Add(new MoveSpec("Atk_Heavy_2", "横抡", 0.60f, 0.42f, 0.30f)
            .Rot(Bone.W, 0.22f, 60, 0.30f, -120, 0.40f, -130)
            .X(Bone.W, 0.22f, 0.12f, 0.30f, -0.08f, 0.40f, -0.06f)
            .Y(Bone.W, 0.22f, 0.02f)
            .Rot(Bone.WP, 0.22f, -20, 0.30f, 25)
            .Rot(Bone.O, 0.22f, -35, 0.30f, 40, 0.40f, 30)
            .Rot(Bone.Body, 0.22f, -14, 0.30f, 14, 0.40f, 10)
            .Rot(Bone.Head, 0.22f, 8, 0.30f, -10)
            .Lunge(0.22f, 0.04f, 0.30f, -0.07f, 0.40f, -0.06f)
            .Step(0.30f, 35, 0.40f, 30));

        list.Add(new MoveSpec("Atk_Heavy_3", "跳劈", 0.75f, 0.55f, 0.38f)
            .Y(Bone.Root, 0.12f, -0.03f, 0.26f, 0.18f, 0.38f, -0.03f, 0.48f, -0.02f)
            .Lunge(0.12f, 0.02f, 0.26f, -0.06f, 0.38f, -0.12f, 0.48f, -0.12f)
            .Y(Bone.Body, 0.12f, -0.03f)
            .Rot(Bone.Body, 0.12f, 6, 0.26f, -12, 0.38f, 22, 0.48f, 16)
            .Rot(Bone.W, 0.12f, 20, 0.26f, -210, 0.38f, -35, 0.48f, -30)
            .Y(Bone.W, 0.26f, 0.10f, 0.38f, -0.06f)
            .Rot(Bone.WP, 0.26f, -25, 0.38f, 25)
            .Rot(Bone.O, 0.12f, 15, 0.26f, -160, 0.38f, -40)
            .Rot(Bone.Head, 0.26f, 10, 0.38f, -18)
            .Step(0.12f, 10, 0.26f, -25, 0.38f, 45, 0.48f, 40));

        // ===== 弓：拉弓射击、速射 =====
        list.Add(new MoveSpec("Atk_Bow_1", "拉弓射击", 0.55f, 0.42f, 0.36f)
            .Rot(Bone.W, 0.14f, -88, 0.32f, -90, 0.36f, -84, 0.42f, -88)
            .X(Bone.W, 0.14f, -0.04f, 0.36f, -0.02f)
            .Aim(0.14f, 0, 0.36f, 0)
            .Rot(Bone.O, 0.14f, -80, 0.30f, -70, 0.36f, 15, 0.42f, 10)
            .X(Bone.O, 0.14f, -0.02f, 0.30f, 0.12f, 0.36f, 0.14f, 0.42f, 0.10f)
            .Rot(Bone.Body, 0.14f, -3, 0.30f, -6, 0.36f, 4)
            .Rot(Bone.Head, 0.30f, 4)
            .Lunge(0.36f, 0.02f));

        list.Add(new MoveSpec("Atk_Bow_2", "速射", 0.36f, 0.26f, 0.20f)
            .Rot(Bone.W, 0.08f, -88, 0.20f, -82, 0.26f, -88)
            .Aim(0.08f, 0, 0.20f, 0)
            .Rot(Bone.O, 0.08f, -80, 0.17f, -72, 0.20f, 12, 0.26f, 8)
            .X(Bone.O, 0.17f, 0.11f, 0.20f, 0.13f, 0.26f, 0.08f)
            .Rot(Bone.Body, 0.17f, -4, 0.20f, 3));

        // ===== 法杖：挥杖、举杖施法 =====
        list.Add(new MoveSpec("Atk_Wand_1", "挥杖", 0.50f, 0.34f, 0.24f)
            .Rot(Bone.W, 0.15f, -165, 0.24f, -70, 0.34f, -65)
            .X(Bone.W, 0.24f, -0.06f)
            .Y(Bone.W, 0.15f, 0.06f, 0.24f, 0.02f)
            .Rot(Bone.WP, 0.15f, -15, 0.24f, 15)
            .Rot(Bone.O, 0.15f, -40, 0.24f, 20)
            .Rot(Bone.Body, 0.15f, -8, 0.24f, 10, 0.34f, 8)
            .Rot(Bone.Head, 0.15f, 8, 0.24f, -6)
            .Lunge(0.24f, -0.04f));

        list.Add(new MoveSpec("Atk_Wand_2", "举杖施法", 0.75f, 0.60f, 0.52f)
            .Rot(Bone.W, 0.22f, -175, 0.32f, -170, 0.42f, -178, 0.52f, -95, 0.62f, -90)
            .X(Bone.W, 0.52f, -0.08f, 0.62f, -0.06f)
            .Y(Bone.W, 0.22f, 0.08f, 0.42f, 0.09f, 0.52f, 0.02f)
            .Rot(Bone.O, 0.22f, -130, 0.42f, -135, 0.52f, -60, 0.62f, -55)
            .Rot(Bone.Body, 0.22f, -8, 0.42f, -10, 0.52f, 12, 0.62f, 8)
            .Y(Bone.Root, 0.22f, 0.03f, 0.32f, 0.05f, 0.42f, 0.04f, 0.52f, 0f)
            .Rot(Bone.Head, 0.22f, 10, 0.52f, -8)
            .Lunge(0.52f, -0.05f, 0.62f, -0.05f));

        // ===== 空手：直拳 → 勾拳 → 飞踢 =====
        list.Add(new MoveSpec("Atk_Unarmed_1", "直拳", 0.26f, 0.15f, 0.10f)
            .Rot(Bone.W, 0.05f, 25, 0.10f, -90, 0.16f, -85)
            .X(Bone.W, 0.05f, 0.08f, 0.10f, -0.13f, 0.16f, -0.11f)
            .Rot(Bone.O, 0.05f, -20, 0.10f, 25)
            .Rot(Bone.Body, 0.05f, -5, 0.10f, 10)
            .Lunge(0.10f, -0.04f)
            .Step(0.10f, 15));

        list.Add(new MoveSpec("Atk_Unarmed_2", "勾拳", 0.28f, 0.17f, 0.12f)
            .Rot(Bone.O, 0.06f, 30, 0.12f, -110, 0.18f, -100)
            .X(Bone.O, 0.06f, 0.08f, 0.12f, -0.12f, 0.18f, -0.10f)
            .Y(Bone.O, 0.12f, 0.03f)
            .Rot(Bone.W, 0.06f, -20, 0.12f, 30)
            .Rot(Bone.Body, 0.06f, -6, 0.12f, 12)
            .Lunge(0.12f, -0.05f)
            .Step(0.12f, 20));

        list.Add(new MoveSpec("Atk_Unarmed_3", "飞踢", 0.45f, 0.32f, 0.20f)
            .Y(Bone.Root, 0.10f, 0.06f, 0.20f, 0.04f, 0.32f, 0f)
            .Lunge(0.10f, -0.02f, 0.20f, -0.10f, 0.32f, -0.09f)
            .Rot(Bone.FootR, 0.10f, -30, 0.20f, -80, 0.30f, -60)
            .X(Bone.FootR, 0.20f, -0.10f)
            .Y(Bone.FootR, 0.20f, 0.08f)
            .Rot(Bone.FootL, 0.20f, 20)
            .Rot(Bone.Body, 0.10f, -10, 0.20f, -18, 0.32f, -8)
            .Rot(Bone.W, 0.20f, 30)
            .Rot(Bone.O, 0.20f, 40)
            .Rot(Bone.Head, 0.20f, 8));

        return list;
    }

    // 武器 → 招式（按连段顺序）。"spum:路径" 表示直接用 SPUM 原有片段
    private static readonly Dictionary<WeaponAttackType, string[]> DefaultMapping = new Dictionary<WeaponAttackType, string[]>
    {
        { WeaponAttackType.Sword,   new[] { "Atk_Sword_1", "Atk_Sword_2", "Atk_Sword_3" } },
        { WeaponAttackType.Katana,  new[] { "Atk_Katana_1", "Atk_Katana_2", "Atk_Katana_3", "Atk_Katana_4" } },
        { WeaponAttackType.Dagger,  new[] { "Atk_Dagger_1", "Atk_Dagger_2", "Atk_Dagger_3" } },
        { WeaponAttackType.Spear,   new[] { "Atk_Spear_1", "Atk_Spear_2", "Atk_Spear_3" } },
        { WeaponAttackType.Axe,     new[] { "Atk_Heavy_2", "Atk_Heavy_1", "Atk_Heavy_3" } },
        { WeaponAttackType.Hammer,  new[] { "Atk_Heavy_1", "Atk_Heavy_3" } },
        { WeaponAttackType.Mace,    new[] { "Atk_Heavy_2", "Atk_Heavy_1" } },
        { WeaponAttackType.Bow,     new[] { "Atk_Bow_1", "Atk_Bow_2", "spum:" + SpumBowClip } },
        { WeaponAttackType.Wand,    new[] { "Atk_Wand_1", "Atk_Wand_2", "spum:" + SpumMagicClip } },
        { WeaponAttackType.Other,   new[] { "Atk_Heavy_2", "Atk_Sword_1" } },
        { WeaponAttackType.Unarmed, new[] { "Atk_Unarmed_1", "Atk_Unarmed_2", "Atk_Unarmed_3" } },
    };

    // ---------------- 菜单 ----------------

    [MenuItem("Tools/Unit/生成武器攻击动画")]
    public static void GenerateAll()
    {
        if (!ReadRig(out RestPose rest, out AnimationClip slotClip, out string error))
        {
            EditorUtility.DisplayDialog("生成武器攻击动画", error, "好");
            return;
        }

        EnsureFolder(ClipFolder);

        List<MoveSpec> specs = BuildSpecs();
        var right = new Dictionary<string, AnimationClip>();
        var left = new Dictionary<string, AnimationClip>();
        var byId = new Dictionary<string, MoveSpec>();

        try
        {
            for (int i = 0; i < specs.Count; i++)
            {
                MoveSpec spec = specs[i];
                EditorUtility.DisplayProgressBar("生成武器攻击动画", spec.id, (float)i / specs.Count);
                byId[spec.id] = spec;
                right[spec.id] = WriteClip(spec, rest, false);
                left[spec.id] = WriteClip(spec, rest, true);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.SaveAssets();

        bool setCreated = WriteAnimSet(slotClip, byId, right, left);
        bool prefabChanged = AttachToPrefab();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string msg = $"已生成 {specs.Count} 个招式（右手 + 左手镜像共 {specs.Count * 2} 个片段）→ {ClipFolder}\n" +
                     (setCreated ? $"映射表已写入 {SetPath}\n" : "映射表保持不变（只更新了片段）\n") +
                     (prefabChanged ? "UnitPlayer 预制体已挂上 PlayerAttackAnim\n" : "") +
                     "运行游戏按 J 攻击；选中 UnitRoot 在 Animation 窗口可预览每个片段。";
        Debug.Log("[攻击动画] " + msg.Replace("\n", "  "));
        EditorUtility.DisplayDialog("生成武器攻击动画", msg, "好");
    }

    // ---------------- 静止姿势 ----------------

    private class RestPose
    {
        // path|prop -> 值（prop 用完整属性名，如 localEulerAnglesRaw.z）
        public readonly Dictionary<string, float> values = new Dictionary<string, float>();
        // IDLE 动到的骨骼：每个生成片段都要带上，避免 Write Defaults 把它们拉回预制体默认值
        public readonly HashSet<string> idleRotBones = new HashSet<string>();
        public readonly HashSet<string> idlePosBones = new HashSet<string>();

        public float Get(string path, string prop)
        {
            return values.TryGetValue(path + "|" + prop, out float v) ? v : 0f;
        }
    }

    private static bool ReadRig(out RestPose rest, out AnimationClip slotClip, out string error)
    {
        rest = new RestPose();
        slotClip = null;
        error = null;

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (prefabRoot == null)
        {
            error = "找不到预制体：" + PrefabPath;
            return false;
        }

        try
        {
            Animator animator = prefabRoot.GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                error = "UnitPlayer 预制体上没有带控制器的 Animator";
                return false;
            }

            AnimatorController controller = GetController(animator.runtimeAnimatorController);
            if (controller == null)
            {
                error = "Animator 的控制器不是 AnimatorController：" + animator.runtimeAnimatorController.name;
                return false;
            }

            AnimationClip idle = FindStateClip(controller, "IDLE");
            slotClip = FindStateClip(controller, "ATTACK");
            if (idle == null)
            {
                error = $"控制器「{controller.name}」里找不到 IDLE 状态的片段";
                return false;
            }

            // 1) 先用预制体上的 Transform 填底
            Transform rigRoot = animator.transform;
            foreach (Bone bone in System.Enum.GetValues(typeof(Bone)))
            {
                for (int side = 0; side < 2; side++)
                {
                    string path = BonePath(bone, side == 1);
                    Transform t = rigRoot.Find(path);
                    if (t == null) continue;

                    Vector3 e = t.localEulerAngles;
                    rest.values[path + "|localEulerAnglesRaw.x"] = NormalizeAngle(e.x);
                    rest.values[path + "|localEulerAnglesRaw.y"] = NormalizeAngle(e.y);
                    rest.values[path + "|localEulerAnglesRaw.z"] = NormalizeAngle(e.z);
                    rest.values[path + "|m_LocalPosition.x"] = t.localPosition.x;
                    rest.values[path + "|m_LocalPosition.y"] = t.localPosition.y;
                    rest.values[path + "|m_LocalPosition.z"] = t.localPosition.z;
                }
            }

            // 2) 再用 IDLE 第 0 帧覆盖（动画里的姿势才是玩家平时看到的）
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(idle))
            {
                if (b.type != typeof(Transform)) continue;
                AnimationCurve curve = AnimationUtility.GetEditorCurve(idle, b);
                if (curve == null || curve.length == 0) continue;

                rest.values[b.path + "|" + b.propertyName] = curve.Evaluate(0f);
                if (b.propertyName.StartsWith("localEulerAnglesRaw")) rest.idleRotBones.Add(b.path);
                else if (b.propertyName.StartsWith("m_LocalPosition")) rest.idlePosBones.Add(b.path);
            }

            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static AnimatorController GetController(RuntimeAnimatorController rac)
    {
        if (rac is AnimatorController ac) return ac;
        if (rac is AnimatorOverrideController aoc) return GetController(aoc.runtimeAnimatorController);
        return null;
    }

    private static AnimationClip FindStateClip(AnimatorController controller, string stateName)
    {
        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            AnimationClip clip = FindStateClip(layer.stateMachine, stateName);
            if (clip != null) return clip;
        }
        return null;
    }

    private static AnimationClip FindStateClip(AnimatorStateMachine sm, string stateName)
    {
        foreach (ChildAnimatorState s in sm.states)
        {
            if (s.state != null && s.state.name == stateName && s.state.motion is AnimationClip clip) return clip;
        }
        foreach (ChildAnimatorStateMachine child in sm.stateMachines)
        {
            AnimationClip clip = FindStateClip(child.stateMachine, stateName);
            if (clip != null) return clip;
        }
        return null;
    }

    private static float NormalizeAngle(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        if (a < -180f) a += 360f;
        return a;
    }

    // ---------------- 生成片段 ----------------

    private static AnimationClip WriteClip(MoveSpec spec, RestPose rest, bool leftHand)
    {
        string assetPath = $"{ClipFolder}/{spec.id}{(leftHand ? "_L" : "")}.anim";

        // path -> prop(RotZ/PosX/PosY) -> 增量曲线
        var deltas = new Dictionary<string, Dictionary<string, AnimationCurve>>();
        AnimationCurve aim = null;

        foreach (Track tr in spec.tracks)
        {
            AnimationCurve c = BuildDeltaCurve(tr.tv, spec.length);
            if (tr.prop == "aim")
            {
                aim = c;
                continue;
            }

            string path = BonePath(tr.bone, leftHand);
            if (!deltas.TryGetValue(path, out var props)) deltas[path] = props = new Dictionary<string, AnimationCurve>();
            props[tr.prop] = c;
        }

        // Aim：武器挂点 = 静止角度 + 朝向增量 − 手臂转动增量（手臂怎么转，武器都保持想要的朝向）
        if (aim != null)
        {
            string armPath = BonePath(Bone.W, leftHand);
            string wpPath = BonePath(Bone.WP, leftHand);
            AnimationCurve arm = deltas.TryGetValue(armPath, out var armProps) && armProps.TryGetValue(RotZ, out var ac) ? ac : null;

            var times = new SortedSet<float>();
            foreach (Keyframe k in aim.keys) times.Add(k.time);
            if (arm != null) foreach (Keyframe k in arm.keys) times.Add(k.time);

            var tv = new List<float>();
            foreach (float t in times)
            {
                tv.Add(t);
                tv.Add(aim.Evaluate(t) - (arm != null ? arm.Evaluate(t) : 0f));
            }

            if (!deltas.TryGetValue(wpPath, out var wpProps)) deltas[wpPath] = wpProps = new Dictionary<string, AnimationCurve>();
            wpProps[RotZ] = BuildDeltaCurve(tv.ToArray(), spec.length);
        }

        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
        bool isNew = clip == null;
        if (isNew) clip = new AnimationClip();
        else clip.ClearCurves();

        clip.name = Path.GetFileNameWithoutExtension(assetPath);
        clip.frameRate = 60f;

        // 要写的骨骼 = 招式动到的 + IDLE 动到的（后者保持静止姿势）
        var rotPaths = new HashSet<string>(rest.idleRotBones);
        var posPaths = new HashSet<string>(rest.idlePosBones);
        foreach (var kv in deltas)
        {
            if (kv.Value.ContainsKey(RotZ)) rotPaths.Add(kv.Key);
            if (kv.Value.ContainsKey(PosX) || kv.Value.ContainsKey(PosY)) posPaths.Add(kv.Key);
        }

        foreach (string path in rotPaths)
        {
            deltas.TryGetValue(path, out var props);
            SetCurve(clip, path, "localEulerAnglesRaw.x", Flat(rest.Get(path, "localEulerAnglesRaw.x"), spec.length));
            SetCurve(clip, path, "localEulerAnglesRaw.y", Flat(rest.Get(path, "localEulerAnglesRaw.y"), spec.length));
            SetCurve(clip, path, "localEulerAnglesRaw.z", Absolute(props, RotZ, rest.Get(path, "localEulerAnglesRaw.z"), spec.length));
        }

        foreach (string path in posPaths)
        {
            deltas.TryGetValue(path, out var props);
            SetCurve(clip, path, "m_LocalPosition.x", Absolute(props, PosX, rest.Get(path, "m_LocalPosition.x"), spec.length));
            SetCurve(clip, path, "m_LocalPosition.y", Absolute(props, PosY, rest.Get(path, "m_LocalPosition.y"), spec.length));
            SetCurve(clip, path, "m_LocalPosition.z", Flat(rest.Get(path, "m_LocalPosition.z"), spec.length));
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.stopTime = spec.length;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        if (isNew) AssetDatabase.CreateAsset(clip, assetPath);
        else EditorUtility.SetDirty(clip);

        return clip;
    }

    /// <summary>t,v 成对的增量关键帧 → 曲线；自动补上首尾的 0（从静止姿势出发、回到静止姿势）</summary>
    private static AnimationCurve BuildDeltaCurve(float[] tv, float length)
    {
        var keys = new SortedDictionary<float, float>();
        for (int i = 0; i + 1 < tv.Length; i += 2)
        {
            float t = Mathf.Clamp(tv[i], 0f, length);
            keys[Mathf.Round(t * 60f) / 60f] = tv[i + 1];   // 对齐到帧
        }
        if (!keys.ContainsKey(0f)) keys[0f] = 0f;
        float end = Mathf.Round(length * 60f) / 60f;
        if (!keys.ContainsKey(end)) keys[end] = 0f;

        var curve = new AnimationCurve();
        foreach (var kv in keys) curve.AddKey(new Keyframe(kv.Key, kv.Value));
        SmoothTangents(curve);
        return curve;
    }

    private static AnimationCurve Absolute(Dictionary<string, AnimationCurve> props, string prop, float restValue, float length)
    {
        if (props == null || !props.TryGetValue(prop, out AnimationCurve delta)) return Flat(restValue, length);

        Keyframe[] keys = delta.keys;
        for (int i = 0; i < keys.Length; i++) keys[i].value += restValue;
        var curve = new AnimationCurve(keys);
        SmoothTangents(curve);
        return curve;
    }

    private static AnimationCurve Flat(float value, float length)
    {
        var curve = new AnimationCurve(new Keyframe(0f, value), new Keyframe(Mathf.Round(length * 60f) / 60f, value));
        SmoothTangents(curve);
        return curve;
    }

    private static void SmoothTangents(AnimationCurve curve)
    {
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
        }
    }

    private static void SetCurve(AnimationClip clip, string path, string prop, AnimationCurve curve)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), prop), curve);
    }

    // ---------------- 映射表 ----------------

    /// <returns>是否写入了映射（新建或用户选择覆盖）</returns>
    private static bool WriteAnimSet(AnimationClip slotClip, Dictionary<string, MoveSpec> specs,
                                     Dictionary<string, AnimationClip> right, Dictionary<string, AnimationClip> left)
    {
        EnsureFolder(Path.GetDirectoryName(SetPath).Replace('\\', '/'));

        PlayerAttackAnimSet set = AssetDatabase.LoadAssetAtPath<PlayerAttackAnimSet>(SetPath);
        bool isNew = set == null;

        if (!isNew)
        {
            bool overwrite = EditorUtility.DisplayDialog("生成武器攻击动画",
                "映射表已存在：" + SetPath + "\n要用默认的「武器 → 招式」配置覆盖吗？\n（选「保留」只更新动画片段、补上新武器，你在映射表里的改动不会丢）",
                "覆盖", "保留");
            if (!overwrite)
            {
                if (slotClip != null && set.attackSlotClip == null) set.attackSlotClip = slotClip;

                // 保留用户配置，只补上映射表里还没有的武器类型（比如新加的武士刀）
                int added = 0;
                foreach (var kv in DefaultMapping)
                {
                    if (set.entries.Exists(e => e != null && e.type == kv.Key)) continue;
                    set.entries.Add(MakeEntry(kv.Key, kv.Value, specs, right, left));
                    added++;
                }
                if (added > 0) Debug.Log($"[攻击动画] 映射表补上了 {added} 种新武器的招式");

                EditorUtility.SetDirty(set);
                return false;
            }
        }
        else
        {
            set = ScriptableObject.CreateInstance<PlayerAttackAnimSet>();
        }

        if (slotClip != null)
        {
            set.attackSlotClip = slotClip;
            set.attackSlotClipName = slotClip.name;
        }

        set.entries = new List<WeaponAttackEntry>();
        foreach (var kv in DefaultMapping) set.entries.Add(MakeEntry(kv.Key, kv.Value, specs, right, left));

        if (isNew) AssetDatabase.CreateAsset(set, SetPath);
        else EditorUtility.SetDirty(set);
        return true;
    }

    private static WeaponAttackEntry MakeEntry(WeaponAttackType type, string[] ids, Dictionary<string, MoveSpec> specs,
                                               Dictionary<string, AnimationClip> right, Dictionary<string, AnimationClip> left)
    {
        var entry = new WeaponAttackEntry { type = type };
        foreach (string id in ids)
        {
            AttackMove move = MakeMove(id, specs, right, left);
            if (move != null) entry.moves.Add(move);
        }
        return entry;
    }

    private static AttackMove MakeMove(string id, Dictionary<string, MoveSpec> specs,
                                       Dictionary<string, AnimationClip> right, Dictionary<string, AnimationClip> left)
    {
        if (id.StartsWith("spum:"))
        {
            string path = id.Substring(5);
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                Debug.LogWarning("[攻击动画] 找不到 SPUM 片段，已跳过：" + path);
                return null;
            }
            return new AttackMove
            {
                displayName = clip.name,
                clip = clip,
                hitTimes = new List<float> { 0.6f },
                comboOpen = 0.75f
            };
        }

        if (!specs.TryGetValue(id, out MoveSpec spec)) return null;

        var hits = new List<float>();
        foreach (float h in spec.hits) hits.Add(Mathf.Round(h / spec.length * 100f) / 100f);

        return new AttackMove
        {
            displayName = spec.display,
            clip = right[id],
            clipLeftHand = left[id],
            hitTimes = hits,
            comboOpen = Mathf.Round(spec.comboOpen / spec.length * 100f) / 100f
        };
    }

    // ---------------- 预制体 ----------------

    private static bool AttachToPrefab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null) return false;

        try
        {
            PlayerMoveCS move = root.GetComponentInChildren<PlayerMoveCS>(true);
            GameObject host = move != null ? move.gameObject : root;
            if (host.GetComponent<PlayerAttackAnim>() != null) return false;

            PlayerAttackAnim anim = host.AddComponent<PlayerAttackAnim>();
            anim.animSet = AssetDatabase.LoadAssetAtPath<PlayerAttackAnimSet>(SetPath);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}
#endif
