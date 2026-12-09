using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 主相机 + UI 相机 双相机配置（内置渲染管线：靠 Depth 叠加，UI 相机 Clear Flags = Depth only）。
///
/// 菜单：
///   Tools/相机/只检查（不改动）          —— 打印当前场景和 UI 预制体里不符合约定的地方
///   Tools/相机/配置主相机+UI相机         —— 按下面的约定改好，之后 Ctrl+S 保存场景
///
/// 约定：
///   主相机（Tag = MainCamera）：正交，渲染除 UI 层外的所有层，Depth 最低，自己清屏（Skybox / Solid Color）。
///   UI 相机（名字含 UICamera）：只渲染 UI 层，Depth 比主相机高，Clear Flags = Depth only，正交，关掉 AudioListener。
///   场景里所有根 Canvas：Screen Space - Camera，指向 UI 相机，带 GraphicRaycaster，整棵子树放 UI 层。
///   Assets/Prefabs/UI 下的 UI 预制体整棵放 UI 层；UnitPlayer 等场景物体不放 UI 层。
///   场景里没有 UI 相机（比如 StartScene 只有一个相机、全是 UI）时保持 Overlay，不改。
/// </summary>
public static class CameraStackSetup
{
    const string UIPrefabFolder = "Assets/Prefabs/UI";
    static readonly string[] WorldPrefabs = { "Assets/Prefabs/UnitPlayer/UnitPlayer.prefab" };

    [MenuItem("Tools/相机/只检查（不改动）")]
    static void CheckOnly() => Run(false);

    [MenuItem("Tools/相机/配置主相机+UI相机")]
    static void Apply()
    {
        if (!EditorUtility.DisplayDialog("配置主相机 + UI 相机",
                "会修改当前打开的场景和 Assets/Prefabs/UI 下的预制体（Layer）。\n场景改动可 Ctrl+Z 撤销，预制体改动会直接保存。\n继续？",
                "继续", "取消"))
            return;
        Run(true);
    }

    static void Run(bool apply)
    {
        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0)
        {
            Debug.LogError("[CameraStackSetup] 项目里没有名为 UI 的 Layer");
            return;
        }

        var log = new StringBuilder();
        log.AppendLine(apply ? "[CameraStackSetup] 已修改：" : "[CameraStackSetup] 检查结果（未修改）：");

        FixPrefabs(uiLayer, apply, log);
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
        {
            var scene = EditorSceneManager.GetSceneAt(i);
            if (scene.isLoaded) FixScene(scene, uiLayer, apply, log);
        }

