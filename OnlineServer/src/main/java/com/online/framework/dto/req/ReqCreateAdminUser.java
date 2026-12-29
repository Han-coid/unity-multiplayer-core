package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.NotNull;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqCreateAdminUser {
    @NotNull
    private String user_name;
    private String user_password;
    private String des;
    private String routes;
}
