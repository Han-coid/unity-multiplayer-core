using UnityEngine;
using QFramework;

public abstract class UIPenal : MonoBehaviour, IController {
    public abstract void InitData(object data);

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}

/// <summary>
/// UIPenal 的规范拼写别名，新页面可直接继承 UIPanel（不破坏既有 UIPenal 预制体脚本 GUID）。
/// </summary>
public abstract class UIPanel : UIPenal {
}