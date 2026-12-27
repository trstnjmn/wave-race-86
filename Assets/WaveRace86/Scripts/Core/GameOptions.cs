// Wave Race 86 — player options and unlock progress (OpenSpec task 6.4).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-shell-and-flow/
// spec.md ("Options screen"): Name Change, See Records, Wave Conditions, Sound,
// Erase Course Records and Save And Load, "all six options are listed and the
// current values are visible". specs/game-modes/spec.md ("Options and records",
// "Persistence"): settings, records, unlocked circuits, initials and custom
// tuning persist as JSON in Application.persistentDataPath and survive a
// restart — the scenario "Restart after unlock" requires Hard to still be
// selectable after relaunch.
//
// This file owns the option VALUES and their persistence (OptionsStore over the
// ISaveService seam); UI/OptionsMenu.cs renders them, Race/ChampionshipCircuit
// produces the unlock result. Keys (design/assumptions-log.md tasks 6.4/6.9):
//   options/initials, options/wave-condition, options/sound-output,
//   options/bgm, options/course-orientation, progress/unlocked-difficulty.

using System;
using System.Globalization;
using WaveRace86; // WaveCondition, SoundOutputMode

/// <summary>
/// The player's persistent option values plus championship unlock progress.
/// Pure data: headless-testable, no Unity state beyond the enums it stores.
/// </summary>
public sealed class GameOptions
{
    /// <summary>Default player initials (records show AAA until Name Change).</summary>
    public const string DefaultInitials = "AAA";

    /// <summary>Player name/initials shown with records (Name Change entry).</summary>
    public string Initials = DefaultInitials;

    /// <summary>Global wave condition (Wave Conditions entry; Normal ranks).</summary>
    public WaveCondition WaveCondition = WaveCondition.Normal;

    /// <summary>Sound output mode (Sound entry: Stereo/Mono/Headphones).</summary>
    public SoundOutputMode OutputMode = SoundOutputMode.Stereo;

    /// <summary>BGM on/off (Sound entry; "Mute BGM" keeps engine/UI audible).</summary>
    public bool BgmEnabled = true;

    /// <summary>
    /// Course orientation for Time Trials and 2P VS (task 6.9, design.md
    /// Decision 11; spec "Orientation availability and records"): Standard /
    /// Mirrored / Reversed / MirroredReversed. The Expert circuit ignores this
    /// option and always runs Reversed (ChampionshipCircuit.VariantFor).
    /// </summary>
    public CourseVariant CourseOrientation = CourseVariant.Standard;

    /// <summary>
    /// Highest championship difficulty selectable: Normal always; Hard after
    /// clearing Normal; Expert after clearing Hard (game-modes spec
    /// "the next difficulty is unlocked", persisted per "Restart after unlock").
    /// </summary>
    public RaceDifficulty UnlockedDifficulty = RaceDifficulty.Normal;

    /// <summary>True when <paramref name="difficulty"/> is unlocked.</summary>
    public bool IsDifficultyUnlocked(RaceDifficulty difficulty)
    {
        return difficulty <= UnlockedDifficulty;
    }

    /// <summary>An independent copy (the options screen edits a clone).</summary>
    public GameOptions Clone()
    {
        return new GameOptions
        {
            Initials = Initials,
            WaveCondition = WaveCondition,
            OutputMode = OutputMode,
            BgmEnabled = BgmEnabled,
            CourseOrientation = CourseOrientation,
            UnlockedDifficulty = UnlockedDifficulty,
        };
    }
}

/// <summary>
/// Loads/saves <see cref="GameOptions"/> through an <see cref="ISaveService"/>
/// (the real JSON SaveService in production, a stub/temp dir in tests). Missing
/// or corrupt data degrades to defaults instead of throwing, so the game boots
/// with bad save data (SaveService convention).
/// </summary>
public sealed class OptionsStore
{
    /// <summary>Key for the player's initials (Name Change).</summary>
    public const string KeyInitials = "options/initials";

    /// <summary>Key for the global wave condition.</summary>
    public const string KeyWaveCondition = "options/wave-condition";

    /// <summary>Key for the sound output mode.</summary>
    public const string KeyOutputMode = "options/sound-output";

    /// <summary>Key for the BGM on/off toggle.</summary>
    public const string KeyBgmEnabled = "options/bgm";

