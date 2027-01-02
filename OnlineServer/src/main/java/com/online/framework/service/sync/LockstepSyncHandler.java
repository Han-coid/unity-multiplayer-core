package com.online.framework.service.sync;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ThreadLocalRandom;
import java.util.concurrent.atomic.AtomicInteger;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 乐观帧同步策略（LockstepSync）：
 * - 服务端不运行游戏逻辑，按固定 20 Hz（50ms）收集本帧窗口内全员输入并按递增 frameId 广播
 * - 彻底忽略客户端上报的 PlayerState（msg_type=1）
 * - 开局第 0 帧下发统一随机种子（seed）、逻辑帧率（hz=20）与初始定点数出生点（毫米整数）
 * - 维护帧历史缓存（frameHistory），断线重连或观战者可通过 LockstepCatchupReq（msg_type=14）分批快进追帧
 * - 支持客户端定期附带状态哈希（hash），服务端自动比对不同客户端同帧哈希并告警不同步（Desync）
 */
@Slf4j
public class LockstepSyncHandler implements MatchSyncHandler {

    public static final int DEFAULT_LOGIC_HZ = 20;
    public static final int CATCHUP_BATCH_SIZE = 50;
    private static final int MAX_HISTORY_FRAMES = 72_000; // 20 Hz * 3600s = 1 小时

    private static final ThreadLocal<StringBuilder> JSON_BUF =
            ThreadLocal.withInitial(() -> new StringBuilder(512));

    private static final class FrameInput {
        final int uid;
        final int ixMilli;
        final int izMilli;
        final int btns;
        final int opCode;
        final String payload;

        FrameInput(int uid, int ixMilli, int izMilli, int btns, int opCode, String payload) {
            this.uid = uid;
            this.ixMilli = ixMilli;
            this.izMilli = izMilli;
            this.btns = btns;
            this.opCode = opCode;
            this.payload = payload != null ? payload : "";
        }
    }

    private final Object frameLock = new Object();
    private final int seed;
    private final int logicHz;

    // 严格按 uid 升序存储初始出生点 [xMilli, zMilli]，保证全端确定性一致
    private final TreeMap<Integer, int[]> initSpawns = new TreeMap<>();
    private final TreeMap<Integer, FrameInput> pendingInputs = new TreeMap<>();
    private final List<String> frameHistory = new ArrayList<>(256);

    // frameId -> (uid -> reportedStateHash)
    private final ConcurrentHashMap<Integer, ConcurrentHashMap<Integer, Integer>> frameHashes = new ConcurrentHashMap<>();
    private final AtomicInteger desyncCount = new AtomicInteger(0);

    private boolean started;
    private int currentFrame;

    public LockstepSyncHandler() {
        this(ThreadLocalRandom.current().nextInt(1, Integer.MAX_VALUE), DEFAULT_LOGIC_HZ);
    }

