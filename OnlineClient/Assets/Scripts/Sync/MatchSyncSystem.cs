using System.Collections.Generic;
using LitJson;
using QFramework;
using UnityEngine;

/// <summary>
/// 局内同步模块调度系统：管理已注册的 IMatchSyncModule，支持按模式热切换。
/// </summary>
public class MatchSyncSystem : AbstractSystem, IMatchSyncSystem {
    private readonly Dictionary<MatchSyncMode, IMatchSyncModule> _modules =
        new Dictionary<MatchSyncMode, IMatchSyncModule>();

    private bool _isSyncing;
    private int _currentCid;

    public MatchSyncMode ActiveMode { get; private set; } = MatchSyncMode.RelayStateOp;
    public IMatchSyncModule ActiveModule { get; private set; }

    protected override void OnInit() {
        RegisterModule(new RelayStateOpSyncModule());
        RegisterModule(new StateSnapshotSyncModule());
        RegisterModule(new TurnBasedSyncModule());
        RegisterModule(new AoiNearestSyncModule());
        RegisterModule(new AuthoritativeTickSyncModule());
        RegisterModule(new LockstepSyncModule());

        var gameModel = this.GetModel<IGameModel>();
        SetMode(gameModel.SyncMode.Value);
        gameModel.SyncMode.Register(SetMode);
    }

    public void RegisterModule(IMatchSyncModule module) {
        if (module == null) {
            return;
        }
        _modules[module.Mode] = module;
        if (ActiveModule == null || ActiveMode == module.Mode) {
            ActiveModule = module;
        }
    }

    public void SetMode(MatchSyncMode mode) {
        if (!_modules.TryGetValue(mode, out var nextModule)) {
            Debug.LogWarning($"[MatchSyncSystem] Mode {mode} not registered, fallback to RelayStateOp.");
            if (!_modules.TryGetValue(MatchSyncMode.RelayStateOp, out nextModule)) {
                return;
            }
            mode = MatchSyncMode.RelayStateOp;
        }

        if (ActiveModule == nextModule) {
            ActiveMode = mode;
            return;
        }

        if (_isSyncing) {
            ActiveModule?.OnStop();
        }

        ActiveMode = mode;
        ActiveModule = nextModule;

        if (_isSyncing) {
            ActiveModule.OnStart(_currentCid);
        }

        Debug.Log($"[MatchSyncSystem] Active sync mode: {ActiveMode}");
    }

    public void StartSync(int cid) {
        _currentCid = cid;
        _isSyncing = true;
        ActiveModule?.OnStart(cid);
    }

    public void StopSync() {
        if (!_isSyncing) {
            return;
        }
        _isSyncing = false;
        ActiveModule?.OnStop();
    }

    public void Tick(float deltaTime) {
        if (!_isSyncing) {
            return;
        }
        ActiveModule?.Tick(deltaTime);
    }

    public void OnOperateSubmitted(ControllerType controllerType, int value, string payload) {
        ActiveModule?.OnOperateSubmitted(controllerType, value, payload);
    }

    public bool HandleMessage(MsgType msgType, JsonData rawMsg) {
        if (ActiveModule == null) {
            return false;
        }
        return ActiveModule.HandleMessage(msgType, rawMsg);
    }
}
