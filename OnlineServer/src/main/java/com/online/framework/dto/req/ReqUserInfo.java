package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.Min;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqUserInfo {
    @Min(0)
    private int uid;
}
