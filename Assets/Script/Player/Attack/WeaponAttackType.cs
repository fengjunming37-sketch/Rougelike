using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 攻击动画用的武器大类：决定 PlayerAttackAnim 播哪一组攻击动作。
/// 与部件表（UnitPartTable）里的 Weapons/xxx 分类一一对应，Others 归到「其他」。
/// </summary>
public enum WeaponAttackType
{
    [InspectorName("空手")] Unarmed = 0,
    [InspectorName("剑")] Sword,
    [InspectorName("斧")] Axe,
    [InspectorName("弓")] Bow,
    [InspectorName("矛")] Spear,
    [InspectorName("法杖")] Wand,
    [InspectorName("锤")] Hammer,
    [InspectorName("匕首")] Dagger,
    [InspectorName("钉锤")] Mace,
    [InspectorName("其他")] Other,
    [InspectorName("武士刀")] Katana,     // 部件表里归在 Weapons/Sword，按名字里的 katana 区分
}

public static class WeaponAttackTypeUtil
{
    // Sprite 名 -> 部件表分类（只收 Weapons/ 下的条目），第一次用时构建
    private static Dictionary<string, string> categoryBySpriteName;

    /// <summary>部件表分类 → 武器大类；盾牌 / 非武器分类返回 false</summary>
    public static bool TryFromCategory(string category, out WeaponAttackType type)
    {
        type = WeaponAttackType.Other;
        switch (category)
        {
            case "Weapons/Sword": type = WeaponAttackType.Sword; return true;
            case "Weapons/Axe": type = WeaponAttackType.Axe; return true;
            case "Weapons/Bow": type = WeaponAttackType.Bow; return true;
            case "Weapons/Spear": type = WeaponAttackType.Spear; return true;
            case "Weapons/Wand": type = WeaponAttackType.Wand; return true;
            case "Weapons/Hammer": type = WeaponAttackType.Hammer; return true;
            case "Weapons/Dagger": type = WeaponAttackType.Dagger; return true;
            case "Weapons/Mace": type = WeaponAttackType.Mace; return true;
            case "Weapons/Others": type = WeaponAttackType.Other; return true;
            default: return false;   // Weapons/Shield 等不算武器
        }
    }

    /// <summary>
    /// 根据武器节点上的 Sprite 判断武器大类。
    /// 先查部件表（按 Sprite 名），查不到再按名字关键字猜。
    /// Sprite 为空或是盾牌时返回 false（该手没拿武器）。
    /// </summary>
    public static bool TryFromSprite(Sprite sprite, out WeaponAttackType type)
    {
        type = WeaponAttackType.Unarmed;
        if (sprite == null) return false;

        string spriteName = sprite.name;

        // 武士刀在部件表里属于剑类，按名字单独区分出来用专属刀法
        if (IsKatanaName(spriteName))
        {
            type = WeaponAttackType.Katana;
            return true;
        }

        BuildIndex();
        if (categoryBySpriteName.TryGetValue(spriteName, out string category))
        {
            // Different careers can have identically numbered swords.
            if (category == "Weapons/Sword" && UnitPartTable.Instance?.FindBySprite(sprite)?.pack == "Samurai")
            {
                type = WeaponAttackType.Katana;
                return true;
            }
            return TryFromCategory(category, out type);
        }

        return TryGuessFromName(spriteName, out type);
    }

    /// <summary>按名字关键字猜武器大类（部件表里没有的 Sprite 用）</summary>
    public static bool TryGuessFromName(string spriteName, out WeaponAttackType type)
    {
        type = WeaponAttackType.Other;
        if (string.IsNullOrEmpty(spriteName)) return false;

        string n = spriteName.ToLowerInvariant();
        if (n.Contains("shield")) return false;

        if (IsKatanaName(n)) type = WeaponAttackType.Katana;
        else if (n.Contains("bow")) type = WeaponAttackType.Bow;
        else if (n.Contains("spear") || n.Contains("lance") || n.Contains("pike")) type = WeaponAttackType.Spear;
        else if (n.Contains("wand") || n.Contains("staff") || n.Contains("rod")) type = WeaponAttackType.Wand;
        else if (n.Contains("hammer")) type = WeaponAttackType.Hammer;
        else if (n.Contains("mace") || n.Contains("club")) type = WeaponAttackType.Mace;
        else if (n.Contains("axe")) type = WeaponAttackType.Axe;
        else if (n.Contains("dagger") || n.Contains("knife")) type = WeaponAttackType.Dagger;
        else if (n.Contains("sword") || n.Contains("blade")) type = WeaponAttackType.Sword;
        else type = WeaponAttackType.Other;   // 武器节点上有图但认不出：按「其他」处理

        return true;
    }

    /// <summary>名字里带 katana / 太刀 / 武士刀 的算武士刀</summary>
    public static bool IsKatanaName(string spriteName)
    {
        if (string.IsNullOrEmpty(spriteName)) return false;
        string n = spriteName.ToLowerInvariant();
        return n.Contains("katana") || n.Contains("tachi") || n.Contains("太刀") || n.Contains("武士刀");
    }

    /// <summary>部件表重新生成后调用，丢掉旧索引</summary>
    public static void ClearCache()
    {
        categoryBySpriteName = null;
    }

    private static void BuildIndex()
    {
        if (categoryBySpriteName != null) return;
        categoryBySpriteName = new Dictionary<string, string>();

        UnitPartTable table = UnitPartTable.Instance;
        if (table == null || table.entries == null) return;

        for (int i = 0; i < table.entries.Count; i++)
        {
            UnitPartTable.Entry e = table.entries[i];
            if (e == null || string.IsNullOrEmpty(e.name) || string.IsNullOrEmpty(e.category)) continue;
            if (!e.category.StartsWith("Weapons/")) continue;
            if (!categoryBySpriteName.ContainsKey(e.name)) categoryBySpriteName.Add(e.name, e.category);
        }
    }

    /// <summary>中文名（UI / 日志用）</summary>
    public static string GetDisplayName(WeaponAttackType type)
    {
        switch (type)
        {
            case WeaponAttackType.Unarmed: return "空手";
            case WeaponAttackType.Sword: return "剑";
            case WeaponAttackType.Axe: return "斧";
            case WeaponAttackType.Bow: return "弓";
            case WeaponAttackType.Spear: return "矛";
            case WeaponAttackType.Wand: return "法杖";
            case WeaponAttackType.Hammer: return "锤";
            case WeaponAttackType.Dagger: return "匕首";
            case WeaponAttackType.Mace: return "钉锤";
            case WeaponAttackType.Katana: return "武士刀";
            default: return "其他";
        }
    }
}
