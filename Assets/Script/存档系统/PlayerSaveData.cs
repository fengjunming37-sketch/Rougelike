using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// 玩家存档（一个存档 = persistentDataPath 下的一个 json 文件）。
///
/// 结构（version 3）：
///   存档信息   PlayerName / lastLoginTime / saveFileName / isFirstEnterGame
///   账号资产   gold / cards / inventory（背包：拥有的装备 ID + 数量）
///   角色       character { careerId 所选职业, skinId 皮肤, equipment[] 各节点的外观, equippedItems[] 穿着的装备 ID }
///
/// version 1 的旧存档把 skinId / careerId 平铺在最外层，读取时由 PlayerSaveStore 自动迁移。
/// version 2 没有 inventory，读取时把穿着的装备补进背包。
/// </summary>
[Serializable]
public class PlayerSaveData
{
    public const int CurrentVersion = 3;

    public int version = CurrentVersion;

    // ---- 存档信息 ----
    public string PlayerName;
    public string lastLoginTime;
    public string saveFileName;

    [Tooltip("是否第一次进入游戏；新建存档为 true，进入过游戏后置为 false")]
    public bool isFirstEnterGame = true;

    // ---- 账号资产 ----
    public int gold;
    public List<CardCountData> cards = new List<CardCountData>();

    [Tooltip("背包：拥有的装备（含正穿着的）。增删走 PlayerInventory")]
    public List<ItemCountData> inventory = new List<ItemCountData>();

    // ---- 角色 ----
    public CharacterSaveData character = new CharacterSaveData();
}

[Serializable]
public class CardCountData
{
    public int id;
    public int count;
}

/// <summary>背包里的一种装备：同 ID 的装备没有区别，只记数量</summary>
[Serializable]
public class ItemCountData
{
    [Tooltip("装备 ID（EquipmentTable）")]
    public int id;
    public int count;
}

/// <summary>角色相关的存档：职业、皮肤、身上穿戴的装备</summary>
[Serializable]
public class CharacterSaveData
{
    [Tooltip("所选职业（CareerType 名字，如 Samurai）；空 = 还没选过，用 PlayerCareer.defaultCareer")]
    public string careerId;

    [Tooltip("身体皮肤 ID（PlayerSkin.skinId）")]
    public string skinId;

    [Tooltip("穿戴的装备：每个槽位一条")]
    public List<EquipSlotData> equipment = new List<EquipSlotData>();

    [Tooltip("穿着的装备 ID（EquipmentTable），数值加成按这个算")]
    public List<int> equippedItems = new List<int>();

    public EquipSlotData GetEquip(string slot)
    {
        if (equipment == null || string.IsNullOrEmpty(slot)) return null;

        for (int i = 0; i < equipment.Count; i++)
        {
            if (equipment[i] != null && equipment[i].slot == slot) return equipment[i];
        }
        return null;
    }

    /// <summary>写入一个槽位；返回内容是否有变化</summary>
    public bool SetEquip(string slot, int partId, string color)
    {
        if (string.IsNullOrEmpty(slot)) return false;
        if (equipment == null) equipment = new List<EquipSlotData>();
        if (color == null) color = string.Empty;

        EquipSlotData data = GetEquip(slot);
        if (data == null)
        {
            equipment.Add(new EquipSlotData { slot = slot, partId = partId, color = color });
            return true;
        }

        if (data.partId == partId && data.color == color) return false;

        data.partId = partId;
        data.color = color;
        return true;
    }
}

/// <summary>一个装备槽位穿的是什么</summary>
[Serializable]
public class EquipSlotData
{
    /// <summary>这个槽位是空的（什么都没穿）</summary>
    public const int Empty = 0;

    /// <summary>槽位上的图不在部件表里，读档时保持角色原样</summary>
    public const int Unknown = -1;

    [Tooltip("槽位：节点相对玩家根物体的路径（PlayerEquipment 生成）")]
    public string slot;

    [Tooltip("部件表 ID（UnitPartTable）；0 = 空，-1 = 不在部件表里")]
    public int partId;

