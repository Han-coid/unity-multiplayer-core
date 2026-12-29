package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.NotNull;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqUpdateRole {
    private int uid;
    private String user_name;
    private String des;
    @NotNull
    private String routes;
}
