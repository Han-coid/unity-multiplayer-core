using System.Collections;
using System.Collections.Generic;
using QFramework;
using UnityEngine;

public class InitNetworkState : AbstractState<LaunchStates, Launch>, IController {
    public InitNetworkState(FSM<LaunchStates> fsm, Launch target) : base(fsm, target) {
    }

    //public override void OnEnter() {
    //    this.SendCommand(new InitNetworkCommand());
    //    this.GetSystem<IAddressableSystem>().SetUpdateInfo(() => { ChangeState(); });
    //}
    public override void OnEnter()
    {
        Debug.Log("[InitNetworkState] step 1: before InitNetworkCommand");
        this.SendCommand(new InitNetworkCommand());

        Debug.Log("[InitNetworkState] step 2: before GetSystem<IAddressableSystem>");
        var addressableSystem = this.GetSystem<IAddressableSystem>();
        if (addressableSystem == null)
        {
            Debug.LogError("[InitNetworkState] IAddressableSystem is NULL!");
            return;
        }

        Debug.Log("[InitNetworkState] step 3: before SetUpdateInfo");
        addressableSystem.SetUpdateInfo(() => { ChangeState(); });
        Debug.Log("[InitNetworkState] step 4: done");
    }

    private void ChangeState() {
        mFSM.ChangeState(LaunchStates.InitUI);
    }

    public override void OnExit() {
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}