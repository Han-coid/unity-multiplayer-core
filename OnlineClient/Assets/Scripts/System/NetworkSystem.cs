using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using QFramework;
using Utils;
using LitJson;
using Cysharp.Threading.Tasks;

public interface ISocketSystem {
    public void Connect(string url, int port = 0);
    public void SendMsgToServer(string msg);
    public void CloseConnect();
    public void Reconnect();
    public Action ConnectSuccAction { get; set; }
    public Action CloseSuccAction { get; set; }
    public Action BreakLineAction { get; set; }
    public bool IsConnected { get; }
    public bool NeedReconnect { get; set; }
}

public interface INetworkSystem : ISystem, ISocketSystem {
    public ServerType ServerType { get; set; }
    public string HttpBaseUrl { get; set; }

    // socket
    public NetType NetType { get; set; }
    public void Connect(string wsURL, string kcpURL, int port);
    public void RespondAction(JsonData recJD);
    public object MsgLock { get; set; }
    public Queue<PlayerCreateMsg> PlayerCreateMsgs { get; set; }
    public Queue<PlayerStateMsg> PlayerStateMsgs { get; set; }
    public Queue<PlayerOperatMsg> PlayerOperatMsgs { get; set; }
    public Queue<PlayerCompleteMsg> PlayerCompleteMsgs { get; set; }
    public Queue<PlayerDelMsg> PlayerDelMsgs { get; set; }
    public Queue<JsonData> MatchRoomCreateMsgs { get; set; }
    public Queue<JsonData> MatchRoomJoinMsgs { get; set; }
    public Queue<JsonData> MatchRoomExitMsgs { get; set; }
    public Queue<JsonData> MatchRoomStatusMsgs { get; set; }
    public Queue<JsonData> MatchRoomStartMsgs { get; set; }

    // http
    public UniTask<TaskableAccessResult> Get(string url, string token);
    public UniTask<TaskableAccessResult> Get(string url);
    public UniTask<TaskableAccessResult> Post(string url, string token, byte[] body = null);
    public UniTask<TaskableAccessResult> Post(string url, byte[] body = null);
    public UniTask<bool> EnterRoom(GameType gameType, int cid);
    public UniTask<UserInfo> GetUserInfo(int uid);
}

public class NetworkSystem : AbstractSystem, INetworkSystem {
    private ServerType serverType;
    private NetType netType;

    public ServerType ServerType {
        get { return serverType; }
        set { serverType = value; }
    }

    public NetType NetType {
        get { return netType; }
        set {
            netType = value;
            if (value == NetType.WebSocket) {
                curSocketSystem = this.GetSystem<IWebSocketSystem>();
            } else if (value == NetType.KCP) {
#if !UNITY_WEBGL
                curSocketSystem = this.GetSystem<IKCPSystem>();
#else
                netType = NetType.WebSocket;
                curSocketSystem = this.GetSystem<IWebSocketSystem>();
#endif
            } else {
                curSocketSystem = this.GetSystem<IWebSocketSystem>();
            }
        }
    }

    public string HttpBaseUrl { get; set; }

    private ISocketSystem curSocketSystem;
    public object MsgLock { get; set; } = new object();
    public Queue<PlayerCreateMsg> PlayerCreateMsgs { get; set; } = new Queue<PlayerCreateMsg>();
    public Queue<PlayerStateMsg> PlayerStateMsgs { get; set; } = new Queue<PlayerStateMsg>();
    public Queue<PlayerOperatMsg> PlayerOperatMsgs { get; set; } = new Queue<PlayerOperatMsg>();
    public Queue<PlayerCompleteMsg> PlayerCompleteMsgs { get; set; } = new Queue<PlayerCompleteMsg>();
    public Queue<PlayerDelMsg> PlayerDelMsgs { get; set; } = new Queue<PlayerDelMsg>();
    public Queue<JsonData> MatchRoomCreateMsgs { get; set; } = new Queue<JsonData>();
    public Queue<JsonData> MatchRoomJoinMsgs { get; set; } = new Queue<JsonData>();
    public Queue<JsonData> MatchRoomExitMsgs { get; set; } = new Queue<JsonData>();
    public Queue<JsonData> MatchRoomStatusMsgs { get; set; } = new Queue<JsonData>();
    public Queue<JsonData> MatchRoomStartMsgs { get; set; } = new Queue<JsonData>();

