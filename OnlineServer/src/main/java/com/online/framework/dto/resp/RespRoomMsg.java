package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespRoomMsg {
    private int msg_type;
    private int uid;
    private String room_id;
    private int code;
    private Object data;
}
