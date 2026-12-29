package com.online.framework.service;

import com.baomidou.mybatisplus.core.conditions.query.QueryWrapper;
import com.online.framework.dto.resp.RespDataStatistics;
import com.online.framework.dto.resp.RespLoginRecord;
import com.online.framework.mapper.UserLoginRecordMapper;
import com.online.framework.model.UserLoginRecordModel;
import com.online.framework.model.UserModel;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

import java.util.ArrayList;
import java.util.List;

@Service
public class UserLoginRecordService {
    @Autowired
    private UserLoginRecordMapper userLoginRecordMapper;
    @Autowired
    private UserService userService;

    public boolean insert(UserLoginRecordModel userLoginRecordModel) {
        return userLoginRecordMapper.insert(userLoginRecordModel) == 1;
    }

    public List<RespDataStatistics> getUserLoginData(Integer offsetTime) {
        return userLoginRecordMapper.getUserLoginData(offsetTime);
    }

    public List<RespLoginRecord> getLoginRecordAfterTime(long startTime) {
        QueryWrapper<UserLoginRecordModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().ge(UserLoginRecordModel::getLogin_time, startTime);
        queryWrapper.lambda().orderByDesc(UserLoginRecordModel::getLogin_time);
        List<UserLoginRecordModel> models = userLoginRecordMapper.selectList(queryWrapper);
        List<RespLoginRecord> respList = new ArrayList<>();
        for (UserLoginRecordModel model : models) {
            respList.add(toResp(model));
        }
        return respList;
    }

    private RespLoginRecord toResp(UserLoginRecordModel model) {
        RespLoginRecord resp = new RespLoginRecord();
        UserModel user = userService.getUserByUid(model.getUid());
        resp.setUser_name(user != null ? user.getUser_name() : ("User_" + model.getUid()));
        resp.setLogin_time(model.getLogin_time());
        resp.setPlace(model.getPlace());
        resp.setDevice(model.getDevice());
        return resp;
    }
}
