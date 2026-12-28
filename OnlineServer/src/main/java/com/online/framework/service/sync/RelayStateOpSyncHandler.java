package com.online.framework.service.sync;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import lombok.extern.slf4j.Slf4j;

/**
 * 默认同步策略：状态快照 + 离散操作双流中继（完整保留原有行为，零回归）。
 */
@Slf4j
public class RelayStateOpSyncHandler implements MatchSyncHandler {

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.RELAY_STATE_OP;
    }

    @Override
    public void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender) {
        session.registerPlayer(uid, createPacket, sender);
        session.broadcastCreateAndReplayExisting(uid, createPacket, sender);
        log.info("MatchRelay[{}] player joined: cid={}, uid={}, sessionOnline={}",
                getMode().getKey(), session.getCid(), uid, session.getOnlineCount());
    }

    @Override
    public void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson,
            RelaySender sender) {
        session.broadcastToPeers(uid, rawJson);
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        session.unregisterPlayer(uid);
        session.broadcastDel(uid);
        if (!session.isEmpty()) {
            log.info("MatchRelay[{}] player left: cid={}, uid={}, remaining={}",
                    getMode().getKey(), session.getCid(), uid, session.getOnlineCount());
        }
    }
}
