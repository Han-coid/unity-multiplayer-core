package com.online.framework.service;

import cn.hutool.core.date.DateUtil;
import com.online.framework.dto.resp.RespMatchMode;
import com.online.framework.dto.resp.RespMatchRoomPlayer;
import com.online.framework.mapper.MatchClassMapper;
import com.online.framework.model.MatchClassModel;
import com.online.framework.model.UserModel;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

import java.util.Arrays;
import java.util.List;

@Service
public class MatchClassService {
    @Autowired
    private MatchClassMapper matchClassMapper;
    @Autowired
    private UserService userService;

    private static final List<RespMatchMode> PRESET_MODES = Arrays.asList(
            new RespMatchMode(1, "Quick Match (60s)", 0, 60),
            new RespMatchMode(2, "Standard Session (120s)", 0, 120),
            new RespMatchMode(3, "Extended Session (300s)", 0, 300)
    );

    public List<RespMatchMode> getPresetModes() {
        return PRESET_MODES;
    }

    public List<MatchClassModel> getAllMatchClasses() {
        return matchClassMapper.selectList(null);
    }

    public MatchClassModel getMatchClassByCid(int cid) {
        return matchClassMapper.selectById(cid);
    }

    public boolean insertMatchClass(MatchClassModel sessionModel) {
        return matchClassMapper.insert(sessionModel) > 0;
    }

    public MatchClassModel createOneMatch(int modeCid, int sceneId, int limitTime, String roomId) {
        int startOffsetTime = 10;
        RespMatchMode matchedPreset = PRESET_MODES.stream()
                .filter(m -> m.getCid() == modeCid)
                .findFirst()
                .orElse(null);

        int resolvedSceneId = sceneId > 0 ? sceneId : (matchedPreset != null ? matchedPreset.getScene_id() : 0);
        int resolvedLimitTime = limitTime > 0 ? limitTime : (matchedPreset != null ? matchedPreset.getLimit_time() : 120);
        String resolvedName = matchedPreset != null ? matchedPreset.getClass_name() : "Default Session";

        long now = DateUtil.currentSeconds();
        MatchClassModel session = new MatchClassModel();
        session.setRoom_id(roomId);
        session.setScene_id(resolvedSceneId);
        session.setLimit_time(resolvedLimitTime);
        session.setClass_name(resolvedName);
        session.setStart_time(now + startOffsetTime);
        session.setEnroll_time(now);
        insertMatchClass(session);
        return session;
    }

    public RespMatchRoomPlayer toRespMatchRoom(int uid, boolean isHouseOwner) {
        RespMatchRoomPlayer info = new RespMatchRoomPlayer();
        info.setUid(uid);
        UserModel userModel = userService.getUserByUid(uid);
        info.setMember_name(userModel != null ? userModel.getUser_name() : ("Player_" + uid));
        info.set_house_owner(isHouseOwner);
        return info;
    }
}
