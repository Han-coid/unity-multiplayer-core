using System;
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
    public void ClearPeers();
}

public class PlayerManagerSystem : AbstractSystem, IPlayerManagerSystem {
    public Dictionary<int, MPlayer> peers { get; set; } = new Dictionary<int, MPlayer>();

    public MPlayer SelfPlayer { get; set; }

    // 正在异步拉取用户信息的 uid 集合，防止高频状态/操作包引发重复 GetUserInfo HTTP 风暴
    private readonly HashSet<int> _fetchingUids = new HashSet<int>();
    private readonly Dictionary<int, PlayerStateMsg> _pendingLatestStates = new Dictionary<int, PlayerStateMsg>();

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
        int uid = playerStateMsg.uid;
        if (peers.TryGetValue(uid, out var peer) && peer != null) {
            peer.AdjustState(playerStateMsg.pos, playerStateMsg.rot, playerStateMsg.velocity);
            return;
        }

        _pendingLatestStates[uid] = playerStateMsg;
        if (!_fetchingUids.Add(uid)) {
            return;
        }

        try {
            var userInfo = await this.GetSystem<INetworkSystem>().GetUserInfo(uid);
            PlayerStateMsg latest = _pendingLatestStates.TryGetValue(uid, out var cached) ? cached : playerStateMsg;
            if (!peers.ContainsKey(uid)) {
                PlayerCreateMsg createMsg = new PlayerCreateMsg(latest, userInfo);
                this.SendEvent(new MakeNewPlayerEvent(createMsg));
            } else if (peers.TryGetValue(uid, out var createdPeer) && createdPeer != null) {
                createdPeer.AdjustState(latest.pos, latest.rot, latest.velocity);
            }
        } catch (Exception ex) {
            Debug.LogWarning($"[PlayerManagerSystem] Fetch userInfo failed for uid={uid}: {ex.Message}");
        } finally {
            _fetchingUids.Remove(uid);
            _pendingLatestStates.Remove(uid);
        }
    }

    private async void AdjustPeerPlayer(PlayerOperatMsg playerOperatMsg) {
        int uid = playerOperatMsg.uid;
        if (peers.ContainsKey(uid)) {
            this.SendEvent(new PeerControllerEvent(playerOperatMsg));
            return;
        }

        if (!_fetchingUids.Add(uid)) {
            return;
        }

        try {
            var userInfo = await this.GetSystem<INetworkSystem>().GetUserInfo(uid);
            if (!peers.ContainsKey(uid)) {
                PlayerCreateMsg createMsg = new PlayerCreateMsg(playerOperatMsg, userInfo);
                this.SendEvent(new MakeNewPlayerEvent(createMsg));
            }
            if (peers.ContainsKey(uid)) {
                this.SendEvent(new PeerControllerEvent(playerOperatMsg));
            }
        } catch (Exception ex) {
            Debug.LogWarning($"[PlayerManagerSystem] Fetch userInfo (operat) failed for uid={uid}: {ex.Message}");
        } finally {
            _fetchingUids.Remove(uid);
        }
    }

    public void RemovePlayer(int uid) {
        if (SelfPlayer != null && SelfPlayer.userInfo != null && uid == SelfPlayer.userInfo.uid) {
            return;
        }

        _fetchingUids.Remove(uid);
        _pendingLatestStates.Remove(uid);

        if (!peers.TryGetValue(uid, out var peer)) {
            return;
        }

        peers.Remove(uid);
        if (peer != null) {
            peer.DestroySelf();
        }
    }

    public void ClearPeers() {
        _fetchingUids.Clear();
        _pendingLatestStates.Clear();

        foreach (var kv in peers) {
            if (kv.Value != null) {
                kv.Value.DestroySelf();
            }
        }
        peers.Clear();
    }

    protected override void OnInit() {
    }
}
