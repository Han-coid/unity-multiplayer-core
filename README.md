# OnlineFramework Core — 纯净无演示版 Unity 全栈联机框架

本仓库是从演示版（D:\new_online）进一步剥离全部演示 UI、大厅/房间/结算面板、Cube 竞技场场景及 FireBall 示例技能资源后提炼出的 **纯净底层联机底座（Headless Core）**，专为新项目从零接入自身业务 UI 与玩法实体而设计。

---

## 一、目录结构

`	ext
D:\new_online_core
├── OnlineClient/      # Unity 2022.3.62f2 纯净客户端核心底座（无任何 Demo UI / 场景 / 示例技能资源）
├── OnlineServer/      # Spring Boot 2.7.1 服务端（JWT 鉴权 + WebSocket/KCP 跨协议房间与实时同步中继）
├── OnlineAdmin/       # Vue + Element UI 后台管理端（仪表盘、用户、版本强更、Addressables 热更、权限）
└── README.md          # 纯框架架构说明与业务接入 API 指南
`

---

## 二、纯框架版保留与剥离边界

### 1. 已剥离的全部演示 Demo 内容
- **全部演示 UI 页面与美术资源**：移除 LoginUI、RegisterUI、DownloadResUI、HomepageUI、ProfileUI、SettingsUI、MatchRoomUI、MatchGameUI、CommonGameUI、InputSystemPanel、GameResultUI、WarningAlert、InfoConfirmAlert、LoadingUI 及其全部贴图（Sprites/、Textures/）、UI 动画（Anim/）与 UIPage Addressables 分组。
- **全部演示场景与 Cube 实体预制体**：移除 Index.unity、Loading.unity、Game.unity（含竞技场地面/围墙/绿色终点区/Cinemachine 跟随组）、Test 烘焙数据及 MPlayer.prefab / Materials/Demo。仅保留唯一的框架启动场景 Assets/Scenes/Bootstrap.unity。
- **示例技能资源与玩家硬编码绑定**：移除 FireBall.prefab、ire.prefab、FireBall.png、Materials/Skill、Materials/VFX，将 Assets/AB/Skill/SkillData.json 清空为 { "skillArray": [] }，并解除 MPlayer 与 ISkillCharacter / 物理移动 / 变色 / 触碰终点的耦合。
- **服务端演示种子数据**：移除 data.sql 中预置的演示玩家 Player1~4 及演示对局结算记录，仅保留纯净表结构、超管账号（dmin / 123456）与基础版本/热更开关配置。

### 2. 完整保留的核心框架能力
- **三通道底层网络层**：
  - INetworkSystem：基于 UniTask 的 HTTP + JWT Get / Post / EnterRoom / GetUserInfo，以及线程安全的双缓冲收包队列。
  - IWebSocketSystem / IKCPSystem：WebSocket 与 KCP 双传输协议无缝切换，支持断线自动重连，且服务端支持 **WebSocket 客户端与 KCP 客户端同房匹配及同场次实时同步**。
- **房间信令与局内双轨同步核心**：
  - IMatchRoomSystem：建房（MatchRoomCreate）、加房（MatchRoomJoin）、成员状态同步（MatchRoomStatus）、退房/解散（MatchRoomEixt）、统一时间戳开局（MatchRoomStart）。
  - MatchNet + IPlayerManagerSystem + PlayerController + MPlayer（纯虚基类）：支持进场注册（CreatePlayer）、周期性位置/欧拉角旋转/三维速度快照平滑插值（PlayerState）、即时操作指令与自定义 payload 广播（PlayerOperat）、退场销毁（DelPlayer）及结算通知（PlayerCompleteGame）。
- **通用客户端工程基建**：
  - QFramework 四层架构（OnlineFramework : Architecture<OnlineFramework>）
  - AddressableSystem + HybridCLR（InitDllCommand + HotUpdate.dll.bytes 代码/资源双热更链路）
  - UIController / IUISystem（泛化为按字符串 pageKey / Addressables 地址动态加载的分层 Canvas 容器，零硬编码页面枚举）
  - SkillSystem（完整保留 MOBASkill 技能管理器、选择器、释放器与效果接口框架代码，业务可按需挂载扩展）
  - I18NSystem、SoundSystem、VibrationSystem、GuidanceSystem、GameHelper（日志监控工具）。

---

## 三、客户端纯事件驱动接入指南（API 速查）

### 1. 监听框架启动就绪
从 Assets/Scenes/Bootstrap.unity 启动后，Launch 状态机自动完成网络初始化、版本强更检查、HotUpdate.dll 加载、Addressables 热更与多语言加载，完成后派发 FrameworkReadyEvent：

