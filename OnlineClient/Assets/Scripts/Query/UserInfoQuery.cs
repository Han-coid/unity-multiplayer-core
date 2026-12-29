using QFramework;

public class UserInfoQuery : AbstractQuery<UserInfo> {
    protected override UserInfo OnDo() {
        var info = this.GetModel<IUserModel>();
        UserInfo userInfo = new UserInfo();
        userInfo.name = info.Name.Value;
        userInfo.uid = info.Uid.Value;
        userInfo.isSuperuser = info.IsSuperuser.Value;
        return userInfo;
    }
}
