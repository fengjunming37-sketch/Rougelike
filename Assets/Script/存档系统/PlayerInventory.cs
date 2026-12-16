using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家背包：当前存档里拥有的装备（PlayerSaveData.inventory，装备 ID + 数量）。
///
/// 同 ID 的装备之间没有区别，所以只记数量。
/// 穿着的装备仍然算在背包数量里（穿上不扣、脱下不加），因此穿着的装备至少要留 1 件。
/// 增删都走这里，不要直接改 inventory 列表。
/// </summary>
public static class PlayerInventory
{
    /// <summary>背包内容变化后触发（装备 ID, 变化后的数量）</summary>
    public static event Action<int, int> OnChanged;

    /// <summary>拥有几件</summary>
    public static int GetCount(int itemId)
    {
        ItemCountData entry = Find(GetSave(), itemId);
        return entry != null ? entry.count : 0;
    }

    /// <summary>有没有这件装备</summary>
    public static bool Has(int itemId)
    {
        return GetCount(itemId) > 0;
    }

    /// <summary>放进背包（save = 同时写盘；一次加很多时传 false，最后再存一次）</summary>
    public static bool Add(int itemId, int count = 1, bool save = true)
    {
        if (count <= 0) return false;

        PlayerSaveData data = GetSave();
        if (data == null)
        {
            Debug.LogWarning("PlayerInventory : 还没有存档数据，装备 " + itemId + " 没有放进背包");
            return false;
        }

        EquipmentTable table = EquipmentTable.Instance;
        if (table == null || table.Get(itemId) == null)
        {
            Debug.LogWarning("PlayerInventory : 装备表里没有 ID " + itemId);
            return false;
        }

        ItemCountData entry = Find(data, itemId);
        if (entry == null)
        {
            entry = new ItemCountData { id = itemId };
            data.inventory.Add(entry);
        }
        entry.count += count;

        Commit(itemId, entry.count, save);
        return true;
    }

    /// <summary>从背包拿走（出售 / 分解）；数量不够，或会把正穿着的那件拿走时返回 false 且不改动</summary>
    public static bool Remove(int itemId, int count = 1, bool save = true)
    {
        if (count <= 0) return false;

        PlayerSaveData data = GetSave();
        ItemCountData entry = Find(data, itemId);
        if (entry == null) return false;

        int keep = data.character.equippedItems.Contains(itemId) ? 1 : 0;
        if (entry.count - count < keep) return false;

        entry.count -= count;
        if (entry.count == 0) data.inventory.Remove(entry);

        Commit(itemId, entry.count, save);
        return true;
    }

    // ---------------- 内部 ----------------

    static void Commit(int itemId, int count, bool save)
    {
        if (save) PlayerDataCS.playerDataNow.SavePlayDataNow();
        OnChanged?.Invoke(itemId, count);
    }

    static ItemCountData Find(PlayerSaveData data, int itemId)
    {
        if (data == null) return null;

        List<ItemCountData> list = data.inventory;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].id == itemId) return list[i];
        }
        return null;
    }

    static PlayerSaveData GetSave()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return null;

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        return data.playerSaveDataNow;
    }
}
