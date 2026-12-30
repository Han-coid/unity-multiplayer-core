-- H2 内存模式基础种子数据（与 data.sql 一致）

INSERT INTO admin_users (uid, user_password, user_name, des, routes) VALUES
  (1, '123456', 'admin', 'Super Administrator. Full access to all pages.', '[{"redirect":"/permission/role","path":"/permission","component":"Layout","children":[{"path":"role","component":"permission/role","meta":{"title":"Role Permission"},"name":"RolePermission"}],"meta":{"icon":"lock","title":"Permission"},"alwaysShow":true}]'),
  (2, '123456', 'editor', 'Normal Editor. Access to all standard management pages.', '[]'),
  (3, '123456', 'visitor', 'Read-only Visitor.', '[]');

INSERT INTO assets_updating (id, update_time, is_on, url) VALUES
  (0, 1700000000, 0, 'http://127.0.0.1:8081/OnlineServer/Addressable');

INSERT INTO version (id, platform, version, rule, update_time, url) VALUES
  (1, 'Android', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (2, 'ios', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (3, 'WebGL', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (4, 'PC', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer'),
  (5, 'Default', '0.1.0', 10000, 1700000000, 'http://127.0.0.1:8081/OnlineServer');
