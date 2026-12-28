using System.Text;
using QFramework;
using LitJson;

public class PostPlayerCompleteGameMsgCommand : AbstractCommand {
    protected override void OnExecute() {
        if (this.GetModel<IGameModel>().StandAlone.Value ||
            this.GetModel<IGameModel>().CurGameType == GameType.StandAlone) {
            return;
        }

        var matchModel = this.GetModel<IMatchModel>();
        int cid = matchModel.SelectInfo.Value != null ? matchModel.SelectInfo.Value.cid : 0;

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.PlayerCompleteGame);
        w.WritePropertyName("cid");
        w.Write(cid);
        w.WritePropertyName("complete_time");
        w.Write(matchModel.GetCompleteTime());
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid.Value);
        w.WriteObjectEnd();

        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }
}
