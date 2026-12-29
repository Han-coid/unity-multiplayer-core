package com.online.framework.service;

import java.util.ArrayList;
import java.util.List;
import java.util.TimeZone;

import com.online.framework.dto.resp.RespDashboardData;
import com.online.framework.dto.resp.RespDataStatistics;
import com.online.framework.mapper.MatchRecordMapper;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.stereotype.Service;

@Service
public class BackgroundDashboardService {
    @Autowired
    private UserLoginRecordService userLoginRecordService;
    @Autowired
    private MatchRecordMapper matchRecordMapper;
    @Autowired
    private MatchClassService matchClassService;
    @Autowired
    private UserService userService;
    @Autowired
    private BackgroundUserService backgroundUserService;
    @Autowired
    private RoomManagerService roomManagerService;

    private List<RespDataStatistics> getUserLoginData(int offsetTime) {
        return formatData(userLoginRecordService.getUserLoginData(offsetTime), offsetTime);
    }

    private List<RespDataStatistics> getMatchData(int offsetTime) {
        return formatData(matchRecordMapper.getMatchData(offsetTime), offsetTime);
    }

    private List<RespDataStatistics> formatData(List<RespDataStatistics> data, int offsetTime) {
        List<RespDataStatistics> result = new ArrayList<>();
        long current = System.currentTimeMillis() / 1000;
        int oneDay = 60 * 60 * 24;
        long curWeeHours = current - (current + TimeZone.getDefault().getRawOffset() / 1000L) % oneDay;
        for (int i = 0; i < offsetTime; i++) {
            RespDataStatistics temp = new RespDataStatistics();
            temp.setCount(0);
            long dayStart = curWeeHours - (long) oneDay * (offsetTime - i - 1);
            long dayEnd = dayStart + oneDay;
            temp.setTimestamp(dayStart);
            if (data != null) {
                for (RespDataStatistics datum : data) {
                    if (datum.getTimestamp() >= dayStart && datum.getTimestamp() < dayEnd) {
                        temp.setCount(datum.getCount());
                        break;
                    }
                }
            }
            result.add(temp);
        }
        return result;
    }

    private int getMatchTimes(int offsetTime) {
        List<RespDataStatistics> data = matchRecordMapper.getMatchData(offsetTime);
        int total = 0;
        if (data != null) {
            for (RespDataStatistics datum : data) {
                total += datum.getCount();
            }
        }
        return total;
    }

    public RespDashboardData getDashboardData() {
        RespDashboardData dashboardData = new RespDashboardData();
        dashboardData.setUser_num(userService.getUserList().size());
        dashboardData.setAdmin_num(backgroundUserService.getAllUser().size());
        dashboardData.setMatch_session_num(matchClassService.getAllMatchClasses().size());
        dashboardData.setActive_room_num(roomManagerService.getActiveRoomCount());

        int offsetTime = 7;
        dashboardData.setMatch_times(getMatchTimes(offsetTime));
        dashboardData.setLogin_user_num(getUserLoginData(offsetTime));
        dashboardData.setMatch_num(getMatchData(offsetTime));
        return dashboardData;
    }
}
