package com.online.framework.service;

import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import java.util.function.Supplier;

import javax.annotation.PreDestroy;

import cn.hutool.json.JSONObject;
import com.online.framework.service.sync.MatchSyncHandler;
import com.online.framework.service.sync.MatchSyncHandlerFactory;
import com.online.framework.service.sync.MatchSyncMode;
import com.online.framework.service.sync.MatchSyncSession;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Service;

/**
 * 统一跨协议局内同步调度服务：
 * 同时承载 WebSocket（MatchWebSocket）与 KCP（KCPRttController）客户端，
 * 按场次 cid 分组并委托给可插拔的 MatchSyncHandler 策略执行同步逻辑。
 * 默认使用 MatchSyncMode.RELAY_STATE_OP，与原有协议完全兼容。
 */
@Slf4j
@Service
public class MatchRelayService {

    public interface RelaySender {
        void send(String jsonText);
    }

    private static class ClientBinding {
        final int cid;
        final int uid;

        ClientBinding(int cid, int uid) {
            this.cid = cid;
            this.uid = uid;
        }
    }

    private final MatchSyncHandlerFactory handlerFactory = new MatchSyncHandlerFactory();
    private final ConcurrentHashMap<Integer, MatchSyncMode> configuredModesByCid = new ConcurrentHashMap<>();
    private final ConcurrentHashMap<Integer, MatchSyncSession> sessionsByCid = new ConcurrentHashMap<>();
    private final ConcurrentHashMap<String, ClientBinding> connBindings = new ConcurrentHashMap<>();
    private final ScheduledExecutorService tickExecutor;

    public MatchRelayService() {
        this.tickExecutor = Executors.newSingleThreadScheduledExecutor(r -> {
            Thread t = new Thread(r, "match-sync-tick");
            t.setDaemon(true);
            return t;
        });
        // 20 Hz (50ms) 统一驱动需要定时合包/模拟的同步策略（如 AOI_NEAREST）
        this.tickExecutor.scheduleAtFixedRate(this::tickSessions, 50, 50, TimeUnit.MILLISECONDS);
    }

    private void tickSessions() {
        for (MatchSyncSession session : sessionsByCid.values()) {
            try {
                if (!session.isEmpty()) {
                    session.getHandler().onTick(session);
                }
            } catch (Exception e) {
                log.warn("MatchRelay tick error (cid={}): {}", session.getCid(), e.getMessage());
            }
        }
    }

    @PreDestroy
    public void shutdown() {
        tickExecutor.shutdownNow();
    }

    public void registerHandler(MatchSyncMode mode, Supplier<MatchSyncHandler> supplier) {
        handlerFactory.register(mode, supplier);
    }

    public void setSessionSyncMode(int cid, MatchSyncMode mode) {
        MatchSyncMode target = mode != null ? mode : MatchSyncMode.RELAY_STATE_OP;
        configuredModesByCid.put(cid, target);
        MatchSyncSession existing = sessionsByCid.get(cid);
        if (existing != null && existing.getHandler().getMode() != target) {
            existing.setHandler(handlerFactory.create(target));
            log.info("MatchRelay switched sync mode: cid={}, mode={}", cid, target.getKey());
        }
    }

    public MatchSyncMode getSessionSyncMode(int cid) {
        MatchSyncSession existing = sessionsByCid.get(cid);
        if (existing != null) {
            return existing.getHandler().getMode();
        }
        return configuredModesByCid.getOrDefault(cid, MatchSyncMode.RELAY_STATE_OP);
    }

    public int getOnlineCountInSession(int cid) {
        MatchSyncSession session = sessionsByCid.get(cid);
        return session != null ? session.getOnlineCount() : 0;
    }

    public int getTotalOnlineCount() {
        return connBindings.size();
    }

    public void handlePacket(String connKey, String rawJson, RelaySender sender) {
        JSONObject packet = new JSONObject(rawJson);
        int msgType = packet.getInt("msg_type", -1);
        int cid = packet.getInt("cid", 0);
        int uid = packet.getInt("uid", 0);

        if (packet.containsKey("sync_mode")) {
            MatchSyncMode requested = MatchSyncMode.fromKey(packet.getStr("sync_mode"));
            configuredModesByCid.putIfAbsent(cid, requested);
        }

        if (msgType == Util.msgType.CreatePlayer) {
            if (uid <= 0 && packet.containsKey("user_info")) {
                uid = packet.getJSONObject("user_info").getInt("uid", 0);
            }
            if (uid <= 0) {
                return;
            }
            MatchSyncSession session = getOrCreateSession(cid);
            String previousConnKey = session.bindConnection(uid, connKey);
            if (previousConnKey != null && !previousConnKey.equals(connKey)) {
                connBindings.remove(previousConnKey);
            }
            connBindings.put(connKey, new ClientBinding(cid, uid));
            session.getHandler().onPlayerJoin(session, uid, packet, sender);
        } else if (msgType == Util.msgType.DelPlayer) {
            connBindings.remove(connKey);
            removePlayerFromSession(cid, uid);
        } else {
            MatchSyncSession session = sessionsByCid.get(cid);
            if (session != null) {
                session.getHandler().onPacket(session, uid, msgType, packet, rawJson, sender);
            }
        }
    }

    public void handleDisconnect(String connKey) {
        ClientBinding binding = connBindings.remove(connKey);
        if (binding == null) {
            return;
        }
        MatchSyncSession session = sessionsByCid.get(binding.cid);
        if (session != null && !session.isCurrentConnection(binding.uid, connKey)) {
            log.debug("MatchRelay ignoring stale disconnect: cid={}, uid={}, connKey={}",
                    binding.cid, binding.uid, connKey);
            return;
        }
        removePlayerFromSession(binding.cid, binding.uid);
    }

    private MatchSyncSession getOrCreateSession(int cid) {
        return sessionsByCid.computeIfAbsent(cid, k -> {
            MatchSyncMode mode = configuredModesByCid.getOrDefault(k, MatchSyncMode.RELAY_STATE_OP);
            return new MatchSyncSession(k, handlerFactory.create(mode), uid -> onSessionPlayerEvicted(k, uid));
        });
    }

    private void onSessionPlayerEvicted(int cid, int uid) {
        connBindings.entrySet().removeIf(e -> e.getValue().cid == cid && e.getValue().uid == uid);
        MatchSyncSession session = sessionsByCid.get(cid);
        if (session != null && session.isEmpty()) {
            sessionsByCid.remove(cid, session);
            configuredModesByCid.remove(cid);
        }
    }

    private void removePlayerFromSession(int cid, int uid) {
        MatchSyncSession session = sessionsByCid.get(cid);
        if (session == null) {
            return;
        }
        session.getHandler().onPlayerLeave(session, uid);
        if (session.isEmpty()) {
            sessionsByCid.remove(cid, session);
            configuredModesByCid.remove(cid);
        }
    }
}
