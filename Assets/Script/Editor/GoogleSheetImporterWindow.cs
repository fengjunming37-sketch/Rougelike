using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>一张 Google 表格工作表 = 一张本地配表</summary>
[Serializable]
public class GoogleSheetEntry
{
    [Tooltip("是否参与「导入全部」")]
    public bool enabled = true;

    [Tooltip("表名：必须等于 [ExcelAsset] 类名（如 WrriorSheet / CardAllSheet），落盘文件 = 表名.xlsx")]
    public string tableName = "";

    [Tooltip("Google 表格链接里 /d/ 和 /edit 之间那段 ID")]
    public string spreadsheetId = "";

    [Tooltip("工作表标签的 gid（Google 表格 URL 末尾 #gid=xxx）；默认 0 = 第一个标签")]
    public string gid = "0";

    [Tooltip("落盘文件夹（项目内相对路径）")]
    public string targetFolder = "Assets/各职业卡表";

    [Tooltip("上次导入时间（工具自动记录）")]
    public string lastImportedAt = "";
}

/// <summary>Google 导表配置（一张资产管所有表，策划可直接改）</summary>
public class GoogleSheetImportConfig : ScriptableObject
{
    public List<GoogleSheetEntry> tables = new List<GoogleSheetEntry>();
}

/// <summary>
/// Google Sheets 导表工具（策划配置在线表格 → 一键同步成 Unity 配表）：
///   · 把每个表格工作表导出为 .xlsx 覆盖到 targetFolder，
///     之后由 ExcelImporterX 自动转换成 [ExcelAsset] ScriptableObject，无需额外步骤
///   · 表格权限需设为「知道链接的人可查看」，否则导出接口会返回登录页
///   · 私有表格 / 国内网络的方案见菜单里的说明，或换 Service Account / CI 中转
/// </summary>
public class GoogleSheetImporterWindow : EditorWindow
{
    const string DefaultFolder = "Assets/各职业卡表";
    const string ConfigPath = DefaultFolder + "/GoogleSheetImportConfig.asset";

    GoogleSheetImportConfig config;
    Vector2 scroll;
    readonly Dictionary<string, string> pasteUrls = new Dictionary<string, string>();

    [MenuItem("Tools/策划配置表/Google 导表")]
    public static void Open()
    {
        GetWindow<GoogleSheetImporterWindow>("Google 导表");
    }

    void OnGUI()
    {
        if (config == null) config = AssetDatabase.LoadAssetAtPath<GoogleSheetImportConfig>(ConfigPath);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Google Sheets → Unity 配表", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "工作流：策划在 Google 表格里编辑（表格权限：知道链接的人可查看）→ 点「导入全部」→ " +
            "xlsx 落到目标文件夹，ExcelImporterX 自动生成 ScriptableObject。\n" +
            "注意：xlsx 文件名 = [ExcelAsset] 类名，表格第 0 行字段名 / 第 1 行类型 / 第 2 行注释。",
            MessageType.Info);

        config = (GoogleSheetImportConfig)EditorGUILayout.ObjectField("配置资产", config, typeof(GoogleSheetImportConfig), false);

        if (config == null)
        {
            if (GUILayout.Button("创建配置资产（" + ConfigPath + "）", GUILayout.Height(28)))
                CreateConfig();
            return;
        }

