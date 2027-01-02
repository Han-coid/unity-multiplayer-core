using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using Utils;
using Debug = UnityEngine.Debug;

/// <summary>
/// OnlineFramework 开发者工作台（纯 Editor 工具，不进游戏包体）：
/// 1) 环境一键体检与修复（RunInBackground / BuildSettings / OnlineConfig / KCP IP / Addressables / HybridCLR）
/// 2) 服务端 HTTP 连通性自检（异步探测 v1/ForcedUpdating 并给出排错提示）
/// 3) 可选最小联机测试沙盒一键生成与清理（位于 Assets/Samples/QuickTest，绝不污染 Bootstrap.unity）
/// </summary>
public class OnlineFrameworkWorkbenchWindow : EditorWindow {
    private const string BootstrapScenePath = "Assets/Scenes/Bootstrap.unity";
    private const string OnlineConfigAssetPath = "Assets/Resources/OnlineConfig.asset";
    private const string QuickTestDir = "Assets/Samples/QuickTest";
    private const string QuickTestScriptPath = QuickTestDir + "/QuickOnlineTestEntry.cs";

    private Vector2 _scroll;
    private ServerType _probeServer = ServerType.Local;
    private string _probeStatus = "尚未检测";
    private bool _probing;
    private UnityWebRequest _activeProbeReq;
    private Stopwatch _probeWatch;

    private readonly List<CheckItem> _checks = new List<CheckItem>();

    private sealed class CheckItem {
        public string Title;
        public bool Passed;
        public bool IsWarning;
        public string Detail;
        public string FixLabel;
        public Action FixAction;
    }

    [MenuItem("OnlineFramework/Workbench (开发者工作台)", false, 0)]
    public static void Open() {
        var win = GetWindow<OnlineFrameworkWorkbenchWindow>("OnlineFramework Workbench");
        win.minSize = new Vector2(540, 560);
        win.RunHealthChecks();
        win.Show();
    }

    private void OnEnable() {
        RunHealthChecks();
    }

    private void OnDisable() {
        CancelActiveProbe();
    }

    private void OnGUI() {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        GUILayout.Space(6);
        EditorGUILayout.LabelField("OnlineFramework Core 开发者工作台", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "集中提供环境一键体检、服务端连通性探测，以及基于 OnlineAPI 的可选联机测试沙盒生成与清理。",
            MessageType.Info);

        DrawHealthCheckSection();
        GUILayout.Space(10);
        DrawConnectivitySection();
        GUILayout.Space(10);
        DrawQuickSandboxSection();

        EditorGUILayout.EndScrollView();
    }

