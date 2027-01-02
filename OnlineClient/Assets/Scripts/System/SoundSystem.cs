using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using QFramework;

public enum SoundType {
    Button_Low,
    Close,
    Lose,
    Win
}

public interface ISoundSystem : ISystem {
    public void PlayBackgroundMusic();
    public void PlaySound(SoundType type);
    public void StopAllSound();
    public void SetSound(bool isOn);
    public void SetBackgroundMusic(bool isOn);
}

public class SoundSystem : AbstractSystem, ISoundSystem {
    private string path = "Assets/Sounds/";

    public void PlaySound(SoundType soundType) {
        AudioKit.PlaySound(path + soundType.ToString() + ".wav");
    }

    public async void PlayBackgroundMusic() {
        string musicKey = path + "BackgroundMusic.wav";
        var locHandle = Addressables.LoadResourceLocationsAsync(musicKey, typeof(AudioClip));
        await locHandle.Task;
        bool exists = locHandle.Status == AsyncOperationStatus.Succeeded &&
                      locHandle.Result != null &&
                      locHandle.Result.Count > 0;
        Addressables.Release(locHandle);
        if (!exists || !AudioKit.Settings.IsMusicOn.Value) {
            return;
        }
        AudioKit.PlayMusic(musicKey);
    }

    public void StopAllSound() {
        AudioKit.StopAllSound();
    }

    public void SetBackgroundMusic(bool isOn) {
        AudioKit.Settings.IsMusicOn.Value = isOn;
        if (isOn) {
            PlayBackgroundMusic();
        }
    }

    public void SetSound(bool isOn) {
        AudioKit.Settings.IsSoundOn.Value = isOn;
    }

    protected override void OnInit() {
        this.RegisterEvent<ChangeSettingEvent>((e) => {
            SetSound(this.GetModel<ISettingsModel>().IsOnSound);
            SetBackgroundMusic(this.GetModel<ISettingsModel>().IsOnMusic);
        });
    }
}
