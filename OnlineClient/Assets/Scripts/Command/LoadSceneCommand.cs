using UnityEngine.SceneManagement;
using QFramework;
using Utils;

public class LoadSceneCommand : AbstractCommand {
    private readonly SceneID mSceneID;
    private readonly string mSceneName;

    public LoadSceneCommand(SceneID sceneID) {
        mSceneID = sceneID;
        mSceneName = null;
    }

    public LoadSceneCommand(string sceneName) {
        mSceneName = sceneName;
    }

    protected override void OnExecute() {
        var gameModel = this.GetModel<IGameModel>();
        if (gameModel.SceneLoading.Value) {
            return;
        }
        gameModel.SceneLoading.Value = true;
        gameModel.SceneLoaded.Value = false;

        if (!string.IsNullOrEmpty(mSceneName)) {
            SceneManager.LoadScene(mSceneName);
        } else {
            gameModel.LoadingTargetSceneID.Value = mSceneID;
            SceneManager.LoadScene((int)mSceneID);
        }

        gameModel.SceneLoading.Value = false;
        gameModel.SceneLoaded.Value = true;
    }
}