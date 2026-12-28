CREATE DATABASE IF NOT EXISTS online_framework DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci;
USE online_framework;

-- 1. 后台管理员与动态路由权限表（默认超管 admin / 123456）
DROP TABLE IF EXISTS `admin_users`;
CREATE TABLE `admin_users` (
  uid int unsigned NOT NULL AUTO_INCREMENT,
  user_password varchar(100) NOT NULL,
  user_name varchar(100) NOT NULL,
  des varchar(1000) NOT NULL,
  `routes` text,
  PRIMARY KEY (uid)
) ENGINE=InnoDB AUTO_INCREMENT=11 DEFAULT CHARSET=utf8mb4;

INSERT INTO `admin_users` VALUES
  (1, '123456', 'admin', 'Super Administrator. Full access to all pages.', '[{"redirect":"/permission/role","path":"/permission","component":"Layout","children":[{"path":"role","component":"permission/role","meta":{"title":"Role Permission"},"name":"RolePermission"}],"meta":{"icon":"lock","title":"Permission"},"alwaysShow":true}]'),
  (2, '123456', 'editor', 'Normal Editor. Access to all standard management pages.', '[]'),
  (3, '123456', 'visitor', 'Read-only Visitor.', '[]');

-- 2. 游戏用户表（仅保留 uid、用户名、密码与登录时间）
DROP TABLE IF EXISTS `user`;
CREATE TABLE `user` (
  uid int unsigned NOT NULL AUTO_INCREMENT,
  user_name varchar(100) NOT NULL,
  user_password varchar(40) NOT NULL,
  login_time bigint NOT NULL,
  PRIMARY KEY (uid),
  UNIQUE KEY uk_user_name (user_name)
) ENGINE=InnoDB AUTO_INCREMENT=1001 DEFAULT CHARSET=utf8mb4;

-- 3. Addressables 热更资源开关与地址表
DROP TABLE IF EXISTS `assets_updating`;
CREATE TABLE `assets_updating` (
  id int NOT NULL,
  update_time bigint NOT NULL,
  is_on int NOT NULL,
  url varchar(1000) NOT NULL,
  PRIMARY KEY (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

INSERT INTO `assets_updating` VALUES
  (0, 1700000000, 0, 'http://127.0.0.1:8081/OnlineServer/Addressable');

-- 4. 客户端版本与强更控制表（默认最低版本设为 0.1.0）
DROP TABLE IF EXISTS `version`;
CREATE TABLE `version` (
  id int unsigned NOT NULL AUTO_INCREMENT,
  platform varchar(100) NOT NULL,
  `version` varchar(100) NOT NULL,
  `rule` int NOT NULL,
  update_time bigint NOT NULL,
  url varchar(1000) NOT NULL,
  PRIMARY KEY (id)
) ENGINE=InnoDB AUTO_INCREMENT=10 DEFAULT CHARSET=utf8mb4;

INSERT INTO `version` VALUES
  (1, 'Android', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (2, 'ios', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (3, 'WebGL', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (4, 'PC', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (5, 'Default', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer');

-- 5. 房间对局场次表（由房间开局时动态生成唯一场次 cid）
DROP TABLE IF EXISTS `match_class`;
CREATE TABLE `match_class` (
  cid int unsigned NOT NULL AUTO_INCREMENT,
  scene_id int NOT NULL DEFAULT 0,
  `room_id` varchar(40) DEFAULT NULL,
  limit_time int NOT NULL DEFAULT 120,
  class_name varchar(60) NOT NULL DEFAULT 'Default Session',
  start_time bigint NOT NULL,
  enroll_time bigint NOT NULL,
  PRIMARY KEY (cid)
) ENGINE=InnoDB AUTO_INCREMENT=1 DEFAULT CHARSET=utf8mb4;

-- 6. 对局结算与排行榜记录表
DROP TABLE IF EXISTS `match_record`;
CREATE TABLE `match_record` (
  id bigint unsigned NOT NULL AUTO_INCREMENT,
  uid int NOT NULL,
  cid int NOT NULL,
  complete_time int NOT NULL,
  `record_time` bigint NOT NULL,
  PRIMARY KEY (id),
  KEY idx_cid_time (cid, complete_time)
) ENGINE=InnoDB AUTO_INCREMENT=1 DEFAULT CHARSET=utf8mb4;

-- 7. 用户登录日志与统计表
DROP TABLE IF EXISTS `user_login_record`;
CREATE TABLE `user_login_record` (
  id bigint unsigned NOT NULL AUTO_INCREMENT,
  uid int NOT NULL,
  login_time bigint NOT NULL,
  place varchar(100) DEFAULT NULL,
  device varchar(100) DEFAULT NULL,
  PRIMARY KEY (id),
  KEY idx_login_time (login_time)
) ENGINE=InnoDB AUTO_INCREMENT=1 DEFAULT CHARSET=utf8mb4;
