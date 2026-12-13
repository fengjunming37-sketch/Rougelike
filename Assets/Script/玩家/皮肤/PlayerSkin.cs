using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>身体部件槽位（和 BodyAll 的字段一一对应）</summary>
public enum BodySlot
{
    Head,
    Body,
    Arm_R,
    Arm_L,
    Foot_R,
    Foot_L
}

/// <summary>一套身体皮肤：对应一张身体贴图里的 6 个切片</summary>
[Serializable]
public class BodyAll
{
    public Sprite Head;
    public Sprite Body;
    public Sprite Arm_R;
    public Sprite Arm_L;
    public Sprite Foot_R;
    public Sprite Foot_L;
}

/// <summary>
/// 玩家皮肤：一个预制体 = 一套身体外观（6 个 Sprite）。
/// 多个预制体就是多套皮肤，由 PlayerSkinCatalog 登记后给玩家选择。
///
/// 应用时按身体节点自动匹配：
///   Transform 名优先（Head / Body / Arm_R / Arm_L / Foot_R / Foot_L），
///   找不到再按 NodeName（脸 / 身体 / 左手 / 右手 / 左脚 / 右脚）兜底。
/// </summary>
public class PlayerSkin : MonoBehaviour
{
    [Header("皮肤信息")]
    [Tooltip("皮肤 ID（唯一，存档 / 选择用；留空自动用物体名）")]
    public string skinId;

    [Tooltip("显示名称（选择界面用）")]
    public string displayName;

    [Tooltip("选择界面的预览图（可留空，自动用 Head 的 Sprite）")]
    public Sprite icon;

    [Header("身体部件（6 个槽位）")]
    [Tooltip("一套身体贴图里的 Head / Body / Arm_R / Arm_L / Foot_R / Foot_L")]
    public BodyAll body = new BodyAll();

    [Header("调试")]
    [Tooltip("应用 / 采集的目标角色，留空自动找场景里的 UnitPlayer")]
    public UnitPlayer target;

    void OnValidate()
    {
        if (body == null) body = new BodyAll();

        if (string.IsNullOrEmpty(skinId) && !string.IsNullOrEmpty(name))
        {
            skinId = name.Trim().ToLowerInvariant().Replace(' ', '_');
        }

        if (string.IsNullOrEmpty(displayName) && !string.IsNullOrEmpty(name))
        {
            displayName = name;
        }
    }

    // ---------------- 槽位读写 ----------------

    public Sprite GetSprite(BodySlot slot)
    {
        if (body == null) return null;

        switch (slot)
        {
            case BodySlot.Head: return body.Head;
            case BodySlot.Body: return body.Body;
            case BodySlot.Arm_R: return body.Arm_R;
            case BodySlot.Arm_L: return body.Arm_L;
            case BodySlot.Foot_R: return body.Foot_R;
            case BodySlot.Foot_L: return body.Foot_L;
        }
        return null;
    }

    public void SetSprite(BodySlot slot, Sprite sprite)
    {
        if (body == null) body = new BodyAll();

        switch (slot)
        {
            case BodySlot.Head: body.Head = sprite; break;
            case BodySlot.Body: body.Body = sprite; break;
            case BodySlot.Arm_R: body.Arm_R = sprite; break;
            case BodySlot.Arm_L: body.Arm_L = sprite; break;
            case BodySlot.Foot_R: body.Foot_R = sprite; break;
            case BodySlot.Foot_L: body.Foot_L = sprite; break;
        }
    }

    /// <summary>选择界面用的预览图：没有 icon 时用 Head 兜底</summary>
    public Sprite GetPreview()
    {
        if (icon != null) return icon;
        return body != null ? body.Head : null;
    }

    // ---------------- 应用 / 采集 ----------------

    /// <summary>把这套皮肤套用到角色的身体节点（UnitPlayer.bodyNodes）上</summary>
    public void ApplyTo(UnitPlayer player)
    {
        if (player == null)
        {
            Debug.LogWarning($"{name} : 没有可应用的 UnitPlayer", this);
            return;
        }

        List<UnitNode> nodes = player.GetValidBodyNodes();
        if (nodes.Count == 0)
        {
            Debug.LogWarning($"{name} : UnitPlayer 的 bodyNodes 是空的，先在 UnitPlayer 检查器里添加身体节点", this);
            return;
        }

        int applied = 0;
        Array slots = Enum.GetValues(typeof(BodySlot));

        for (int i = 0; i < slots.Length; i++)
        {
            BodySlot slot = (BodySlot)slots.GetValue(i);
            Sprite sprite = GetSprite(slot);
            if (sprite == null) continue;   // 空槽位 = 这套皮肤不改这个部位

            UnitNode node = FindBodyNode(nodes, slot);
            if (node == null)
            {
                Debug.LogWarning($"{name} : 找不到 {slot} 对应的身体节点", this);
                continue;
            }

            node.SetSprite(sprite);
            applied++;
        }

        Debug.Log($"{name} : 已套用皮肤「{displayName}」{applied}/6 个部位", this);
    }