    [Tooltip("节点颜色 RRGGBBAA；空 = 不改颜色")]
    public string color;
}

/// <summary>
/// 存档文件读写：所有读盘 / 写盘都走这里。
///   · 写盘先写临时文件再替换，原文件留一份 .bak；主文件损坏时自动读 .bak
///   · 读盘时补全空字段，并把旧版本存档迁移到当前结构
/// </summary>
public static class PlayerSaveStore
{
    public const string LegacyFileName = "player_save.json";
    public const string FilePrefix = "player_save_";
    public const string FileExtension = ".json";

    const string BackupSuffix = ".bak";
    const string TempSuffix = ".tmp";

    public static string Folder
    {
        get { return Application.persistentDataPath; }
    }

    public static string GetPath(string saveFileName)
    {
        // 只取文件名，防止存档里写了带目录的路径
        return Path.Combine(Folder, Path.GetFileName(saveFileName));
    }

    public static string NewFileName()
    {
        return FilePrefix + DateTime.Now.ToString("yyyyMMddHHmmssfff") + FileExtension;
    }

    // ---------------- 读 ----------------

    /// <summary>所有存档文件的完整路径</summary>
    public static List<string> ListPaths()
    {
        List<string> paths = new List<string>();

        string legacy = Path.Combine(Folder, LegacyFileName);
        if (File.Exists(legacy)) paths.Add(legacy);

        if (!Directory.Exists(Folder)) return paths;

        string[] files = Directory.GetFiles(Folder, FilePrefix + "*" + FileExtension);
        for (int i = 0; i < files.Length; i++)
        {
            if (!files[i].EndsWith(FileExtension, StringComparison.OrdinalIgnoreCase)) continue;
            if (!paths.Contains(files[i])) paths.Add(files[i]);
        }
        return paths;
    }

    /// <summary>读一个存档文件；读不出来（不存在 / 损坏且没有可用备份）返回 null</summary>
    public static PlayerSaveData Load(string path)
    {
        PlayerSaveData data = ReadFile(path);
        if (data == null)
        {
            data = ReadFile(path + BackupSuffix);
            if (data != null) Debug.LogWarning("存档损坏，已改用备份：" + path);
        }
        if (data == null) return null;

        if (string.IsNullOrEmpty(data.saveFileName)) data.saveFileName = Path.GetFileName(path);
        return data;
    }

    /// <summary>读全部存档，按最后登录时间从新到旧排序</summary>
    public static List<PlayerSaveData> LoadAll()
    {
        List<PlayerSaveData> saves = new List<PlayerSaveData>();
        List<string> paths = ListPaths();

        for (int i = 0; i < paths.Count; i++)
        {
            PlayerSaveData data = Load(paths[i]);
            if (data != null) saves.Add(data);
        }

        saves.Sort((left, right) => string.Compare(right.lastLoginTime, left.lastLoginTime, StringComparison.Ordinal));
        return saves;
    }

    /// <summary>最近写入的那个存档；一个都没有返回 null</summary>
    public static PlayerSaveData LoadLatest()
    {
        List<string> paths = ListPaths();
        paths.Sort((left, right) => File.GetLastWriteTimeUtc(right).CompareTo(File.GetLastWriteTimeUtc(left)));

        for (int i = 0; i < paths.Count; i++)
        {
            PlayerSaveData data = Load(paths[i]);
            if (data != null) return data;
        }
        return null;
    }

    static PlayerSaveData ReadFile(string path)
    {
        if (!File.Exists(path)) return null;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrEmpty(json)) return null;

            PlayerSaveData data = JsonUtility.FromJson<PlayerSaveData>(json);
            if (data == null) return null;

