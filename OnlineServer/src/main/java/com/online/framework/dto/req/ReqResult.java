package com.online.framework.dto.req;

import lombok.*;
import javax.validation.constraints.Min;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqResult {
    @Min(0)
    private int cid;
    private int complete_time;
}
