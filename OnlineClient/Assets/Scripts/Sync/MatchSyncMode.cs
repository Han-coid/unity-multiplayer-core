public enum MatchSyncMode {
    /// <summary>
    /// 状态快照 + 离散操作双流中继（默认，完整兼容原协议）
    /// </summary>
    RelayStateOp = 0,

    /// <summary>
    /// 纯状态快照同步（忽略高频 PlayerOperat）
    /// </summary>
    StateSnapshot = 1,

    /// <summary>
    /// 回合/事件驱动同步（忽略高频 PlayerState，仅转发操作与生命周期消息）
    /// </summary>
    TurnBased = 2,

    /// <summary>
    /// 千人同屏原型（九宫格 AOI + 最近 25 人 / 移出缓冲 32 人 + 20 Hz 紧凑数组合包）
    /// </summary>
    AoiNearest = 3,

    /// <summary>
    /// 服务端权威模拟（客户端上报输入 + CSP 预测回滚，服务端 20 Hz 裁决位姿/碰撞并下发权威快照）
    /// </summary>
    AuthoritativeTick = 4,

    /// <summary>
    /// 乐观帧同步（服务端 20 Hz 收集输入广播 frameId，客户端定点数确定性推演 + 断线追帧 + 哈希校验）
    /// </summary>
    Lockstep = 5
}

public static class MatchSyncModeExtensions {
    public static string ToServerKey(this MatchSyncMode mode) {
        switch (mode) {
            case MatchSyncMode.StateSnapshot:
                return "state_snapshot";
            case MatchSyncMode.TurnBased:
                return "turn_based";
            case MatchSyncMode.AoiNearest:
                return "aoi_nearest";
            case MatchSyncMode.AuthoritativeTick:
                return "authoritative_tick";
            case MatchSyncMode.Lockstep:
                return "lockstep";
            default:
                return "relay_state_op";
        }
    }
}
