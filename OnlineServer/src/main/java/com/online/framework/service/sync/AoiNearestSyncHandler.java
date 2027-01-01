package com.online.framework.service.sync;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.atomic.AtomicLong;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 千人同屏原型同步策略（九宫格 AOI + Top-K 最近玩家 + 迟滞防抖 + 20 Hz 紧凑 JSON 数组合包）：
 * - 进入上限：25 人；移出缓冲上限：32 人（减少边界玩家频繁进出闪烁）
 * - 网格尺寸：20m；若九宫格候选不足则自动逐环扩圈（最多 5 环）
 * - 使用 StringBuilder 直写 JSON，避免每 Tick 大量 JSONObject/JSONArray 对象分配
 * - 下行格式（msg_type=10 / AoiSnapshot）：
 *   {"msg_type":10,"cid":cid,"ts":ms,"e":[[uid,px,py,pz,ry,vx,vy,vz,name]],"u":[[uid,px,py,pz,ry,vx,vy,vz]],"l":[uid]}
 * - PlayerOperat 仅转发给当前 visibleSets 中包含发送者的观察者，避免全服广播。
 */
@Slf4j
public class AoiNearestSyncHandler implements MatchSyncHandler {

    public static final float DEFAULT_CELL_SIZE = 20.0f;
    public static final int DEFAULT_ENTER_LIMIT = 25;
    public static final int DEFAULT_EXIT_LIMIT = 32;
    public static final int DEFAULT_MAX_SEARCH_RINGS = 5;
    public static final long DEFAULT_IDLE_TIMEOUT_MS = 30_000L;
    private static final long ZOMBIE_SWEEP_INTERVAL_MS = 2_000L;

    private static final ThreadLocal<StringBuilder> JSON_BUF =
            ThreadLocal.withInitial(() -> new StringBuilder(1024));

    private final float cellSize;
    private final int enterLimit;
    private final int exitLimit;
    private final int maxSearchRings;
    private final long idleTimeoutMs;
    private volatile long lastZombieSweepMs;

    private static class PlayerSnapshot {
        final int uid;
        volatile String name;
        volatile float px, py, pz;
        volatile float ry;
        volatile float vx, vy, vz;
        volatile long cellKey;
        volatile long lastActiveMs;
        final AtomicLong version = new AtomicLong(1);

        PlayerSnapshot(int uid, String name, float px, float py, float pz, float ry,
                float vx, float vy, float vz, long cellKey, long nowMs) {
            this.uid = uid;
            this.name = name;
            this.px = px;
            this.py = py;
            this.pz = pz;
            this.ry = ry;
            this.vx = vx;
            this.vy = vy;
            this.vz = vz;
            this.cellKey = cellKey;
            this.lastActiveMs = nowMs;
        }

        void appendEnter(StringBuilder sb) {
            sb.append('[').append(uid).append(',')
                    .append(round2(px)).append(',')
                    .append(round2(py)).append(',')
                    .append(round2(pz)).append(',')
                    .append(round1(ry)).append(',')
                    .append(round2(vx)).append(',')
                    .append(round2(vy)).append(',')
                    .append(round2(vz)).append(',');
            appendJsonString(sb, name != null ? name : ("Player_" + uid));
            sb.append(']');
        }

        void appendUpdate(StringBuilder sb) {
            sb.append('[').append(uid).append(',')
                    .append(round2(px)).append(',')
                    .append(round2(py)).append(',')
                    .append(round2(pz)).append(',')
                    .append(round1(ry)).append(',')
                    .append(round2(vx)).append(',')
                    .append(round2(vy)).append(',')
                    .append(round2(vz)).append(']');
        }
    }

    private static class DistCandidate {
        final int uid;
        final double distSq;

        DistCandidate(int uid, double distSq) {
            this.uid = uid;
            this.distSq = distSq;
        }
    }

    private final ConcurrentHashMap<Integer, PlayerSnapshot> snapshots = new ConcurrentHashMap<>();
    private final ConcurrentHashMap<Long, Set<Integer>> grid = new ConcurrentHashMap<>();
    // observerUid -> (targetUid -> lastSentVersion)
    private final ConcurrentHashMap<Integer, Map<Integer, Long>> visibleVersions = new ConcurrentHashMap<>();

    public AoiNearestSyncHandler() {
        this(DEFAULT_CELL_SIZE, DEFAULT_ENTER_LIMIT, DEFAULT_EXIT_LIMIT,
                DEFAULT_MAX_SEARCH_RINGS, DEFAULT_IDLE_TIMEOUT_MS);
    }

