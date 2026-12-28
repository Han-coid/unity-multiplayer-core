package com.online.framework.dto.resp;

import lombok.*;

@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class RespCommonList {
    private Object items;
    private int total;
}
