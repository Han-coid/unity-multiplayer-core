package com.online.framework.service;

import java.util.List;

import cn.hutool.core.date.DateUtil;
import com.baomidou.mybatisplus.core.conditions.query.QueryWrapper;
import com.online.framework.dto.req.ReqUpdateVersion;
import com.online.framework.mapper.VersionMapper;
import com.online.framework.model.VersionModel;
import com.online.framework.utils.Util;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

@Service
public class VersionService {
    @Autowired
    private VersionMapper versionMapper;

    public List<VersionModel> getVersionList() {
        return versionMapper.selectList(null);
    }

    public VersionModel toVersionModelByReq(ReqUpdateVersion req) {
        VersionModel versionModel = new VersionModel();
        versionModel.setVersion(req.getVersion());
        versionModel.setPlatform(req.getPlatform());
        versionModel.setId(req.getId());
        versionModel.setUrl(req.getUrl());
        versionModel.setRule(req.getRule());
        versionModel.setUpdate_time(DateUtil.currentSeconds());
        return versionModel;
    }

    public boolean updateVersion(VersionModel versionModel) {
        return versionMapper.updateById(versionModel) > 0;
    }

    public boolean isForcedUpdating(String version, String platform) {
        try {
            String minVerStr = getVersionByPlatform(platform);
            if (minVerStr == null) {
                return false;
            }
            int minVersion = Util.getSum(minVerStr.split("\\."));
            int curVersion = Util.getSum(version.split("\\."));
            return (minVersion - curVersion) > 0;
        } catch (Exception e) {
            return false;
        }
    }

    private String getVersionByPlatform(String platform) {
        QueryWrapper<VersionModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(VersionModel::getPlatform, platform);
        VersionModel versionModel = versionMapper.selectOne(queryWrapper, false);
        return versionModel != null ? versionModel.getVersion() : null;
    }

    public String getURL(String platform) {
        String rs = getUrlByPlatform(platform);
        if (rs == null) {
            rs = getUrlByPlatform("Default");
        }
        return rs != null ? rs : "";
    }

    private String getUrlByPlatform(String platform) {
        QueryWrapper<VersionModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(VersionModel::getPlatform, platform);
        VersionModel versionModel = versionMapper.selectOne(queryWrapper, false);
        return versionModel != null ? versionModel.getUrl() : null;
    }
}
