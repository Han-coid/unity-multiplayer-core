using UnityEngine;
using QFramework;

public class OnlineFramework : Architecture<OnlineFramework> {
    //protected override void Init() {
    //    RegisterSystem<IPlayerManagerSystem>(new PlayerManagerSystem());
    //    RegisterSystem<IWebSocketSystem>(new WebSocketSystem());
    //    RegisterSystem<INetworkSystem>(new NetworkSystem());
    //    RegisterSystem<II18NSystem>(new I18NSystem());
    //    RegisterSystem<IDataParseSystem>(new DataParseSystem());
    //    RegisterSystem<ISoundSystem>(new SoundSystem());
    //    RegisterSystem<IVibrationSystem>(new VibrationSystem());
    //    RegisterSystem<IKCPSystem>(new KCPSystem());
    //    RegisterSystem<IAddressableSystem>(new AddressableSystem());
    //    RegisterSystem<IGuidanceSystem>(new GuidanceSystem());
    //    RegisterSystem<IMatchRoomSystem>(new MatchRoomSystem());
    //    RegisterSystem<IUISystem>(new UIControllerSystem());

    //    RegisterModel<IGameModel>(new GameModel());
    //    RegisterModel<IUserModel>(new UserModel());
    //    RegisterModel<IMatchModel>(new MatchModel());
    //    RegisterModel<ISettingsModel>(new SettingsModel());
    //    RegisterModel<IRoomMsgModel>(new RoomMsgModel());
    //    RegisterModel<IInputModel>(new InputModel());

    //    RegisterUtility<IPlayerPrefsStorage>(new PlayerPrefsStorage());
    //}
    protected override void Init()
    {
        Debug.Log("[Arch] Init Start");
        RegisterSystem<IPlayerManagerSystem>(new PlayerManagerSystem());
        RegisterSystem<IWebSocketSystem>(new WebSocketSystem());
        RegisterSystem<INetworkSystem>(new NetworkSystem());
        RegisterSystem<II18NSystem>(new I18NSystem());
        RegisterSystem<IDataParseSystem>(new DataParseSystem());
        RegisterSystem<ISoundSystem>(new SoundSystem());
        RegisterSystem<IVibrationSystem>(new VibrationSystem());

        Debug.Log("[Arch] Before KCPSystem");
        #if !UNITY_WEBGL
         RegisterSystem<IKCPSystem>(new KCPSystem());
        #endif

        Debug.Log("[Arch] Before AddressableSystem");
        RegisterSystem<IAddressableSystem>(new AddressableSystem());
        Debug.Log("[Arch] After AddressableSystem");

        RegisterSystem<IGuidanceSystem>(new GuidanceSystem());
        RegisterSystem<IMatchRoomSystem>(new MatchRoomSystem());
        RegisterSystem<IMatchSyncSystem>(new MatchSyncSystem());
        RegisterSystem<IUISystem>(new UIControllerSystem());

        RegisterModel<IGameModel>(new GameModel());
        RegisterModel<IUserModel>(new UserModel());
        RegisterModel<IMatchModel>(new MatchModel());
        RegisterModel<ISettingsModel>(new SettingsModel());
        RegisterModel<IRoomMsgModel>(new RoomMsgModel());
        RegisterModel<IInputModel>(new InputModel());

        RegisterUtility<IPlayerPrefsStorage>(new PlayerPrefsStorage());
        Debug.Log("[Arch] Init Finished");
    }
}
