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
@Table(name = ConstModelNameAttribute.ADMIN_USERS)
@TableName(ConstModelNameAttribute.ADMIN_USERS)
@NoArgsConstructor
@AllArgsConstructor
@ToString
@Data
public class AdminUserModel {
    @Id
    @TableId(type = IdType.AUTO)
    @GeneratedValue(strategy = GenerationType.IDENTITY)
    private int uid;
    private String user_name;
    private String user_password;
    private String des;
    private String routes;
}
