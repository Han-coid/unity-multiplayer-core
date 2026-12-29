package com.online.framework.service;

import cn.hutool.core.date.DateUtil;
import com.online.framework.dto.resp.RespUserDetail;
import com.online.framework.model.UserModel;
import com.online.framework.utils.Util;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

@Service
public class LoginService {
    @Autowired
    private UserService userService;

    public RespUserDetail getUserDetail(int uid) {
        UserModel userModel = userService.getUserByUid(uid);
        if (userModel == null) {
            return null;
        }
        RespUserDetail resp = new RespUserDetail();
        resp.setUser_name(userModel.getUser_name());
        resp.setUid(userModel.getUid());
        resp.setToken(Util.createToken(userModel.getUid()));
        return resp;
    }

    @Transactional(rollbackFor = Exception.class)
    public int registerUser(String userName, String password) {
        UserModel userModel = new UserModel();
        userModel.setUser_name(userName);
        userModel.setUser_password(password);
        userModel.setLogin_time(DateUtil.currentSeconds());
        userService.insert(userModel);
        return userModel.getUid();
    }
}
