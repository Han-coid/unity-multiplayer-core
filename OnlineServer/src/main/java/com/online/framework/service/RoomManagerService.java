package com.online.framework.service;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

import cn.hutool.core.util.StrUtil;
import cn.hutool.json.JSONUtil;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqRoomMsg;
import com.online.framework.dto.resp.RespExitRoom;
import com.online.framework.dto.resp.RespMatchRoomPlayer;
import com.online.framework.dto.resp.RespRoomMsg;
import com.online.framework.model.MatchClassModel;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

/**
 * 统一跨协议房间管理服务：
 * 同时供 MatchRoomWebSocket 与 MatchRoomKCPController 调用，
 * 修复原项目双协议静态 roomMap 割裂、ArrayList 并发崩溃、校验前提前绑定连接以及满房错误码等缺陷。
 */
@Slf4j
@Service
public class RoomManagerService {

    public interface RoomSender {
        void send(String jsonText);
    }

    private static class RoomMember {
        final RespMatchRoomPlayer playerInfo;
        volatile RoomSender sender;
        volatile String activeConnKey;

        RoomMember(RespMatchRoomPlayer playerInfo, RoomSender sender, String activeConnKey) {
            this.playerInfo = playerInfo;
            this.sender = sender;
            this.activeConnKey = activeConnKey;
        }
    }

    private static class RoomSession {
        final String roomId;
        final int ownerUid;
        final List<RoomMember> members = new ArrayList<>();

        RoomSession(String roomId, int ownerUid) {
            this.roomId = roomId;
            this.ownerUid = ownerUid;
        }
    }

    private static final int MAX_PLAYERS_PER_ROOM = 4;
    private static final int MAX_TOTAL_ROOMS = 256;

    private final ConcurrentHashMap<String, RoomSession> rooms = new ConcurrentHashMap<>();
    // connectionKey (如 "ws:<sessionId>" 或 "kcp:<hashCode>") -> "uid,roomId"
    private final ConcurrentHashMap<String, String> connBindings = new ConcurrentHashMap<>();

    @Autowired
    private MatchClassService matchClassService;
    @Autowired
    private UserService userService;

    public int getActiveRoomCount() {
        return rooms.size();
    }

    public void handleMessage(String connKey, String rawMessage, RoomSender sender) {
        ReqRoomMsg req = JSONUtil.toBean(rawMessage, ReqRoomMsg.class);
        int msgType = req.getMsg_type();
        if (msgType == Util.msgType.MatchRoomCreate) {
            onCreateRoom(connKey, req, sender);
        } else if (msgType == Util.msgType.MatchRoomJoin) {
            onJoinRoom(connKey, req, sender);
        } else if (msgType == Util.msgType.MatchRoomStatus) {
            onStatusRoom(req, sender);
        } else if (msgType == Util.msgType.MatchRoomExit) {
            onExitRoom(connKey, req, sender);
        } else if (msgType == Util.msgType.MatchRoomStart) {
            onStartRoom(req, sender);
        }
    }

    private boolean validateTokenAndUser(ReqRoomMsg req) {
        if (StrUtil.isBlank(req.getRoom_id()) || req.getUid() <= 0) {
            return false;
        }
        if (!Util.isLegalToken(req.getToken())) {
            return false;
        }
        int tokenUid = Util.getUidByToken(req.getToken());
        return tokenUid == req.getUid() && userService.isExistsUserByUid(req.getUid());
    }

