using LitJson;
using QFramework;

public interface IMatchSyncSystem : ISystem {
    MatchSyncMode ActiveMode { get; }
    IMatchSyncModule ActiveModule { get; }

    void RegisterModule(IMatchSyncModule module);
    void SetMode(MatchSyncMode mode);

    void StartSync(int cid);
    void StopSync();
    void Tick(float deltaTime);
    void OnOperateSubmitted(ControllerType controllerType, int value, string payload);
    bool HandleMessage(MsgType msgType, JsonData rawMsg);
}
