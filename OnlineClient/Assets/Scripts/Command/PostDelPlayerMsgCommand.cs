using System.Text;
using LitJson;
using Utils;
using QFramework;

public class PostDelPlayerMsgCommand : AbstractCommand {
    protected override void OnExecute() {
        var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
        int cid = matchInfo != null ? matchInfo.cid : 0;

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.DelPlayer);
        w.WritePropertyName("cid");
        w.Write(cid);
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid.Value);
        w.WriteObjectEnd();

        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }
}
