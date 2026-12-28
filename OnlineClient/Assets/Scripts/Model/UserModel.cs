using QFramework;
using System;

[Serializable]
public class UserInfo {
    public string name;
    public int uid;
    public bool isSuperuser;
}

public interface IUserModel : IModel {
    public BindableProperty<string> Name { get; }
    public BindableProperty<string> Password { get; }
    public BindableProperty<int> Uid { get; }
    public BindableProperty<bool> IsSuperuser { get; }
    public BindableProperty<int> RememberPassword { get; }
    public BindableProperty<bool> IsCompleteGuidance { get; }
    public void SetUserInfoPart(UserInfo userInfo);
    public UserInfo GetUserInfo();
}

public class UserModel : AbstractModel, IUserModel {
    public BindableProperty<string> Name { get; } = new BindableProperty<string>();
    public BindableProperty<string> Password { get; } = new BindableProperty<string>();
    public BindableProperty<int> Uid { get; } = new BindableProperty<int>();
    public BindableProperty<int> RememberPassword { get; } = new BindableProperty<int>();
    public BindableProperty<bool> IsSuperuser { get; } = new BindableProperty<bool>();
    public BindableProperty<bool> IsCompleteGuidance { get; } = new BindableProperty<bool>();

    public UserInfo GetUserInfo() {
        UserInfo userInfo = new UserInfo();
        userInfo.uid = Uid;
        userInfo.name = Name;
        userInfo.isSuperuser = IsSuperuser;
        return userInfo;
    }

    public void SetUserInfoPart(UserInfo userInfo) {
        if (userInfo == null) {
            return;
        }
        Name.Value = userInfo.name;
        Uid.Value = userInfo.uid;
        IsSuperuser.Value = userInfo.isSuperuser;
    }

    protected override void OnInit() {
        var storage = this.GetUtility<IPlayerPrefsStorage>();
        Name.Value = storage.LoadString(PrefKeys.userName);
        Name.Register((v) => {
            if (storage.LoadInt(PrefKeys.rememberPassword) == 1) {
                storage.SaveString(PrefKeys.userName, v);
            }
        });

        Password.Value = storage.LoadString(PrefKeys.password);
        Password.Register((v) => {
            if (storage.LoadInt(PrefKeys.rememberPassword) == 1) {
                storage.SaveString(PrefKeys.password, v);
            }
        });

        RememberPassword.Value = storage.LoadInt(PrefKeys.rememberPassword);
        RememberPassword.Register(v =>
            storage.SaveInt(PrefKeys.rememberPassword, v)
        );

        IsCompleteGuidance.Value = storage.LoadInt(PrefKeys.isCompleteGuidance) == 1;
        IsCompleteGuidance.Register(v =>
            storage.SaveInt(PrefKeys.isCompleteGuidance, v ? 1 : 0)
        );

        IsSuperuser.Value = storage.LoadInt(PrefKeys.isSuperuser) == 1;
        IsSuperuser.Register(v => {
            storage.SaveInt(PrefKeys.isSuperuser, v ? 1 : 0);
            this.SendEvent<SuperuserChangedEvent>(new SuperuserChangedEvent(v));
        });
    }
}
