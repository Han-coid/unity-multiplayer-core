using QFramework;

public class InitUIState : AbstractState<LaunchStates, Launch>, IController {
    public InitUIState(FSM<LaunchStates> fsm, Launch target) : base(fsm, target) {
    }

    public override async void OnEnter() {
        await this.GetSystem<IUISystem>().InitUI();
        mFSM.ChangeState(LaunchStates.AssetsUpdate);
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}