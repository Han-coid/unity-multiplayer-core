package com.online.framework.service;

import java.util.ArrayList;
import java.util.List;

import cn.hutool.core.util.ObjUtil;
import com.baomidou.mybatisplus.core.conditions.query.QueryWrapper;
import com.online.framework.dto.resp.RespMatchRank;
import com.online.framework.mapper.MatchRecordMapper;
import com.online.framework.model.MatchRecordModel;
import com.online.framework.model.UserModel;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

@Service
public class MatchRecordService {
    @Autowired
    private UserService userService;
    @Autowired
    private MatchRecordMapper matchRecordMapper;

    public boolean isBreakRecord(MatchRecordModel recordModel) {
        if (recordModel.getComplete_time() <= 0) {
            return false;
        }
        int minTime = getMinCompleteTime(recordModel.getUid(), recordModel.getCid());
        if (minTime == -1) {
            return true;
        }
        return recordModel.getComplete_time() < minTime;
    }

    public int getMinCompleteTime(int uid, int cid) {
        QueryWrapper<MatchRecordModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.lambda().eq(MatchRecordModel::getUid, uid);
        queryWrapper.lambda().eq(MatchRecordModel::getCid, cid);
        queryWrapper.lambda().gt(MatchRecordModel::getComplete_time, 0);
        queryWrapper.lambda().orderByAsc(MatchRecordModel::getComplete_time);
        MatchRecordModel best = matchRecordMapper.selectOne(queryWrapper, false);
        return ObjUtil.isEmpty(best) ? -1 : best.getComplete_time();
    }

    @Transactional(rollbackFor = Exception.class)
    public boolean settleResult(MatchRecordModel recordModel) {
        boolean breakRecord = isBreakRecord(recordModel);
        matchRecordMapper.insert(recordModel);
        return breakRecord;
    }

    public List<RespMatchRank> getMatchRankListByCid(int cid) {
        QueryWrapper<MatchRecordModel> queryWrapper = new QueryWrapper<>();
        queryWrapper.select("uid", "MIN(complete_time) AS complete_time");
        queryWrapper.lambda().eq(MatchRecordModel::getCid, cid);
        queryWrapper.lambda().gt(MatchRecordModel::getComplete_time, 0);
        queryWrapper.lambda().groupBy(MatchRecordModel::getUid);
        queryWrapper.lambda().orderByAsc(MatchRecordModel::getComplete_time);
        queryWrapper.lambda().orderByAsc(MatchRecordModel::getUid);
        List<MatchRecordModel> records = matchRecordMapper.selectList(queryWrapper);
        List<RespMatchRank> ranks = new ArrayList<>();
        for (int i = 0; i < records.size(); i++) {
            ranks.add(toRespMatchRank(records.get(i), i + 1));
        }
        return ranks;
    }

    private RespMatchRank toRespMatchRank(MatchRecordModel record, int rank) {
        RespMatchRank resp = new RespMatchRank();
        resp.setUid(record.getUid());
        UserModel user = userService.getUserByUid(record.getUid());
        resp.setUser_name(user != null ? user.getUser_name() : ("Player_" + record.getUid()));
        resp.setRank_num(rank);
        resp.setComplete_time(record.getComplete_time());
        return resp;
    }
}
