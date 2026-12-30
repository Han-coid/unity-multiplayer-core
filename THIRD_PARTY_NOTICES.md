# Third-Party Notices

本项目（`OnlineFramework Core`）在以下上游开源项目与第三方组件基础上构建和演进。各第三方组件均遵循其各自的开源或授权协议。

---

## 1. 上游基础项目

| 项目 | 作者 / 来源 | 协议 | 说明 |
|---|---|---|---|
| **CrazyCar** | TastSong (`https://github.com/TastSong/CrazyCar`) | MIT License | 本联机框架的原始基础项目 |

---

## 2. 客户端内置插件与框架（`OnlineClient`）

| 组件 | 位置 | 协议 | 说明 |
|---|---|---|---|
| **QFramework** | `Assets/Scripts/QFramework`、`Assets/Plugins/QFramework` | MIT License | 客户端四层架构框架 |
| **HybridCLR** | `Packages` / `HybridCLRData` | MIT License | C# 代码热更新运行时 |
| **UniTask** | `Assets/Plugins/UniTask` | MIT License | Cysharp Unity 异步任务库 |
| **UnityWebSocket** | `Assets/Plugins/UnityWebSocket` | MIT License | 跨平台 WebSocket 客户端 |
| **KcpCSharp** | `Assets/Plugins/KcpCSharp` | MIT License | KCP 协议 C# 客户端实现 |
| **LitJson** | `Assets/Plugins/LitJson` | Public Domain / Unlicense | 轻量 JSON 解析库 |
| **NativeShare** | `Assets/Plugins/NativeShare` | MIT License | 移动端原生分享插件 |
| **DOTween** | `Assets/Plugins/Demigiant` | Demigiant License | 补间动画插件（对外再分发源码前请核对 Demigiant 授权条款） |
| **Customizable Skybox / SkillIndicator** | `Assets/Plugins/Customizable Skybox`、`Assets/Plugins/SkillIndicator` | 第三方资源/Unity Asset Store 协议 | 若对外公开分发仓库，请核查对应美术/插件资源是否允许随仓再分发，否则建议移除 |

---

## 3. 服务端核心依赖（`OnlineServer/pom.xml`）

| 组件 | 协议 | 说明 |
|---|---|---|
| **Spring Boot (2.7.1)** | Apache License 2.0 | 服务端基础框架 |
| **MyBatis-Plus (3.5.3.2)** | Apache License 2.0 | ORM 持久层框架 |
| **Hutool (5.8.25)** | MulanPSL-2.0（木兰宽松许可证第 2 版） | Java 工具库（JWT、JSON 等） |
| **kcp-base (1.6)** | MIT License | 服务端 Netty KCP 实现 |
| **jasypt-spring-boot-starter (3.0.4)** | Apache License 2.0 | 配置文件加解密 |
| **Lombok** | MIT License | 编译期代码生成 |
| **H2 Database (2.1.214)** | MPL 2.0 / EPL 1.0 | 嵌入式内存数据库，用于 `--spring.profiles.active=memory` 无数据库一键启动模式 |
| **mysql-connector-java** | GPLv2 with Universal FOSS Exception | MySQL JDBC 驱动（若对外直接闭源分发包含全部依赖的胖包 `online_server.jar`，请注意 GPLv2 传染性条款，或替换为 LGPL 的 `mariadb-java-client`） |

---

## 4. 管理后台依赖（`OnlineAdmin`）

| 组件 | 位置 / 来源 | 协议 | 说明 |
|---|---|---|---|
| **vue-element-admin** | `OnlineAdmin/LICENSE`（Copyright (c) 2017-present PanJiaChen） | MIT License | 后台管理端基础模板 |
| **Vue.js / Element UI** | `OnlineAdmin/package.json` | MIT License | 前端框架与 UI 组件库 |

---

> 提示：本文件为工程侧开源组件清单汇总；在正式商业发布或对外开源前，建议结合实际分发形式（源码分发 / 仅服务端部署 / 二进制客户端分发）逐项复核非 MIT 依赖（尤其是 `mysql-connector-java`、`DOTween` 及 `Assets/Plugins/` 中的第三方资源）。
