using QFramework;

public enum ControllerType {
    Horizontal = 0,
    Vertical = 1,
    Jump = 2,
    Attack = 3,
    Custom = 4
}

/// <summary>
/// 通用玩家操作命令：本地发起时自动同步至服务端，同时分发给目标实体 MPlayer.OnOperate
/// </summary>
public class ExecuteOperateCommand : AbstractCommand {
    private readonly int uid;
    private readonly ControllerType controllerType;
    private readonly int value;
    private readonly string payload;

    public ExecuteOperateCommand(int uid, ControllerType controllerType, int value, string payload = "") {
        this.uid = uid;
        this.controllerType = controllerType;
        this.value = value;
        this.payload = payload ?? "";
    }

    protected override void OnExecute() {
        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        if (playerMgr.SelfPlayer == null) {
            return;
        }

        bool isSelf = uid == playerMgr.SelfPlayer.userInfo.uid;
        if (isSelf &&
            this.GetModel<IGameModel>().CurGameType == GameType.Match &&
            !this.GetModel<IGameModel>().StandAlone.Value) {
            this.GetSystem<IMatchSyncSystem>().OnOperateSubmitted(controllerType, value, payload);
        }

        MPlayer target = isSelf
            ? playerMgr.SelfPlayer
            : (playerMgr.peers.TryGetValue(uid, out var peer) ? peer : null);

        target?.OnOperate(controllerType, value, payload);
    }
}