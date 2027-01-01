using System.Collections.Generic;
using LitJson;
using QFramework;
using UnityEngine;
using Utils;

/// <summary>
/// 千人同屏原型客户端同步模块（配合服务端 AoiNearestSyncHandler）：
/// - 拦截 AoiSnapshot（msg_type = 10），在主线程 Tick 中增量处理 enter / update / leave
/// - 缓存 PlayerController 引用并支持对象池预热，避免视野边界频繁 Instantiate / FindObjectOfType 产生卡顿
/// - 默认按 20 Hz（0.05s）上报自身 PlayerState（可通过 IGameModel.SendMsgOffTime 覆盖）
/// </summary>
public class AoiNearestSyncModule : MatchSyncModuleBase {
    private const int DEFAULT_PREWARM_COUNT = 25;

    private readonly object _snapshotLock = new object();
    private readonly Queue<AoiSnapshotMsg> _snapshotQueue = new Queue<AoiSnapshotMsg>();
    private readonly List<AoiSnapshotMsg> _drainBuf = new List<AoiSnapshotMsg>();
    private readonly Stack<MPlayer> _peerPool = new Stack<MPlayer>();
    private Transform _poolRoot;
    private PlayerController _cachedSpawner;
    private bool _spawnerLookedUp;
    private bool _prewarmed;

    public override MatchSyncMode Mode => MatchSyncMode.AoiNearest;
    protected override bool EnablePeriodicStateSync => true;
    protected override bool EnableOperateSync => true;

    public override void OnStart(int cid) {
        base.OnStart(cid);
        var gameModel = this.GetModel<IGameModel>();
        if (gameModel.SendMsgOffTime.Value > 0.05f) {
            gameModel.SendMsgOffTime.Value = 0.05f;
        }
        lock (_snapshotLock) {
            _snapshotQueue.Clear();
        }
        _drainBuf.Clear();
        RecycleActivePeersToPool();
        _cachedSpawner = null;
        _spawnerLookedUp = false;
        PrewarmPool(DEFAULT_PREWARM_COUNT);
    }

    private void RecycleActivePeersToPool() {
        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        if (playerMgr == null || playerMgr.peers == null || playerMgr.peers.Count == 0) {
            return;
        }
        var activePeers = new List<MPlayer>(playerMgr.peers.Values);
        playerMgr.peers.Clear();
        for (int i = 0; i < activePeers.Count; i++) {
            if (activePeers[i] != null) {
                ReleasePeer(activePeers[i]);
            }
        }
    }

    public override void OnStop() {
        base.OnStop();
        lock (_snapshotLock) {
            _snapshotQueue.Clear();
        }
        _drainBuf.Clear();
        _cachedSpawner = null;
        _spawnerLookedUp = false;
        _prewarmed = false;

        while (_peerPool.Count > 0) {
            MPlayer pooled = _peerPool.Pop();
            if (pooled != null) {
                Object.Destroy(pooled.gameObject);
            }
        }
        if (_poolRoot != null) {
            Object.Destroy(_poolRoot.gameObject);
            _poolRoot = null;
        }
    }

    public void PrewarmPool(int count) {
        if (_prewarmed || count <= 0) {
            return;
        }
        EnsurePoolRoot();
        PlayerController spawner = GetSpawner();
        if (spawner == null || spawner.mPlayerPrefab == null) {
            return;
        }
        for (int i = _peerPool.Count; i < count; i++) {
            MPlayer created = Object.Instantiate(spawner.mPlayerPrefab, Vector3.zero, Quaternion.identity, _poolRoot);
            created.name = $"PooledPeer_{i}";
            created.gameObject.SetActive(false);
            _peerPool.Push(created);
        }
        _prewarmed = true;
    }

