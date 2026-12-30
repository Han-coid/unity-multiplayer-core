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
@Table(name = ConstModelNameAttribute.USER)
@TableName(ConstModelNameAttribute.USER)
@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class UserModel {
    @Id
    @TableId(type = IdType.AUTO)
    @GeneratedValue(strategy = GenerationType.IDENTITY)
    private Integer uid;
    private String user_name;
    private String user_password;
    private long login_time;
}
