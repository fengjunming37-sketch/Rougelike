using UnityEngine;

/// <summary>
/// Unit 节点类型：决定 Spriteview 里显示哪一类可替换部件。
/// 与 Resources/UnitParts 下的分类目录对应。
/// </summary>
public enum UnitNodeType
{
    [InspectorName("未指定")] None = 0,
    [InspectorName("身体")] Body,
    [InspectorName("头发")] Hair,
    [InspectorName("眼睛")] Eyes,
    [InspectorName("面部毛发")] FaceHair,
    [InspectorName("衣服")] Cloth,
    [InspectorName("裤子")] Pant,
    [InspectorName("头盔")] Helmet,
    [InspectorName("护甲")] Armor,
    [InspectorName("背部")] Back,
    [InspectorName("武器")] Weapon,
    [InspectorName("盾牌")] Shield,
    [InspectorName("坐骑")] Mount,
    [InspectorName("左袖套")] SleeveLeft,
    [InspectorName("右袖套")] SleeveRight,
    [InspectorName("左鞋")] ShoeLeft,
    [InspectorName("右鞋")] ShoeRight,
    [InspectorName("饰品")] Accessory,
    [InspectorName("左肩甲")] ShoulderLeft,
    [InspectorName("右肩甲")] ShoulderRight,
}

public static class UnitNodeTypeUtil
{
    private static readonly string[] WeaponCategories =
    {
        "Weapons/Sword", "Weapons/Axe", "Weapons/Bow", "Weapons/Spear",
        "Weapons/Wand", "Weapons/Hammer", "Weapons/Dagger", "Weapons/Mace", "Weapons/Others"
    };

    /// <summary>
    /// 取该节点类型对应的部件表分类。
    /// 返回空数组表示"不限制"（显示全部部件）。
    /// </summary>
    public static string[] GetPartCategories(UnitNodeType type)
    {
        switch (type)
        {
            case UnitNodeType.Body: return new[] { "Body" };
            case UnitNodeType.Hair: return new[] { "Hair" };
            case UnitNodeType.Eyes: return new[] { "Eyes" };
            case UnitNodeType.FaceHair: return new[] { "FaceHair" };
            case UnitNodeType.Cloth: return new[] { "Cloth" };
            case UnitNodeType.Pant: return new[] { "Pant" };
            case UnitNodeType.Helmet: return new[] { "Helmet" };
            case UnitNodeType.Armor:
            case UnitNodeType.ShoulderLeft:
            case UnitNodeType.ShoulderRight: return new[] { "Armor" };
            case UnitNodeType.Back: return new[] { "Back" };
            case UnitNodeType.Weapon: return WeaponCategories;
            case UnitNodeType.Shield: return new[] { "Weapons/Shield" };
            case UnitNodeType.Mount: return new[] { "Mount/Body" };
            case UnitNodeType.SleeveLeft:
            case UnitNodeType.SleeveRight: return new[] { "Cloth", "Armor" };
            case UnitNodeType.ShoeLeft:
            case UnitNodeType.ShoeRight: return new[] { "Pant" };
            case UnitNodeType.Accessory: return new string[0];   // 饰品不占外观节点
            default: return new string[0];
        }
    }

    /// <summary>
    /// 分类内部再按 Sprite 名筛选（袖套 / 鞋子这类需要分左右的部件）。
    /// 其它类型直接返回 true。
    /// </summary>
    public static bool MatchesName(UnitNodeType type, string spriteName)
    {
        bool needSide = type == UnitNodeType.SleeveLeft || type == UnitNodeType.SleeveRight ||
                        type == UnitNodeType.ShoeLeft || type == UnitNodeType.ShoeRight;

        if (string.IsNullOrEmpty(spriteName)) return !needSide;

        string n = spriteName.ToLowerInvariant();

        switch (type)
        {
            case UnitNodeType.SleeveLeft:
                return n.Contains("left");
            case UnitNodeType.SleeveRight:
                return n.Contains("right");
            case UnitNodeType.ShoeLeft:
                // 有左右之分的鞋只留左边；不分左右的整双鞋两边都显示
                return IsShoe(n) && !n.Contains("right");
            case UnitNodeType.ShoeRight:
                return IsShoe(n) && !n.Contains("left");
            default:
                return true;
        }
    }

    private static bool IsShoe(string n)
    {
        return n.Contains("foot") || n.Contains("shoe") || n.Contains("boot");
    }

