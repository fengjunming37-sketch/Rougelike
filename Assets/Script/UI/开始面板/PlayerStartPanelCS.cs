using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 角色开始 / 换装面板（UI 显示规范：继承 UIPanelBase）：
/// 1. 开关（Show / Hide / Toggle）由本面板统一负责，UiPlayerPanel 作为子面板跟着一起开关
/// 2. 从 PlayerSkinCatalog 取出所有皮肤，在 Scroll View/Content 里生成 skinob 列表
/// 3. 点选某一项 → 立即套用到换装模特 displayPlayer（NormalPlayer）并写入当前存档；
///    正式角色由 PlayerBorn 出生/同步时从同一份存档读出来
/// 4. 打开时同步打开子面板 UiPlayerPanel（摄像机拉近 + 节点列表）
/// 5. 作为首进流程的皮肤步骤：FinishSelection 标记 isFirstEnterGame 完成并关闭整个选角面板
/// </summary>
public class PlayerStartPanelCS : UIPanelBase
{
    [Header("换装模特")]
    [Tooltip("皮肤/部件实际套用到的展示角色（面板里的 NormalPlayer），留空自动在子物体里找 UnitPlayer")]
    public UnitPlayer displayPlayer;

    [Header("皮肤列表")]
    [Tooltip("皮肤列表，留空自动加载 Resources/PlayerSkinCatalog")]
    public PlayerSkinCatalog skinCatalog;

    [Tooltip("skinob 的父节点（SkinPanel/Scroll View/Viewport/Content），留空自动查找")]
    public Transform content;

    [Tooltip("skinob 预制体（Assets/Prefabs/UI/PlayerStartPanel/skinob.prefab）")]
    public skinobcs skinItemPrefab;

    [Header("选择")]
    [Tooltip("生成出来的角色，留空自动找场景里的 PlayerBorn")]
    public PlayerBorn playerBorn;

    [Tooltip("点选皮肤时是否写入当前存档")]
    public bool saveSelection = true;

    [Header("子面板（UiPlayerPanel）")]
    [Tooltip("本面板下的角色面板，留空自动在子物体里找；它的开关统一由本面板控制")]
    public UiPlayerPanelcs uiPlayerPanel;

    [Tooltip("打开本面板时是否同时打开角色面板（摄像机拉近 / 节点列表）")]
    public bool showPlayerPanelOnStart = true;

    [Tooltip("角色面板开关按钮（可选）：点击切换角色面板显示")]
    public Button playerPanelToggleButton;

    [Tooltip("完成选择按钮，留空自动找子物体 finnshButton")]
    public Button finishButton;

    [Header("选中样式")]
    [Tooltip("未选中时 skinob 背景色（alpha 用预制体原本的 0.392）")]
    public Color normalColor = new Color(1f, 1f, 1f, 0.392f);

    [Tooltip("选中时 skinob 背景色")]
    public Color selectedColor = new Color(1f, 0.85f, 0.45f, 0.95f);

    readonly List<skinobcs> items = new List<skinobcs>();
    readonly Dictionary<skinobcs, PlayerSkin> itemSkins = new Dictionary<skinobcs, PlayerSkin>();
    PlayerSkin selectedSkin;

    void Start()
    {
        HookButtons();

        // 场景启动时面板已经是激活状态的话，补一次打开流程
        if (IsShowing && items.Count == 0)
        {
            Show();
        }
    }

    // ---------------- 开关（统一在这里控制子面板） ----------------

    protected override void OnShow()
    {
        EnsureRefs();
        HookButtons();
        SetupDisplayPlayer();

        // 换装模特的职业跟存档走（职业步骤选完进到这里时，武器外观要一致）
        SyncDisplayCareer();

        if (items.Count == 0) Build();
        else RefreshSelection();

        if (showPlayerPanelOnStart) ShowPlayerPanel();
    }

    protected override void OnHide()
    {
        HidePlayerPanel();
    }

    void OnDisable()
    {
        // 外部直接 SetActive(false) 时，也要把角色面板收掉，保证摄像机还原
        if (uiPlayerPanel != null && uiPlayerPanel.IsShowing)
        {
            uiPlayerPanel.Hide();
        }
    }

