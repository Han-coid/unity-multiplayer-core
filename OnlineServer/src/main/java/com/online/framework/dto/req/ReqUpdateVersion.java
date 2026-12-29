package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.NotNull;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqUpdateVersion {
    private int id;
    @NotNull
    private String platform;
    @NotNull
    private String version;
    private int rule;
    @NotNull
    private String url;
}
