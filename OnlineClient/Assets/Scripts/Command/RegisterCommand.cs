using System.Text;
using LitJson;
using UnityEngine;
using Utils;
using QFramework;

public class RegisterCommand : AbstractCommand {
    private readonly string mUserName;
    private readonly string mPassword;

    public RegisterCommand(string userName, string password) {
        mUserName = userName;
        mPassword = password;
    }

    protected override async void OnExecute() {
        StringBuilder sb = new StringBuilder();
        JsonWriter w = new JsonWriter(sb);
        w.WriteObjectStart();
        w.WritePropertyName("UserName");
        w.Write(mUserName);
        w.WritePropertyName("Password");
        w.Write(Util.GetMd5(mPassword));
        w.WriteObjectEnd();

        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var result = await this.GetSystem<INetworkSystem>()
            .Post(url: this.GetSystem<INetworkSystem>().HttpBaseUrl + RequestUrl.registerUrl, bytes);
        if (result.serverCode == 200) {
            this.GetSystem<IDataParseSystem>().ParseSelfUserInfo(result.serverData);
            this.GetModel<IUserModel>().Password.Value = mPassword;
            this.GetSystem<IVibrationSystem>().Haptic();
            this.SendCommand<RecodeLoginCommand>();
            this.SendEvent<RegisterSuccEvent>();
        } else {
            string msg = result.serverCode == 423 ? "User already registered"
                : (result.serverCode == 425 ? "Invalid format" : (result.error ?? "Register failed"));
            Debug.LogWarning($"[RegisterCommand] {msg} ({result.serverCode})");
            this.SendEvent(new RegisterFailEvent(result.serverCode, msg));
        }
    }
}