    /// <summary>打开子面板 UiPlayerPanel（摄像机拉近角色 + 生成节点列表）</summary>
    public void ShowPlayerPanel()
    {
        if (uiPlayerPanel == null) uiPlayerPanel = FindPlayerPanel();
        if (uiPlayerPanel != null) uiPlayerPanel.Show();
    }

    /// <summary>关闭子面板 UiPlayerPanel（会还原摄像机）</summary>
    public void HidePlayerPanel()
    {
        if (uiPlayerPanel != null && uiPlayerPanel.IsShowing)
        {
            uiPlayerPanel.Hide();
        }
    }

    /// <summary>切换子面板 UiPlayerPanel 的开关</summary>
    public void TogglePlayerPanel()
    {
        if (uiPlayerPanel == null) uiPlayerPanel = FindPlayerPanel();
        if (uiPlayerPanel != null) uiPlayerPanel.Toggle();
    }

    /// <summary>完成选择：关闭整个选角面板、标记首进完成、生成（或同步）正式角色</summary>
    public void FinishSelection()
    {
        FirstCharacterSelectCS selectRoot = GetComponentInParent<FirstCharacterSelectCS>();

        // 先关面板：关闭时才会把捏好的外观写进存档，后面生成角色要读它
        Hide();
        if (selectRoot != null) selectRoot.gameObject.SetActive(false);

        // 首进流程的最后一步：标记已完成首进（选职业 + 捏皮肤都结束了）
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data != null) data.MarkEnteredGame();

