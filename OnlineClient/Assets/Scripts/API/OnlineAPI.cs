using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using QFramework;
using UnityEngine;
using Utils;

public readonly struct OnlineResult {
    public bool Success { get; }
    public long Code { get; }
    public string Error { get; }

    public OnlineResult(bool success, long code, string error) {
        Success = success;
        Code = code;
        Error = error ?? "";
    }

    public static OnlineResult Ok(long code = 200) => new OnlineResult(true, code, "");
    public static OnlineResult Fail(long code, string error) => new OnlineResult(false, code, error);
}

public readonly struct OnlineResult<T> {
    public bool Success { get; }
    public long Code { get; }
    public string Error { get; }
    public T Data { get; }

    public OnlineResult(bool success, long code, string error, T data) {
        Success = success;
        Code = code;
        Error = error ?? "";
        Data = data;
    }

    public static OnlineResult<T> Ok(T data, long code = 200) => new OnlineResult<T>(true, code, "", data);
    public static OnlineResult<T> Fail(long code, string error) => new OnlineResult<T>(false, code, error, default);
}

/// <summary>
/// 极简异步联机门面（薄封装层）：
/// - 内部 100% 复用 QFramework 现有 System / Model / Command / Event，不重复维护业务状态
/// - 隐藏 IController / 成对 Succ+Fail Event 样板，支持 15 行 async/await 跑通联机全流程
/// - 需要深度定制时仍可直接访问 OnlineFramework.Interface
/// </summary>
public static class OnlineAPI {
    private sealed class BridgeController : IController, ICanSendEvent {
        public IArchitecture GetArchitecture() => OnlineFramework.Interface;
    }

    private const int DefaultTimeoutMs = 15000;

    private static BridgeController _bridge;
    private static bool _initialized;
    private static bool _isReady;
    private static readonly List<IUnRegister> _eventHandles = new List<IUnRegister>();

    // ===== 便捷事件桥接（主线程触发） =====
    public static event Action OnFrameworkReady;
    public static event Action<string> OnFrameworkInitFail;
    public static event Action<IReadOnlyDictionary<int, MatchRoomMemberInfo>> OnRoomMembersChanged;
    public static event Action<int, string> OnRoomExited;
    public static event Action<MatchInfo> OnMatchStart;
    public static event Action<PeerControllerEvent> OnPeerOperateRaw;
    public static event Action<PlayerOperatMsg> OnPeerOperate;
    public static event Action<TurnStateChangedEvent> OnTurnStateChanged;
    public static event Action<AuthSnapshotReceivedEvent> OnAuthSnapshotReceived;
    public static event Action<LockstepFrameSteppedEvent> OnLockstepFrameStepped;
    public static event Action OnBreakLine;
    public static event Action OnReconnectFailed;
    public static event Action<MatchReconnectedEvent> OnReconnected;

    // ===== 常用只读状态 =====
    public static bool IsReady {
        get {
            EnsureInitialized();
            return _isReady;
        }
    }

    public static bool IsLoggedIn {
        get {
            EnsureInitialized();
            return _bridge.GetModel<IUserModel>().Uid.Value > 0;
        }
    }

    public static bool IsConnected {
        get {
            EnsureInitialized();
            return _bridge.GetSystem<INetworkSystem>().IsConnected;
        }
    }

    public static int CurrentUid {
        get {
            EnsureInitialized();
            return _bridge.GetModel<IUserModel>().Uid.Value;
        }
    }

    public static string CurrentUserName {
        get {
            EnsureInitialized();
            return _bridge.GetModel<IUserModel>().Name.Value ?? "";
        }
    }

    public static MatchSyncMode CurrentSyncMode {
        get {
            EnsureInitialized();
            return _bridge.GetSystem<IMatchSyncSystem>().ActiveMode;
        }
    }

    public static int CurrentTurnNo {
        get {
            EnsureInitialized();
            return _bridge.GetSystem<IMatchSyncSystem>().ActiveModule is TurnBasedSyncModule tb ? tb.CurrentTurnNo : 0;
        }
    }

