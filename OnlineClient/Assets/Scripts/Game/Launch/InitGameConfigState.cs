using QFramework;
using UnityEngine;

public class InitGameConfigState : AbstractState<LaunchStates, Launch>, IController {
    public InitGameConfigState(FSM<LaunchStates> fsm, Launch target) : base(fsm, target) {
    }

    public override void OnEnter() {
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        this.SendCommand<SavaSettingsCommand>();
        mFSM.ChangeState(LaunchStates.EnterGame);
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}