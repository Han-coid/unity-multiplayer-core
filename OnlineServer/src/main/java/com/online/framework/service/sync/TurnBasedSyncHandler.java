package com.online.framework.service.sync;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Deque;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import cn.hutool.json.JSONArray;
import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService.RelaySender;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;

/**
 * 回合/事件驱动权威同步策略：
 * - 丢弃高频 PlayerState 位置状态包
 * - 维护权威回合顺序（turnOrder）、回合号（turnNo）、当前行动权（activeUid）与超时倒计时（turnDurationMs）
 * - 校验 PlayerOperat 行动权、turn_no 与单调递增 seq（防重放/非法越权操作）
 * - 通过 onTick 自动超时跳回合、通过 recentOps 支持断线重连/后入场状态恢复
 * - 广播 msg_type=11（TurnState）通知全员回合切换与剩余时长
 */
@Slf4j
public class TurnBasedSyncHandler implements MatchSyncHandler {

    public static final long DEFAULT_TURN_DURATION_MS = 30_000L;
    private static final int MAX_RECENT_OPS = 32;

    private final long turnDurationMs;
    private final Object turnLock = new Object();

    private final List<Integer> turnOrder = new ArrayList<>();
    private final Map<Integer, Long> lastSeqByUid = new HashMap<>();
    private final Deque<String> recentOps = new ArrayDeque<>();

    private int activeIndex = -1;
    private int turnNo = 0;
    private long turnDeadlineMs = 0L;

    public TurnBasedSyncHandler() {
        this(DEFAULT_TURN_DURATION_MS);
    }

    public TurnBasedSyncHandler(long turnDurationMs) {
        this.turnDurationMs = Math.max(500L, turnDurationMs);
    }

    @Override
    public MatchSyncMode getMode() {
        return MatchSyncMode.TURN_BASED;
    }

    @Override
    public void onPlayerJoin(MatchSyncSession session, int uid, JSONObject createPacket, RelaySender sender) {
        session.registerPlayer(uid, createPacket, sender);
        session.broadcastCreateAndReplayExisting(uid, createPacket, sender);

        String broadcastTurnJson = null;
        String unicastTurnJson = null;
        List<String> opsToReplay = null;
        long now = System.currentTimeMillis();

        synchronized (turnLock) {
            boolean alreadyInOrder = turnOrder.contains(uid);
            if (!alreadyInOrder) {
                turnOrder.add(uid);
            }

            if (turnNo == 0) {
                turnNo = 1;
                activeIndex = 0;
                turnDeadlineMs = now + turnDurationMs;
                broadcastTurnJson = buildTurnStateJsonLocked(session.getCid(), "init", now);
            } else if (alreadyInOrder) {
                unicastTurnJson = buildTurnStateJsonLocked(session.getCid(), "reconnect_sync", now);
                if (!recentOps.isEmpty()) {
                    opsToReplay = new ArrayList<>(recentOps);
                }
            } else {
                broadcastTurnJson = buildTurnStateJsonLocked(session.getCid(), "player_join", now);
                if (!recentOps.isEmpty()) {
                    opsToReplay = new ArrayList<>(recentOps);
                }
            }
        }

        if (broadcastTurnJson != null) {
            session.broadcastToAll(broadcastTurnJson);
        }
        if (unicastTurnJson != null) {
            MatchSyncSession.safeSend(sender, unicastTurnJson);
        }
        if (opsToReplay != null) {
            for (String opJson : opsToReplay) {
                MatchSyncSession.safeSend(sender, opJson);
            }
        }

        log.info("MatchRelay[{}] player joined: cid={}, uid={}, sessionOnline={}",
                getMode().getKey(), session.getCid(), uid, session.getOnlineCount());
    }