    public AoiNearestSyncHandler(float cellSize, int enterLimit, int exitLimit, int maxSearchRings) {
        this(cellSize, enterLimit, exitLimit, maxSearchRings, DEFAULT_IDLE_TIMEOUT_MS);
    }

    public AoiNearestSyncHandler(float cellSize, int enterLimit, int exitLimit,
            int maxSearchRings, long idleTimeoutMs) {
        this.cellSize = Math.max(1.0f, cellSize);
        this.enterLimit = Math.max(1, enterLimit);
        this.exitLimit = Math.max(this.enterLimit, exitLimit);
        this.maxSearchRings = Math.max(1, maxSearchRings);
        this.idleTimeoutMs = Math.max(5_000L, idleTimeoutMs);
    }

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.AOI_NEAREST;
    }

    @Override
    public void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender) {
        float px = createPacket.getFloat("pos_x", 0f);
        float py = createPacket.getFloat("pos_y", 0f);
        float pz = createPacket.getFloat("pos_z", 0f);
        float ry = createPacket.getFloat("rot_y", 0f);
        float[] vel = parseVelocity(createPacket.getStr("velocity", "0,0,0"));
        String name = extractPlayerName(createPacket, uid);

        long cellKey = cellKeyOf(px, pz);
        long nowMs = System.currentTimeMillis();
        PlayerSnapshot snap = new PlayerSnapshot(uid, name, px, py, pz, ry, vel[0], vel[1], vel[2], cellKey, nowMs);

        PlayerSnapshot old = snapshots.put(uid, snap);
        if (old != null && old.cellKey != cellKey) {
            removeFromCell(old.cellKey, uid);
        }
        addToCell(cellKey, uid);
        // 重连或首次入场都重置该观察者的可见版本表，确保下一 Tick 收到完整 enter 快照
        visibleVersions.put(uid, new ConcurrentHashMap<>());
        session.registerPlayer(uid, createPacket, sender);
    }

    @Override
    public void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson,
            RelaySender sender) {
        if (msgType == Util.msgType.PlayerState) {
            PlayerSnapshot snap = snapshots.get(uid);
            if (snap == null) {
                return;
            }
            float px = packet.getFloat("pos_x", snap.px);
            float py = packet.getFloat("pos_y", snap.py);
            float pz = packet.getFloat("pos_z", snap.pz);
            float ry = packet.getFloat("rot_y", snap.ry);
            float[] vel = parseVelocity(packet.getStr("velocity", "0,0,0"));

            snap.px = px;
            snap.py = py;
            snap.pz = pz;
            snap.ry = ry;
            snap.vx = vel[0];
            snap.vy = vel[1];
            snap.vz = vel[2];
            snap.lastActiveMs = System.currentTimeMillis();

            long newCellKey = cellKeyOf(px, pz);
            long oldCellKey = snap.cellKey;
            if (newCellKey != oldCellKey) {
                removeFromCell(oldCellKey, uid);
                addToCell(newCellKey, uid);
                snap.cellKey = newCellKey;
            }
            snap.version.incrementAndGet();
            return;
        }

        if (msgType == Util.msgType.PlayerOperat || msgType == Util.msgType.PlayerCompleteGame) {
            PlayerSnapshot snap = snapshots.get(uid);
            if (snap != null) {
                snap.lastActiveMs = System.currentTimeMillis();
            }
            relayToObservers(session, uid, rawJson);
        }
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        PlayerSnapshot removed = snapshots.remove(uid);
        if (removed != null) {
            removeFromCell(removed.cellKey, uid);
        }
        visibleVersions.remove(uid);
        session.unregisterPlayer(uid);

        StringBuilder sb = JSON_BUF.get();
        sb.setLength(0);
        sb.append("{\"msg_type\":").append(Util.msgType.AoiSnapshot)
                .append(",\"cid\":").append(session.getCid())
                .append(",\"ts\":").append(System.currentTimeMillis())
                .append(",\"l\":[").append(uid).append("]}");
        String leaveJson = sb.toString();

        ConcurrentHashMap<Integer, RelaySender> senders = session.getSenders();
        for (Map.Entry<Integer, Map<Integer, Long>> entry : visibleVersions.entrySet()) {
            Map<Integer, Long> watched = entry.getValue();
            if (watched.remove(uid) != null) {
                MatchSyncSession.safeSend(senders.get(entry.getKey()), leaveJson);
            }
        }
    }

    @Override
    public void onTick(MatchSyncSession session) {
        if (session.isEmpty() || snapshots.isEmpty()) {
            return;
        }

        long now = System.currentTimeMillis();
        sweepIdleZombies(session, now);
        if (session.isEmpty() || snapshots.isEmpty()) {
            return;
        }
        int cid = session.getCid();
        ConcurrentHashMap<Integer, RelaySender> senders = session.getSenders();
        List<DistCandidate> candidates = new ArrayList<>(64);
        Set<Integer> visited = new HashSet<>(64);
        List<PlayerSnapshot> enters = new ArrayList<>(enterLimit);
        List<PlayerSnapshot> updates = new ArrayList<>(exitLimit);
        List<Integer> leaves = new ArrayList<>(16);
        StringBuilder sb = JSON_BUF.get();

        for (Map.Entry<Integer, RelaySender> entry : senders.entrySet()) {
            int observerUid = entry.getKey();
            RelaySender observerSender = entry.getValue();
            PlayerSnapshot selfSnap = snapshots.get(observerUid);
            if (selfSnap == null || observerSender == null) {
                continue;
            }

            Map<Integer, Long> oldVisible = visibleVersions.computeIfAbsent(observerUid, k -> new ConcurrentHashMap<>());
            candidates.clear();
            visited.clear();
            enters.clear();
            updates.clear();
            leaves.clear();

            collectCandidates(observerUid, selfSnap.px, selfSnap.pz, candidates, visited);
            candidates.sort(Comparator.comparingDouble(c -> c.distSq));

            Set<Integer> nextVisible = new HashSet<>(enterLimit + 8);
            int rankLimitForKeep = Math.min(exitLimit, candidates.size());
            for (int i = 0; i < rankLimitForKeep && nextVisible.size() < exitLimit; i++) {
                int candUid = candidates.get(i).uid;
                if (oldVisible.containsKey(candUid)) {
                    nextVisible.add(candUid);
                }
            }
            for (int i = 0; i < candidates.size() && nextVisible.size() < enterLimit; i++) {
                nextVisible.add(candidates.get(i).uid);
            }

            Map<Integer, Long> nextVersions = new HashMap<>(nextVisible.size() * 2);
            for (int targetUid : nextVisible) {
                PlayerSnapshot targetSnap = snapshots.get(targetUid);
                if (targetSnap == null) {
                    continue;
                }
                long curVer = targetSnap.version.get();
                Long prevVer = oldVisible.get(targetUid);
                if (prevVer == null) {
                    enters.add(targetSnap);
                } else if (curVer != prevVer) {
                    updates.add(targetSnap);
                }
                nextVersions.put(targetUid, curVer);
            }

            for (int prevUid : oldVisible.keySet()) {
                if (!nextVisible.contains(prevUid)) {
                    leaves.add(prevUid);
                }
            }

            oldVisible.clear();
            oldVisible.putAll(nextVersions);

            if (enters.isEmpty() && updates.isEmpty() && leaves.isEmpty()) {
                continue;
            }

            sb.setLength(0);
            sb.append("{\"msg_type\":").append(Util.msgType.AoiSnapshot)
                    .append(",\"cid\":").append(cid)
                    .append(",\"ts\":").append(now);

            if (!enters.isEmpty()) {
                sb.append(",\"e\":[");
                for (int i = 0; i < enters.size(); i++) {
                    if (i > 0) sb.append(',');
                    enters.get(i).appendEnter(sb);
                }
                sb.append(']');
            }
            if (!updates.isEmpty()) {
                sb.append(",\"u\":[");
                for (int i = 0; i < updates.size(); i++) {
                    if (i > 0) sb.append(',');
                    updates.get(i).appendUpdate(sb);
                }
                sb.append(']');
            }
            if (!leaves.isEmpty()) {
                sb.append(",\"l\":[");
                for (int i = 0; i < leaves.size(); i++) {
                    if (i > 0) sb.append(',');
                    sb.append(leaves.get(i));
                }
                sb.append(']');
            }
            sb.append('}');

            MatchSyncSession.safeSend(observerSender, sb.toString());
        }
    }

    private void sweepIdleZombies(MatchSyncSession session, long now) {
        if (now - lastZombieSweepMs < ZOMBIE_SWEEP_INTERVAL_MS) {
            return;
        }
        lastZombieSweepMs = now;
        List<Integer> zombies = null;
        for (PlayerSnapshot snap : snapshots.values()) {
            if (now - snap.lastActiveMs > idleTimeoutMs) {
                if (zombies == null) {
                    zombies = new ArrayList<>();
                }
                zombies.add(snap.uid);
            }
        }
        if (zombies != null) {
            for (int zUid : zombies) {
                log.info("MatchRelay[{}] evicting idle zombie: cid={}, uid={}",
                        getMode().getKey(), session.getCid(), zUid);
                onPlayerLeave(session, zUid);
                session.notifyPlayerEvicted(zUid);
            }
        }
    }

    private void collectCandidates(int observerUid, float ox, float oz,
            List<DistCandidate> out, Set<Integer> visited) {
        int cx = cellCoord(ox);
        int cz = cellCoord(oz);

        int totalOthers = Math.max(0, snapshots.size() - 1);
        for (int ring = 0; ring <= maxSearchRings; ring++) {
            for (int dx = -ring; dx <= ring; dx++) {
                for (int dz = -ring; dz <= ring; dz++) {
                    if (ring > 0 && Math.abs(dx) != ring && Math.abs(dz) != ring) {
                        continue;
                    }
                    Set<Integer> bucket = grid.get(packCell(cx + dx, cz + dz));
                    if (bucket == null || bucket.isEmpty()) {
                        continue;
                    }
                    for (int uid : bucket) {
                        if (uid == observerUid || !visited.add(uid)) {
                            continue;
                        }
                        PlayerSnapshot snap = snapshots.get(uid);
                        if (snap == null) {
                            continue;
                        }
                        double ddx = snap.px - ox;
                        double ddz = snap.pz - oz;
                        out.add(new DistCandidate(uid, ddx * ddx + ddz * ddz));
                    }
                }
            }
            if (ring >= 1 && (out.size() >= exitLimit || out.size() >= totalOthers)) {
                break;
            }
        }

        if (out.isEmpty() && totalOthers > 0) {
            for (PlayerSnapshot snap : snapshots.values()) {
                if (snap.uid == observerUid || !visited.add(snap.uid)) {
                    continue;
                }
                double ddx = snap.px - ox;
                double ddz = snap.pz - oz;
                out.add(new DistCandidate(snap.uid, ddx * ddx + ddz * ddz));
            }
        }
    }

    private void relayToObservers(MatchSyncSession session, int senderUid, String rawJson) {
        ConcurrentHashMap<Integer, RelaySender> senders = session.getSenders();
        for (Map.Entry<Integer, Map<Integer, Long>> entry : visibleVersions.entrySet()) {
            int observerUid = entry.getKey();
            if (observerUid == senderUid) {
                continue;
            }
            if (entry.getValue().containsKey(senderUid)) {
                MatchSyncSession.safeSend(senders.get(observerUid), rawJson);
            }
        }
    }

    private void addToCell(long cellKey, int uid) {
        grid.computeIfAbsent(cellKey, k -> ConcurrentHashMap.newKeySet()).add(uid);
    }

    private void removeFromCell(long cellKey, int uid) {
        Set<Integer> bucket = grid.get(cellKey);
        if (bucket != null) {
            bucket.remove(uid);
            if (bucket.isEmpty()) {
                grid.remove(cellKey, bucket);
            }
        }
    }

    private int cellCoord(float v) {
        return (int) Math.floor(v / cellSize);
    }

    private long cellKeyOf(float x, float z) {
        return packCell(cellCoord(x), cellCoord(z));
    }

    private static long packCell(int cx, int cz) {
        return (((long) cx) << 32) ^ (cz & 0xffffffffL);
    }

    private static float[] parseVelocity(String raw) {
        float[] vel = new float[] { 0f, 0f, 0f };
        if (raw == null || raw.isEmpty()) {
            return vel;
        }
        String[] parts = raw.split(",");
        for (int i = 0; i < Math.min(3, parts.length); i++) {
            try {
                vel[i] = Float.parseFloat(parts[i].trim());
            } catch (NumberFormatException ignored) {
            }
        }
        return vel;
    }

    private static String extractPlayerName(JSONObject createPacket, int uid) {
        if (createPacket.containsKey("user_info")) {
            JSONObject info = createPacket.getJSONObject("user_info");
            if (info != null && info.containsKey("name")) {
                return info.getStr("name");
            }
        }
        return "Player_" + uid;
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

    private static double round2(float v) {
        return Math.round(v * 100.0) / 100.0;
    }

    private static double round1(float v) {
        return Math.round(v * 10.0) / 10.0;
    }
}
