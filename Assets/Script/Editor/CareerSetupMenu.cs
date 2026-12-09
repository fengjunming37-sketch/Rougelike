#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools/Unit/职业：生成职业预制体
///   1. 在 Assets/Resources/Careers/ 下为五个职业各生成一个预制体（Warrior / Mage / Ranger / Samurai / Summoner），
///      已存在的跳过，不覆盖你的配置
///   2. 玩家预制体上如果还直接挂着职业组件（旧做法），把它们的配置原样迁移到对应预制体，然后从玩家身上移除
///   3. 确保玩家预制体上有 PlayerCareer
/// 没有旧配置可迁移时填默认武器：战士 = 玩家原来的武器和盾，武士 = 武士刀，游侠 = 弓，法师 / 召唤师 = 法杖。
/// 动画控制器默认留空（沿用 SPUMController），做好后打开对应职业预制体拖进去即可。
/// </summary>
public static class CareerSetupMenu
{
    private const string PlayerPrefabPath = "Assets/Prefabs/UnitPlayer/UnitPlayer.prefab";
    private const string CareerFolder = "Assets/Resources/" + PlayerCareer.DefaultFolder;
    private const string WeaponRoot = "Assets/Resources/UnitParts/Weapons/";

    [MenuItem("Tools/Unit/职业：生成职业预制体")]
    public static void Setup()
    {
        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        if (player == null)
        {
            EditorUtility.DisplayDialog("职业预制体", "找不到玩家预制体：" + PlayerPrefabPath, "好");
            return;
        }

        var log = new List<string>();
        try
        {
            EnsureFolder(CareerFolder);

            PlayerMoveCS move = player.GetComponentInChildren<PlayerMoveCS>(true);
            GameObject host = move != null ? move.gameObject : player;

            Sprite currentRight = FindSprite(player.transform, "R_Weapon");
            Sprite currentLeftShield = FindSprite(player.transform, "L_Shield");
            Sprite currentRightShield = FindSprite(player.transform, "R_Shield");

            Make<WarriorCareer>(host, CareerType.Warrior, "持剑持盾的近战职业", log, c =>
            {
                c.weapons.rightWeapon = currentRight != null ? currentRight : Load("Sword/PaladinSet/Weapons_Sword_03.png");
                c.weapons.leftShield = currentLeftShield != null ? currentLeftShield : Load("Shield/PaladinSet/Shield_04.png");
                c.weapons.rightShield = currentRightShield;
            });
            Make<SamuraiCareer>(host, CareerType.Samurai, "使用武士刀，拔刀斩与居合", log, c =>
                c.weapons.rightWeapon = Load("Sword/Katana/Katana_1.png"));
            Make<RangerCareer>(host, CareerType.Ranger, "使用弓箭的远程职业", log, c =>
                c.weapons.rightWeapon = Load("Bow/Legacy/Bow_1.png"));
            Make<MageCareer>(host, CareerType.Mage, "使用法杖施放法术", log, c =>
                c.weapons.rightWeapon = Load("Wand/RetroHeroes/Weapon_Sorceress.png"));
            Make<SummonerCareer>(host, CareerType.Summoner, "召唤随从作战", log, c =>
                c.weapons.rightWeapon = Load("Wand/Undead/Undead_Weapon_09.png"));

            // 旧做法留下的职业组件：配置已迁移，从玩家身上移除
            bool playerChanged = false;
            foreach (CareerBase legacy in host.GetComponents<CareerBase>())
            {
                log.Add($"从玩家预制体移除旧组件 {legacy.GetType().Name}");
                UnityEngine.Object.DestroyImmediate(legacy, true);
                playerChanged = true;
            }

            if (host.GetComponent<PlayerCareer>() == null)
            {
                host.AddComponent<PlayerCareer>();
                log.Add("玩家预制体挂上 PlayerCareer");
                playerChanged = true;
            }

            if (playerChanged) PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(player);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string msg = log.Count > 0 ? string.Join("\n", log) : "职业预制体都已存在，没有改动。";
        msg += $"\n\n职业预制体在 {CareerFolder}/，做好各职业的动画控制器后打开对应预制体拖进去。";
        Debug.Log("[职业] " + msg.Replace("\n", "  "));
        EditorUtility.DisplayDialog("职业预制体", msg, "好");
    }

    /// <summary>生成一个职业预制体：有旧组件就照抄它的配置，否则填默认值</summary>
    private static void Make<T>(GameObject playerHost, CareerType type, string description, List<string> log, Action<T> fillDefaults)
        where T : CareerBase
    {
        string path = $"{CareerFolder}/{type}.prefab";
        T legacy = playerHost.GetComponent<T>();

        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
        {
            if (legacy != null) log.Add($"{type}.prefab 已存在，保留预制体上的配置（玩家身上的旧 {typeof(T).Name} 配置未迁移）");
            return;
        }

        var go = new GameObject(type.ToString());
        try
        {
            T career = go.AddComponent<T>();
            if (legacy != null)
            {
                EditorUtility.CopySerialized(legacy, career);
                career.enabled = true;
                log.Add($"生成 {type}.prefab（迁移了玩家身上 {typeof(T).Name} 的配置）");
            }
            else
            {
                career.careerType = type;
                career.displayName = CareerTypeUtil.GetDisplayName(type);
                career.description = description;
                career.weapons = new CareerWeaponLoadout();
                fillDefaults(career);
                log.Add($"生成 {type}.prefab（默认配置）");
            }
            career.careerType = type;   // 文件名和职业类型必须一致

            PrefabUtility.SaveAsPrefabAsset(go, path);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static Sprite Load(string relative)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(WeaponRoot + relative);
        if (sprite == null) Debug.LogWarning("[职业] 找不到默认武器：" + WeaponRoot + relative);
        return sprite;
    }

    private static Sprite FindSprite(Transform root, string childName)
    {
        if (root.name == childName)
        {
            SpriteRenderer sr = root.GetComponent<SpriteRenderer>();
            return sr != null ? sr.sprite : null;
        }
        for (int i = 0; i < root.childCount; i++)
        {
            Sprite s = FindSprite(root.GetChild(i), childName);
            if (s != null) return s;
        }
        return null;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
    }
}
#endif
