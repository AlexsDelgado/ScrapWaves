using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class MetaSaveDurabilityTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private GameObject _root;
    private SaveManager _save;
    private string _directory;
    private string _path;
    private PresentationAccessibilityState _presentation;

    [SetUp]
    public void SetUp()
    {
        _presentation = PresentationAccessibilityRuntime.Current;
        _directory = Path.Combine(Path.GetTempPath(), "ScrapWavesMetaSave-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "save.json");
        _root = new GameObject("Isolated meta save");
        _root.SetActive(false);
        _save = _root.AddComponent<SaveManager>();
        SetPath(_path);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_root);
        PresentationAccessibilityRuntime.Apply(_presentation);
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    [Test]
    public void HotEventsBatchUntilPauseAndEscapeFlushesImmediately()
    {
        WriteProfile(_path, 7);
        Invoke("Load");
        _save.ReportWeaponKill("Sword");
        _save.ReportWeaponKill("Sword");
        _save.ReportDropsLooted(3);
        _save.ReportCustomProgress("test", 1f);
        _save.AddScrap(2);

        Assert.That(Read(_path).Scrap, Is.EqualTo(7));
        Assert.That(Read(_path).WeaponKills, Is.Empty);
        Invoke("OnApplicationPause", true);

        var paused = Read(_path);
        Assert.That(paused.WeaponKills[0].Kills, Is.EqualTo(2));
        Assert.That(paused.TotalDropsLooted, Is.EqualTo(3));
        Assert.That(paused.CustomProgress[0].Key, Is.EqualTo("test"));
        Assert.That(paused.Scrap, Is.EqualTo(9));
        Assert.That(Read(_path + ".bak").Scrap, Is.EqualTo(7));

        _save.ReportRunEnded(true, 0, 0, 10f, 3);
        Assert.That(Read(_path).TotalRunsCompleted, Is.EqualTo(1));
        Assert.That(Read(_path).Scrap, Is.EqualTo(12));
        Assert.That(Read(_path + ".bak").Scrap, Is.EqualTo(9));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CorruptPrimaryIsPreservedAndValidBackupIsNotReplaced(bool hasBackup)
    {
        const string broken = "{\"Version\":4,\"Scrap\":";
        File.WriteAllText(_path, broken);
        if (hasBackup) WriteProfile(_path + ".bak", 37);
        Invoke("Load");
        int expected = hasBackup ? 37 : 0;
        Assert.That(_save.Scrap, Is.EqualTo(expected));
        Assert.That(_save.ShouldAutoPlayTutorial, Is.False);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(broken));

        _save.AddScrap(2);
        _save.SaveNow();

        Assert.That(Read(_path).Scrap, Is.EqualTo(expected + 2));
        string[] preserved = Directory.GetFiles(_directory, "save.json.corrupt-*.bak");
        Assert.That(preserved, Has.Length.EqualTo(1));
        Assert.That(File.ReadAllText(preserved[0]), Is.EqualTo(broken));
        if (hasBackup) Assert.That(Read(_path + ".bak").Scrap, Is.EqualTo(37));
    }

    [Test]
    public void FuturePrimaryRemainsUntouchedEvenIfOldBackupIsReadable()
    {
        string future = "{\"Version\":999,\"Scrap\":37,\"FutureField\":true}";
        File.WriteAllText(_path, future);
        WriteProfile(_path + ".bak", 12);
        Invoke("Load");
        _save.AddScrap(2);
        Invoke("OnApplicationQuit");
        _save.SaveNow();

        Assert.That(File.ReadAllText(_path), Is.EqualTo(future));
        Assert.That(Read(_path + ".bak").Scrap, Is.EqualTo(12));
    }

    [Test]
    public void FailedWriteKeepsPendingProgressForLaterRetry()
    {
        string missingParent = Path.Combine(_directory, "missing");
        string missingPath = Path.Combine(missingParent, "save.json");
        SetPath(missingPath);
        Invoke("Load");
        _save.AddScrap(42);
        Invoke("OnApplicationQuit");
        Assert.That(File.Exists(missingPath), Is.False);
        Directory.CreateDirectory(missingParent);

        // Flush only pending changes; do not queue another edit or force SaveNow.
        Invoke("OnApplicationQuit");
        Assert.That(Read(missingPath).Scrap, Is.EqualTo(42));
    }

    [Test]
    public void VersionlessLegacyProfilePreservesProgressAndMigrates()
    {
        File.WriteAllText(_path, "{\"Scrap\":31,\"TotalRunsCompleted\":3}");
        Invoke("Load");
        Assert.That(_save.TotalEscapes, Is.EqualTo(3));
        Assert.That(_save.ShouldAutoPlayTutorial, Is.False);
        _save.SaveNow();
        Assert.That(Read(_path).Version, Is.EqualTo(SaveData.CurrentVersion));
        Assert.That(Read(_path).Scrap, Is.EqualTo(31));
    }

    [Test]
    public void ShopPurchaseImmediatelyFlushesOtherPendingProgress()
    {
        WriteProfile(_path, 40);
        Invoke("Load");
        _save.ReportDropsLooted(3);
        Assert.That(_save.TryPurchase(new TestUnlock()), Is.True);

        var purchased = Read(_path);
        Assert.That(purchased.Scrap, Is.EqualTo(30));
        Assert.That(purchased.UnlockedIds, Does.Contain("test-item"));
        Assert.That(purchased.TotalDropsLooted, Is.EqualTo(3));
    }

    [Test]
    public void AContinuousBurstDoesNotPostponeTheFirstBatchDeadline()
    {
        WriteProfile(_path, 8);
        Invoke("Load");
        _save.AddScrap(1);
        typeof(SaveManager).GetField("_nextSaveAt", PrivateInstance).SetValue(_save, -1f);
        _save.AddScrap(1);
        Invoke("Update");

        Assert.That(Read(_path).Scrap, Is.EqualTo(10));
    }

    [Test]
    public void AdvancementQaUsesOnlyAnInMemoryCopyUntilItEnds()
    {
        WriteProfile(_path, 7);
        Invoke("Load");
        _save.DevSetAdvancement(8);
        _save.ReportDropsLooted(4);
        _save.AddScrap(100);
        _save.SaveNow();
        _save.ReportRunEnded(true, 0, 0, 1f, 5);

        Assert.That(_save.TotalEscapes, Is.EqualTo(9));
        Assert.That(_save.Scrap, Is.EqualTo(107));
        Assert.That(Read(_path).Scrap, Is.EqualTo(7));
        Assert.That(Read(_path).TotalDropsLooted, Is.Zero);

        _save.DevSetAdvancement(null);
        Assert.That(_save.TotalEscapes, Is.Zero);
        Assert.That(_save.Scrap, Is.EqualTo(7));
        _save.AddScrap(2);
        _save.SaveNow();
        Assert.That(Read(_path).Scrap, Is.EqualTo(9));
        Assert.That(Read(_path).TotalDropsLooted, Is.Zero);
    }

    private sealed class TestUnlock : IUnlockable
    {
        public string UnlockId => "test-item";
        public bool UnlockedFromStart => false;
        public UnlockRequirement Requirement { get; } = new UnlockRequirement { ScrapPrice = 10 };
    }

    private void SetPath(string file) => typeof(SaveManager).GetField("_path", PrivateInstance).SetValue(_save, file);

    private void Invoke(string method, params object[] args) =>
        typeof(SaveManager).GetMethod(method, PrivateInstance).Invoke(_save, args);

    private static SaveData Read(string file) => JsonUtility.FromJson<SaveData>(File.ReadAllText(file));

    private static void WriteProfile(string file, int scrap) =>
        File.WriteAllText(file, JsonUtility.ToJson(new SaveData { Scrap = scrap }));
}