    private void onCreateRoom(String connKey, ReqRoomMsg req, RoomSender sender) {
        RespRoomMsg resp = basicResp(Util.msgType.MatchRoomCreate, req.getUid(), req.getRoom_id());
        if (!validateTokenAndUser(req)) {
            resp.setCode(ResultCode.RC423.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }
        if (rooms.size() >= MAX_TOTAL_ROOMS && !rooms.containsKey(req.getRoom_id())) {
            resp.setCode(ResultCode.RC422.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }

        RespMatchRoomPlayer ownerInfo = matchClassService.toRespMatchRoom(req.getUid(), true);
        RoomSession newRoom = new RoomSession(req.getRoom_id(), req.getUid());
        synchronized (newRoom) {
            newRoom.members.add(new RoomMember(ownerInfo, sender, connKey));
        }

        RoomSession existing = rooms.putIfAbsent(req.getRoom_id(), newRoom);
        if (existing != null) {
            resp.setCode(ResultCode.RC421.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }

        connBindings.put(connKey, req.getUid() + "," + req.getRoom_id());
        resp.setCode(ResultCode.RC200.getCode());
        log.info("Room created: roomId={}, ownerUid={}", req.getRoom_id(), req.getUid());
        sender.send(JSONUtil.toJsonStr(resp));
    }

    private void onJoinRoom(String connKey, ReqRoomMsg req, RoomSender sender) {
        RespRoomMsg resp = basicResp(Util.msgType.MatchRoomJoin, req.getUid(), req.getRoom_id());
        if (!validateTokenAndUser(req)) {
            resp.setCode(ResultCode.RC423.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }

        RoomSession room = rooms.get(req.getRoom_id());
        if (room == null) {
            resp.setCode(ResultCode.RC404.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }

        String replacedConnKey = null;
        synchronized (room) {
            RoomMember existingMember = findMemberLocked(room, req.getUid());
            if (existingMember != null) {
                replacedConnKey = existingMember.activeConnKey;
                existingMember.sender = sender;
                existingMember.activeConnKey = connKey;
            } else if (room.members.size() >= MAX_PLAYERS_PER_ROOM) {
                // 修复原项目满房返回 423（客户端误报 Token 过期）的问题，统一返回 422
                resp.setCode(ResultCode.RC422.getCode());
                sender.send(JSONUtil.toJsonStr(resp));
                return;
            } else {
                RespMatchRoomPlayer playerInfo = matchClassService.toRespMatchRoom(req.getUid(), false);
                room.members.add(new RoomMember(playerInfo, sender, connKey));
            }
        }

        if (replacedConnKey != null && !replacedConnKey.equals(connKey)) {
            connBindings.remove(replacedConnKey);
        }
        connBindings.put(connKey, req.getUid() + "," + req.getRoom_id());
        resp.setCode(ResultCode.RC200.getCode());
        log.info("Room joined: roomId={}, uid={}", req.getRoom_id(), req.getUid());
        broadcastToRoom(room, JSONUtil.toJsonStr(resp));
    }

    private void onStatusRoom(ReqRoomMsg req, RoomSender sender) {
        RespRoomMsg resp = basicResp(Util.msgType.MatchRoomStatus, req.getUid(), req.getRoom_id());
        RoomSession room = StrUtil.isNotBlank(req.getRoom_id()) ? rooms.get(req.getRoom_id()) : null;
        if (room == null) {
            resp.setCode(ResultCode.RC404.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }

        List<RespMatchRoomPlayer> snapshot;
        synchronized (room) {
            snapshot = snapshotPlayersLocked(room);
        }
        resp.setCode(ResultCode.RC200.getCode());
        resp.setData(snapshot);
        broadcastToRoom(room, JSONUtil.toJsonStr(resp));
    }

    private void onExitRoom(String connKey, ReqRoomMsg req, RoomSender sender) {
        connBindings.remove(connKey);
        removeMemberAndNotify(req.getRoom_id(), req.getUid(), sender);
    }

    public void handleDisconnect(String connKey) {
        String bound = connBindings.remove(connKey);
        if (bound == null || !bound.contains(",")) {
            return;
        }
        String[] parts = bound.split(",", 2);
        int uid = Integer.parseInt(parts[0]);
        String roomId = parts[1];
        RoomSession room = rooms.get(roomId);
        if (room != null) {
            synchronized (room) {
                RoomMember existing = findMemberLocked(room, uid);
                if (existing != null && existing.activeConnKey != null && !existing.activeConnKey.equals(connKey)) {
                    log.debug("RoomManager ignoring stale disconnect: roomId={}, uid={}, connKey={}",
                            roomId, uid, connKey);
                    return;
                }
            }
        }
        removeMemberAndNotify(roomId, uid, null);
    }

    private void removeMemberAndNotify(String roomId, int exitUid, RoomSender fallbackSender) {
        if (StrUtil.isBlank(roomId)) {
            return;
        }
        RoomSession room = rooms.get(roomId);
        if (room == null) {
            if (fallbackSender != null) {
                RespRoomMsg resp = basicResp(Util.msgType.MatchRoomExit, exitUid, roomId);
                resp.setCode(ResultCode.RC404.getCode());
                fallbackSender.send(JSONUtil.toJsonStr(resp));
            }
            return;
        }

        List<RoomSender> targets = new ArrayList<>();
        List<RespMatchRoomPlayer> remainingPlayers;
        boolean dissolveRoom = false;

        synchronized (room) {
            for (RoomMember m : room.members) {
                targets.add(m.sender);
            }
            room.members.removeIf(m -> m.playerInfo.getUid() == exitUid);
            if (room.ownerUid == exitUid || room.members.isEmpty()) {
                dissolveRoom = true;
            }
            remainingPlayers = snapshotPlayersLocked(room);
        }

        if (dissolveRoom) {
            rooms.remove(roomId, room);
        }

        RespExitRoom exitData = new RespExitRoom(exitUid, remainingPlayers);
        RespRoomMsg resp = basicResp(Util.msgType.MatchRoomExit, exitUid, roomId);
        resp.setCode(ResultCode.RC200.getCode());
        resp.setData(exitData);
        String msg = JSONUtil.toJsonStr(resp);
        for (RoomSender target : targets) {
            safeSend(target, msg);
        }
    }

    private void onStartRoom(ReqRoomMsg req, RoomSender sender) {
        RespRoomMsg resp = basicResp(Util.msgType.MatchRoomStart, req.getUid(), req.getRoom_id());
        RoomSession room = StrUtil.isNotBlank(req.getRoom_id()) ? rooms.get(req.getRoom_id()) : null;
        if (room == null) {
            resp.setCode(ResultCode.RC404.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }
        if (room.ownerUid != req.getUid()) {
            resp.setCode(ResultCode.RC403.getCode());
            sender.send(JSONUtil.toJsonStr(resp));
            return;
        }

        MatchClassModel sessionModel = matchClassService.createOneMatch(
                req.getCid(), req.getScene_id(), req.getLimit_time(), req.getRoom_id());
        resp.setCode(ResultCode.RC200.getCode());
        resp.setData(sessionModel);
        String payload = JSONUtil.toJsonStr(resp);
        log.info("Room started match session: roomId={}, cid={}", req.getRoom_id(), sessionModel.getCid());
        broadcastToRoom(room, payload);
        rooms.remove(req.getRoom_id(), room);
    }

    private static RoomMember findMemberLocked(RoomSession room, int uid) {
        for (RoomMember m : room.members) {
            if (m.playerInfo.getUid() == uid) {
                return m;
            }
        }
        return null;
    }

    private static List<RespMatchRoomPlayer> snapshotPlayersLocked(RoomSession room) {
        List<RespMatchRoomPlayer> list = new ArrayList<>(room.members.size());
        for (RoomMember m : room.members) {
            list.add(m.playerInfo);
        }
        return list;
    }

    private static void broadcastToRoom(RoomSession room, String text) {
        List<RoomSender> targets;
        synchronized (room) {
            targets = new ArrayList<>(room.members.size());
            for (RoomMember m : room.members) {
                targets.add(m.sender);
            }
        }
        for (RoomSender target : targets) {
            safeSend(target, text);
        }
    }

    private static void safeSend(RoomSender sender, String text) {
        if (sender == null) {
            return;
        }
        try {
            sender.send(text);
        } catch (Exception e) {
            log.warn("Room send failed: {}", e.getMessage());
        }
    }

    private static RespRoomMsg basicResp(int msgType, int uid, String roomId) {
        RespRoomMsg resp = new RespRoomMsg();
        resp.setMsg_type(msgType);
        resp.setUid(uid);
        resp.setRoom_id(roomId);
        return resp;
    }
}
