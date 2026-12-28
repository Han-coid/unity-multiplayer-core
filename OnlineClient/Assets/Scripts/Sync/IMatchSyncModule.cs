using LitJson;

/// <summary>
/// 局内同步模块策略接口：
/// 与底层 WebSocket / KCP 传输及房间系统解耦，不同 Demo 可实现并注册自定义同步模块。
/// </summary>
public interface IMatchSyncModule {
    MatchSyncMode Mode { get; }

    void OnStart(int cid);

    void OnStop();

    void Tick(float deltaTime);

    /// <summary>
    /// 本地提交操作时由 ExecuteOperateCommand 调用，由当前模块决定是否/如何上行。
    /// </summary>
    void OnOperateSubmitted(ControllerType controllerType, int value, string payload);

    /// <summary>
    /// 收到局内消息时调用。
    /// 返回 true 表示已由模块消费或抑制（不再进入 NetworkSystem 默认队列）；
    /// 返回 false 表示继续走原有默认队列分发。
    /// </summary>
    bool HandleMessage(MsgType msgType, JsonData rawMsg);
}
