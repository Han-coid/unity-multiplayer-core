using System;
using System.Collections.Generic;
using System.Text;
using LitJson;
using QFramework;
using UnityEngine;
using Utils;

/// <summary>
/// 乐观帧同步客户端模块（配合服务端 LockstepSyncHandler）：
/// - 关闭传统 PlayerState 上报，改按固定 20 Hz 上报定点整数化操作输入 LockstepInput（msg_type = 12）
/// - 严格按 frameId 顺序推进确定性仿真 ILockstepSimulation（默认内置 DefaultLockstepSimulation）
/// - 支持断线重连后收到追帧批包自动快进追帧（Fast-Forward），并在正常渲染帧做前后逻辑帧平滑插值
/// - 每 20 帧自动上报一次状态哈希给服务端进行跨端 Desync 一致性校验
/// </summary>
public class LockstepSyncModule : MatchSyncModuleBase, ICanSendEvent {
    private const int DefaultLogicHz = 20;
    private const int MaxCatchupStepsPerRenderFrame = 20;
    private const int HashReportIntervalFrames = 20;
    private const float CatchupRequestCooldownSec = 0.5f;

    public int Seed { get; private set; }
    public int LogicHz { get; private set; } = DefaultLogicHz;
    public int CurrentFrame { get; private set; } = -1;
    public int HighestBufferedFrame { get; private set; } = -1;
    public int LastStateHash { get; private set; }
    public bool IsCatchingUp => HighestBufferedFrame - CurrentFrame > 3;

    private ILockstepSimulation _simulation = new DefaultLockstepSimulation();
    private readonly object _frameLock = new object();
    private readonly Queue<LockstepFrameMsg> _incomingQueue = new Queue<LockstepFrameMsg>();
    private readonly SortedDictionary<int, LockstepFrameMsg> _frameBuffer = new SortedDictionary<int, LockstepFrameMsg>();

    private readonly Dictionary<int, Vector3> _prevRenderPos = new Dictionary<int, Vector3>();
    private readonly Dictionary<int, Vector3> _currRenderPos = new Dictionary<int, Vector3>();
    private readonly List<int> _uidBuf = new List<int>(16);

    private int _inputXMilli;
    private int _inputZMilli;
    private int _inputBtns;
    private int _inputOpCode;
    private string _inputPayload = "";

    private float _inputSendAccum;
    private float _renderInterpTimer;
    private float _gapTimer;
    private float _catchupCooldown;
    private int _lastHashReportedFrame;
    private PlayerController _cachedSpawner;
    private bool _spawnerLookedUp;

    public override MatchSyncMode Mode => MatchSyncMode.Lockstep;
    protected override bool EnablePeriodicStateSync => false;
    protected override bool EnableOperateSync => true;

    /// <summary>
    /// 注入业务自定义确定性逻辑（需在 StartSync 之前或开局前调用）。
    /// </summary>
    public void SetSimulation(ILockstepSimulation customSimulation) {
        _simulation = customSimulation ?? new DefaultLockstepSimulation();
    }

    public ILockstepSimulation GetSimulation() => _simulation;

    /// <summary>
    /// 每帧设置本地移动输入（自动量化为 -1000..1000 毫单位整数）。
    /// </summary>
    public void SetMoveInput(float ix, float iz, int buttons = 0, int opCode = 0, string payload = "") {
        _inputXMilli = Mathf.Clamp(Mathf.RoundToInt(ix * FixedInt.Scale), -FixedInt.Scale, FixedInt.Scale);
        _inputZMilli = Mathf.Clamp(Mathf.RoundToInt(iz * FixedInt.Scale), -FixedInt.Scale, FixedInt.Scale);
        _inputBtns = buttons;
        _inputOpCode = opCode;
        _inputPayload = payload ?? "";
    }

    public override void OnStart(int cid) {
        base.OnStart(cid);
        lock (_frameLock) {
            _incomingQueue.Clear();
        }
        _frameBuffer.Clear();
        _prevRenderPos.Clear();
        _currRenderPos.Clear();
        CurrentFrame = -1;
        HighestBufferedFrame = -1;
        LastStateHash = 0;
        _inputSendAccum = 0f;
        _renderInterpTimer = 0f;
        _gapTimer = 0f;
        _catchupCooldown = 0f;
        _lastHashReportedFrame = 0;
        _cachedSpawner = null;
        _spawnerLookedUp = false;
    }

