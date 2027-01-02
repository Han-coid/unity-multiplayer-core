using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LitJson;
using QFramework;
using UnityEngine;

/// <summary>
/// 回合/事件驱动同步模块（配合服务端 TurnBasedSyncHandler）：
/// - 关闭高频 PlayerState 上行与下行
/// - 拦截并主线程派发 TurnState（msg_type = 11），维护当前回合号、行动权与剩余倒计时
/// - 本地前置拦截非本回合操作，上行自动附带 turn_no / 单调递增 seq / end_turn
/// </summary>
public class TurnBasedSyncModule : MatchSyncModuleBase, ICanSendEvent {
    private readonly object _turnLock = new object();
    private readonly Queue<TurnStateMsg> _turnQueue = new Queue<TurnStateMsg>();
    private readonly List<TurnStateMsg> _drainBuf = new List<TurnStateMsg>();

    private long _localSeq;

    public int CurrentTurnNo { get; private set; }
    public int ActiveUid { get; private set; }
    public bool IsMyTurn => CurrentTurnNo > 0 && ActiveUid == this.GetModel<IUserModel>().Uid.Value;
    public float RemainSeconds { get; private set; }
    public string LastReason { get; private set; } = "";
    public TurnStateMsg LatestTurnState { get; private set; }

    public override MatchSyncMode Mode => MatchSyncMode.TurnBased;
    protected override bool EnablePeriodicStateSync => false;
    protected override bool EnableOperateSync => true;

    public override void OnStart(int cid) {
        base.OnStart(cid);
        lock (_turnLock) {
            _turnQueue.Clear();
        }
        _drainBuf.Clear();
        CurrentTurnNo = 0;
        ActiveUid = 0;
        RemainSeconds = 0f;
        LastReason = "";
        LatestTurnState = null;
        ApplySelfControlLock(true);
    }

    public override void OnStop() {
        base.OnStop();
        lock (_turnLock) {
            _turnQueue.Clear();
        }
        _drainBuf.Clear();
        CurrentTurnNo = 0;
        ActiveUid = 0;
        RemainSeconds = 0f;
        LastReason = "";
        LatestTurnState = null;
        ApplySelfControlLock(false);
    }

    public override bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        if (msgType == MsgType.PlayerState) {
            return true;
        }
        if (msgType == MsgType.TurnState) {
            TurnStateMsg state = TurnStateMsg.Parse(rawMsg);
            lock (_turnLock) {
                _turnQueue.Enqueue(state);
            }
            return true;
        }
        return false;
    }

    public override void Tick(float deltaTime) {
        base.Tick(deltaTime);
        if (RemainSeconds > 0f) {
            RemainSeconds = Mathf.Max(0f, RemainSeconds - deltaTime);
        }
        DrainTurnStates();
    }

    public override void OnOperateSubmitted(ControllerType controllerType, int value, string payload) {
        SubmitTurnOperate(controllerType, value, payload, true);
    }

    public bool SubmitTurnOperate(ControllerType controllerType, int value, string payload, bool endTurn = true) {
        if (!EnableOperateSync) {
            return false;
        }
        if (CurrentTurnNo > 0 && !IsMyTurn) {
            Debug.LogWarning($"[TurnBasedSyncModule] Blocked off-turn operate: activeUid={ActiveUid}, turn={CurrentTurnNo}");
            return false;
        }

        _localSeq++;
        int? turnParam = CurrentTurnNo > 0 ? CurrentTurnNo : (int?)null;
        this.SendCommand(new PostPlayerOperatMsgCommand(controllerType, value, payload, turnParam, _localSeq, endTurn));
        return true;
    }

    /// <summary>
    /// 回合制位置/朝向提交辅助：将本回合移动后的坐标与朝向打包进 PlayerOperat.payload 上行，
    /// 经服务端行动权校验与防重放后广播给对端（并进入 recentOps 供重连还原）。
    /// </summary>
    public bool SubmitTurnTransformOperate(Vector3 pos, float rotY, bool endTurn = true, string tag = "move") {
        StringBuilder sb = new StringBuilder(96);
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("op");
        w.Write(string.IsNullOrEmpty(tag) ? "move" : tag);
        w.WritePropertyName("px");
        w.Write(System.Math.Round(pos.x, 2));
        w.WritePropertyName("py");
        w.Write(System.Math.Round(pos.y, 2));
        w.WritePropertyName("pz");
        w.Write(System.Math.Round(pos.z, 2));
        w.WritePropertyName("ry");
        w.Write(System.Math.Round(rotY, 1));
        w.WriteObjectEnd();
        return SubmitTurnOperate(ControllerType.Custom, endTurn ? 3 : 2, sb.ToString(), endTurn);
    }

    public static bool TryParseTurnTransformPayload(string payload, out Vector3 pos, out float rotY) {
        pos = Vector3.zero;
        rotY = 0f;
        if (string.IsNullOrEmpty(payload) || payload[0] != '{') {
            return false;
        }
        try {
            JsonData jd = JsonMapper.ToObject(payload);
            if (jd == null || !jd.IsObject || !jd.Keys.Contains("px") || !jd.Keys.Contains("pz")) {
                return false;
            }
            float px = ReadFloat(jd, "px");
            float py = jd.Keys.Contains("py") ? ReadFloat(jd, "py") : 0f;
            float pz = ReadFloat(jd, "pz");
            rotY = jd.Keys.Contains("ry") ? ReadFloat(jd, "ry") : 0f;
            pos = new Vector3(px, py, pz);
            return true;
        } catch {
            return false;
        }
    }

    private static float ReadFloat(JsonData d, string key) {
        JsonData v = d[key];
        if (v == null) return 0f;
        if (v.IsDouble) return (float)(double)v;
        if (v.IsInt) return (int)v;
        if (v.IsLong) return (long)v;
        float.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float r);
        return r;
    }

    private void DrainTurnStates() {
        lock (_turnLock) {
            while (_turnQueue.Count > 0) {
                _drainBuf.Add(_turnQueue.Dequeue());
            }
        }
        if (_drainBuf.Count == 0) {
            return;
        }

        for (int i = 0; i < _drainBuf.Count; i++) {
            TurnStateMsg state = _drainBuf[i];
            CurrentTurnNo = state.turnNo;
            ActiveUid = state.activeUid;
            RemainSeconds = state.remainMs / 1000f;
            LastReason = state.reason;
            LatestTurnState = state;
            ApplySelfControlLock(!IsMyTurn);
            this.SendEvent(new TurnStateChangedEvent(state, IsMyTurn));
        }
        _drainBuf.Clear();
    }

    private void ApplySelfControlLock(bool locked) {
        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        var self = playerMgr != null ? playerMgr.SelfPlayer : null;
        if (self == null) {
            return;
        }
        self.isLockSpeed = locked;
        if (locked && self.rig != null) {
            self.rig.velocity = Vector3.zero;
        }
    }
}
