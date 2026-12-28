package com.online.framework.controller;

import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqBackgroundLogin;
import com.online.framework.dto.resp.RespUserDetail;
import com.online.framework.model.AdminUserModel;
import com.online.framework.service.BackgroundUserService;
import com.online.framework.utils.Util;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

import javax.validation.Valid;

@RestController
@RequestMapping(value = "/v1/Background")
public class BackgroundLogin {
    @Autowired
    private BackgroundUserService backgroundUserService;

    @PostMapping(value = "/login")
    public Object login(@Valid @RequestBody ReqBackgroundLogin req) {
        String userName = req.getUsername();
        String password = req.getPassword();

        if (!backgroundUserService.isExistsUser(userName)) {
            return Result.failure(ResultCode.RC404, "管理员不存在");
        }
        AdminUserModel adminModel = backgroundUserService.getUserByName(userName);
        if (!password.equals(adminModel.getUser_password())) {
            return Result.failure(ResultCode.RC423, "密码错误");
        }
        // 修复原版去查询游戏 user 表导致新增后台管理员登录 NPE 的问题
        RespUserDetail resp = new RespUserDetail();
        resp.setUid(adminModel.getUid());
        resp.setUser_name(adminModel.getUser_name());
        resp.setToken(Util.createToken(adminModel.getUid()));
        return resp;
    }
}