    public override void OnStop() {
        base.OnStop();
        lock (_frameLock) {
            _incomingQueue.Clear();
        }
        _frameBuffer.Clear();
        _prevRenderPos.Clear();
        _currRenderPos.Clear();
        _inputXMilli = 0;
        _inputZMilli = 0;
        _inputBtns = 0;
        _inputOpCode = 0;
        _inputPayload = "";
        _cachedSpawner = null;
        _spawnerLookedUp = false;
    }

    public override bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        if (msgType == MsgType.LockstepFrame) {
            LockstepFrameMsg parsed = LockstepFrameMsg.Parse(rawMsg);
            lock (_frameLock) {
                if (parsed.isCatchupBatch) {
                    for (int i = 0; i < parsed.batchFrames.Count; i++) {
                        _incomingQueue.Enqueue(parsed.batchFrames[i]);
                    }
                } else {
                    _incomingQueue.Enqueue(parsed);
                }
            }
            return true;
        }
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

        DrainIncomingFrames();
        StepBufferedFrames(deltaTime);
        SendLocalInputTick(deltaTime);
        RenderInterpolatedTransforms(deltaTime);
    }

    public void RequestCatchup(int fromFrame) {
        int uid = this.GetModel<IUserModel>().Uid.Value;
        StringBuilder sb = new StringBuilder(96);
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.LockstepCatchupReq);
        w.WritePropertyName("cid");
        w.Write(CurrentCid);
        w.WritePropertyName("uid");
        w.Write(uid);
        w.WritePropertyName("from_frame");
        w.Write(Math.Max(0, fromFrame));
        w.WriteObjectEnd();
        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
    }

    private void DrainIncomingFrames() {
        lock (_frameLock) {
            while (_incomingQueue.Count > 0) {
                LockstepFrameMsg msg = _incomingQueue.Dequeue();
                if (msg.frameId > HighestBufferedFrame) {
                    HighestBufferedFrame = msg.frameId;
                }
                if (msg.frameId > CurrentFrame || msg.frameId == 0) {
                    _frameBuffer[msg.frameId] = msg;
                }
            }
        }
    }

    private void StepBufferedFrames(float deltaTime) {
        if (_catchupCooldown > 0f) {
            _catchupCooldown -= deltaTime;
        }

        int fixedDtMilli = Mathf.Max(10, 1000 / Mathf.Max(5, LogicHz));
        int stepsThisTick = 0;
        int maxSteps = IsCatchingUp ? MaxCatchupStepsPerRenderFrame : 2;
        bool steppedAny = false;

        while (stepsThisTick < maxSteps) {
            int nextFrameId = CurrentFrame + 1;
            if (!_frameBuffer.TryGetValue(nextFrameId, out LockstepFrameMsg frame)) {
                break;
            }
            _frameBuffer.Remove(nextFrameId);

            if (nextFrameId == 0) {
                Seed = frame.seed != 0 ? frame.seed : 1;
                LogicHz = frame.logicHz > 0 ? frame.logicHz : DefaultLogicHz;
                _simulation.OnInit(Seed, LogicHz, frame.initPlayers);
                CaptureRenderPositions(resetPrev: true);
            } else {
                // 仅在非快进模式下记录上一帧位置供平滑插值
                if (!IsCatchingUp) {
                    SnapshotPrevRenderPositions();
                }
                _simulation.OnStep(nextFrameId, frame.inputs, fixedDtMilli);
            }

            CurrentFrame = nextFrameId;
            stepsThisTick++;
            steppedAny = true;
            _gapTimer = 0f;
        }

        if (steppedAny) {
            CaptureRenderPositions(resetPrev: IsCatchingUp);
            _renderInterpTimer = 0f;
            LastStateHash = _simulation.ComputeStateHash();
            this.SendEvent(new LockstepFrameSteppedEvent(CurrentFrame, LastStateHash, IsCatchingUp));
        } else if (HighestBufferedFrame > CurrentFrame + 1) {
            // 检测到缺帧，等待短超时后主动请求补帧
            _gapTimer += deltaTime;
            if (_gapTimer >= 0.25f && _catchupCooldown <= 0f) {
                _gapTimer = 0f;
                _catchupCooldown = CatchupRequestCooldownSec;
                RequestCatchup(CurrentFrame + 1);
            }
        }
    }

    private void SendLocalInputTick(float deltaTime) {
        if (CurrentFrame < 0) {
            return;
        }
        float interval = 1f / Mathf.Max(5, LogicHz);
        _inputSendAccum += deltaTime;
        if (_inputSendAccum < interval) {
            return;
        }
        _inputSendAccum -= interval;

        bool shouldReportHash = CurrentFrame > 0 &&
                                CurrentFrame - _lastHashReportedFrame >= HashReportIntervalFrames;
        bool hasInput = _inputXMilli != 0 || _inputZMilli != 0 || _inputBtns != 0 ||
                        _inputOpCode != 0 || !string.IsNullOrEmpty(_inputPayload);

        if (!hasInput && !shouldReportHash) {
            return;
        }

        int uid = this.GetModel<IUserModel>().Uid.Value;
        StringBuilder sb = new StringBuilder(160);
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("msg_type");
        w.Write((int)MsgType.LockstepInput);
        w.WritePropertyName("cid");
        w.Write(CurrentCid);
        w.WritePropertyName("uid");
        w.Write(uid);
        w.WritePropertyName("f");
        w.Write(CurrentFrame);
        w.WritePropertyName("ix");
        w.Write(_inputXMilli);
        w.WritePropertyName("iz");
        w.Write(_inputZMilli);
        w.WritePropertyName("btns");
        w.Write(_inputBtns);
        w.WritePropertyName("op_code");
        w.Write(_inputOpCode);
        w.WritePropertyName("payload");
        w.Write(_inputPayload);
        if (shouldReportHash) {
            _lastHashReportedFrame = CurrentFrame;
            w.WritePropertyName("hash");
            w.Write(LastStateHash);
        }
        w.WriteObjectEnd();

        this.GetSystem<INetworkSystem>().SendMsgToServer(sb.ToString());
        // 离散 opCode/payload 消费后清零，连续方向由业务每帧刷新
        _inputOpCode = 0;
        _inputPayload = "";
    }

    private void SnapshotPrevRenderPositions() {
        _prevRenderPos.Clear();
        foreach (var kv in _currRenderPos) {
            _prevRenderPos[kv.Key] = kv.Value;
        }
    }

    private void CaptureRenderPositions(bool resetPrev) {
        _simulation.GetPlayerUids(_uidBuf);
        for (int i = 0; i < _uidBuf.Count; i++) {
            int uid = _uidBuf[i];
            if (_simulation.TryGetPlayerPosition(uid, out Vector3 pos)) {
                _currRenderPos[uid] = pos;
                if (resetPrev || !_prevRenderPos.ContainsKey(uid)) {
                    _prevRenderPos[uid] = pos;
                }
            }
        }
    }

    private void RenderInterpolatedTransforms(float deltaTime) {
        if (_currRenderPos.Count == 0) {
            return;
        }
        float logicDt = 1f / Mathf.Max(5, LogicHz);
        _renderInterpTimer += deltaTime;
        float alpha = Mathf.Clamp01(_renderInterpTimer / logicDt);

        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        int selfUid = this.GetModel<IUserModel>().Uid.Value;

        foreach (var kv in _currRenderPos) {
            int uid = kv.Key;
            Vector3 target = kv.Value;
            Vector3 prev = _prevRenderPos.TryGetValue(uid, out Vector3 p) ? p : target;
            Vector3 renderPos = Vector3.Lerp(prev, target, alpha);

            MPlayer entity = playerMgr.GetPlayerByUid(uid);
            if (entity == null && uid != selfUid) {
                entity = SpawnPeer(uid, renderPos);
                playerMgr.peers[uid] = entity;
            }
            if (entity != null) {
                Vector3 delta = target - prev;
                Quaternion rot = delta.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(new Vector3(delta.x, 0f, delta.z).normalized)
                    : entity.transform.rotation;
                entity.transform.SetPositionAndRotation(renderPos, rot);
                if (entity.rig != null) {
                    entity.rig.velocity = Vector3.zero;
                }
                entity.lastRecvStatusStamp = Util.GetTime();
            }
        }
    }

    private MPlayer SpawnPeer(int uid, Vector3 pos) {
        if (!_spawnerLookedUp || _cachedSpawner == null) {
            _cachedSpawner = UnityEngine.Object.FindObjectOfType<PlayerController>();
            _spawnerLookedUp = true;
        }
        MPlayer peer = _cachedSpawner != null
            ? _cachedSpawner.CreatePlayerInstance($"PeerPlayer_{uid}", pos, Quaternion.identity)
            : CreateFallbackPeer(uid, pos);
        peer.userInfo = new UserInfo { uid = uid, name = $"Player_{uid}" };
        if (peer.rig != null) {
            peer.rig.isKinematic = true;
        }
        return peer;
    }

    private static MPlayer CreateFallbackPeer(int uid, Vector3 pos) {
        var go = new GameObject($"PeerPlayer_{uid}");
        go.transform.position = pos;
        return go.AddComponent<MPlayer>();
    }
}
