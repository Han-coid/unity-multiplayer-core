package com.online.framework.service.sync;

import cn.hutool.core.util.StrUtil;

/**
 * 局内同步模式枚举：
 * - RELAY_STATE_OP：状态快照 + 离散操作双流中继（默认，兼容原协议）
 * - STATE_SNAPSHOT：纯状态快照同步（忽略高频操作事件，向后入场者补发最新状态）
 * - TURN_BASED：回合/事件驱动同步（忽略高频位置状态，仅转发操作与结算消息）
 * - AOI_NEAREST：千人同屏原型（九宫格 AOI + 最近 25 人 / 移出缓冲 32 人 + 20 Hz 紧凑数组合包）
 */
public enum MatchSyncMode {
    RELAY_STATE_OP("relay_state_op"),
    STATE_SNAPSHOT("state_snapshot"),
    TURN_BASED("turn_based"),
    AOI_NEAREST("aoi_nearest");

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
