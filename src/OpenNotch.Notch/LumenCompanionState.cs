// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Text.Json;

namespace OpenNotch.Notch;

/// <summary>
/// Structured, anti-spam virtual companion progression &amp; care model for Lumen.
/// Enforces meaningful cooldowns (no infinite-click leveling), rewards real productivity habits
/// (Pomodoro, Hydration, Tasks), and persists state locally in %LOCALAPPDATA%\OpenNotch\lumen-state.json.
/// </summary>
internal sealed class LumenCompanionState
{
    private static readonly int[] LevelThresholds = [0, 100, 250, 500, 900, 1500];
    private static readonly string[] LevelTitles = ["Chispa", "Aprendiz", "Compañero", "Guardián", "Mentor", "Estrella"];

    private static readonly TimeSpan PetXpCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan FeedCooldown = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan PlayCooldown = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan WaterXpCooldown = TimeSpan.FromMinutes(15);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _storagePath;

    public LumenCompanionState()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch");
        _storagePath = Path.Combine(dir, "lumen-state.json");
        LoadSafe();
    }

    public int Xp { get; private set; }
    public int Energy { get; private set; } = 85;
    public int Happiness { get; private set; } = 80;
    public int TotalPets { get; private set; }
    public int PomodorosCompleted { get; private set; }
    public int WaterCupsToday { get; private set; }
    public DateOnly LastActiveDay { get; private set; } = DateOnly.FromDateTime(DateTime.Now);
    public bool IsSleeping { get; private set; }

    private DateTimeOffset _lastPetXpUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastFeedUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastPlayUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastWaterXpUtc = DateTimeOffset.MinValue;

    public int Level
    {
        get
        {
            for (int i = LevelThresholds.Length - 1; i >= 0; i--)
            {
                if (Xp >= LevelThresholds[i])
                {
                    return i + 1;
                }
            }
            return 1;
        }
    }

    public string Title => LevelTitles[Math.Clamp(Level - 1, 0, LevelTitles.Length - 1)];

    public int CurrentLevelFloorXp => LevelThresholds[Math.Clamp(Level - 1, 0, LevelThresholds.Length - 1)];

    public int NextLevelXp => Level < LevelThresholds.Length
        ? LevelThresholds[Level]
        : LevelThresholds[^1] + ((Level - LevelThresholds.Length + 1) * 600);

    public double LevelProgressPercent
    {
        get
        {
            int span = Math.Max(1, NextLevelXp - CurrentLevelFloorXp);
            return Math.Clamp(((Xp - CurrentLevelFloorXp) / (double)span) * 100.0, 0.0, 100.0);
        }
    }

    public (string Message, bool XpAwarded, bool LeveledUp) Pet()
    {
        RollDayIfNeeded();
        IsSleeping = false;
        TotalPets++;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        TimeSpan elapsed = now - _lastPetXpUtc;
        if (elapsed < PetXpCooldown)
        {
            int waitSec = Math.Max(1, (int)Math.Ceiling((PetXpCooldown - elapsed).TotalSeconds));
            SaveSafe();
            return ($"¡Jeje, qué a gusto! ♥ (Próximo XP por mimos en {waitSec}s)", false, false);
        }

        _lastPetXpUtc = now;
        Happiness = Math.Min(100, Happiness + 8);
        bool leveledUp = AddXp(5);
        SaveSafe();

        string msg = leveledUp
            ? $"🎉 ¡Lumen subió a Nv. {Level} ({Title})! Gracias por cuidarme ✨"
            : $"¡Me encantan tus mimos! +5 XP · Felicidad {Happiness}% ♥";
        return (msg, true, leveledUp);
    }

    public (string Message, bool XpAwarded, bool LeveledUp) Feed()
    {
        RollDayIfNeeded();
        IsSleeping = false;

        if (Energy >= 92)
        {
            return ("¡Ya tengo la batería casi llena! ⚡ Guárdalo para más tarde.", false, false);
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        TimeSpan elapsed = now - _lastFeedUtc;
        if (elapsed < FeedCooldown)
        {
            int waitSec = Math.Max(1, (int)Math.Ceiling((FeedCooldown - elapsed).TotalSeconds));
            return ($"Aún estoy digiriendo mi última chispa 😋 (espera {waitSec}s)", false, false);
        }

        _lastFeedUtc = now;
        Energy = Math.Min(100, Energy + 25);
        Happiness = Math.Min(100, Happiness + 4);
        bool leveledUp = AddXp(8);
        SaveSafe();

        string msg = leveledUp
            ? $"🎉 ¡Energía al máximo y subí a Nv. {Level} ({Title})! ⚡"
            : $"¡Ñam! Chispa de energía recargada ⚡ Energía {Energy}% (+8 XP)";
        return (msg, true, leveledUp);
    }

    public (string Message, bool XpAwarded, bool LeveledUp) PlayMiniGame()
    {
        RollDayIfNeeded();
        IsSleeping = false;

        if (Energy < 20)
        {
            return ("Estoy demasiado cansado para jugar (Energía < 20%). ¡Aliméntame o échame una siesta! 😴", false, false);
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        TimeSpan elapsed = now - _lastPlayUtc;
        if (elapsed < PlayCooldown)
        {
            int waitSec = Math.Max(1, (int)Math.Ceiling((PlayCooldown - elapsed).TotalSeconds));
            return ($"¡Aún recupero el aliento del juego anterior! Próxima partida en {waitSec}s ✨", false, false);
        }

        _lastPlayUtc = now;
        Energy = Math.Max(0, Energy - 15);
        int roll = Random.Shared.Next(1, 101);
        int xpGain = roll >= 40 ? 15 : 8;
        Happiness = Math.Min(100, Happiness + (roll >= 40 ? 14 : 7));
        bool leveledUp = AddXp(xpGain);
        SaveSafe();

        string msg = leveledUp
            ? $"🎉 ¡Jugada maestra y subí a Nv. {Level} ({Title})! ✨"
            : (roll >= 40
                ? $"✨ ¡Atrapamos la chispa fugaz! +{xpGain} XP · Felicidad {Happiness}%"
                : $"😄 ¡Casi! La chispa rebotó por el notch (+{xpGain} XP)");
        return (msg, true, leveledUp);
    }

    public string ToggleNap()
    {
        RollDayIfNeeded();
        IsSleeping = !IsSleeping;
        SaveSafe();
        return IsSleeping
            ? "Zzz... echando una siesta tranquila (recupero energía poco a poco) 💤"
            : "¡Buenos días! Ya estoy despierto y listo para acompañarte ☀";
    }

    public (string Message, bool LeveledUp) RecordHydrationHabit()
    {
        RollDayIfNeeded();
        IsSleeping = false;
        WaterCupsToday++;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (WaterCupsToday <= 8 && (now - _lastWaterXpUtc) >= WaterXpCooldown)
        {
            _lastWaterXpUtc = now;
            Energy = Math.Min(100, Energy + 6);
            Happiness = Math.Min(100, Happiness + 6);
            bool leveledUp = AddXp(15);
            SaveSafe();
            string msg = leveledUp
                ? $"💧 ¡+1 vaso y subí a Nv. {Level} ({Title})! Gran hábito 🎉"
                : $"💧 ¡Genial! +1 vaso registrado (+15 XP por hidratación real)";
            return (msg, leveledUp);
        }

        SaveSafe();
        return ("💧 ¡+1 vaso registrado! Sigue hidratándote bien (el XP por agua tiene espera anti-spam).", false);
    }

    public (string Message, bool LeveledUp) RecordPomodoroCompletion()
    {
        RollDayIfNeeded();
        IsSleeping = false;
        PomodorosCompleted++;
        Happiness = Math.Min(100, Happiness + 15);
        Energy = Math.Max(10, Energy - 5);
        bool leveledUp = AddXp(35);
        SaveSafe();

        string msg = leveledUp
            ? $"🍅🎉 ¡Pomodoro completado y subí a Nv. {Level} ({Title})! (+35 XP)"
            : $"🍅 ¡Sesión Pomodoro completada! +35 XP · Tómate un descanso breve ✨";
        return (msg, leveledUp);
    }

    /// <summary>
    /// Called every 30 seconds by a lightweight timer: regenerates energy while sleeping
    /// or gently ticks down energy while awake so care feels alive.
    /// </summary>
    public void TickVitality(bool isPlayingMedia)
    {
        RollDayIfNeeded();
        if (IsSleeping)
        {
            if (Energy < 100)
            {
                Energy = Math.Min(100, Energy + 4);
                SaveSafe();
            }
        }
        else if (isPlayingMedia)
        {
            if (Happiness < 100 && Random.Shared.Next(0, 4) == 0)
            {
                Happiness = Math.Min(100, Happiness + 1);
            }
        }
        else if (Energy > 25 && Random.Shared.Next(0, 8) == 0)
        {
            Energy = Math.Max(25, Energy - 1);
        }
    }

    public string BuildContextualGreeting(bool isMediaPlaying)
    {
        RollDayIfNeeded();
        if (IsSleeping)
        {
            return "Zzz... recuperando energía en silencio. Despiértame cuando quieras 💤";
        }

        if (isMediaPlaying)
        {
            return "🎵 Estoy bailando sobre la barra de música. ¡Completa Pomodoros o bebe agua para subir de nivel!";
        }

        int hour = DateTime.Now.Hour;
        if (hour < 12)
        {
            return "☀ Buenos días. Sube mi nivel completando Pomodoros (+35 XP) o registrando agua (+15 XP).";
        }

        if (hour < 19)
        {
            return "✨ ¡Buen ritmo! Usa las acciones rápidas de abajo o completa hábitos reales para ganar XP.";
        }

        return "🌙 Buenas noches. Recuerda descansar la vista; completa un Pomodoro o cuídame para subir XP.";
    }

    private bool AddXp(int amount)
    {
        int oldLevel = Level;
        Xp += Math.Max(0, amount);
        return Level > oldLevel;
    }

    private void RollDayIfNeeded()
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        if (today != LastActiveDay)
        {
            LastActiveDay = today;
            WaterCupsToday = 0;
        }
    }

    private void LoadSafe()
    {
        try
        {
            if (!File.Exists(_storagePath))
            {
                return;
            }

            string json = File.ReadAllText(_storagePath);
            LumenStateDto? dto = JsonSerializer.Deserialize<LumenStateDto>(json, JsonOptions);
            if (dto is null)
            {
                return;
            }

            Xp = Math.Max(0, dto.Xp);
            Energy = Math.Clamp(dto.Energy, 0, 100);
            Happiness = Math.Clamp(dto.Happiness, 0, 100);
            TotalPets = Math.Max(0, dto.TotalPets);
            PomodorosCompleted = Math.Max(0, dto.PomodorosCompleted);
            WaterCupsToday = Math.Max(0, dto.WaterCupsToday);
            IsSleeping = dto.IsSleeping;
            if (DateOnly.TryParse(dto.LastActiveDay, out DateOnly parsedDay))
            {
                LastActiveDay = parsedDay;
            }

            RollDayIfNeeded();
        }
        catch
        {
            // Keep clean defaults if file is unreadable
        }
    }

    private void SaveSafe()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_storagePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var dto = new LumenStateDto(
                Xp,
                Energy,
                Happiness,
                TotalPets,
                PomodorosCompleted,
                WaterCupsToday,
                LastActiveDay.ToString("O"),
                IsSleeping);
            string json = JsonSerializer.Serialize(dto, JsonOptions);
            File.WriteAllText(_storagePath, json);
        }
        catch
        {
            // Non-critical persistence failure
        }
    }

    private sealed record LumenStateDto(
        int Xp,
        int Energy,
        int Happiness,
        int TotalPets,
        int PomodorosCompleted,
        int WaterCupsToday,
        string LastActiveDay,
        bool IsSleeping);
}
