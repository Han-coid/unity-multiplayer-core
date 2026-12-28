using QFramework;

public class ExitGameSceneCommand : AbstractCommand {
    protected override void OnExecute() {
        if (this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            this.SendCommand<PostDelPlayerMsgCommand>();
        }
        this.SendEvent<ExitGameSceneEvent>();
        this.GetSystem<IPlayerManagerSystem>().peers.Clear();
        this.GetSystem<IPlayerManagerSystem>().SelfPlayer = null;
    }
}