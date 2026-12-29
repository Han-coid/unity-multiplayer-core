package com.online.framework.controller;

import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqLogin;
import com.online.framework.dto.resp.RespConfig;
import com.online.framework.model.UserModel;
import com.online.framework.service.LoginService;
import com.online.framework.service.UserService;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

import javax.validation.Valid;

@RestController
@RequestMapping(value = "/v1")
@Slf4j
public class LoginController {
    @Autowired
    private LoginService loginService;
    @Autowired
    private UserService userService;

    @PostMapping(value = "/Login")
    public Object login(@Valid @RequestBody ReqLogin req) {
        String userName = req.getUserName();
        String password = req.getPassword();
        log.info("Login request: userName={}", userName);
        UserModel userModel = userService.getUserByName(userName);
        if (userModel == null) {
            return Result.failure(ResultCode.RC404);
        } else if (password.equals(userModel.getUser_password())) {
            return loginService.getUserDetail(userModel.getUid());
        } else {
            return Result.failure(ResultCode.RC423);
        }
    }

    @GetMapping(value = "/TestJWT")
    public Object testJWT(@RequestHeader(Util.TOKEN) String token) {
        return Util.isLegalToken(token);
    }

    @PostMapping(value = "/Register")
    public Object register(@Valid @RequestBody ReqLogin req) {
        String userName = req.getUserName();
        String password = req.getPassword();
        log.info("Register request: userName={}", userName);
        if (userService.isExistsUser(userName)) {
            return Result.failure(ResultCode.RC423);
        }
        int uid = loginService.registerUser(userName, password);
        if (userService.isExistsUserByUid(uid)) {
            return loginService.getUserDetail(uid);
        }
        return Result.failure(ResultCode.RC425);
    }

    @PostMapping(value = "/Config")
    public Object config() {
        return new RespConfig();
    }
}
