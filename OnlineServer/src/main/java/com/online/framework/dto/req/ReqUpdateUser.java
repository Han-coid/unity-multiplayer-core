package com.online.framework.dto.req;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqUpdateUser {
    private int uid;
    private String user_name;
    private String user_password;
}
