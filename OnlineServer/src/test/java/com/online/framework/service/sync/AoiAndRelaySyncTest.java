package com.online.framework.service.sync;

import java.lang.reflect.Field;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.CopyOnWriteArrayList;

import cn.hutool.json.JSONArray;
import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService;
import com.online.framework.utils.Util;
import org.junit.jupiter.api.Test;

import static org.junit.jupiter.api.Assertions.*;

class AoiAndRelaySyncTest {

    private static String createPlayerJson(int cid, int uid, float x, float z, String syncMode) {
        JSONObject obj = new JSONObject();
        obj.set("msg_type", Util.msgType.CreatePlayer);
        if (syncMode != null) {
            obj.set("sync_mode", syncMode);
        }
        obj.set("cid", cid);
        obj.set("uid", uid);
        obj.set("pos_x", x);
        obj.set("pos_y", 0f);
        obj.set("pos_z", z);
        obj.set("rot_x", 0f);
        obj.set("rot_y", 0f);
        obj.set("rot_z", 0f);
        obj.set("velocity", "0,0,0");
        obj.set("timestamp", System.currentTimeMillis());
        JSONObject info = new JSONObject();
        info.set("uid", uid);
        info.set("name", "Player_" + uid);
        obj.set("user_info", info);
        return obj.toString();
    }

    private static String playerStateJson(int cid, int uid, float x, float z) {
        JSONObject obj = new JSONObject();
        obj.set("msg_type", Util.msgType.PlayerState);
        obj.set("cid", cid);
        obj.set("uid", uid);
        obj.set("pos_x", x);
        obj.set("pos_y", 0f);
        obj.set("pos_z", z);
        obj.set("rot_x", 0f);
        obj.set("rot_y", 90f);
        obj.set("rot_z", 0f);
        obj.set("velocity", "1.00,0.00,0.00");
        obj.set("timestamp", System.currentTimeMillis());
        return obj.toString();
    }

    private static String playerOperatJson(int cid, int uid, int ctrlType, int value) {
        JSONObject obj = new JSONObject();
        obj.set("msg_type", Util.msgType.PlayerOperat);
        obj.set("cid", cid);
        obj.set("uid", uid);
        obj.set("controller_type", ctrlType);
        obj.set("value", value);
        obj.set("payload", "test");
        obj.set("timestamp", System.currentTimeMillis());
        return obj.toString();
    }

    @Test
    void testAoiNearestAutoSelectCapAndOperatScoping() {
        MatchRelayService relay = new MatchRelayService();
        try {
            int cid = 501;
            Map<Integer, List<String>> received = new ConcurrentHashMap<>();

            // 60 名玩家聚集在 0..30m 范围内，通过 CreatePlayer.sync_mode 自动启用 AOI_NEAREST
            for (int i = 1; i <= 60; i++) {
                final int uid = i;
                received.put(uid, new CopyOnWriteArrayList<>());
                relay.handlePacket("ws:" + uid,
                        createPlayerJson(cid, uid, (i % 10) * 2.0f, (i / 10) * 2.0f, "aoi_nearest"),
                        msg -> received.get(uid).add(msg));
            }

            assertEquals(MatchSyncMode.AOI_NEAREST, relay.getSessionSyncMode(cid));
            assertEquals(60, relay.getOnlineCountInSession(cid));
            assertEquals(60, relay.getTotalOnlineCount());

            // 主动驱动一次 Tick（避免等待定时器不确定性）
            MatchSyncSession session = getSession(relay, cid);
            assertNotNull(session);
            session.getHandler().onTick(session);

            // 验证每个观察者收到的 AoiSnapshot(msg_type=10) 进入人数严格 <= 25
            for (int uid = 1; uid <= 60; uid++) {
                List<String> msgs = received.get(uid);
                assertFalse(msgs.isEmpty(), "Observer " + uid + " should receive AoiSnapshot");
                JSONObject last = new JSONObject(msgs.get(msgs.size() - 1));
                assertEquals(Util.msgType.AoiSnapshot, last.getInt("msg_type"));
                JSONArray enters = last.getJSONArray("e");
                assertNotNull(enters);
                assertEquals(25, enters.size(), "Visible enter count should be capped at 25");
            }

            // 验证 PlayerOperat 仅转发给当前 visibleSets 中包含 uid=1 的观察者，而不是全服 59 人
            for (List<String> list : received.values()) {
                list.clear();
            }
            relay.handlePacket("ws:1", playerOperatJson(cid, 1, 2, 1), msg -> received.get(1).add(msg));
            int operatReceivers = 0;
            for (int uid = 2; uid <= 60; uid++) {
                for (String m : received.get(uid)) {
                    if (new JSONObject(m).getInt("msg_type") == Util.msgType.PlayerOperat) {
                        operatReceivers++;
                    }
                }
            }
            assertTrue(operatReceivers > 0 && operatReceivers < 59,
                    "PlayerOperat should only relay to observers watching uid=1, actual=" + operatReceivers);
        } finally {
            relay.shutdown();
        }
    }

