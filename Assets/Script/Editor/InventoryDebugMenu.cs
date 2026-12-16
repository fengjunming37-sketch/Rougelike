using UnityEditor;
using UnityEngine;

/// <summary>背包调试：运行时把装备表里的装备各加 1 件到当前存档（已经有的跳过）</summary>
public static class InventoryDebugMenu
{
    const string MenuPath = "Tools/Unit/背包：获得全部装备（调试）";

    [MenuItem(MenuPath)]
    static void AddAll()
    {
        EquipmentTable table = EquipmentTable.Instance;
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (table == null || data == null || data.playerSaveDataNow == null ||
            string.IsNullOrEmpty(data.playerSaveDataNow.saveFileName))
        {
            Debug.LogWarning("背包调试：没有装备表或当前存档，请从 StartScene 选一个存档进入游戏后再用");
            return;
        }

        int added = 0;
        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            // 没设装备位的是占位条目，面板里也不会出现
            if (item == null || item.slot == UnitNodeType.None || PlayerInventory.Has(item.id)) continue;
            if (PlayerInventory.Add(item.id, 1, false)) added++;
        }

        if (added > 0) data.SavePlayDataNow();
        Debug.Log("背包调试：获得 " + added + " 件装备");
    }

    [MenuItem(MenuPath, true)]
    static bool CanAddAll()
    {
        return Application.isPlaying;
    }
}
