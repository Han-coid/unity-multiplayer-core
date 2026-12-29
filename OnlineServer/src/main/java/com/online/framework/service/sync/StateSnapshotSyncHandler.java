package com.online.framework.service.sync;

import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 纯状态快照同步策略：
 * - 缓存每个玩家最新一条 PlayerState，后入场玩家可立即收到当前状态快照
 * - 丢弃高频 PlayerOperat 操作消息，适合自由漫游 / 展厅 / 观战类 Demo
 */
@Slf4j
public class StateSnapshotSyncHandler implements MatchSyncHandler {

    private final ConcurrentHashMap<Integer, String> latestStates = new ConcurrentHashMap<>();

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.STATE_SNAPSHOT;
    }

    @Override
    public void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender) {
        session.registerPlayer(uid, createPacket, sender);
        session.broadcastCreateAndReplayExisting(uid, createPacket, sender);

        for (Map.Entry<Integer, String> entry : latestStates.entrySet()) {
            if (entry.getKey() != uid) {
                MatchSyncSession.safeSend(sender, entry.getValue());
            }
        }
        log.info("MatchRelay[{}] player joined: cid={}, uid={}, sessionOnline={}",
                getMode().getKey(), session.getCid(), uid, session.getOnlineCount());
    }

    @Override
    public void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson,
            RelaySender sender) {
        if (msgType == Util.msgType.PlayerOperat) {
            return;
        }
        if (msgType == Util.msgType.PlayerState) {
            latestStates.put(uid, rawJson);
        }
        session.broadcastToPeers(uid, rawJson);
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        latestStates.remove(uid);
        session.unregisterPlayer(uid);
        session.broadcastDel(uid);
    }
}
