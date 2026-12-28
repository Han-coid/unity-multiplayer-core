package com.online.framework.dto.resp;

import com.fasterxml.jackson.annotation.JsonProperty;
import lombok.*;

import java.util.ArrayList;
import java.util.List;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespMatchResult {
    private int complete_time;
    @JsonProperty("is_win")
    private boolean is_win;
    @JsonProperty("is_break_record")
    private boolean is_break_record;
    private List<RespMatchRank> rank = new ArrayList<>();
}
