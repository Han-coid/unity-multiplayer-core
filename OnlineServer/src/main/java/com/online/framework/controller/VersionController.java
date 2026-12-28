package com.online.framework.controller;

import cn.hutool.core.util.ObjUtil;
import cn.hutool.core.util.StrUtil;
import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqUpdatingInfo;
import com.online.framework.dto.resp.RespUpdatingInfo;
import com.online.framework.service.VersionService;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

import javax.validation.Valid;

@RestController
@RequestMapping(value = "/v1")
@Slf4j
public class VersionController {
    @Autowired
    private VersionService versionService;

    @PostMapping(value = "/ForcedUpdating")
    public Object forcedUpdating(@Valid @RequestBody ReqUpdatingInfo req) {
        if (!ObjUtil.isEmpty(req) && StrUtil.isNotBlank(req.getPlatform()) && StrUtil.isNotBlank(req.getVersion())) {
            String version = req.getVersion();
            String platform = req.getPlatform();
            log.info("ForcedUpdating check: version={}, platform={}", version, platform);
            RespUpdatingInfo resp = new RespUpdatingInfo();
            resp.set_forced_updating(versionService.isForcedUpdating(version, platform));
            resp.setUrl(versionService.getURL(platform));
            return resp;
        }
        return Result.failure(ResultCode.RC404);
    }
}