    public async UniTask<TaskableAccessResult> Get(string url, string token) {
        return await Req(url, "GET", token, null);
    }

    public async UniTask<TaskableAccessResult> Get(string url) {
        return await Req(url, "GET", "", null);
    }

    public async UniTask<TaskableAccessResult> Post(string url, string token, byte[] body = null) {
        return await Req(url, "POST", token, body);
    }

    public async UniTask<TaskableAccessResult> Post(string url, byte[] body = null) {
        return await Req(url, "POST", "", body);
    }

    private async UniTask<TaskableAccessResult> Req(string url, string method, string token, byte[] body) {
        try {
            using (var request = new UnityWebRequest(url, method)) {
                request.timeout = 30;

                if (method == "POST" && body != null) {
                    UploadHandler handler = new UploadHandlerRaw(body);
                    handler.contentType = "application/json";
                    request.useHttpContinue = false;
                    request.uploadHandler = handler;
                }

                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Accept", "application/json");
                request.disposeUploadHandlerOnDispose = true;
                request.disposeDownloadHandlerOnDispose = true;
                request.disposeCertificateHandlerOnDispose = true;
                if (!string.IsNullOrEmpty(token)) {
                    request.SetRequestHeader("Authorization", token);
                }

                request.downloadHandler = new DownloadHandlerBuffer();
                Debug.Log("request--->" + request.url);

                var response = await request.SendWebRequest().WithCancellation(default);
                if (response.result == UnityWebRequest.Result.ConnectionError || response.responseCode != 200) {
                    return new TaskableAccessResult(null, response.responseCode,
                        new Exception("Http Access Error Code Return"));
                }

                byte[] results = request.downloadHandler.data;
                string s = Encoding.UTF8.GetString(results);
                return new TaskableAccessResult(s, response.responseCode, null);
            }
        } catch (Exception e) {
            Debug.LogError("http " + e);
            if (e is UnityWebRequestException ex) {
                return new TaskableAccessResult(null, ex.ResponseCode, e);
            }

            return new TaskableAccessResult(null, -1, e);
        }
    }

    public void Connect(string wsURL = "", string kcpURL = "", int port = 0) {
        string url = "";
        if (netType == NetType.WebSocket) {
            url = "ws" + HttpBaseUrl.Substring(4) + wsURL;
        } else if (netType == NetType.KCP) {
            url = kcpURL;
        }

        Debug.Log("url = " + url);
        this.Connect(url, port);
    }

    public void Connect(string url, int port = 0) {
        curSocketSystem.Connect(url, port);
    }

    public void SendMsgToServer(string msg) {
        if (string.IsNullOrEmpty(msg)) {
            Debug.LogError("SendMsgToServer msg is null or empty");
            return;
        }

        curSocketSystem.SendMsgToServer(msg);
    }

    public void RespondAction(JsonData recJD) {
        MsgType msgType = (MsgType)(int)recJD["msg_type"];
        bool isMatchMsg = msgType == MsgType.CreatePlayer ||
                          msgType == MsgType.PlayerState ||
                          msgType == MsgType.DelPlayer ||
                          msgType == MsgType.PlayerOperat ||
                          msgType == MsgType.PlayerCompleteGame ||
                          msgType == MsgType.AoiSnapshot ||
                          msgType == MsgType.TurnState ||
                          msgType == MsgType.LockstepInput ||
                          msgType == MsgType.LockstepFrame ||
                          msgType == MsgType.LockstepCatchupReq ||
                          msgType == MsgType.AuthInput ||
                          msgType == MsgType.AuthSnapshot;
        if (isMatchMsg && this.GetSystem<IMatchSyncSystem>().HandleMessage(msgType, recJD)) {
            return;
        }

        var parser = this.GetSystem<IDataParseSystem>();
        lock (MsgLock) {
            switch (msgType) {
                case MsgType.CreatePlayer:
                    PlayerCreateMsgs.Enqueue(parser.ParsePlayerCreateMsg(recJD));
                    break;
                case MsgType.PlayerState:
                    PlayerStateMsgs.Enqueue(parser.ParsePlayerStateMsg(recJD));
                    break;
                case MsgType.DelPlayer:
                    PlayerDelMsgs.Enqueue(parser.ParsePlayerDelMsg(recJD));
                    break;
                case MsgType.PlayerOperat:
                    PlayerOperatMsgs.Enqueue(parser.ParsePlayerOperatMsg(recJD));
                    break;
                case MsgType.PlayerCompleteGame:
                    PlayerCompleteMsgs.Enqueue(parser.ParsePlayerCompleteMsg(recJD));
                    break;
                case MsgType.MatchRoomCreate:
                    MatchRoomCreateMsgs.Enqueue(recJD);
                    break;
                case MsgType.MatchRoomJoin:
                    MatchRoomJoinMsgs.Enqueue(recJD);
                    break;
                case MsgType.MatchRoomStart:
                    MatchRoomStartMsgs.Enqueue(recJD);
                    break;
                case MsgType.MatchRoomStatus:
                    MatchRoomStatusMsgs.Enqueue(recJD);
                    break;
                case MsgType.MatchRoomExit:
                    MatchRoomExitMsgs.Enqueue(recJD);
                    break;
            }
        }
    }

