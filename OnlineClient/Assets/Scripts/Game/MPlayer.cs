using System;
using System.Collections;
using UnityEngine;
using Utils;
using QFramework;

/// <summary>
/// 通用联机同步实体基类（无任何具体玩法/几何外观/技能演示绑定）：
/// - 负责远端位置、旋转、三维速度的平滑插值与超时剔除
/// - 提供虚方法供业务子类重写移动输入、动作触发与自定义负载（Custom payload）处理
/// </summary>
public class MPlayer : MonoBehaviour, IController {
    public UserInfo userInfo = new UserInfo();
    public Rigidbody rig;

    // 通用输入与状态字段（供业务子类自由消费）
    public float vInput;
    public float hInput;
    public bool isLockSpeed = false;

    // 网络同步与超时剔除
    public long lastRecvStatusStamp = 0;
    protected float smoothSpeed = 10f;
    private Coroutine _syncCor;
    private Vector3 _velRef = Vector3.zero;

    protected IGameModel gameModel;
    protected IPlayerManagerSystem playerManager;

    public event Action<ControllerType, int, string> OperateReceived;
    public event Action<int, string> CustomOperateReceived;

    protected virtual void Awake() {
        gameModel = this.GetModel<IGameModel>();
        playerManager = this.GetSystem<IPlayerManagerSystem>();
        if (rig == null) {
            rig = GetComponent<Rigidbody>();
        }
    }

    public virtual void ConfirmStatus(PlayerStateMsg playerStateMsg) {
    }

    protected virtual void FixedUpdate() {
        bool isSelf = playerManager != null && playerManager.SelfPlayer == this;
        if (!isSelf && gameModel != null && gameModel.CurGameType == GameType.Match && lastRecvStatusStamp != 0) {
            // AOI_NEAREST / TURN_BASED / AUTHORITATIVE_TICK / LOCKSTEP 豁免客户端 MaxSyncDelay 自动销毁
            var syncMode = gameModel.SyncMode.Value;
            if (syncMode != MatchSyncMode.AoiNearest &&
                syncMode != MatchSyncMode.TurnBased &&
                syncMode != MatchSyncMode.AuthoritativeTick &&
                syncMode != MatchSyncMode.Lockstep) {
                if (Util.GetTime() - lastRecvStatusStamp > gameModel.MaxSyncDelay) {
                    playerManager.RemovePlayer(userInfo.uid);
                }
            }
        }
    }

    public virtual void OnOperate(ControllerType controllerType, int value, string payload) {
        switch (controllerType) {
            case ControllerType.Horizontal:
                hInput = value;
                break;
            case ControllerType.Vertical:
                vInput = value;
                break;
            case ControllerType.Custom:
                OnCustomOperate(value, payload);
                break;
        }
        OperateReceived?.Invoke(controllerType, value, payload);
    }

    public virtual void OnCustomOperate(int opCode, string payload) {
        CustomOperateReceived?.Invoke(opCode, payload);
    }

    public virtual void AdjustState(Vector3 pos, Vector3 eulerRot, Vector3 velocity) {
        if (this == null || isLockSpeed) {
            return;
        }

        if (_syncCor != null) {
            StopCoroutine(_syncCor);
        }

        _syncCor = StartCoroutine(InterpolateRemoteState(pos, Quaternion.Euler(eulerRot), velocity));
        lastRecvStatusStamp = Util.GetTime();
    }

    private IEnumerator InterpolateRemoteState(Vector3 targetPos, Quaternion targetRot, Vector3 targetVel) {
        float duration = Mathf.Max(0.05f, gameModel != null ? gameModel.SendMsgOffTime.Value : 0.1f);
        Vector3 startPos = transform.position;
        Quaternion startRot = transform.rotation;
        float elapsed = 0f;
        while (elapsed < duration) {
            yield return null;
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            transform.position = Vector3.Lerp(startPos, targetPos, t);
            transform.rotation = Quaternion.Slerp(startRot, targetRot, t);
            if (rig != null && !rig.isKinematic) {
                rig.velocity = Vector3.SmoothDamp(rig.velocity, targetVel, ref _velRef, 0.05f);
            }
        }
        transform.SetPositionAndRotation(targetPos, targetRot);
        _syncCor = null;
    }

    public virtual void DestroySelf() {
        if (_syncCor != null) {
            StopCoroutine(_syncCor);
            _syncCor = null;
        }
        Destroy(gameObject);
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}