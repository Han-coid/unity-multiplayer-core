package com.online.framework.mapper;

import com.baomidou.mybatisplus.core.mapper.BaseMapper;
import com.online.framework.dto.resp.RespDataStatistics;
import com.online.framework.model.MatchRecordModel;
import org.apache.ibatis.annotations.Param;
import org.apache.ibatis.annotations.Select;

import java.util.List;

public interface MatchRecordMapper extends BaseMapper<MatchRecordModel> {
    @Select("SELECT COUNT(*) AS count, MIN(record_time) AS timestamp " +
            "FROM match_record " +
            "WHERE record_time > (UNIX_TIMESTAMP(CAST(SYSDATE() AS DATE)) - 60 * 60 * 24 * #{offsetTime}) " +
            "GROUP BY FROM_UNIXTIME(record_time, '%Y-%m-%d') " +
            "ORDER BY timestamp")
    List<RespDataStatistics> getMatchData(@Param("offsetTime") Integer offsetTime);
}
