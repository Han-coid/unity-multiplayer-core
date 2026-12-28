package com.online.framework.service.sync;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 回合/事件驱动同步策略：
 * - 丢弃高频 PlayerState 位置状态包
 * - 仅转发离散操作（PlayerOperat）、结算（PlayerCompleteGame）与自定义事件消息
 * 适合棋牌、卡牌、战棋或低频协作类 Demo。
 */
@Slf4j
public class TurnBasedSyncHandler implements MatchSyncHandler {

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.TURN_BASED;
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
        if (msgType == Util.msgType.PlayerState) {
            return;
        }
        session.broadcastToPeers(uid, rawJson);
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        session.unregisterPlayer(uid);
        session.broadcastDel(uid);
    }
}