`csharp
using QFramework;
using UnityEngine;

public class MyGameBootstrap : MonoBehaviour, IController {
    private void Awake() {
        this.RegisterEvent<FrameworkReadyEvent>(OnFrameworkReady)
            .UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<ForceUpdateRequiredEvent>(e => {
            Debug.LogWarning("需要强制更新，下载地址: " + e.downloadUrl);
        }).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    private void OnFrameworkReady(FrameworkReadyEvent e) {
        // 框架初始化完毕，展示你自己的登录 UI 或直接调用登录命令
        this.SendCommand(new LoginCommand("my_user", "123456", isRemember: true));
    }

    public IArchitecture GetArchitecture() => OnlineFramework.Interface;
}
`

### 2. 账号认证（HTTP + JWT）
- **注册**：	his.SendCommand(new RegisterCommand(userName, password));
  - 事件回调：RegisterSuccEvent / RegisterFailEvent(code, message)
- **登录**：	his.SendCommand(new LoginCommand(userName, password, isRemember));
  - 事件回调：LoginSuccEvent / LoginFailEvent(code, message)
- **修改密码**：	his.SendCommand(new ChangePasswordCommand(newPassword));
  - 事件回调：ChangePasswordResultEvent(success, code, message)

### 3. 房间匹配（WebSocket / KCP）
`csharp
// 1. 设置 4 位或自定义房间号并发起建房 / 加房
this.GetModel<IMatchModel>().RoomId.Value = "1001";
this.GetSystem<IMatchRoomSystem>().MatchRoomCreate(); // 或 MatchRoomJoin()

// 2. 订阅房间事件
this.RegisterEvent<MatchRoomCreateOrJoinSuccEvent>(e => {
    this.GetSystem<IMatchRoomSystem>().MatchRoomStatus();
});
this.RegisterEvent<MatchRoomUpdateStatusEvent>(e => {
    var members = this.GetModel<IMatchModel>().MemberInfoDic; // 当前房间成员列表
});
this.RegisterEvent<MatchRoomStartEvent>(async e => {
    var matchInfo = this.GetModel<IMatchModel>().SelectInfo.Value;
    bool ok = await this.GetSystem<INetworkSystem>().EnterRoom(GameType.Match, matchInfo.cid);
    if (ok) {
        this.SendCommand(new EnterMatchCommand(matchInfo, autoLoadScene: false));
        // 加载你自己的战斗场景，并在场景中挂载 MatchNet 与 PlayerController（或其子类）
    }
});
`

### 4. 扩展自定义局内同步实体
继承 MPlayer 重写 OnOperate / OnCustomOperate，把预制体赋给场景中 PlayerController.mPlayerPrefab，并在场景挂载 MatchNet 即可自动建立局内实时同步：

`csharp
public class MyHeroEntity : MPlayer {
    public override void OnOperate(ControllerType type, int value, string payload) {
        base.OnOperate(type, value, payload); // 自动更新 hInput / vInput 并触发事件
        if (type == ControllerType.Jump && value > 0) {
            // 执行你的角色跳跃逻辑
        }
    }

    public override void OnCustomOperate(int opCode, string payload) {
        // 处理全网同步的自定义业务指令 JSON/字符串负载
    }
}

// 本地发送任意操作或自定义指令（框架自动同步给同场次所有 WebSocket/KCP 玩家）：
int selfUid = this.GetModel<IUserModel>().Uid.Value;
this.SendCommand(new ExecuteOperateCommand(selfUid, ControllerType.Custom, opCode: 101, payload: "{\"skill\":1}"));
`

---

## 四、三端构建与启动

1. **服务端（OnlineServer）**：
   - MySQL 执行 OnlineServer/src/main/resources/data.sql 初始化纯净库表。
   - 在 OnlineServer 目录执行 ./mvnw spring-boot:run（或 mvn clean package -DskipTests 构建 	arget/online_server.jar）。
2. **后台管理端（OnlineAdmin）**：
   - 开发运行：
pm install --legacy-peer-deps && npm run dev（访问 http://localhost:9528，账号 dmin / 123456）。
   - 生产打包：
pm run build:prod（已内置生产包 online-admin-dist.tar.gz）。
3. **客户端编辑器工具（OnlineClient）**：
   - 使用 **Unity 2022.3.62f2** 打开 D:\new_online_core\OnlineClient。
   - 顶部菜单 Build -> Setup Headless Core & Rebuild HotUpdate 可随时一键重建纯净 Bootstrap.unity 与 HotUpdate.dll.bytes。