    @Test
    void testAoiIdleZombieEvictionCleansSessionAndConnBindings() throws Exception {
        MatchRelayService relay = new MatchRelayService();
        try {
            int cid = 502;
            List<String> observerMsgs = new CopyOnWriteArrayList<>();
            List<String> zombieMsgs = new CopyOnWriteArrayList<>();

            relay.handlePacket("ws:1", createPlayerJson(cid, 1, 0f, 0f, "aoi_nearest"), observerMsgs::add);
            relay.handlePacket("ws:2", createPlayerJson(cid, 2, 2f, 0f, "aoi_nearest"), zombieMsgs::add);

            MatchSyncSession session = getSession(relay, cid);
            AoiNearestSyncHandler handler = (AoiNearestSyncHandler) session.getHandler();
            handler.onTick(session);

            observerMsgs.clear();

            // 模拟 uid=2 静默超过 30s 且到了巡检间隔
            Field snapsField = AoiNearestSyncHandler.class.getDeclaredField("snapshots");
            snapsField.setAccessible(true);
            @SuppressWarnings("unchecked")
            Map<Integer, Object> snaps = (Map<Integer, Object>) snapsField.get(handler);
            Object zombieSnap = snaps.get(2);
            Field lastActiveField = zombieSnap.getClass().getDeclaredField("lastActiveMs");
            lastActiveField.setAccessible(true);
            lastActiveField.setLong(zombieSnap, System.currentTimeMillis() - 35_000L);

            Field sweepField = AoiNearestSyncHandler.class.getDeclaredField("lastZombieSweepMs");
            sweepField.setAccessible(true);
            sweepField.setLong(handler, 0L);

            handler.onTick(session);

            // 验证僵尸已被清理、connBindings 已同步释放、观察者收到 l:[2]
            assertEquals(1, relay.getOnlineCountInSession(cid));
            assertEquals(1, relay.getTotalOnlineCount());
            boolean sawLeave = observerMsgs.stream().anyMatch(m -> {
                JSONObject obj = new JSONObject(m);
                JSONArray leaves = obj.getJSONArray("l");
                return obj.getInt("msg_type") == Util.msgType.AoiSnapshot
                        && leaves != null && leaves.contains(2);
            });
            assertTrue(sawLeave, "Observer must receive leave:[2] when zombie is evicted");
        } finally {
            relay.shutdown();
        }
    }

