using System.Globalization;
using System.Text;
using LitJson;
using Utils;
using QFramework;
using UnityEngine;

public class PostCreatePlayerMsgCommand : AbstractCommand {
    protected override void OnExecute() {
        var selfPlayer = this.GetSystem<IPlayerManagerSystem>().SelfPlayer;
        if (selfPlayer == null) {
            Debug.LogWarning("[PostCreatePlayerMsgCommand] Skipped sending CreatePlayer: IPlayerManagerSystem.SelfPlayer is null. Call PlayerController.SpawnSelfPlayer(...) before MatchNet connects.");
            return;
        }
        var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
        int cid = matchInfo != null ? matchInfo.cid : 0;

        Vector3 pos = selfPlayer.transform.position;
        Vector3 rot = selfPlayer.transform.eulerAngles;
        Vector3 vel = selfPlayer.rig != null ? selfPlayer.rig.velocity : Vector3.zero;

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.CreatePlayer);
        w.WritePropertyName("sync_mode");
        w.Write(this.GetSystem<IMatchSyncSystem>().ActiveMode.ToServerKey());
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid.Value);
        w.WritePropertyName("cid");
        w.Write(cid);
        w.WritePropertyName("pos_x");
        w.Write(pos.x);
        w.WritePropertyName("pos_y");
        w.Write(pos.y);
        w.WritePropertyName("pos_z");
        w.Write(pos.z);
        w.WritePropertyName("rot_x");
        w.Write(rot.x);
        w.WritePropertyName("rot_y");
        w.Write(rot.y);
        w.WritePropertyName("rot_z");
        w.Write(rot.z);
        w.WritePropertyName("velocity");
        w.Write(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2}", vel.x, vel.y, vel.z));
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WritePropertyName("user_info");
        w.WriteObjectStart();
        w.WritePropertyName("name");
        w.Write(this.GetModel<IUserModel>().Name.Value);
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid.Value);
        w.WriteObjectEnd();
        w.WriteObjectEnd();

        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }
}
