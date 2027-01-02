using System.Collections.Generic;
using LitJson;

public struct LockstepInitPlayer {
    public int uid;
    public int xMilli;
    public int zMilli;
}

public struct LockstepPlayerInput {
    public int uid;
    public int ixMilli;
    public int izMilli;
    public int btns;
    public int opCode;
    public string payload;
}

/// <summary>
/// 帧同步下行消息（msg_type = 13 / LockstepFrame）：
/// - 单帧格式：{"msg_type":13,"cid":1,"f":105,"in":[[uid,ix,iz,btns,opCode,payload],...]}
/// - 追帧批包：{"msg_type":13,"cid":1,"catchup":true,"seed":...,"hz":20,"latest":120,"frames":[...]}
/// </summary>
public class LockstepFrameMsg {
    public int cid;
    public int frameId;
    public int seed;
    public int logicHz;
    public bool isCatchupBatch;
    public int latestServerFrame;
    public readonly List<LockstepInitPlayer> initPlayers = new List<LockstepInitPlayer>();
    public readonly List<LockstepPlayerInput> inputs = new List<LockstepPlayerInput>();
    public readonly List<LockstepFrameMsg> batchFrames = new List<LockstepFrameMsg>();

    public static LockstepFrameMsg Parse(JsonData raw) {
        var msg = new LockstepFrameMsg {
            cid = ReadInt(raw, "cid"),
            frameId = ReadInt(raw, "f"),
            seed = ReadInt(raw, "seed"),
            logicHz = ReadInt(raw, "hz"),
            isCatchupBatch = raw.Keys.Contains("catchup") && raw["catchup"] != null && (bool)raw["catchup"],
            latestServerFrame = ReadInt(raw, "latest")
        };

        if (msg.isCatchupBatch && raw.Keys.Contains("frames") && raw["frames"] != null && raw["frames"].IsArray) {
            JsonData arr = raw["frames"];
            for (int i = 0; i < arr.Count; i++) {
                if (arr[i] != null && arr[i].IsObject) {
                    msg.batchFrames.Add(Parse(arr[i]));
                }
            }
            return msg;
        }

        if (raw.Keys.Contains("init") && raw["init"] != null && raw["init"].IsArray) {
            JsonData initArr = raw["init"];
            for (int i = 0; i < initArr.Count; i++) {
                JsonData item = initArr[i];
                if (item == null || !item.IsArray || item.Count < 3) continue;
                msg.initPlayers.Add(new LockstepInitPlayer {
                    uid = ToInt(item[0]),
                    xMilli = ToInt(item[1]),
                    zMilli = ToInt(item[2])
                });
            }
        }

        if (raw.Keys.Contains("in") && raw["in"] != null && raw["in"].IsArray) {
            JsonData inArr = raw["in"];
            for (int i = 0; i < inArr.Count; i++) {
                JsonData item = inArr[i];
                if (item == null || !item.IsArray || item.Count < 4) continue;
                msg.inputs.Add(new LockstepPlayerInput {
                    uid = ToInt(item[0]),
                    ixMilli = ToInt(item[1]),
                    izMilli = ToInt(item[2]),
                    btns = ToInt(item[3]),
                    opCode = item.Count >= 5 ? ToInt(item[4]) : 0,
                    payload = item.Count >= 6 && item[5] != null ? item[5].ToString() : ""
                });
            }
        }

        return msg;
    }

    private static int ReadInt(JsonData d, string key) => d.Keys.Contains(key) ? ToInt(d[key]) : 0;

    private static int ToInt(JsonData v) {
        if (v == null) return 0;
        if (v.IsInt) return (int)v;
        if (v.IsLong) return (int)(long)v;
        int.TryParse(v.ToString(), out int r);
        return r;
    }
}

public class LockstepFrameSteppedEvent {
    public int frameId;
    public int stateHash;
    public bool isCatchingUp;

    public LockstepFrameSteppedEvent(int frameId, int stateHash, bool isCatchingUp) {
        this.frameId = frameId;
        this.stateHash = stateHash;
        this.isCatchingUp = isCatchingUp;
    }
}
