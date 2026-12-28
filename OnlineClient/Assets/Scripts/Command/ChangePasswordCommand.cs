using System.Text;
using LitJson;
using UnityEngine;
using Utils;
using QFramework;

public class ChangePasswordCommand : AbstractCommand {
    private readonly string mPassword;

    public ChangePasswordCommand(string password) {
        mPassword = password;
    }

    protected override async void OnExecute() {
        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("password");
        w.Write(Util.GetMd5(mPassword));
        w.WriteObjectEnd();

        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var result = await this.GetSystem<INetworkSystem>().Post(
            url: this.GetSystem<INetworkSystem>().HttpBaseUrl + RequestUrl.modifyPersonalInfoUrl,
            token: this.GetModel<IGameModel>().Token.Value, bytes);
        if (result.serverCode == 200) {
            this.GetModel<IUserModel>().Password.Value = mPassword;
            this.SendEvent(new ChangePasswordResultEvent(true, 200, "Modify Successfully"));
        } else {
            string msg = result.error ?? $"Modify failed ({result.serverCode})";
            Debug.LogWarning($"[ChangePasswordCommand] {msg}");
            this.SendEvent(new ChangePasswordResultEvent(false, result.serverCode, msg));
        }
    }
}