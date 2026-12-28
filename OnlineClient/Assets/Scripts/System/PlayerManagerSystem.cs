using System.Collections.Generic;
using UnityEngine;
using QFramework;

public class PlayerCreateMsg {
    public int cid;
    public UserInfo userInfo = new UserInfo();
    public Vector3 pos = Vector3.zero;
    public Vector3 rot = Vector3.zero;
    public Vector3 velocity = Vector3.zero;
    public long timestamp;

    public PlayerCreateMsg(PlayerStateMsg stateMsg, UserInfo userInfo) {
        this.cid = stateMsg.cid;
        this.userInfo = userInfo ?? new UserInfo { uid = stateMsg.uid, name = $"Player_{stateMsg.uid}" };
        this.pos = stateMsg.pos;
        this.rot = stateMsg.rot;
        this.velocity = stateMsg.velocity;
        this.timestamp = stateMsg.timestamp;
    }

    public PlayerCreateMsg(PlayerOperatMsg operatMsg, UserInfo userInfo) {
        this.cid = operatMsg.cid;
        this.userInfo = userInfo ?? new UserInfo { uid = operatMsg.uid, name = $"Player_{operatMsg.uid}" };
        this.pos = Vector3.zero;
        this.rot = Vector3.zero;
        this.velocity = Vector3.zero;
        this.timestamp = operatMsg.timestamp;
    }

    public PlayerCreateMsg() {
    }
}

public class PlayerStateMsg {
    public int cid;
    public int uid;
    public Vector3 pos = Vector3.zero;
    public Vector3 rot = Vector3.zero;
    public Vector3 velocity = Vector3.zero;
    public long timestamp;
}

public class PlayerOperatMsg {
    public int cid;
    public int uid;
    public ControllerType controllerType;
    public int value;
    public string payload = "";
    public long timestamp;
}

public class PlayerDelMsg {
    public int cid;
    public int uid;
    public long timestamp;
}

public class PlayerCompleteMsg {
    public int cid;
    public int uid;
    public long completeTime;
}

public interface IPlayerManagerSystem : ISystem {
    public MPlayer SelfPlayer { get; set; }
    public MPlayer GetPlayerByUid(int uid);
    public Dictionary<int, MPlayer> peers { get; set; }
    public void RespondStateAction(PlayerStateMsg playerStateMsg);
    public void RespondOperatAction(PlayerOperatMsg playerOperatMsg);
    public void RemovePlayer(int uid);
}

public class PlayerManagerSystem : AbstractSystem, IPlayerManagerSystem {
    public Dictionary<int, MPlayer> peers { get; set; } = new Dictionary<int, MPlayer>();

    public MPlayer SelfPlayer { get; set; }

    public MPlayer GetPlayerByUid(int uid) {
        if (SelfPlayer != null && SelfPlayer.userInfo != null && uid == SelfPlayer.userInfo.uid) {
            return SelfPlayer;
        }

        if (peers.TryGetValue(uid, out var player)) {
            return player;
        }

        return null;
    }

    public void RespondStateAction(PlayerStateMsg playerStateMsg) {
        if (playerStateMsg.uid == this.GetModel<IUserModel>().Uid.Value) {
            SelfPlayer?.ConfirmStatus(playerStateMsg);
        } else {
            AdjustPeerPlayer(playerStateMsg);
        }
    }

    public void RespondOperatAction(PlayerOperatMsg playerOperatMsg) {
        if (playerOperatMsg.uid != this.GetModel<IUserModel>().Uid.Value) {
            AdjustPeerPlayer(playerOperatMsg);
        }
    }

    private async void AdjustPeerPlayer(PlayerStateMsg playerStateMsg) {
        if (!peers.TryGetValue(playerStateMsg.uid, out var peer)) {
            var userInfo = await this.GetSystem<INetworkSystem>().GetUserInfo(playerStateMsg.uid);
            if (!peers.ContainsKey(playerStateMsg.uid)) {
                PlayerCreateMsg createMsg = new PlayerCreateMsg(playerStateMsg, userInfo);
                this.SendEvent(new MakeNewPlayerEvent(createMsg));
            }
        } else {
            peer.AdjustState(playerStateMsg.pos, playerStateMsg.rot, playerStateMsg.velocity);
        }
    }

    private async void AdjustPeerPlayer(PlayerOperatMsg playerOperatMsg) {
        if (!peers.ContainsKey(playerOperatMsg.uid)) {
            var userInfo = await this.GetSystem<INetworkSystem>().GetUserInfo(playerOperatMsg.uid);
            if (!peers.ContainsKey(playerOperatMsg.uid)) {
                PlayerCreateMsg createMsg = new PlayerCreateMsg(playerOperatMsg, userInfo);
                this.SendEvent(new MakeNewPlayerEvent(createMsg));
            }
        } else {
            this.SendEvent(new PeerControllerEvent(playerOperatMsg));
        }
    }

    public void RemovePlayer(int uid) {
        if (SelfPlayer != null && SelfPlayer.userInfo != null && uid == SelfPlayer.userInfo.uid) {
            return;
        }

        if (!peers.TryGetValue(uid, out var peer)) {
            return;
        }

        peers.Remove(uid);
        if (peer != null) {
            peer.DestroySelf();
        }
    }

    protected override void OnInit() {
    }
}
