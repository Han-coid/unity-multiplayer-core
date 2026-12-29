package com.online.framework.controller;

import com.online.framework.common.Result;
import com.online.framework.common.ResultCode;
import com.online.framework.dto.req.ReqEnterGame;
import com.online.framework.dto.resp.RespEnterGame;
import com.online.framework.service.MatchRelayService;
import com.online.framework.service.UserService;
import com.online.framework.utils.Util;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.*;

import javax.validation.Valid;

@RestController
@Slf4j
@RequestMapping(value = "/v2/Game")
public class GameController {
    @Autowired
    private UserService userService;
    @Autowired
    private MatchRelayService matchRelayService;

    @PostMapping(value = "/EnterGame")
    public Object enterGame(@RequestHeader(Util.TOKEN) String token, @Valid @RequestBody ReqEnterGame req) {
        int uid = Util.getUidByToken(token);
        if (!userService.isExistsUserByUid(uid)) {
            return Result.failure(ResultCode.RC404);
        }
        int cid = req.getCid();
        RespEnterGame resp = new RespEnterGame();
        resp.setNum(matchRelayService.getOnlineCountInSession(cid));
        log.info("EnterGame: uid={}, cid={}, netType={}, sessionOnline={}", uid, cid, req.getNetType(), resp.getNum());
        return resp;
    }
}