    @Test
    void testRelayStateOpStateSnapshotAndTurnBasedModes() {
        MatchRelayService relay = new MatchRelayService();
        try {
            // 1) TURN_BASED：忽略 PlayerState，转发 PlayerOperat
            List<String> tb2 = new ArrayList<>();
            relay.handlePacket("ws:tb1", createPlayerJson(601, 1, 0f, 0f, "turn_based"), s -> {});
            relay.handlePacket("ws:tb2", createPlayerJson(601, 2, 1f, 0f, "turn_based"), tb2::add);
            tb2.clear();
            relay.handlePacket("ws:tb1", playerStateJson(601, 1, 5f, 5f), s -> {});
            assertEquals(0, tb2.size(), "TURN_BASED must drop PlayerState");
            relay.handlePacket("ws:tb1", playerOperatJson(601, 1, 4, 99), s -> {});
            long opCount = tb2.stream()
                    .filter(m -> new JSONObject(m).getInt("msg_type") == Util.msgType.PlayerOperat)
                    .count();
            assertEquals(1, opCount, "TURN_BASED must relay PlayerOperat");

            // 2) STATE_SNAPSHOT：向后入场者补发最新快照，丢弃 PlayerOperat
            List<String> ssLate = new ArrayList<>();
            relay.handlePacket("ws:ss1", createPlayerJson(602, 1, 0f, 0f, "state_snapshot"), s -> {});
            relay.handlePacket("ws:ss1", playerStateJson(602, 1, 9f, 9f), s -> {});
            relay.handlePacket("ws:ss2", createPlayerJson(602, 2, 1f, 0f, "state_snapshot"), ssLate::add);
            boolean replayedState = ssLate.stream()
                    .anyMatch(m -> new JSONObject(m).getInt("msg_type") == Util.msgType.PlayerState);
            assertTrue(replayedState, "STATE_SNAPSHOT must replay latest PlayerState to late joiner");
            ssLate.clear();
            relay.handlePacket("ws:ss1", playerOperatJson(602, 1, 2, 1), s -> {});
            assertEquals(0, ssLate.size(), "STATE_SNAPSHOT must drop PlayerOperat");
        } finally {
            relay.shutdown();
        }
    }

    @Test
    void testFastReconnectStaleDisconnectIgnoredAndAoiSnapshotRestored() {
        MatchRelayService relay = new MatchRelayService();
        try {
            int cid = 701;
            List<String> p1OldMsgs = new CopyOnWriteArrayList<>();
            List<String> p1NewMsgs = new CopyOnWriteArrayList<>();
            List<String> p2Msgs = new CopyOnWriteArrayList<>();

            // 1) AOI_NEAREST 首次入场并完成一次 Tick
            relay.handlePacket("ws:p1-old", createPlayerJson(cid, 1, 0f, 0f, "aoi_nearest"), p1OldMsgs::add);
            relay.handlePacket("ws:p2", createPlayerJson(cid, 2, 3f, 0f, "aoi_nearest"), p2Msgs::add);
            MatchSyncSession session = getSession(relay, cid);
            assertNotNull(session);
            session.getHandler().onTick(session);
            assertFalse(p1OldMsgs.isEmpty());

            // 2) uid=1 使用新连接 ws:p1-new 快速重连，随后旧连接 ws:p1-old 才触发 onClose
            relay.handlePacket("ws:p1-new", createPlayerJson(cid, 1, 1f, 0f, "aoi_nearest"), p1NewMsgs::add);
            relay.handleDisconnect("ws:p1-old");

            // 旧连接断开不得踢掉新连接上的 uid=1
            assertEquals(2, relay.getOnlineCountInSession(cid));
            assertEquals(2, relay.getTotalOnlineCount());

            // 3) 下一 Tick 必须给重连后的 uid=1 补发完整 enter 快照（包含 uid=2）
            session.getHandler().onTick(session);
            boolean restoredPeer = p1NewMsgs.stream().anyMatch(m -> {
                JSONObject obj = new JSONObject(m);
                JSONArray enters = obj.getJSONArray("e");
                return obj.getInt("msg_type") == Util.msgType.AoiSnapshot
                        && enters != null && enters.size() == 1
                        && enters.getJSONArray(0).getInt(0) == 2;
            });
            assertTrue(restoredPeer, "Reconnected AOI client must receive full enter snapshot of alive peers");
        } finally {
            relay.shutdown();
        }
    }

