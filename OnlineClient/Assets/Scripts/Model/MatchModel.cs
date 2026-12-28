using System.Collections.Generic;
using QFramework;
using Utils;

public class MatchInfo {
    public string name;
    public int cid;
    public int sceneId;
    public int limitTime;
    public long startTime;
    public long enrollTime;
}

public class MatchRankInfo {
    public string name;
    public int uid;
    public int rank;
    public int completeTime;
}

public class MatchRoomMemberInfo {
    public string memberName;
    public bool isHouseOwner;
    public int uid;
    public int index;
}

public interface IMatchModel : IModel {
    public Dictionary<int, MatchInfo> MatchDic { get; set; }
    public BindableProperty<MatchInfo> SelectInfo { get; set; }
    public List<MatchRankInfo> MatchRankList { get; set; }
    public BindableProperty<bool> IsComplete { get; }
    public BindableProperty<int> CompleteTime { get; }
    public BindableProperty<long> StartTime { get; }
    public BindableProperty<long> EndTime { get; }
    public BindableProperty<bool> IsArriveLimitTime { get; }
    public bool IsStartGame { get; }
    public bool IsEndGame { get; }
    public bool InGame { get; }
    public BindableProperty<string> RoomId { get; }
    public Dictionary<int, MatchRoomMemberInfo> MemberInfoDic { get; set; }
    public bool IsHouseOwner { get; set; }
    public int GetCompleteTime();
    public void CleanData();
}

public class MatchModel : AbstractModel, IMatchModel {
    public Dictionary<int, MatchInfo> MatchDic { get; set; } = new Dictionary<int, MatchInfo>();
    public BindableProperty<MatchInfo> SelectInfo { get; set; } = new BindableProperty<MatchInfo>();
    public List<MatchRankInfo> MatchRankList { get; set; } = new List<MatchRankInfo>();

    public BindableProperty<bool> IsComplete { get; } = new BindableProperty<bool>();
    public BindableProperty<int> CompleteTime { get; } = new BindableProperty<int>();
    public BindableProperty<long> StartTime { get; } = new BindableProperty<long>();
    public BindableProperty<long> EndTime { get; } = new BindableProperty<long>();
    public BindableProperty<bool> IsArriveLimitTime { get; } = new BindableProperty<bool>();

    public bool IsStartGame {
        get { return StartTime * 1000 <= Util.GetTime(); }
    }

    public bool IsEndGame {
        get { return IsComplete || IsArriveLimitTime; }
    }

    public bool InGame {
        get { return IsStartGame && !IsEndGame; }
    }

    public BindableProperty<string> RoomId { get; } = new BindableProperty<string>();

    public Dictionary<int, MatchRoomMemberInfo> MemberInfoDic { get; set; } =
        new Dictionary<int, MatchRoomMemberInfo>();

    public bool IsHouseOwner { get; set; } = false;

    public void CleanData() {
        IsComplete.Value = false;
        IsArriveLimitTime.Value = false;
    }

    public int GetCompleteTime() {
        if (IsComplete.Value && SelectInfo.Value != null) {
            int elapsed = (int)(EndTime - SelectInfo.Value.startTime);
            return elapsed > 0 ? elapsed : 1;
        }
        return -1;
    }

    protected override void OnInit() {
        EndTime.Register((v) => {
            IsComplete.Value = true;
            this.SendEvent(new CompleteMatchEvent());
        });
        IsArriveLimitTime.Register((v) => {
            if (v) {
                this.SendEvent(new CompleteMatchEvent());
            }
        });
        SelectInfo.Register((v) => {
            if (v != null) {
                StartTime.Value = v.startTime;
            }
        });
    }
}
