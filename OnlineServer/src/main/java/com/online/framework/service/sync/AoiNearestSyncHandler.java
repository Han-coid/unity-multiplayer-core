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

import cn.hutool.json.JSONArray;
import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 千人同屏原型同步策略（九宫格 AOI + Top-K 最近玩家 + 迟滞防抖 + 20 Hz 紧凑 JSON 数组合包）：
 * - 进入上限：25 人；移出缓冲上限：32 人（减少边界玩家频繁进出闪烁）
 * - 网格尺寸：20m；若九宫格候选不足 25 人则自动逐环扩圈（最多 5 环）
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

    private final float cellSize;
    private final int enterLimit;
    private final int exitLimit;
    private final int maxSearchRings;

    private static class PlayerSnapshot {
        final int uid;
        volatile String name;
        volatile float px, py, pz;
        volatile float ry;
        volatile float vx, vy, vz;
        volatile long cellKey;
        final AtomicLong version = new AtomicLong(1);

        PlayerSnapshot(int uid, String name, float px, float py, float pz, float ry,
                float vx, float vy, float vz, long cellKey) {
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
        }

        JSONArray toEnterArray() {
            JSONArray arr = new JSONArray();
            arr.add(uid);
            arr.add(round2(px));
            arr.add(round2(py));
            arr.add(round2(pz));
            arr.add(round1(ry));
            arr.add(round2(vx));
            arr.add(round2(vy));
            arr.add(round2(vz));
            arr.add(name != null ? name : ("Player_" + uid));
            return arr;
        }

        JSONArray toUpdateArray() {
            JSONArray arr = new JSONArray();
            arr.add(uid);
            arr.add(round2(px));
            arr.add(round2(py));
            arr.add(round2(pz));
            arr.add(round1(ry));
            arr.add(round2(vx));
            arr.add(round2(vy));
            arr.add(round2(vz));
            return arr;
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
        this(DEFAULT_CELL_SIZE, DEFAULT_ENTER_LIMIT, DEFAULT_EXIT_LIMIT, DEFAULT_MAX_SEARCH_RINGS);
    }

    public AoiNearestSyncHandler(float cellSize, int enterLimit, int exitLimit, int maxSearchRings) {
        this.cellSize = Math.max(1.0f, cellSize);
        this.enterLimit = Math.max(1, enterLimit);
        this.exitLimit = Math.max(this.enterLimit, exitLimit);
        this.maxSearchRings = Math.max(1, maxSearchRings);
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
        PlayerSnapshot snap = new PlayerSnapshot(uid, name, px, py, pz, ry, vel[0], vel[1], vel[2], cellKey);

        PlayerSnapshot old = snapshots.put(uid, snap);
        if (old != null && old.cellKey != cellKey) {
            removeFromCell(old.cellKey, uid);
        }
        addToCell(cellKey, uid);
        visibleVersions.computeIfAbsent(uid, k -> new ConcurrentHashMap<>());
        session.registerPlayer(uid, createPacket, sender);

        // 注意：千人同屏模式下不在此广播 CreatePlayer，交由 20Hz onTick 增量下发 enter
        log.info("MatchRelay[{}] player joined: cid={}, uid={}, sessionOnline={}",
                getMode().getKey(), session.getCid(), uid, session.getOnlineCount());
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

        // 立即向正在观看该玩家的观察者推送 leave
        JSONObject leavePacket = new JSONObject();
        leavePacket.set("msg_type", Util.msgType.AoiSnapshot);
        leavePacket.set("cid", session.getCid());
        leavePacket.set("ts", System.currentTimeMillis());
        JSONArray leaveArr = new JSONArray();
        leaveArr.add(uid);
        leavePacket.set("l", leaveArr);
        String leaveJson = leavePacket.toString();

        for (Map.Entry<Integer, Map<Integer, Long>> entry : visibleVersions.entrySet()) {
            Map<Integer, Long> watched = entry.getValue();
            if (watched.remove(uid) != null) {
                RelaySender observerSender = session.getSenders().get(entry.getKey());
                MatchSyncSession.safeSend(observerSender, leaveJson);
            }
        }
    }

    @Override
    public void onTick(MatchSyncSession session) {
        if (session.isEmpty() || snapshots.isEmpty()) {
            return;
        }

        long now = System.currentTimeMillis();
        int cid = session.getCid();
        ConcurrentHashMap<Integer, RelaySender> senders = session.getSenders();
        List<DistCandidate> candidates = new ArrayList<>(64);
        Set<Integer> visited = new HashSet<>(64);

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

            collectCandidates(observerUid, selfSnap.px, selfSnap.pz, candidates, visited);
            candidates.sort(Comparator.comparingDouble(c -> c.distSq));

            Set<Integer> nextVisible = new HashSet<>(enterLimit + 8);
            // 1) 迟滞缓冲：已可见玩家只要还在 exitLimit 名以内就继续保留
            int rankLimitForKeep = Math.min(exitLimit, candidates.size());
            for (int i = 0; i < rankLimitForKeep && nextVisible.size() < exitLimit; i++) {
                int candUid = candidates.get(i).uid;
                if (oldVisible.containsKey(candUid)) {
                    nextVisible.add(candUid);
                }
            }
            // 2) 用最近候选人补足到 enterLimit
            for (int i = 0; i < candidates.size() && nextVisible.size() < enterLimit; i++) {
                nextVisible.add(candidates.get(i).uid);
            }

            JSONArray enterArr = null;
            JSONArray updateArr = null;
            JSONArray leaveArr = null;
            Map<Integer, Long> nextVersions = new HashMap<>(nextVisible.size() * 2);

            for (int targetUid : nextVisible) {
                PlayerSnapshot targetSnap = snapshots.get(targetUid);
                if (targetSnap == null) {
                    continue;
                }
                long curVer = targetSnap.version.get();
                Long prevVer = oldVisible.get(targetUid);
                if (prevVer == null) {
                    if (enterArr == null) {
                        enterArr = new JSONArray();
                    }
                    enterArr.add(targetSnap.toEnterArray());
                } else if (curVer != prevVer) {
                    if (updateArr == null) {
                        updateArr = new JSONArray();
                    }
                    updateArr.add(targetSnap.toUpdateArray());
                }
                nextVersions.put(targetUid, curVer);
            }

            for (int prevUid : oldVisible.keySet()) {
                if (!nextVisible.contains(prevUid)) {
                    if (leaveArr == null) {
                        leaveArr = new JSONArray();
                    }
                    leaveArr.add(prevUid);
                }
            }

            oldVisible.clear();
            oldVisible.putAll(nextVersions);

            if (enterArr == null && updateArr == null && leaveArr == null) {
                continue;
            }

            JSONObject packet = new JSONObject();
            packet.set("msg_type", Util.msgType.AoiSnapshot);
            packet.set("cid", cid);
            packet.set("ts", now);
            if (enterArr != null) {
                packet.set("e", enterArr);
            }
            if (updateArr != null) {
                packet.set("u", updateArr);
            }
            if (leaveArr != null) {
                packet.set("l", leaveArr);
            }
            MatchSyncSession.safeSend(observerSender, packet.toString());
        }
    }

    private void collectCandidates(int observerUid, float ox, float oz,
            List<DistCandidate> out, Set<Integer> visited) {
        int cx = cellCoord(ox);
        int cz = cellCoord(oz);

        // 先扫自身格 + 周围 8 格；若候选人不足 enterLimit 且场内人更多，则逐环扩圈（最多 maxSearchRings）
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

        // 若场景极端稀疏导致扩圈后仍未找到，回退扫全表保证至少能看见最近的人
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

    private static double round2(float v) {
        return Math.round(v * 100.0) / 100.0;
    }

    private static double round1(float v) {
        return Math.round(v * 10.0) / 10.0;
    }
}
