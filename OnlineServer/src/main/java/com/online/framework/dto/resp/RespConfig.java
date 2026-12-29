package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespConfig {
    private int reconnection_timeout = 144;
    private int max_sync_delay = 4000;
    private int match_start_offset = 10;
    private int room_max_num = 4;
}
