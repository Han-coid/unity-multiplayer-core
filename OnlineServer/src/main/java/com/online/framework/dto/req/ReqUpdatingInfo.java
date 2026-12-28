package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.NotNull;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqUpdatingInfo {
    @NotNull
    private String version;
    @NotNull
    private String platform;
}
