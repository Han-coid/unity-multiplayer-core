using System.Collections;
using UnityEngine;
using QFramework;

public class MatchNet : MonoBehaviour, IController {
    private Coroutine matchNetCor;

    private void Start() {
        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            this.GetSystem<INetworkSystem>()
                .Connect(RequestUrl.matchWSUrl, RequestUrl.kcpServerUrl, RequestUrl.matchKCPPort);

            this.GetSystem<INetworkSystem>().ConnectSuccAction = () => {
                Debug.Log("MatchNet Connect Succ");
                this.SendCommand<PostCreatePlayerMsgCommand>();
                matchNetCor = CoroutineController.Instance.StartCoroutine(SendMsg());
            };
        }

        this.RegisterEvent<ExitGameSceneEvent>(OnExitGameScene).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    private void OnExitGameScene(ExitGameSceneEvent e) {
        if (matchNetCor != null) {
            CoroutineController.Instance.StopCoroutine(matchNetCor);
            matchNetCor = null;
        }
    }

    private IEnumerator SendMsg() {
        while (true) {
            yield return new WaitForSeconds(this.GetModel<IGameModel>().SendMsgOffTime.Value);
            this.SendCommand<PostPlayerStateMsgCommand>();
        }
    }

    private void OnDestroy() {
        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            this.GetSystem<INetworkSystem>().CloseConnect();
        }
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}
