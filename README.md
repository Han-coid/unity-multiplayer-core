# OnlineFramework Core

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](./LICENSE)
[![Unity](https://img.shields.io/badge/Unity-2022.3%20LTS-black.svg)](https://unity.com/)
[![Spring Boot](https://img.shields.io/badge/Spring%20Boot-2.7.1-brightgreen.svg)](https://spring.io/projects/spring-boot)
[![Java](https://img.shields.io/badge/Java-17-orange.svg)](https://openjdk.org/)

一套**纯净无 Demo（Headless Core）**的 Unity 全栈多人联机框架底座（**Unity 客户端 + Spring Boot 服务端 + Vue 管理后台**）。  
剥离了全部示例 UI、演示场景与具体玩法资源，专注于提供开箱即用的账号鉴权、跨协议房间匹配、**可插拔局内同步模块**（含千人同屏 AOI 原型）、以及 HybridCLR + Addressables 双热更新链路，方便新项目直接接入自身业务。

> 完整 API 字典、接入步骤、打包实操与上线安全清单请参阅：**[USAGE_GUIDE.md](./USAGE_GUIDE.md)**

---

## 核心特性

- **纯净底座（Headless Core）**：客户端仅保留唯一启动场景 `Bootstrap.unity` 与核心框架代码，零演示 UI/模型污染。
- **WebSocket / KCP 跨协议互通**：客户端可按需切换 WebSocket 或 KCP；服务端房间（`RoomManagerService`）与局内（`MatchRelayService`）均支持 WS 与 KCP 客户端同房/同局互通。
- **可插拔局内同步架构**：客户端 `IMatchSyncSystem` 与服务端 `MatchSyncHandler` 彻底与底层传输解耦，内置 **6 种同步模块**，支持运行时切换与自定义扩展：

| 模式（客户端 / 服务端） | 定时状态 | 操作事件 | 适用场景 |
| --- | :---: | :---: | --- |
| `RelayStateOp` / `RELAY_STATE_OP`（默认） | 10 Hz | 开启 | 竞速、跑酷、轻度 3D 移动原型 |
| `StateSnapshot` / `STATE_SNAPSHOT` | 10 Hz（后入场补发快照） | 抑制 | 自由漫游、展厅、观战 |
| `TurnBased` / `TURN_BASED` | 关闭 | 权威回合状态机（行动权/防重放/30s 超时/历史补发） | 棋牌、卡牌、战棋、低频协作 |
| `AoiNearest` / `AOI_NEAREST` | 20 Hz 紧凑数组合包 | 仅发给可见观察者 | 千人同屏原型（九宫格 20m、进入 25 / 移出 32 迟滞缓冲、30s 僵尸剔除、客户端对象池） |
| `AuthoritativeTick` / `AUTHORITATIVE_TICK` | 20 Hz 服务端权威快照（带 `ack`） | 输入意图 `AuthInput` + 客户端 CSP 预测回滚 | 反外挂竞技对战、射击、动作竞技（防加速/瞬移/穿墙/越界） |
| `Lockstep` / `LOCKSTEP` | 关闭（20 Hz `LockstepFrame` 帧广播） | 整数化输入 `LockstepInput` + 定点数确定性推演 + 追帧/哈希校验 | 格斗、RTS、MOBA、确定性小游戏与录像回放 |

- **断线重连状态恢复闭环**：服务端 `MatchSyncSession` / `RoomManagerService` 绑定 `activeConnKey` 防止旧连接延迟关闭误踢重连玩家；客户端 `MatchNet` 重连后自动清空残留队列与旧实体、补发携带 `sync_mode` 的 `CreatePlayer` 并派发 `MatchReconnectedEvent`，`AOI_NEAREST` 自动重置可见集、`TURN_BASED` 自动单播 `TurnState` 与近期操作历史。

- **千人同屏 AOI 实测基准**：`AOI_NEAREST` 配合 `MatchWebSocket` 有界非阻塞异步发送队列与 `StringBuilder` 直写合包，经配套压测脚本 `tools/aoi_stress_test.py` 实测（1000 并发连接、10 Hz 上报）：**零报错不断流**，平均下行带宽 **~4.5 MB/s（~36 Mbps）**，峰值可见人数稳定控制在 **26（≤ 32）**。
- **配置资产化、工作台与极简异步门面**：支持通过 `OnlineFramework → Create or Select OnlineConfig` 生成 `OnlineConfig.asset` 统一管理多环境地址、端口与默认同步模式；内置 `OnlineFramework → Workbench (开发者工作台)` 提供一键环境体检/修复、服务端连通性探测与可选测试沙盒生成；提供静态异步门面 `OnlineAPI`（基于 `UniTask`），隐藏 QFramework 样板代码，15 行 `async/await` 即可跑通完整联机流程。
- **双热更新与通用基建**：集成 QFramework、Addressables、HybridCLR、多语言（I18N）、音频/震动、新手引导与通用 `MOBASkill` 技能框架代码。

---

## 目录结构与端口

```text
.
├── OnlineClient/                     # Unity 2022.3 LTS 客户端核心底座
│   ├── Assets/Scenes/Bootstrap.unity # 唯一框架启动场景
│   ├── Assets/Scripts/               # 框架核心（Main.asmdef）
│   │   ├── OnlineFramework.cs        # QFramework 架构注册中心
│   │   ├── API/                      # 极简异步联机门面（OnlineAPI.cs）
│   │   ├── Config/                   # 统一配置资产（OnlineConfig.cs）
│   │   ├── Sync/                     # 可插拔局内同步模块（6 种模式：Relay / Snapshot / TurnBased / AOI / Authoritative / Lockstep，共 16 个脚本）
│   │   ├── System/ Model/ Command/ Event/ Query/
│   │   ├── Game/                     # Launch / NetworkController / UIController / PlayerController / MPlayer
│   │   ├── UI/                       # UIPenal 基类、I18NText、Match/MatchNet.cs
│   │   └── Utility/                  # Util / RequestUrl / PrefKeys / PlayerPrefsStorage
│   ├── Assets/HotUpdate/             # HybridCLR 热更程序集源码
│   ├── Assets/AB/                    # Addressables 资源模板
│   └── Assets/Editor/                # 构建与热更菜单工具
├── OnlineServer/                     # Spring Boot 2.7.1 + Java 17 服务端
├── OnlineAdmin/                      # Vue + Element UI 管理后台
├── tools/
│   └── aoi_stress_test.py            # AOI 千人同屏并发压测机器人脚本
├── USAGE_GUIDE.md                    # 完整使用手册 & API 参考
├── THIRD_PARTY_NOTICES.md            # 第三方开源组件许可清单
└── LICENSE                           # MIT License
```

| 端口 | 协议 | 用途 |
| --- | --- | --- |
| `8081` | TCP | HTTP 接口 + WebSocket（上下文路径 `/OnlineServer`） |
| `50001` | UDP | KCP 局内同步通道 |
| `50002` | UDP | KCP 房间信令通道 |
| `9528` | TCP | 后台管理端（开发/Nginx） |

---

## 快速开始

### 1. 服务端（`OnlineServer`）
- **零数据库一键启动（本地开发/快速联调推荐，无需安装 MySQL）**：
  - 环境要求：仅需 **JDK 17**。
  ```bash
  cd OnlineServer
  ./mvnw clean package -DskipTests
  java -jar target/online_server.jar --spring.profiles.active=memory
  ```
  > 内存模式使用内置 H2（MySQL 兼容模式）自动建表并写入基础种子数据，可直接跑通注册/登录、房间匹配、局内同步、结算排行榜与 AOI 压测（重启后数据清空）。
- **MySQL 持久化模式（`dev` / `prod`）**：
  - 在 MySQL 中创建数据库 `online_framework` 并导入 `OnlineServer/src/main/resources/data.sql`。
  - 启动并覆盖账号密码：
  ```bash
  java -jar target/online_server.jar \
    --spring.datasource.username=online_app \
    --spring.datasource.password=123456
  ```

### 2. 管理后台（`OnlineAdmin`）
```bash
cd OnlineAdmin
npm install --legacy-peer-deps
npm run dev
# 访问 http://localhost:9528 （默认管理员账号 admin / 123456，上线前务必修改）
```

### 3. 客户端（`OnlineClient`）
- 使用 **Unity 2022.3.62f2**（或同系列 2022.3 LTS）打开 `OnlineClient/` 目录。
- 在 Unity 菜单点击 **`OnlineFramework → Create or Select OnlineConfig`** 生成 `Assets/Resources/OnlineConfig.asset`（或在 `Assets/Scripts/Utility/Util.cs` 修改默认地址），打开 `Assets/Scenes/Bootstrap.unity` 即可运行。
- 使用 **`OnlineAPI`** 极简异步门面，15 行代码即可跑通登录 → 建房 → 局内同步：

```csharp
await OnlineAPI.WaitForReadyAsync();
var login = await OnlineAPI.LoginAsync("player1", "123456");
if (!login.Success) { Debug.LogError(login.Error); return; }

OnlineAPI.SetSyncMode(MatchSyncMode.TurnBased); // RelayStateOp / StateSnapshot / TurnBased / AoiNearest
var room = await OnlineAPI.CreateRoomAsync("1001");
OnlineAPI.OnMatchStart += info => Debug.Log($"开局 cid={info.cid}");
OnlineAPI.OnTurnStateChanged += e => Debug.Log($"回合#{e.state.turnNo}, 轮到我={e.isMyTurn}");
```

### 4. 运行免 MySQL 单元测试与 AOI 压测机器人
```bash
# 1) 免 MySQL 服务端同步单测（覆盖全部 6 种模式、快速重连、AOI 僵尸剔除、回合状态机、权威反外挂与帧同步追帧/哈希校验共 7 项）
cd OnlineServer
./mvnw test -Dtest=AoiAndRelaySyncTest

# 2) AOI 千人同屏压测机器人
pip install websockets
python tools/aoi_stress_test.py \
  --url ws://127.0.0.1:8081/OnlineServer/websocket/MatchWebSocket \
  --bots 200 --duration 15 --radius 60 --hz 10 --ramp 3
```

---

## 生产上线提醒

本仓库默认配置面向本地/内网快速联调，部署到公网生产环境前请务必完成 [USAGE_GUIDE.md 第八章](./USAGE_GUIDE.md#八架构边界与上线前安全检查清单) 中的安全检查项（包括替换硬编码 `jwtKey` / `jasypt` 密钥、补齐局内通道与后台接口鉴权、升级密码哈希、修改默认后台密码及配置正式数据源/CORS 白名单）。

---

## 文档与合规

- 完整使用手册与 API 参考：[USAGE_GUIDE.md](./USAGE_GUIDE.md)
- 第三方组件许可清单：[THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)
- 开源协议：[LICENSE](./LICENSE)

---

## 开源协议与致谢

本项目基于 **[TastSong/CrazyCar](https://github.com/TastSong/CrazyCar)**（MIT License）进行架构剥离与二次开发，遵循 **MIT License** 开源。

感谢以下优秀开源项目对本框架的支持：
[CrazyCar](https://github.com/TastSong/CrazyCar) · [QFramework](https://github.com/liangxiegame/QFramework) · [HybridCLR](https://github.com/focus-creative-games/hybridclr) · [UniTask](https://github.com/Cysharp/UniTask) · [UnityWebSocket](https://github.com/psygames/UnityWebSocket) · [vue-element-admin](https://github.com/PanJiaChen/vue-element-admin) · [Spring Boot](https://spring.io/projects/spring-boot) · [MyBatis-Plus](https://github.com/baomidou/mybatis-plus) · [Hutool](https://github.com/dromara/hutool)
