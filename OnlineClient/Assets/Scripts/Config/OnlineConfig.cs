using System;
using UnityEngine;

/// <summary>
/// 统一网络与同步配置资产（ScriptableObject）：
/// 将分散在 Util.cs / NetworkController / GameModel 中的服务器地址、端口、协议与默认同步参数收口至单资产。
/// 放置于 Assets/Resources/OnlineConfig.asset 或拖入 NetworkController.onlineConfig 即可自动生效；
/// 未创建资产时所有调用自动回退框架原有默认值，100% 兼容既有项目。
/// </summary>
[CreateAssetMenu(fileName = "OnlineConfig", menuName = "OnlineFramework/Online Config")]
public class OnlineConfig : ScriptableObject {
    public const string DefaultResourcesPath = "OnlineConfig";

    [Serializable]
    public class ServerEndpoint {
        [Tooltip("HTTP / WebSocket 主机名或 IP")]
        public string httpHost = "localhost";

        [Tooltip("HTTP / WebSocket 端口")]
        public int httpPort = 8081;

        [Tooltip("服务端 Context Path（需以 / 开头和结尾，如 /OnlineServer/）")]
        public string contextPath = "/OnlineServer/";

        [Tooltip("KCP 使用的纯 IP 地址（禁止填域名）")]
        public string kcpHostIp = "127.0.0.1";

        [Tooltip("KCP 局内同步 UDP 端口")]
        public int matchKcpPort = 50001;

        [Tooltip("KCP 房间信令 UDP 端口")]
        public int roomKcpPort = 50002;

        public string BuildHttpBaseUrl() {
            string host = string.IsNullOrWhiteSpace(httpHost) ? "localhost" : httpHost.Trim();
            int port = httpPort > 0 ? httpPort : 8081;
            string ctx = string.IsNullOrWhiteSpace(contextPath) ? "/OnlineServer/" : contextPath.Trim();
            if (!ctx.StartsWith("/")) {
                ctx = "/" + ctx;
            }
            if (!ctx.EndsWith("/")) {
                ctx += "/";
            }
            return $"http://{host}:{port}{ctx}";
        }
    }

    [Header("默认运行环境")]
    public ServerType defaultServerType = ServerType.Local;
    public NetType defaultNetType = NetType.WebSocket;
    public MatchSyncMode defaultSyncMode = MatchSyncMode.RelayStateOp;

    [Header("单机与调试")]
    [Tooltip("开启后启动流程将跳过远端强更与热更检查，直接进入单机模式")]
    public bool standAlone = false;
    public bool verboseNetLog = false;

    [Header("同步与重连参数")]
    [Min(0.05f)]
    public float sendIntervalSec = 0.1f;
    [Min(1)]
    public int reconnectionTimeout = 144;
    [Min(500)]
    public int maxSyncDelayMs = 4000;

    [Header("多环境地址配置")]
    public ServerEndpoint localEndpoint = new ServerEndpoint {
        httpHost = "localhost",
        httpPort = 8081,
        contextPath = "/OnlineServer/",
        kcpHostIp = "127.0.0.1",
        matchKcpPort = 50001,
        roomKcpPort = 50002
    };

    public ServerEndpoint remoteEndpoint = new ServerEndpoint {
        httpHost = "192.168.1.111",
        httpPort = 8081,
        contextPath = "/OnlineServer/",
        kcpHostIp = "192.168.1.111",
        matchKcpPort = 50001,
        roomKcpPort = 50002
    };

    public ServerEndpoint testEndpoint = new ServerEndpoint {
        httpHost = "192.168.1.111",
        httpPort = 8081,
        contextPath = "/OnlineServer/",
        kcpHostIp = "192.168.1.111",
        matchKcpPort = 50001,
        roomKcpPort = 50002
    };

    private static OnlineConfig _runtimeOverride;
    private static OnlineConfig _cachedResourcesAsset;
    private static bool _resourcesLoaded;

    /// <summary>
    /// 当前生效配置（优先运行时显式覆盖，其次 Resources/OnlineConfig.asset，均无时返回 null）。
    /// </summary>
    public static OnlineConfig Current {
        get {
            if (_runtimeOverride != null) {
                return _runtimeOverride;
            }
            if (!_resourcesLoaded) {
                _resourcesLoaded = true;
                _cachedResourcesAsset = Resources.Load<OnlineConfig>(DefaultResourcesPath);
            }
            return _cachedResourcesAsset;
        }
    }

    public static void SetRuntimeOverride(OnlineConfig config) {
        _runtimeOverride = config;
    }

    public static void ClearCache() {
        _runtimeOverride = null;
        _cachedResourcesAsset = null;
        _resourcesLoaded = false;
    }

    public ServerEndpoint GetEndpoint(ServerType serverType) {
        switch (serverType) {
            case ServerType.Local:
                return localEndpoint;
            case ServerType.Remote:
                return remoteEndpoint;
            case ServerType.TestServer:
                return testEndpoint;
            default:
                return localEndpoint;
        }
    }

    public string GetHttpBaseUrl(ServerType serverType) {
        var ep = GetEndpoint(serverType);
        return ep != null ? ep.BuildHttpBaseUrl() : "http://localhost:8081/OnlineServer/";
    }

    public string GetHost(ServerType serverType) {
        var ep = GetEndpoint(serverType);
        return ep != null && !string.IsNullOrWhiteSpace(ep.httpHost) ? ep.httpHost.Trim() : "localhost";
    }

    public string GetKcpIp(ServerType serverType) {
        var ep = GetEndpoint(serverType);
        return ep != null && !string.IsNullOrWhiteSpace(ep.kcpHostIp) ? ep.kcpHostIp.Trim() : "127.0.0.1";
    }

    public int GetMatchKcpPort(ServerType serverType) {
        var ep = GetEndpoint(serverType);
        return ep != null && ep.matchKcpPort > 0 ? ep.matchKcpPort : RequestUrl.matchKCPPort;
    }

    public int GetRoomKcpPort(ServerType serverType) {
        var ep = GetEndpoint(serverType);
        return ep != null && ep.roomKcpPort > 0 ? ep.roomKcpPort : RequestUrl.matchRoomKCPPort;
    }
}
