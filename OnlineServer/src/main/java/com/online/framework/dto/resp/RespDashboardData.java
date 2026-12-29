package com.online.framework.dto.resp;

import lombok.*;
import java.util.List;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespDashboardData {
    private int user_num;
    private int admin_num;
    private int match_session_num;
    private int active_room_num;
    private int match_times;
    private List<RespDataStatistics> login_user_num;
    private List<RespDataStatistics> match_num;
}
