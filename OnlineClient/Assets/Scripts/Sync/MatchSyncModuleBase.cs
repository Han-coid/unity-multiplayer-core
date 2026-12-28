using LitJson;
using QFramework;
using UnityEngine;

/// <summary>
/// 同步模块基类：封装 QFramework 上下文与定时状态发送计时器。
/// </summary>
public abstract class MatchSyncModuleBase : IMatchSyncModule, ICanSendCommand, ICanGetModel, ICanGetSystem {
    protected int CurrentCid { get; private set; }
    protected bool IsRunning { get; private set; }
    private float _stateTimer;

    public abstract MatchSyncMode Mode { get; }
    protected virtual bool EnablePeriodicStateSync => false;
    protected virtual bool EnableOperateSync => false;

    public virtual void OnStart(int cid) {
        CurrentCid = cid;
        IsRunning = true;
        _stateTimer = 0f;
    }

    public virtual void OnStop() {
        IsRunning = false;
        _stateTimer = 0f;
    }

    public virtual void Tick(float deltaTime) {
        if (!IsRunning || !EnablePeriodicStateSync) {
            return;
        }

        float interval = Mathf.Max(0.05f, this.GetModel<IGameModel>().SendMsgOffTime.Value);
        _stateTimer += deltaTime;
        if (_stateTimer >= interval) {
            _stateTimer -= interval;
            this.SendCommand<PostPlayerStateMsgCommand>();
        }
    }

    public virtual void OnOperateSubmitted(ControllerType controllerType, int value, string payload) {
        if (!EnableOperateSync) {
            return;
        }
        this.SendCommand(new PostPlayerOperatMsgCommand(controllerType, value, payload));
    }

    public virtual bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        return false;
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}
