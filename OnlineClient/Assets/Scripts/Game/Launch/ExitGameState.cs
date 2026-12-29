using QFramework;
using UnityEngine;

public class ExitGameState : AbstractState<LaunchStates, Launch>, IController, ICanSendEvent {
    public ExitGameState(FSM<LaunchStates> fsm, Launch target) : base(fsm, target) {
    }

    public override void OnEnter() {
        Debug.LogError("[OnlineFramework] Initialization failed.");
        this.SendEvent(new FrameworkInitFailEvent("Framework initialization failed."));
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}