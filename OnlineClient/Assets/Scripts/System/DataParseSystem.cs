using System;
using System.Globalization;
using UnityEngine;
using QFramework;
using LitJson;

public interface IDataParseSystem : ISystem {
    public void ParseConfig(JsonData jsonData);
    public void ParseSelfUserInfo(JsonData jsonData);
    public UserInfo ParseUserInfo(JsonData jsonData);
    public void ParseMatchMapData(JsonData jsonData);
    public void ParseSelectMatch(JsonData jsonData);
    public void ParseMatchRank(JsonData data);
    public PlayerCreateMsg ParsePlayerCreateMsg(JsonData jsonData);
    public PlayerStateMsg ParsePlayerStateMsg(JsonData jsonData);
    public PlayerOperatMsg ParsePlayerOperatMsg(JsonData jsonData);
    public PlayerDelMsg ParsePlayerDelMsg(JsonData jsonData);
    public PlayerCompleteMsg ParsePlayerCompleteMsg(JsonData jsonData);
}

public class DataParseSystem : AbstractSystem, IDataParseSystem {
    public void ParseConfig(JsonData jsonData) {
        if (jsonData == null) {
            return;
        }
        var gameModel = this.GetModel<IGameModel>();
        if (jsonData.Keys.Contains("reconnection_timeout")) {
            gameModel.ReconnectionTimeout.Value = (int)jsonData["reconnection_timeout"];
        }
        if (jsonData.Keys.Contains("max_sync_delay")) {
            gameModel.MaxSyncDelay.Value = (int)jsonData["max_sync_delay"];
        }
        if (jsonData.Keys.Contains("match_start_offset")) {
            gameModel.MatchStartGameTime.Value = (int)jsonData["match_start_offset"];
        }
    }

    public void ParseSelfUserInfo(JsonData jsonData) {
        var userModel = this.GetModel<IUserModel>();
        userModel.Name.Value = (string)jsonData["user_name"];
        userModel.Uid.Value = jsonData.Keys.Contains("uid")
            ? (int)jsonData["uid"]
            : (int)jsonData["user_uid"];
        if (jsonData.Keys.Contains("is_superuser")) {
            userModel.IsSuperuser.Value = (bool)jsonData["is_superuser"];
        }
        if (jsonData.Keys.Contains("token")) {
            this.GetModel<IGameModel>().Token.Value = (string)jsonData["token"];
        }
    }

    public UserInfo ParseUserInfo(JsonData jsonData) {
        UserInfo userInfo = new UserInfo();
        userInfo.name = (string)jsonData["user_name"];
        userInfo.uid = jsonData.Keys.Contains("uid")
            ? (int)jsonData["uid"]
            : (int)jsonData["user_uid"];
        if (jsonData.Keys.Contains("is_superuser")) {
            userInfo.isSuperuser = (bool)jsonData["is_superuser"];
        }
        return userInfo;
    }

    public void ParseMatchMapData(JsonData jsonData) {
        var matchModel = this.GetModel<IMatchModel>();
        matchModel.MatchDic.Clear();
        for (int i = 0; i < jsonData.Count; i++) {
            MatchInfo info = new MatchInfo();
            info.cid = (int)jsonData[i]["cid"];
            info.name = jsonData[i].Keys.Contains("class_name")
                ? (string)jsonData[i]["class_name"]
                : (jsonData[i].Keys.Contains("name") ? (string)jsonData[i]["name"] : $"Mode {info.cid}");
            info.sceneId = jsonData[i].Keys.Contains("scene_id")
                ? (int)jsonData[i]["scene_id"]
                : (jsonData[i].Keys.Contains("map_id") ? (int)jsonData[i]["map_id"] : 0);
            info.limitTime = (int)jsonData[i]["limit_time"];
            matchModel.MatchDic[info.cid] = info;

            if (i == 0) {
                matchModel.SelectInfo.Value = info;
            }
        }
    }

    public void ParseSelectMatch(JsonData jsonData) {
        MatchInfo info = new MatchInfo();
        info.cid = (int)jsonData["cid"];
        info.name = jsonData.Keys.Contains("class_name")
            ? (string)jsonData["class_name"]
            : (jsonData.Keys.Contains("name") ? (string)jsonData["name"] : $"Session #{info.cid}");
        info.sceneId = jsonData.Keys.Contains("scene_id")
            ? (int)jsonData["scene_id"]
            : (jsonData.Keys.Contains("map_id") ? (int)jsonData["map_id"] : 0);
        info.limitTime = (int)jsonData["limit_time"];
        info.startTime = Convert.ToInt64(jsonData["start_time"].ToString());
        info.enrollTime = jsonData.Keys.Contains("enroll_time")
            ? Convert.ToInt64(jsonData["enroll_time"].ToString())
            : info.startTime;
        this.GetModel<IMatchModel>().SelectInfo.Value = info;
    }

    public void ParseMatchRank(JsonData data) {
        var matchModel = this.GetModel<IMatchModel>();
        matchModel.MatchRankList.Clear();
        JsonData jsonData = data["rank"];
        for (int i = 0; i < jsonData.Count; i++) {
            MatchRankInfo info = new MatchRankInfo();
            info.name = (string)jsonData[i]["user_name"];
            info.uid = jsonData[i].Keys.Contains("uid") ? (int)jsonData[i]["uid"] : 0;
            info.completeTime = (int)jsonData[i]["complete_time"];
            info.rank = (int)jsonData[i]["rank_num"];
            matchModel.MatchRankList.Add(info);
        }
    }

