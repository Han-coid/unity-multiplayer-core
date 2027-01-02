using System;
using QFramework;
using Cysharp.Threading.Tasks;

public interface IUISystem : ISystem {
    void ShowPage(ShowPageInfo info);
    UniTask<bool> ShowPageAsync(ShowPageInfo info);
    void HidePage(string pageKey);
    void HidePageByLevel(UILevelType levelType);
    void DestroyPageByLevel(UILevelType levelType);
    [Obsolete("Use DestroyPageByLevel(UILevelType) instead.")]
    void DestoryPageByLevel(UILevelType levelType);
    UniTask InitUI();
}

public class UIControllerSystem : AbstractSystem, IUISystem {
    public void ShowPage(ShowPageInfo info) {
        if (UIController.Instance != null) {
            UIController.Instance.ShowPage(info);
        }
    }

    public UniTask<bool> ShowPageAsync(ShowPageInfo info) {
        if (UIController.Instance != null) {
            return UIController.Instance.ShowPageAsync(info);
        }
        return UniTask.FromResult(false);
    }

    public void HidePage(string pageKey) {
        if (UIController.Instance != null) {
            UIController.Instance.HidePage(pageKey);
        }
    }

    public void HidePageByLevel(UILevelType levelType) {
        if (UIController.Instance != null) {
            UIController.Instance.HidePageByLevel(levelType);
        }
    }

    public void DestroyPageByLevel(UILevelType levelType) {
        if (UIController.Instance != null) {
            UIController.Instance.DestroyPageByLevel(levelType);
        }
    }

    [Obsolete("Use DestroyPageByLevel(UILevelType) instead.")]
    public void DestoryPageByLevel(UILevelType levelType) {
        DestroyPageByLevel(levelType);
    }

    public UniTask InitUI() {
        if (UIController.Instance != null) {
            return UIController.Instance.InitUI();
        }
        return UniTask.CompletedTask;
    }

    protected override void OnInit() {
    }
}