    /// <summary>按节点物体名粗略猜类型（给检查器"自动识别类型"用）</summary>
    public static UnitNodeType GuessFromName(string nodeName)
    {
        if (string.IsNullOrEmpty(nodeName)) return UnitNodeType.None;

        string n = nodeName.ToLowerInvariant();

        // 左右判断：袖套 / 鞋子
        bool isLeft = n.Contains("left") || n.Contains("l_cloth") || n.Contains("lcloth") ||
                      n.Contains("l_sleeve") || n.Contains("lsleeve") ||
                      n.Contains("l_foot") || n.Contains("lfoot") ||
                      n.Contains("l_shoe") || n.Contains("lshoe");
        bool isRight = n.Contains("right") || n.Contains("r_cloth") || n.Contains("rcloth") ||
                       n.Contains("r_sleeve") || n.Contains("rsleeve") ||
                       n.Contains("r_foot") || n.Contains("rfoot") ||
                       n.Contains("r_shoe") || n.Contains("rshoe");

        // 鞋子：Foot_ / Shoe / Boot 节点
        if (n.Contains("foot") || n.Contains("shoe") || n.Contains("boot"))
        {
            if (isLeft) return UnitNodeType.ShoeLeft;
            if (isRight) return UnitNodeType.ShoeRight;
            return UnitNodeType.None;
        }

        // 袖套：优先于普通 Cloth 判断
        if (isLeft && (n.Contains("cloth") || n.Contains("sleeve"))) return UnitNodeType.SleeveLeft;
        if (isRight && (n.Contains("cloth") || n.Contains("sleeve"))) return UnitNodeType.SleeveRight;

        if (n.Contains("hair")) return UnitNodeType.Hair;
        if (n.Contains("eye")) return UnitNodeType.Eyes;
        if (n.Contains("facehair") || n.Contains("mustache") || n.Contains("beard") || n.Contains("mouse"))
            return UnitNodeType.FaceHair;
        if (n.Contains("helmet")) return UnitNodeType.Helmet;
        if (n.Contains("armor")) return UnitNodeType.Armor;
        if (n.Contains("cloth")) return UnitNodeType.Cloth;
        if (n.Contains("pant")) return UnitNodeType.Pant;
        if (n.Contains("shield")) return UnitNodeType.Shield;
        if (n.Contains("weapon") || n.Contains("sword") || n.Contains("axe") || n.Contains("bow") ||
            n.Contains("wand") || n.Contains("spear") || n.Contains("hammer") ||
            n.Contains("dagger") || n.Contains("mace"))
            return UnitNodeType.Weapon;
        if (n.Contains("back")) return UnitNodeType.Back;
        if (n.Contains("horse") || n.Contains("mount")) return UnitNodeType.Mount;
        if (n.Contains("body") || n.Contains("head") || n.Contains("arm") || n.Contains("foot") ||
            n.Contains("leg") || n.Contains("skin"))
            return UnitNodeType.Body;

        return UnitNodeType.None;
    }

    /// <summary>类型对应的中文名（UI 显示用）</summary>
    public static string GetDisplayName(UnitNodeType type)
    {
        switch (type)
        {
            case UnitNodeType.Body: return "身体";
            case UnitNodeType.Hair: return "头发";
            case UnitNodeType.Eyes: return "眼睛";
            case UnitNodeType.FaceHair: return "面部毛发";
            case UnitNodeType.Cloth: return "衣服";
            case UnitNodeType.Pant: return "裤子";
            case UnitNodeType.Helmet: return "头盔";
            case UnitNodeType.Armor: return "护甲";
            case UnitNodeType.Back: return "背部";
            case UnitNodeType.Weapon: return "武器";
            case UnitNodeType.Shield: return "盾牌";
            case UnitNodeType.Mount: return "坐骑";
            case UnitNodeType.SleeveLeft: return "左袖套";
            case UnitNodeType.SleeveRight: return "右袖套";
            case UnitNodeType.ShoeLeft: return "左鞋";
            case UnitNodeType.ShoeRight: return "右鞋";
            case UnitNodeType.Accessory: return "饰品";
            case UnitNodeType.ShoulderLeft: return "左肩甲";
            case UnitNodeType.ShoulderRight: return "右肩甲";
            default: return "未指定";
        }
    }
}
