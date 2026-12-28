package com.online.framework.service;

import cn.hutool.core.util.ObjUtil;
import cn.hutool.core.util.StrUtil;
import com.baomidou.mybatisplus.core.conditions.query.QueryWrapper;
import com.online.framework.dto.req.ReqUpdateUser;
import com.online.framework.mapper.UserMapper;
import com.online.framework.model.UserModel;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

import java.util.List;

@Service
public class UserService {
    @Autowired
    private UserMapper userMapper;

    public List<UserModel> getUserList() {
        return userMapper.selectList(null);
    }

    public UserModel getUserByName(String userName) {
        if (StrUtil.isBlank(userName)) {
            return null;
        }
        QueryWrapper<UserModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(UserModel::getUser_name, userName);
        return userMapper.selectOne(queryWrapper, false);
    }

    public UserModel toUserModel(ReqUpdateUser req) {
        UserModel userModel = getUserByUid(req.getUid());
        if (ObjUtil.isEmpty(userModel)) {
            return null;
        }
        if (StrUtil.isNotBlank(req.getUser_name())) {
            userModel.setUser_name(req.getUser_name());
        }
        if (StrUtil.isNotBlank(req.getUser_password())) {
            userModel.setUser_password(req.getUser_password());
        }
        return userModel;
    }

    public boolean insert(UserModel userModel) {
        return userMapper.insert(userModel) > 0;
    }

    public boolean isExistsUser(String userName) {
        QueryWrapper<UserModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(UserModel::getUser_name, userName);
        return userMapper.exists(queryWrapper);
    }

    public boolean changePassword(int uid, String password) {
        UserModel userModel = userMapper.selectById(uid);
        if (ObjUtil.isEmpty(userModel)) {
            return false;
        }
        userModel.setUser_password(password);
        return userMapper.updateById(userModel) > 0;
    }

    public UserModel getUserByUid(int uid) {
        return userMapper.selectById(uid);
    }

    public boolean isExistsUserByUid(int uid) {
        return !ObjUtil.isEmpty(userMapper.selectById(uid));
    }

    @Transactional(rollbackFor = Exception.class)
    public boolean updateUser(UserModel userModel) {
        return userMapper.updateById(userModel) > 0;
    }
}
