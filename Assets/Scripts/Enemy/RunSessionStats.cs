using System;

/// <summary>
/// Estadísticas de la partida actual: tiempo transcurrido y bosses derrotados.
/// </summary>
public static class RunSessionStats
{
    static float _runStartTime;
    static int _bossKills;
    static float _firstBossDefeatedAt;

    public static int BossKills => _bossKills;
    public static float? SecondsSinceFirstBossDefeat => _bossKills == 0 || TutorialDirector.IsActive
        ? null : UnityEngine.Mathf.Max(0f, ElapsedSeconds - _firstBossDefeatedAt);

    public static float ElapsedSeconds => TutorialDirector.IsActive ? 0f : UnityEngine.Time.time - _runStartTime;

    public static void Reset()
    {
        _runStartTime = UnityEngine.Time.time;
        _bossKills = 0;
        _firstBossDefeatedAt = 0f;
        RunCombatStats.Reset();
    }

    public static void RegisterBossKill()
    {
        if (_bossKills == 0) _firstBossDefeatedAt = ElapsedSeconds;
        _bossKills++;
    }

    public static string FormatTime(float seconds)
    {
        if (seconds < 0f)
            seconds = 0f;

        int total = (int)seconds;
        int minutes = total / 60;
        int secs = total % 60;
        return $"{minutes:00}:{secs:00}";
    }

    public static string FormatElapsed() => FormatTime(ElapsedSeconds);
}