    @Test
    void testTurnBasedStateMachineAuthorityTimeoutLeaveAndReconnect() throws Exception {
        MatchRelayService relay = new MatchRelayService();
        try {
            int cid = 801;
            List<String> p1Msgs = new CopyOnWriteArrayList<>();
            List<String> p2Msgs = new CopyOnWriteArrayList<>();

            relay.handlePacket("ws:t1", createPlayerJson(cid, 1, 0f, 0f, "turn_based"), p1Msgs::add);
            relay.handlePacket("ws:t2", createPlayerJson(cid, 2, 2f, 0f, "turn_based"), p2Msgs::add);

            MatchSyncSession session = getSession(relay, cid);
            assertNotNull(session);
            TurnBasedSyncHandler handler = (TurnBasedSyncHandler) session.getHandler();
            assertEquals(1, handler.getTurnNo());
            assertEquals(1, handler.getActiveUid());

            // 1) 非当前行动玩家 uid=2 越权操作被拒绝，不得转发给 uid=1
            p1Msgs.clear();
            p2Msgs.clear();
            JSONObject badOp = new JSONObject(playerOperatJson(cid, 2, 4, 10));
            badOp.set("turn_no", 1);
            badOp.set("seq", 1);
            relay.handlePacket("ws:t2", badOp.toString(), p2Msgs::add);
            assertEquals(0, p1Msgs.size(), "Off-turn operate must not relay to peers");
            assertTrue(p2Msgs.stream().anyMatch(m -> {
                JSONObject o = new JSONObject(m);
                return o.getInt("msg_type") == Util.msgType.TurnState && "rejected".equals(o.getStr("reason"));
            }), "Off-turn player must receive TurnState(rejected)");

            // 2) 当前行动玩家 uid=1 发送 end_turn=false 操作：转发但不切回合
            p1Msgs.clear();
            p2Msgs.clear();
            JSONObject midOp = new JSONObject(playerOperatJson(cid, 1, 4, 11));
            midOp.set("turn_no", 1);
            midOp.set("seq", 1);
            midOp.set("end_turn", false);
            relay.handlePacket("ws:t1", midOp.toString(), p1Msgs::add);
            assertEquals(1, handler.getTurnNo());
            assertEquals(1, handler.getActiveUid());
            assertTrue(p2Msgs.stream().anyMatch(m -> new JSONObject(m).getInt("msg_type") == Util.msgType.PlayerOperat));

            // 3) 重复 seq=1 重放被拒绝
            p1Msgs.clear();
            p2Msgs.clear();
            relay.handlePacket("ws:t1", midOp.toString(), p1Msgs::add);
            assertEquals(0, p2Msgs.size(), "Replayed seq must be rejected");
            assertTrue(p1Msgs.stream().anyMatch(m -> "rejected".equals(new JSONObject(m).getStr("reason"))));

            // 4) uid=1 发送 seq=2, end_turn=true：推进至第 2 回合（active_uid=2）
            p1Msgs.clear();
            p2Msgs.clear();
            JSONObject endOp = new JSONObject(playerOperatJson(cid, 1, 4, 12));
            endOp.set("turn_no", 1);
            endOp.set("seq", 2);
            endOp.set("end_turn", true);
            relay.handlePacket("ws:t1", endOp.toString(), p1Msgs::add);
            assertEquals(2, handler.getTurnNo());
            assertEquals(2, handler.getActiveUid());
            assertTrue(p2Msgs.stream().anyMatch(m -> {
                JSONObject o = new JSONObject(m);
                return o.getInt("msg_type") == Util.msgType.TurnState
                        && o.getInt("turn_no") == 2
                        && o.getInt("active_uid") == 2
                        && "turn_advance".equals(o.getStr("reason"));
            }));

            // 5) 模拟回合超时，onTick 自动切回 uid=1（turn_no=3, reason=timeout_skip）
            p1Msgs.clear();
            Field deadlineField = TurnBasedSyncHandler.class.getDeclaredField("turnDeadlineMs");
            deadlineField.setAccessible(true);
            deadlineField.setLong(handler, System.currentTimeMillis() - 1000L);
            handler.onTick(session);
            assertEquals(3, handler.getTurnNo());
            assertEquals(1, handler.getActiveUid());
            assertTrue(p1Msgs.stream().anyMatch(m -> "timeout_skip".equals(new JSONObject(m).getStr("reason"))));

            // 6) uid=2 快速重连：单播 TurnState(reconnect_sync) + 补发历史 PlayerOperat
            List<String> p2Reconnected = new CopyOnWriteArrayList<>();
            relay.handlePacket("ws:t2-new", createPlayerJson(cid, 2, 2f, 0f, "turn_based"), p2Reconnected::add);
            assertTrue(p2Reconnected.stream().anyMatch(m -> {
                JSONObject o = new JSONObject(m);
                return o.getInt("msg_type") == Util.msgType.TurnState
                        && "reconnect_sync".equals(o.getStr("reason"))
                        && o.getInt("turn_no") == 3
                        && o.getInt("active_uid") == 1;
            }), "Reconnected player must receive TurnState(reconnect_sync)");
            long replayedOps = p2Reconnected.stream()
                    .filter(m -> new JSONObject(m).getInt("msg_type") == Util.msgType.PlayerOperat)
                    .count();
            assertEquals(2, replayedOps, "Reconnected player must receive recent PlayerOperat history");

            // 7) 当前行动者 uid=1 离场：自动顺延给 uid=2，不卡死
            p2Reconnected.clear();
            relay.handleDisconnect("ws:t1");
            assertEquals(4, handler.getTurnNo());
            assertEquals(2, handler.getActiveUid());
            assertTrue(p2Reconnected.stream().anyMatch(m -> "player_leave".equals(new JSONObject(m).getStr("reason"))));
        } finally {
            relay.shutdown();
        }
    }

