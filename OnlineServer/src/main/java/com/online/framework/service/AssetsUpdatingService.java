package com.online.framework.service;

import cn.hutool.core.date.DateUtil;
import cn.hutool.core.util.ObjUtil;
import com.online.framework.dto.req.ReqUpdateAssets;
import com.online.framework.mapper.AssetsUpdatingMapper;
import com.online.framework.model.AssetsUpdatingModel;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

import java.util.List;

@Service
public class AssetsUpdatingService {
    @Autowired
    private AssetsUpdatingMapper assetsUpdatingMapper;

    public AssetsUpdatingModel getInfo() {
        List<AssetsUpdatingModel> list = assetsUpdatingMapper.selectList(null);
        if (list == null || list.isEmpty()) {
            return new AssetsUpdatingModel(0, DateUtil.currentSeconds(), false, "");
        }
        return list.get(0);
    }

    public boolean updateInfo(AssetsUpdatingModel assetsUpdatingModel) {
        return assetsUpdatingMapper.updateById(assetsUpdatingModel) > 0;
    }

    public AssetsUpdatingModel toAssetsUpdatingModel(ReqUpdateAssets req) {
        AssetsUpdatingModel model = assetsUpdatingMapper.selectById(req.getId());
        if (ObjUtil.isEmpty(model)) {
            return null;
        }
        model.setId(req.getId());
        model.setUrl(req.getUrl());
        model.set_on(req.is_on());
        model.setUpdate_time(DateUtil.currentSeconds());
        return model;
    }
}
