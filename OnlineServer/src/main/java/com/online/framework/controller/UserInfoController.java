package com.online.framework.controller;

import cn.hutool.core.date.DateUtil;
import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqUpdateUserPassword;
import com.online.framework.dto.req.ReqUserInfo;
import com.online.framework.model.UserLoginRecordModel;
import com.online.framework.service.LoginService;
import com.online.framework.service.UserLoginRecordService;
import com.online.framework.service.UserService;
import com.online.framework.utils.Util;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

import javax.validation.Valid;

@RestController
@RequestMapping(value = "/v2/UserInfo")
public class UserInfoController {
    @Autowired
    private LoginService loginService;
    @Autowired
    private UserService userService;
    @Autowired
    private UserLoginRecordService userLoginRecordService;

    @PostMapping(value = "/GetUser")
    public Object getUserInfo(@Valid @RequestBody ReqUserInfo req) {
        int uid = req.getUid();
        if (userService.isExistsUserByUid(uid)) {
            return loginService.getUserDetail(uid);
        }
        return Result.failure(ResultCode.RC404);
    }

    @PostMapping(value = "/ModifyPassword")
    public Object modifyPassword(@Valid @RequestBody ReqUpdateUserPassword req,
                                 @RequestHeader(Util.TOKEN) String token) {
        int uid = Util.getUidByToken(token);
        String password = req.getPassword();
        if (password != null && password.length() >= 6) {
            userService.changePassword(uid, password);
            return Result.success();
        }
        return Result.failure(ResultCode.RC423);
    }

    @PostMapping(value = "/recodeLogin")
    public Object recodeLogin(@RequestBody UserLoginRecordModel req,
                              @RequestHeader(Util.TOKEN) String token) {
        int uid = Util.getUidByToken(token);
        req.setUid(uid);
        req.setLogin_time(DateUtil.currentSeconds());
        userLoginRecordService.insert(req);
        return Result.success();
    }
}
