using UnityEngine;
using QFramework;

public class MatchNet : MonoBehaviour, IController {
    private IMatchSyncSystem _syncSystem;

    private void Start() {
        _syncSystem = this.GetSystem<IMatchSyncSystem>();

        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            this.GetSystem<INetworkSystem>()
                .Connect(RequestUrl.matchWSUrl, RequestUrl.kcpServerUrl, RequestUrl.matchKCPPort);

            this.GetSystem<INetworkSystem>().ConnectSuccAction = () => {
                Debug.Log("MatchNet Connect Succ");
                var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
                int cid = matchInfo != null ? matchInfo.cid : 0;
                this.SendCommand<PostCreatePlayerMsgCommand>();
                _syncSystem.StartSync(cid);
            };
        }

        this.RegisterEvent<ExitGameSceneEvent>(OnExitGameScene).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    private void Update() {
        _syncSystem?.Tick(Time.deltaTime);
    }

    private void OnExitGameScene(ExitGameSceneEvent e) {
        _syncSystem?.StopSync();
    }

    private void OnDestroy() {
        _syncSystem?.StopSync();
        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            this.GetSystem<INetworkSystem>().CloseConnect();
        }
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}