    /// <summary>从角色当前外观采集一套皮肤（读取 bodyNodes 的 Sprite）</summary>
    public void CaptureFrom(UnitPlayer player)
    {
        if (player == null)
        {
            Debug.LogWarning($"{name} : 没有可采集的 UnitPlayer", this);
            return;
        }

        List<UnitNode> nodes = player.GetValidBodyNodes();
        if (nodes.Count == 0)
        {
            Debug.LogWarning($"{name} : UnitPlayer 的 bodyNodes 是空的，先在 UnitPlayer 检查器里添加身体节点", this);
            return;
        }

        if (body == null) body = new BodyAll();
        body.Head = body.Body = null;
        body.Arm_R = body.Arm_L = null;
        body.Foot_R = body.Foot_L = null;

        int captured = 0;
        Array slots = Enum.GetValues(typeof(BodySlot));

        for (int i = 0; i < slots.Length; i++)
        {
            BodySlot slot = (BodySlot)slots.GetValue(i);
            UnitNode node = FindBodyNode(nodes, slot);
            if (node == null) continue;

            SpriteRenderer sr = node.GetRenderer();
            SetSprite(slot, sr != null ? sr.sprite : node.NodeSprite);
            captured++;
        }

        Debug.Log($"{name} : 已采集 {captured}/6 个身体部件", this);

#if UNITY_EDITOR
        // 预制体资产上直接改数据时，需要手动标记脏 + 保存
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.AssetDatabase.SaveAssets();
#endif
    }

    [ContextMenu("应用皮肤到场景角色")]
    public void ApplyToScene()
    {
        ApplyTo(target != null ? target : FindObjectOfType<UnitPlayer>());
    }

    [ContextMenu("采集场景角色当前皮肤")]
    public void CaptureFromScene()
    {
        CaptureFrom(target != null ? target : FindObjectOfType<UnitPlayer>());
    }

    // ---------------- 身体节点匹配 ----------------

    static UnitNode FindBodyNode(List<UnitNode> nodes, BodySlot slot)
    {
        // 0) 先按节点当前 Sprite 的名字匹配（Head / Body / Arm_R / Arm_L / Foot_R / Foot_L）。
        //    这样左右脚这种骨骼名和 Sprite 名对不上的节点也能保持原样，不会换反。
        string slotName = slot.ToString();
        for (int i = 0; i < nodes.Count; i++)
        {
            Sprite sprite = GetNodeSprite(nodes[i]);
            if (sprite == null) continue;

            if (string.Equals(sprite.name, slotName, StringComparison.OrdinalIgnoreCase))
            {
                return nodes[i];
            }
        }

        string[] transformKeys = GetTransformKeys(slot);

        // 1) Transform 名精确匹配（Body 不会误撞 BodySet）
        UnitNode node = FindNode(nodes, transformKeys, true);
        if (node != null) return node;

        // 2) Transform 名包含匹配（5_Head / -20_R_Arm / _12R_Foot）
        node = FindNode(nodes, transformKeys, false);
        if (node != null) return node;

        // 3) NodeName 兜底（中文节点名）
        return FindNode(nodes, GetNameKeys(slot), false);
    }

    static Sprite GetNodeSprite(UnitNode node)
    {
        if (node == null) return null;

        SpriteRenderer sr = node.GetRenderer();
        return sr != null ? sr.sprite : node.NodeSprite;
    }

    static UnitNode FindNode(List<UnitNode> nodes, string[] keys, bool exact)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            Transform t = nodes[i].NodeTransform;
            if (t == null) continue;

            string value = t.name.ToLowerInvariant();

            for (int k = 0; k < keys.Length; k++)
            {
                if (exact ? value == keys[k] : value.Contains(keys[k])) return nodes[i];
            }
        }

        if (exact) return null;

        for (int i = 0; i < nodes.Count; i++)
        {
            string value = nodes[i].NodeName;
            if (string.IsNullOrEmpty(value)) continue;
            value = value.ToLowerInvariant();

            for (int k = 0; k < keys.Length; k++)
            {
                if (value.Contains(keys[k])) return nodes[i];
            }
        }

        return null;
    }

    static string[] GetTransformKeys(BodySlot slot)
    {
        switch (slot)
        {
            case BodySlot.Head: return new[] { "head" };
            case BodySlot.Body: return new[] { "body" };
            case BodySlot.Arm_R: return new[] { "r_arm", "arm_r", "right_arm", "rightarm" };
            case BodySlot.Arm_L: return new[] { "l_arm", "arm_l", "left_arm", "leftarm" };
            case BodySlot.Foot_R: return new[] { "r_foot", "foot_r", "right_foot", "rightfoot" };
            case BodySlot.Foot_L: return new[] { "l_foot", "foot_l", "left_foot", "leftfoot" };
        }
        return new string[0];
    }

    static string[] GetNameKeys(BodySlot slot)
    {
        switch (slot)
        {
            case BodySlot.Head: return new[] { "脸", "头" };
            case BodySlot.Body: return new[] { "身体", "躯干" };
            case BodySlot.Arm_R: return new[] { "右手", "右臂" };
            case BodySlot.Arm_L: return new[] { "左手", "左臂" };
            case BodySlot.Foot_R: return new[] { "右脚", "右足", "右腿" };
            case BodySlot.Foot_L: return new[] { "左脚", "左足", "左腿" };
        }
        return new string[0];
    }
}
