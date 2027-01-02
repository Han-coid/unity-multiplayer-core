using System.Collections.Generic;
using System.Globalization;
using LitJson;
using UnityEngine;

public struct AuthPlayerSnapshotEntry {
    public int uid;
    public Vector3 pos;
    public float yaw;
    public Vector3 velocity;
    public int hp;
    public int flags;
}

/// <summary>
/// 服务端权威快照消息（msg_type = 16 / AuthSnapshot）：
/// {"msg_type":16,"cid":1,"tick":120,"ts":ms,"ack":{"1":45,"2":42},"p":[[uid,px,py,pz,yaw,vx,vy,vz,hp,flags],...]}
/// </summary>
public class AuthSnapshotMsg {
    public int cid;
    public long tick;
    public long timestamp;
    public readonly Dictionary<int, long> ackByUid = new Dictionary<int, long>();
    public readonly List<AuthPlayerSnapshotEntry> players = new List<AuthPlayerSnapshotEntry>();

    public static AuthSnapshotMsg Parse(JsonData raw) {
        var msg = new AuthSnapshotMsg {
            cid = ReadInt(raw, "cid"),
            tick = ReadLong(raw, "tick"),
            timestamp = ReadLong(raw, "ts")
        };

        if (raw.Keys.Contains("ack") && raw["ack"] != null && raw["ack"].IsObject) {
            JsonData ackObj = raw["ack"];
            foreach (string key in ackObj.Keys) {
                if (int.TryParse(key, out int uid)) {
                    msg.ackByUid[uid] = ToLong(ackObj[key]);
                }
            }
        }

        if (raw.Keys.Contains("p") && raw["p"] != null && raw["p"].IsArray) {
            JsonData arr = raw["p"];
            for (int i = 0; i < arr.Count; i++) {
                JsonData item = arr[i];
                if (item == null || !item.IsArray || item.Count < 10) {
                    continue;
                }
                msg.players.Add(new AuthPlayerSnapshotEntry {
                    uid = ToInt(item[0]),
                    pos = new Vector3(ToFloat(item[1]), ToFloat(item[2]), ToFloat(item[3])),
                    yaw = ToFloat(item[4]),
                    velocity = new Vector3(ToFloat(item[5]), ToFloat(item[6]), ToFloat(item[7])),
                    hp = ToInt(item[8]),
                    flags = ToInt(item[9])
                });
            }
        }

        return msg;
    }

    private static int ReadInt(JsonData d, string key) => d.Keys.Contains(key) ? ToInt(d[key]) : 0;
    private static long ReadLong(JsonData d, string key) => d.Keys.Contains(key) ? ToLong(d[key]) : 0L;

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

    private static float ToFloat(JsonData v) {
        if (v == null) return 0f;
        if (v.IsDouble) return (float)(double)v;
        if (v.IsInt) return (int)v;
        if (v.IsLong) return (long)v;
        float.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float r);
        return r;
    }
}

public class AuthSnapshotReceivedEvent {
    public AuthSnapshotMsg snapshot;
    public int reconciliationCount;
    public float lastReconcileError;

    public AuthSnapshotReceivedEvent(AuthSnapshotMsg snapshot, int reconciliationCount, float lastReconcileError) {
        this.snapshot = snapshot;
        this.reconciliationCount = reconciliationCount;
        this.lastReconcileError = lastReconcileError;
    }
}
