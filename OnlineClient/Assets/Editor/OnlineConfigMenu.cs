using System.IO;
using UnityEditor;
using UnityEngine;

public static class OnlineConfigMenu {
    private const string AssetPath = "Assets/Resources/OnlineConfig.asset";

    [MenuItem("OnlineFramework/Create or Select OnlineConfig")]
    public static void CreateOrSelectOnlineConfig() {
        var existing = AssetDatabase.LoadAssetAtPath<OnlineConfig>(AssetPath);
        if (existing != null) {
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
            Debug.Log($"[OnlineFramework] Selected existing config: {AssetPath}");
            return;
        }

        string dir = Path.GetDirectoryName(AssetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) {
            Directory.CreateDirectory(dir);
        }

        var config = ScriptableObject.CreateInstance<OnlineConfig>();
        AssetDatabase.CreateAsset(config, AssetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = config;
        EditorGUIUtility.PingObject(config);
        Debug.Log($"[OnlineFramework] Created default OnlineConfig at: {AssetPath}");
    }
}
