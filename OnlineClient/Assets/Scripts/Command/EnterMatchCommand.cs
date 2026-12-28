using UnityEngine;
using Utils;
using QFramework;

public class EnterMatchCommand : AbstractCommand {
    private readonly MatchInfo mMatchInfo;
    private readonly bool mAutoLoadScene;
    private readonly SceneID mTargetScene;

    public EnterMatchCommand(MatchInfo matchInfo, bool autoLoadScene = false, SceneID targetScene = SceneID.Game) {
        mMatchInfo = matchInfo;
        mAutoLoadScene = autoLoadScene;
        mTargetScene = targetScene;
    }

    protected override void OnExecute() {
        if (CanEnter(mMatchInfo)) {
            Debug.Log($"[EnterMatchCommand] Enter session cid={mMatchInfo.cid}");
            this.GetModel<IMatchModel>().CleanData();
            this.GetModel<IMatchModel>().SelectInfo.Value = mMatchInfo;
            this.GetModel<IGameModel>().CurGameType = GameType.Match;
            if (mAutoLoadScene) {
                this.SendCommand(new LoadSceneCommand(mTargetScene));
            }
        } else {
            Debug.LogWarning("[EnterMatchCommand] Match session has already ended.");
        }
    }

    private static bool CanEnter(MatchInfo matchInfo) {
        if (matchInfo == null) {
            return false;
        }
        return (matchInfo.startTime + matchInfo.limitTime) * 1000 > Util.GetTime();
    }
}