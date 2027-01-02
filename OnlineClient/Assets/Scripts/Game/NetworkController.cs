using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Utils;
using QFramework;
using LitJson;

public enum ServerType {
    Local = 0,
    Remote,
    TestServer
}

public enum NetType {
    WebSocket = 0,
    KCP
}

public enum MsgType {
    CreatePlayer = 0,
    PlayerState = 1,
    DelPlayer = 2,
    MatchRoomCreate = 3,
    MatchRoomJoin = 4,
    MatchRoomStatus = 5,
    MatchRoomExit = 6,
    MatchRoomStart = 7,
    PlayerOperat = 8,
    PlayerCompleteGame = 9,
    AoiSnapshot = 10,
    TurnState = 11,
    LockstepInput = 12,
    LockstepFrame = 13,
    LockstepCatchupReq = 14,
    AuthInput = 15,
    AuthSnapshot = 16
}

public class NetworkController : MonoBehaviour, IController, ICanSendEvent {
    [Tooltip("可选统一配置资产；留空时自动尝试加载 Resources/OnlineConfig.asset，均无时使用下方 Inspector 字段")]
    public OnlineConfig onlineConfig;
    [Tooltip("存在 OnlineConfig 时是否自动覆盖 serverType / netType / SyncMode 等默认值")]
    public bool applyConfigDefaults = true;
    public ServerType serverType;
    public NetType netType;
    [SerializeField] public string host;

    private readonly List<PlayerCreateMsg> _createBuf = new List<PlayerCreateMsg>();
    private readonly List<PlayerStateMsg> _stateBuf = new List<PlayerStateMsg>();
    private readonly List<PlayerOperatMsg> _operatBuf = new List<PlayerOperatMsg>();
    private readonly List<PlayerCompleteMsg> _completeBuf = new List<PlayerCompleteMsg>();
    private readonly List<PlayerDelMsg> _delBuf = new List<PlayerDelMsg>();
    private readonly List<JsonData> _roomCreateBuf = new List<JsonData>();
    private readonly List<JsonData> _roomJoinBuf = new List<JsonData>();
    private readonly List<JsonData> _roomExitBuf = new List<JsonData>();
    private readonly List<JsonData> _roomStartBuf = new List<JsonData>();
    private readonly List<JsonData> _roomStatusBuf = new List<JsonData>();

    private Coroutine _reconnectCor;
    private volatile bool _pendingReconnect;
    private bool _isReconnecting;

    private void Awake() {
        this.RegisterEvent<InitNetworkEvent>(OnInitNetwork).UnRegisterWhenGameObjectDestroyed(gameObject);
        DontDestroyOnLoad(gameObject);
    }

    private void OnInitNetwork(InitNetworkEvent obj) {
        if (onlineConfig != null) {
            OnlineConfig.SetRuntimeOverride(onlineConfig);
        }

        OnlineConfig activeConfig = OnlineConfig.Current;
        if (activeConfig != null && applyConfigDefaults) {
            serverType = activeConfig.defaultServerType;
            netType = activeConfig.defaultNetType;

            var gameModel = this.GetModel<IGameModel>();
            gameModel.SyncMode.Value = activeConfig.defaultSyncMode;
            gameModel.SendMsgOffTime.Value = Mathf.Max(0.05f, activeConfig.sendIntervalSec);
            gameModel.ReconnectionTimeout.Value = Mathf.Max(1, activeConfig.reconnectionTimeout);
            gameModel.MaxSyncDelay.Value = Mathf.Max(500, activeConfig.maxSyncDelayMs);
            gameModel.StandAlone.Value = activeConfig.standAlone;
        }

        var net = this.GetSystem<INetworkSystem>();
        net.ServerType = serverType;
        net.NetType = netType;
        net.HttpBaseUrl = Util.GetServerBaseUrl(serverType);
        host = net.HttpBaseUrl;

        net.BreakLineAction = () => {
            // 投递到主线程 FixedUpdate 启动协程，避免 KCP/WebSocket 后台线程触发跨线程异常
            _pendingReconnect = true;
        };
    }

