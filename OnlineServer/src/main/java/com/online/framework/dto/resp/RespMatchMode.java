package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespMatchMode {
    private int cid;
    private String class_name;
    private int scene_id;
    private int limit_time;
}
