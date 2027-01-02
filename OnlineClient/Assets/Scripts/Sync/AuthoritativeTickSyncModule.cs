using System;
using System.Collections.Generic;
using System.Text;
using LitJson;
using QFramework;
using UnityEngine;
using Utils;

/// <summary>
/// 服务端权威模拟客户端模块（配合服务端 AuthoritativeTickSyncHandler）：
/// - 关闭传统 PlayerState 坐标上报，改按固定 20 Hz 步进上报操作意图 AuthInput（msg_type = 15）
/// - 本地玩家采用客户端预测 + 服务端权威纠偏回滚（CSP: Client-Side Prediction & Reconciliation）
/// - 远端玩家采用权威快照缓冲插值（Entity Interpolation，默认落后 100ms），消除弱网抖动
/// </summary>
public class AuthoritativeTickSyncModule : MatchSyncModuleBase, ICanSendEvent {
    public readonly struct ObstacleBox {
        public readonly float minX;
        public readonly float minZ;
        public readonly float maxX;
        public readonly float maxZ;

        public ObstacleBox(float minX, float minZ, float maxX, float maxZ) {
            this.minX = Mathf.Min(minX, maxX);
            this.minZ = Mathf.Min(minZ, maxZ);
            this.maxX = Mathf.Max(minX, maxX);
            this.maxZ = Mathf.Max(minZ, maxZ);
        }
    }

    private struct PendingInput {
        public long seq;
        public float ix;
        public float iz;
        public int btns;
        public Vector3 predictedPos;
        public float predictedYaw;
    }

    private struct PeerTimedSnapshot {
        public float recvTime;
        public Vector3 pos;
        public float yaw;
    }

    private const int MaxPendingInputs = 128;
    private const int MaxPeerSnapshots = 12;

    // 必须与服务端 AuthoritativeTickSyncHandler 默认物理参数一致
    public float TickDt { get; set; } = 0.05f;
    public float MaxMoveSpeed { get; set; } = 6.0f;
    public float PlayerRadius { get; set; } = 0.5f;
    public float ArenaHalfExtent { get; set; } = 19.0f;
    public float ReconcileThreshold { get; set; } = 0.05f;
    public float InterpolationBackTime { get; set; } = 0.10f;

    // 运行期观测指标（供 HUD / 调试展示）
    public long ServerTick { get; private set; }
    public long LastAckSeq { get; private set; }
    public int SelfHp { get; private set; } = 100;
    public int SelfFlags { get; private set; }
    public int ReconciliationCount { get; private set; }
    public float LastReconcileError { get; private set; }

    private readonly object _snapshotLock = new object();
    private readonly Queue<AuthSnapshotMsg> _snapshotQueue = new Queue<AuthSnapshotMsg>();
    private readonly List<AuthSnapshotMsg> _drainBuf = new List<AuthSnapshotMsg>();
    private readonly List<PendingInput> _pendingInputs = new List<PendingInput>(64);
    private readonly Dictionary<int, List<PeerTimedSnapshot>> _peerBuffers = new Dictionary<int, List<PeerTimedSnapshot>>();
    private readonly List<ObstacleBox> _obstacles = new List<ObstacleBox>();

    private long _inputSeq;
    private float _simAccum;
    private float _inputX;
    private float _inputZ;
    private int _inputBtns;
    private bool _hasServerAuthority;
    private PlayerController _cachedSpawner;
    private bool _spawnerLookedUp;

    public override MatchSyncMode Mode => MatchSyncMode.AuthoritativeTick;
    protected override bool EnablePeriodicStateSync => false;
    protected override bool EnableOperateSync => true;

    public void AddObstacle(float minX, float minZ, float maxX, float maxZ) {
        _obstacles.Add(new ObstacleBox(minX, minZ, maxX, maxZ));
    }

    public void ClearObstacles() {
        _obstacles.Clear();
    }

    /// <summary>
    /// 业务控制器每帧写入当前期望移动方向与按键掩码（客户端不直接改坐标，交由本模块预测与上报）。
    /// </summary>
    public void SetMoveInput(float ix, float iz, int buttons = 0) {
        _inputX = Mathf.Clamp(ix, -1f, 1f);
        _inputZ = Mathf.Clamp(iz, -1f, 1f);
        _inputBtns = buttons;
    }

