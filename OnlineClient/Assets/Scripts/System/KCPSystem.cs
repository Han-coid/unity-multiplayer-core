using System;
using System.Text;
using UnityEngine;
using QFramework;
using KcpCSharp;
using LitJson;
using Utils;

public enum KCPState : ushort {
    Connecting = 0,
    Open = 1,
    Closing = 2,
    Closed = 3
}

public interface IKCPSystem : ISystem, ISocketSystem {
}

public class KCPSystem : AbstractSystem, IKCPSystem {
    private int port = 50001;
    private readonly KCPManager kcpManager = new KCPManager();
    private string host;
    private string url;

    public Action CloseSuccAction {
        get { return kcpManager.CloseSuccAction; }
        set { kcpManager.CloseSuccAction = value; }
    }

    public Action BreakLineAction {
        get { return kcpManager.BreakLineAction; }
        set { kcpManager.BreakLineAction = value; }
    }

    public Action ConnectSuccAction {
        get { return kcpManager.ConnectSuccAction; }
        set { kcpManager.ConnectSuccAction = value; }
    }

    public bool IsConnected {
        get { return kcpManager.IsRunning; }
    }

    public bool NeedReconnect {
        get { return kcpManager.NeedReconnect; }
        set { kcpManager.NeedReconnect = value; }
    }

    public void Reconnect() {
        kcpManager.ConnectKCP(host, port, url);
    }

    public void CloseConnect() {
        kcpManager.Close();
    }

    public void Connect(string url, int port) {
        host = Util.GetServerHostIP(this.GetSystem<INetworkSystem>().ServerType);
        this.port = port;
        this.url = url;
        kcpManager.ConnectKCP(host, port, url);
    }

    public void SendMsgToServer(string msg) {
        if (kcpManager.IsRunning) {
            kcpManager.Send(msg);
        } else {
            Debug.LogWarning("[KCPSystem] SendMsgToServer dropped because KCP is not connected.");
            if (!kcpManager.IsConnecting && !string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(url)) {
                kcpManager.ConnectKCP(host, port, url);
            }
        }
    }

    protected override void OnInit() {
        NeedReconnect = false;
    }
}

/// <summary>
/// KCP 会话管理器：
/// - 仅在真正连接时创建底层 KcpSessionClient，避免未连接时预占 UDP 端口
/// - 将底层 KcpSessionClient 的收包/异常/超时回调正确路由回管理器（修复原版内层 client 回调丢失问题）
/// - 增加连接重入保护、旧会话隔离校验与局部变量 JSON 解析
/// </summary>
public class KCPManager : IController {
    private sealed class KcpSessionClient : KcpClient {
        private readonly KCPManager _owner;

        public KcpSessionClient(KCPManager owner) {
            _owner = owner;
        }

        protected override void HandleReceive(ByteBuf bb) {
            _owner.OnSessionReceive(this, bb);
        }

        protected override void HandleException(Exception ex) {
            base.HandleException(ex);
            _owner.OnSessionException(this, ex);
        }

        protected override void HandleTimeout() {
            base.HandleTimeout();
            _owner.OnSessionTimeout(this);
        }
    }

    public Action CloseSuccAction { get; set; }
    public Action ConnectSuccAction { get; set; }
    public Action BreakLineAction { get; set; }
    public bool NeedReconnect { get; set; }

    private KcpSessionClient _client;
    private bool _isConnecting;
    private KCPState _kcpState = KCPState.Closed;

    public bool IsConnecting => _isConnecting;

    public KCPState KCPState {
        get { return _kcpState; }
        set {
            Debug.Log("change KCPState to " + value);
            _kcpState = value;
        }
    }

    public bool IsRunning => _client != null && _client.IsRunning();

    private void OnSessionReceive(KcpSessionClient session, ByteBuf bb) {
        if (!ReferenceEquals(session, _client) || bb == null) {
            return;
        }
        try {
            string raw = Encoding.UTF8.GetString(bb.GetRaw());
            if (string.IsNullOrEmpty(raw)) {
                return;
            }
            JsonData jd = JsonMapper.ToObject(raw);
            this.GetSystem<INetworkSystem>().RespondAction(jd);
        } catch (Exception ex) {
            Debug.LogWarning("[KCPManager] HandleReceive parse error: " + ex.Message);
        }
    }

    private void OnSessionException(KcpSessionClient session, Exception ex) {
        if (!ReferenceEquals(session, _client)) {
            return;
        }
        Debug.LogWarning("[KCPManager] KCP exception: " + ex.Message);
        KCPState = KCPState.Closed;
        NeedReconnect = true;
        BreakLineAction?.Invoke();
    }

    private void OnSessionTimeout(KcpSessionClient session) {
        if (!ReferenceEquals(session, _client)) {
            return;
        }
        Debug.LogWarning("[KCPManager] KCP timeout");
        KCPState = KCPState.Closed;
        NeedReconnect = true;
        BreakLineAction?.Invoke();
    }

    public async void ConnectKCP(string host, int port, string url) {
        if (_isConnecting) {
            return;
        }
        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(url)) {
            Debug.LogWarning("[KCPManager] ConnectKCP aborted: host or url is empty.");
            return;
        }

        StopCurrentClient();
        _isConnecting = true;
        KCPState = KCPState.Connecting;

        try {
            Debug.Log("host " + host + " port " + port + " url " + url);
            var result = await this.GetSystem<INetworkSystem>().Post(
                url: this.GetSystem<INetworkSystem>().HttpBaseUrl + url,
                token: this.GetModel<IGameModel>().Token.Value);

            if (result.serverCode == 200) {
                var newClient = new KcpSessionClient(this);
                newClient.NoDelay(1, 10, 2, 1);
                newClient.WndSize(64, 64);
                newClient.Timeout(10 * 1000);
                newClient.SetMtu(512);
                newClient.SetMinRto(10);
                newClient.Connect(host, port);
                newClient.Start();

                _client = newClient;
                KCPState = KCPState.Open;
                NeedReconnect = false;
                ConnectSuccAction?.Invoke();
            } else {
                KCPState = KCPState.Closed;
                Debug.LogWarning($"[KCPManager] KCP handshake failed: code={result.serverCode}, error={result.error}. Verify OnlineServer is running, UDP port {port} is open, and OnlineConfig/Util.GetServerHostIP('{host}') is a valid IPv4 address.");
            }
        } catch (Exception ex) {
            KCPState = KCPState.Closed;
            Debug.LogWarning("[KCPManager] ConnectKCP error: " + ex.Message);
        } finally {
            _isConnecting = false;
        }
    }

    public void Send(string content) {
        var active = _client;
        if (active != null && active.IsRunning() && !string.IsNullOrEmpty(content)) {
            ByteBuf bb = new ByteBuf(Encoding.UTF8.GetBytes(content));
            active.Send(bb);
        }
    }

    public void Close() {
        NeedReconnect = false;
        _isConnecting = false;
        if (_client != null) {
            StopCurrentClient();
            KCPState = KCPState.Closed;
            CloseSuccAction?.Invoke();
        }
    }

    private void StopCurrentClient() {
        var old = _client;
        _client = null;
        if (old != null) {
            try {
                old.Stop();
            } catch (Exception ex) {
                Debug.LogWarning("[KCPManager] Stop old KCP client error: " + ex.Message);
            }
        }
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}
