-- H2 内存模式建表脚本（与 data.sql 的 7 张表字段完全一致，供 --spring.profiles.active=memory 使用）

DROP TABLE IF EXISTS admin_users;
CREATE TABLE admin_users (
  uid INT NOT NULL AUTO_INCREMENT,
  user_password VARCHAR(100) NOT NULL,
  user_name VARCHAR(100) NOT NULL,
  des VARCHAR(1000) NOT NULL,
  routes CLOB,
  PRIMARY KEY (uid)
);

DROP TABLE IF EXISTS "user";
CREATE TABLE "user" (
  uid INT NOT NULL AUTO_INCREMENT,
  user_name VARCHAR(100) NOT NULL,
  user_password VARCHAR(40) NOT NULL,
  login_time BIGINT NOT NULL,
  PRIMARY KEY (uid),
  CONSTRAINT uk_user_name UNIQUE (user_name)
);

DROP TABLE IF EXISTS assets_updating;
CREATE TABLE assets_updating (
  id INT NOT NULL,
  update_time BIGINT NOT NULL,
  is_on INT NOT NULL,
  url VARCHAR(1000) NOT NULL,
  PRIMARY KEY (id)
);

DROP TABLE IF EXISTS version;
CREATE TABLE version (
  id INT NOT NULL AUTO_INCREMENT,
  platform VARCHAR(100) NOT NULL,
  version VARCHAR(100) NOT NULL,
  rule INT NOT NULL,
  update_time BIGINT NOT NULL,
  url VARCHAR(1000) NOT NULL,
  PRIMARY KEY (id)
);

DROP TABLE IF EXISTS match_class;
CREATE TABLE match_class (
  cid INT NOT NULL AUTO_INCREMENT,
  scene_id INT NOT NULL DEFAULT 0,
  room_id VARCHAR(40) DEFAULT NULL,
  limit_time INT NOT NULL DEFAULT 120,
  class_name VARCHAR(60) NOT NULL DEFAULT 'Default Session',
  start_time BIGINT NOT NULL,
  enroll_time BIGINT NOT NULL,
  PRIMARY KEY (cid)
);

DROP TABLE IF EXISTS match_record;
CREATE TABLE match_record (
  id BIGINT NOT NULL AUTO_INCREMENT,
  uid INT NOT NULL,
  cid INT NOT NULL,
  complete_time INT NOT NULL,
  record_time BIGINT NOT NULL,
  PRIMARY KEY (id)
);
CREATE INDEX idx_cid_time ON match_record (cid, complete_time);

DROP TABLE IF EXISTS user_login_record;
CREATE TABLE user_login_record (
  id BIGINT NOT NULL AUTO_INCREMENT,
  uid INT NOT NULL,
  login_time BIGINT NOT NULL,
  place VARCHAR(100) DEFAULT NULL,
  device VARCHAR(100) DEFAULT NULL,
  PRIMARY KEY (id)
);
CREATE INDEX idx_login_time ON user_login_record (login_time);