        // 首进时角色还没生成，这里按选好的存档生成；已经有角色就把皮肤 / 装备同步过去
        SpawnOrSyncPlayer();
    }

    // ---------------- 皮肤列表 ----------------

    /// <summary>重新生成整张皮肤列表（皮肤增删后可以再调一次）</summary>
    public void Build()
    {
        EnsureRefs();

        if (content == null)
        {
            Debug.LogWarning($"{name} : 找不到 skinob 的父节点 Content", this);
            return;
        }

        if (skinCatalog == null)
        {
            Debug.LogWarning($"{name} : 没有皮肤列表（PlayerSkinCatalog）", this);
            return;
        }

        skinobcs template = skinItemPrefab;
        bool templateFromScene = false;

        // 没指定预制体时，用 Content 里现有的 skinob 当模板
        if (template == null)
        {
            template = content.GetComponentInChildren<skinobcs>(true);
            templateFromScene = template != null;
        }

        if (template == null)
        {
            Debug.LogWarning($"{name} : 没有 skinob 预制体，无法生成皮肤列表", this);
            return;
        }

        ClearItems(template);

        List<PlayerSkin> skins = skinCatalog.GetAll();
        for (int i = 0; i < skins.Count; i++)
        {
            skinobcs item = SpawnItem(template, !templateFromScene);
            if (item == null) continue;

            item.name = "skinob_" + skins[i].skinId;
            item.gameObject.SetActive(true);

            Bind(item, skins[i]);

            items.Add(item);
            itemSkins[item] = skins[i];
        }

        // 场景里临时当模板的那个 skinob 用完销毁
        if (templateFromScene && template != null)
        {
            Destroy(template.gameObject);
        }

        // 高亮当前皮肤
        selectedSkin = playerBorn != null ? playerBorn.CurrentSkin : null;
        if (selectedSkin == null && skins.Count > 0)
        {
            selectedSkin = skins[0];
        }
        RefreshSelection();

        Debug.Log($"{name} : 生成了 {items.Count} 个皮肤选项", this);
    }

    /// <summary>选中一套皮肤并套用到角色</summary>
    public void Select(PlayerSkin skin, bool apply = true)
    {
        selectedSkin = skin;
        RefreshSelection();

        if (!apply || skin == null) return;

        // 优先套到换装模特（NormalPlayer）并写存档——正式角色出生/同步时从存档读
        UnitPlayer target = ResolveDisplayPlayer();
        if (target != null)
        {
            skin.ApplyTo(target);
            if (saveSelection) SaveSkinToProfile(skin.skinId);
            return;
        }

        if (playerBorn == null)
        {
            playerBorn = FindObjectOfType<PlayerBorn>();
        }

        if (playerBorn != null)
        {
            playerBorn.ApplySkin(skin, saveSelection);
            return;
        }

        // 没有 PlayerBorn 时，直接找场景里的角色套用
        UnitPlayer player = FindObjectOfType<UnitPlayer>();
        if (player != null)
        {
            skin.ApplyTo(player);
        }
        else
        {
            Debug.LogWarning($"{name} : 场景里没有 UnitPlayer，皮肤只记录不显示", this);
        }
    }

    // ---------------- 内部 ----------------

    // 换装模特：检查器指定 > 子物体里的 UnitPlayer
    UnitPlayer ResolveDisplayPlayer()
    {
        if (displayPlayer != null) return displayPlayer;
        displayPlayer = GetComponentInChildren<UnitPlayer>(true);
        return displayPlayer;
    }

    // 换装模特只用来展示：能把捏好的外观写进存档，但不加数值、不响应移动输入
    void SetupDisplayPlayer()
    {
        UnitPlayer target = ResolveDisplayPlayer();
        if (target == null) return;

        PlayerEquipment equipment = target.GetComponent<PlayerEquipment>();
        if (equipment == null) equipment = target.gameObject.AddComponent<PlayerEquipment>();
        equipment.affectStats = false;

        PlayerMoveCS mover = target.GetComponent<PlayerMoveCS>();
        if (mover != null) mover.SetCanMove(false);

        if (uiPlayerPanel != null) uiPlayerPanel.unitPlayer = target;
    }

    // 换装模特的职业跟存档一致（只切显示，不写档——存档在职业步骤已经写过了）
    void SyncDisplayCareer()
    {
        UnitPlayer target = ResolveDisplayPlayer();
        if (target == null) return;

        PlayerCareer career = target.GetComponent<PlayerCareer>();
        if (career == null) return;

        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return;

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        string id = data.playerSaveDataNow.character.careerId;
        if (!string.IsNullOrEmpty(id) && System.Enum.TryParse(id, out CareerType type) && career.CurrentType != type)
        {
            career.SwitchCareer(type, false);
        }
    }

    // 正式角色还没生成就现在生成；已经生成了就把存档里的皮肤 / 装备同步过去
    void SpawnOrSyncPlayer()
    {
        if (playerBorn == null) playerBorn = FindObjectOfType<PlayerBorn>();
        if (playerBorn == null) return;

        if (playerBorn.Player == null)
        {
            playerBorn.Born();
            return;
        }

        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data != null && data.playerSaveDataNow != null)
        {
            PlayerSaveStore.Normalize(data.playerSaveDataNow);
            string skinId = data.playerSaveDataNow.character.skinId;
            if (!string.IsNullOrEmpty(skinId)) playerBorn.ApplySkin(skinId, false);
        }

        PlayerEquipment equipment = playerBorn.Player.GetComponent<PlayerEquipment>();
        if (equipment != null) equipment.ApplySaved();
    }

    // 皮肤选择写进存档（与 PlayerBorn 读档逻辑一致）
    static void SaveSkinToProfile(string skinId)
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null)
        {
            Debug.LogWarning("PlayerStartPanelCS : 还没有存档数据（PlayerDataCS 未初始化），皮肤只套用了显示");
            return;
        }

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        data.playerSaveDataNow.character.skinId = skinId;
        data.SavePlayDataNow();
    }

    void HookButtons()
    {
        if (uiPlayerPanel == null) uiPlayerPanel = FindPlayerPanel();
        if (finishButton == null) finishButton = FindFinishButton();

        if (finishButton != null)
        {
            finishButton.onClick.RemoveListener(FinishSelection);
            finishButton.onClick.AddListener(FinishSelection);
        }

        if (playerPanelToggleButton != null)
        {
            playerPanelToggleButton.onClick.RemoveListener(TogglePlayerPanel);
            playerPanelToggleButton.onClick.AddListener(TogglePlayerPanel);
        }
    }

    void EnsureRefs()
    {
        if (skinCatalog == null)
        {
            skinCatalog = PlayerSkinCatalog.Load();
        }

        if (content == null)
        {
            content = FindContent();
        }

        if (skinItemPrefab == null)
        {
            skinItemPrefab = Resources.Load<skinobcs>("skinob");
        }

        if (playerBorn == null)
        {
            playerBorn = FindObjectOfType<PlayerBorn>();
        }

        if (uiPlayerPanel == null)
        {
            uiPlayerPanel = FindPlayerPanel();
        }

        if (finishButton == null)
        {
            finishButton = FindFinishButton();
        }
    }

    // 子面板 UiPlayerPanel：优先找名字叫 UiPlayerPanel 的
    UiPlayerPanelcs FindPlayerPanel()
    {
        UiPlayerPanelcs[] all = GetComponentsInChildren<UiPlayerPanelcs>(true);
        if (all.Length == 0) return null;

        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == "UiPlayerPanel") return all[i];
        }

        return all[0];
    }

    // 完成按钮：按名字找（finnshButton / finishButton）
    Button FindFinishButton()
    {
        Button[] all = GetComponentsInChildren<Button>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;

            string n = all[i].name.ToLowerInvariant();
            if (n.Contains("finnsh") || n.Contains("finish")) return all[i];
        }

        return null;
    }

    Transform FindContent()
    {
        Transform t = transform.Find("SkinPanel/Scroll View/Viewport/Content");
        if (t != null) return t;

        Transform[] all = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == "Content") return all[i];
        }

        return null;
    }

    void ClearItems(skinobcs keep)
    {
        skinobcs[] old = content.GetComponentsInChildren<skinobcs>(true);

        for (int i = 0; i < old.Length; i++)
        {
            if (old[i] == null || old[i] == keep) continue;

            old[i].gameObject.SetActive(false);

            if (UIcol.Instance != null)
            {
                UIcol.Instance.Recycle(old[i].gameObject);
            }
            else
            {
                Destroy(old[i].gameObject);
            }
        }

        items.Clear();
        itemSkins.Clear();
    }

    // 优先用 UIcol 对象池生成，没有池时退回 Instantiate
    skinobcs SpawnItem(skinobcs template, bool usePool)
    {
        if (template == null) return null;

        GameObject go;
        if (usePool && UIcol.Instance != null)
        {
            go = UIcol.Instance.Spawn(template.gameObject, content);
        }
        else
        {
            go = Instantiate(template.gameObject, content);
        }

        return go != null ? go.GetComponent<skinobcs>() : null;
    }

    // 把一套皮肤的 6 个 Sprite 填到 skinob 上
    void Bind(skinobcs item, PlayerSkin skin)
    {
        if (item == null || skin == null) return;

        if (item.SkinName != null)
        {
            item.SkinName.text = skin.displayName;
        }

        BodyAll body = skin.body;
        SetImage(item.headImage, body != null ? body.Head : null);
        SetImage(item.bodyimage, body != null ? body.Body : null);
        SetImage(item.raiamgel, body != null ? body.Arm_R : null);
        SetImage(item.laiamgel, body != null ? body.Arm_L : null);
        SetImage(item.lfimage, body != null ? body.Foot_L : null);
        SetImage(item.rfimage, body != null ? body.Foot_R : null);

        Button button = item.GetComponent<Button>();
        if (button == null)
        {
            button = item.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
        }

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(delegate { Select(skin); });
    }

    static void SetImage(Image image, Sprite sprite)
    {
        if (image == null) return;

        image.sprite = sprite;
        image.enabled = sprite != null;
    }

    void RefreshSelection()
    {
        for (int i = 0; i < items.Count; i++)
        {
            skinobcs item = items[i];
            if (item == null) continue;

            PlayerSkin skin;
            if (!itemSkins.TryGetValue(item, out skin)) continue;

            Image background = item.GetComponent<Image>();
            if (background != null)
            {
                background.color = skin == selectedSkin ? selectedColor : normalColor;
            }
        }
    }
}
