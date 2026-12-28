using System.Collections.Generic;
using LitJson;
using UnityEngine;

public struct AoiEnterEntry {
    public int uid;
    public Vector3 pos;
    public float rotY;
    public Vector3 velocity;
    public string name;
}

public struct AoiUpdateEntry {
    public int uid;
    public Vector3 pos;
    public float rotY;
    public Vector3 velocity;
}

/// <summary>
/// 紧凑 JSON 数组格式的 AOI 增量快照（msg_type = 10）：
/// {"msg_type":10,"cid":cid,"ts":ms,"e":[[uid,px,py,pz,ry,vx,vy,vz,name]],"u":[[uid,px,py,pz,ry,vx,vy,vz]],"l":[uid]}
/// </summary>
public class AoiSnapshotMsg {
    public int cid;
    public long timestamp;
    public readonly List<AoiEnterEntry> enter = new List<AoiEnterEntry>();
    public readonly List<AoiUpdateEntry> update = new List<AoiUpdateEntry>();
    public readonly List<int> leave = new List<int>();

    public static AoiSnapshotMsg Parse(JsonData raw) {
        var msg = new AoiSnapshotMsg {
            cid = ReadInt(raw, "cid"),
            timestamp = ReadLong(raw, "ts")
        };

        if (raw.Keys.Contains("e") && raw["e"] != null && raw["e"].IsArray) {
            JsonData arr = raw["e"];
            for (int i = 0; i < arr.Count; i++) {
                JsonData item = arr[i];
                if (item == null || !item.IsArray || item.Count < 8) {
                    continue;
                }
                msg.enter.Add(new AoiEnterEntry {
                    uid = ToInt(item[0]),
                    pos = new Vector3(ToFloat(item[1]), ToFloat(item[2]), ToFloat(item[3])),
                    rotY = ToFloat(item[4]),
                    velocity = new Vector3(ToFloat(item[5]), ToFloat(item[6]), ToFloat(item[7])),
                    name = item.Count >= 9 && item[8] != null ? item[8].ToString() : ("Player_" + ToInt(item[0]))
                });
            }
        }

        if (raw.Keys.Contains("u") && raw["u"] != null && raw["u"].IsArray) {
            JsonData arr = raw["u"];
            for (int i = 0; i < arr.Count; i++) {
                JsonData item = arr[i];
                if (item == null || !item.IsArray || item.Count < 8) {
                    continue;
                }
                msg.update.Add(new AoiUpdateEntry {
                    uid = ToInt(item[0]),
                    pos = new Vector3(ToFloat(item[1]), ToFloat(item[2]), ToFloat(item[3])),
                    rotY = ToFloat(item[4]),
                    velocity = new Vector3(ToFloat(item[5]), ToFloat(item[6]), ToFloat(item[7]))
                });
            }
        }

        if (raw.Keys.Contains("l") && raw["l"] != null && raw["l"].IsArray) {
            JsonData arr = raw["l"];
            for (int i = 0; i < arr.Count; i++) {
                msg.leave.Add(ToInt(arr[i]));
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

    private static float ToFloat(JsonData v) {
        if (v == null) return 0f;
        if (v.IsDouble) return (float)(double)v;
        if (v.IsInt) return (int)v;
        if (v.IsLong) return (long)v;
        float.TryParse(v.ToString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float r);
        return r;
    }
}
