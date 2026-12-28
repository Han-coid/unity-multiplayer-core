using System.Text;
using LitJson;
using UnityEngine;
using Utils;
using QFramework;

public class LoginCommand : AbstractCommand {
    private readonly string mUserName;
    private readonly string mPassword;
    private readonly bool mIsRemember;

    public LoginCommand(string userName, string password, bool isRemember = false) {
        mUserName = userName;
        mPassword = password;
        mIsRemember = isRemember;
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
            .Post(url: this.GetSystem<INetworkSystem>().HttpBaseUrl + RequestUrl.loginUrl, bytes);
        if (result.serverCode == 200) {
            this.GetModel<IUserModel>().RememberPassword.Value = mIsRemember ? 1 : 0;
            this.GetSystem<IDataParseSystem>().ParseSelfUserInfo(result.serverData);
            this.GetModel<IUserModel>().Password.Value = mPassword;
            this.GetSystem<IVibrationSystem>().Haptic();
            this.SendCommand<RecodeLoginCommand>();
            this.SendEvent<LoginSuccEvent>();
        } else {
            string msg = result.serverCode == 423 ? "Password Error"
                : (result.serverCode == 404 ? "User not registered" : (result.error ?? "Login failed"));
            Debug.LogWarning($"[LoginCommand] {msg} ({result.serverCode})");
            this.SendEvent(new LoginFailEvent(result.serverCode, msg));
        }
    }
}