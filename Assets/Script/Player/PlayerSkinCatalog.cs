using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家皮肤列表：把多个 PlayerSkin 预制体登记在这里，供玩家选择。
/// 默认放在 Resources/PlayerSkinCatalog.asset，运行时会自动加载。
/// </summary>
[CreateAssetMenu(fileName = "PlayerSkinCatalog", menuName = "Rouglike/玩家皮肤列表")]
public class PlayerSkinCatalog : ScriptableObject
{
    public const string ResourcePath = "PlayerSkinCatalog";

    [Tooltip("所有可选皮肤（拖 PlayerSkin 预制体，或拖预制体上的 PlayerSkin 组件）")]
    public List<PlayerSkin> skins = new List<PlayerSkin>();

    public int Count
    {
        get { return skins != null ? skins.Count : 0; }
    }

    /// <summary>从 Resources 自动加载皮肤列表</summary>
    public static PlayerSkinCatalog Load()
    {
        return Resources.Load<PlayerSkinCatalog>(ResourcePath);
    }

    public PlayerSkin Get(int index)
    {
        if (skins == null || index < 0 || index >= skins.Count) return null;
        return skins[index];
    }

    /// <summary>按 skinId 查找；找不到再按显示名兜底</summary>
    public PlayerSkin Find(string skinId)
    {
        if (string.IsNullOrEmpty(skinId) || skins == null) return null;

        for (int i = 0; i < skins.Count; i++)
        {
            if (skins[i] != null && skins[i].skinId == skinId) return skins[i];
        }

        for (int i = 0; i < skins.Count; i++)
        {
            if (skins[i] != null && skins[i].displayName == skinId) return skins[i];
        }

        return null;
    }

    public List<PlayerSkin> GetAll()
    {
        List<PlayerSkin> list = new List<PlayerSkin>();
        if (skins == null) return list;

        for (int i = 0; i < skins.Count; i++)
        {
            if (skins[i] != null) list.Add(skins[i]);
        }
        return list;
    }
}
