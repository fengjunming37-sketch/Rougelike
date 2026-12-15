using UnityEngine;

/// <summary>
/// 玩家出生点：在指定位置生成 UnitPlayer（角色 / 换装节点宿主）。
/// 场景开始时自动生成，也可以由其它脚本调用 Born() 手动生成。
/// 生成后会从皮肤列表里挑一套（存档 > defaultSkinId > 列表第一个）并套用。
///
/// 首次进入（存档 isFirstEnterGame = true）：先打开选角面板 FirstCharacterSelect，暂不生成角色；
/// 选完（PlayerStartPanelCS.FinishSelection）再调用 Born()，角色直接按刚选好的存档生成。
/// </summary>
[DefaultExecutionOrder(-100)]   // 比 UI 等脚本先执行，保证面板打开时角色已经存在
public class PlayerBorn : MonoBehaviour
{
    [Header("首次进入")]
    [Tooltip("首次选角面板：拖 FirstCharacterSelect 预制体（首次进入时才实例化），或场景里已经摆好的面板")]
    public GameObject FirstCareerPanel;

    [Tooltip("选角面板实例化到哪个节点下，留空自动用主 Canvas 下的 UIroot")]
    public Transform firstPanelParent;

    [Header("要生成的 UnitPlayer")]
    [Tooltip("UnitPlayer 预制体（Assets/Prefabs/UnitPlayer/UnitPlayer.prefab）")]
    public UnitPlayer unitPlayerPrefab;

    [Tooltip("生成位置，留空使用 PlayerBorn 自身的位置和朝向")]
    public Transform spawnPoint;

    [Tooltip("勾选后生成出来的角色会挂在 PlayerBorn 下面")]
    public bool parentToBorn = false;

    [Tooltip("场景里已经有 UnitPlayer 时直接复用它，不再生成新的")]
    public bool reuseExisting = true;

    [Header("朝向")]
    [Tooltip("生成后角色朝右（取消勾选 = 朝左）")]
    public bool faceRight = true;

    [Header("皮肤")]
    [Tooltip("皮肤列表（留空自动加载 Resources/PlayerSkinCatalog）")]
    public PlayerSkinCatalog skinCatalog;

    [Tooltip("默认皮肤 ID；留空用列表第一个。存档里有记录时优先用存档")]
    public string defaultSkinId;

    [Tooltip("生成后是否套用皮肤")]
    public bool applyNativeSkin = true;

    [Header("时机")]
    [Tooltip("场景开始时自动生成")]
    public bool bornOnStart = true;

    const string UIRootName = "UIroot";

    /// <summary>生成出来的玩家（重复调用 Born 会返回同一个；首次选角完成前为空）</summary>
    public UnitPlayer Player { get; private set; }

    /// <summary>当前套用的皮肤</summary>
    public PlayerSkin CurrentSkin { get; private set; }

    public string CurrentSkinId
    {
        get { return CurrentSkin != null ? CurrentSkin.skinId : string.Empty; }
    }

    /// <summary>皮肤列表：没手动指定时从 Resources 自动加载</summary>
    public PlayerSkinCatalog Catalog
    {
        get
        {
            if (skinCatalog == null)
            {
                skinCatalog = PlayerSkinCatalog.Load();
            }
            return skinCatalog;
        }
    }

    void Start()
    {
        // 第一次开这个存档：先选角，选完再生成角色
        if (TryOpenFirstSelect()) return;

        if (bornOnStart) Born();
    }

    // ---------------- 首次进入 ----------------

    /// <summary>当前存档是第一次进入时打开选角面板；返回是否打开了</summary>
    bool TryOpenFirstSelect()
    {
        // FirstCareerPanel 可能是预制体资源：资源不能 SetActive，要实例化出来用
        bool inScene = FirstCareerPanel != null && FirstCareerPanel.scene.IsValid();

        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || !data.IsFirstEnterGame)
        {
            if (inScene) FirstCareerPanel.SetActive(false);
            return false;
        }

        if (FirstCareerPanel == null)
        {
            // 不标记成已进入：配好面板之后，这个存档下次还能选角
            Debug.LogWarning($"{name} : 首次进入，但没有配置 FirstCareerPanel，跳过选角", this);
            return false;
        }

        GameObject panel = FirstCareerPanel;
        if (!inScene)
        {
            Transform parent = ResolveFirstPanelParent();
            if (parent == null)
            {
                Debug.LogWarning($"{name} : 场景里没有 Canvas，无法打开选角面板", this);
                return false;
            }

            panel = Instantiate(FirstCareerPanel, parent, false);
            panel.name = FirstCareerPanel.name;
        }

