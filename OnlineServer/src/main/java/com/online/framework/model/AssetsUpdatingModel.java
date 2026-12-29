package com.online.framework.model;

import com.baomidou.mybatisplus.annotation.TableId;
import com.baomidou.mybatisplus.annotation.TableName;
import com.fasterxml.jackson.annotation.JsonProperty;
import lombok.AllArgsConstructor;
import lombok.Data;
import lombok.NoArgsConstructor;
import lombok.ToString;

import javax.persistence.*;

@Entity
@Table(name = ConstModelNameAttribute.ASSETS_UPDATING)
@TableName(ConstModelNameAttribute.ASSETS_UPDATING)
@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class AssetsUpdatingModel {
    @Id
    @TableId
    private int id;
    private long update_time;
    @JsonProperty("is_on")
    private boolean is_on;
    private String url;
}