    public static bool IsMyTurn {
        get {
            EnsureInitialized();
            return _bridge.GetSystem<IMatchSyncSystem>().ActiveModule is TurnBasedSyncModule tb && tb.IsMyTurn;
        }
    }

    public static IReadOnlyDictionary<int, MPlayer> Peers {
        get {
            EnsureInitialized();
            return _bridge.GetSystem<IPlayerManagerSystem>().peers;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() {
        for (int i = 0; i < _eventHandles.Count; i++) {
            _eventHandles[i]?.UnRegister();
        }
        _eventHandles.Clear();
        _bridge = null;
        _initialized = false;
        _isReady = false;
        OnFrameworkReady = null;
        OnFrameworkInitFail = null;
        OnRoomMembersChanged = null;
        OnRoomExited = null;
        OnMatchStart = null;
        OnPeerOperate = null;
        OnPeerOperateRaw = null;
        OnTurnStateChanged = null;
        OnAuthSnapshotReceived = null;
        OnLockstepFrameStepped = null;
        OnBreakLine = null;
        OnReconnectFailed = null;
        OnReconnected = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBindOnSceneLoaded() {
        EnsureInitialized();
    }

    public static void EnsureInitialized() {
        if (_initialized) {
            return;
        }
        _bridge = new BridgeController();
        _initialized = true;

        _eventHandles.Add(_bridge.RegisterEvent<FrameworkReadyEvent>(e => {
            _isReady = true;
            OnFrameworkReady?.Invoke();
        }));
        _eventHandles.Add(_bridge.RegisterEvent<FrameworkInitFailEvent>(e => {
            OnFrameworkInitFail?.Invoke(e.reason);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<MatchRoomUpdateStatusEvent>(e => {
            OnRoomMembersChanged?.Invoke(_bridge.GetModel<IMatchModel>().MemberInfoDic);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<MatchRoomExitEvent>(e => {
            OnRoomExited?.Invoke(e.code, e.reason);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<MatchRoomStartEvent>(e => {
            OnMatchStart?.Invoke(_bridge.GetModel<IMatchModel>().SelectInfo.Value);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<PeerControllerEvent>(e => {
            OnPeerOperateRaw?.Invoke(e);
            OnPeerOperate?.Invoke(e.playerOperatMsg);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<TurnStateChangedEvent>(e => {
            OnTurnStateChanged?.Invoke(e);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<AuthSnapshotReceivedEvent>(e => {
            OnAuthSnapshotReceived?.Invoke(e);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<LockstepFrameSteppedEvent>(e => {
            OnLockstepFrameStepped?.Invoke(e);
        }));
        _eventHandles.Add(_bridge.RegisterEvent<NetworkBreakLineEvent>(e => {
            OnBreakLine?.Invoke();
        }));
        _eventHandles.Add(_bridge.RegisterEvent<NetworkReconnectFailedEvent>(e => {
            OnReconnectFailed?.Invoke();
        }));
        _eventHandles.Add(_bridge.RegisterEvent<MatchReconnectedEvent>(e => {
            OnReconnected?.Invoke(e);
        }));
    }

    // ===== 配置与模式 =====

    public static void ApplyConfig(OnlineConfig config) {
        EnsureInitialized();
        if (config == null) {
            Debug.LogWarning("[OnlineAPI] ApplyConfig ignored because config is null.");
            return;
        }
        OnlineConfig.SetRuntimeOverride(config);
        SetNetwork(config.defaultServerType, config.defaultNetType);
        SetSyncMode(config.defaultSyncMode);

        var gameModel = _bridge.GetModel<IGameModel>();
        gameModel.SendMsgOffTime.Value = Mathf.Max(0.05f, config.sendIntervalSec);
        gameModel.ReconnectionTimeout.Value = Mathf.Max(1, config.reconnectionTimeout);
        gameModel.MaxSyncDelay.Value = Mathf.Max(500, config.maxSyncDelayMs);
        gameModel.StandAlone.Value = config.standAlone;
    }

    public static void SetNetwork(ServerType serverType, NetType netType) {
        EnsureInitialized();
        var net = _bridge.GetSystem<INetworkSystem>();
        net.ServerType = serverType;
        net.NetType = netType;
        net.HttpBaseUrl = Util.GetServerBaseUrl(serverType);
    }

    public static void SetSyncMode(MatchSyncMode mode) {
        EnsureInitialized();
        _bridge.GetModel<IGameModel>().SyncMode.Value = mode;
    }

    // ===== 生命周期与账号认证 =====

    public static async UniTask<OnlineResult> WaitForReadyAsync(CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        EnsureInitialized();
        if (_isReady) {
            return OnlineResult.Ok();
        }

        var tcs = new UniTaskCompletionSource<OnlineResult>();
        IUnRegister readyReg = null;
        IUnRegister failReg = null;

        using (var timeoutCts = CreateLinkedTimeout(ct, timeoutMs)) {
            using (timeoutCts.Token.Register(() => {
                tcs.TrySetResult(OnlineResult.Fail(-1, ct.IsCancellationRequested ? "Cancelled" : "WaitForReady timeout"));
            })) {
                try {
                    readyReg = _bridge.RegisterEvent<FrameworkReadyEvent>(_ => tcs.TrySetResult(OnlineResult.Ok()));
                    failReg = _bridge.RegisterEvent<FrameworkInitFailEvent>(e => tcs.TrySetResult(OnlineResult.Fail(-1, e.reason)));
                    if (_isReady) {
                        tcs.TrySetResult(OnlineResult.Ok());
                    }
                    return await tcs.Task;
                } finally {
                    readyReg?.UnRegister();
                    failReg?.UnRegister();
                }
            }
        }
    }

    public static async UniTask<OnlineResult<UserInfo>> RegisterAsync(
        string userName, string password, CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password)) {
            return OnlineResult<UserInfo>.Fail(425, "UserName or Password is empty");
        }

        var tcs = new UniTaskCompletionSource<OnlineResult<UserInfo>>();
        IUnRegister succReg = null;
        IUnRegister failReg = null;

        using (var timeoutCts = CreateLinkedTimeout(ct, timeoutMs)) {
            using (timeoutCts.Token.Register(() => {
                tcs.TrySetResult(OnlineResult<UserInfo>.Fail(-1, ct.IsCancellationRequested ? "Cancelled" : "Register timeout"));
            })) {
                try {
                    succReg = _bridge.RegisterEvent<RegisterSuccEvent>(_ => {
                        tcs.TrySetResult(OnlineResult<UserInfo>.Ok(_bridge.GetModel<IUserModel>().GetUserInfo()));
                    });
                    failReg = _bridge.RegisterEvent<RegisterFailEvent>(e => {
                        tcs.TrySetResult(OnlineResult<UserInfo>.Fail(e.code, e.message));
                    });
                    _bridge.SendCommand(new RegisterCommand(userName, password));
                    return await tcs.Task;
                } finally {
                    succReg?.UnRegister();
                    failReg?.UnRegister();
                }
            }
        }
    }

    public static async UniTask<OnlineResult<UserInfo>> LoginAsync(
        string userName, string password, bool rememberPassword = false,
        CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password)) {
            return OnlineResult<UserInfo>.Fail(425, "UserName or Password is empty");
        }

        var tcs = new UniTaskCompletionSource<OnlineResult<UserInfo>>();
        IUnRegister succReg = null;
        IUnRegister failReg = null;

        using (var timeoutCts = CreateLinkedTimeout(ct, timeoutMs)) {
            using (timeoutCts.Token.Register(() => {
                tcs.TrySetResult(OnlineResult<UserInfo>.Fail(-1, ct.IsCancellationRequested ? "Cancelled" : "Login timeout"));
            })) {
                try {
                    succReg = _bridge.RegisterEvent<LoginSuccEvent>(_ => {
                        tcs.TrySetResult(OnlineResult<UserInfo>.Ok(_bridge.GetModel<IUserModel>().GetUserInfo()));
                    });
                    failReg = _bridge.RegisterEvent<LoginFailEvent>(e => {
                        tcs.TrySetResult(OnlineResult<UserInfo>.Fail(e.code, e.message));
                    });
                    _bridge.SendCommand(new LoginCommand(userName, password, rememberPassword));
                    return await tcs.Task;
                } finally {
                    succReg?.UnRegister();
                    failReg?.UnRegister();
                }
            }
        }
    }

    public static async UniTask<OnlineResult<UserInfo>> EnterStandAloneAsync(
        CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        EnsureInitialized();
        var tcs = new UniTaskCompletionSource<OnlineResult<UserInfo>>();
        IUnRegister succReg = null;

        using (var timeoutCts = CreateLinkedTimeout(ct, timeoutMs)) {
            using (timeoutCts.Token.Register(() => {
                tcs.TrySetResult(OnlineResult<UserInfo>.Fail(-1, ct.IsCancellationRequested ? "Cancelled" : "StandAlone timeout"));
            })) {
                try {
                    succReg = _bridge.RegisterEvent<LoginSuccEvent>(_ => {
                        tcs.TrySetResult(OnlineResult<UserInfo>.Ok(_bridge.GetModel<IUserModel>().GetUserInfo()));
                    });
                    _bridge.SendCommand<EnableStandAloneCommand>();
                    return await tcs.Task;
                } finally {
                    succReg?.UnRegister();
                }
            }
        }
    }

    // ===== 房间匹配 =====

    public static UniTask<OnlineResult> CreateRoomAsync(
        string roomId, CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        return CreateOrJoinRoomInternalAsync(roomId, true, ct, timeoutMs);
    }

    public static UniTask<OnlineResult> JoinRoomAsync(
        string roomId, CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        return CreateOrJoinRoomInternalAsync(roomId, false, ct, timeoutMs);
    }

    private static async UniTask<OnlineResult> CreateOrJoinRoomInternalAsync(
        string roomId, bool isCreate, CancellationToken ct, int timeoutMs) {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(roomId)) {
            return OnlineResult.Fail(400, "RoomId is empty");
        }

        var tcs = new UniTaskCompletionSource<OnlineResult>();
        IUnRegister succReg = null;
        IUnRegister failReg = null;

        using (var timeoutCts = CreateLinkedTimeout(ct, timeoutMs)) {
            using (timeoutCts.Token.Register(() => {
                tcs.TrySetResult(OnlineResult.Fail(-1, ct.IsCancellationRequested ? "Cancelled" : "Room request timeout"));
            })) {
                try {
                    succReg = _bridge.RegisterEvent<MatchRoomCreateOrJoinSuccEvent>(_ => {
                        _bridge.GetSystem<IMatchRoomSystem>().MatchRoomStatus();
                        tcs.TrySetResult(OnlineResult.Ok());
                    });
                    failReg = _bridge.RegisterEvent<MatchRoomCreateOrJoinFailEvent>(e => {
                        tcs.TrySetResult(OnlineResult.Fail(e.code, e.reason));
                    });

                    _bridge.GetModel<IMatchModel>().RoomId.Value = roomId;
                    if (isCreate) {
                        _bridge.GetSystem<IMatchRoomSystem>().MatchRoomCreate();
                    } else {
                        _bridge.GetSystem<IMatchRoomSystem>().MatchRoomJoin();
                    }
                    return await tcs.Task;
                } finally {
                    succReg?.UnRegister();
                    failReg?.UnRegister();
                }
            }
        }
    }

    public static async UniTask<OnlineResult<MatchInfo>> StartRoomMatchAsync(
        CancellationToken ct = default, int timeoutMs = DefaultTimeoutMs) {
        EnsureInitialized();
        var tcs = new UniTaskCompletionSource<OnlineResult<MatchInfo>>();
        IUnRegister startReg = null;

        using (var timeoutCts = CreateLinkedTimeout(ct, timeoutMs)) {
            using (timeoutCts.Token.Register(() => {
                tcs.TrySetResult(OnlineResult<MatchInfo>.Fail(-1, ct.IsCancellationRequested ? "Cancelled" : "StartRoomMatch timeout"));
            })) {
                try {
                    startReg = _bridge.RegisterEvent<MatchRoomStartEvent>(_ => {
                        tcs.TrySetResult(OnlineResult<MatchInfo>.Ok(_bridge.GetModel<IMatchModel>().SelectInfo.Value));
                    });
                    _bridge.GetSystem<IMatchRoomSystem>().MatchRoomStart();
                    return await tcs.Task;
                } finally {
                    startReg?.UnRegister();
                }
            }
        }
    }

    public static void ExitRoom() {
        EnsureInitialized();
        _bridge.GetSystem<IMatchRoomSystem>().MatchRoomExit();
    }

    public static void CloseRoomConnection() {
        EnsureInitialized();
        _bridge.GetSystem<IMatchRoomSystem>().MatchRoomClose();
    }

    // ===== 局内同步与重连 =====

    public static async UniTask<OnlineResult> EnterMatchAsync(int cid, GameType gameType = GameType.Match) {
        EnsureInitialized();
        bool ok = await _bridge.GetSystem<INetworkSystem>().EnterRoom(gameType, cid);
        if (!ok) {
            return OnlineResult.Fail(-1, $"EnterRoom HTTP validation failed for cid={cid}");
        }

        var matchModel = _bridge.GetModel<IMatchModel>();
        if (matchModel.SelectInfo.Value == null || matchModel.SelectInfo.Value.cid != cid) {
            matchModel.SelectInfo.Value = new MatchInfo {
                cid = cid,
                name = $"Match_{cid}",
                limitTime = 300,
                startTime = Util.GetTime() / 1000
            };
        }
        _bridge.GetModel<IGameModel>().CurGameType = gameType;
        return OnlineResult.Ok();
    }

    public static void SendOperate(ControllerType type, int value, string payload = "") {
        EnsureInitialized();
        int selfUid = _bridge.GetModel<IUserModel>().Uid.Value;
        _bridge.SendCommand(new ExecuteOperateCommand(selfUid, type, value, payload));
    }

    public static bool SubmitTurnOperate(ControllerType type, int value, string payload = "", bool endTurn = true) {
        EnsureInitialized();
        if (_bridge.GetSystem<IMatchSyncSystem>().ActiveModule is TurnBasedSyncModule tb) {
            return tb.SubmitTurnOperate(type, value, payload, endTurn);
        }
        Debug.LogWarning($"[OnlineAPI] SubmitTurnOperate called while ActiveMode={CurrentSyncMode} (not TurnBased).");
        return false;
    }

    public static bool SubmitTurnTransform(Vector3 pos, float rotY, bool endTurn = true, string tag = "move") {
        EnsureInitialized();
        if (_bridge.GetSystem<IMatchSyncSystem>().ActiveModule is TurnBasedSyncModule tb) {
            return tb.SubmitTurnTransformOperate(pos, rotY, endTurn, tag);
        }
        Debug.LogWarning($"[OnlineAPI] SubmitTurnTransform called while ActiveMode={CurrentSyncMode} (not TurnBased).");
        return false;
    }

    public static bool SetAuthoritativeInput(float ix, float iz, int buttons = 0) {
        EnsureInitialized();
        if (_bridge.GetSystem<IMatchSyncSystem>().ActiveModule is AuthoritativeTickSyncModule auth) {
            auth.SetMoveInput(ix, iz, buttons);
            return true;
        }
        return false;
    }

    public static bool SetLockstepInput(float ix, float iz, int buttons = 0, int opCode = 0, string payload = "") {
        EnsureInitialized();
        if (_bridge.GetSystem<IMatchSyncSystem>().ActiveModule is LockstepSyncModule ls) {
            ls.SetMoveInput(ix, iz, buttons, opCode, payload);
            return true;
        }
        return false;
    }

    public static void ForceReconnect() {
        EnsureInitialized();
        var net = _bridge.GetSystem<INetworkSystem>();
        net.CloseConnect();
        net.NeedReconnect = true;
        net.BreakLineAction?.Invoke();
    }

    private static CancellationTokenSource CreateLinkedTimeout(CancellationToken ct, int timeoutMs) {
        var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeoutMs > 0) {
            linked.CancelAfter(timeoutMs);
        }
        return linked;
    }
}