        panel.transform.SetAsLastSibling();   // 盖住大厅等同级 UI
        panel.SetActive(true);
        return true;
    }

    Transform ResolveFirstPanelParent()
    {
        if (firstPanelParent != null) return firstPanelParent;

        foreach (Canvas canvas in FindObjectsOfType<Canvas>())
        {
            if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;

            Transform uiRoot = canvas.transform.Find(UIRootName);
            return uiRoot != null ? uiRoot : canvas.transform;
        }
        return null;
    }

    // ---------------- 生成 ----------------

    /// <summary>
    /// 生成玩家，返回 UnitPlayer。
    /// 已经生成过（或复用了场景里的角色）时直接返回，不会重复生成。
    /// </summary>
    public UnitPlayer Born()
    {
        if (Player != null) return Player;

        // 场景里已经有角色：直接复用（跳过 Canvas 下的 UI 展示模特，比如首进捏脸面板的 NormalPlayer）
        if (reuseExisting)
        {
            foreach (UnitPlayer candidate in FindObjectsOfType<UnitPlayer>())
            {
                if (candidate.GetComponentInParent<Canvas>() != null) continue;
                Player = candidate;
                break;
            }

            if (Player != null)
            {
                Debug.Log($"{name} : 场景里已有 UnitPlayer，直接复用");
                SetupPlayer(Player);
                return Player;
            }
        }

        if (unitPlayerPrefab == null)
        {
            Debug.LogWarning($"{name} : 没有指定 UnitPlayer 预制体，无法生成玩家");
            return null;
        }

        Transform point = spawnPoint != null ? spawnPoint : transform;
        Transform parent = parentToBorn ? transform : null;

        Player = Instantiate(unitPlayerPrefab, point.position, point.rotation, parent);
        Player.name = "UnitPlayer";

        SetupPlayer(Player);
        return Player;
    }

    // 生成 / 复用之后统一处理：朝向、节点数据、皮肤
    void SetupPlayer(UnitPlayer player)
    {
        if (player == null) return;

        ApplyFacing(player.transform);

        // 同步一次节点数据（名字 / 当前 Sprite / 颜色，含 bodyNodes）
        player.SyncNodes();

        // 装备读写（存档里穿戴的装备 → 角色）：预制体上没挂就补一个
        if (player.GetComponent<PlayerEquipment>() == null) player.gameObject.AddComponent<PlayerEquipment>();

        if (applyNativeSkin)
        {
            ApplyDefaultSkin();
        }
    }

    /// <summary>按「存档 > defaultSkinId > 列表第一个」挑一套皮肤并套用</summary>
    public bool ApplyDefaultSkin()
    {
        PlayerSkin skin = null;
        PlayerSkinCatalog catalog = Catalog;

        string savedId = GetSavedSkinId();
        if (catalog != null && !string.IsNullOrEmpty(savedId))
        {
            skin = catalog.Find(savedId);
        }

        if (skin == null && catalog != null && !string.IsNullOrEmpty(defaultSkinId))
        {
            skin = catalog.Find(defaultSkinId);
        }

        if (skin == null && catalog != null)
        {
            skin = catalog.Get(0);
        }

        if (skin == null)
        {
            Debug.LogWarning($"{name} : 没有可用的皮肤（检查 PlayerSkinCatalog 是否已登记）", this);
            return false;
        }

        return ApplySkin(skin, false);
    }

    /// <summary>按皮肤 ID 切换（saveSelection = 同时写入当前存档）</summary>
    public bool ApplySkin(string skinId, bool saveSelection = false)
    {
        PlayerSkinCatalog catalog = Catalog;
        PlayerSkin skin = catalog != null ? catalog.Find(skinId) : null;

        if (skin == null)
        {
            Debug.LogWarning($"{name} : 皮肤列表里找不到「{skinId}」", this);
            return false;
        }

        return ApplySkin(skin, saveSelection);
    }

    /// <summary>按列表序号切换</summary>
    public bool ApplySkin(int index, bool saveSelection = false)
    {
        PlayerSkinCatalog catalog = Catalog;
        PlayerSkin skin = catalog != null ? catalog.Get(index) : null;

        if (skin == null)
        {
            Debug.LogWarning($"{name} : 皮肤列表里没有第 {index} 套皮肤", this);
            return false;
        }

        return ApplySkin(skin, saveSelection);
    }

    /// <summary>套用一套皮肤（saveSelection = 同时写入当前存档）</summary>
    public bool ApplySkin(PlayerSkin skin, bool saveSelection = false)
    {
        if (skin == null) return false;

        if (Player == null)
        {
            Debug.LogWarning($"{name} : 角色还没生成，无法套用皮肤", this);
            return false;
        }

        skin.ApplyTo(Player);
        CurrentSkin = skin;

        if (saveSelection)
        {
            SaveSkinToProfile(skin.skinId);
        }

        return true;
    }

    // ---------------- 存档 ----------------

    static PlayerSaveData GetSaveData()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return null;

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        return data.playerSaveDataNow;
    }

    static string GetSavedSkinId()
    {
        PlayerSaveData data = GetSaveData();
        return data != null ? data.character.skinId : null;
    }

    static void SaveSkinToProfile(string skinId)
    {
        if (string.IsNullOrEmpty(skinId)) return;

        PlayerSaveData data = GetSaveData();
        if (data == null) return;
        if (data.character.skinId == skinId) return;

        data.character.skinId = skinId;
        PlayerDataCS.playerDataNow.SavePlayDataNow();
    }

    /// <summary>按 faceRight 设置朝向：优先交给 PlayerMoveCS（它知道素材原生朝向），否则退回缩放翻转</summary>
    void ApplyFacing(Transform target)
    {
        PlayerMoveCS mover = target.GetComponent<PlayerMoveCS>();
        if (mover != null)
        {
            mover.SetFacing(faceRight);
            return;
        }

        Vector3 scale = target.localScale;
        scale.x = Mathf.Abs(scale.x) * (faceRight ? 1f : -1f);
        target.localScale = scale;
    }
}
