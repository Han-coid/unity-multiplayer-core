package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespMatchRank {
    private int uid;
    private int rank_num;
    private int complete_time;
    private String user_name;
}
