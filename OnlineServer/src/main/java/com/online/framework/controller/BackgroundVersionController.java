package com.online.framework.controller;

import java.util.List;
import javax.validation.Valid;

import com.online.framework.dto.req.ReqUpdateVersion;
import com.online.framework.dto.resp.RespCommonList;
import com.online.framework.model.VersionModel;
import com.online.framework.service.VersionService;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping(value = "/v2/Background")
public class BackgroundVersionController {
    @Autowired
    private VersionService versionService;

    @GetMapping(value = "/getVersionList")
    public Object getVersionList() {
        RespCommonList resp = new RespCommonList();
        List<VersionModel> versionList = versionService.getVersionList();
        resp.setItems(versionList);
        resp.setTotal(versionList.size());
        return resp;
    }

    @PostMapping(value = "/updateVersion")
    public Object updateVersion(@Valid @RequestBody ReqUpdateVersion req) {
        VersionModel versionModel = versionService.toVersionModelByReq(req);
        return versionService.updateVersion(versionModel) ? versionModel : false;
    }
}
