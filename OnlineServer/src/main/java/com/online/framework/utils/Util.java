package com.online.framework.utils;

import java.util.HashMap;
import java.util.Map;

import cn.hutool.core.date.DateField;
import cn.hutool.core.date.DateTime;
import cn.hutool.core.util.StrUtil;
import cn.hutool.jwt.JWT;
import cn.hutool.jwt.JWTPayload;
import cn.hutool.jwt.JWTUtil;

public class Util {
    public static int getSum(String[] str) {
        int result = 0;
        for (int i = 0; i < str.length; i++) {
            result += Integer.parseInt(str[i]) * Math.pow(10, (str.length - i - 1));
        }
        return result;
    }

    public static String getRequestName = "/OnlineServer";

    public static final String TOKEN = "authorization";

    private static final String jwtKey = "oeRaQQ7Wo24sDqKSX3IM9ASGmdGPmkTd9jo1QTy4b7P9Ze5";

    public static String createToken(int uid) {
        DateTime now = DateTime.now();
        DateTime newTime = now.offsetNew(DateField.HOUR, 24);

        Map<String, Object> payload = new HashMap<>();
        payload.put(JWTPayload.ISSUED_AT, now);
        payload.put(JWTPayload.EXPIRES_AT, newTime);
        payload.put(JWTPayload.NOT_BEFORE, now);
        payload.put("uid", uid);

        return JWTUtil.createToken(payload, jwtKey.getBytes());
    }

    public static boolean isLegalToken(String token) {
        if (StrUtil.isBlank(token)) {
            return false;
        }
        try {
            JWT jwt = JWTUtil.parseToken(token);
            boolean verifyKey = jwt.setKey(jwtKey.getBytes()).verify();
            boolean verifyTime = jwt.validate(0);
            return verifyKey && verifyTime;
        } catch (Exception e) {
            return false;
        }
    }

    public static int getUidByToken(String token) {
        JWT jwt = JWTUtil.parseToken(token);
        return Integer.parseInt(jwt.getPayload("uid").toString());
    }

    public static class MsgType {
        public final int CreatePlayer = 0;
        public final int PlayerState = 1;
        public final int DelPlayer = 2;
        public final int MatchRoomCreate = 3;
        public final int MatchRoomJoin = 4;
        public final int MatchRoomStatus = 5;
        public final int MatchRoomExit = 6;
        public final int MatchRoomStart = 7;
        public final int PlayerOperat = 8;
        public final int PlayerCompleteGame = 9;
        public final int AoiSnapshot = 10;
        public final int TurnState = 11;
        public final int LockstepInput = 12;
        public final int LockstepFrame = 13;
        public final int LockstepCatchupReq = 14;
        public final int AuthInput = 15;
        public final int AuthSnapshot = 16;
    }

    public static final MsgType msgType = new MsgType();
}
