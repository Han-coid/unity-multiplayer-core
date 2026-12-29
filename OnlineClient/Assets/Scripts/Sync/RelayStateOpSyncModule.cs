/// <summary>
/// 默认同步模块：10Hz 状态快照 + 即时操作事件双流中继（完整兼容原行为）。
/// </summary>
public class RelayStateOpSyncModule : MatchSyncModuleBase {
    public override MatchSyncMode Mode => MatchSyncMode.RelayStateOp;
    protected override bool EnablePeriodicStateSync => true;
    protected override bool EnableOperateSync => true;
}
