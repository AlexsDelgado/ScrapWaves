using System;
using UnityEngine;

internal sealed class IsolatedUserSettingsPrefs : IDisposable
{
    private readonly string _previousKey;

    public IsolatedUserSettingsPrefs()
    {
        Key = UserSettingsService.PlayerPrefsKey + ".Tests." + Guid.NewGuid().ToString("N");
        _previousKey = UserSettingsService.EditorTestPlayerPrefsKey;
        UserSettingsService.EditorTestPlayerPrefsKey = Key;
    }

    public string Key { get; }

    public void Dispose()
    {
        UserSettingsService.EditorTestPlayerPrefsKey = _previousKey;
        PlayerPrefs.DeleteKey(Key);
        PlayerPrefs.Save();
    }
}
