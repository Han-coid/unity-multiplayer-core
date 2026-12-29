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
    AoiNearest = 3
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
            default:
                return "relay_state_op";
        }
    }
}