    private static String authInputJson(int cid, int uid, long seq, float ix, float iz, int btns) {
        JSONObject obj = new JSONObject();
        obj.set("msg_type", Util.msgType.AuthInput);
        obj.set("cid", cid);
        obj.set("uid", uid);
        obj.set("seq", seq);
        obj.set("ix", ix);
        obj.set("iz", iz);
        obj.set("btns", btns);
        obj.set("timestamp", System.currentTimeMillis());
        return obj.toString();
    }

    @Test
    void testAuthoritativeTickAntiCheatObstacleAndReconnect() {
        MatchRelayService relay = new MatchRelayService();
        try {
            int cid = 901;
            List<String> p1Msgs = new CopyOnWriteArrayList<>();
            relay.handlePacket("ws:a1", createPlayerJson(cid, 1, 0f, 0f, "authoritative_tick"), p1Msgs::add);

            MatchSyncSession session = getSession(relay, cid);
            assertNotNull(session);
            assertEquals(MatchSyncMode.AUTHORITATIVE_TICK, relay.getSessionSyncMode(cid));
            AuthoritativeTickSyncHandler handler = (AuthoritativeTickSyncHandler) session.getHandler();

            // 1) 伪造 PlayerState 瞬移包必须被彻底忽略
            relay.handlePacket("ws:a1", playerStateJson(cid, 1, 999f, 999f), p1Msgs::add);
            assertEquals(0f, handler.getPlayerState(1).px, 0.01f, "Forged PlayerState teleport must be ignored");

            // 2) 变速齿轮/刷包加速外挂：单 Tick 内狂发 20 条 ix=999 输入，受令牌桶与速度上限严格约束
            p1Msgs.clear();
            for (long seq = 1; seq <= 20; seq++) {
                relay.handlePacket("ws:a1", authInputJson(cid, 1, seq, 999f, 0f, 1), p1Msgs::add);
            }
            handler.onTick(session);
            float movedOneTick = handler.getPlayerState(1).px;
            assertTrue(movedOneTick > 0.25f && movedOneTick <= 0.65f,
                    "Single tick displacement must be strictly capped by token bucket & maxSpeed, actual=" + movedOneTick);
            assertTrue(p1Msgs.stream().anyMatch(m -> {
                JSONObject o = new JSONObject(m);
                return o.getInt("msg_type") == Util.msgType.AuthSnapshot
                        && o.getJSONObject("ack").getLong("1", 0L) > 0L
                        && o.getJSONArray("p").size() == 1;
            }), "Server must broadcast AuthSnapshot with ackSeq");

            // 3) 防穿墙：在 x=[2,4], z=[-2,2] 放置阻挡墙，持续向 +X 移动 30 Tick 不得穿墙
            handler.addObstacle(2.0f, -2.0f, 4.0f, 2.0f);
            long seq = 21;
            for (int t = 0; t < 30; t++) {
                relay.handlePacket("ws:a1", authInputJson(cid, 1, seq++, 1f, 0f, 0), p1Msgs::add);
                handler.onTick(session);
            }
            float wallStoppedX = handler.getPlayerState(1).px;
            assertTrue(wallStoppedX <= 1.51f,
                    "Player must be blocked by authoritative obstacle at x <= 1.5, actual=" + wallStoppedX);

            // 4) 防越界：持续向 -X 走 100 Tick，必须被钳制在 -arenaHalfExtent (-19.0) 内
            for (int t = 0; t < 100; t++) {
                relay.handlePacket("ws:a1", authInputJson(cid, 1, seq++, -1f, 0f, 0), p1Msgs::add);
                handler.onTick(session);
            }
            assertEquals(-AuthoritativeTickSyncHandler.DEFAULT_ARENA_HALF_EXTENT,
                    handler.getPlayerState(1).px, 0.01f, "Player must be clamped inside arena boundary");

            // 5) 断线重连携带伪造坐标 (15, 15) 不得覆盖服务端权威位置，且立即单播 AuthSnapshot
            List<String> reconnectedMsgs = new CopyOnWriteArrayList<>();
            relay.handlePacket("ws:a1-new", createPlayerJson(cid, 1, 15f, 15f, "authoritative_tick"),
                    reconnectedMsgs::add);
            assertEquals(-AuthoritativeTickSyncHandler.DEFAULT_ARENA_HALF_EXTENT,
                    handler.getPlayerState(1).px, 0.01f, "Reconnect must preserve server authoritative position");
            assertTrue(reconnectedMsgs.stream().anyMatch(m ->
                    new JSONObject(m).getInt("msg_type") == Util.msgType.AuthSnapshot),
                    "Reconnected player must immediately receive authoritative snapshot");
        } finally {
            relay.shutdown();
        }
    }

