package com.online.framework.controller;

import com.online.framework.service.AssetsUpdatingService;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

@RestController
@RequestMapping(value = "/v1")
public class AssetsUpdatingController {
    @Autowired
    private AssetsUpdatingService assetsUpdatingService;

    @PostMapping(value = "/AssetsUpdating")
    public Object assetsUpdating() {
        return assetsUpdatingService.getInfo();
    }
}
