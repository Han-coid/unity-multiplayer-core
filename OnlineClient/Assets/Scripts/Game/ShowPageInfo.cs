public enum UILevelType {
    Prepare = 0,
    Main,
    UIPage,
    Popup,
    Alart,
    Debug
}

public class ShowPageInfo {
    public string pageKey;
    public bool closeOther;
    public UILevelType levelType;
    public object data;

    public ShowPageInfo(string pageKey, bool closeOther = false, UILevelType levelType = UILevelType.UIPage, object data = null) {
        this.pageKey = pageKey;
        this.closeOther = closeOther;
        this.levelType = levelType;
        this.data = data;
    }

    public ShowPageInfo(string pageKey, UILevelType levelType, object data = null) {
        this.pageKey = pageKey;
        this.closeOther = false;
        this.levelType = levelType;
        this.data = data;
    }
}