package com.online.framework.controller;

import cn.hutool.core.date.DateUtil;
import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqResult;
import com.online.framework.dto.resp.RespMatchResult;
import com.online.framework.model.MatchClassModel;
import com.online.framework.model.MatchRecordModel;
import com.online.framework.service.MatchClassService;
import com.online.framework.service.MatchRecordService;
import com.online.framework.utils.Util;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

import javax.validation.Valid;

@RestController
@RequestMapping(value = "/v2/Match")
public class MatchController {
    @Autowired
    private MatchRecordService matchRecordService;
    @Autowired
    private MatchClassService matchClassService;

    @PostMapping(value = "/Map")
    public Object getModes() {
        return matchClassService.getPresetModes();
    }

    @PostMapping(value = "/Result")
    public Object settleResult(@RequestHeader(Util.TOKEN) String token, @Valid @RequestBody ReqResult req) {
        if (req.getCid() <= 0) {
            return Result.failure(ResultCode.RC404);
        }
        MatchRecordModel recordModel = new MatchRecordModel();
        recordModel.setUid(Util.getUidByToken(token));
        recordModel.setCid(req.getCid());
        recordModel.setComplete_time(req.getComplete_time());
        recordModel.setRecord_time(DateUtil.currentSeconds());

        MatchClassModel session = matchClassService.getMatchClassByCid(req.getCid());
        int limitTime = session != null ? session.getLimit_time() : 120;

        RespMatchResult resp = new RespMatchResult();
        if (recordModel.getComplete_time() > 0 && recordModel.getComplete_time() <= limitTime) {
            resp.set_win(true);
            resp.setComplete_time(recordModel.getComplete_time());
        } else {
            resp.set_win(false);
            resp.setComplete_time(-1);
            recordModel.setComplete_time(-1);
        }
        boolean isBreakRecord = matchRecordService.settleResult(recordModel);
        resp.set_break_record(isBreakRecord);
        resp.setRank(matchRecordService.getMatchRankListByCid(recordModel.getCid()));
        return resp;
    }
}