    public LockstepSyncHandler(int seed, int logicHz) {
        this.seed = seed == 0 ? 1 : seed;
        this.logicHz = Math.max(5, logicHz);
    }

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.LOCKSTEP;
    }

    public int getSeed() {
        return seed;
    }

    public int getCurrentFrame() {
        synchronized (frameLock) {
            return currentFrame;
        }
    }

    public int getDesyncCount() {
        return desyncCount.get();
    }

    @Override
    public void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender) {
        session.registerPlayer(uid, createPacket, sender);
        session.broadcastCreateAndReplayExisting(uid, createPacket, sender);

        int spawnXMilli = Math.round(createPacket.getFloat("pos_x", 0f) * 1000f);
        int spawnZMilli = Math.round(createPacket.getFloat("pos_z", 0f) * 1000f);

        String frame0Broadcast = null;
        List<String> catchupPackets = null;

        synchronized (frameLock) {
            boolean isNewPlayer = !initSpawns.containsKey(uid);
            if (isNewPlayer) {
                initSpawns.put(uid, new int[] { spawnXMilli, spawnZMilli });
            }

            if (!started) {
                started = true;
                currentFrame = 0;
                frame0Broadcast = buildFrame0JsonLocked(session.getCid());
                frameHistory.clear();
                frameHistory.add(frame0Broadcast);
            } else {
                // 更新第 0 帧出生点快照（若新玩家后入场）并向该玩家推送追帧包
                String updatedFrame0 = buildFrame0JsonLocked(session.getCid());
                if (frameHistory.isEmpty()) {
                    frameHistory.add(updatedFrame0);
                } else {
                    frameHistory.set(0, updatedFrame0);
                }
                if (isNewPlayer && currentFrame == 0) {
                    frame0Broadcast = updatedFrame0;
                } else {
                    catchupPackets = buildCatchupBatchesLocked(session.getCid(), 0);
                }
            }
        }

        if (frame0Broadcast != null) {
            session.broadcastToAll(frame0Broadcast);
        }
        if (catchupPackets != null) {
            for (String batch : catchupPackets) {
                MatchSyncSession.safeSend(sender, batch);
            }
        }

        log.info("MatchRelay[{}] player joined: cid={}, uid={}, frame={}, sessionOnline={}",
                getMode().getKey(), session.getCid(), uid, getCurrentFrame(), session.getOnlineCount());
    }

    @Override
    public void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson,
            RelaySender sender) {
        if (msgType == Util.msgType.PlayerState) {
            return;
        }

        if (msgType == Util.msgType.LockstepInput) {
            int ixMilli = clampInt(packet.getInt("ix", 0), -1000, 1000);
            int izMilli = clampInt(packet.getInt("iz", 0), -1000, 1000);
            int btns = packet.getInt("btns", 0);
            int opCode = packet.getInt("op_code", 0);
            String payload = packet.getStr("payload", "");

            synchronized (frameLock) {
                pendingInputs.put(uid, new FrameInput(uid, ixMilli, izMilli, btns, opCode, payload));
            }

            if (packet.containsKey("hash") && packet.containsKey("f")) {
                int reportedFrame = packet.getInt("f", -1);
                int hash = packet.getInt("hash", 0);
                if (reportedFrame > 0) {
                    recordAndVerifyHash(session.getCid(), reportedFrame, uid, hash);
                }
            }
            return;
        }

        if (msgType == Util.msgType.LockstepCatchupReq) {
            int fromFrame = Math.max(0, packet.getInt("from_frame", 0));
            List<String> batches;
            synchronized (frameLock) {
                batches = buildCatchupBatchesLocked(session.getCid(), fromFrame);
            }
            for (String batch : batches) {
                MatchSyncSession.safeSend(sender, batch);
            }
            return;
        }

        session.broadcastToPeers(uid, rawJson);
    }

    @Override
    public void onTick(MatchSyncSession session) {
        if (session.isEmpty()) {
            return;
        }

        String frameJson;
        synchronized (frameLock) {
            if (!started) {
                return;
            }
            currentFrame++;
            frameJson = buildLogicFrameJsonLocked(session.getCid(), currentFrame);
            pendingInputs.clear();
            if (frameHistory.size() < MAX_HISTORY_FRAMES) {
                frameHistory.add(frameJson);
            }
        }

        session.broadcastToAll(frameJson);
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        session.unregisterPlayer(uid);
        session.broadcastDel(uid);
        synchronized (frameLock) {
            pendingInputs.remove(uid);
            if (session.isEmpty()) {
                started = false;
                currentFrame = 0;
                initSpawns.clear();
                frameHistory.clear();
                frameHashes.clear();
            }
        }
    }

    private void recordAndVerifyHash(int cid, int frameId, int uid, int hash) {
        ConcurrentHashMap<Integer, Integer> perFrame =
                frameHashes.computeIfAbsent(frameId, k -> new ConcurrentHashMap<>());
        perFrame.put(uid, hash);
        for (Map.Entry<Integer, Integer> entry : perFrame.entrySet()) {
            if (entry.getKey() != uid && entry.getValue() != hash) {
                int count = desyncCount.incrementAndGet();
                log.warn("MatchRelay[lockstep] DESYNC detected! cid={}, frame={}, uidA={} hashA={}, uidB={} hashB={}, totalDesyncs={}",
                        cid, frameId, entry.getKey(), entry.getValue(), uid, hash, count);
                break;
            }
        }
        // 清理过早的历史哈希，防止内存增长
        if (frameHashes.size() > 64) {
            int cutoff = frameId - 64;
            frameHashes.keySet().removeIf(k -> k < cutoff);
        }
    }

    private String buildFrame0JsonLocked(int cid) {
        StringBuilder sb = JSON_BUF.get();
        sb.setLength(0);
        sb.append("{\"msg_type\":").append(Util.msgType.LockstepFrame)
                .append(",\"cid\":").append(cid)
                .append(",\"f\":0,\"seed\":").append(seed)
                .append(",\"hz\":").append(logicHz)
                .append(",\"init\":[");
        boolean first = true;
        for (Map.Entry<Integer, int[]> entry : initSpawns.entrySet()) {
            if (!first) sb.append(',');
            first = false;
            int[] pos = entry.getValue();
            sb.append('[').append(entry.getKey()).append(',')
                    .append(pos[0]).append(',').append(pos[1]).append(']');
        }
        sb.append("],\"in\":[]}");
        return sb.toString();
    }

    private String buildLogicFrameJsonLocked(int cid, int frameId) {
        StringBuilder sb = JSON_BUF.get();
        sb.setLength(0);
        sb.append("{\"msg_type\":").append(Util.msgType.LockstepFrame)
                .append(",\"cid\":").append(cid)
                .append(",\"f\":").append(frameId)
                .append(",\"in\":[");
        boolean first = true;
        for (FrameInput input : pendingInputs.values()) {
            if (!first) sb.append(',');
            first = false;
            sb.append('[').append(input.uid).append(',')
                    .append(input.ixMilli).append(',')
                    .append(input.izMilli).append(',')
                    .append(input.btns).append(',')
                    .append(input.opCode).append(',');
            appendJsonString(sb, input.payload);
            sb.append(']');
        }
        sb.append("]}");
        return sb.toString();
    }

    private List<String> buildCatchupBatchesLocked(int cid, int fromFrame) {
        List<String> batches = new ArrayList<>();
        if (frameHistory.isEmpty() || fromFrame >= frameHistory.size()) {
            return batches;
        }
        int total = frameHistory.size();
        for (int start = fromFrame; start < total; start += CATCHUP_BATCH_SIZE) {
            int end = Math.min(total, start + CATCHUP_BATCH_SIZE);
            StringBuilder sb = JSON_BUF.get();
            sb.setLength(0);
            sb.append("{\"msg_type\":").append(Util.msgType.LockstepFrame)
                    .append(",\"cid\":").append(cid)
                    .append(",\"catchup\":true,\"seed\":").append(seed)
                    .append(",\"hz\":").append(logicHz)
                    .append(",\"latest\":").append(currentFrame)
                    .append(",\"frames\":[");
            for (int i = start; i < end; i++) {
                if (i > start) sb.append(',');
                sb.append(frameHistory.get(i));
            }
            sb.append("]}");
            batches.add(sb.toString());
        }
        return batches;
    }

    private static int clampInt(int v, int min, int max) {
        return Math.max(min, Math.min(max, v));
    }

    private static void appendJsonString(StringBuilder sb, String s) {
        sb.append('"');
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            switch (c) {
                case '"': sb.append("\\\""); break;
                case '\\': sb.append("\\\\"); break;
                case '\b': sb.append("\\b"); break;
                case '\f': sb.append("\\f"); break;
                case '\n': sb.append("\\n"); break;
                case '\r': sb.append("\\r"); break;
                case '\t': sb.append("\\t"); break;
                default:
                    if (c < 0x20) {
                        sb.append(String.format("\\u%04x", (int) c));
                    } else {
                        sb.append(c);
                    }
            }
        }
        sb.append('"');
    }
}
