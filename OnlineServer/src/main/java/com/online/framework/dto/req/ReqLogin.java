package com.online.framework.dto.req;

import com.fasterxml.jackson.annotation.JsonProperty;
import lombok.*;
import javax.validation.constraints.NotNull;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqLogin {
    @NotNull
    @JsonProperty("UserName")
    private String UserName;
    @NotNull
    @JsonProperty("Password")
    private String Password;
}
