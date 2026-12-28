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
@Table(name = ConstModelNameAttribute.USER_LOGIN_RECORD)
@TableName(ConstModelNameAttribute.USER_LOGIN_RECORD)
@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class UserLoginRecordModel {
    @Id
    @TableId(type = IdType.AUTO)
    @GeneratedValue(strategy = GenerationType.IDENTITY)
    private long id;
    private int uid;
    private long login_time;
    private String place;
    private String device;
}
