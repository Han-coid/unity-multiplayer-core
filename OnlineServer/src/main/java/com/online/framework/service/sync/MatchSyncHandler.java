package com.online.framework.service.sync;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;

/**
 * 局内同步策略处理器接口：
 * 与底层 WebSocket / KCP 传输协议彻底解耦，不同 Demo 可按场次绑定不同实现。
 */
public interface MatchSyncHandler {

    MatchSyncMode getMode();

    void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender);

    void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson, RelaySender sender);

    void onPlayerLeave(MatchSyncSession session, int uid);

    /**
     * 可选定时 Tick 钩子（默认空实现；AOI_NEAREST / 帧同步 / 服务端权威模式可覆写）。
     */
    default void onTick(MatchSyncSession session) {
    }
}
