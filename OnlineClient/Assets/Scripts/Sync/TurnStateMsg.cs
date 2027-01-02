using System.Collections.Generic;
using LitJson;

/// <summary>
/// 回合状态快照消息（msg_type = 11 / TurnState）：
/// {"msg_type":11,"cid":1,"turn_no":3,"active_uid":2,"order":[1,2],"deadline_ms":...,"remain_ms":...,"reason":"turn_advance"}
/// </summary>
public class TurnStateMsg {
    public int cid;
    public int turnNo;
    public int activeUid;
    public readonly List<int> order = new List<int>();
    public long deadlineMs;
    public long remainMs;
    public string reason = "";
    public long timestamp;

    public static TurnStateMsg Parse(JsonData raw) {
        var msg = new TurnStateMsg {
            cid = ReadInt(raw, "cid"),
            turnNo = ReadInt(raw, "turn_no"),
            activeUid = ReadInt(raw, "active_uid"),
            deadlineMs = ReadLong(raw, "deadline_ms"),
            remainMs = ReadLong(raw, "remain_ms"),
            reason = raw.Keys.Contains("reason") && raw["reason"] != null ? raw["reason"].ToString() : "",
            timestamp = ReadLong(raw, "timestamp")
        };

        if (raw.Keys.Contains("order") && raw["order"] != null && raw["order"].IsArray) {
            JsonData arr = raw["order"];
            for (int i = 0; i < arr.Count; i++) {
                msg.order.Add(ToInt(arr[i]));
            }
        }

        return msg;
    }

    private static int ReadInt(JsonData d, string key) {
        return d.Keys.Contains(key) ? ToInt(d[key]) : 0;
    }

    private static long ReadLong(JsonData d, string key) {
        return d.Keys.Contains(key) ? ToLong(d[key]) : 0L;
    }

    private static int ToInt(JsonData v) {
        if (v == null) return 0;
        if (v.IsInt) return (int)v;
        if (v.IsLong) return (int)(long)v;
        int.TryParse(v.ToString(), out int r);
        return r;
    }

    private static long ToLong(JsonData v) {
        if (v == null) return 0L;
        if (v.IsLong) return (long)v;
        if (v.IsInt) return (int)v;
        long.TryParse(v.ToString(), out long r);
        return r;
    }
}

public class TurnStateChangedEvent {
    public TurnStateMsg state;
    public bool isMyTurn;

    public TurnStateChangedEvent(TurnStateMsg state, bool isMyTurn) {
        this.state = state;
        this.isMyTurn = isMyTurn;
    }
}