    public void CloseConnect() {
        curSocketSystem?.CloseConnect();
    }

    public void Reconnect() {
        curSocketSystem?.Reconnect();
    }

    public Action ConnectSuccAction {
        get { return curSocketSystem.ConnectSuccAction; }
        set { curSocketSystem.ConnectSuccAction = value; }
    }

    public Action CloseSuccAction {
        get { return curSocketSystem.CloseSuccAction; }
        set { curSocketSystem.CloseSuccAction = value; }
    }

    public Action BreakLineAction {
        get { return curSocketSystem.BreakLineAction; }
        set { curSocketSystem.BreakLineAction = value; }
    }

    public bool IsConnected {
        get { return curSocketSystem != null && curSocketSystem.IsConnected; }
    }

    public bool NeedReconnect {
        get { return curSocketSystem != null && curSocketSystem.NeedReconnect; }
        set {
            if (curSocketSystem != null) {
                curSocketSystem.NeedReconnect = value;
            }
        }
    }

    public async UniTask<bool> EnterRoom(GameType gameType, int cid) {
        if (this.GetModel<IGameModel>().StandAlone.Value || gameType == GameType.StandAlone) {
            this.GetModel<IRoomMsgModel>().Num = 0;
            return true;
        }

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("cid");
        w.Write(cid);
        w.WritePropertyName("GameType");
        w.Write((int)gameType);
        w.WritePropertyName("NetType");
        w.Write((int)NetType);
        w.WriteObjectEnd();
        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var result = await Post(url: HttpBaseUrl + RequestUrl.enterRoomUrl,
            token: this.GetModel<IGameModel>().Token.Value, bytes);
        if (result.serverCode == 200) {
            int selfUid = this.GetModel<IUserModel>().Uid.Value;
            if (this.GetModel<IMatchModel>().MemberInfoDic.TryGetValue(selfUid, out var member)) {
                this.GetModel<IRoomMsgModel>().Num = member.index;
            } else if (result.serverData != null && result.serverData.Keys.Contains("num")) {
                this.GetModel<IRoomMsgModel>().Num = (int)result.serverData["num"];
            }
            return true;
        }

        Debug.LogWarning($"[NetworkSystem] EnterRoom failed: {result.error}");
        return false;
    }

    public async UniTask<UserInfo> GetUserInfo(int uid) {
        if (this.GetModel<IGameModel>().StandAlone.Value) {
            return this.GetModel<IUserModel>().GetUserInfo();
        }

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("uid");
        w.Write(uid);
        w.WriteObjectEnd();
        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var resultData =
            await Post(HttpBaseUrl + RequestUrl.getUserInfo, this.GetModel<IGameModel>().Token.Value, bytes);
        if (resultData.serverCode == 200) {
            return this.GetSystem<IDataParseSystem>().ParseUserInfo(resultData.serverData);
        }

        Debug.LogWarning($"[NetworkSystem] GetUserInfo failed for uid={uid}");
        return null;
    }

    protected override void OnInit() {
    }
}