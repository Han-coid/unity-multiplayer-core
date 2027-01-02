using LitJson;
using UnityEngine;
using Utils;
using QFramework;
using UnityEngine.ResourceManagement.AsyncOperations;

public class EnableStandAloneCommand : AbstractCommand {
    protected override async void OnExecute() {
        this.GetModel<IGameModel>().StandAlone.Value = true;
        var obj = await this.GetSystem<IAddressableSystem>()
            .LoadAssetAsync<TextAsset>(Util.baseStandAlone + Util.standAloneLogin);
        if (obj.Status == AsyncOperationStatus.Succeeded && obj.Result != null) {
            JsonData data = JsonMapper.ToObject(obj.Result.text);
            this.GetModel<IGameModel>().Token.Value = (string)data["token"];
            this.GetSystem<IDataParseSystem>().ParseSelfUserInfo(data);
            this.SendEvent<LoginSuccEvent>();
        } else {
            Debug.LogWarning($"[EnableStandAloneCommand] Failed to load '{Util.baseStandAlone + Util.standAloneLogin}' (status={obj.Status}). Build Addressables first if running in a standalone player; falling back to local guest user.");
            this.GetModel<IGameModel>().Token.Value = "standalone_guest";
            this.GetSystem<IDataParseSystem>().ParseSelfUserInfo(JsonMapper.ToObject("{\"uid\":1,\"user_name\":\"Guest\",\"token\":\"standalone_guest\"}"));
            this.SendEvent<LoginSuccEvent>();
        }
    }
}