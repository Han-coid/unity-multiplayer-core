package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.NotNull;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqUpdateUserPassword {
    @NotNull
    private String password;
}
