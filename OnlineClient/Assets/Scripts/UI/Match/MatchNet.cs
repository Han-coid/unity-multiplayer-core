using UnityEngine;
using QFramework;

public class MatchNet : MonoBehaviour, IController {
    private IMatchSyncSystem _syncSystem;
    private volatile bool _pendingConnectInit;

    private void Start() {
        _syncSystem = this.GetSystem<IMatchSyncSystem>();

        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            var net = this.GetSystem<INetworkSystem>();
            // 先绑定回调再建连；通过标志位切回 Unity 主线程执行，避免后台线程访问 Transform/Rigidbody
            net.ConnectSuccAction = () => {
                _pendingConnectInit = true;
            };
            net.Connect(RequestUrl.matchWSUrl, RequestUrl.kcpServerUrl, RequestUrl.matchKCPPort);
        }

        this.RegisterEvent<ExitGameSceneEvent>(OnExitGameScene).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    private void Update() {
        if (_pendingConnectInit) {
            _pendingConnectInit = false;
            Debug.Log("MatchNet Connect Succ");
            var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
            int cid = matchInfo != null ? matchInfo.cid : 0;
            this.SendCommand<PostCreatePlayerMsgCommand>();
            _syncSystem?.StartSync(cid);
        }

        _syncSystem?.Tick(Time.deltaTime);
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