    @Override
    public void onPacket(MatchSyncSession session, int uid, int msgType, JSONObject packet, String rawJson,
            RelaySender sender) {
        if (msgType == Util.msgType.PlayerState) {
            return;
        }

        if (msgType != Util.msgType.PlayerOperat) {
            session.broadcastToPeers(uid, rawJson);
            return;
        }

        String rejectedJson = null;
        String advanceJson = null;
        long now = System.currentTimeMillis();

        synchronized (turnLock) {
            if (turnNo <= 0 || activeIndex < 0 || activeIndex >= turnOrder.size()
                    || turnOrder.get(activeIndex) != uid) {
                rejectedJson = buildTurnStateJsonLocked(session.getCid(), "rejected", now);
            } else if (packet.containsKey("turn_no") && packet.getInt("turn_no", -1) != turnNo) {
                rejectedJson = buildTurnStateJsonLocked(session.getCid(), "rejected", now);
            } else if (packet.containsKey("seq")) {
                long seq = packet.getLong("seq", 0L);
                Long prevSeq = lastSeqByUid.get(uid);
                if (seq <= 0L || (prevSeq != null && seq <= prevSeq)) {
                    rejectedJson = buildTurnStateJsonLocked(session.getCid(), "rejected", now);
                } else {
                    lastSeqByUid.put(uid, seq);
                }
            }

            if (rejectedJson == null) {
                recordRecentOpLocked(rawJson);
                boolean endTurn = !packet.containsKey("end_turn") || packet.getBool("end_turn", true);
                if (endTurn && !turnOrder.isEmpty()) {
                    activeIndex = (activeIndex + 1) % turnOrder.size();
                    turnNo++;
                    turnDeadlineMs = now + turnDurationMs;
                    advanceJson = buildTurnStateJsonLocked(session.getCid(), "turn_advance", now);
                }
            }
        }

        if (rejectedJson != null) {
            MatchSyncSession.safeSend(sender, rejectedJson);
            return;
        }

        session.broadcastToPeers(uid, rawJson);
        if (advanceJson != null) {
            session.broadcastToAll(advanceJson);
        }
    }

    @Override
    public void onTick(MatchSyncSession session) {
        if (session.isEmpty()) {
            return;
        }

        String timeoutJson = null;
        long now = System.currentTimeMillis();

        synchronized (turnLock) {
            if (turnNo > 0 && !turnOrder.isEmpty() && now >= turnDeadlineMs) {
                activeIndex = (activeIndex + 1) % turnOrder.size();
                turnNo++;
                turnDeadlineMs = now + turnDurationMs;
                timeoutJson = buildTurnStateJsonLocked(session.getCid(), "timeout_skip", now);
            }
        }

        if (timeoutJson != null) {
            log.info("MatchRelay[{}] turn timeout skip: cid={}, nextTurn={}",
                    getMode().getKey(), session.getCid(), turnNo);
            session.broadcastToAll(timeoutJson);
        }
    }

    @Override
    public void onPlayerLeave(MatchSyncSession session, int uid) {
        session.unregisterPlayer(uid);
        session.broadcastDel(uid);

        String leaveTurnJson = null;
        long now = System.currentTimeMillis();

        synchronized (turnLock) {
            int removedIdx = turnOrder.indexOf(uid);
            if (removedIdx >= 0) {
                turnOrder.remove(removedIdx);
            }
            lastSeqByUid.remove(uid);

            if (turnOrder.isEmpty()) {
                turnNo = 0;
                activeIndex = -1;
                turnDeadlineMs = 0L;
                recentOps.clear();
            } else if (removedIdx >= 0) {
                if (removedIdx < activeIndex) {
                    activeIndex--;
                } else if (removedIdx == activeIndex) {
                    activeIndex = activeIndex % turnOrder.size();
                    turnNo++;
                    turnDeadlineMs = now + turnDurationMs;
                }
                leaveTurnJson = buildTurnStateJsonLocked(session.getCid(), "player_leave", now);
            }
        }

        if (leaveTurnJson != null) {
            session.broadcastToAll(leaveTurnJson);
        }
    }

    public int getTurnNo() {
        synchronized (turnLock) {
            return turnNo;
        }
    }

    public int getActiveUid() {
        synchronized (turnLock) {
            if (activeIndex < 0 || activeIndex >= turnOrder.size()) {
                return 0;
            }
            return turnOrder.get(activeIndex);
        }
    }

    private void recordRecentOpLocked(String rawJson) {
        if (recentOps.size() >= MAX_RECENT_OPS) {
            recentOps.pollFirst();
        }
        recentOps.offerLast(rawJson);
    }

    private String buildTurnStateJsonLocked(int cid, String reason, long nowMs) {
        int activeUid = (activeIndex >= 0 && activeIndex < turnOrder.size()) ? turnOrder.get(activeIndex) : 0;
        long remainMs = Math.max(0L, turnDeadlineMs - nowMs);
        JSONObject obj = new JSONObject();
        obj.set("msg_type", Util.msgType.TurnState);
        obj.set("cid", cid);
        obj.set("turn_no", turnNo);
        obj.set("active_uid", activeUid);
        obj.set("order", new JSONArray(turnOrder));
        obj.set("deadline_ms", turnDeadlineMs);
        obj.set("remain_ms", remainMs);
        obj.set("reason", reason);
        obj.set("timestamp", nowMs);
        return obj.toString();
    }
}
