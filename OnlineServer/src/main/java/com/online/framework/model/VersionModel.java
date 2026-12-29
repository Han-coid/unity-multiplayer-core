package com.online.framework.model;

import com.baomidou.mybatisplus.annotation.IdType;
import com.baomidou.mybatisplus.annotation.TableId;
import com.baomidou.mybatisplus.annotation.TableName;
import lombok.AllArgsConstructor;
import lombok.Data;
import lombok.NoArgsConstructor;
import lombok.ToString;

import javax.persistence.*;

@Entity
@Table(name = ConstModelNameAttribute.VERSION)
@TableName(ConstModelNameAttribute.VERSION)
@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class VersionModel {
    @Id
    @TableId(type = IdType.AUTO)
    @GeneratedValue(strategy = GenerationType.IDENTITY)
    private int id;
    private String platform;
    private String version;
    private int rule;
    private long update_time;
    private String url;
}
