package com.online.framework.service;

import java.util.List;

import cn.hutool.core.util.ObjUtil;
import cn.hutool.core.util.StrUtil;
import com.baomidou.mybatisplus.core.conditions.query.QueryWrapper;
import com.online.framework.dto.req.ReqCreateAdminUser;
import com.online.framework.dto.req.ReqUpdateRole;
import com.online.framework.mapper.AdminUserMapper;
import com.online.framework.model.AdminUserModel;
import cn.hutool.json.JSONArray;
import cn.hutool.json.JSONUtil;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

@Service
public class BackgroundUserService {
    @Autowired
    private AdminUserMapper adminUserMapper;

    public List<AdminUserModel> getAllUser() {
        return adminUserMapper.selectList(null);
    }

    public JSONArray getRoute(int uid) {
        AdminUserModel admin = adminUserMapper.selectById(uid);
        if (admin == null || StrUtil.isBlank(admin.getRoutes())) {
            return new JSONArray();
        }
        return JSONUtil.parseArray(admin.getRoutes());
    }

    public AdminUserModel getUserByUid(int uid) {
        return adminUserMapper.selectById(uid);
    }

    public AdminUserModel getUserByName(String userName) {
        QueryWrapper<AdminUserModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(AdminUserModel::getUser_name, userName);
        return adminUserMapper.selectOne(queryWrapper, false);
    }

    public boolean isExistsUser(String userName) {
        QueryWrapper<AdminUserModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(AdminUserModel::getUser_name, userName);
        return adminUserMapper.exists(queryWrapper);
    }

    public boolean insertUser(AdminUserModel adminUserModel) {
        return adminUserMapper.insert(adminUserModel) == 1;
    }

    public boolean updateRole(int targetUid, ReqUpdateRole req) {
        AdminUserModel admin = adminUserMapper.selectById(targetUid);
        if (ObjUtil.isEmpty(admin)) {
            return false;
        }
        if (StrUtil.isNotBlank(req.getUser_name())) {
            admin.setUser_name(req.getUser_name());
        }
        if (req.getDes() != null) {
            admin.setDes(req.getDes());
        }
        admin.setRoutes(req.getRoutes());
        return adminUserMapper.updateById(admin) > 0;
    }

    public AdminUserModel toCreateAdminUser(ReqCreateAdminUser req) {
        AdminUserModel model = new AdminUserModel();
        model.setUser_name(req.getUser_name());
        model.setUser_password(StrUtil.isNotBlank(req.getUser_password()) ? req.getUser_password() : "123456");
        model.setDes(req.getDes() != null ? req.getDes() : "");
        model.setRoutes(StrUtil.isNotBlank(req.getRoutes()) ? req.getRoutes() : "[]");
        return model;
    }
}
