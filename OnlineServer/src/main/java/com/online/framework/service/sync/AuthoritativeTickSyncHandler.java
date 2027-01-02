package com.online.framework.service.sync;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Deque;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.atomic.AtomicLong;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 服务端权威模拟同步策略（AuthoritativeTickSync）：
 * - 彻底忽略客户端上报的 PlayerState（msg_type=1），禁止客户端自报坐标瞬移
 * - 客户端仅上报操作意图 AuthInput（msg_type=15，携带递增 seq、归一化方向 ix/iz、btns）
 * - 服务端在 20 Hz（dt = 0.05s）onTick 中按令牌桶限速消费输入（防变速齿轮/加速挂），
 *   执行硬速度上限、场地边界裁剪与静态 AABB 障碍物碰撞推出（防穿墙/越界）
 * - 每 Tick 广播紧凑 JSON 权威快照 AuthSnapshot（msg_type=16），携带全员最新位姿与每位玩家的 ackSeq，
 *   供客户端执行预测与纠偏回滚（CSP）及远端快照插值
 */
@Slf4j
public class AuthoritativeTickSyncHandler implements MatchSyncHandler {

    public static final float DEFAULT_TICK_DT = 0.05f;
    public static final float DEFAULT_MAX_SPEED = 6.0f;
    public static final float DEFAULT_PLAYER_RADIUS = 0.5f;
    public static final float DEFAULT_ARENA_HALF_EXTENT = 19.0f;
    public static final int DEFAULT_MAX_HP = 100;
    private static final int MAX_QUEUED_INPUTS = 16;
    private static final int MAX_INPUT_BUDGET = 2;

    private static final ThreadLocal<StringBuilder> JSON_BUF =
            ThreadLocal.withInitial(() -> new StringBuilder(512));

    /**
     * 静态水平 AABB 阻挡盒（用于服务端权威防穿墙碰撞裁决）。
     */
    public static final class ObstacleBox {
        public final float minX;
        public final float minZ;
        public final float maxX;
        public final float maxZ;

        public ObstacleBox(float minX, float minZ, float maxX, float maxZ) {
            this.minX = Math.min(minX, maxX);
            this.minZ = Math.min(minZ, maxZ);
            this.maxX = Math.max(minX, maxX);
            this.maxZ = Math.max(minZ, maxZ);
        }
    }

    private static final class InputCommand {
        final long seq;
        final float ix;
        final float iz;
        final int btns;

        InputCommand(long seq, float ix, float iz, int btns) {
            this.seq = seq;
            this.ix = ix;
            this.iz = iz;
            this.btns = btns;
        }
    }

    public static final class AuthPlayerState {
        public final int uid;
        public volatile float px, py, pz;
        public volatile float yaw;
        public volatile float vx, vy, vz;
        public volatile int hp;
        public volatile int flags;
        public volatile long lastAckSeq;
        private long highestEnqueuedSeq;
        private int inputBudget = 1;
        private final Deque<InputCommand> inputQueue = new ArrayDeque<>();

        AuthPlayerState(int uid, float px, float py, float pz, float yaw, int hp) {
            this.uid = uid;
            this.px = px;
            this.py = py;
            this.pz = pz;
            this.yaw = yaw;
            this.hp = hp;
        }
    }

    private final float tickDt;
    private final float maxSpeed;
    private final float playerRadius;
    private final float arenaHalfExtent;

    private final ConcurrentHashMap<Integer, AuthPlayerState> players = new ConcurrentHashMap<>();
    private final List<ObstacleBox> obstacles = new CopyOnWriteArrayList<>();
    private final AtomicLong serverTick = new AtomicLong(0);

    public AuthoritativeTickSyncHandler() {
        this(DEFAULT_TICK_DT, DEFAULT_MAX_SPEED, DEFAULT_PLAYER_RADIUS, DEFAULT_ARENA_HALF_EXTENT);
    }