            Migrate(data, json);
            Normalize(data);
            return data;
        }
        catch (Exception exception)
        {
            // 文件读不了 / json 格式坏了：当作没有这个存档，不要让存档列表整个打不开
            Debug.LogWarning("读取存档失败 " + path + " : " + exception.Message);
            return null;
        }
    }

    // ---------------- 写 ----------------

    /// <summary>写盘；成功返回 true</summary>
    public static bool Save(PlayerSaveData data)
    {
        if (data == null) return false;

        Normalize(data);
        data.version = PlayerSaveData.CurrentVersion;
        if (string.IsNullOrEmpty(data.saveFileName)) data.saveFileName = LegacyFileName;

        string path = GetPath(data.saveFileName);
        string temp = path + TempSuffix;

        try
        {
            File.WriteAllText(temp, JsonUtility.ToJson(data, true));

            if (File.Exists(path))
            {
                // 整个文件一次替换，写到一半断电也不会留下半截存档；旧文件留作 .bak
                try
                {
                    File.Replace(temp, path, path + BackupSuffix);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Copy(path, path + BackupSuffix, true);
                    File.Copy(temp, path, true);
                    File.Delete(temp);
                }
            }
            else
            {
                File.Move(temp, path);
            }
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("保存存档失败 " + path + " : " + exception.Message);
            return false;
        }
    }

    /// <summary>删除存档（连同备份）；成功返回 true</summary>
    public static bool Delete(PlayerSaveData data)
    {
        if (data == null || string.IsNullOrEmpty(data.saveFileName)) return false;

        string path = GetPath(data.saveFileName);
        if (!File.Exists(path)) return false;

        try
        {
            File.Delete(path);
            if (File.Exists(path + BackupSuffix)) File.Delete(path + BackupSuffix);
            if (File.Exists(path + TempSuffix)) File.Delete(path + TempSuffix);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("删除存档失败 " + path + " : " + exception.Message);
            return false;
        }
    }

    // ---------------- 补全 / 迁移 ----------------

    /// <summary>补全空字段，保证拿到的存档可以直接用</summary>
    public static void Normalize(PlayerSaveData data)
    {
        if (data == null) return;

        if (data.cards == null) data.cards = new List<CardCountData>();
        if (data.inventory == null) data.inventory = new List<ItemCountData>();
        if (data.character == null) data.character = new CharacterSaveData();
        if (data.character.equipment == null) data.character.equipment = new List<EquipSlotData>();
        if (data.character.equippedItems == null) data.character.equippedItems = new List<int>();
        data.character.equipment.RemoveAll(e => e == null || string.IsNullOrEmpty(e.slot));
        data.inventory.RemoveAll(e => e == null || e.count <= 0);
    }

    // version 1：skinId / careerId 平铺在最外层
    [Serializable]
    class SaveV1
    {
        public string skinId;
        public string careerId;
    }

    static void Migrate(PlayerSaveData data, string json)
    {
        // 旧存档没有 version 字段（JsonUtility 读出来是字段初始值，不能拿来判断），
        // 靠 json 里有没有 character 块来认
        bool isV1 = json.IndexOf("\"character\"", StringComparison.Ordinal) < 0;
        if (isV1)
        {
            SaveV1 old = JsonUtility.FromJson<SaveV1>(json);
            if (data.character == null) data.character = new CharacterSaveData();
            if (old != null)
            {
                data.character.skinId = old.skinId;
                data.character.careerId = old.careerId;
            }
        }

        // 加这个字段之前的旧存档：选过职业就当作已经进过游戏
        bool hasFirstEnterField = json.IndexOf("\"isFirstEnterGame\"", StringComparison.Ordinal) >= 0;
        if (!hasFirstEnterField)
        {
            data.isFirstEnterGame = data.character == null || string.IsNullOrEmpty(data.character.careerId);
        }

        // version 2 及更早没有背包：穿着的装备当作已拥有，各补 1 件
        bool hasInventory = json.IndexOf("\"inventory\"", StringComparison.Ordinal) >= 0;
        if (!hasInventory && data.character != null && data.character.equippedItems != null)
        {
            data.inventory = new List<ItemCountData>();
            foreach (int id in new HashSet<int>(data.character.equippedItems))
            {
                data.inventory.Add(new ItemCountData { id = id, count = 1 });
            }
        }

        data.version = PlayerSaveData.CurrentVersion;
    }
}
