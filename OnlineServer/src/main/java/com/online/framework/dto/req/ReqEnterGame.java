package com.online.framework.dto.req;

import com.fasterxml.jackson.annotation.JsonProperty;
import lombok.*;
import javax.validation.constraints.Min;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class ReqEnterGame {
    @Min(0)
    private int cid;
    @JsonProperty("GameType")
    private int GameType;
    @JsonProperty("NetType")
    private int NetType;
}