    public AuthoritativeTickSyncHandler(float tickDt, float maxSpeed, float playerRadius, float arenaHalfExtent) {
        this.tickDt = Math.max(0.01f, tickDt);
        this.maxSpeed = Math.max(0.1f, maxSpeed);
        this.playerRadius = Math.max(0.05f, playerRadius);
        this.arenaHalfExtent = Math.max(1.0f, arenaHalfExtent);
    }

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.AUTHORITATIVE_TICK;
    }

    public void addObstacle(float minX, float minZ, float maxX, float maxZ) {
        obstacles.add(new ObstacleBox(minX, minZ, maxX, maxZ));
    }

    public void clearObstacles() {
        obstacles.clear();
    }

    public AuthPlayerState getPlayerState(int uid) {
        return players.get(uid);
    }

    public long getServerTick() {
        return serverTick.get();
    }

    @Override
    public void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender) {
        session.registerPlayer(uid, createPacket, sender);
        session.broadcastCreateAndReplayExisting(uid, createPacket, sender);

        AuthPlayerState state = players.get(uid);
        if (state == null) {
            float spawnX = clamp(createPacket.getFloat("pos_x", 0f), -arenaHalfExtent, arenaHalfExtent);
            float spawnY = createPacket.getFloat("pos_y", 0.75f);
            float spawnZ = clamp(createPacket.getFloat("pos_z", 0f), -arenaHalfExtent, arenaHalfExtent);
            float spawnYaw = sanitizeFloat(createPacket.getFloat("rot_y", 0f));
            state = new AuthPlayerState(uid, spawnX, spawnY, spawnZ, spawnYaw, DEFAULT_MAX_HP);
            resolveCollisions(state);
            players.put(uid, state);
        } else {
            // 重连保留服务端权威位姿与血量，只清空旧输入队列并复位预算，防止客户端借重连瞬移
            synchronized (state) {
                state.inputQueue.clear();
                state.inputBudget = 1;
                state.highestEnqueuedSeq = state.lastAckSeq;
            }
        }

        // 入场/重连立即单播当前权威快照，毫秒级同步现场
        String snapshot = buildSnapshotJson(session.getCid(), serverTick.get(), System.currentTimeMillis());
        MatchSyncSession.safeSend(sender, snapshot);

        log.info("MatchRelay[{}] player joined: cid={}, uid={}, sessionOnline={}",
                getMode().getKey(), session.getCid(), uid, session.getOnlineCount());
    }

    @Override
    public void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson,
            RelaySender sender) {
        // 服务端权威模式彻底忽略客户端自报 PlayerState，防瞬移外挂
        if (msgType == Util.msgType.PlayerState) {
            return;
        }

        if (msgType == Util.msgType.AuthInput) {
            AuthPlayerState state = players.get(uid);
            if (state == null) {
                return;
            }
            long seq = packet.getLong("seq", 0L);
            float rawIx = sanitizeFloat(packet.getFloat("ix", 0f));
            float rawIz = sanitizeFloat(packet.getFloat("iz", 0f));
            int btns = packet.getInt("btns", 0);

            synchronized (state) {
                if (seq <= 0L || seq <= state.highestEnqueuedSeq) {
                    return;
                }
                if (state.inputQueue.size() >= MAX_QUEUED_INPUTS) {
                    // 队列溢出时丢弃最旧未执行输入，防止刷包 OOM 或蓄力加速
                    state.inputQueue.pollFirst();
                }
                state.highestEnqueuedSeq = seq;
                state.inputQueue.offerLast(new InputCommand(seq, rawIx, rawIz, btns));
            }
            return;
        }

        // PlayerOperat / PlayerCompleteGame 等其他事件继续透传
        session.broadcastToPeers(uid, rawJson);
    }

    @Override
    public void onTick(MatchSyncSession session) {
        if (session.isEmpty() || players.isEmpty()) {
            return;
        }

        long tick = serverTick.incrementAndGet();
        long now = System.currentTimeMillis();

        for (AuthPlayerState state : players.values()) {
            stepPlayer(state);
        }

        String snapshotJson = buildSnapshotJson(session.getCid(), tick, now);
        session.broadcastToAll(snapshotJson);
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        players.remove(uid);
        session.unregisterPlayer(uid);
        session.broadcastDel(uid);
    }

    private void stepPlayer(AuthPlayerState state) {
        synchronized (state) {
            // 每服务端 Tick 补充 1 点输入配额（上限 2 点以容忍 1 帧网络抖动），严格锁死长期速率 <= 1x maxSpeed
            state.inputBudget = Math.min(MAX_INPUT_BUDGET, state.inputBudget + 1);

            if (state.inputQueue.isEmpty()) {
                state.vx = 0f;
                state.vy = 0f;
                state.vz = 0f;
                return;
            }

            while (state.inputBudget > 0 && !state.inputQueue.isEmpty()) {
                InputCommand cmd = state.inputQueue.pollFirst();
                state.inputBudget--;
                applyMovementStep(state, cmd);
                state.lastAckSeq = cmd.seq;
                state.flags = cmd.btns;
            }
        }
    }

    private void applyMovementStep(AuthPlayerState state, InputCommand cmd) {
        float ix = clamp(cmd.ix, -1f, 1f);
        float iz = clamp(cmd.iz, -1f, 1f);
        float lenSq = ix * ix + iz * iz;
        if (lenSq > 1.0f) {
            float invLen = (float) (1.0 / Math.sqrt(lenSq));
            ix *= invLen;
            iz *= invLen;
        }

        state.vx = ix * maxSpeed;
        state.vy = 0f;
        state.vz = iz * maxSpeed;
        state.px += state.vx * tickDt;
        state.pz += state.vz * tickDt;

        if (lenSq > 0.0001f) {
            state.yaw = (float) Math.toDegrees(Math.atan2(ix, iz));
        }

        resolveCollisions(state);
    }

    private void resolveCollisions(AuthPlayerState state) {
        // 1) 静态 AABB 障碍物推出（防穿墙）
        for (int i = 0; i < obstacles.size(); i++) {
            ObstacleBox box = obstacles.get(i);
            float closestX = clamp(state.px, box.minX, box.maxX);
            float closestZ = clamp(state.pz, box.minZ, box.maxZ);
            float dx = state.px - closestX;
            float dz = state.pz - closestZ;
            float distSq = dx * dx + dz * dz;

            if (distSq < playerRadius * playerRadius) {
                if (distSq > 1e-6f) {
                    float dist = (float) Math.sqrt(distSq);
                    float push = playerRadius - dist;
                    state.px += (dx / dist) * push;
                    state.pz += (dz / dist) * push;
                } else {
                    // 玩家中心落在障碍内部：沿最近边推出
                    float leftPen = Math.abs(state.px - box.minX);
                    float rightPen = Math.abs(box.maxX - state.px);
                    float bottomPen = Math.abs(state.pz - box.minZ);
                    float topPen = Math.abs(box.maxZ - state.pz);
                    float minPen = Math.min(Math.min(leftPen, rightPen), Math.min(bottomPen, topPen));
                    if (minPen == leftPen) {
                        state.px = box.minX - playerRadius;
                    } else if (minPen == rightPen) {
                        state.px = box.maxX + playerRadius;
                    } else if (minPen == bottomPen) {
                        state.pz = box.minZ - playerRadius;
                    } else {
                        state.pz = box.maxZ + playerRadius;
                    }
                }
            }
        }

        // 2) 场地边界硬裁剪（防越界）
        state.px = clamp(state.px, -arenaHalfExtent, arenaHalfExtent);
        state.pz = clamp(state.pz, -arenaHalfExtent, arenaHalfExtent);
    }

    private String buildSnapshotJson(int cid, long tick, long nowMs) {
        StringBuilder sb = JSON_BUF.get();
        sb.setLength(0);
        sb.append("{\"msg_type\":").append(Util.msgType.AuthSnapshot)
                .append(",\"cid\":").append(cid)
                .append(",\"tick\":").append(tick)
                .append(",\"ts\":").append(nowMs)
                .append(",\"ack\":{");

        boolean firstAck = true;
        for (Map.Entry<Integer, AuthPlayerState> entry : players.entrySet()) {
            AuthPlayerState s = entry.getValue();
            if (!firstAck) {
                sb.append(',');
            }
            firstAck = false;
            sb.append('"').append(s.uid).append("\":").append(s.lastAckSeq);
        }

        sb.append("},\"p\":[");
        boolean firstPlayer = true;
        for (AuthPlayerState s : players.values()) {
            if (!firstPlayer) {
                sb.append(',');
            }
            firstPlayer = false;
            sb.append('[').append(s.uid).append(',')
                    .append(round2(s.px)).append(',')
                    .append(round2(s.py)).append(',')
                    .append(round2(s.pz)).append(',')
                    .append(round1(s.yaw)).append(',')
                    .append(round2(s.vx)).append(',')
                    .append(round2(s.vy)).append(',')
                    .append(round2(s.vz)).append(',')
                    .append(s.hp).append(',')
                    .append(s.flags).append(']');
        }
        sb.append("]}");
        return sb.toString();
    }

    private static float clamp(float v, float min, float max) {
        if (Float.isNaN(v) || Float.isInfinite(v)) {
            return 0f;
        }
        return Math.max(min, Math.min(max, v));
    }

    private static float sanitizeFloat(float v) {
        return (Float.isNaN(v) || Float.isInfinite(v)) ? 0f : v;
    }

    private static double round2(float v) {
        return Math.round(v * 100.0) / 100.0;
    }

    private static double round1(float v) {
        return Math.round(v * 10.0) / 10.0;
    }
}
