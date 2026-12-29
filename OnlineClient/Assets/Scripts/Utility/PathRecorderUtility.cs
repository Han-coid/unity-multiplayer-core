public static class RequestUrl {
    public static string forcedUpdatingUrl = "v1/ForcedUpdating";
    public static string addressableUrl = "v1/AssetsUpdating";
    public static string loginUrl = "v1/Login";
    public static string configUrl = "v1/Config";
    public static string registerUrl = "v1/Register";
    public static string recodeLogin = "v2/UserInfo/recodeLogin";
    public static string modifyPersonalInfoUrl = "v2/UserInfo/ModifyPassword";
    public static string getUserInfo = "v2/UserInfo/GetUser";
    public static string enterRoomUrl = "v2/Game/EnterGame";
    public static string matchMapUrl = "v2/Match/Map";
    public static string matchResultUrl = "v2/Match/Result";
    public static string kcpServerUrl = "v2/KCP/RttServer";
    public static string kcpMatchRoomUrl = "v2/KCP/MatchRoom";

    public static string matchRoomWSUrl = "websocket/MatchRoomWebSocket";
    public static string matchWSUrl = "websocket/MatchWebSocket";
    public static int matchKCPPort = 50001;
    public static int matchRoomKCPPort = 50002;
}

public static class PrefKeys {
    public const string lastLogNid = "lastLogNid";
    public const string userName = "userName";
    public const string password = "password";
    public const string rememberPassword = "rememberPassword";
    public const string isCompleteGuidance = "isCompleteGuidance";
    public const string isUseKeyboard = "isUseKeyboard";
    public const string isSuperuser = "isSuperuser";
}