        EditorGUILayout.Space(4);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("导入全部（启用的）", GUILayout.Height(28))) ImportAll();
            if (GUILayout.Button("添加表", GUILayout.Width(70)))
            {
                Undo.RecordObject(config, "Add Google Sheet Entry");
                config.tables.Add(new GoogleSheetEntry());
                EditorUtility.SetDirty(config);
            }
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        for (int i = 0; i < config.tables.Count; i++)
        {
            DrawEntry(i);
        }
        EditorGUILayout.EndScrollView();
    }

    void DrawEntry(int index)
    {
        GoogleSheetEntry e = config.tables[index];
        EditorGUILayout.Space(6);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        using (new EditorGUILayout.HorizontalScope())
        {
            e.enabled = EditorGUILayout.ToggleLeft(string.IsNullOrEmpty(e.tableName) ? "（新表）" : e.tableName, e.enabled, EditorStyles.boldLabel, GUILayout.Width(160));
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("导入", GUILayout.Width(50)))
            {
                Import(e);
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button("移除", GUILayout.Width(50)))
            {
                Undo.RecordObject(config, "Remove Google Sheet Entry");
                config.tables.RemoveAt(index);
                EditorUtility.SetDirty(config);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                GUIUtility.ExitGUI();
            }
        }

        EditorGUI.BeginChangeCheck();
        e.tableName = EditorGUILayout.TextField("表名（= [ExcelAsset] 类名）", e.tableName);
        e.spreadsheetId = EditorGUILayout.TextField("Spreadsheet ID", e.spreadsheetId);
        e.gid = EditorGUILayout.TextField("工作表 GID", e.gid);
        e.targetFolder = EditorGUILayout.TextField("目标文件夹", e.targetFolder);

        // 粘贴整条链接自动解析 ID / gid
        string key = "paste" + index;
        pasteUrls.TryGetValue(key, out string paste);
        using (new EditorGUILayout.HorizontalScope())
        {
            paste = EditorGUILayout.TextField("粘贴表格链接", paste ?? "");
            pasteUrls[key] = paste;
            if (GUILayout.Button("解析", GUILayout.Width(50)))
            {
                if (ParseSheetUrl(paste, out string id, out string gid))
                {
                    e.spreadsheetId = id;
                    e.gid = gid;
                    ShowNotification(new GUIContent("已解析 ID / gid"));
                }
                else
                {
                    ShowNotification(new GUIContent("链接格式不对"));
                }
            }
        }

        if (!string.IsNullOrEmpty(e.lastImportedAt))
            EditorGUILayout.LabelField("上次导入", e.lastImportedAt);

        if (EditorGUI.EndChangeCheck())
            EditorUtility.SetDirty(config);

        EditorGUILayout.EndVertical();
    }

    // ---------------- 导入 ----------------

    void ImportAll()
    {
        int ok = 0, fail = 0;
        try
        {
            foreach (GoogleSheetEntry e in config.tables)
            {
                if (!e.enabled) continue;
                if (Import(e)) ok++; else fail++;
            }
        }
        finally
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        Debug.Log($"[Google 导表] 完成：成功 {ok} 张，失败 {fail} 张", this);
    }

    bool Import(GoogleSheetEntry e)
    {
        // 1. 基础校验
        if (string.IsNullOrEmpty(e.tableName) || string.IsNullOrEmpty(e.spreadsheetId))
        {
            Debug.LogError($"[Google 导表] 表名 / Spreadsheet ID 为空，跳过：{e.tableName}", this);
            return false;
        }

        if (FindExcelAssetType(e.tableName) == null)
        {
            Debug.LogWarning($"[Google 导表] 找不到名为「{e.tableName}」的 [ExcelAsset] 类，" +
                             "文件仍会下载但不会自动生成资产（xlsx 文件名必须等于类名）", this);
        }

        // 2. 下载（每个 gid 导出成单工作表的 xlsx）
        string url = $"https://docs.google.com/spreadsheets/d/{e.spreadsheetId}/export?format=xlsx&gid={e.gid}";
        byte[] bytes;
        try
        {
            bytes = GoogleSheetDownload.Download(url);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Google 导表] 「{e.tableName}」下载失败：{ex.Message}", this);
            return false;
        }

        // 3. 落盘（覆盖旧表，ExcelImporterX 会在刷新时自动转换）
        string folder = string.IsNullOrEmpty(e.targetFolder) ? DefaultFolder : e.targetFolder;
        if (!folder.StartsWith("Assets"))
        {
            Debug.LogError($"[Google 导表] 目标文件夹必须在 Assets 下：{folder}", this);
            return false;
        }

        Directory.CreateDirectory(folder);
        string path = folder + "/" + e.tableName + ".xlsx";
        File.WriteAllBytes(path, bytes);

        e.lastImportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        EditorUtility.SetDirty(config);

        AssetDatabase.ImportAsset(path);
        Debug.Log($"[Google 导表] 「{e.tableName}」已导入 {path}（{bytes.Length / 1024} KB）", this);
        return true;
    }

    // ---------------- 工具 ----------------

    /// <summary>解析形如 https://docs.google.com/spreadsheets/d/{ID}/edit#gid={gid} 的链接</summary>
    public static bool ParseSheetUrl(string url, out string spreadsheetId, out string gid)
    {
        spreadsheetId = "";
        gid = "0";
        if (string.IsNullOrEmpty(url)) return false;

        // ID：/d/ 后面那段
        int d = url.IndexOf("/d/", StringComparison.OrdinalIgnoreCase);
        if (d < 0) return false;
        int start = d + 3;
        int end = url.IndexOf('/', start);
        spreadsheetId = end > start ? url.Substring(start, end - start) : url.Substring(start);
        if (string.IsNullOrEmpty(spreadsheetId)) return false;

        // gid：#gid= 或 &gid=
        int g = url.IndexOf("gid=", StringComparison.OrdinalIgnoreCase);
        if (g >= 0)
        {
            int gs = g + 4;
            int ge = gs;
            while (ge < url.Length && char.IsDigit(url[ge])) ge++;
            if (ge > gs) gid = url.Substring(gs, ge - gs);
        }

        return true;
    }

    /// <summary>找同名的 [ExcelAsset] 类（验证表名拼写）</summary>
    static Type FindExcelAssetType(string typeName)
    {
        foreach (Type t in TypeCache.GetTypesWithAttribute<ExcelAssetAttribute>())
        {
            if (t.Name == typeName) return t;
        }
        return null;
    }

    void CreateConfig()
    {
        GoogleSheetImportConfig asset = ScriptableObject.CreateInstance<GoogleSheetImportConfig>();

        string folder = Path.GetDirectoryName(ConfigPath);
        if (!AssetDatabase.IsValidFolder(folder))
            Directory.CreateDirectory(folder);

        AssetDatabase.CreateAsset(asset, ConfigPath);
        AssetDatabase.SaveAssets();
        config = asset;
        EditorGUIUtility.PingObject(asset);
    }
}

/// <summary>Google 表格导出下载（公开链接方式）</summary>
public static class GoogleSheetDownload
{
    /// <summary>
    /// 下载导出的 xlsx。返回的是网页（HTML）而不是表格时抛异常 —— 通常是权限没开。
    /// </summary>
    public static byte[] Download(string url)
    {
        // 保险：老运行时默认 TLS 版本可能不够
        System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;

        using (var client = new System.Net.Http.HttpClient())
        {
            client.Timeout = TimeSpan.FromSeconds(30);

            var response = client.GetAsync(url).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
                throw new Exception("HTTP " + (int)response.StatusCode + " " + response.StatusCode);

            string mediaType = response.Content.Headers.ContentType != null
                ? response.Content.Headers.ContentType.MediaType
                : "";
            if (mediaType.Contains("html"))
                throw new Exception("返回的是网页不是 xlsx —— 请把表格权限设为「知道链接的人可查看」");

            return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        }
    }
}