    public override bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        if (msgType == MsgType.AoiSnapshot) {
            AoiSnapshotMsg snap = AoiSnapshotMsg.Parse(rawMsg);
            lock (_snapshotLock) {
                _snapshotQueue.Enqueue(snap);
            }
            return true;
        }
        // AOI 模式下建角/退场统一由 AoiSnapshot 的 enter/leave 驱动
        if (msgType == MsgType.CreatePlayer || msgType == MsgType.DelPlayer || msgType == MsgType.PlayerState) {
            return true;
        }
        return false;
    }

    public override void Tick(float deltaTime) {
        base.Tick(deltaTime);
        DrainAndApplySnapshots();
    }

    private void DrainAndApplySnapshots() {
        lock (_snapshotLock) {
            while (_snapshotQueue.Count > 0) {
                _drainBuf.Add(_snapshotQueue.Dequeue());
            }
        }
        if (_drainBuf.Count == 0) {
            return;
        }

        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        int selfUid = this.GetModel<IUserModel>().Uid.Value;

        for (int i = 0; i < _drainBuf.Count; i++) {
            AoiSnapshotMsg snap = _drainBuf[i];
            long ts = snap.timestamp > 0 ? snap.timestamp : Util.GetTime();

            for (int e = 0; e < snap.enter.Count; e++) {
                ApplyEnter(playerMgr, selfUid, snap.enter[e], ts);
            }
            for (int u = 0; u < snap.update.Count; u++) {
                ApplyUpdate(playerMgr, snap.update[u], ts);
            }
            for (int l = 0; l < snap.leave.Count; l++) {
                ApplyLeave(playerMgr, snap.leave[l]);
            }
        }
        _drainBuf.Clear();
    }

    private void ApplyEnter(IPlayerManagerSystem playerMgr, int selfUid, AoiEnterEntry entry, long ts) {
        if (entry.uid == selfUid) {
            return;
        }
        if (playerMgr.peers.TryGetValue(entry.uid, out var existing) && existing != null) {
            existing.transform.SetPositionAndRotation(entry.pos, Quaternion.Euler(0f, entry.rotY, 0f));
            existing.lastRecvStatusStamp = ts;
            return;
        }

        MPlayer peer = AcquirePeer(entry.uid, entry.pos, Quaternion.Euler(0f, entry.rotY, 0f));
        peer.userInfo = new UserInfo { uid = entry.uid, name = entry.name };
        peer.lastRecvStatusStamp = ts;
        peer.transform.SetPositionAndRotation(entry.pos, Quaternion.Euler(0f, entry.rotY, 0f));
        if (peer.rig != null) {
            peer.rig.isKinematic = true;
        }
        playerMgr.peers[entry.uid] = peer;
    }

    private void ApplyUpdate(IPlayerManagerSystem playerMgr, AoiUpdateEntry entry, long ts) {
        if (playerMgr.peers.TryGetValue(entry.uid, out var peer) && peer != null) {
            peer.AdjustState(entry.pos, new Vector3(0f, entry.rotY, 0f), entry.velocity);
            peer.lastRecvStatusStamp = ts;
        }
    }

    private void ApplyLeave(IPlayerManagerSystem playerMgr, int uid) {
        if (!playerMgr.peers.TryGetValue(uid, out var peer)) {
            return;
        }
        playerMgr.peers.Remove(uid);
        if (peer == null) {
            return;
        }
        ReleasePeer(peer);
    }

    private PlayerController GetSpawner() {
        if (!_spawnerLookedUp || _cachedSpawner == null) {
            _cachedSpawner = Object.FindObjectOfType<PlayerController>();
            _spawnerLookedUp = true;
        }
        return _cachedSpawner;
    }

    private MPlayer AcquirePeer(int uid, Vector3 pos, Quaternion rot) {
        EnsurePoolRoot();
        while (_peerPool.Count > 0) {
            MPlayer reused = _peerPool.Pop();
            if (reused != null) {
                reused.name = $"PeerPlayer_{uid}";
                reused.transform.SetPositionAndRotation(pos, rot);
                reused.gameObject.SetActive(true);
                return reused;
            }
        }

        PlayerController spawner = GetSpawner();
        if (spawner != null && spawner.mPlayerPrefab != null) {
            MPlayer created = Object.Instantiate(spawner.mPlayerPrefab, pos, rot, _poolRoot);
            created.name = $"PeerPlayer_{uid}";
            created.gameObject.SetActive(true);
            return created;
        }

        GameObject go = new GameObject($"PeerPlayer_{uid}");
        go.transform.SetParent(_poolRoot, false);
        go.transform.SetPositionAndRotation(pos, rot);
        return go.AddComponent<MPlayer>();
    }

    private void ReleasePeer(MPlayer peer) {
        EnsurePoolRoot();
        peer.StopAllCoroutines();
        peer.lastRecvStatusStamp = 0;
        peer.gameObject.SetActive(false);
        peer.transform.SetParent(_poolRoot, false);
        _peerPool.Push(peer);
    }

    private void EnsurePoolRoot() {
        if (_poolRoot == null) {
            var go = new GameObject("[AoiPeerPool]");
            _poolRoot = go.transform;
        }
    }
}
