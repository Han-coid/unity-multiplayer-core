using System;
using System.IO;
using HybridCLR.Editor.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class FrameworkSetupBuilder {
    [MenuItem("Build/Setup Headless Core & Rebuild HotUpdate")]
    public static void RunBatchSetup() {
        Debug.Log("[FrameworkSetupBuilder] Starting headless core setup...");
        BuildBootstrapScene();
        RemoveLegacyLoginSceneIfPresent();
        ConfigureBuildSettings();
        RebuildHotUpdateDll();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[FrameworkSetupBuilder] Completed headless core setup successfully!");
    }

    private static void BuildBootstrapScene() {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Main Camera
        GameObject camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 1f);
        camGo.AddComponent<AudioListener>();
        camGo.transform.position = new Vector3(0f, 1f, -10f);

        // EventSystem
        GameObject esGo = new GameObject("EventSystem");
        esGo.AddComponent<EventSystem>();
        esGo.AddComponent<StandaloneInputModule>();

        // UIManager (generic layered canvas container)
        GameObject uiMgrGo = new GameObject("UIManager");
        uiMgrGo.layer = LayerMask.NameToLayer("UI");
        Canvas canvas = uiMgrGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = uiMgrGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        uiMgrGo.AddComponent<GraphicRaycaster>();

        UIController uiCtrl = uiMgrGo.AddComponent<UIController>();
        string[] levelNames = Enum.GetNames(typeof(UILevelType));
        uiCtrl.levles = new Transform[levelNames.Length];
        for (int i = 0; i < levelNames.Length; i++) {
            GameObject levelGo = new GameObject(levelNames[i], typeof(RectTransform));
            levelGo.layer = LayerMask.NameToLayer("UI");
            RectTransform rt = levelGo.GetComponent<RectTransform>();
            rt.SetParent(uiMgrGo.transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            if (levelNames[i] == nameof(UILevelType.Prepare)) {
                levelGo.SetActive(false);
            }
            uiCtrl.levles[i] = rt;
        }

        // Core runtime singletons
        GameObject corGo = new GameObject("CoroutineController");
        corGo.AddComponent<CoroutineController>();

        GameObject netGo = new GameObject("NetworkController");
        NetworkController netCtrl = netGo.AddComponent<NetworkController>();
        netCtrl.serverType = ServerType.Local;
        netCtrl.netType = NetType.WebSocket;

        GameObject launchGo = new GameObject("Launch");
        launchGo.AddComponent<Launch>();

        const string sceneDir = "Assets/Scenes";
        if (!Directory.Exists(sceneDir)) {
            Directory.CreateDirectory(sceneDir);
        }
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Bootstrap.unity");
        Debug.Log("[FrameworkSetupBuilder] Saved clean Assets/Scenes/Bootstrap.unity.");
    }

    private static void RemoveLegacyLoginSceneIfPresent() {
        const string oldLoginScene = "Assets/Scenes/Login.unity";
        if (File.Exists(oldLoginScene)) {
            AssetDatabase.DeleteAsset(oldLoginScene);
        }
    }

    private static void ConfigureBuildSettings() {
        EditorBuildSettings.scenes = new[] {
            new EditorBuildSettingsScene("Assets/Scenes/Bootstrap.unity", true)
        };
    }

    private static void RebuildHotUpdateDll() {
        try {
            CompileDllCommand.CompileDllActiveBuildTarget();
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string dllSrc = Path.Combine(Application.dataPath, $"../HybridCLRData/HotUpdateDlls/{target}/HotUpdate.dll");
            if (File.Exists(dllSrc)) {
                string dstDir = Path.Combine(Application.dataPath, "HotUpdateDll");
                if (!Directory.Exists(dstDir)) {
                    Directory.CreateDirectory(dstDir);
                }
                string dstPath = Path.Combine(dstDir, "HotUpdate.dll.bytes");
                File.Copy(dllSrc, dstPath, overwrite: true);
                Debug.Log($"[FrameworkSetupBuilder] Rebuilt and copied HotUpdate.dll.bytes from {dllSrc}.");
            } else {
                Debug.LogWarning($"[FrameworkSetupBuilder] HotUpdate.dll not found at {dllSrc}.");
            }
        } catch (Exception ex) {
            Debug.LogWarning($"[FrameworkSetupBuilder] HybridCLR CompileDll warning: {ex.Message}");
        }
    }
}