using UnityEngine;

/// <summary>
/// 职业类型。数值顺序和卡牌的 CardType 保持一致（Mage=0 … Ranger=4），可以直接互转。
/// </summary>
public enum CareerType
{
    [InspectorName("法师")] Mage = 0,
    [InspectorName("召唤师")] Summoner = 1,
    [InspectorName("战士")] Warrior = 2,
    [InspectorName("武士")] Samurai = 3,
    [InspectorName("游侠")] Ranger = 4,
}

public static class CareerTypeUtil
{
    /// <summary>职业 → 卡牌职业类型（用于筛选该职业的卡池）</summary>
    public static CardType ToCardType(this CareerType type)
    {
        return (CardType)(int)type;
    }

    /// <summary>卡牌职业类型 → 职业</summary>
    public static CareerType FromCardType(CardType type)
    {
        return (CareerType)(int)type;
    }

    public static string GetDisplayName(CareerType type)
    {
        switch (type)
        {
            case CareerType.Mage: return "法师";
            case CareerType.Summoner: return "召唤师";
            case CareerType.Warrior: return "战士";
            case CareerType.Samurai: return "武士";
            case CareerType.Ranger: return "游侠";
            default: return type.ToString();
        }
    }
}