    private static float ReadFloat(JsonData jd, string key, float fallback = 0f) {
        if (jd == null || !jd.Keys.Contains(key)) {
            return fallback;
        }
        return float.Parse(jd[key].ToString(), CultureInfo.InvariantCulture);
    }

    private static Vector3 ParseVector3String(JsonData jd, string primaryKey, string fallbackKey) {
        string raw = null;
        if (jd.Keys.Contains(primaryKey)) {
            raw = (string)jd[primaryKey];
        } else if (!string.IsNullOrEmpty(fallbackKey) && jd.Keys.Contains(fallbackKey)) {
            raw = (string)jd[fallbackKey];
        }

        if (string.IsNullOrEmpty(raw)) {
            return Vector3.zero;
        }

        string[] parts = raw.Split(',');
        if (parts.Length < 3) {
            return Vector3.zero;
        }
        return new Vector3(
            float.Parse(parts[0], CultureInfo.InvariantCulture),
            float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    public PlayerCreateMsg ParsePlayerCreateMsg(JsonData jsonData) {
        PlayerCreateMsg msg = new PlayerCreateMsg();
        msg.cid = (int)jsonData["cid"];
        msg.pos = new Vector3(
            (float)Math.Round(ReadFloat(jsonData, "pos_x"), 2),
            (float)Math.Round(ReadFloat(jsonData, "pos_y"), 2),
            (float)Math.Round(ReadFloat(jsonData, "pos_z"), 2));
        msg.rot = new Vector3(
            (float)Math.Round(ReadFloat(jsonData, "rot_x"), 2),
            (float)Math.Round(ReadFloat(jsonData, "rot_y"), 2),
            (float)Math.Round(ReadFloat(jsonData, "rot_z"), 2));
        msg.velocity = ParseVector3String(jsonData, "velocity", "speed");
        msg.timestamp = Convert.ToInt64(jsonData["timestamp"].ToString());
        if (jsonData.Keys.Contains("user_info")) {
            msg.userInfo.name = (string)jsonData["user_info"]["name"];
            msg.userInfo.uid = (int)jsonData["user_info"]["uid"];
        } else {
            msg.userInfo.uid = (int)jsonData["uid"];
            msg.userInfo.name = $"Player_{msg.userInfo.uid}";
        }
        return msg;
    }

    public PlayerStateMsg ParsePlayerStateMsg(JsonData jsonData) {
        PlayerStateMsg msg = new PlayerStateMsg();
        msg.cid = (int)jsonData["cid"];
        msg.uid = (int)jsonData["uid"];
        msg.pos = new Vector3(
            (float)Math.Round(ReadFloat(jsonData, "pos_x"), 2),
            (float)Math.Round(ReadFloat(jsonData, "pos_y"), 2),
            (float)Math.Round(ReadFloat(jsonData, "pos_z"), 2));
        msg.rot = new Vector3(
            (float)Math.Round(ReadFloat(jsonData, "rot_x"), 2),
            (float)Math.Round(ReadFloat(jsonData, "rot_y"), 2),
            (float)Math.Round(ReadFloat(jsonData, "rot_z"), 2));
        msg.velocity = ParseVector3String(jsonData, "velocity", "speed");
        msg.timestamp = Convert.ToInt64(jsonData["timestamp"].ToString());
        return msg;
    }

    public PlayerOperatMsg ParsePlayerOperatMsg(JsonData jsonData) {
        PlayerOperatMsg msg = new PlayerOperatMsg();
        msg.cid = (int)jsonData["cid"];
        msg.uid = (int)jsonData["uid"];
        msg.controllerType = (ControllerType)(int)jsonData["controller_type"];
        msg.value = jsonData.Keys.Contains("value") ? (int)jsonData["value"] : 0;
        msg.payload = jsonData.Keys.Contains("payload") && jsonData["payload"] != null
            ? jsonData["payload"].ToString()
            : "";
        msg.timestamp = Convert.ToInt64(jsonData["timestamp"].ToString());
        return msg;
    }

    public PlayerDelMsg ParsePlayerDelMsg(JsonData jsonData) {
        PlayerDelMsg msg = new PlayerDelMsg();
        msg.cid = jsonData.Keys.Contains("cid") ? (int)jsonData["cid"] : 0;
        msg.uid = (int)jsonData["uid"];
        msg.timestamp = jsonData.Keys.Contains("timestamp")
            ? Convert.ToInt64(jsonData["timestamp"].ToString())
            : 0;
        return msg;
    }

    public PlayerCompleteMsg ParsePlayerCompleteMsg(JsonData jsonData) {
        PlayerCompleteMsg msg = new PlayerCompleteMsg();
        msg.cid = (int)jsonData["cid"];
        msg.completeTime = (int)jsonData["complete_time"];
        msg.uid = (int)jsonData["uid"];
        return msg;
    }

    protected override void OnInit() {
    }
}
