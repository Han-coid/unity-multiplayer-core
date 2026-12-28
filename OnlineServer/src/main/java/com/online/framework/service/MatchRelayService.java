package com.online.framework.service;

import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

import cn.hutool.json.JSONObject;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Service;

/**
 * 统一跨协议局内实时状态与操作转发服务：
 * 同时承载 WebSocket（MatchWebSocket）与 KCP（KCPRttController）客户端，
 * 按场次 cid 分组路由，彻底修复 KCPRttController 共享成员变量覆盖、
 * WebSocket 并发 sendText 崩溃、多人进场重复广播 CreatePlayer 及断线不清理等缺陷。
 */
@Slf4j
@Service
public class MatchRelayService {

    public interface RelaySender {
        void send(String jsonText);
    }

    private static class SessionGroup {
        final ConcurrentHashMap<Integer, RelaySender> senders = new ConcurrentHashMap<>();
        final ConcurrentHashMap<Integer, JSONObject> createPlayerMsgs = new ConcurrentHashMap<>();
    }

    private static class ClientBinding {
        final int cid;
        final int uid;

        ClientBinding(int cid, int uid) {
            this.cid = cid;
            this.uid = uid;
        }
    }

    private final ConcurrentHashMap<Integer, SessionGroup> sessionsByCid = new ConcurrentHashMap<>();
    private final ConcurrentHashMap<String, ClientBinding> connBindings = new ConcurrentHashMap<>();

    public int getOnlineCountInSession(int cid) {
        SessionGroup group = sessionsByCid.get(cid);
        return group != null ? group.senders.size() : 0;
    }

    public int getTotalOnlineCount() {
        return connBindings.size();
    }

    public void handlePacket(String connKey, String rawJson, RelaySender sender) {
        JSONObject packet = new JSONObject(rawJson);
        int msgType = packet.getInt("msg_type", -1);
        int cid = packet.getInt("cid", 0);
        int uid = packet.getInt("uid", 0);
        if (msgType == Util.msgType.CreatePlayer) {
            if (uid <= 0 && packet.containsKey("user_info")) {
                uid = packet.getJSONObject("user_info").getInt("uid", 0);
            }
            onCreatePlayer(connKey, cid, uid, packet, sender);
        } else if (msgType == Util.msgType.DelPlayer) {
            onRemovePlayer(connKey, cid, uid);
        } else {
            relayToPeers(cid, uid, rawJson);
        }
    }

    private void onCreatePlayer(String connKey, int cid, int uid, JSONObject createPacket, RelaySender sender) {
        if (uid <= 0) {
            return;
        }
        SessionGroup group = sessionsByCid.computeIfAbsent(cid, k -> new SessionGroup());
        connBindings.put(connKey, new ClientBinding(cid, uid));
        group.senders.put(uid, sender);
        group.createPlayerMsgs.put(uid, createPacket);

        String newcomerJson = createPacket.toString();
        for (Map.Entry<Integer, RelaySender> entry : group.senders.entrySet()) {
            int peerUid = entry.getKey();
            if (peerUid == uid) {
                continue;
            }
            // 1) 向已有对端广播新玩家的 CreatePlayer
            safeSend(entry.getValue(), newcomerJson);
            // 2) 向新玩家补发该已有对端的 CreatePlayer（避免原版对老玩家重复 N^2 广播）
            JSONObject existingCreate = group.createPlayerMsgs.get(peerUid);
            if (existingCreate != null) {
                safeSend(sender, existingCreate.toString());
            }
        }
        log.info("MatchRelay player joined: cid={}, uid={}, sessionOnline={}", cid, uid, group.senders.size());
    }

    private void relayToPeers(int cid, int senderUid, String rawJson) {
        SessionGroup group = sessionsByCid.get(cid);
        if (group == null) {
            return;
        }
        for (Map.Entry<Integer, RelaySender> entry : group.senders.entrySet()) {
            if (entry.getKey() != senderUid) {
                safeSend(entry.getValue(), rawJson);
            }
        }
    }

    public void handleDisconnect(String connKey) {
        ClientBinding binding = connBindings.remove(connKey);
        if (binding == null) {
            return;
        }
        removeAndBroadcastDel(binding.cid, binding.uid);
    }

    private void onRemovePlayer(String connKey, int cid, int uid) {
        connBindings.remove(connKey);
        removeAndBroadcastDel(cid, uid);
    }

    private void removeAndBroadcastDel(int cid, int uid) {
        SessionGroup group = sessionsByCid.get(cid);
        if (group == null) {
            return;
        }
        group.senders.remove(uid);
        group.createPlayerMsgs.remove(uid);

        if (group.senders.isEmpty()) {
            sessionsByCid.remove(cid, group);
            return;
        }

        JSONObject delMsg = new JSONObject();
        delMsg.set("msg_type", Util.msgType.DelPlayer);
        delMsg.set("cid", cid);
        delMsg.set("uid", uid);
        delMsg.set("timestamp", System.currentTimeMillis());
        String delText = delMsg.toString();
        for (RelaySender peerSender : group.senders.values()) {
            safeSend(peerSender, delText);
        }
        log.info("MatchRelay player left: cid={}, uid={}, remaining={}", cid, uid, group.senders.size());
    }

    private static void safeSend(RelaySender sender, String text) {
        if (sender == null) {
            return;
        }
        try {
            sender.send(text);
        } catch (Exception e) {
            log.warn("MatchRelay send failed: {}", e.getMessage());
        }
    }
}
