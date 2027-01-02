# OnlineFramework Core（纯联机框架无 Demo 版）使用手册 & 完整 API 参考

>**组成**：Unity 2022.3.62f2 客户端（`OnlineClient`）+ Spring Boot 2.7.1 服务端（`OnlineServer`）+ Vue 2 后台（`OnlineAdmin`）
> **网络能力**：HTTP + JWT / WebSocket / KCP 三通道，WebSocket 与 KCP 客户端可同房互通。

---

## 目录

1. [目录结构与端口](#一目录结构与端口)
2. [三端部署速查](#二三端部署速查)
3. [框架完整运行流程](#三框架完整运行流程)
4. [客户端完整 API 参考](#四客户端完整-api-参考)
   - 4.1 架构入口 `OnlineFramework`
   - 4.2 System 层接口
   - 4.3 Model 层接口与数据结构
   - 4.4 Command 层
   - 4.5 Event 层
   - 4.6 MonoBehaviour 核心组件
   - 4.7 Launch 状态机
   - 4.8 工具类、枚举与常量
   - 4.9 网络消息数据结构
5. [服务端 HTTP / 长连接协议参考](#五服务端-http--长连接协议参考)
6. [业务接入步骤（登录 → 房间 → 战斗 → 结算）](#六业务接入步骤登录--房间--战斗--结算)
7. [打包联调实操与常见问题 FAQ](#七打包联调实操与常见问题-faq)
8. [架构边界与上线前安全检查清单](#八架构边界与上线前安全检查清单)

---

## 一、目录结构与端口

```text
.
├── OnlineClient/
│   ├── Assets/Scenes/Bootstrap.unity     # 唯一启动引导场景
│   ├── Assets/Scripts/                   # 框架核心（Main.asmdef）
│   │   ├── OnlineFramework.cs            # QFramework 架构注册中心
│   │   ├── API/                          # 极简异步联机门面（OnlineAPI.cs）
│   │   ├── Config/                       # 统一配置资产（OnlineConfig.cs）
│   │   ├── System/  Model/  Command/  Event/  Query/   # Event/ 含 NetworkReconnectEvents.cs 等
│   │   ├── Sync/                         # 可插拔局内同步模块（6 种模式共 16 个脚本）
│   │   ├── Game/                         # Launch / NetworkController / UIController / PlayerController / MPlayer
│   │   ├── UI/                           # UIPanel/UIPenal 基类、I18NText、Match/MatchNet.cs
│   │   └── Utility/                      # Util / RequestUrl / PrefKeys / PlayerPrefsStorage
│   ├── Assets/HotUpdate/                 # HybridCLR 热更程序集源码
│   ├── Assets/HotUpdateDll/              # HotUpdate.dll.bytes
│   ├── Assets/AB/                        # Addressables 资源（多语言 / 技能模板 / 单机登录配置）
│   └── Assets/Editor/                    # OnlineFrameworkWorkbenchWindow / OnlineConfigMenu / FrameworkSetupBuilder / BuildHelper / ApplicationBuilder
├── OnlineServer/  (target/online_server.jar, data.sql, application-memory.properties / schema-memory.sql / data-memory.sql)
├── OnlineAdmin/   (online-admin-dist.tar.gz)
├── tools/         (aoi_stress_test.py 千人同屏 AOI 压测机器人脚本)
├── LICENSE
├── THIRD_PARTY_NOTICES.md
├── README.md
└── USAGE_GUIDE.md
```

| 端口 | 协议 | 用途 |
|---|---|---|
| `8081` | TCP | HTTP 接口 + WebSocket（上下文路径 `/OnlineServer`） |
| `50001` | UDP | KCP 局内同步通道 |
| `50002` | UDP | KCP 房间信令通道 |
| `9528` | TCP | 后台管理页面（Nginx） |

---

## 二、三端部署速查

1. **数据库（MySQL 持久化模式）**：执行 `OnlineServer/src/main/resources/data.sql`（建 `online_framework` 库，内置后台超管 `admin / 123456`，无演示玩家数据）。若本地未安装 MySQL，可跳过此步，直接用下方 **无数据库内存模式** 启动服务端。
2. **服务端**：需 JDK 17。
   - **无数据库一键内存模式（本地开发/压测推荐）**：`java -jar OnlineServer/target/online_server.jar --spring.profiles.active=memory`（内置 H2 内存库自动执行 `schema-memory.sql` / `data-memory.sql`，零 MySQL 配置即可跑通注册登录、房间匹配、局内同步与结算排行榜，重启后清空）。
   - **MySQL 持久化模式**：`java -jar OnlineServer/target/online_server.jar`；数据库密码通过环境变量 `DB_PASSWORD` 覆盖（默认 `123456`）。改源码后用 `.\mvnw.cmd clean package -DskipTests` 重新打包。
3. **后台**：开发 `npm install --legacy-peer-deps && npm run dev`（`http://localhost:9528`）；生产将 `online-admin-dist.tar.gz` 解压到 Nginx 目录，并把 `/OnlineServer/` 反代到 `127.0.0.1:8081`。
4. **客户端**：Unity 2022.3.62f2 打开 `OnlineClient`，推荐通过菜单 **`OnlineFramework → Create or Select OnlineConfig`** 生成 `Assets/Resources/OnlineConfig.asset` 统一填写多环境地址、KCP 纯 IP 与默认同步模式（未生成时自动回退 `Assets/Scripts/Utility/Util.cs` 默认值），在 `Bootstrap.unity` 的 `NetworkController` 上确认 `Server Type` 与 `Net Type`。

---

## 三、框架完整运行流程

### 3.1 总览图

```mermaid
flowchart TD
    A["Bootstrap.unity 启动"] --> B["Awake: 常驻组件 DontDestroyOnLoad<br/>UIController / NetworkController / CoroutineController / Launch"]
    B --> C["首次访问 OnlineFramework.Interface<br/>注册全部 System / Model / Utility"]
    C --> D["Launch.Start 启动 FSM"]
    D --> E["InitNetworkState<br/>拼装 HttpBaseUrl, 选择 WS/KCP, 请求 v1/AssetsUpdating"]
    E --> F["InitUIState<br/>初始化 UI 6 层容器"]
    F --> G["AssetsUpdateState<br/>加载 HotUpdate.dll / v1/ForcedUpdating / Addressables 增量下载 / 多语言"]
    G -->|需要强更| G1["派发 ForceUpdateRequiredEvent 并停止"]
    G -->|服务端不可达| I
    G -->|成功| H["InitConfigState<br/>请求 v1/Config 写入 IGameModel"]
    H -->|失败| X["ExitGameState<br/>派发 FrameworkInitFailEvent"]
    H --> I["InitGameConfigState<br/>屏幕常亮 / 应用音频设置"]
    I --> J["EnterGameState<br/>派发 FrameworkReadyEvent"]
    J --> K["业务层：显示登录 UI<br/>LoginCommand / RegisterCommand / EnableStandAloneCommand"]
    K --> L["LoginSuccEvent<br/>Token / Uid 写入 Model"]
    L --> M["房间：MatchRoomCreate / MatchRoomJoin<br/>(WS /websocket/MatchRoomWebSocket 或 KCP 50002)"]
    M --> N["MatchRoomCreateOrJoinSuccEvent → MatchRoomStatus<br/>MatchRoomUpdateStatusEvent"]
    N --> O["房主 MatchRoomStart → 全员 MatchRoomStartEvent"]
    O --> P["EnterRoom(v2/Game/EnterGame) → MatchRoomClose → EnterMatchCommand → 加载战斗场景"]
    P --> Q["战斗场景：PlayerController 生成 SelfPlayer<br/>MatchNet 连接局内通道 (WS /websocket/MatchWebSocket 或 KCP 50001)"]
    Q --> R["CreatePlayer 双向注册 → 生成远端 peers"]
    R --> S["运行时双轨同步<br/>PlayerState 每 0.1s 快照 + PlayerOperat 即时操作"]
    S --> T["完赛：EndTime 赋值 → CompleteMatchEvent<br/>PostPlayerCompleteGameMsgCommand + v2/Match/Result"]
    T --> U["ExitGameSceneCommand → DelPlayer 广播 → 切回大厅/Bootstrap"]
```

### 3.2 启动阶段说明

| 顺序 | 执行者 | 动作 |
|---|---|---|
| 1 | `UIController.Awake` | 持久化单例，持有 6 层 UI 挂载点 |
| 2 | `NetworkController.Awake` | 注册 `InitNetworkEvent`，常驻；之后每个 `FixedUpdate` 负责把后台线程收到的消息在主线程分发 |
| 3 | `OnlineFramework.Init` | 注册 System / Model / Utility（见 4.1） |
| 4 | `Launch.Start` | 注册 7 个状态，进入 `InitNetwork` |
| 5 | `InitNetworkState` | 发送 `InitNetworkCommand` → `NetworkController.OnInitNetwork` 设置 `ServerType` / `NetType` / `HttpBaseUrl` / 断线重连；再 `AddressableSystem.SetUpdateInfo` 确定热更地址 |
| 6 | `InitUIState` | `IUISystem.InitUI()`，并把 Canvas 交给 `GuidanceSystem` |
| 7 | `AssetsUpdateState` | `InitDllCommand` 载入热更 DLL → 强更检查 → Addressables 检查/下载 → `FinishDownloadResEvent` → `II18NSystem.InitTranslation()` |
| 8 | `InitConfigState` | `v1/Config` → `IDataParseSystem.ParseConfig` |
| 9 | `InitGameConfigState` | `SaveSettingsCommand`（派发 `ChangeSettingEvent`，音频系统同步开关） |
| 10 | `EnterGameState` | 派发 `FrameworkReadyEvent`，控制权交给业务层 |

### 3.3 网络消息线程模型

```text
[Socket 后台线程] WebSocketSystem / KCPManager 收到文本
      → JsonMapper.ToObject
      → INetworkSystem.RespondAction(json)
         ├─ 局内消息先经 IMatchSyncSystem.HandleMessage(msgType, json)
         │    ├─ 返回 true（已消费/抑制，如 AoiSnapshot 进入 AoiNearestSyncModule 独立队列）
         │    │     → [Unity 主线程] MatchNet.Update → IMatchSyncSystem.Tick 消费并驱动对象池增删改
         │    └─ 返回 false → lock MsgLock 按 msg_type 入默认队列
         └─ 房间消息直接 lock MsgLock 入默认队列
[Unity 主线程] NetworkController.FixedUpdate
      → 锁内一次性排空全部队列到缓冲列表
      → 锁外分发：
         CreatePlayer      → MakeNewPlayerCommand → MakeNewPlayerEvent → PlayerController 生成远端
         PlayerState       → IPlayerManagerSystem.RespondStateAction → MPlayer.AdjustState 插值
         PlayerOperat      → IPlayerManagerSystem.RespondOperatAction → PeerControllerEvent → ExecuteOperateCommand → MPlayer.OnOperate
         DelPlayer         → IPlayerManagerSystem.RemovePlayer
         PlayerCompleteGame→ PeerCompleteMatchEvent
         MatchRoom*        → IMatchRoomSystem.OnCreateMsg / OnJoinMsg / OnExitMsg / OnStartMsg / OnStatusMsg
```

### 3.4 场景跳转、职责规划与热更边界

- `Bootstrap` 中的常驻对象与全部 System/Model 跨场景保留，切场景不会丢失登录态与连接。
- 可用框架 `LoadSceneCommand(SceneID)` / `LoadSceneCommand("场景名")`（同步加载并维护 `IGameModel.SceneLoading / SceneLoaded / LoadingTargetSceneID`），也可直接用 Unity 的 `SceneManager.LoadScene / LoadSceneAsync`。
- 纯框架版未内置带进度条的异步过渡场景（演示版的 `Loading.unity + UISceneLoadingCtrl` 已随演示 UI 移除），需要时自行用 `LoadSceneAsync` 实现。
- 进入战斗场景前：`EnterRoom` → `MatchRoomClose` → `EnterMatchCommand`；离开战斗场景前：`ExitGameSceneCommand`。

**推荐场景职责划分：**

| 场景 | 职责 | 备注 |
|---|---|---|
| `Bootstrap.unity` | 启动初始化、挂载常驻组件、派发 `FrameworkReadyEvent` | 仅放框架引导与常驻管理，不放具体战斗物体 |
| `Lobby`（业务自建） | 登录 / 注册 / 建房 / 加房 / 匹配大厅 | 可用 UI 页面替代独立场景 |
| `Loading`（业务可选） | `SceneManager.LoadSceneAsync` 过渡与进度条 | 纯框架未内置，按需自建 |
| `Battle`（业务自建） | 局内同步、玩家生成与战斗逻辑 | 挂载 `MatchNet` + `PlayerController`，记得加入 `File → Build Settings` |

**代码热更程序集边界：**
- **`Main.asmdef`（`Assets/Scripts/`）**：底层网络、Socket、框架基类、常驻管理器等稳定基础设施（随安装包发版，不常变动）。
- **`HotUpdate.asmdef`（`Assets/HotUpdate/`）**：频繁迭代的业务 UI、活动逻辑、玩法规则（编译为 `HotUpdate.dll.bytes` 随 Addressables 热更下发；入口由 `InitDllCommand` 反射调用 `Hello.Run()`）。

---

## 四、客户端完整 API 参考

> 所有需要访问框架的脚本实现 `IController` 并返回 `OnlineFramework.Interface`：
> ```csharp
> public IArchitecture GetArchitecture() => OnlineFramework.Interface;
> ```
> `IController` 可调用 `GetSystem / GetModel / SendCommand / SendQuery / RegisterEvent`。
> 若需要在非 Command 类中直接 `SendEvent`，类需额外实现 `ICanSendEvent`。
> 提示：部分历史拼写已补齐规范别名（旧名标 `[Obsolete]` 兼容）：`MatchRoomExit`（兼容 `MatchRoomEixt`）、`SaveSettingsCommand`（兼容 `SavaSettingsCommand`）、`UIPanel`（继承 `UIPenal`）、`DestroyPageByLevel`（兼容 `DestoryPageByLevel`）、`Util.SecondToStringWithFormat`（兼容 `SecondToStirngWithFormat`）。其余未更名的历史拼写调用时请保持原名：`UIController.levles`、`LoadImageFormLocal`、`RecodeLoginCommand`、`UILevelType.Alart`。

### 4.1 架构入口 `OnlineFramework`

文件：`Assets/Scripts/OnlineFramework.cs`，继承 `Architecture<OnlineFramework>`。

| 注册类型 | 接口 → 实现 |
|---|---|
| System | `IPlayerManagerSystem → PlayerManagerSystem` |
| System | `IWebSocketSystem → WebSocketSystem` |
| System | `INetworkSystem → NetworkSystem` |
| System | `II18NSystem → I18NSystem` |
| System | `IDataParseSystem → DataParseSystem` |
| System | `ISoundSystem → SoundSystem` |
| System | `IVibrationSystem → VibrationSystem` |
| System | `IKCPSystem → KCPSystem`（WebGL 平台不注册） |
| System | `IAddressableSystem → AddressableSystem` |
| System | `IGuidanceSystem → GuidanceSystem` |
| System | `IMatchRoomSystem → MatchRoomSystem` |
| System | `IMatchSyncSystem → MatchSyncSystem` |
| System | `IUISystem → UIControllerSystem` |
| Model | `IGameModel`、`IUserModel`、`IMatchModel`、`ISettingsModel`、`IRoomMsgModel`、`IInputModel` |
| Utility | `IPlayerPrefsStorage → PlayerPrefsStorage` |

#### 4.1.1 统一配置资产 `OnlineConfig`（`Assets/Scripts/Config/OnlineConfig.cs`）
通过菜单 **`OnlineFramework → Create or Select OnlineConfig`** 创建 `Assets/Resources/OnlineConfig.asset`（或直接拖入 `NetworkController.onlineConfig`），集中管理 `Local / Remote / TestServer` 的 `httpHost / httpPort / contextPath / kcpHostIp / matchKcpPort / roomKcpPort`，以及默认 `ServerType / NetType / SyncMode / sendIntervalSec / reconnectionTimeout / maxSyncDelayMs / standAlone`。未创建资产时 `Util` 与 `NetworkController` 自动回退内置默认值，零破坏兼容。

#### 4.1.2 极简异步门面 `OnlineAPI`（`Assets/Scripts/API/OnlineAPI.cs`）
内部 100% 复用 `OnlineFramework.Interface` 与 `UniTask`，隐藏 `IController` 及成对 `Succ/Fail` 事件样板，统一返回 `OnlineResult` / `OnlineResult<T>`（支持 `CancellationToken` 与超时保护）：

| 分类 | 成员 |
|---|---|
| 状态属性 | `IsReady`、`IsLoggedIn`、`IsConnected`、`CurrentUid`、`CurrentUserName`、`CurrentSyncMode`、`CurrentTurnNo`、`IsMyTurn`、`Peers` |
| 配置与模式 | `ApplyConfig(OnlineConfig)`、`SetNetwork(ServerType, NetType)`、`SetSyncMode(MatchSyncMode)` |
| 异步流程 | `WaitForReadyAsync()`、`RegisterAsync(user, pass)`、`LoginAsync(user, pass)`、`EnterStandAloneAsync()`、`CreateRoomAsync(roomId)`、`JoinRoomAsync(roomId)`、`StartRoomMatchAsync()`、`EnterMatchAsync(cid)` |
| 局内操作 | `ExitRoom()`、`CloseRoomConnection()`、`SendOperate(type, value, payload)`、`SubmitTurnOperate(...)`、`SubmitTurnTransform(pos, rotY, endTurn, tag)`、`SetAuthoritativeInput(ix, iz, buttons)`、`SetLockstepInput(ix, iz, buttons, opCode, payload)`、`ForceReconnect()` |
| 事件桥接 | `OnFrameworkReady`、`OnFrameworkInitFail`、`OnRoomMembersChanged`、`OnRoomExited`、`OnMatchStart`、`OnPeerOperate`、`OnTurnStateChanged`、`OnAuthSnapshotReceived`、`OnLockstepFrameStepped`、`OnBreakLine`、`OnReconnectFailed`、`OnReconnected` |

---

### 4.2 System 层接口

#### 4.2.1 `INetworkSystem`（网络总入口）
文件：`System/NetworkSystem.cs`，同时继承 `ISocketSystem`。

| 成员 | 说明 |
|---|---|
| `ServerType ServerType { get; set; }` | 当前服务器环境（`Local / Remote / TestServer`） |
| `NetType NetType { get; set; }` | 当前长连接协议；赋值时自动切换底层为 `IWebSocketSystem` 或 `IKCPSystem` |
| `string HttpBaseUrl { get; set; }` | HTTP 根地址，如 `http://localhost:8081/OnlineServer/` |
| `UniTask<TaskableAccessResult> Get(string url)` | 无鉴权 GET |
| `UniTask<TaskableAccessResult> Get(string url, string token)` | 携带 JWT 的 GET（Header `Authorization`） |
| `UniTask<TaskableAccessResult> Post(string url, byte[] body = null)` | 无鉴权 POST（JSON） |
| `UniTask<TaskableAccessResult> Post(string url, string token, byte[] body = null)` | 携带 JWT 的 POST |
| `void Connect(string wsURL, string kcpURL, int port)` | 按当前 `NetType` 建立长连接：WS 使用 `HttpBaseUrl` 转 `ws://` 再拼 `wsURL`；KCP 使用 `kcpURL + port` |
| `void Connect(string url, int port = 0)` | 直接用完整地址连接当前 Socket 系统 |
| `void SendMsgToServer(string msg)` | 通过当前长连接发送 JSON 文本 |
| `void CloseConnect()` | 主动关闭当前长连接（不触发重连） |
| `void Reconnect()` | 重新连接 |
| `Action ConnectSuccAction` | 连接成功回调（`MatchRoomSystem` 与 `MatchNet` 均已改为先赋值回调再建连；其中 `MatchNet` 已将回调投递回 Unity 主线程执行，避免后台线程访问 `Transform`/`Rigidbody`） |
| `Action CloseSuccAction` | 连接关闭回调 |
| `Action BreakLineAction` | 异常断线回调（`NetworkController` 已绑定自动重连协程） |
| `bool IsConnected` | 是否已连接 |
| `bool NeedReconnect` | 是否需要重连 |
| `void RespondAction(JsonData recJD)` | 收包入口（Socket 线程调用），局内消息先经 `IMatchSyncSystem.HandleMessage` 处理/抑制，未消费时按 `msg_type` 解析并入队 |
| `object MsgLock` | 队列锁 |
| 10 个消息队列 | 5 个强类型局内队列：`Queue<PlayerCreateMsg> PlayerCreateMsgs`、`Queue<PlayerStateMsg> PlayerStateMsgs`、`Queue<PlayerOperatMsg> PlayerOperatMsgs`、`Queue<PlayerCompleteMsg> PlayerCompleteMsgs`、`Queue<PlayerDelMsg> PlayerDelMsgs`；5 个房间队列均为 `Queue<JsonData>`：`MatchRoomCreateMsgs / MatchRoomJoinMsgs / MatchRoomExitMsgs / MatchRoomStatusMsgs / MatchRoomStartMsgs` |
| `UniTask<bool> EnterRoom(GameType gameType, int cid)` | 调用 `v2/Game/EnterGame` 校验进场，成功后把座位号写入 `IRoomMsgModel.Num`；单机模式直接返回 `true` |
| `UniTask<UserInfo> GetUserInfo(int uid)` | 调用 `v2/UserInfo/GetUser` 查询玩家信息，失败返回 `null` |

#### 4.2.2 `ISocketSystem` / `IWebSocketSystem` / `IKCPSystem`
`IWebSocketSystem` 与 `IKCPSystem` 都只继承 `ISocketSystem`，一般无需直接调用，由 `INetworkSystem` 代理。

| 成员 | 说明 |
|---|---|
| `Connect(string url, int port = 0)` | WS 使用 url；KCP 使用 `Util.GetServerHostIP()` + port + url 作为握手标识 |
| `SendMsgToServer(string msg)` | 发送文本（KCP 未连接时会自动尝试重连） |
| `CloseConnect()` / `Reconnect()` | 关闭 / 重连 |
| `ConnectSuccAction / CloseSuccAction / BreakLineAction` | 回调 |
| `IsConnected / NeedReconnect` | 状态 |

#### 4.2.3 `IMatchRoomSystem`（房间信令）
文件：`System/MatchRoomSystem.cs`。房间号来自 `IMatchModel.RoomId`。

| 方法 | 说明 |
|---|---|
| `void MatchRoomCreate()` | 连接房间通道后发送 `msg_type=3` 建房，本地标记为房主 |
| `void MatchRoomJoin()` | 连接房间通道后发送 `msg_type=4` 加房 |
| `void MatchRoomStatus()` | 发送 `msg_type=5` 拉取成员列表 |
| `void MatchRoomExit()` | 发送 `msg_type=6` 退房（房主退出则房间解散；保留旧名 `MatchRoomEixt()` 标 `[Obsolete]` 向后兼容） |
| `void MatchRoomStart()` | 房主发送 `msg_type=7` 开局，携带 `SelectInfo` 的 `cid / scene_id / limit_time`（无选择时默认 `1 / 0 / 120`） |
| `void MatchRoomClose()` | 关闭房间长连接（进入战斗前调用） |
| `OnCreateMsg / OnJoinMsg / OnStatusMsg / OnExitMsg / OnStartMsg(JsonData)` | 由 `NetworkController` 在主线程调用的回包处理，内部派发对应事件 |

回包错误码：`421` 房间已存在、`422` 房间数上限/房间已满、`423` Token 过期、`404` 房间不存在。

#### 4.2.4 `IPlayerManagerSystem`（局内实体注册表）
文件：`System/PlayerManagerSystem.cs`。

| 成员 | 说明 |
|---|---|
| `MPlayer SelfPlayer { get; set; }` | 本地玩家实体 |
| `Dictionary<int, MPlayer> peers` | 远端玩家实体（key 为 uid） |
| `MPlayer GetPlayerByUid(int uid)` | 按 uid 查找本地或远端实体 |
| `void RespondStateAction(PlayerStateMsg)` | 处理状态快照：自己 → `ConfirmStatus`；远端已存在 → `AdjustState`；不存在 → 查询用户信息后派发 `MakeNewPlayerEvent` |
| `void RespondOperatAction(PlayerOperatMsg)` | 处理远端操作：已存在 → 派发 `PeerControllerEvent`；不存在 → 先补建实体 |
| `void RemovePlayer(int uid)` | 移除并销毁远端实体（不会移除自己） |
| `void ClearPeers()` | 清空并销毁所有远端实体及挂起的用户信息拉取缓存（不移除 `SelfPlayer`，断线重连恢复时由 `MatchNet` 调用） |

#### 4.2.5 `IDataParseSystem`（JSON 解析）
文件：`System/DataParseSystem.cs`。

| 方法 | 说明 |
|---|---|
| `ParseConfig(JsonData)` | 解析 `reconnection_timeout / max_sync_delay / match_start_offset` 到 `IGameModel` |
| `ParseSelfUserInfo(JsonData)` | 解析登录/注册返回，写入 `IUserModel.Name / Uid / IsSuperuser` 与 `IGameModel.Token` |
| `UserInfo ParseUserInfo(JsonData)` | 解析单个玩家信息 |
| `ParseMatchMapData(JsonData)` | 解析对局模式列表到 `IMatchModel.MatchDic`，第一个设为 `SelectInfo` |
| `ParseSelectMatch(JsonData)` | 解析开局场次到 `IMatchModel.SelectInfo`（含 `startTime`） |
| `ParseMatchRank(JsonData)` | 解析排行榜到 `IMatchModel.MatchRankList` |
| `ParsePlayerCreateMsg / ParsePlayerStateMsg / ParsePlayerOperatMsg / ParsePlayerDelMsg / ParsePlayerCompleteMsg` | 局内消息解析 |

#### 4.2.6 `IUISystem`（通用 UI 容器）
文件：`System/UIControllerSystem.cs`，委托给场景中的 `UIController`。

| 方法 | 说明 |
|---|---|
| `UniTask InitUI()` | 初始化层级（启动流程自动调用） |
| `void ShowPage(ShowPageInfo info)` | 异步加载并显示页面（不等待） |
| `UniTask<bool> ShowPageAsync(ShowPageInfo info)` | 可等待的显示页面 |
| `void HidePage(string pageKey)` | 隐藏页面 |
| `void HidePageByLevel(UILevelType level)` | 隐藏整层页面 |
| `void DestroyPageByLevel(UILevelType level)` | 销毁整层页面（保留旧名 `DestoryPageByLevel` 标 `[Obsolete]` 兼容） |

`pageKey` 规则：包含 `/` 或以 `.prefab` 结尾时视为完整 Addressables 地址；否则自动拼成 `Assets/Prefabs/UIPage/{pageKey}.prefab`。页面预制体需加入 Addressables。

#### 4.2.7 `IAddressableSystem`（资源与热更）
文件：`System/AddressableSystem.cs`。

| 方法 | 说明 |
|---|---|
| `SetUpdateInfo(Action finish)` | 请求 `v1/AssetsUpdating`，决定 `AddressableInfo.BaseUrl` 为远端 CDN 或本地 `StreamingAssets` |
| `SetCallBack(Action<long> OnCheckCompleteNeedUpdate = null, Action OnCompleteDownload = null, Action OnCheckCompleteNoUpdate = null, Action<float, float> OnUpdate = null)` | 设置热更检查/下载回调（4 个参数均可选） |
| `GetDownloadAssets()` | 初始化 Addressables 并检查 Catalog 与下载大小 |
| `DownloadAsset()` | 下载全部需要更新的依赖 |
| `UniTask<AsyncOperationHandle<T>> LoadAssetAsync<T>(string path)` | 异步加载资源 |
| `AsyncOperationHandle<T> LoadAsset<T>(string path)` | 同步加载资源（`WaitForCompletion`） |

#### 4.2.8 `II18NSystem`（多语言）
| 成员 | 说明 |
|---|---|
| `UniTask InitTranslation()` | 读取 `Assets/AB/Language/Locales/url.json` 列出的语言文件与国旗图 |
| `string GetText(string key)` | 获取当前语言文本，无此 key 返回空串 |
| `RegisterText(I18NText) / UnregisterText(I18NText)` | `I18NText` 组件自动注册 |
| `string CurrentLang` / `bool InitFinish` | 当前语言 / 是否初始化完成 |
| `Dictionary<string,string> LangMap` / `Dictionary<string,Sprite> FlagsDic` | 语言名 → id / 语言名 → 国旗 |

默认语言 `zh-cn`；语言优先取 `ISettingsModel.Language`。

#### 4.2.9 `ISoundSystem`（音频，基于 QFramework AudioKit）
| 方法 | 说明 |
|---|---|
| `PlaySound(SoundType type)` | 播放 `Assets/Sounds/{type}.wav` |
| `PlayBackgroundMusic()` | 播放 `BackgroundMusic.wav` |
| `StopAllSound()` | 停止全部音效 |
| `SetSound(bool isOn)` / `SetBackgroundMusic(bool isOn)` | 开关音效 / 音乐（收到 `ChangeSettingEvent` 时自动按设置同步） |

#### 4.2.10 `IVibrationSystem`
| 方法 | 说明 |
|---|---|
| `Haptic()` | 移动端真机且 `ISettingsModel.IsOnVibration` 为真时震动 |

#### 4.2.11 `IGuidanceSystem`（新手引导遮罩）
| 成员 | 说明 |
|---|---|
| `Canvas UIControllerCanvas` | UI 容器 Canvas（启动时自动赋值） |
| `Canvas TestCanvas` | 自定义测试 Canvas |
| `Canvas GetTargetCanvas(GuidanceCanvasType)` | 供 `GuidanceController` 获取目标 Canvas |

#### 4.2.12 技能框架 `MOBASkill`（MonoBehaviour 组件，非 System）
位于 `System/SkillSystem/`。技能配置 `Assets/AB/Skill/SkillData.json`（默认空数组）。

| 类型 | 说明 |
|---|---|
| `CharacterSkillManager` | 读取 SkillData.json 并加载技能 Prefab/图标；`PrepareSkill(id)` 校验冷却，`GenerateSkill(data)` 生成技能，`SkillLevelUp(id)` |
| `CharacterSkillSystem` | `OnSkillChoose(index)` 选择技能（有指示器则打开，否则直接释放）、`AttackUseSkill(id)`、`ReleaseSkill(id)`、`OpenSkillIndicator / CloseSkillIndicator` |
| `SkillData` | 技能参数：`skillId / name / skillCd / costMp / attackDistance / attackAngle / attackTargetTags / impactType / attackNum / durationTime / attackInterval / prefabName / animationName / selectorType / skillIndicator / skillIconName / disappearType` |
| `SkillDeployer` 及子类 | `Melee / Remote / Move / Point` 释放器，挂在技能 Prefab 上 |
| `IAttackSelector` / `SectorAttackSelector` | 目标选择器 |
| `IImpactEffect` 及实现 | `CostMpImpact / DamageImpact / MoveImpact / BlowFlyImpact` |
| `ISkillCharacter` | 角色需实现：`float Mp { get; set; }`、`void BeHit(float damage, bool isCrit)` |

#### 4.2.13 `IMatchSyncSystem`（可插拔局内同步模块）
文件：`Assets/Scripts/Sync/`（`MatchSyncSystem.cs`、`MatchSyncModuleBase.cs` 等）。将局内同步策略与底层 WebSocket / KCP 传输及房间系统解耦，不同 Demo 可按需切换或扩展同步模块。

| 成员 | 说明 |
|---|---|
| `MatchSyncMode ActiveMode { get; }` | 当前激活的同步模式（默认 `RelayStateOp`） |
| `IMatchSyncModule ActiveModule { get; }` | 当前激活的同步模块实例 |
| `void RegisterModule(IMatchSyncModule module)` | 注册自定义同步模块（覆盖同 `Mode` 实现） |
| `void SetMode(MatchSyncMode mode)` | 切换同步模式（同步中切换会自动 `OnStop` 旧模块并 `OnStart` 新模块） |
| `void StartSync(int cid)` / `StopSync()` / `Tick(float deltaTime)` | 由 `MatchNet` 驱动局内同步生命周期 |
| `void OnOperateSubmitted(ControllerType, int value, string payload)` | 由 `ExecuteOperateCommand` 调用，决定是否/如何上行操作 |
| `bool HandleMessage(MsgType msgType, JsonData rawMsg)` | 由 `NetworkSystem.RespondAction` 调用；返回 `true` 表示已消费或抑制，不再入默认队列 |

内置 6 个同步模块：

| 模式（`MatchSyncMode`） | 实现类 | 服务端策略 | 定时 `PlayerState` | `PlayerOperat` / 输入流 | 适用场景 |
|---|---|---|:-:|:-:|---|
| `RelayStateOp`（默认） | `RelayStateOpSyncModule` | `RelayStateOpSyncHandler` | 开启（10 Hz） | 开启 | 竞速、跑酷、Cube 移动原型 |
| `StateSnapshot` | `StateSnapshotSyncModule` | `StateSnapshotSyncHandler` | 开启（并向后入场者补发最新快照） | 抑制 | 自由漫游、展厅、观战 |
| `TurnBased` | `TurnBasedSyncModule` | `TurnBasedSyncHandler` | 关闭 | 权威回合状态机（行动权校验 / 防重放 / 30s 超时跳回合 / 离场顺延 / 重连历史补发） | 棋牌、卡牌、战棋、低频协作 |
| `AoiNearest` | `AoiNearestSyncModule` | `AoiNearestSyncHandler` | 开启（默认 20 Hz） | 开启（仅转发给当前可见观察者） | 千人同屏原型（九宫格 20m，最近 25 人 / 移出缓冲 32 人，内置 `[AoiPeerPool]` 对象池，统一复用 `PlayerController.CreatePlayerInstance`） |
| `AuthoritativeTick` | `AuthoritativeTickSyncModule` | `AuthoritativeTickSyncHandler` | 关闭（服务端下发 20 Hz `AuthSnapshot`） | 上行 `AuthInput`（`msg_type=15`）+ 客户端 CSP 预测回滚 & 远端 100ms 快照插值 | 强反外挂实时竞技（防加速/瞬移/穿墙/越界） |
| `Lockstep` | `LockstepSyncModule` | `LockstepSyncHandler` | 关闭（服务端 20 Hz 广播 `LockstepFrame`） | 上行定点整数 `LockstepInput`（`msg_type=12`）+ 客户端定点数确定性推演 / 快进追帧 / 哈希校验 | 格斗、RTS、MOBA、确定性小游戏、录像回放 |

`LockstepSyncModule` 核心用法：
- 内置跨平台确定性定点数 `FixedInt`（`Scale = 1000`）、`FixedVec2`、`DeterministicRng`（`XorShift32`）与 `ILockstepSimulation` 接口（默认实现 `DefaultLockstepSimulation`）；
- 业务可调用 `SetSimulation(customSim)` 注入自定义确定性战斗逻辑，每帧通过 `SetMoveInput`（或 `OnlineAPI.SetLockstepInput`）提交输入；重连或丢帧时自动触发 `LockstepCatchupReq`（`msg_type=14`）分批快进追帧，每 20 帧上报 `ComputeStateHash()` 供服务端检测 Desync。

`AuthoritativeTickSyncModule` 核心用法：
- 业务每帧调用 `SetMoveInput(ix, iz, buttons)`（或 `OnlineAPI.SetAuthoritativeInput`）上报操作意图，不直接改本地坐标；
- 支持 `AddObstacle(minX, minZ, maxX, maxZ)` 对齐服务端静态 AABB 阻挡盒，并暴露 `ServerTick / LastAckSeq / SelfHp / ReconciliationCount / LastReconcileError` 与 `AuthSnapshotReceivedEvent`。

`TurnBasedSyncModule` 额外提供回合状态与位姿提交能力：
- 只读状态：`CurrentTurnNo`、`ActiveUid`、`IsMyTurn`、`RemainSeconds`、`LastReason`、`LatestTurnState`（收到 `msg_type = 11` 后主线程派发 `TurnStateChangedEvent`，并自动将 `SelfPlayer.isLockSpeed` 设为 `!IsMyTurn` 以锁定非己方回合移动）。
- 操作提交：`SubmitTurnOperate(type, value, payload, endTurn)`（自动前置拦截非本回合操作并附带 `turn_no` / 单调递增 `seq` / `end_turn`）；`SubmitTurnTransformOperate(pos, rotY, endTurn, tag)` 与 `TryParseTurnTransformPayload(payload, out pos, out rotY)` 用于战棋/回合制在动作或结束回合时精准同步最终位姿。

使用示例：
```csharp
// 客户端切换模式（与 SetMode 等价，内部已绑定监听）
this.GetModel<IGameModel>().SyncMode.Value = MatchSyncMode.TurnBased;

// 注册自定义模块
this.GetSystem<IMatchSyncSystem>().RegisterModule(new MyCustomSyncModule());
```

---

### 4.3 Model 层接口与数据结构

#### `IGameModel`
| 属性 | 类型 | 默认 | 说明 |
|---|---|---|---|
| `SceneLoaded` | `BindableProperty<bool>` | false | 场景是否已加载 |
| `SceneLoading` | `BindableProperty<bool>` | false | 是否正在加载场景 |
| `LoadingTargetSceneID` | `BindableProperty<SceneID>` | — | 目标场景 ID |
| `Token` | `BindableProperty<string>` | — | JWT |
| `CurGameType` | `GameType` | `Match` | 当前玩法类型 |
| `SendMsgOffTime` | `BindableProperty<float>` | 0.1 | 状态快照发送间隔（秒） |
| `ReconnectionTimeout` | `BindableProperty<int>` | 144 | 断线重连最大次数 |
| `StandAlone` | `BindableProperty<bool>` | false | 是否单机模式 |
| `MaxSyncDelay` | `BindableProperty<int>` | 4000 | 远端超时剔除阈值（ms） |
| `MatchStartGameTime` | `BindableProperty<int>` | 16 | 开局偏移参数 |
| `SyncMode` | `BindableProperty<MatchSyncMode>` | `RelayStateOp` | 局内同步模式，变更时自动通知 `IMatchSyncSystem.SetMode` |

#### `IUserModel`
> 下列属性均为 `BindableProperty<T>`，业务代码读写需使用 `.Value`。

| 成员 | 类型 | 说明 |
|---|---|---|
| `Name / Password` | `BindableProperty<string>` | 账号 / 密码（勾选记住密码时自动存 `PlayerPrefs`；`LoginCommand` 已先写 `RememberPassword` 再写账号密码） |
| `Uid` | `BindableProperty<int>` | 玩家 ID |
| `IsSuperuser` | `BindableProperty<bool>` | 是否超级用户（变化时派发 `SuperuserChangedEvent`） |
| `RememberPassword` | `BindableProperty<int>` | 1 记住 / 0 不记住 |
| `IsCompleteGuidance` | `BindableProperty<bool>` | 是否完成新手引导 |
| `GetUserInfo() / SetUserInfoPart(UserInfo)` | 方法 | 读取/写入用户信息 |

`UserInfo`：`string name; int uid; bool isSuperuser;`

#### `IMatchModel`
| 成员 | 类型 | 说明 |
|---|---|---|
| `MatchDic` | `Dictionary<int, MatchInfo>` | 可选对局模式 |
| `SelectInfo` | `BindableProperty<MatchInfo>` | 当前场次（开局后包含服务端 `cid` 与 `startTime`；赋值时自动同步 `StartTime.Value`） |
| `MatchRankList` | `List<MatchRankInfo>` | 排行榜 |
| `IsComplete / IsArriveLimitTime` | `BindableProperty<bool>` | 是否完赛 / 是否到达限时；给 `EndTime.Value` 赋值（秒级时间戳）会置 `IsComplete=true` 并派发 `CompleteMatchEvent`；`IsArriveLimitTime.Value=true` 也会派发该事件 |
| `CompleteTime` | `BindableProperty<int>` | 完赛用时（秒） |
| `StartTime / EndTime` | `BindableProperty<long>` | 开始 / 结束时间（秒级时间戳） |
| `IsStartGame / IsEndGame / InGame` | `bool` | 是否已到开局时间 / 是否已结束 / 是否进行中 |
| `RoomId` | `BindableProperty<string>` | 房间号 |
| `MemberInfoDic` | `Dictionary<int, MatchRoomMemberInfo>` | 房间成员 |
| `IsHouseOwner` | `bool` | 是否房主 |
| `GetCompleteTime()` | `int` | 完赛用时（秒）；依赖 `IsComplete.Value && SelectInfo.Value != null`，以 `EndTime - SelectInfo.Value.startTime` 计算（仅改 `StartTime` 不更新 `SelectInfo` 会返回 `-1`） |
| `CleanData()` | `void` | 重置完赛与限时标记 |

数据结构：
- `MatchInfo`：`name, cid, sceneId, limitTime, startTime, enrollTime`
- `MatchRankInfo`：`name, uid, rank, completeTime`
- `MatchRoomMemberInfo`：`memberName, isHouseOwner, uid, index`（index 为座位序号）

#### `IRoomMsgModel`
| 成员 | 说明 |
|---|---|
| `int Num` | 本局座位号，可用于分配出生点 |

#### `ISettingsModel`
| 成员 | 说明 |
|---|---|
| `Language / IsOnMusic / IsOnSound / IsOnVibration` | 本地设置 |
| `SaveSystemInfo(SystemSettingsInfo)` / `DelFile()` | 保存 / 删除 `settings.stf` |

#### `IInputModel`
| 成员 | 说明 |
|---|---|
| `IsUseKeyboard` | 键盘输入开关（持久化，供业务输入脚本使用） |

---

### 4.4 Command 层

| Command | 构造参数 | 作用 | 结果事件 |
|---|---|---|---|
| `InitNetworkCommand` | — | 派发 `InitNetworkEvent`，初始化网络配置 | `InitNetworkEvent` |
| `InitDllCommand` | — | 加载 Addressables `HotUpdate` 并调用 `Hello.Run()` | — |
| `FinishDownloadResCommand` | `bool isFinish` | 通知热更结束 | `FinishDownloadResEvent` |
| `SaveSettingsCommand` | — | 应用设置（旧名 `SavaSettingsCommand` 标 `[Obsolete]` 兼容） | `ChangeSettingEvent` |
| `LoginCommand` | `string userName, string password, bool isRemember = false` | 密码 MD5 后调用 `v1/Login`，成功写入 Model 并上报登录记录 | `LoginSuccEvent` / `LoginFailEvent` |
| `RegisterCommand` | `string userName, string password` | 调用 `v1/Register` | `RegisterSuccEvent` / `RegisterFailEvent` |
| `ChangePasswordCommand` | `string password` | 调用 `v2/UserInfo/ModifyPassword` | `ChangePasswordResultEvent` |
| `RecodeLoginCommand` | — | 获取地域后调用 `v2/UserInfo/recodeLogin`（登录/注册成功自动执行） | — |
| `EnableStandAloneCommand` | — | 单机模式，读取 `Assets/AB/StandAlone/Login.json` 作为登录信息 | `LoginSuccEvent` |
| `EnterMatchCommand` | `MatchInfo info, bool autoLoadScene = false, SceneID targetScene = SceneID.Game` | 校验场次未过期 → `CleanData` → 写入 `SelectInfo` → `CurGameType=Match`，可选自动加载场景 | — |
| `LoadSceneCommand` | `SceneID id` 或 `string sceneName` | 同步加载场景并维护场景状态 | — |
| `ExitGameSceneCommand` | — | 联机时发送 `DelPlayer`，派发 `ExitGameSceneEvent`，清空 `peers` 与 `SelfPlayer`（不切场景） | `ExitGameSceneEvent` |
| `ExecuteOperateCommand` | `int uid, ControllerType type, int value, string payload = ""` | 本地玩家且联机时经 `IMatchSyncSystem.OnOperateSubmitted` 上行；并调用目标实体 `MPlayer.OnOperate` | — |
| `MakeNewPlayerCommand` | `PlayerCreateMsg msg` | 派发 `MakeNewPlayerEvent` | `MakeNewPlayerEvent` |
| `PostCreatePlayerMsgCommand` | — | 发送 `CreatePlayer`（位置/旋转/速度/昵称，并自动携带当前 `IMatchSyncSystem.ActiveMode` 对应的 `sync_mode`） | — |
| `PostPlayerStateMsgCommand` | — | 发送 `PlayerState` 快照 | — |
| `PostPlayerOperatMsgCommand` | `ControllerType type, int value, string payload = "", int? turnNo = null, long? seq = null, bool? endTurn = null` | 发送 `PlayerOperat`（`TurnBased` 模式下自动附带 `turn_no / seq / end_turn`） | — |
| `PostDelPlayerMsgCommand` | — | 发送 `DelPlayer` | — |
| `PostPlayerCompleteGameMsgCommand` | — | 发送 `PlayerCompleteGame`（单机模式不发送） | — |

Query：`UserInfoQuery` → 返回当前登录玩家的 `UserInfo`（`this.SendQuery(new UserInfoQuery())`）。

---

### 4.5 Event 层

| 事件 | 字段 | 触发时机 |
|---|---|---|
| `FrameworkReadyEvent` | — | 启动流程完成 |
| `FrameworkInitFailEvent` | `string reason` | 初始化失败 |
| `ForceUpdateRequiredEvent` | `string downloadUrl` | 版本过低需强更 |
| `InitNetworkEvent` | — | 网络配置初始化 |
| `FinishDownloadResEvent` | `bool isFinish` | 热更结束 |
| `ChangeSettingEvent` | — | 设置变化 |
| `SuperuserChangedEvent` | `bool IsSuperuser` | 超级用户状态变化 |
| `LoginSuccEvent` | — | 登录成功（含单机登录） |
| `LoginFailEvent` | `long code, string message` | 登录失败（423 密码错误 / 404 未注册） |
| `RegisterSuccEvent` | — | 注册成功 |
| `RegisterFailEvent` | `long code, string message` | 注册失败（423 已注册 / 425 格式错误） |
| `ChangePasswordResultEvent` | `bool success, long code, string message` | 修改密码结果 |
| `MatchRoomCreateOrJoinSuccEvent` | — | 建房/加房成功 |
| `MatchRoomCreateOrJoinFailEvent` | `int code, string reason` | 建房/加房失败 |
| `MatchRoomUpdateStatusEvent` | — | 成员列表更新（读 `IMatchModel.MemberInfoDic`） |
| `MatchRoomExitEvent` | `int code, string reason` | 自己退房 / 房主解散 / 房间不存在 |
| `MatchRoomStartEvent` | — | 房主开局，全员收到（读 `IMatchModel.SelectInfo`） |
| `MakeNewPlayerEvent` | `PlayerCreateMsg playerCreateMsg` | 需要生成远端玩家 |
| `PeerControllerEvent` | `PlayerOperatMsg playerOperatMsg` | 收到远端操作 |
| `PeerCompleteMatchEvent` | `PlayerCompleteMsg playerCompleteMsg` | 远端玩家完赛 |
| `CompleteMatchEvent` | — | 本地完赛或到达限时 |
| `ExitGameSceneEvent` | — | 退出对局（`MatchNet` 监听后停止发送快照） |
| `NetworkBreakLineEvent` | — | `NetworkController` 检测到异常断线并启动重连协程时触发（位于 `Event/NetworkReconnectEvents.cs`） |
| `NetworkReconnectFailedEvent` | — | `NetworkController` 重连次数耗尽仍未连上时触发 |
| `MatchReconnectedEvent` | `int cid, MatchSyncMode syncMode` | `MatchNet` 断线重连并完成状态恢复（清旧实体、重发 `CreatePlayer`、重启同步）后触发 |
| `TurnStateChangedEvent` | `TurnStateMsg state, bool isMyTurn` | `TurnBased` 模式收到服务端 `TurnState`（`msg_type = 11`）并在主线程更新回合状态后触发（位于 `Sync/TurnStateMsg.cs`） |
| `AuthSnapshotReceivedEvent` | `AuthSnapshotMsg snapshot, int reconciliationCount, float lastReconcileError` | `AuthoritativeTick` 模式收到服务端权威快照（`msg_type = 16`）并完成本地 CSP 纠偏后触发（位于 `Sync/AuthSnapshotMsg.cs`） |
| `LockstepFrameSteppedEvent` | `int frameId, int stateHash, bool isCatchingUp` | `Lockstep` 模式推进确定性逻辑帧后触发（位于 `Sync/LockstepMessages.cs`） |

---

### 4.6 MonoBehaviour 核心组件（含内置可挂载脚本对照总表）

#### 4.6.0 内置可挂载脚本对照总表

| 分类 | 类名 | 源码路径（相对 `Assets/Scripts/`） | 挂载场景 / 对象 | 是否必挂 | 核心功能 |
|---|---|---|---|---|---|
| 启动与常驻 | `Launch` | `Game/Launch/Launch.cs` | `Bootstrap.unity` 独立空物体 | **必挂** | 启动初始化状态机 `FSM<LaunchStates>`，串联网络/UI/热更/配置初始化并在完成后派发 `FrameworkReadyEvent`（常驻 `DontDestroyOnLoad`） |
| 启动与常驻 | `NetworkController` | `Game/NetworkController.cs` | `Bootstrap.unity` 独立空物体 | **必挂** | 配置 `ServerType`/`NetType`、绑定断线重连协程，并在每个 `FixedUpdate` 将 Socket 线程消息批量排空至主线程分发（常驻 `DontDestroyOnLoad`） |
| 启动与常驻 | `CoroutineController` | `Game/CoroutineController.cs` | `Bootstrap.unity` 独立空物体 | **必挂** | 全局协程宿主单例，供非 `MonoBehaviour` 的 `System` / `Command` / `Util` 启动协程 |
| 启动与常驻 | `UIController` | `Game/UIController.cs` | `Bootstrap.unity` `UIManager` Canvas | 可选（用 `IUISystem` 时必挂） | 持久化分层 UI 容器单例，按 `pageKey` 动态加载 Addressables 页面至 6 个 `UILevelType` 层级 |
| 局内联机 | `MatchNet` | `UI/Match/MatchNet.cs` | 战斗场景空物体 | 联机战斗必挂 | 联机模式下连接局内 WS/KCP（`50001`），发送 `CreatePlayer`，并委托 `IMatchSyncSystem` 驱动 `StartSync / Tick / StopSync`；销毁时断开连接 |
| 局内联机 | `PlayerController` | `Game/PlayerController.cs` | 战斗场景空物体 | 推荐挂载 | 角色生成器：生成本地 `SelfPlayer`、监听 `MakeNewPlayerEvent` 生成远端 `peers`、监听 `PeerControllerEvent` 转发 `ExecuteOperateCommand` |
| 局内联机 | `MPlayer` | `Game/MPlayer.cs` | 玩家 Prefab 根节点（或由业务子类继承） | 角色实体基类 | 同步实体基类：远端位置/旋转/速度平滑插值（`AdjustState`）、超时剔除（`MaxSyncDelay`）、接收 `OnOperate`/`OnCustomOperate`（本地移动需子类实现） |
| UI 与调试 | `UIPenal` | `UI/UIPenal.cs` | 自定义 UI 页面 Prefab（需继承） | 抽象基类 | 受 `UIController` 管理的页面基类，提供 `InitData(object data)` 接收打开页面时传入的数据 |
| UI 与调试 | `I18NText` | `UI/I18N/I18NText.cs` | 挂载 `UnityEngine.UI.Text` 的物体 | 可选 | 根据 Inspector 填写的 `key` 自动从 `II18NSystem` 获取并刷新当前语言文本 |
| UI 与调试 | `GameHelper` | `Game/GameHelper.cs` | 任意常驻空物体 | 可选（调试） | 运行时日志控制台（按 `` ` `` 键开关，支持日志过滤、折叠与导出） |
| 新手引导 | `GuidanceController` | `Game/Guidance/GuidanceController.cs` | 引导遮罩 UI 物体（需配合 `Image` 材质） | 可选 | 多步骤引导流程总控，根据 `GuidanceInfo[]` 在目标 UI 上驱动矩形/圆形遮罩收缩动画与引导文本 |
| 新手引导 | `GuidanceEventPenetrate` | `Game/Guidance/GuidanceEventPenetrate.cs` | 与 `GuidanceController`/`RectGuidanceController` 同物体 | 引导遮罩必挂 | 引导点击穿透：仅允许点击当前高亮目标区域，并通过 `Psss`（源码真实拼写）向下透传点击事件 |
| 新手引导 | `CircleGuidanceController` | `Game/Guidance/CircleGuidanceController.cs` | 独立圆形遮罩 Image 物体 | 可选 | 单独使用的圆形镂空引导遮罩（Awake 时查找名为 `Canvas` 的画布并高亮 `Target`） |
| 新手引导 | `RectGuidanceController` | `Game/Guidance/RectGuidanceController.cs` | 独立矩形遮罩 Image 物体 | 可选 | 单独使用的矩形镂空引导遮罩（依赖 `GuidanceEventPenetrate`，Awake 时查找名为 `Canvas` 的画布并高亮 `Target[]`） |
| 技能系统 | `CharacterSkillManager` | `System/SkillSystem/Commen/CharacterSkillManager.cs` | 角色 Prefab 根节点 | 用技能系统必挂 | 读取 `Assets/AB/Skill/SkillData.json`，加载技能 Prefab/图标，负责冷却计时、生成技能与升级 |
| 技能系统 | `CharacterSkillSystem` | `System/SkillSystem/Commen/CharacterSkillSystem.cs` | 角色 Prefab 根节点（依赖 `CharacterSkillManager`） | 用技能系统必挂 | 技能释放封装：管理技能选择、指示器开关（依赖 `SplatManager`）、动作触发与释放（默认监听 `Q` 选技能、鼠标左键释放） |
| 技能系统 | `SkillDeployer` | `System/SkillSystem/Deployer/SkillDeployer.cs` | 技能特效 Prefab（需使用下方子类） | 抽象基类 | 技能释放器基类，负责根据 `SkillData` 创建目标选择器与效果器并执行释放 |
| 技能系统 | `MeleeSkillDeployer` | `System/SkillSystem/Deployer/MeleeSkillDeployer.cs` | 近战技能特效 Prefab | 按技能类型选用 | 近战范围技能释放器 |
| 技能系统 | `MoveSkillDeployer` | `System/SkillSystem/Deployer/MoveSkillDeployer.cs` | 位移技能特效 Prefab | 按技能类型选用 | 自身位移类技能释放器 |
| 技能系统 | `PointSkillDeployer` | `System/SkillSystem/Deployer/PointSkillDeployer.cs` | 定点范围技能特效 Prefab | 按技能类型选用 | 基于指示器位置的定点技能释放器 |
| 技能系统 | `RemoteSkillDeployer` | `System/SkillSystem/Deployer/RemoteSkillDeployer.cs` | 远程投射技能特效 Prefab | 按技能类型选用 | 远程弹道/飞行类技能释放器 |

> 说明：`QFramework/QFramework.cs` 中的 `UnRegisterOnDestroyTrigger` 为框架在调用 `UnRegisterWhenGameObjectDestroyed` 时自动挂载的内部组件，无需手动挂载。

---

#### `Launch`（Bootstrap 场景）
启动状态机，见 4.7。`FSM<LaunchStates> FSM` 为公开字段。

#### `NetworkController`（Bootstrap 场景，常驻）
| Inspector 字段 | 说明 |
|---|---|
| `OnlineConfig onlineConfig` | 可选统一配置资产（留空时自动尝试加载 `Resources/OnlineConfig.asset`） |
| `bool applyConfigDefaults` | 存在 `OnlineConfig` 时是否自动应用其默认环境、协议、同步模式与重连参数（默认 `true`） |
| `ServerType serverType` | 服务器环境 |
| `NetType netType` | `WebSocket` / `KCP`（WebGL 只能 WebSocket） |
| `string host` | 运行时显示当前 HttpBaseUrl |

职责：初始化网络、断线自动重连（最多 `ReconnectionTimeout` 次，间隔 1 秒，具备 `_isReconnecting` 防重入保护，触发时派发 `NetworkBreakLineEvent`，耗尽时派发 `NetworkReconnectFailedEvent`）、每个 `FixedUpdate` 主线程批量分发消息。

#### `UIController`（Bootstrap 场景 UIManager，常驻单例）
| 成员 | 说明 |
|---|---|
| `Transform[] levles` | 与 `UILevelType` 顺序对应的 6 个层级节点 |
| `InitUI / ShowPage / ShowPageAsync / HidePage / HidePageByLevel / DestroyPageByLevel` | 同 `IUISystem`（保留旧名 `DestoryPageByLevel` 兼容） |

#### `UIPanel` / `UIPenal`（UI 页面基类）
| 成员 | 说明 |
|---|---|
| `abstract void InitData(object data)` | `ShowPageInfo.data` 不为空时调用，用于传参 |

#### `I18NText`
挂在 `UnityEngine.UI.Text` 上，填写 `key` 自动显示当前语言文本。

#### `CoroutineController`
`MonoSingleton`，供非 MonoBehaviour 代码通过 `CoroutineController.Instance.StartCoroutine` 启动协程。

#### `MatchNet`（战斗场景）
| 行为 | 说明 |
|---|---|
| `Start` | 联机模式下先绑定 `ConnectSuccAction` 再连接局内通道（`RequestUrl.matchWSUrl` 或 `kcpServerUrl:50001`），回调投递回主线程执行 |
| `Update` | 首次连接成功发送 `CreatePlayer` 并调用 `IMatchSyncSystem.StartSync(cid)`；**断线重连成功**时先清空残留局内消息队列、清理旧远端实体（非 AOI 调用 `ClearPeers()`，AOI 在 `OnStart` 回收活跃实体回对象池），再补发 `CreatePlayer`、重启 `StartSync(cid)` 并派发 `MatchReconnectedEvent`；每帧驱动 `IMatchSyncSystem.Tick(Time.deltaTime)` |
| 收到 `ExitGameSceneEvent` | 调用 `IMatchSyncSystem.StopSync()` |
| `OnDestroy` | 调用 `IMatchSyncSystem.StopSync()`，联机模式下解绑回调并关闭长连接 |

#### `PlayerController`（战斗场景，角色生成器）
| 成员 | 说明 |
|---|---|
| `MPlayer mPlayerPrefab` | 角色预制体（未设置时自动生成挂 `MPlayer` 的空物体） |
| `bool autoSpawnSelfOnEnable` | 启用时自动在原点生成本地玩家 |
| `virtual MPlayer SpawnSelfPlayer(Vector3 pos, Quaternion rot)` | 生成本地玩家并注册为 `SelfPlayer`（已存在则直接返回） |
| `protected virtual void OnMakeNewPlayer(MakeNewPlayerEvent)` | 生成远端玩家并加入 `peers`；若同 `uid` 已存在则刷新坐标、朝向与时间戳 |
| `public virtual MPlayer CreatePlayerInstance(string name, Vector3 pos, Quaternion rot[, Transform parent])` | 公开实例化逻辑，供业务子类重写（`AoiNearestSyncModule` 的对象池预热与取实体亦统一调用此方法） |
| `protected virtual void OnPeerController(PeerControllerEvent)` | 远端操作转为 `ExecuteOperateCommand` |

注意：预制体本身必须是激活状态，否则克隆体也不激活，`FixedUpdate` 不会执行。

#### `MPlayer`（同步实体基类）
| 成员 | 说明 |
|---|---|
| `UserInfo userInfo` | 实体所属玩家 |
| `Rigidbody rig` | 可选刚体（Awake 自动获取） |
| `float vInput / hInput` | 前后 / 左右输入值（由 `OnOperate` 写入） |
| `bool isLockSpeed` | 锁定后不再接受插值（`TurnBasedSyncModule` 在非己方回合会自动将其置为 `true` 并清零刚体速度） |
| `long lastRecvStatusStamp` | 最后一次收到远端快照的时间 |
| `protected float smoothSpeed` | 保留的插值速度字段（默认 10） |
| `protected IGameModel gameModel` / `IPlayerManagerSystem playerManager` | 缓存引用 |
| `event Action<ControllerType,int,string> OperateReceived` | 收到任意操作 |
| `event Action<int,string> CustomOperateReceived` | 收到自定义操作 |
| `protected virtual void Awake()` | 初始化引用 |
| `protected virtual void FixedUpdate()` | 远端超时（`MaxSyncDelay`）自动移除（`AoiNearest` 与 `TurnBased` 模式自动豁免） |
| `virtual void OnOperate(ControllerType, int value, string payload)` | 默认：Horizontal → `hInput`，Vertical → `vInput`，Custom → `OnCustomOperate`；Jump / Attack 需子类实现 |
| `virtual void OnCustomOperate(int opCode, string payload)` | 自定义指令 |
| `virtual void AdjustState(Vector3 pos, Vector3 euler, Vector3 velocity)` | 按 `SendMsgOffTime` 线性插值远端位姿，并在协程结束时强制 `SetPositionAndRotation` 精准贴合目标坐标（确保单包/回合制同步 100% 到位） |
| `virtual void ConfirmStatus(PlayerStateMsg)` | 服务端回传自身状态（默认空，可做校验） |
| `virtual void DestroySelf()` | 销毁实体 |

本地移动由子类在 `FixedUpdate` 中根据 `vInput / hInput` 实现。

#### `GameHelper`（调试日志面板，可选）
运行时按 `` ` `` 键（BackQuote）切换日志窗口，可导出日志文件。

---

### 4.7 Launch 状态机

| 状态（`LaunchStates`） | 类 | 下一状态 |
|---|---|---|
| `InitNetwork` | `InitNetworkState` | `InitUI` |
| `InitUI` | `InitUIState` | `AssetsUpdate` |
| `AssetsUpdate` | `AssetsUpdateState` | 单机模式（`StandAlone=true`）跳过强更与远端热更直达 `InitGameConfig`；联机正常 `InitConfig`；服务端不可达 `InitGameConfig`；强更则停止（注：`OnFinishDownloadRes` 已预留 `isFinish=false → ExitGameState` 分支，当前 `AddressableSystem.OnDownloadComplete` 失败时会打印明确排查告警并累加 `downloadFailedTimes`，尚未派发 `FinishDownloadResCommand(false)`） |
| `InitConfig` | `InitConfigState` | 成功 `InitGameConfig`；失败 `ExitGameState` |
| `InitGameConfig` | `InitGameConfigState` | `EnterGame` |
| `EnterGame` | `EnterGameState` | 派发 `FrameworkReadyEvent` |
| `ExitGameState` | `ExitGameState` | 派发 `FrameworkInitFailEvent` |

---

### 4.8 工具类、枚举与常量

#### `Util`（`Utility/Util.cs`，命名空间 `Utils`）
| 成员 | 说明 |
|---|---|
| `GetServerBaseUrl(ServerType)` | 返回 `http://{host}:8081/OnlineServer/` |
| `GetServerHost(ServerType)` | HTTP/WS 主机（需按环境修改） |
| `GetServerHostIP(ServerType)` | KCP 使用的纯 IP（需按环境修改） |
| `GetTime()` | 当前 UTC 毫秒时间戳 |
| `GetMd5(string)` | MD5 字符串 |
| `GetPlatform()` | `PC / Android / ios / WebGL` |
| `DelayExecuteWithSecond(float, Action)` | 延时执行 |
| `DelayExecute(Action, Func<bool>)` | 条件满足后执行 |
| `CountdownCor(int time, Action succ, Text text, string fmt)` | 倒计时协程 |
| `SecondToStringWithFormat(double, string)` | 秒数格式化（`m:s`、`h:m:s` 等；旧名 `SecondToStirngWithFormat` 标 `[Obsolete]` 兼容） |
| `GetDateTime(long, string)` / `GetUTCDateTime(long)` | 时间戳转时间 |
| `GetColorFromString("#RRGGBB[AA]")` | 十六进制颜色 |
| `DeleteChildren(Transform, int)` | 删除子物体 |
| `DownloadImage / DownloadImageToLocal / LoadImageFormLocal` | 网络 / 本地图片加载 |
| `GetPlace(Action<string>)` | 通过 ip-api 获取地域 |
| `WorldToCanvasPos / GetAngle / Md5SumOfFile / GetFileDirectory` | 其他工具 |
| `basePageUrl / pageSuffix / baseLanguagePath / baseFlagPath / baseStandAlone / standAloneLogin` | 资源路径常量 |
| 扩展方法 `GameObject.SetActiveFast(bool)` | 状态不同时才调用 SetActive |

#### 枚举
| 枚举 | 值 |
|---|---|
| `ServerType` | `Local, Remote, TestServer` |
| `NetType` | `WebSocket, KCP` |
| `GameType` | `Match = 0, StandAlone = 1` |
| `SceneID` | `Bootstrap/Login = 0, Index = 1, Loading = 2, Game = 3`（纯框架版 Build Settings 仅含 Bootstrap，其他值供业务自行使用） |
| `ControllerType` | `Horizontal = 0, Vertical = 1, Jump = 2, Attack = 3, Custom = 4` |
| `MsgType` | `CreatePlayer 0, PlayerState 1, DelPlayer 2, MatchRoomCreate 3, MatchRoomJoin 4, MatchRoomStatus 5, MatchRoomExit 6, MatchRoomStart 7, PlayerOperat 8, PlayerCompleteGame 9, AoiSnapshot 10, TurnState 11, LockstepInput 12, LockstepFrame 13, LockstepCatchupReq 14, AuthInput 15, AuthSnapshot 16` |
| `MatchSyncMode` | `RelayStateOp = 0, StateSnapshot = 1, TurnBased = 2, AoiNearest = 3, AuthoritativeTick = 4, Lockstep = 5`（对应服务端键名 `relay_state_op / state_snapshot / turn_based / aoi_nearest / authoritative_tick / lockstep`） |
| `UILevelType` | `Prepare, Main, UIPage, Popup, Alart, Debug` |
| `SoundType` | `Button_Low, Close, Lose, Win` |
| `LaunchStates` | 见 4.7 |

#### `RequestUrl`（`Utility/PathRecorderUtility.cs`）
`forcedUpdatingUrl, addressableUrl, loginUrl, configUrl, registerUrl, recodeLogin, modifyPersonalInfoUrl, getUserInfo, enterRoomUrl, matchMapUrl, matchResultUrl, kcpServerUrl, kcpMatchRoomUrl, matchRoomWSUrl, matchWSUrl, matchKCPPort(50001), matchRoomKCPPort(50002)`

#### `PrefKeys`
`userName, password, rememberPassword, isCompleteGuidance, isUseKeyboard, isSuperuser, lastLogNid`

#### `IPlayerPrefsStorage`
`SaveInt / LoadInt / SaveString / LoadString`

#### `ShowPageInfo`
| 构造 | 说明 |
|---|---|
| `ShowPageInfo(string pageKey, bool closeOther = false, UILevelType level = UIPage, object data = null)` | `closeOther` 为真时先隐藏所有已打开页面 |
| `ShowPageInfo(string pageKey, UILevelType level, object data = null)` | 常用写法 |

#### `TaskableAccessResult`（HTTP 返回）
| 字段 | 说明 |
|---|---|
| `long serverCode` | 服务端返回的 `code`（解析失败为 -1） |
| `long httpCode` | HTTP 状态码 |
| `JsonData serverData` | `code==200` 时的 `data` 字段 |
| `JsonData rawServerData` | 完整返回 |
| `string error` | `code!=200` 时的错误信息 |
| `Exception exception` | 异常 |
| `hasError / parseError / httpError / code` | 便捷判断 |

---

### 4.9 网络消息数据结构

| 类 | 字段 |
|---|---|
| `PlayerCreateMsg` | `int cid, UserInfo userInfo, Vector3 pos, Vector3 rot, Vector3 velocity, long timestamp` |
| `PlayerStateMsg` | `int cid, int uid, Vector3 pos, Vector3 rot, Vector3 velocity, long timestamp` |
| `PlayerOperatMsg` | `int cid, int uid, ControllerType controllerType, int value, string payload, long timestamp` |
| `PlayerDelMsg` | `int cid, int uid, long timestamp` |
| `PlayerCompleteMsg` | `int cid, int uid, long completeTime`（注：`DataParseSystem.ParsePlayerCompleteMsg` 中以 `(int)jsonData["complete_time"]` 解析后赋值） |
| `AoiSnapshotMsg` | `int cid, long timestamp, List<AoiEnterEntry> enter, List<AoiUpdateEntry> update, List<int> leave`（位于 `Sync/AoiSnapshotMsg.cs`，提供 `Parse(JsonData)`） |
| `AoiEnterEntry` | `int uid, Vector3 pos, float rotY, Vector3 velocity, string name`（紧凑数组 `e` 单项） |
| `AoiUpdateEntry` | `int uid, Vector3 pos, float rotY, Vector3 velocity`（紧凑数组 `u` 单项） |
| `TurnStateMsg` | `int cid, int turnNo, int activeUid, List<int> order, long deadlineMs, long remainMs, string reason, long timestamp`（位于 `Sync/TurnStateMsg.cs`，提供 `Parse(JsonData)`） |
| `AuthSnapshotMsg` | `int cid, long tick, long timestamp, Dictionary<int, long> ackByUid, List<AuthPlayerSnapshotEntry> players`（位于 `Sync/AuthSnapshotMsg.cs`，提供 `Parse(JsonData)`） |
| `LockstepFrameMsg` | `int cid, int frameId, int seed, int logicHz, bool isCatchupBatch, int latestServerFrame, List<LockstepInitPlayer> initPlayers, List<LockstepPlayerInput> inputs, List<LockstepFrameMsg> batchFrames`（位于 `Sync/LockstepMessages.cs`） |

---

## 五、服务端 HTTP / 长连接协议参考

### 5.1 HTTP（BaseURL：`http://<host>:8081/OnlineServer/`）

返回格式由 `Result.java` 统一封装为 `{"success":true,"code":200,"msg":"...","data":{...},"timestamp":...}`，失败时 `{"success":false,"code":xxx,"msg":"...","data":null,"timestamp":...}`。`v2/*` 需 Header `Authorization: <token>`。

| 接口 | 请求 | 返回 data |
|---|---|---|
| `POST v1/ForcedUpdating` | `{"platform","version"}` | `{"is_forced_updating","url"}` |
| `POST v1/AssetsUpdating` | — | `{"is_on","url"}` |
| `POST v1/Config` | — | 全局参数 |
| `POST v1/Register` | `{"UserName","Password(MD5)"}` | `{"uid","user_name","token"}` |
| `POST v1/Login` | `{"UserName","Password(MD5)"}` | `{"uid","user_name","token"}` |
| `POST v2/UserInfo/recodeLogin` | `{"UserName","device","place"}` | — |
| `POST v2/UserInfo/ModifyPassword` | `{"password(MD5)"}` | — |
| `POST v2/UserInfo/GetUser` | `{"uid"}` | `{"uid","user_name"}` |
| `POST v2/Match/Map` | — | `[{"cid","class_name","scene_id","limit_time"}]` |
| `POST v2/Game/EnterGame` | `{"cid","GameType","NetType"}` | 进场结果（可含 `num`） |
| `POST v2/Match/Result` | `{"uid","cid","complete_time"}` | `{"rank":[{"rank_num","uid","user_name","complete_time"}]}` |

### 5.2 长连接（WebSocket 与 KCP 格式一致，JSON 文本）

| 通道 | WebSocket | KCP |
|---|---|---|
| 房间信令 | `/websocket/MatchRoomWebSocket` | UDP `50002`（`v2/KCP/MatchRoom`） |
| 局内同步 | `/websocket/MatchWebSocket` | UDP `50001`（`v2/KCP/RttServer`） |

| msg_type | 名称 | 关键字段 |
|---|---|---|
| 3 | MatchRoomCreate | `room_id, uid, token, timestamp` |
| 4 | MatchRoomJoin | `room_id, uid, token, timestamp` |
| 5 | MatchRoomStatus | `room_id, uid` → 返回 `data:[{uid, member_name, is_house_owner}]` |
| 6 | MatchRoomExit | `room_id, uid, is_house_owner` → 返回 `data:{exit_uid, players}` |
| 7 | MatchRoomStart | `room_id, uid, cid, scene_id, limit_time, token` → 返回 `data:{cid, class_name, scene_id, limit_time, start_time, enroll_time}` |
| 0 | CreatePlayer | `cid, uid, sync_mode(可选), pos_x/y/z, rot_x/y/z, velocity("x,y,z"), timestamp, user_info{name, uid}` |
| 1 | PlayerState | `cid, uid, pos_x/y/z, rot_x/y/z, velocity, timestamp` |
| 2 | DelPlayer | `cid, uid, timestamp`（断线时服务端自动广播） |
| 8 | PlayerOperat | `cid, uid, controller_type, value, payload, timestamp`（`TURN_BASED` 额外支持可选 `turn_no, seq, end_turn`） |
| 9 | PlayerCompleteGame | `cid, uid, complete_time` |
| 10 | AoiSnapshot | 服务端 20 Hz（50ms）合包下行：`{"msg_type":10,"cid":cid,"ts":ms,"e":[[uid,px,py,pz,ry,vx,vy,vz,name]],"u":[[uid,px,py,pz,ry,vx,vy,vz]],"l":[uid]}`（仅在 `e`/`u`/`l` 非空时发送） |
| 11 | TurnState | `TURN_BASED` 服务端下行：`{"msg_type":11,"cid":cid,"turn_no":n,"active_uid":uid,"order":[...],"deadline_ms":ms,"remain_ms":ms,"reason":"init|player_join|turn_advance|timeout_skip|player_leave|reconnect_sync|rejected","timestamp":ms}` |
| 12 | LockstepInput | `LOCKSTEP` 客户端上行：`{"msg_type":12,"cid":cid,"uid":uid,"f":frame,"ix":-1000..1000,"iz":-1000..1000,"btns":mask,"op_code":0,"payload":"","hash":可选}` |
| 13 | LockstepFrame | `LOCKSTEP` 服务端 20 Hz 广播/追帧：`{"msg_type":13,"cid":cid,"f":frame,"in":[[uid,ix,iz,btns,opCode,payload],...]}`（`f=0` 含 `seed/hz/init`，追帧包 `catchup:true` 含 `frames:[...]`） |
| 14 | LockstepCatchupReq | `LOCKSTEP` 客户端追帧请求：`{"msg_type":14,"cid":cid,"uid":uid,"from_frame":n}` |
| 15 | AuthInput | `AUTHORITATIVE_TICK` 客户端上行：`{"msg_type":15,"cid":cid,"uid":uid,"seq":n,"ix":-1..1,"iz":-1..1,"btns":mask,"timestamp":ms}` |
| 16 | AuthSnapshot | `AUTHORITATIVE_TICK` 服务端 20 Hz 下行：`{"msg_type":16,"cid":cid,"tick":t,"ts":ms,"ack":{"uid":lastAckSeq},"p":[[uid,px,py,pz,yaw,vx,vy,vz,hp,flags],...]}` |

扩展建议：优先使用 `ControllerType.Custom` + `value`（操作码）+ `payload`（JSON 字符串），服务端原样转发，无需改服务端。

服务端局内同步已按场次 `cid` 解耦为可插拔策略（位于 `service/sync/` 包：`MatchSyncMode`、`MatchSyncHandler`、`MatchSyncSession`、`MatchSyncHandlerFactory`）：
- 可在业务代码中调用 `matchRelayService.setSessionSyncMode(cid, MatchSyncMode.AOI_NEAREST)` 指定场次模式，或调用 `registerHandler(mode, supplier)` 注册自定义处理器。
- 局内消息支持可选字段 `sync_mode`（`relay_state_op` / `state_snapshot` / `turn_based` / `aoi_nearest`），在场次未预设模式时自动初始化。
- 服务端 `MatchRelayService` 内置 `match-sync-tick` 单线程调度器（20 Hz / 50ms），统一驱动覆写了 `onTick` 的策略（如 `AOI_NEAREST` 合包与 30s 僵尸巡检、`TURN_BASED` 30s 超时自动跳回合）。
- **快速重连防误踢**：`MatchSyncSession` 与 `RoomManagerService` 均为每个成员维护当前有效 `activeConnKey`，当旧连接在新连接建立后延迟触发 `onClose` 时自动忽略过期断开事件；同时 `AoiNearestSyncHandler.onPlayerJoin` 会重置重连玩家的可见版本表、`TurnBasedSyncHandler.onPlayerJoin` 会单播 `TurnState(reconnect_sync)` 并补发最近 32 条合法操作历史。

**AOI 压测机器人脚本（`tools/aoi_stress_test.py`）**：
```powershell
pip install websockets
python tools/aoi_stress_test.py --bots 1000 --duration 15 --radius 120 --hz 10 --ramp 4
```
参数说明：`--ramp` 控制错峰建连时长（默认 `3.0s`），避免瞬时连接风暴。输出实时在线数、平均/峰值可见人数（校验 `<= 32` 迟滞上限）、下行包速率（pkt/s）与带宽（KB/s）。

**免 MySQL 服务端同步单测**：
```powershell
cd OnlineServer
.\mvnw.cmd test -Dtest=AoiAndRelaySyncTest
```
无需启动 MySQL，即可在 1 秒内回归验证 **7 项核心用例**：`AOI_NEAREST`（25 人视野封顶、操作仅发给可见观察者、30s 静默僵尸剔除与 `connBindings` 清理）、快速重连防旧连接误踢与 AOI 快照重置、`TURN_BASED` 权威回合状态机、`AUTHORITATIVE_TICK` 服务端权威模拟（防瞬移/防加速/防穿墙/防越界/重连保持位姿）、`LOCKSTEP` 乐观帧同步（按 `uid` 有序帧广播、重连分批追帧、局部补帧与跨端状态哈希 Desync 检测）以及 `STATE_SNAPSHOT` 后入场补发逻辑。

**实测基准（`192.168.1.111:8081`，`cid=999`，上报 `10 Hz`）**：

| 阶段 | 并发人数 | 错误数 | 是否卡死 | 稳态包速率 | 平均下行带宽 | 峰值可见 |
| --- | ---: | ---: | :---: | ---: | ---: | ---: |
| 旧版全量中继 | 60 | 0 | 否 | ~32,500 pkt/s | 6,183.8 KB/s（~50 Mbps） | 59 |
| `AOI_NEAREST`（同步发送） | 60 | 0 | 否 | ~555 pkt/s | 575.4 KB/s（~4.6 Mbps） | 25 |
| `AOI_NEAREST`（同步发送） | 500 | 0 | 否 | ~3,000 pkt/s | 3,366.4 KB/s（~27 Mbps） | 27 |
| `AOI_NEAREST`（同步发送） | 1000 | 0 | 是（多段 `0 pkt/s`） | 停摆 | 59.5 KB/s | 25 |
| **`AOI_NEAREST`（异步有界队列 + `StringBuilder` + 错峰）** | **1000** | **0** | **否（全程稳定）** | **~2,900～3,500 pkt/s** | **4,593.4 KB/s（~36 Mbps）** | **26** |

> 千人同屏总下行带宽（~36 Mbps）较旧版 60 人（~50 Mbps）仍低约 26%，1000 人总包数 `82,608`（`e=105,172 / u=1,279,770 / l=81,637`）。后续如需把 1000 人稳态刷新率从 ~3 Hz 拉满至 10～20 Hz，可将 `onTick` 改为多线程分片并行计算并可选升级为二进制协议。

---

## 六、业务接入步骤（登录 → 房间 → 战斗 → 结算）

1. **监听启动完成**：在 Bootstrap 场景放一个业务脚本（`DontDestroyOnLoad`），注册 `FrameworkReadyEvent`，就绪后用 `IUISystem.ShowPage` 打开自己的登录界面。
2. **登录 / 注册**：按钮调用 `LoginCommand` / `RegisterCommand`，监听 `LoginSuccEvent` / `LoginFailEvent` / `RegisterSuccEvent` / `RegisterFailEvent`。
3. **（可选）拉取模式列表**：`INetworkSystem.Post(HttpBaseUrl + RequestUrl.matchMapUrl, token)` → `IDataParseSystem.ParseMatchMapData`。
4. **房间**：设置 `IMatchModel.RoomId.Value` → `MatchRoomCreate()` / `MatchRoomJoin()`；收到 `MatchRoomCreateOrJoinSuccEvent` 后调用 `MatchRoomStatus()`；`MatchRoomUpdateStatusEvent` 中读取 `MemberInfoDic` 刷新界面；房主调用 `MatchRoomStart()`。
5. **进入战斗**：收到 `MatchRoomStartEvent` → `await EnterRoom(GameType.Match, SelectInfo.cid)` → `MatchRoomClose()` → `SendCommand(new EnterMatchCommand(info))` → 加载战斗场景。
6. **战斗场景布置**：
   - 放 `MatchNet`；
   - 放 `PlayerController`，指定继承 `MPlayer` 的角色预制体（预制体保持激活）；
   - 按 `IRoomMsgModel.Num` 计算出生点，调用 `SpawnSelfPlayer`（或勾选 `autoSpawnSelfOnEnable`）；
   - 输入脚本在输入变化时发送 `ExecuteOperateCommand(uid, Vertical/Horizontal, -1/0/1)`；可用 `IMatchModel.InGame` 判断是否已开局。
7. **角色实现**：子类重写 `FixedUpdate`（根据 `vInput / hInput` 移动，先调用 `base.FixedUpdate()`），重写 `OnOperate` 处理 Jump / Attack，重写 `OnCustomOperate` 处理自定义指令。
8. **结算**：本地达成条件时 `IMatchModel.EndTime.Value = Util.GetTime() / 1000` → 收到 `CompleteMatchEvent` 后发送 `PostPlayerCompleteGameMsgCommand` 并请求 `v2/Match/Result` → `ParseMatchRank`；远端完赛监听 `PeerCompleteMatchEvent`。
9. **退场**：`ExitGameSceneCommand` → 切回大厅或 Bootstrap 场景（`MatchNet` 销毁时自动断开局内连接）。

### 6.1 局内同步接入必踩坑提醒

- **`SelfPlayer` 必须在 `MatchNet.Start()` 建连回调前创建**：`PostCreatePlayerMsgCommand` 中存在 `if (selfPlayer == null) return;`，若生成晚于建连成功回调会直接丢弃进场包。建议勾选 `PlayerController.autoSpawnSelfOnEnable` 或在 `OnEnable` 中优先调用 `SpawnSelfPlayer`。
- **禁止在同一 Prefab 上同时挂载父类 `MPlayer` 与子类脚本**：否则 `SelfPlayer` 可能指向父类组件，子类中 `playerManager.SelfPlayer == this` 恒为 `false`，导致本地方块无法控制。
- **远端刚体与出生点防撞**：若角色带有 `Rigidbody`，远端实体建议设为 `isKinematic = true` 并根据 `IRoomMsgModel.Num` 错开出生点，避免两人在 `(0, 0, 0)` 重叠被 PhysX 互相推飞。
- **避免多入口冲突**：`Bootstrap.unity` 中不要同时挂载多个监听 `LoginSuccEvent` / `MatchRoomStartEvent` 的测试入口脚本；标记了 `DontDestroyOnLoad` 的临时测试 UI 需在进局后自行隐藏或销毁。

### 6.2 最小可运行示例（5 分钟跑通单机/双端移动）

在 `Bootstrap.unity` 新建空物体挂载以下脚本，即可直接测试单机移动（勾选 `offlineOnly`）或双端自动建房联机移动（取消勾选 `offlineOnly`，两边分别设 `testUser="u1", isRoomOwner=true` 与 `testUser="u2", isRoomOwner=false`）：

```csharp
using QFramework;
using UnityEngine;

public class SimpleCubeMover : MPlayer {
    public float speed = 6f;
    public float turnSpeed = 120f;

    protected override void FixedUpdate() {
        base.FixedUpdate();
        if (isLockSpeed) return;
        bool isSelf = playerManager != null && playerManager.SelfPlayer == this;
        if (isSelf || Mathf.Abs(vInput) > 0.01f || Mathf.Abs(hInput) > 0.01f) {
            transform.Rotate(0f, hInput * turnSpeed * Time.fixedDeltaTime, 0f);
            transform.position += transform.forward * (vInput * speed * Time.fixedDeltaTime);
        }
    }
}

public class QuickMoveTest : MonoBehaviour, IController {
    public bool offlineOnly = true;
    public string testUser = "test1";
    public string testPwd = "111111";
    public bool isRoomOwner = true;

    private int _lastV, _lastH;
    private bool _readyToMove;

    private void Awake() {
        this.RegisterEvent<FrameworkReadyEvent>(_ => StartTest()).UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<RegisterSuccEvent>(_ => EnterRoom()).UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<RegisterFailEvent>(_ => this.SendCommand(new LoginCommand(testUser, testPwd))).UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<LoginSuccEvent>(_ => EnterRoom()).UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<MatchRoomCreateOrJoinSuccEvent>(_ => {
            if (isRoomOwner) Invoke(nameof(OwnerStartMatch), 3f);
        }).UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<MatchRoomStartEvent>(async _ => {
            var info = this.GetModel<IMatchModel>().SelectInfo.Value;
            if (!await this.GetSystem<INetworkSystem>().EnterRoom(GameType.Match, info.cid)) return;
            this.GetSystem<IMatchRoomSystem>().MatchRoomClose();
            this.SendCommand(new EnterMatchCommand(info));
            SpawnArenaAndPlayer(online: true);
        }).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    private void StartTest() {
        if (offlineOnly) {
            this.GetModel<IGameModel>().StandAlone.Value = true;
            this.GetModel<IGameModel>().CurGameType = GameType.StandAlone;
            this.GetModel<IUserModel>().Uid.Value = 1;
            SpawnArenaAndPlayer(online: false);
        } else {
            this.SendCommand(new RegisterCommand(testUser, testPwd));
        }
    }

    private void EnterRoom() {
        this.GetModel<IMatchModel>().RoomId.Value = "1001";
        if (isRoomOwner) this.GetSystem<IMatchRoomSystem>().MatchRoomCreate();
        else this.GetSystem<IMatchRoomSystem>().MatchRoomJoin();
    }

    private void OwnerStartMatch() => this.GetSystem<IMatchRoomSystem>().MatchRoomStart();

    private void SpawnArenaAndPlayer(bool online) {
        if (Camera.main != null) {
            Camera.main.transform.position = new Vector3(0f, 8f, -10f);
            Camera.main.transform.rotation = Quaternion.Euler(35f, 0f, 0f);
        }
        new GameObject("Light").AddComponent<Light>().type = LightType.Directional;
        GameObject.CreatePrimitive(PrimitiveType.Plane).transform.localScale = new Vector3(3f, 1f, 3f);

        // 模板保持激活放在视野外，确保克隆体也是激活状态（Awake/FixedUpdate 可正常执行）
        GameObject tpl = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tpl.transform.position = new Vector3(0f, -1000f, 0f);
        SimpleCubeMover mover = tpl.AddComponent<SimpleCubeMover>();

        PlayerController spawner = new GameObject("PlayerController").AddComponent<PlayerController>();
        spawner.mPlayerPrefab = mover;
        spawner.SpawnSelfPlayer(new Vector3(isRoomOwner ? -1.5f : 1.5f, 0.5f, 0f), Quaternion.identity).gameObject.SetActive(true);

        if (online) new GameObject("MatchNet").AddComponent<MatchNet>();
        _readyToMove = true;
    }

    private void Update() {
        if (!_readyToMove) return;
        int uid = this.GetModel<IUserModel>().Uid.Value;
        int v = Input.GetKey(KeyCode.W) ? 1 : (Input.GetKey(KeyCode.S) ? -1 : 0);
        if (v != _lastV) { _lastV = v; this.SendCommand(new ExecuteOperateCommand(uid, ControllerType.Vertical, v)); }
        int h = Input.GetKey(KeyCode.D) ? 1 : (Input.GetKey(KeyCode.A) ? -1 : 0);
        if (h != _lastH) { _lastH = h; this.SendCommand(new ExecuteOperateCommand(uid, ControllerType.Horizontal, h)); }
    }

    public IArchitecture GetArchitecture() => OnlineFramework.Interface;
}
```

单机测试：调用 `EnableStandAloneCommand`，或手动设置 `IGameModel.StandAlone = true`、`CurGameType = GameType.StandAlone`、`IUserModel.Uid`，直接生成 `SelfPlayer` 即可测试移动（不需要 `MatchNet`）。

---

## 七、打包联调实操与常见问题 FAQ

### 7.1 打包 `.exe` 与双开联调必查清单

1. **打包前必须先构建 Addressables**：不先执行 **`Window → Asset Management → Addressables → Groups → Build → New Build → Default Build Script`**（或菜单 **`Build → HotFix`**），独立 `.exe` 启动会因找不到 `StreamingAssets/aa/settings.json` 与 `InvalidKeyException` 在 `AssetsUpdateState` 阶段中断卡死。
2. **HybridCLR 与 IL2CPP / Mono 切换**：项目 `ProjectSettings/HybridCLRSettings.asset` 默认启用了 HybridCLR（`enable: 1`）。本机未安装 Visual Studio C++ 工具链时 IL2CPP 打包会失败；临时切回 Mono 做联机验证时，需先在 **`HybridCLR → Settings`** 中取消勾选 **`Enable`**，否则会被自动校验强行改回 IL2CPP。
3. **双开联机必勾 `Run In Background`**：当前仓库 `ProjectSettings.asset` 已默认开启 **`runInBackground: 1`**（若新建项目未勾选，切换窗口会导致后台客户端停止发包，超过 `4s` 触发 `MaxSyncDelay` 被剔除）。
4. **自定义场景加入 Build Settings**：将你的 `Lobby` / `Battle` 等场景加入 **`File → Build Settings → Scenes In Build`**，否则运行时切换场景会失败。
5. **`Util.cs` 中的 KCP 纯 IP 配置**：当前仓库 `GetServerHostIP(ServerType.Local)` 已修正为 `"127.0.0.1"`（`Remote / TestServer` 仍按实际服务器公网/内网 IP 修改），使用 KCP 时务必保证返回纯 IP 而非域名。
6. **独立包日志与排错**：Windows 打包勾选 **`Development Build`** 可实时查看报错；运行日志路径位于：
   `%USERPROFILE%\AppData\LocalLow\OnlineFramework\OnlineFramework\Player.log`

### 7.2 常见问题 FAQ

1. **服务端没启动能运行吗？** Editor 模式下可以，版本检查失败后会自动降级并继续到 `FrameworkReadyEvent`；若在 `Bootstrap.unity` 的脚本 `Awake()` 中提前将 `IGameModel.StandAlone.Value = true`，`AssetsUpdateState` 会直接短路跳过 HTTP 请求秒进单机。但在 **打包后的独立 `.exe` 中，前提是已提前构建过 Addressables**（否则降级路径中的 `II18NSystem.InitTranslation()` 仍会因找不到 `url.json` 抛异常卡死）。若只想本地测联网但不想装 MySQL，直接执行 `java -jar OnlineServer/target/online_server.jar --spring.profiles.active=memory` 即可零数据库启动服务端。
2. **局域网 HTTP 请求超时但 WebSocket 正常？** 若开发机开启了 VPN / 系统代理，可能拦截 `192.168.*` 局域网 HTTP 流量导致超时；请将 `192.168.*`、`127.0.0.1`、`localhost` 加入系统代理绕过列表（Bypass）。
3. **KCP 连不上？** `GetServerHostIP` 必须是纯 IP（`Local` 默认为 `127.0.0.1`，`Remote / TestServer` 需按实际服务器 IP 修改）；防火墙/安全组放行 UDP `50001`、`50002`。
4. **按键不能移动？** 检查角色预制体是否激活、是否误同时挂载了父类 `MPlayer` 与子类脚本、角色子类 `FixedUpdate` 是否实现移动、是否传入正确 uid、Game 窗口是否获得焦点、`Active Input Handling` 是否包含旧输入系统。
5. **`CS1929 ... requires a receiver of type 'ICanSendEvent'`？** 在调用 `SendEvent` 的类上加 `ICanSendEvent` 接口，或改由 Command 派发。
6. **修改 `Assets/HotUpdate/` 代码不生效？** 执行菜单 `Build -> Setup Headless Core & Rebuild HotUpdate` 或 `Build -> HotFix` 更新 `HotUpdate.dll.bytes`。
7. **编辑器工作台与构建菜单**：
   - `OnlineFramework -> Workbench (开发者工作台)`：一键环境体检与修复（`Run In Background`、`Bootstrap.unity`、KCP 纯 IP、Addressables 构建产物、HybridCLR 后端一致性、多入口监听冲突）、服务端连通性异步探测、可选测试沙盒一键生成/清理；
   - `OnlineFramework -> Create or Select OnlineConfig`：一键创建或定位 `Assets/Resources/OnlineConfig.asset`；
   - `Build -> Setup Headless Core & Rebuild HotUpdate`（重建 Bootstrap 场景与热更 DLL）、`Build -> HotFix`（热更 DLL + Addressables）、`Build -> Local / Remote / TestServer`（按环境打包）。
8. **历史拼写规范别名（零破坏兼容）**：新业务优先使用规范命名：`IMatchRoomSystem.MatchRoomExit()`（兼容 `MatchRoomEixt`）、`SaveSettingsCommand`（兼容 `SavaSettingsCommand`）、`UIPanel`（继承 `UIPenal`，不破坏既有预制体 GUID）、`IUISystem / UIController.DestroyPageByLevel(...)`（兼容 `DestoryPageByLevel`）、`Util.SecondToStringWithFormat(...)`（兼容 `SecondToStirngWithFormat`）。

---

## 八、架构边界与上线前安全检查清单

### 8.1 当前服务端架构边界

- **可插拔同步模式（Relay + 回合权威 + 千人 AOI 原型）**：服务端 `MatchRelayService` 已抽象为 `MatchSyncHandler` 策略（内置 `RELAY_STATE_OP` / `STATE_SNAPSHOT` / `TURN_BASED` / `AOI_NEAREST`）：
  - `TURN_BASED` 已内置服务端权威回合状态机（有序行动队列、行动权校验、单调 `seq` 防重放、30s 超时自动跳回合、行动者离场顺延与断线重连历史补发）；
  - `AOI_NEAREST` 提供九宫格（20m）、最近 25 人 / 移出缓冲 32 人、20 Hz `StringBuilder` 紧凑 JSON 数组合包与 30s 静默僵尸连接自动剔除，配合 `MatchWebSocket` 有界非阻塞异步发送队列（单连接上限 32 条、超限丢旧帧），实测已通过 **1000 人同屏零报错不断流**压测；
  - `AUTHORITATIVE_TICK` 已内置服务端权威运动模拟（忽略客户端自报 `PlayerState`、令牌桶防变速加速、静态 AABB 障碍防穿墙与边界裁剪、20 Hz 带 `ack` 权威快照）及客户端 CSP 预测回滚与 100ms 远端插值；
  - `LOCKSTEP` 已内置乐观 20 Hz 帧广播、重连分批追帧、跨端状态哈希 Desync 检测，以及客户端 `FixedInt / FixedVec2 / DeterministicRng / ILockstepSimulation` 确定性底座；
  - `RELAY_STATE_OP` / `STATE_SNAPSHOT` / `AOI_NEAREST` 默认仍不包含服务端权威物理校验。
- **服务端实体开发规范（MyBatis-Plus + H2 兼容）**：所有标注 `@TableId(type = IdType.AUTO)` 的数据库实体主键**必须使用包装类型（`Integer` / `Long`）而非基本类型（`int` / `long`）**，避免在 H2 `memory` 模式下基本类型默认值 `0` 被当作显式主键写入从而触发主键冲突。
- **单机内存状态**：`RoomManagerService` 使用单机内存 `ConcurrentHashMap` 管理房间，默认硬编码上限 **`MAX_PLAYERS_PER_ROOM = 4`**、**`MAX_TOTAL_ROOMS = 256`**（不支持多节点集群水平扩展）。
- **KCP 端口懒启动**：`KCPRttController`（UDP `50001`）与 `MatchRoomKCPController`（UDP `50002`）是在收到对应的 HTTP `POST` 请求（`/v2/KCP/RttServer` / `/v2/KCP/MatchRoom`）时才懒初始化绑定端口，并非 Spring Boot 启动时立刻监听。

### 8.2 生产上线前必须处理的安全与配置项

- [ ] **替换热更地址**：`data.sql` 中 `assets_updating.url` 默认为 `http://127.0.0.1:8081/OnlineServer/Addressable`，上线开启热更前需改为真实 CDN/静态服务器地址。
- [ ] **替换硬编码密钥**：`OnlineServer/src/main/java/com/online/framework/utils/Util.java` 中的 `jwtKey` 与 `application.properties` 中的 `jasypt.encryptor.password=online_framework` 均硬编码在源码中，生产环境必须通过环境变量或外部配置替换。
- [ ] **加固密码存储**：当前账号密码为简单 MD5 / 明文比对，生产环境建议升级为加盐慢哈希（如 BCrypt）。
- [ ] **补齐局内通道鉴权**：目前房间通道校验了 JWT，但 `MatchRelayService` 局内长连接通道未二次校验 JWT，生产环境建议补上 Token 校验防止伪造 `uid` 进场发包。
- [ ] **修改默认管理后台密码**：上线前务必修改 `admin_users` 表中默认账号 `admin / 123456` 的密码。
- [ ] **补齐后台接口管理员权限校验**：`/v2/Background/*` 目前仅通过 `TokenFilter` 校验了有效 JWT，未区分管理员与普通玩家角色，生产环境需增加管理员身份校验防止越权调用。
- [ ] **对齐 Token 失效 HTTP 状态码与管理后台拦截器**：`TokenFilter` 当前在 Token 缺失/失效时返回 HTTP `405`，导致 `OnlineAdmin/src/utils/request.js` 中 `203/204` 自动重登逻辑失效，生产环境建议统一返回 HTTP `401` 并在前端 error 拦截器中处理。
- [ ] **修正生产 CORS 响应头冲突**：`CORSFilter.java` 同时输出 `Access-Control-Allow-Origin: *` 与 `Access-Control-Allow-Credentials: true`，生产环境需改为具体白名单域名。
- [ ] **替换生产数据源配置**：`application-prod.properties` 当前仍与 `dev` 相同，上线前需替换为真实生产数据库地址与最小权限账号。
