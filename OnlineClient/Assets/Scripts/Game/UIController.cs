using System;
using System.Collections.Generic;
using UnityEngine;
using QFramework;
using Utils;
using Cysharp.Threading.Tasks;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>
/// 通用分层 UI 容器控制器（按 Addressables 地址或自定义 pageKey 动态加载 UI 页面预制体，无内置演示页面耦合）
/// </summary>
public class UIController : PersistentMonoSingleton<UIController>, IController {
    public Transform[] levles;
    private readonly Dictionary<string, GameObject> pagesDict = new Dictionary<string, GameObject>();
    private readonly Dictionary<UILevelType, LinkedList<string>> pagesGroup =
        new Dictionary<UILevelType, LinkedList<string>>();

    protected override void Awake() {
        base.Awake();
    }

    public UniTask InitUI() {
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null) {
            this.GetSystem<IGuidanceSystem>().UIControllerCanvas = canvas;
        }
        foreach (UILevelType value in Enum.GetValues(typeof(UILevelType))) {
            pagesGroup[value] = new LinkedList<string>();
        }
        return UniTask.CompletedTask;
    }

    public void HidePage(string pageKey) {
        if (string.IsNullOrEmpty(pageKey) || !pagesDict.TryGetValue(pageKey, out var page) || page == null) {
            return;
        }
        page.SetActiveFast(false);
    }

    public void ShowPage(ShowPageInfo info) {
        ShowPageAsync(info).Forget();
    }

    public async UniTask<bool> ShowPageAsync(ShowPageInfo info) {
        if (info == null || string.IsNullOrEmpty(info.pageKey)) {
            return false;
        }

        if (levles == null || (int)info.levelType >= levles.Length || levles[(int)info.levelType] == null) {
            Debug.LogWarning($"[UIController] UILevelType {info.levelType} transform is not configured.");
            return false;
        }

        if (info.closeOther) {
            foreach (var kv in pagesDict) {
                if (kv.Value != null) {
                    kv.Value.SetActiveFast(false);
                }
            }
        }

        if (!pagesGroup.ContainsKey(info.levelType)) {
            pagesGroup[info.levelType] = new LinkedList<string>();
        }

        if (pagesDict.TryGetValue(info.pageKey, out var existing) && existing != null) {
            if (!pagesGroup[info.levelType].Contains(info.pageKey)) {
                existing.transform.SetParent(levles[(int)info.levelType], false);
                pagesGroup[GetGroupByPageKey(info.pageKey)].Remove(info.pageKey);
                pagesGroup[info.levelType].AddLast(info.pageKey);
            }
            existing.SetActiveFast(true);
            SetPageInfo(info);
            return true;
        }

        string pageAddress = ResolvePageAddress(info.pageKey);
        var handle = await this.GetSystem<IAddressableSystem>().LoadAssetAsync<GameObject>(pageAddress);
        if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null) {
            GameObject page = Instantiate(handle.Result, levles[(int)info.levelType], false);
            pagesDict[info.pageKey] = page;
            pagesGroup[info.levelType].AddLast(info.pageKey);
            SetPageInfo(info);
            return true;
        }

        Debug.LogError($"[UIController] Load UI page '{pageAddress}' failed.");
        return false;
    }

    private void SetPageInfo(ShowPageInfo info) {
        if (!pagesDict.TryGetValue(info.pageKey, out var page) || page == null) {
            return;
        }
        UIPenal panel = page.GetComponent<UIPenal>();
        if (info.data != null && panel != null) {
            panel.InitData(info.data);
        }
        page.transform.SetAsLastSibling();
    }

    private UILevelType GetGroupByPageKey(string pageKey) {
        foreach (var kv in pagesGroup) {
            if (kv.Value.Contains(pageKey)) {
                return kv.Key;
            }
        }
        return UILevelType.Main;
    }

    public void HidePageByLevel(UILevelType levelType) {
        if (!pagesGroup.TryGetValue(levelType, out var group)) {
            return;
        }
        foreach (var key in group) {
            if (pagesDict.TryGetValue(key, out var go) && go != null) {
                go.SetActiveFast(false);
            }
        }
    }

    public void DestroyPageByLevel(UILevelType levelType) {
        if (!pagesGroup.TryGetValue(levelType, out var group)) {
            return;
        }
        var keys = new List<string>(group);
        foreach (var key in keys) {
            if (pagesDict.TryGetValue(key, out var go) && go != null) {
                Destroy(go);
            }
            pagesDict.Remove(key);
            group.Remove(key);
        }
    }

    [Obsolete("Use DestroyPageByLevel(UILevelType) instead.")]
    public void DestoryPageByLevel(UILevelType levelType) {
        DestroyPageByLevel(levelType);
    }

    private static string ResolvePageAddress(string pageKey) {
        if (pageKey.Contains("/") || pageKey.EndsWith(Util.pageSuffix, StringComparison.OrdinalIgnoreCase)) {
            return pageKey;
        }
        return Util.basePageUrl + pageKey + Util.pageSuffix;
    }

    private void OnDestroy() {
        foreach (var kv in pagesDict) {
            if (kv.Value != null) {
                Destroy(kv.Value);
            }
        }
        pagesDict.Clear();
    }

    public IArchitecture GetArchitecture() {
        return OnlineFramework.Interface;
    }
}