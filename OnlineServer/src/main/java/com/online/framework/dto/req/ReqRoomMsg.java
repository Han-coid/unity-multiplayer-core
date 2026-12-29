package com.online.framework.dto.req;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqRoomMsg {
    private int msg_type;
    private int uid;
    private String token;
    private String room_id;
    private int cid;
    private int scene_id;
    private int limit_time;
}