    /// <summary>Key for the course orientation (task 6.9; Time Trials / 2P VS
    /// — the Expert circuit always runs Reversed regardless).</summary>
    public const string KeyCourseOrientation = "options/course-orientation";

    /// <summary>Key for the highest unlocked championship difficulty.</summary>
    public const string KeyUnlockedDifficulty = "progress/unlocked-difficulty";

    private readonly ISaveService m_save;

    public OptionsStore(ISaveService saveService)
    {
        m_save = saveService
            ?? throw new ArgumentNullException(nameof(saveService));
    }

    /// <summary>The stored options, or defaults when nothing valid exists.</summary>
    public GameOptions Load()
    {
        GameOptions options = new GameOptions();

        string initials = m_save.Load(KeyInitials);
        if (!string.IsNullOrEmpty(initials))
        {
            options.Initials = CourseRecord.SanitizeInitials(initials);
        }

        string wave = m_save.Load(KeyWaveCondition);
        if (Enum.TryParse(wave, ignoreCase: true, out WaveCondition condition))
        {
            options.WaveCondition = condition;
        }

        string output = m_save.Load(KeyOutputMode);
        if (Enum.TryParse(output, ignoreCase: true, out SoundOutputMode mode))
        {
            options.OutputMode = mode;
        }

        string bgm = m_save.Load(KeyBgmEnabled);
        if (bool.TryParse(bgm, out bool bgmEnabled))
        {
            options.BgmEnabled = bgmEnabled;
        }

        string orientation = m_save.Load(KeyCourseOrientation);
        if (Enum.TryParse(orientation, ignoreCase: true, out CourseVariant variant))
        {
            options.CourseOrientation = variant;
        }

        string difficulty = m_save.Load(KeyUnlockedDifficulty);
        if (Enum.TryParse(difficulty, ignoreCase: true, out RaceDifficulty unlocked))
        {
            options.UnlockedDifficulty = unlocked;
        }

        return options;
    }

    /// <summary>Persists every option value (null options are ignored).</summary>
    public void Save(GameOptions options)
    {
        if (options == null)
        {
            return;
        }

        m_save.Save(KeyInitials, CourseRecord.SanitizeInitials(options.Initials));
        m_save.Save(KeyWaveCondition, options.WaveCondition.ToString());
        m_save.Save(KeyOutputMode, options.OutputMode.ToString());
        m_save.Save(KeyBgmEnabled, options.BgmEnabled
            ? "true" : "false");
        m_save.Save(KeyCourseOrientation, options.CourseOrientation.ToString());
        m_save.Save(KeyUnlockedDifficulty,
            ((int)options.UnlockedDifficulty).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Records a championship clear: raises <see cref="GameOptions.UnlockedDifficulty"/>
    /// to the next difficulty when the cleared one is below it (game-modes spec
    /// "the next difficulty is unlocked"; Expert clears nothing further).
    /// Returns the options after the update so callers can keep working with
    /// them; persisting is the caller's job via <see cref="Save"/> — or use
    /// <see cref="UnlockNext"/> which saves immediately.
    /// </summary>
    public GameOptions ApplyCircuitResult(GameOptions options, RaceDifficulty clearedDifficulty)
    {
        if (options == null)
        {
            return null;
        }

        RaceDifficulty next = NextDifficulty(clearedDifficulty);
        if (next != RaceDifficulty.Normal && (int)next > (int)options.UnlockedDifficulty)
        {
            options.UnlockedDifficulty = next;
        }

        return options;
    }

    /// <summary>Loads, raises the unlock when <paramref name="clearedDifficulty"/>
    /// was cleared, saves and returns the updated options.</summary>
    public GameOptions UnlockNext(RaceDifficulty clearedDifficulty)
    {
        GameOptions options = Load();
        ApplyCircuitResult(options, clearedDifficulty);
        Save(options);
        return options;
    }

    /// <summary>The difficulty unlocked by clearing <paramref name="difficulty"/>
    /// (Normal→Hard, Hard→Expert); Expert has no successor and maps to Normal
    /// (no unlock).</summary>
    public static RaceDifficulty NextDifficulty(RaceDifficulty difficulty)
    {
        switch (difficulty)
        {
            case RaceDifficulty.Normal: return RaceDifficulty.Hard;
            case RaceDifficulty.Hard: return RaceDifficulty.Expert;
            default: return RaceDifficulty.Normal; // Expert: nothing left to unlock
        }
    }
}