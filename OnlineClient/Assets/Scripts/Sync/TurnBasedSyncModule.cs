using LitJson;

/// <summary>
/// 回合/事件驱动同步模块：
/// - 关闭高频 PlayerState 上行与下行
/// - 仅保留离散操作（PlayerOperat）与进退场/结算消息
/// </summary>
public class TurnBasedSyncModule : MatchSyncModuleBase {
    public override MatchSyncMode Mode => MatchSyncMode.TurnBased;
    protected override bool EnablePeriodicStateSync => false;
    protected override bool EnableOperateSync => true;

    public override bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        return msgType == MsgType.PlayerState;
    }
}
