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
@Table(name = ConstModelNameAttribute.MATCH_CLASS)
@TableName(ConstModelNameAttribute.MATCH_CLASS)
@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class MatchClassModel {
    @Id
    @TableId(type = IdType.AUTO)
    @GeneratedValue(strategy = GenerationType.IDENTITY)
    private Integer cid;
    private int scene_id;
    private String room_id;
    private int limit_time;
    private String class_name;
    private long start_time;
    private long enroll_time;
}
