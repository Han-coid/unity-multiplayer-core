using System;
using System.Text;
using UnityEngine;
using QFramework;
using LitJson;
using Utils;

public interface IMatchRoomSystem : ISystem {
    public void MatchRoomCreate();
    public void MatchRoomJoin();
    public void MatchRoomStatus();
    public void MatchRoomExit();
    [Obsolete("Use MatchRoomExit() instead.")]
    public void MatchRoomEixt();
    public void MatchRoomStart();
    public void MatchRoomClose();
    public void OnCreateMsg(JsonData recJD);
    public void OnJoinMsg(JsonData recJD);
    public void OnStatusMsg(JsonData recJD);
    public void OnExitMsg(JsonData recJD);
    public void OnStartMsg(JsonData recJD);
}

public class MatchRoomSystem : AbstractSystem, IMatchRoomSystem {
    private void MatchRoomConnect(Action succ) {
        var net = this.GetSystem<INetworkSystem>();
        net.ConnectSuccAction = () => {
            Debug.Log("MatchRoom Connect Succ");
            succ?.Invoke();
        };
        net.Connect(RequestUrl.matchRoomWSUrl, RequestUrl.kcpMatchRoomUrl,
            Util.GetRoomKcpPort(net.ServerType));
    }

    public void MatchRoomCreate() {
        MatchRoomConnect(() => {
            this.GetModel<IMatchModel>().IsHouseOwner = true;
            StringBuilder sb = new StringBuilder();
            JsonWriter w = new JsonWriter(sb);
            w.WriteObjectStart();
            w.WritePropertyName("msg_type");
            w.Write((int)MsgType.MatchRoomCreate);
            w.WritePropertyName("timestamp");
            w.Write(Util.GetTime());
            w.WritePropertyName("room_id");
            w.Write(this.GetModel<IMatchModel>().RoomId);
            w.WritePropertyName("uid");
            w.Write(this.GetModel<IUserModel>().Uid);
            w.WritePropertyName("token");
            w.Write(this.GetModel<IGameModel>().Token);
            w.WriteObjectEnd();
            this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
        });
    }

