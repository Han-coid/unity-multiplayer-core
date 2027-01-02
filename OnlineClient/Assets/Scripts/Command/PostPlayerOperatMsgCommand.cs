using System.Text;
using QFramework;
using LitJson;
using Utils;

public class PostPlayerOperatMsgCommand : AbstractCommand {
    private readonly ControllerType controllerType;
    private readonly int value;
    private readonly string payload;
    private readonly int? turnNo;
    private readonly long? seq;
    private readonly bool? endTurn;

    public PostPlayerOperatMsgCommand(
        ControllerType controllerType,
        int value,
        string payload = "",
        int? turnNo = null,
        long? seq = null,
        bool? endTurn = null) {
        this.controllerType = controllerType;
        this.value = value;
        this.payload = payload ?? "";
        this.turnNo = turnNo;
        this.seq = seq;
        this.endTurn = endTurn;
    }

    protected override void OnExecute() {
        var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
        int cid = matchInfo != null ? matchInfo.cid : 0;

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.PlayerOperat);
        w.WritePropertyName("cid");
        w.Write(cid);
        w.WritePropertyName("controller_type");
        w.Write((int)controllerType);
        w.WritePropertyName("value");
        w.Write(value);
        w.WritePropertyName("payload");
        w.Write(payload);
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid.Value);
        if (turnNo.HasValue) {
            w.WritePropertyName("turn_no");
            w.Write(turnNo.Value);
        }
        if (seq.HasValue) {
            w.WritePropertyName("seq");
            w.Write(seq.Value);
        }
        if (endTurn.HasValue) {
            w.WritePropertyName("end_turn");
            w.Write(endTurn.Value);
        }
        w.WriteObjectEnd();

        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }
}