        if (apply) AssetDatabase.SaveAssets();
        Debug.Log(log.ToString());
        if (apply) Debug.Log("[CameraStackSetup] 场景已标记为修改，请 Ctrl+S 保存场景。");
    }

    // ---------------- 预制体 ----------------

    static void FixPrefabs(int uiLayer, bool apply, StringBuilder log)
    {
        // 被嵌套的预制体先处理，外层预制体就不会多出 Layer 覆盖
        var uiPaths = AssetDatabase.FindAssets("t:Prefab", new[] { UIPrefabFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => AssetDatabase.GetDependencies(p, true).Count(d => d.EndsWith(".prefab")))
            .ToList();

        foreach (string path in uiPaths)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            // 只处理 UI 预制体（根节点是 RectTransform）；UIcl / UiLink 这类管理器节点不管
            if (asset == null || !(asset.transform is RectTransform)) continue;
            if (CountWrongLayer(asset.transform, t => t.gameObject.layer != uiLayer) == 0) continue;

            EditPrefab(path, apply, log, root =>
                SetLayerRecursive(root.transform, uiLayer, log, $"{path}", t => t.gameObject.layer != uiLayer));
        }

        foreach (string path in WorldPrefabs)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) continue;
            if (CountWrongLayer(asset.transform, t => t.gameObject.layer == uiLayer) == 0) continue;

            // 场景物体不该在 UI 层，否则主相机去掉 UI 层后可能看不到它
            EditPrefab(path, apply, log, root =>
                SetLayerRecursive(root.transform, 0, log, $"{path}", t => t.gameObject.layer == uiLayer));
        }
    }

    static int CountWrongLayer(Transform root, System.Func<Transform, bool> wrong)
    {
        return root.GetComponentsInChildren<Transform>(true).Count(wrong);
    }

    static void EditPrefab(string path, bool apply, StringBuilder log, System.Action<GameObject> edit)
    {
        if (!apply)
        {
            // 只检查：在资源对象上跑一遍，但不落盘（SetLayerRecursive 在 apply=false 时不改值）
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            s_apply = false;
            edit(asset);
            return;
        }

        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            s_apply = true;
            edit(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static bool s_apply;

    static void SetLayerRecursive(Transform root, int layer, StringBuilder log, string where, System.Func<Transform, bool> wrong)
    {
        var wrongOnes = root.GetComponentsInChildren<Transform>(true).Where(wrong).ToList();
        if (wrongOnes.Count == 0) return;

        string sample = string.Join(", ", wrongOnes.Take(5).Select(t => t.name));
        log.AppendLine($"  {where}: {wrongOnes.Count} 个节点 Layer → {LayerMask.LayerToName(layer)}（如 {sample}{(wrongOnes.Count > 5 ? " …" : "")}）");

        if (!s_apply) return;
        foreach (var t in wrongOnes)
        {
            if (t.gameObject.scene.IsValid()) Undo.RecordObject(t.gameObject, "Set UI Layer");
            t.gameObject.layer = layer;
        }
    }

    // ---------------- 场景 ----------------

    static void FixScene(UnityEngine.SceneManagement.Scene scene, int uiLayer, bool apply, StringBuilder log)
    {
        s_apply = apply;
        log.AppendLine($"== 场景 {scene.name}");
        bool changed = false;

        var roots = scene.GetRootGameObjects();
        var cams = roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).ToList();
        var canvases = roots.SelectMany(r => r.GetComponentsInChildren<Canvas>(true)).ToList();

        Camera uiCam = cams.FirstOrDefault(IsUICamera);
        Camera mainCam = cams.FirstOrDefault(c => c != uiCam && c.CompareTag("MainCamera"))
                         ?? cams.FirstOrDefault(c => c != uiCam && c.name.ToLower().Replace(" ", "").Contains("main"));

        if (mainCam == null)
        {
            log.AppendLine("  没找到主相机（Tag=MainCamera），跳过");
            return;
        }

        if (uiCam == null)
        {
            log.AppendLine($"  只有主相机 {mainCam.name}，没有 UI 相机：Canvas 保持 Screen Space - Overlay，不改");
            changed |= CheckEventSystem(roots, log);
            return;
        }

        // ---- 主相机 ----
        int uiBit = 1 << uiLayer;
        if (!mainCam.CompareTag("MainCamera"))
        {
            log.AppendLine($"  主相机 {mainCam.name}: Tag → MainCamera（Camera.main 靠它）");
            if (apply) { Undo.RecordObject(mainCam.gameObject, "Camera Setup"); mainCam.tag = "MainCamera"; }
            changed = true;
        }
        if ((mainCam.cullingMask & uiBit) != 0)
        {
            log.AppendLine($"  主相机 {mainCam.name}: Culling Mask 去掉 UI 层");
            if (apply) { Undo.RecordObject(mainCam, "Camera Setup"); mainCam.cullingMask &= ~uiBit; }
            changed = true;
        }
        if (mainCam.clearFlags == CameraClearFlags.Depth || mainCam.clearFlags == CameraClearFlags.Nothing)
        {
            log.AppendLine($"  主相机 {mainCam.name}: Clear Flags {mainCam.clearFlags} → Solid Color（最底层相机要自己清屏）");
            if (apply) { Undo.RecordObject(mainCam, "Camera Setup"); mainCam.clearFlags = CameraClearFlags.SolidColor; }
            changed = true;
        }
        if (!mainCam.orthographic)
        {
            // 2D 俯视角用正交；UiPlayerPanelcs 的拉近也只改 orthographicSize
            log.AppendLine($"  主相机 {mainCam.name}: Projection → Orthographic（Size 保持 {mainCam.orthographicSize}）");
            if (apply) { Undo.RecordObject(mainCam, "Camera Setup"); mainCam.orthographic = true; }
            changed = true;
        }

        // ---- UI 相机 ----
        if (uiCam.CompareTag("MainCamera"))
        {
            log.AppendLine($"  UI 相机 {uiCam.name}: Tag MainCamera → Untagged（否则 Camera.main 可能拿到它）");
            if (apply) { Undo.RecordObject(uiCam.gameObject, "Camera Setup"); uiCam.tag = "Untagged"; }
            changed = true;
        }
        if (uiCam.clearFlags != CameraClearFlags.Depth)
        {
            log.AppendLine($"  UI 相机 {uiCam.name}: Clear Flags {uiCam.clearFlags} → Depth only（不然会把主相机画面盖掉）");
            if (apply) { Undo.RecordObject(uiCam, "Camera Setup"); uiCam.clearFlags = CameraClearFlags.Depth; }
            changed = true;
        }
        if (uiCam.cullingMask != uiBit)
        {
            log.AppendLine($"  UI 相机 {uiCam.name}: Culling Mask → 只有 UI");
            if (apply) { Undo.RecordObject(uiCam, "Camera Setup"); uiCam.cullingMask = uiBit; }
            changed = true;
        }
        if (uiCam.depth <= mainCam.depth)
        {
            log.AppendLine($"  UI 相机 {uiCam.name}: Depth {uiCam.depth} → {mainCam.depth + 1}（要比主相机后画）");
            if (apply) { Undo.RecordObject(uiCam, "Camera Setup"); uiCam.depth = mainCam.depth + 1; }
            changed = true;
        }
        if (!uiCam.orthographic)
        {
            log.AppendLine($"  UI 相机 {uiCam.name}: Projection → Orthographic（UI 不需要透视）");
            if (apply) { Undo.RecordObject(uiCam, "Camera Setup"); uiCam.orthographic = true; }
            changed = true;
        }
        var uiListener = uiCam.GetComponent<AudioListener>();
        if (uiListener != null && uiListener.enabled && mainCam.GetComponent<AudioListener>() != null)
        {
            log.AppendLine($"  UI 相机 {uiCam.name}: 关闭 AudioListener（场景里只能有一个）");
            if (apply) { Undo.RecordObject(uiListener, "Camera Setup"); uiListener.enabled = false; }
            changed = true;
        }

        // ---- Canvas ----
        foreach (var canvas in canvases)
        {
            if (!IsRootCanvas(canvas)) continue;

            if (canvas.renderMode == RenderMode.WorldSpace)
            {
                log.AppendLine($"  Canvas {canvas.name}: World Space，属于场景世界，由主相机渲染，不改");
                continue;
            }

            if (canvas.renderMode != RenderMode.ScreenSpaceCamera || canvas.worldCamera != uiCam)
            {
                log.AppendLine($"  Canvas {canvas.name}: {canvas.renderMode} → Screen Space - Camera，Render Camera = {uiCam.name}");
                if (apply)
                {
                    Undo.RecordObject(canvas, "Canvas Setup");
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = uiCam;
                }
                changed = true;
            }
            if (canvas.planeDistance <= uiCam.nearClipPlane || canvas.planeDistance >= uiCam.farClipPlane)
            {
                float d = Mathf.Clamp(100f, uiCam.nearClipPlane + 1f, uiCam.farClipPlane - 1f);
                log.AppendLine($"  Canvas {canvas.name}: Plane Distance {canvas.planeDistance} 超出 UI 相机裁剪范围 → {d}");
                if (apply) { Undo.RecordObject(canvas, "Canvas Setup"); canvas.planeDistance = d; }
                changed = true;
            }
            if (canvas.GetComponent<GraphicRaycaster>() == null)
            {
                log.AppendLine($"  Canvas {canvas.name}: 补 GraphicRaycaster（没有它 UI 点不了）");
                if (apply) Undo.AddComponent<GraphicRaycaster>(canvas.gameObject);
                changed = true;
            }

            int before = log.Length;
            SetLayerRecursive(canvas.transform, uiLayer, log, $"场景 Canvas {canvas.name}", t => t.gameObject.layer != uiLayer);
            changed |= log.Length != before;
        }

        // ---- UI 层里不该有的场景物体 ----
        var strays = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true))
            .Where(t => t.gameObject.layer == uiLayer && t.GetComponentInParent<Canvas>(true) == null && t.GetComponent<Camera>() == null)
            .ToList();
        foreach (var t in strays)
        {
            log.AppendLine($"  场景物体 {t.name} 在 UI 层但不在 Canvas 下 → Default（主相机看不到 UI 层）");
            if (apply) { Undo.RecordObject(t.gameObject, "Set Layer"); t.gameObject.layer = 0; }
            changed = true;
        }

        changed |= CheckEventSystem(roots, log);

        if (!changed) log.AppendLine("  已符合约定，无需修改");
        if (apply && changed) EditorSceneManager.MarkSceneDirty(scene);
    }

    static bool CheckEventSystem(GameObject[] roots, StringBuilder log)
    {
        var systems = roots.SelectMany(r => r.GetComponentsInChildren<EventSystem>(true)).ToList();
        if (systems.Count == 0)
        {
            log.AppendLine("  ⚠ 场景里没有 EventSystem：UI 点不了。GameObject/UI/Event System 加一个");
            return false;
        }
        if (systems.Count > 1)
            log.AppendLine($"  ⚠ 场景里有 {systems.Count} 个 EventSystem，运行时只有一个生效，建议删到一个");
        foreach (var es in systems)
        {
            var modules = es.GetComponents<BaseInputModule>();
            if (modules.Length == 0)
                log.AppendLine($"  ⚠ EventSystem {es.name} 没有 Input Module：UI 点不了");
            else if (modules.Length > 1)
                log.AppendLine($"  ⚠ EventSystem {es.name} 挂了 {modules.Length} 个 Input Module，只留一个");
        }
        return false;
    }

    static bool IsUICamera(Camera c)
    {
        string n = c.name.ToLower().Replace(" ", "").Replace("_", "");
        return n.Contains("uicamera") || n.Contains("uicam");
    }

    static bool IsRootCanvas(Canvas canvas)
    {
        var parent = canvas.transform.parent;
        return parent == null || parent.GetComponentInParent<Canvas>(true) == null;
    }
}
