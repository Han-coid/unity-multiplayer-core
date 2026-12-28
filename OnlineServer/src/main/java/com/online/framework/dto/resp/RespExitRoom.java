package com.online.framework.dto.resp;

import java.util.List;
import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespExitRoom {
    private int exit_uid;
    private List<RespMatchRoomPlayer> players;
}
