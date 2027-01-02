package com.online.framework.service.sync;

import cn.hutool.core.util.StrUtil;

/**
 * 局内同步模式枚举：
 * - RELAY_STATE_OP：状态快照 + 离散操作双流中继（默认，兼容原协议）
 * - STATE_SNAPSHOT：纯状态快照同步（忽略高频操作事件，向后入场者补发最新状态）
 * - TURN_BASED：回合/事件驱动同步（权威回合状态机：行动权/防重放/30s 超时/历史补发）
 * - AOI_NEAREST：千人同屏原型（九宫格 AOI + 最近 25 人 / 移出缓冲 32 人 + 20 Hz 紧凑数组合包）
 * - AUTHORITATIVE_TICK：服务端权威模拟（客户端仅上报输入，服务端 20 Hz 裁决位姿/边界/障碍碰撞并下发带 ack 的权威快照）
 * - LOCKSTEP：乐观帧同步（服务端 20 Hz 收集输入并广播确定性 frameId，支持断线追帧与状态哈希一致性检测）
 */
public enum MatchSyncMode {
    RELAY_STATE_OP("relay_state_op"),
    STATE_SNAPSHOT("state_snapshot"),
    TURN_BASED("turn_based"),
    AOI_NEAREST("aoi_nearest"),
    AUTHORITATIVE_TICK("authoritative_tick"),
    LOCKSTEP("lockstep");

    private final String key;

    MatchSyncMode(String key) {
        this.key = key;
    }

    public String getKey() {
        return key;
    }

    public static MatchSyncMode fromKey(String raw) {
        if (StrUtil.isBlank(raw)) {
            return RELAY_STATE_OP;
        }
        String normalized = raw.trim().toLowerCase();
        for (MatchSyncMode mode : values()) {
            if (mode.key.equals(normalized) || mode.name().toLowerCase().equals(normalized)) {
                return mode;
            }
        }
        return RELAY_STATE_OP;
    }
}
