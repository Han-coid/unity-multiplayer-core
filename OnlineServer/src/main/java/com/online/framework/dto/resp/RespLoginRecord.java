package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespLoginRecord {
    private String user_name;
    private long login_time;
    private String place;
    private String device;
}
