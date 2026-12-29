package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespUserDetail {
    private String user_name;
    private int uid;
    private String token;
}