    private static String lockstepInputJson(int cid, int uid, int frame, int ixMilli, int izMilli, Integer hash) {
        JSONObject obj = new JSONObject();
        obj.set("msg_type", Util.msgType.LockstepInput);
        obj.set("cid", cid);
        obj.set("uid", uid);
        obj.set("f", frame);
        obj.set("ix", ixMilli);
        obj.set("iz", izMilli);
        obj.set("btns", 0);
        obj.set("op_code", 0);
        obj.set("payload", "");
        if (hash != null) {
            obj.set("hash", hash);
        }
        return obj.toString();
    }

    @Test
    void testLockstepFrameAdvanceCatchupAndDesyncDetection() {
        MatchRelayService relay = new MatchRelayService();
        try {
            int cid = 951;
            List<String> p1Msgs = new CopyOnWriteArrayList<>();
            List<String> p2Msgs = new CopyOnWriteArrayList<>();

            relay.handlePacket("ws:ls1", createPlayerJson(cid, 1, 0f, 0f, "lockstep"), p1Msgs::add);
            relay.handlePacket("ws:ls2", createPlayerJson(cid, 2, 2.5f, 0f, "lockstep"), p2Msgs::add);

            MatchSyncSession session = getSession(relay, cid);
            assertNotNull(session);
            assertEquals(MatchSyncMode.LOCKSTEP, relay.getSessionSyncMode(cid));
            LockstepSyncHandler handler = (LockstepSyncHandler) session.getHandler();
            assertEquals(0, handler.getCurrentFrame());

            // 1) 提交输入并推进第 1 帧，校验确定性有序广播
            p1Msgs.clear();
            p2Msgs.clear();
            relay.handlePacket("ws:ls2", lockstepInputJson(cid, 2, 0, -1000, 0, null), p2Msgs::add);
            relay.handlePacket("ws:ls1", lockstepInputJson(cid, 1, 0, 1000, 0, null), p1Msgs::add);
            handler.onTick(session);
            assertEquals(1, handler.getCurrentFrame());

            JSONObject f1 = new JSONObject(p1Msgs.get(p1Msgs.size() - 1));
            assertEquals(Util.msgType.LockstepFrame, f1.getInt("msg_type"));
            assertEquals(1, f1.getInt("f"));
            JSONArray inputs = f1.getJSONArray("in");
            assertEquals(2, inputs.size());
            // TreeMap 保证按 uid 升序排列：uid=1 在前，uid=2 在后
            assertEquals(1, inputs.getJSONArray(0).getInt(0));
            assertEquals(2, inputs.getJSONArray(1).getInt(0));

            // 2) 推进 60 帧后 uid=2 断线重连，自动收到分批追帧包覆盖全部 [0..61] 帧
            for (int i = 0; i < 60; i++) {
                handler.onTick(session);
            }
            assertEquals(61, handler.getCurrentFrame());

            List<String> p2Reconnected = new CopyOnWriteArrayList<>();
            relay.handlePacket("ws:ls2-new", createPlayerJson(cid, 2, 2.5f, 0f, "lockstep"), p2Reconnected::add);
            int totalCatchupFrames = 0;
            for (String m : p2Reconnected) {
                JSONObject o = new JSONObject(m);
                if (o.getInt("msg_type") == Util.msgType.LockstepFrame && Boolean.TRUE.equals(o.getBool("catchup"))) {
                    totalCatchupFrames += o.getJSONArray("frames").size();
                }
            }
            assertEquals(62, totalCatchupFrames, "Reconnect catchup must deliver all frames [0..61]");

            // 3) 显式 LockstepCatchupReq(from_frame=55) 返回剩余 7 帧 [55..61]
            p2Reconnected.clear();
            JSONObject req = new JSONObject();
            req.set("msg_type", Util.msgType.LockstepCatchupReq);
            req.set("cid", cid);
            req.set("uid", 2);
            req.set("from_frame", 55);
            relay.handlePacket("ws:ls2-new", req.toString(), p2Reconnected::add);
            int partialFrames = 0;
            for (String m : p2Reconnected) {
                JSONObject o = new JSONObject(m);
                if (Boolean.TRUE.equals(o.getBool("catchup"))) {
                    partialFrames += o.getJSONArray("frames").size();
                }
            }
            assertEquals(7, partialFrames, "Partial catchup from 55 to 61 must contain 7 frames");

            // 4) 跨端状态哈希不一致触发 Desync 检测计数
            assertEquals(0, handler.getDesyncCount());
            relay.handlePacket("ws:ls1", lockstepInputJson(cid, 1, 20, 0, 0, 11111), p1Msgs::add);
            relay.handlePacket("ws:ls2-new", lockstepInputJson(cid, 2, 20, 0, 0, 99999), p2Reconnected::add);
            assertEquals(1, handler.getDesyncCount(), "Mismatched state hashes on same frame must trigger desync count");
        } finally {
            relay.shutdown();
        }
    }

    private static MatchSyncSession getSession(MatchRelayService relay, int cid) {
        try {
            Field f = MatchRelayService.class.getDeclaredField("sessionsByCid");
            f.setAccessible(true);
            @SuppressWarnings("unchecked")
            Map<Integer, MatchSyncSession> map = (Map<Integer, MatchSyncSession>) f.get(relay);
            return map.get(cid);
        } catch (Exception e) {
            throw new RuntimeException(e);
        }
    }
}
