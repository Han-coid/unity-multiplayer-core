package com.online.framework.dto.resp;

import com.fasterxml.jackson.annotation.JsonProperty;
import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespMatchRoomPlayer {
    private int uid;
    private String member_name;
    @JsonProperty("is_house_owner")
    private boolean is_house_owner;

    public boolean getIs_house_owner() {
        return is_house_owner;
    }
}
