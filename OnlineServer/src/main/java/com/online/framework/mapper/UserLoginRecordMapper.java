package com.online.framework.mapper;

import com.baomidou.mybatisplus.core.mapper.BaseMapper;
import com.online.framework.dto.resp.RespDataStatistics;
import com.online.framework.model.UserLoginRecordModel;
import org.apache.ibatis.annotations.Param;
import org.apache.ibatis.annotations.Select;

import java.util.List;

public interface UserLoginRecordMapper extends BaseMapper<UserLoginRecordModel> {
    @Select("SELECT COUNT(*) AS count, MIN(login_time) AS timestamp " +
            "FROM user_login_record " +
            "WHERE login_time > (UNIX_TIMESTAMP(CAST(SYSDATE() AS DATE)) - 60 * 60 * 24 * #{offsetTime}) " +
            "GROUP BY FROM_UNIXTIME(login_time, '%Y-%m-%d') " +
            "ORDER BY timestamp")
    List<RespDataStatistics> getUserLoginData(@Param("offsetTime") Integer offsetTime);
}
