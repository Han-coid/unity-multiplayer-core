package com.online.framework.controller;

import java.util.Collections;
import java.util.List;
import javax.validation.Valid;

import cn.hutool.core.util.ObjUtil;
import cn.hutool.core.util.StrUtil;
import cn.hutool.json.JSONObject;
import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqCreateAdminUser;
import com.online.framework.dto.req.ReqUpdateRole;
import com.online.framework.dto.req.ReqUpdateUser;
import com.online.framework.dto.resp.RespCommonList;
import com.online.framework.model.AdminUserModel;
import com.online.framework.model.UserModel;
import com.online.framework.service.BackgroundUserService;
import com.online.framework.service.UserService;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

@RestController
@Slf4j
@RequestMapping(value = "/v2/Background")
public class BackgroundUser {
    @Autowired
    private UserService userService;
    @Autowired
    private BackgroundUserService backgroundUserService;

    @PostMapping(value = "/logout")
    public Object logout() {
        return Result.success();
    }

    @GetMapping(value = "/getUserByUserName")
    public Object getUserByUserName(@RequestParam(required = false) String user_name) {
        RespCommonList resp = new RespCommonList();
        if (StrUtil.isBlank(user_name)) {
            List<UserModel> allUsers = userService.getUserList();
            resp.setItems(allUsers);
            resp.setTotal(allUsers.size());
        } else {
            UserModel user = userService.getUserByName(user_name);
            List<UserModel> list = user != null ? Collections.singletonList(user) : Collections.emptyList();
            resp.setItems(list);
            resp.setTotal(list.size());
        }
        return resp;
    }

    @PostMapping(value = "/updateUser")
    public Object updateUser(@Valid @RequestBody ReqUpdateUser req) {
        UserModel userModel = userService.toUserModel(req);
        if (ObjUtil.isEmpty(userModel)) {
            return Result.failure(ResultCode.RC404, "无此用户");
        }
        userService.updateUser(userModel);
        return userService.getUserByUid(userModel.getUid());
    }

    @GetMapping(value = "/getRoutes")
    public Object getRoutes(@RequestHeader(Util.TOKEN) String token) {
        int uid = Util.getUidByToken(token);
        return backgroundUserService.getRoute(uid);
    }

    @GetMapping(value = "/getRoutesByUid")
    public Object getRoutesByUid(int uid) {
        return backgroundUserService.getRoute(uid);
    }

    @GetMapping(value = "/getRoles")
    public Object getRoles() {
        return backgroundUserService.getAllUser();
    }

    @PostMapping(value = "/createRole")
    public Object createRole(@Valid @RequestBody ReqCreateAdminUser req) {
        AdminUserModel adminUserModel = backgroundUserService.toCreateAdminUser(req);
        if (backgroundUserService.isExistsUser(adminUserModel.getUser_name())) {
            return Result.failure(ResultCode.RC423, "管理员账号已存在");
        }
        backgroundUserService.insertUser(adminUserModel);
        return backgroundUserService.getUserByUid(adminUserModel.getUid());
    }

    @PostMapping(value = "/updateRole")
    public Object updateRole(@RequestHeader(Util.TOKEN) String token, @Valid @RequestBody ReqUpdateRole req) {
        int targetUid = req.getUid() > 0 ? req.getUid() : Util.getUidByToken(token);
        backgroundUserService.updateRole(targetUid, req);
        return backgroundUserService.getUserByUid(targetUid);
    }

    @GetMapping(value = "/userInfo")
    public JSONObject userInfo(@RequestHeader(Util.TOKEN) String token) {
        int uid = Util.getUidByToken(token);
        AdminUserModel admin = backgroundUserService.getUserByUid(uid);
        JSONObject data = new JSONObject();
        data.putOpt("roles", "admin");
        data.putOpt("introduction", admin != null ? admin.getDes() : "Administrator");
        data.putOpt("avatar", "https://wpimg.wallstcn.com/f778738c-e4f8-4870-b634-56703b4acafe.gif");
        data.putOpt("name", admin != null ? admin.getUser_name() : "Admin");
        return data;
    }
}