    private void DrawHealthCheckSection() {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("1. 环境一键体检", EditorStyles.boldLabel);
        if (GUILayout.Button("重新体检", GUILayout.Width(90))) {
            RunHealthChecks();
        }
        EditorGUILayout.EndHorizontal();

        GUILayout.Space(4);
        for (int i = 0; i < _checks.Count; i++) {
            var item = _checks[i];
            EditorGUILayout.BeginHorizontal();
            string icon = item.Passed ? "[OK]" : (item.IsWarning ? "[WARN]" : "[FAIL]");
            var prevColor = GUI.contentColor;
            GUI.contentColor = item.Passed
                ? new Color(0.35f, 0.9f, 0.45f)
                : (item.IsWarning ? new Color(1f, 0.8f, 0.3f) : new Color(1f, 0.45f, 0.45f));
            EditorGUILayout.LabelField(icon, EditorStyles.boldLabel, GUILayout.Width(52));
            GUI.contentColor = prevColor;

            EditorGUILayout.BeginVertical();
            EditorGUILayout.LabelField(item.Title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(item.Detail, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();

            if (!item.Passed && item.FixAction != null) {
                if (GUILayout.Button(string.IsNullOrEmpty(item.FixLabel) ? "一键修复" : item.FixLabel, GUILayout.Width(120))) {
                    item.FixAction.Invoke();
                    RunHealthChecks();
                }
            }
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(4);
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawConnectivitySection() {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("2. 服务端连通性自检", EditorStyles.boldLabel);

        _probeServer = (ServerType)EditorGUILayout.EnumPopup("目标环境 (ServerType)", _probeServer);
        string baseUrl = Util.GetServerBaseUrl(_probeServer);
        string kcpIp = Util.GetServerHostIP(_probeServer);
        int matchPort = Util.GetMatchKcpPort(_probeServer);
        int roomPort = Util.GetRoomKcpPort(_probeServer);

        EditorGUILayout.LabelField("HTTP / WS 根地址", baseUrl);
        EditorGUILayout.LabelField("KCP 目标", $"{kcpIp} (Match:{matchPort}, Room:{roomPort})");

        EditorGUILayout.BeginHorizontal();
        EditorGUI.BeginDisabledGroup(_probing);
        if (GUILayout.Button(_probing ? "探测中..." : "测试服务端连通性 (POST v1/ForcedUpdating)")) {
            StartConnectivityProbe(baseUrl);
        }
        EditorGUI.EndDisabledGroup();
        if (GUILayout.Button("复制零 MySQL 起服命令", GUILayout.Width(170))) {
            EditorGUIUtility.systemCopyBuffer =
                "java -jar OnlineServer/target/online_server.jar --spring.profiles.active=memory";
            Debug.Log("[OnlineFramework] Copied zero-MySQL server start command to clipboard.");
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(_probeStatus, _probing ? MessageType.Info : MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private void DrawQuickSandboxSection() {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("3. 可选联机测试沙盒（不修改 Bootstrap.unity）", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "在 Assets/Samples/QuickTest/ 下生成基于 OnlineAPI 的最小联机测试脚本与 URP 材质，测完可一键清理。",
            EditorStyles.wordWrappedMiniLabel);

        bool exists = Directory.Exists(QuickTestDir);
        EditorGUILayout.LabelField("当前状态", exists ? $"已存在 ({QuickTestDir})" : "未生成（保持纯净底座）");

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("生成最小测试沙盒脚本")) {
            GenerateQuickTestSandbox();
        }
        EditorGUI.BeginDisabledGroup(!exists);
        if (GUILayout.Button("一键清理测试沙盒")) {
            CleanQuickTestSandbox();
        }
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void RunHealthChecks() {
        _checks.Clear();

        // 1) Run In Background
        bool runInBg = PlayerSettings.runInBackground;
        _checks.Add(new CheckItem {
            Title = "Run In Background（双开联机必需）",
            Passed = runInBg,
            Detail = runInBg
                ? "已开启（切换窗口后后台客户端仍正常收发心跳与同步）。"
                : "未开启！本机双开 .exe 时未聚焦窗口会暂停，超过 MaxSyncDelay 会被剔除。",
            FixLabel = "一键开启",
            FixAction = () => {
                PlayerSettings.runInBackground = true;
                Debug.Log("[OnlineFramework] Enabled PlayerSettings.runInBackground = true.");
            }
        });

        // 2) Bootstrap.unity in Build Settings
        bool bootstrapInBuild = false;
        foreach (var s in EditorBuildSettings.scenes) {
            if (s.enabled && string.Equals(s.path, BootstrapScenePath, StringComparison.OrdinalIgnoreCase)) {
                bootstrapInBuild = true;
                break;
            }
        }
        _checks.Add(new CheckItem {
            Title = "Build Settings 包含 Bootstrap.unity",
            Passed = bootstrapInBuild,
            Detail = bootstrapInBuild
                ? "已启用 Assets/Scenes/Bootstrap.unity。"
                : "Build Settings 未启用 Assets/Scenes/Bootstrap.unity，打出的独立包无法启动框架。",
            FixLabel = "一键加入",
            FixAction = () => {
                var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
                list.RemoveAll(s => string.Equals(s.path, BootstrapScenePath, StringComparison.OrdinalIgnoreCase));
                list.Insert(0, new EditorBuildSettingsScene(BootstrapScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
                Debug.Log("[OnlineFramework] Added Assets/Scenes/Bootstrap.unity to Build Settings.");
            }
        });

        // 3) OnlineConfig.asset & KCP IP check
        var cfg = AssetDatabase.LoadAssetAtPath<OnlineConfig>(OnlineConfigAssetPath);
        if (cfg == null) {
            _checks.Add(new CheckItem {
                Title = "OnlineConfig.asset 统一配置资产",
                Passed = false,
                IsWarning = true,
                Detail = "尚未创建 Assets/Resources/OnlineConfig.asset（当前使用 Util.cs 内置默认值）。建议创建以在 Inspector 统一管理多环境与默认模式。",
                FixLabel = "一键创建",
                FixAction = OnlineConfigMenu.CreateOrSelectOnlineConfig
            });
        } else {
            bool localIpOk = IsValidIpv4(cfg.localEndpoint != null ? cfg.localEndpoint.kcpHostIp : "");
            bool remoteIpOk = IsValidIpv4(cfg.remoteEndpoint != null ? cfg.remoteEndpoint.kcpHostIp : "");
            bool ipsOk = localIpOk && remoteIpOk;
            _checks.Add(new CheckItem {
                Title = "OnlineConfig.asset 与 KCP 纯 IP 校验",
                Passed = ipsOk,
                IsWarning = !ipsOk,
                Detail = ipsOk
                    ? $"配置有效：Local={cfg.GetHttpBaseUrl(ServerType.Local)} (KCP {cfg.GetKcpIp(ServerType.Local)})，默认模式={cfg.defaultSyncMode}。"
                    : "检测到 OnlineConfig 中的 kcpHostIp 不是合法纯 IPv4 地址（KCP 禁止填 localhost 或域名）。",
                FixLabel = "定位配置",
                FixAction = OnlineConfigMenu.CreateOrSelectOnlineConfig
            });
        }

        // 4) Addressables build artifacts
        string aaRoot = Path.Combine(Directory.GetCurrentDirectory(), "Library", "com.unity.addressables", "aa");
        bool hasAaBuild = Directory.Exists(aaRoot) &&
                          Directory.GetFiles(aaRoot, "catalog.json", SearchOption.AllDirectories).Length > 0;
        _checks.Add(new CheckItem {
            Title = "Addressables 资源构建产物",
            Passed = hasAaBuild,
            IsWarning = !hasAaBuild,
            Detail = hasAaBuild
                ? "已检测到 Addressables 构建产物（catalog.json），可直接打独立 .exe。"
                : "尚未检测到 Addressables 构建产物；打包独立 .exe 前必须先构建，否则启动会在 AssetsUpdateState 卡死。",
            FixLabel = "构建 Addressables",
            FixAction = TriggerAddressablesBuild
        });

        // 5) HybridCLR / Scripting Backend consistency
        var backend = PlayerSettings.GetScriptingBackend(EditorUserBuildSettings.selectedBuildTargetGroup);
        bool hybridClrEnabled = IsHybridClrEnabledInSettings();
        bool backendOk = !hybridClrEnabled || backend == ScriptingImplementation.IL2CPP;
        _checks.Add(new CheckItem {
            Title = "HybridCLR 与脚本后端一致性",
            Passed = backendOk,
            IsWarning = !backendOk,
            Detail = backendOk
                ? $"当前后端={backend}，HybridCLR={(hybridClrEnabled ? "启用" : "关闭")}，配置一致。"
                : $"当前后端为 {backend}，但 HybridCLRSettings.asset 处于启用状态；若临时用 Mono 打包请先在 HybridCLR → Settings 关闭 Enable。"
        });

        // 6) Bootstrap.unity entry listener scan
        int listenerCount = CountLoginStartListenersInScripts();
        bool listenersOk = listenerCount <= 1;
        _checks.Add(new CheckItem {
            Title = "入口事件监听冲突检查（LoginSuccEvent / MatchRoomStartEvent）",
            Passed = listenersOk,
            IsWarning = !listenersOk,
            Detail = listenersOk
                ? $"扫描 Assets/Scripts 发现 {listenerCount} 处业务入口监听，无多入口冲突。"
                : $"扫描 Assets/Scripts 发现 {listenerCount} 个脚本同时注册 LoginSuccEvent/MatchRoomStartEvent，请确认 Bootstrap.unity 未同时挂载多个测试入口。"
        });
    }

    private static bool IsValidIpv4(string raw) {
        if (string.IsNullOrWhiteSpace(raw)) {
            return false;
        }
        return IPAddress.TryParse(raw.Trim(), out var ip) &&
               ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
    }

    private static bool IsHybridClrEnabledInSettings() {
        string settingsPath = Path.Combine(Directory.GetCurrentDirectory(), "ProjectSettings", "HybridCLRSettings.asset");
        if (!File.Exists(settingsPath)) {
            return false;
        }
        try {
            string text = File.ReadAllText(settingsPath);
            return text.Contains("enable: 1");
        } catch {
            return false;
        }
    }

    private static int CountLoginStartListenersInScripts() {
        string scriptsRoot = Path.Combine(Application.dataPath, "Scripts");
        if (!Directory.Exists(scriptsRoot)) {
            return 0;
        }
        int count = 0;
        foreach (string file in Directory.GetFiles(scriptsRoot, "*.cs", SearchOption.AllDirectories)) {
            string normalized = file.Replace('\\', '/');
            if (normalized.EndsWith("/OnlineAPI.cs", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }
            try {
                string txt = File.ReadAllText(file);
                if (txt.Contains("RegisterEvent<LoginSuccEvent>") || txt.Contains("RegisterEvent<MatchRoomStartEvent>")) {
                    count++;
                }
            } catch {
            }
        }
        return count;
    }

    private static void TriggerAddressablesBuild() {
        try {
            Type settingsType = Type.GetType(
                "UnityEditor.AddressableAssets.Settings.AddressableAssetSettings, Unity.Addressables.Editor");
            if (settingsType == null) {
                Debug.LogWarning("[OnlineFramework] Addressables Editor assembly not found. Build via Window -> Asset Management -> Addressables -> Groups.");
                return;
            }
            MethodInfo buildMethod = settingsType.GetMethod("BuildPlayerContent", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (buildMethod != null) {
                buildMethod.Invoke(null, null);
                Debug.Log("[OnlineFramework] Addressables BuildPlayerContent completed.");
            }
        } catch (Exception ex) {
            Debug.LogError("[OnlineFramework] Addressables build failed: " + ex.Message);
        }
    }

    private void StartConnectivityProbe(string baseUrl) {
        CancelActiveProbe();
        string url = baseUrl + RequestUrl.forcedUpdatingUrl;
        byte[] body = Encoding.UTF8.GetBytes("{\"platform\":\"PC\",\"version\":\"1.0.0\"}");

        _activeProbeReq = new UnityWebRequest(url, "POST");
        _activeProbeReq.uploadHandler = new UploadHandlerRaw(body) { contentType = "application/json" };
        _activeProbeReq.downloadHandler = new DownloadHandlerBuffer();
        _activeProbeReq.timeout = 5;
        _activeProbeReq.SendWebRequest();

        _probeWatch = Stopwatch.StartNew();
        _probing = true;
        _probeStatus = $"正在探测 {url} ...";
        EditorApplication.update += PollConnectivityProbe;
    }

    private void PollConnectivityProbe() {
        if (_activeProbeReq == null) {
            EditorApplication.update -= PollConnectivityProbe;
            _probing = false;
            return;
        }
        if (!_activeProbeReq.isDone) {
            return;
        }

        EditorApplication.update -= PollConnectivityProbe;
        _probeWatch?.Stop();
        long ms = _probeWatch != null ? _probeWatch.ElapsedMilliseconds : 0;

        if (_activeProbeReq.result == UnityWebRequest.Result.Success && _activeProbeReq.responseCode == 200) {
            string resp = _activeProbeReq.downloadHandler != null ? _activeProbeReq.downloadHandler.text : "";
            _probeStatus = $"连通成功! HTTP 200 ({ms} ms)\n响应: {resp}";
        } else {
            _probeStatus =
                $"连通失败 ({ms} ms): {_activeProbeReq.error} (HTTP {_activeProbeReq.responseCode})\n" +
                "排查建议:\n" +
                "1) 确认服务端已启动（本机零 MySQL 一键启动: java -jar OnlineServer/target/online_server.jar --spring.profiles.active=memory）\n" +
                "2) 若开启了 VPN/系统代理，请将 127.0.0.1;localhost;192.168.* 加入代理绕过列表。";
        }

        _activeProbeReq.Dispose();
        _activeProbeReq = null;
        _probing = false;
        Repaint();
    }

    private void CancelActiveProbe() {
        EditorApplication.update -= PollConnectivityProbe;
        if (_activeProbeReq != null) {
            _activeProbeReq.Dispose();
            _activeProbeReq = null;
        }
        _probing = false;
    }

    private void GenerateQuickTestSandbox() {
        if (!Directory.Exists(QuickTestDir)) {
            Directory.CreateDirectory(QuickTestDir);
        }

        const string sampleCode = @"using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 由 OnlineFramework Workbench 自动生成的最小联机测试脚本（演示 OnlineAPI 极简接入）。
/// 可挂载到任意临时测试场景，使用完毕后可在 Workbench 一键清理。
/// </summary>
public class QuickOnlineTestEntry : MonoBehaviour {
    public MatchSyncMode syncMode = MatchSyncMode.RelayStateOp;
    public string roomId = ""1001"";
    private string _userName;

    private async void Start() {
        _userName = ""quick_"" + Random.Range(1000, 9999);
        var ready = await OnlineAPI.WaitForReadyAsync();
        if (!ready.Success) {
            Debug.LogError(""[QuickTest] WaitForReady failed: "" + ready.Error);
            return;
        }

        OnlineAPI.SetSyncMode(syncMode);
        var reg = await OnlineAPI.RegisterAsync(_userName, ""123456"");
        if (!reg.Success) {
            Debug.LogError(""[QuickTest] Register failed: "" + reg.Error);
            return;
        }

        Debug.Log($""[QuickTest] Logged in: uid={reg.Data.uid}, name={reg.Data.name}, mode={OnlineAPI.CurrentSyncMode}"");
        OnlineAPI.OnMatchStart += info => Debug.Log($""[QuickTest] Match started cid={info.cid}"");
        OnlineAPI.OnTurnStateChanged += e => Debug.Log($""[QuickTest] Turn #{e.state.turnNo}, myTurn={e.isMyTurn}"");
        OnlineAPI.OnReconnected += e => Debug.Log($""[QuickTest] Reconnected cid={e.cid}"");
    }
}
";
        File.WriteAllText(QuickTestScriptPath, sampleCode, new UTF8Encoding(false));
        AssetDatabase.Refresh();
        var scriptAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(QuickTestScriptPath);
        if (scriptAsset != null) {
            Selection.activeObject = scriptAsset;
            EditorGUIUtility.PingObject(scriptAsset);
        }
        Debug.Log($"[OnlineFramework] Generated quick test sandbox at {QuickTestScriptPath}");
    }

    private void CleanQuickTestSandbox() {
        if (AssetDatabase.IsValidFolder(QuickTestDir)) {
            AssetDatabase.DeleteAsset(QuickTestDir);
            AssetDatabase.Refresh();
            Debug.Log($"[OnlineFramework] Cleaned quick test sandbox: {QuickTestDir}");
        }
    }
}
