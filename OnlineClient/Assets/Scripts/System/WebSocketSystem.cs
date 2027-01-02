using LitJson;
using System;
using UnityEngine;
using UnityWebSocket;
using QFramework;

public interface IWebSocketSystem : ISystem, ISocketSystem {
}

public class WebSocketSystem : AbstractSystem, IWebSocketSystem {
    private string address = "";
    private int receiveCount;
    private IWebSocket socket;

    public Action ConnectSuccAction { get; set; }
    public Action CloseSuccAction { get; set; }
    public Action BreakLineAction { get; set; }
    public bool NeedReconnect { get; set; }

    public bool IsConnected {
        get { return socket != null && socket.ReadyState == WebSocketState.Open; }
    }

    public void Reconnect() {
        if (string.IsNullOrEmpty(address)) {
            return;
        }
        if (socket != null && (socket.ReadyState == WebSocketState.Open || socket.ReadyState == WebSocketState.Connecting)) {
            return;
        }
        Connect(address);
    }

    public void Connect(string url, int port = 0) {
        CleanupSocket();
        address = url;
        socket = new WebSocket(address);
        socket.OnOpen += Socket_OnOpen;
        socket.OnMessage += Socket_OnMessage;
        socket.OnClose += Socket_OnClose;
        socket.OnError += Socket_OnError;
        socket.ConnectAsync();
    }

    public void SendMsgToServer(string msg) {
        if (string.IsNullOrEmpty(msg)) {
            return;
        }
        if (socket != null && socket.ReadyState == WebSocketState.Open) {
            socket.SendAsync(msg);
        } else {
            Debug.LogWarning($"[WebSocketSystem] Dropped message because WebSocket is not open (state={(socket != null ? socket.ReadyState.ToString() : "null")}, address={address}).");
        }
    }

    public void CloseConnect() {
        NeedReconnect = false;
        CleanupSocket();
        CloseSuccAction?.Invoke();
    }

    private void CleanupSocket() {
        if (socket == null) {
            return;
        }
        IWebSocket oldSocket = socket;
        socket = null;
        oldSocket.OnOpen -= Socket_OnOpen;
        oldSocket.OnMessage -= Socket_OnMessage;
        oldSocket.OnClose -= Socket_OnClose;
        oldSocket.OnError -= Socket_OnError;
        try {
            if (oldSocket.ReadyState == WebSocketState.Open || oldSocket.ReadyState == WebSocketState.Connecting) {
                oldSocket.CloseAsync();
            }
        } catch (Exception ex) {
            Debug.LogWarning("[WebSocketSystem] Close old socket error: " + ex.Message);
        }
    }

    private void Socket_OnOpen(object sender, OpenEventArgs e) {
        if (!ReferenceEquals(sender, socket)) {
            return;
        }
        Debug.Log(string.Format("Connected: {0}\n", address));
        NeedReconnect = false;
        ConnectSuccAction?.Invoke();
    }

    private void Socket_OnMessage(object sender, MessageEventArgs e) {
        if (!ReferenceEquals(sender, socket)) {
            return;
        }
        if (e.IsBinary) {
            Debug.Log(string.Format("Receive Bytes ({1}): {0}\n", e.Data, e.RawData.Length));
        } else if (e.IsText && !string.IsNullOrEmpty(e.Data)) {
            try {
                JsonData jd = JsonMapper.ToObject(e.Data);
                this.GetSystem<INetworkSystem>().RespondAction(jd);
            } catch (Exception ex) {
                Debug.LogWarning("[WebSocketSystem] JSON parse error: " + ex.Message);
            }
        }

        receiveCount += 1;
    }

    private void Socket_OnClose(object sender, CloseEventArgs e) {
        if (!ReferenceEquals(sender, socket)) {
            return;
        }
        Debug.Log(string.Format("Closed: StatusCode: {0}, Reason: {1}\n", e.StatusCode, e.Reason));
        if (e.StatusCode != CloseStatusCode.Normal) {
            NeedReconnect = true;
            BreakLineAction?.Invoke();
        } else {
            NeedReconnect = false;
        }

        CloseSuccAction?.Invoke();
    }

    private void Socket_OnError(object sender, ErrorEventArgs e) {
        if (!ReferenceEquals(sender, socket)) {
            return;
        }
        Debug.Log(string.Format("Error: {0}\n", e.Message));
    }

    protected override void OnInit() {
        NeedReconnect = false;
    }
}
