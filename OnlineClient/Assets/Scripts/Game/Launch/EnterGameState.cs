using QFramework;
using UnityEngine;

public class EnterGameState : AbstractState<LaunchStates, Launch>, IController, ICanSendEvent {
    public EnterGameState(FSM<LaunchStates> fsm, Launch target) : base(fsm, target) {
    }

    public override void OnEnter() {
        Debug.Log("[OnlineFramework] Core initialized and ready.");
        this.SendEvent<FrameworkReadyEvent>();
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}