using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 修复：Unity Hub 打开本项目时控制台报错
/// 「路径 D:\Rouglike 已包含在某个工作区中」
///
/// 原因：
/// Hub 认为项目连着团结云 / Unity Version Control，每次启动都带启动参数
///     -uvcsCreateWorkspace -uvcsOrganization xxx -uvcsRepository Rouglike
/// com.unity.collab-proxy 的 ProcessHubCommand 收到后会去“创建工作区”，
/// 但项目目录本来就是 Plastic 工作区（.plastic + 已知工作区列表），
/// 于是 InputValidator.CheckWorkspaceExists 判定路径已属于工作区，
/// 直接 Debug.LogError 一句就返回 —— 不做任何实际操作，但每次开项目都会刷一条红色报错。
///
/// 处理：
/// 在插件执行前，把它的「本次会话已执行」标记（SessionState）置为 true，
/// 插件会自己 return，报错不再出现（这两个键就是插件内部用的，见 ProcessHubCommand.cs）。
///
/// 只有项目确实已经是 Plastic 工作区时才拦截：
/// 新建项目、或删掉 .plastic 后，Hub 仍然可以正常下发“创建工作区”命令。
/// 想恢复插件的原始行为：删掉本脚本，或把 BlockHubCreateWorkspace 那行注释掉。
/// </summary>
[InitializeOnLoad]
internal static class PlasticHubCommandGuard
{
    // ProcessHubCommand.cs 中的两个「已执行」标记（2.7.1 前后改过名字，两个都要设）
    const string IS_PROCESS_COMMAND_ALREADY_EXECUTED_KEY =
        "PlasticSCM.ProcessHubCommand.IsAlreadyExecuted";
    const string IS_PROCESS_COMMAND_ALREADY_EXECUTED_OLD_KEY =
        "PlasticSCM.ProcessCommand.IsAlreadyExecuted";

    static PlasticHubCommandGuard()
    {
        // 必须在插件第一次处理（EditorApplication.update）之前设好，
        // 所以放在 [InitializeOnLoad] 的静态构造里执行
        BlockHubCreateWorkspace();
    }

    static void BlockHubCreateWorkspace()
    {
        // 本次会话已经拦截过（域重载后 SessionState 还在），不用再设、也不用再刷日志
        if (SessionState.GetBool(IS_PROCESS_COMMAND_ALREADY_EXECUTED_KEY, false)) return;

        string projectPath = GetProjectPath();

        if (!IsExistingWorkspace(projectPath)) return;

        SessionState.SetBool(IS_PROCESS_COMMAND_ALREADY_EXECUTED_KEY, true);
        SessionState.SetBool(IS_PROCESS_COMMAND_ALREADY_EXECUTED_OLD_KEY, true);

        Debug.Log($"[PlasticHubCommandGuard] {projectPath} 已是 Plastic 工作区，已跳过 Hub 下发的创建工作区命令（-uvcsCreateWorkspace）。");
    }

    // 项目根目录 = Application.dataPath 的上一级
    static string GetProjectPath()
    {
        DirectoryInfo parent = Directory.GetParent(Application.dataPath);
        return parent != null ? parent.FullName : Directory.GetCurrentDirectory();
    }

    // 判断项目目录是不是一个（已存在的）Plastic 工作区
    static bool IsExistingWorkspace(string projectPath)
    {
        if (string.IsNullOrEmpty(projectPath)) return false;

        // 1) 目录里有 .plastic\plastic.workspace，它本身就是工作区
        if (File.Exists(Path.Combine(projectPath, ".plastic", "plastic.workspace")))
            return true;

        // 2) Plastic 的「已知工作区」列表里登记过这个路径
        return IsInKnownWorkspaces(projectPath);
    }

    // 读 %LOCALAPPDATA%\plastic4\plastic.workspaces（表头两行以 // 开头，其余为 ID、名称、路径，Tab 分隔）
    static bool IsInKnownWorkspaces(string projectPath)
    {
        string registryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "plastic4", "plastic.workspaces");

        if (!File.Exists(registryPath)) return false;

        try
        {
            foreach (string line in File.ReadAllLines(registryPath))
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//")) continue;

                string[] columns = line.Split('\t');
                if (columns.Length < 3) continue;

                if (IsSamePath(columns[2], projectPath)) return true;
            }
        }
        catch (Exception)
        {
            // 读不到就当没有：工作区判定交给插件自己处理，不会误拦截
        }

        return false;
    }

    static bool IsSamePath(string left, string right)
    {
        return string.Equals(
            (left ?? string.Empty).TrimEnd('\\', '/'),
            (right ?? string.Empty).TrimEnd('\\', '/'),
            StringComparison.OrdinalIgnoreCase);
    }
}
