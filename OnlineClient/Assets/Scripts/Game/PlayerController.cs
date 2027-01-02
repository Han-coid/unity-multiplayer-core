using UnityEngine;
using QFramework;

/// <summary>
/// 通用联机实体生成器基类：负责根据业务传入的 mPlayerPrefab（未赋值时自动创建空 MPlayer 节点）生成本地与远端同步实体
/// </summary>
public class PlayerController : MonoBehaviour, IController {
    public MPlayer mPlayerPrefab;
    public bool autoSpawnSelfOnEnable = false;

    protected virtual void Awake() {
        this.RegisterEvent<MakeNewPlayerEvent>(OnMakeNewPlayer).UnRegisterWhenGameObjectDestroyed(gameObject);
        this.RegisterEvent<PeerControllerEvent>(OnPeerController).UnRegisterWhenGameObjectDestroyed(gameObject);
    }

    protected virtual void OnEnable() {
        if (autoSpawnSelfOnEnable) {
            SpawnSelfPlayer(Vector3.zero, Quaternion.identity);
        }
    }

    public virtual MPlayer SpawnSelfPlayer(Vector3 position, Quaternion rotation) {
        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        if (playerMgr.SelfPlayer != null) {
            return playerMgr.SelfPlayer;
        }

        MPlayer selfPlayer = CreatePlayerInstance($"SelfPlayer_{this.GetModel<IUserModel>().Uid.Value}", position, rotation);
        selfPlayer.userInfo = this.SendQuery(new UserInfoQuery());
        playerMgr.SelfPlayer = selfPlayer;
        return selfPlayer;
    }

    protected virtual void OnMakeNewPlayer(MakeNewPlayerEvent e) {
        var playerMgr = this.GetSystem<IPlayerManagerSystem>();
        int peerUid = e.playerCreateMsg.userInfo.uid;
        if (peerUid == this.GetModel<IUserModel>().Uid.Value) {
            return;
        }

        Quaternion spawnRot = Quaternion.Euler(e.playerCreateMsg.rot);
        long ts = e.playerCreateMsg.timestamp > 0
            ? e.playerCreateMsg.timestamp
            : Utils.Util.GetTime();

        if (playerMgr.peers.TryGetValue(peerUid, out var existingPeer) && existingPeer != null) {
            existingPeer.userInfo = e.playerCreateMsg.userInfo;
            existingPeer.transform.SetPositionAndRotation(e.playerCreateMsg.pos, spawnRot);
            existingPeer.lastRecvStatusStamp = ts;
            return;
        }

        MPlayer peerPlayer = CreatePlayerInstance($"PeerPlayer_{peerUid}", e.playerCreateMsg.pos, spawnRot);
        peerPlayer.userInfo = e.playerCreateMsg.userInfo;
        peerPlayer.lastRecvStatusStamp = ts;
        playerMgr.peers[peerUid] = peerPlayer;
    }

    public virtual MPlayer CreatePlayerInstance(string objName, Vector3 pos, Quaternion rot) {
        return CreatePlayerInstance(objName, pos, rot, transform);
    }

    public virtual MPlayer CreatePlayerInstance(string objName, Vector3 pos, Quaternion rot, Transform parent) {
        Transform targetParent = parent != null ? parent : transform;
        if (mPlayerPrefab != null) {
            MPlayer instance = Instantiate(mPlayerPrefab, pos, rot, targetParent);
            instance.name = objName;
            instance.gameObject.SetActive(true);
            return instance;
        }

        GameObject go = new GameObject(objName);
        go.transform.SetParent(targetParent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        return go.AddComponent<MPlayer>();
    }

    protected virtual void OnPeerController(PeerControllerEvent e) {
        this.SendCommand(new ExecuteOperateCommand(
            e.playerOperatMsg.uid,
            e.playerOperatMsg.controllerType,
            e.playerOperatMsg.value,
            e.playerOperatMsg.payload));
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}