    private IEnumerator Reconnect() {
        _isReconnecting = true;
        try {
            int times = this.GetModel<IGameModel>().ReconnectionTimeout;
            var net = this.GetSystem<INetworkSystem>();
            while (times > 0 && net.NeedReconnect && !net.IsConnected) {
                Debug.Log("尝试重连剩余次数: " + times);
                net.Reconnect();
                times--;
                yield return new WaitForSeconds(1f);
            }

            if (net.NeedReconnect && !net.IsConnected) {
                Debug.LogWarning("[NetworkController] Reconnect attempts exhausted.");
                this.SendEvent<NetworkReconnectFailedEvent>();
            }
        } finally {
            _isReconnecting = false;
            _reconnectCor = null;
        }
    }

    private static void DrainQueue<T>(Queue<T> src, List<T> dst) {
        while (src.Count > 0) {
            dst.Add(src.Dequeue());
        }
    }

    private void FixedUpdate() {
        if (_pendingReconnect) {
            _pendingReconnect = false;
            if (!_isReconnecting) {
                this.SendEvent<NetworkBreakLineEvent>();
                _reconnectCor = StartCoroutine(Reconnect());
            }
        }

        var net = this.GetSystem<INetworkSystem>();
        lock (net.MsgLock) {
            DrainQueue(net.PlayerCreateMsgs, _createBuf);
            DrainQueue(net.PlayerStateMsgs, _stateBuf);
            DrainQueue(net.PlayerOperatMsgs, _operatBuf);
            DrainQueue(net.PlayerCompleteMsgs, _completeBuf);
            DrainQueue(net.PlayerDelMsgs, _delBuf);
            DrainQueue(net.MatchRoomCreateMsgs, _roomCreateBuf);
            DrainQueue(net.MatchRoomJoinMsgs, _roomJoinBuf);
            DrainQueue(net.MatchRoomExitMsgs, _roomExitBuf);
            DrainQueue(net.MatchRoomStartMsgs, _roomStartBuf);
            DrainQueue(net.MatchRoomStatusMsgs, _roomStatusBuf);
        }

        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        var roomSys = this.GetSystem<IMatchRoomSystem>();

        for (int i = 0; i < _createBuf.Count; i++) {
            this.SendCommand(new MakeNewPlayerCommand(_createBuf[i]));
        }
        _createBuf.Clear();

        for (int i = 0; i < _stateBuf.Count; i++) {
            playerMgr.RespondStateAction(_stateBuf[i]);
        }
        _stateBuf.Clear();

        for (int i = 0; i < _operatBuf.Count; i++) {
            playerMgr.RespondOperatAction(_operatBuf[i]);
        }
        _operatBuf.Clear();

        for (int i = 0; i < _delBuf.Count; i++) {
            playerMgr.RemovePlayer(_delBuf[i].uid);
        }
        _delBuf.Clear();

        for (int i = 0; i < _completeBuf.Count; i++) {
            this.SendEvent(new PeerCompleteMatchEvent(_completeBuf[i]));
        }
        _completeBuf.Clear();

        for (int i = 0; i < _roomCreateBuf.Count; i++) {
            roomSys.OnCreateMsg(_roomCreateBuf[i]);
        }
        _roomCreateBuf.Clear();

        for (int i = 0; i < _roomJoinBuf.Count; i++) {
            roomSys.OnJoinMsg(_roomJoinBuf[i]);
        }
        _roomJoinBuf.Clear();

        for (int i = 0; i < _roomExitBuf.Count; i++) {
            roomSys.OnExitMsg(_roomExitBuf[i]);
        }
        _roomExitBuf.Clear();

        for (int i = 0; i < _roomStartBuf.Count; i++) {
            roomSys.OnStartMsg(_roomStartBuf[i]);
        }
        _roomStartBuf.Clear();

        for (int i = 0; i < _roomStatusBuf.Count; i++) {
            roomSys.OnStatusMsg(_roomStatusBuf[i]);
        }
        _roomStatusBuf.Clear();
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}