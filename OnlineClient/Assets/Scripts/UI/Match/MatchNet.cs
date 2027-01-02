using UnityEngine;
using QFramework;
using Utils;

public class MatchNet : MonoBehaviour, IController, ICanSendEvent {
    private IMatchSyncSystem _syncSystem;
    private volatile bool _pendingConnectInit;
    private bool _hasConnectedOnce;

    private void Start() {
        _syncSystem = this.GetSystem<IMatchSyncSystem>();

        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            var net = this.GetSystem<INetworkSystem>();
            // 先绑定回调再建连；通过标志位切回 Unity 主线程执行，避免后台线程访问 Transform/Rigidbody
            net.ConnectSuccAction = () => {
                _pendingConnectInit = true;
            };
            net.Connect(RequestUrl.matchWSUrl, RequestUrl.kcpServerUrl, Util.GetMatchKcpPort(net.ServerType));
        } else {
            Debug.Log("[MatchNet] Skipped match socket connect (StandAlone or non-Match GameType).");
        }

        this.RegisterEvent<ExitGameSceneEvent>(OnExitGameScene).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    private void Update() {
        if (_pendingConnectInit) {
            _pendingConnectInit = false;
            bool isReconnect = _hasConnectedOnce;
            _hasConnectedOnce = true;

            var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
            int cid = matchInfo != null ? matchInfo.cid : 0;
            if (cid <= 0) {
                Debug.LogWarning("[MatchNet] IMatchModel.SelectInfo is missing or cid <= 0. Make sure MatchRoomStartEvent or EnterMatchCommand populated SelectInfo before connecting.");
            }

            if (isReconnect) {
                Debug.Log($"[MatchNet] Reconnected to cid={cid}, restoring match state ({_syncSystem?.ActiveMode})");
                ClearStaleMatchQueues();
                if (_syncSystem == null || _syncSystem.ActiveMode != MatchSyncMode.AoiNearest) {
                    this.GetSystem<IPlayerManagerSystem>().ClearPeers();
                }
            } else {
                Debug.Log("MatchNet Connect Succ");
            }

            this.SendCommand<PostCreatePlayerMsgCommand>();
            _syncSystem?.StartSync(cid);

            if (isReconnect && _syncSystem != null) {
                this.SendEvent(new MatchReconnectedEvent(cid, _syncSystem.ActiveMode));
            }
        }

        _syncSystem?.Tick(Time.deltaTime);
    }

    private void ClearStaleMatchQueues() {
        var net = this.GetSystem<INetworkSystem>();
        lock (net.MsgLock) {
            net.PlayerCreateMsgs.Clear();
            net.PlayerStateMsgs.Clear();
            net.PlayerOperatMsgs.Clear();
            net.PlayerCompleteMsgs.Clear();
            net.PlayerDelMsgs.Clear();
        }
    }

    private void OnExitGameScene(ExitGameSceneEvent e) {
        _pendingConnectInit = false;
        _syncSystem?.StopSync();
    }

    private void OnDestroy() {
        _pendingConnectInit = false;
        _syncSystem?.StopSync();
        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            var net = this.GetSystem<INetworkSystem>();
            net.ConnectSuccAction = null;
            net.CloseConnect();
        }
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}
