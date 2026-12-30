using System.Text;
using LitJson;
using QFramework;
using UnityEngine;
using Utils;

/// <summary>
/// 纯框架版热更新与版本检查状态（无演示 UI 依赖，通过事件向外暴露强更与初始化状态）
/// </summary>
public class AssetsUpdateState : AbstractState<LaunchStates, Launch>, IController, ICanSendEvent {
    public AssetsUpdateState(FSM<LaunchStates> fsm, Launch target) : base(fsm, target) {
    }

    public override async void OnEnter() {
        this.SendCommand(new InitDllCommand());

        if (this.GetModel<IGameModel>().StandAlone.Value) {
            Debug.Log("[AssetsUpdateState] StandAlone mode enabled; skipping version check and remote hotfix.");
            await this.GetSystem<II18NSystem>().InitTranslation();
            mFSM.ChangeState(LaunchStates.InitGameConfig);
            return;
        }

        this.RegisterEvent<FinishDownloadResEvent>(OnFinishDownloadRes);

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("platform");
        w.Write(Util.GetPlatform());
        w.WritePropertyName("version");
        w.Write(Application.version);
        w.WriteObjectEnd();

        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var result = await this.GetSystem<INetworkSystem>()
            .Post(this.GetSystem<INetworkSystem>().HttpBaseUrl + RequestUrl.forcedUpdatingUrl, bytes);

        if (result.serverCode == 200) {
            if (result.serverData != null &&
                result.serverData.Keys.Contains("is_forced_updating") &&
                (bool)result.serverData["is_forced_updating"]) {
                string url = result.serverData.Keys.Contains("url") ? (string)result.serverData["url"] : "";
                Debug.LogWarning($"[AssetsUpdateState] Force update required: {url}");
                this.SendEvent(new ForceUpdateRequiredEvent(url));
                return;
            }
            CheckAndDownloadAddressables();
        } else {
            Debug.LogWarning("[AssetsUpdateState] Server unreachable during version check; continuing with local assets.");
            await this.GetSystem<II18NSystem>().InitTranslation();
            mFSM.ChangeState(LaunchStates.InitGameConfig);
        }
    }

    private void CheckAndDownloadAddressables() {
        var aa = this.GetSystem<IAddressableSystem>();
        aa.SetCallBack(
            OnCheckCompleteNeedUpdate: (size) => {
                Debug.Log($"[AssetsUpdateState] Downloading hotfix assets ({size} bytes)...");
                aa.DownloadAsset();
            },
            OnCompleteDownload: () => {
                this.SendCommand(new FinishDownloadResCommand(true));
            },
            OnCheckCompleteNoUpdate: () => {
                this.SendCommand(new FinishDownloadResCommand(true));
            });
        aa.GetDownloadAssets();
    }

    private async void OnFinishDownloadRes(FinishDownloadResEvent e) {
        if (e.isFinish) {
            await this.GetSystem<II18NSystem>().InitTranslation();
            mFSM.ChangeState(LaunchStates.InitConfig);
        } else {
            mFSM.ChangeState(LaunchStates.ExitGameState);
        }
    }

    public override void OnExit() {
        this.UnRegisterEvent<FinishDownloadResEvent>(OnFinishDownloadRes);
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}