    public override void OnStart(int cid) {
        base.OnStart(cid);
        lock (_snapshotLock) {
            _snapshotQueue.Clear();
        }
        _drainBuf.Clear();
        _pendingInputs.Clear();
        _peerBuffers.Clear();
        _simAccum = 0f;
        _hasServerAuthority = false;
        _cachedSpawner = null;
        _spawnerLookedUp = false;
        ReconciliationCount = 0;
        LastReconcileError = 0f;
    }

    public override void OnStop() {
        base.OnStop();
        lock (_snapshotLock) {
            _snapshotQueue.Clear();
        }
        _drainBuf.Clear();
        _pendingInputs.Clear();
        _peerBuffers.Clear();
        _inputX = 0f;
        _inputZ = 0f;
        _inputBtns = 0;
        _simAccum = 0f;
        _hasServerAuthority = false;
        _cachedSpawner = null;
        _spawnerLookedUp = false;
    }

    public override bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        if (msgType == MsgType.AuthSnapshot) {
            AuthSnapshotMsg snap = AuthSnapshotMsg.Parse(rawMsg);
            lock (_snapshotLock) {
                _snapshotQueue.Enqueue(snap);
            }
            return true;
        }
        // 权威模式下丢弃传统 PlayerState
        if (msgType == MsgType.PlayerState) {
            return true;
        }
        return false;
    }

    public override void Tick(float deltaTime) {
        base.Tick(deltaTime);
        if (!IsRunning) {
            return;
        }

        DrainAndReconcileSnapshots();
        StepPredictionAndSendInput(deltaTime);
        InterpolateRemotePeers();
    }

    private void StepPredictionAndSendInput(float deltaTime) {
        var self = this.GetSystem<IPlayerManagerSystem>().SelfPlayer;
        if (self == null) {
            return;
        }

        float dt = Mathf.Max(0.01f, TickDt);
        _simAccum += Mathf.Min(deltaTime, dt * 4f);

        while (_simAccum >= dt) {
            _simAccum -= dt;

            bool hasInput = (_inputX * _inputX + _inputZ * _inputZ) > 0.0001f || _inputBtns != 0;
            if (!hasInput) {
                if (self.rig != null) {
                    self.rig.velocity = Vector3.zero;
                }
                continue;
            }

            _inputSeq++;
            Vector3 pos = self.transform.position;
            float yaw = self.transform.eulerAngles.y;

            SimulateStep(ref pos, ref yaw, _inputX, _inputZ, dt);
            ApplyTransform(self, pos, yaw);

            if (_pendingInputs.Count >= MaxPendingInputs) {
                _pendingInputs.RemoveAt(0);
            }
            _pendingInputs.Add(new PendingInput {
                seq = _inputSeq,
                ix = _inputX,
                iz = _inputZ,
                btns = _inputBtns,
                predictedPos = pos,
                predictedYaw = yaw
            });

            SendAuthInput(_inputSeq, _inputX, _inputZ, _inputBtns);
        }
    }

    private void DrainAndReconcileSnapshots() {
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
        float nowTime = Time.unscaledTime;
        AuthSnapshotMsg latestSnap = null;

        for (int i = 0; i < _drainBuf.Count; i++) {
            AuthSnapshotMsg snap = _drainBuf[i];
            if (snap.tick < ServerTick && _hasServerAuthority) {
                continue;
            }
            ServerTick = snap.tick;
            latestSnap = snap;

            long ackSeq = 0;
            snap.ackByUid.TryGetValue(selfUid, out ackSeq);
            if (ackSeq > LastAckSeq) {
                LastAckSeq = ackSeq;
            }
            if (ackSeq > _inputSeq) {
                _inputSeq = ackSeq;
            }

            for (int p = 0; p < snap.players.Count; p++) {
                AuthPlayerSnapshotEntry entry = snap.players[p];
                if (entry.uid == selfUid) {
                    ReconcileSelf(playerMgr.SelfPlayer, entry, ackSeq);
                } else {
                    BufferRemotePeer(playerMgr, entry, nowTime);
                }
            }
        }

        _drainBuf.Clear();
        if (latestSnap != null) {
            this.SendEvent(new AuthSnapshotReceivedEvent(latestSnap, ReconciliationCount, LastReconcileError));
        }
    }

    private void ReconcileSelf(MPlayer self, AuthPlayerSnapshotEntry serverEntry, long ackSeq) {
        SelfHp = serverEntry.hp;
        SelfFlags = serverEntry.flags;

        if (self == null) {
            return;
        }

        // 首次收到权威快照直接对齐服务端位姿
        if (!_hasServerAuthority) {
            _hasServerAuthority = true;
            _pendingInputs.Clear();
            ApplyTransform(self, serverEntry.pos, serverEntry.yaw);
            return;
        }

        // 丢弃所有已被服务端确认的输入（seq <= ackSeq）
        int removeCount = 0;
        while (removeCount < _pendingInputs.Count && _pendingInputs[removeCount].seq <= ackSeq) {
            removeCount++;
        }
        if (removeCount > 0) {
            _pendingInputs.RemoveRange(0, removeCount);
        }

        // 从服务端权威位姿出发，重放所有尚未被确认的本地预测输入
        Vector3 reconciledPos = serverEntry.pos;
        float reconciledYaw = serverEntry.yaw;
        float dt = Mathf.Max(0.01f, TickDt);
        for (int i = 0; i < _pendingInputs.Count; i++) {
            PendingInput pending = _pendingInputs[i];
            SimulateStep(ref reconciledPos, ref reconciledYaw, pending.ix, pending.iz, dt);
            pending.predictedPos = reconciledPos;
            pending.predictedYaw = reconciledYaw;
            _pendingInputs[i] = pending;
        }

        float error = Vector3.Distance(self.transform.position, reconciledPos);
        LastReconcileError = error;
        if (error > ReconcileThreshold) {
            ReconciliationCount++;
            ApplyTransform(self, reconciledPos, reconciledYaw);
        }
    }

    private void BufferRemotePeer(IPlayerManagerSystem playerMgr, AuthPlayerSnapshotEntry entry, float recvTime) {
        if (!playerMgr.peers.TryGetValue(entry.uid, out var peer) || peer == null) {
            peer = SpawnRemotePeer(entry);
            playerMgr.peers[entry.uid] = peer;
        }
        peer.lastRecvStatusStamp = Util.GetTime();

        if (!_peerBuffers.TryGetValue(entry.uid, out var buf)) {
            buf = new List<PeerTimedSnapshot>(MaxPeerSnapshots);
            _peerBuffers[entry.uid] = buf;
        }
        buf.Add(new PeerTimedSnapshot {
            recvTime = recvTime,
            pos = entry.pos,
            yaw = entry.yaw
        });
        if (buf.Count > MaxPeerSnapshots) {
            buf.RemoveAt(0);
        }
    }

    private void InterpolateRemotePeers() {
        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        if (playerMgr == null || _peerBuffers.Count == 0) {
            return;
        }

        float renderTime = Time.unscaledTime - Mathf.Max(0f, InterpolationBackTime);
        foreach (var kv in _peerBuffers) {
            int uid = kv.Key;
            List<PeerTimedSnapshot> buf = kv.Value;
            if (buf.Count == 0 || !playerMgr.peers.TryGetValue(uid, out var peer) || peer == null) {
                continue;
            }

            // 清理多余的陈旧快照，保留至少 1 条早于 renderTime 的锚点
            while (buf.Count >= 2 && buf[1].recvTime <= renderTime) {
                buf.RemoveAt(0);
            }

            if (buf.Count >= 2 && buf[0].recvTime <= renderTime && renderTime <= buf[1].recvTime) {
                float span = Mathf.Max(0.0001f, buf[1].recvTime - buf[0].recvTime);
                float t = Mathf.Clamp01((renderTime - buf[0].recvTime) / span);
                Vector3 pos = Vector3.Lerp(buf[0].pos, buf[1].pos, t);
                float yaw = Mathf.LerpAngle(buf[0].yaw, buf[1].yaw, t);
                ApplyTransform(peer, pos, yaw);
            } else {
                PeerTimedSnapshot latest = buf[buf.Count - 1];
                ApplyTransform(peer, latest.pos, latest.yaw);
            }
        }
    }

    /// <summary>
    /// 与服务端 AuthoritativeTickSyncHandler.applyMovementStep + resolveCollisions 完全对齐的确定性单步推演。
    /// </summary>
    public void SimulateStep(ref Vector3 pos, ref float yaw, float rawIx, float rawIz, float dt) {
        float ix = Mathf.Clamp(rawIx, -1f, 1f);
        float iz = Mathf.Clamp(rawIz, -1f, 1f);
        float lenSq = ix * ix + iz * iz;
        if (lenSq > 1.0f) {
            float invLen = 1.0f / Mathf.Sqrt(lenSq);
            ix *= invLen;
            iz *= invLen;
        }

        pos.x += ix * MaxMoveSpeed * dt;
        pos.z += iz * MaxMoveSpeed * dt;

        if (lenSq > 0.0001f) {
            yaw = Mathf.Atan2(ix, iz) * Mathf.Rad2Deg;
        }

        for (int i = 0; i < _obstacles.Count; i++) {
            ObstacleBox box = _obstacles[i];
            float closestX = Mathf.Clamp(pos.x, box.minX, box.maxX);
            float closestZ = Mathf.Clamp(pos.z, box.minZ, box.maxZ);
            float dx = pos.x - closestX;
            float dz = pos.z - closestZ;
            float distSq = dx * dx + dz * dz;

            if (distSq < PlayerRadius * PlayerRadius) {
                if (distSq > 1e-6f) {
                    float dist = Mathf.Sqrt(distSq);
                    float push = PlayerRadius - dist;
                    pos.x += (dx / dist) * push;
                    pos.z += (dz / dist) * push;
                } else {
                    float leftPen = Mathf.Abs(pos.x - box.minX);
                    float rightPen = Mathf.Abs(box.maxX - pos.x);
                    float bottomPen = Mathf.Abs(pos.z - box.minZ);
                    float topPen = Mathf.Abs(box.maxZ - pos.z);
                    float minPen = Mathf.Min(Mathf.Min(leftPen, rightPen), Mathf.Min(bottomPen, topPen));
                    if (minPen == leftPen) pos.x = box.minX - PlayerRadius;
                    else if (minPen == rightPen) pos.x = box.maxX + PlayerRadius;
                    else if (minPen == bottomPen) pos.z = box.minZ - PlayerRadius;
                    else pos.z = box.maxZ + PlayerRadius;
                }
            }
        }

        pos.x = Mathf.Clamp(pos.x, -ArenaHalfExtent, ArenaHalfExtent);
        pos.z = Mathf.Clamp(pos.z, -ArenaHalfExtent, ArenaHalfExtent);
    }

    private void SendAuthInput(long seq, float ix, float iz, int btns) {
        int uid = this.GetModel<IUserModel>().Uid.Value;
        StringBuilder sb = new StringBuilder(128);
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.AuthInput);
        w.WritePropertyName("cid");
        w.Write(CurrentCid);
        w.WritePropertyName("uid");
        w.Write(uid);
        w.WritePropertyName("seq");
        w.Write(seq);
        w.WritePropertyName("ix");
        w.Write(Math.Round(ix, 3));
        w.WritePropertyName("iz");
        w.Write(Math.Round(iz, 3));
        w.WritePropertyName("btns");
        w.Write(btns);
        w.WritePropertyName("timestamp");
        w.Write(Util.GetTime());
        w.WriteObjectEnd();

        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }

    private MPlayer SpawnRemotePeer(AuthPlayerSnapshotEntry entry) {
        if (!_spawnerLookedUp || _cachedSpawner == null) {
            _cachedSpawner = UnityEngine.Object.FindObjectOfType<PlayerController>();
            _spawnerLookedUp = true;
        }
        Quaternion rot = Quaternion.Euler(0f, entry.yaw, 0f);
        MPlayer peer = _cachedSpawner != null
            ? _cachedSpawner.CreatePlayerInstance($"PeerPlayer_{entry.uid}", entry.pos, rot)
            : CreateFallbackPeer(entry.uid, entry.pos, rot);
        peer.userInfo = new UserInfo { uid = entry.uid, name = $"Player_{entry.uid}" };
        if (peer.rig != null) {
            peer.rig.isKinematic = true;
        }
        return peer;
    }

    private static MPlayer CreateFallbackPeer(int uid, Vector3 pos, Quaternion rot) {
        var go = new GameObject($"PeerPlayer_{uid}");
        go.transform.SetPositionAndRotation(pos, rot);
        return go.AddComponent<MPlayer>();
    }

    private static void ApplyTransform(MPlayer player, Vector3 pos, float yaw) {
        if (player == null) {
            return;
        }
        player.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (player.rig != null) {
            player.rig.velocity = Vector3.zero;
        }
    }
}
