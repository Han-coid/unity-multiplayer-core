package com.online.framework.controller;

import java.util.Collections;
import javax.validation.Valid;

import cn.hutool.core.util.ObjUtil;
import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqUpdateAssets;
import com.online.framework.dto.resp.RespCommonList;
import com.online.framework.model.AssetsUpdatingModel;
import com.online.framework.service.AssetsUpdatingService;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

@Slf4j
@RestController
@RequestMapping(value = "/v2/Background")
public class BackgroundAssetsController {
    @Autowired
    private AssetsUpdatingService assetsUpdatingService;

    @GetMapping(value = "/getAssetsInfo")
    public Object getAssetsInfo() {
        RespCommonList resp = new RespCommonList();
        resp.setItems(Collections.singletonList(assetsUpdatingService.getInfo()));
        resp.setTotal(1);
        return resp;
    }

    @PostMapping(value = "/updateAssetsInfo")
    public Object updateAssetsInfo(@Valid @RequestBody ReqUpdateAssets req) {
        AssetsUpdatingModel model = assetsUpdatingService.toAssetsUpdatingModel(req);
        if (ObjUtil.isEmpty(model)) {
            return Result.failure(ResultCode.RC404, "热更配置记录不存在");
        }
        return assetsUpdatingService.updateInfo(model) ? model : false;
    }
}
