package com.online.framework.service.sync;

import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.function.IntConsumer;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 单个场次（cid）的同步上下文容器：
 * 持有在线玩家发送端、建角快照与当前绑定的 MatchSyncHandler。
 */
@Slf4j
public class MatchSyncSession {

    private final int cid;
    private volatile MatchSyncHandler handler;
    private final IntConsumer onPlayerEvicted;
    private final ConcurrentHashMap<Integer, RelaySender> senders = new ConcurrentHashMap<>();
    private final ConcurrentHashMap<Integer, JSONObject> createPlayerMsgs = new ConcurrentHashMap<>();
    private final ConcurrentHashMap<Integer, String> activeConnKeys = new ConcurrentHashMap<>();

    public MatchSyncSession(int cid, MatchSyncHandler handler) {
        this(cid, handler, null);
    }

    public MatchSyncSession(int cid, MatchSyncHandler handler, IntConsumer onPlayerEvicted) {
        this.cid = cid;
        this.handler = handler;
        this.onPlayerEvicted = onPlayerEvicted;
    }

    public void notifyPlayerEvicted(int uid) {
        if (onPlayerEvicted != null) {
            onPlayerEvicted.accept(uid);
        }
    }

    public int getCid() {
        return cid;
    }

    public MatchSyncHandler getHandler() {
        return handler;
    }

    public void setHandler(MatchSyncHandler handler) {
        this.handler = handler;
    }

    public ConcurrentHashMap<Integer, RelaySender> getSenders() {
        return senders;
    }

    public ConcurrentHashMap<Integer, JSONObject> getCreatePlayerMsgs() {
        return createPlayerMsgs;
    }

    public int getOnlineCount() {
        return senders.size();
    }

    public boolean isEmpty() {
        return senders.isEmpty();
    }

    public String bindConnection(int uid, String connKey) {
        if (connKey == null) {
            return null;
        }
        return activeConnKeys.put(uid, connKey);
    }

    public boolean isCurrentConnection(int uid, String connKey) {
        return connKey != null && connKey.equals(activeConnKeys.get(uid));
    }

    public void registerPlayer(int uid, JSONObject createPacket, RelaySender sender) {
        senders.put(uid, sender);
        createPlayerMsgs.put(uid, createPacket);
    }

    public void unregisterPlayer(int uid) {
        senders.remove(uid);
        createPlayerMsgs.remove(uid);
        activeConnKeys.remove(uid);
    }

    public void broadcastCreateAndReplayExisting(int newcomerUid, JSONObject createPacket, RelaySender newcomerSender) {
        String newcomerJson = createPacket.toString();
        for (Map.Entry<Integer, RelaySender> entry : senders.entrySet()) {
            int peerUid = entry.getKey();
            if (peerUid == newcomerUid) {
                continue;
            }
            safeSend(entry.getValue(), newcomerJson);
            JSONObject existingCreate = createPlayerMsgs.get(peerUid);
            if (existingCreate != null) {
                safeSend(newcomerSender, existingCreate.toString());
            }
        }
    }

    public void broadcastDel(int leftUid) {
        if (senders.isEmpty()) {
            return;
        }
        JSONObject delMsg = new JSONObject();
        delMsg.set("msg_type", Util.msgType.DelPlayer);
        delMsg.set("cid", cid);
        delMsg.set("uid", leftUid);
        delMsg.set("timestamp", System.currentTimeMillis());
        broadcastToAll(delMsg.toString());
    }

    public void broadcastToPeers(int senderUid, String rawJson) {
        for (Map.Entry<Integer, RelaySender> entry : senders.entrySet()) {
            if (entry.getKey() != senderUid) {
                safeSend(entry.getValue(), rawJson);
            }
        }
    }

    public void broadcastToAll(String rawJson) {
        for (RelaySender peerSender : senders.values()) {
            safeSend(peerSender, rawJson);
        }
    }

    public static void safeSend(RelaySender sender, String text) {
        if (sender == null) {
            return;
        }
        try {
            sender.send(text);
        } catch (Exception e) {
            log.warn("MatchSyncSession send failed: {}", e.getMessage());
        }
    }
}
