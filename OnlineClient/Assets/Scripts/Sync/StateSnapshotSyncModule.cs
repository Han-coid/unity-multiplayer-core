using LitJson;

/// <summary>
/// 纯状态快照同步模块：
/// - 定时上行 PlayerState
/// - 忽略 PlayerOperat 上行与下行
/// </summary>
public class StateSnapshotSyncModule : MatchSyncModuleBase {
    public override MatchSyncMode Mode => MatchSyncMode.StateSnapshot;
    protected override bool EnablePeriodicStateSync => true;
    protected override bool EnableOperateSync => false;

    public override bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        return msgType == MsgType.PlayerOperat;
    }
}