    public void MatchRoomExit() {
        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.MatchRoomExit);
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WritePropertyName("room_id");
        w.Write(this.GetModel<IMatchModel>().RoomId);
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid);
        w.WritePropertyName("is_house_owner");
        w.Write(this.GetModel<IMatchModel>().IsHouseOwner ? 1 : 0);
        w.WriteObjectEnd();
        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }

    [Obsolete("Use MatchRoomExit() instead.")]
    public void MatchRoomEixt() {
        MatchRoomExit();
    }

    public void MatchRoomJoin() {
        MatchRoomConnect(() => {
            this.GetModel<IMatchModel>().IsHouseOwner = false;
            StringBuilder sb = new StringBuilder();
            JsonWriter w = new JsonWriter(sb);
            w.WriteObjectStart();
            w.WritePropertyName("msg_type");
            w.Write((int)MsgType.MatchRoomJoin);
            w.WritePropertyName("timestamp");
            w.Write(Util.GetTime());
            w.WritePropertyName("room_id");
            w.Write(this.GetModel<IMatchModel>().RoomId);
            w.WritePropertyName("uid");
            w.Write(this.GetModel<IUserModel>().Uid);
            w.WritePropertyName("token");
            w.Write(this.GetModel<IGameModel>().Token);
            w.WriteObjectEnd();
            this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
        });
    }

    public void MatchRoomStatus() {
        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.MatchRoomStatus);
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WritePropertyName("room_id");
        w.Write(this.GetModel<IMatchModel>().RoomId);
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid);
        w.WriteObjectEnd();
        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }

    public void MatchRoomStart() {
        MatchInfo info = this.GetModel<IMatchModel>().SelectInfo.Value;
        int modeCid = info != null ? info.cid : 1;
        int sceneId = info != null ? info.sceneId : 0;
        int limitTime = info != null && info.limitTime > 0 ? info.limitTime : 120;

        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.MatchRoomStart);
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WritePropertyName("room_id");
        w.Write(this.GetModel<IMatchModel>().RoomId);
        w.WritePropertyName("uid");
        w.Write(this.GetModel<IUserModel>().Uid);
        w.WritePropertyName("cid");
        w.Write(modeCid);
        w.WritePropertyName("scene_id");
        w.Write(sceneId);
        w.WritePropertyName("limit_time");
        w.Write(limitTime);
        w.WritePropertyName("token");
        w.Write(this.GetModel<IGameModel>().Token);
        w.WriteObjectEnd();
        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }

    public void MatchRoomClose() {
        this.GetSystem<INetworkSystem>().CloseConnect();
    }

    public void OnCreateMsg(JsonData recJD) {
        int code = (int)recJD["code"];
        if (this.GetModel<IUserModel>().Uid != (int)recJD["uid"]) {
            return;
        }

        if (code == 200) {
            this.SendEvent<MatchRoomCreateOrJoinSuccEvent>();
        } else {
            string reason = code == 421 ? "Room already exists"
                : (code == 422 ? "Room count limit reached"
                : (code == 423 ? "Token expired" : $"Create room failed ({code})"));
            Debug.LogWarning($"[MatchRoomSystem] {reason}");
            this.SendEvent(new MatchRoomCreateOrJoinFailEvent(code, reason));
        }
    }

    public void OnExitMsg(JsonData recJD) {
        int code = (int)recJD["code"];
        if (code == 404) {
            this.SendEvent(new MatchRoomExitEvent(404, "Room not found"));
        } else if (code == 200) {
            JsonData data = recJD["data"];
            int exitUid = (int)data["exit_uid"];
            var memberDic = this.GetModel<IMatchModel>().MemberInfoDic;
            bool wasOwner = memberDic.TryGetValue(exitUid, out var exitedMember) && exitedMember.isHouseOwner;

            if (exitUid == this.GetModel<IUserModel>().Uid) {
                this.SendEvent(new MatchRoomExitEvent(200, "Self exited"));
            } else if (wasOwner) {
                this.SendEvent(new MatchRoomExitEvent(200, "Room owner exited and dissolved room"));
            } else {
                ParsePlayersList(data["players"]);
                this.SendEvent<MatchRoomUpdateStatusEvent>();
            }
        }
    }

    public void OnJoinMsg(JsonData recJD) {
        int code = (int)recJD["code"];
        if (recJD.Keys.Contains("uid") && (int)recJD["uid"] != this.GetModel<IUserModel>().Uid) {
            if (code == 200) {
                MatchRoomStatus();
            }
            return;
        }

        if (code == 200) {
            this.SendEvent<MatchRoomCreateOrJoinSuccEvent>();
        } else {
            string reason = code == 404 ? "Room not found"
                : (code == 422 ? "Room is full"
                : (code == 423 ? "Token expired" : $"Join room failed ({code})"));
            Debug.LogWarning($"[MatchRoomSystem] {reason}");
            this.SendEvent(new MatchRoomCreateOrJoinFailEvent(code, reason));
        }
    }

    public void OnStatusMsg(JsonData recJD) {
        int code = (int)recJD["code"];
        if (code == 200) {
            bool hasHouseOwner = ParsePlayersList(recJD["data"]);
            if (hasHouseOwner) {
                this.SendEvent<MatchRoomUpdateStatusEvent>();
            } else {
                this.SendEvent(new MatchRoomExitEvent(200, "Room owner exited and dissolved room"));
            }
        } else if (code == 404) {
            this.SendEvent(new MatchRoomExitEvent(404, "Room not found"));
        }
    }

    private bool ParsePlayersList(JsonData players) {
        var infos = this.GetModel<IMatchModel>().MemberInfoDic;
        infos.Clear();
        bool hasHouseOwner = false;
        if (players == null) {
            return false;
        }
        for (int i = 0; i < players.Count; i++) {
            MatchRoomMemberInfo info = new MatchRoomMemberInfo();
            info.memberName = (string)players[i]["member_name"];
            info.isHouseOwner = (bool)players[i]["is_house_owner"];
            if (info.isHouseOwner) {
                hasHouseOwner = true;
            }
            info.uid = (int)players[i]["uid"];
            info.index = i;
            infos[info.uid] = info;
        }
        return hasHouseOwner;
    }

    public void OnStartMsg(JsonData recJD) {
        int code = (int)recJD["code"];
        if (code == 200) {
            this.GetSystem<IDataParseSystem>().ParseSelectMatch(recJD["data"]);
            this.SendEvent<MatchRoomStartEvent>();
        } else {
            Debug.LogWarning($"[MatchRoomSystem] Failed to start room session (code={code})");
        }
    }

    protected override void OnInit() {
    }
}