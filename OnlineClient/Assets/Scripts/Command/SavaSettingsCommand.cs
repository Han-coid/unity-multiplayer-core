using System;
using QFramework;

/// <summary>
/// 规范命名的设置保存命令（推荐新业务使用）。
/// </summary>
public class SaveSettingsCommand : AbstractCommand {
    protected override void OnExecute() {
        this.SendEvent<ChangeSettingEvent>();
    }
}

[Obsolete("Use SaveSettingsCommand instead.")]
public class SavaSettingsCommand : SaveSettingsCommand {
}