// Wave Race 86 — course records: best times, initials, N/C markers (OpenSpec task 6.4).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-modes/spec.md:
//   * "Initials and records": "A new record SHALL accept 3 initials via gamepad,
//     and time/score rankings MUST store Normal ("N") or Custom ("C") markers."
//   * "Options and records": viewing and erasing course records.
//   * "Persistence": records SHALL persist as JSON and survive a restart — the
//     real SaveService (task 6.4) backs this store.
// The N/C marker mirrors the Wave Race 64 manual ("N" for Normal, "C" for custom
// wave settings — research-log 4.3/6.4): only Normal-wave runs rank
// (WaveConditions.IsRanked), Custom-wave runs get their own slot so they never
// overwrite a ranked record (design/assumptions-log.md task 6.4).
//
// Key scheme (design/assumptions-log.md task 6.4, CourseVariant doc comment):
//   records/<courseId>/<courseVariant>/<n|c>
// The variant is the course ORIENTATION variant (CourseVariant); task 6.9 adds
// the orientation selector and re-keys by (courseId, variant) — only Standard
// records exist until then. Keys stay opaque to ISaveService; this store owns
// the scheme.

using System;
using System.Collections.Generic;
using System.Globalization;
using WaveRace86; // CourseVariant, CourseDefinition, CourseLibrary

/// <summary>
/// Record slot within one (courseId, variant): <see cref="Ranked"/> is the
/// "N" marker (Normal-wave runs, the only ranked condition), <see cref="Custom"/>
/// the "C" marker (custom wave settings — shown, never ranked).
/// </summary>
public enum RecordSlot
{
    Ranked,
    Custom,
}

/// <summary>
/// One stored course record: best time with 1/1000-second precision plus the
/// 3 initials entered on the record screen (game-modes spec "Initials and
/// records"). Pure data — headless-testable, no Unity state.
/// </summary>
public sealed class CourseRecord
{
    /// <summary>Marker characters required by the spec ("N"/"C").</summary>
    public const string RankedMarker = "N";
    public const string CustomMarker = "C";

    /// <summary>Course slug id (see CourseLibrary).</summary>
    public string CourseId;

    /// <summary>Orientation variant the run used (Standard until task 6.9).</summary>
    public CourseVariant Variant;

    /// <summary>N (Normal waves, ranked) or C (custom waves).</summary>
    public RecordSlot Slot;

    /// <summary>Best time in milliseconds (1/1000 s, game-modes spec).</summary>
    public long BestTimeMillis;

    /// <summary>The 3 initials recorded with the time (A–Z).</summary>
    public string Initials = "AAA";

    /// <summary>"N" or "C" per the spec's marker requirement.</summary>
    public string Marker => Slot == RecordSlot.Ranked ? RankedMarker : CustomMarker;

    /// <summary>
    /// Storage string: "<millis>|<initials>" (same pipe convention as
    /// TuningPreset.ToStorageString). Initials are uppercased and clamped to
    /// three A–Z characters; corrupt/short input degrades to "AAA".
    /// </summary>
    public string ToStorageString()
    {
        return BestTimeMillis.ToString(CultureInfo.InvariantCulture) + "|" + Initials;
    }

    /// <summary>
    /// Parses a storage string; returns false for null/corrupt data so callers
    /// treat it as "no record" (TuningStore.FromStorageString convention).
    /// </summary>
    public static bool TryParseStorage(string text, out long millis, out string initials)
    {
        millis = 0;
        initials = "AAA";
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        string[] parts = text.Split('|');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out millis)
            || millis < 0)
        {
            return false;
        }

        initials = SanitizeInitials(parts[1]);
        return true;
    }

    /// <summary>
    /// Normalizes initials to exactly 3 uppercase A–Z characters (the record
    /// entry screen only offers A–Z; stored data may be older/looser).
    /// </summary>
    public static string SanitizeInitials(string initials)
    {
        if (string.IsNullOrEmpty(initials))
        {
            return "AAA";
        }

        char[] cleaned = new char[3];
        int count = 0;
        foreach (char c in initials.ToUpperInvariant())
        {
            if (c >= 'A' && c <= 'Z' && count < 3)
            {
                cleaned[count++] = c;
            }
        }

        while (count < 3)
        {
            cleaned[count++] = 'A';
        }

        return new string(cleaned);
    }
}

/// <summary>
/// Course record persistence over <see cref="ISaveService"/>: load/submit/erase
/// records keyed by (courseId, CourseVariant, slot). Production code injects the
/// real JSON <see cref="SaveService"/> (task 6.4); the self-test uses a temp
/// directory to prove records survive a restart.
/// </summary>
public sealed class RecordStore
{
    /// <summary>Key prefix for every record entry.</summary>
    public const string KeyPrefix = "records/";

    private readonly ISaveService m_save;

    public RecordStore(ISaveService saveService)
    {
        m_save = saveService
            ?? throw new ArgumentNullException(nameof(saveService));
    }

    /// <summary>
    /// Storage key for one record slot:
    /// <c>records/&lt;courseId&gt;/&lt;variant&gt;/&lt;n|c&gt;</c> with the
    /// variant lowercased (design/assumptions-log.md task 6.4).
    /// </summary>
    public static string KeyFor(string courseId, CourseVariant variant, RecordSlot slot)
    {
        string variantName = variant.ToString().ToLowerInvariant();
        string slotName = slot == RecordSlot.Ranked ? "n" : "c";
        return KeyPrefix + courseId + "/" + variantName + "/" + slotName;
    }

    /// <summary>
    /// The stored record for one slot, or null when nothing valid is stored
    /// (missing/corrupt data reads as "no record", TuningStore convention).
    /// </summary>
    public CourseRecord Load(string courseId, CourseVariant variant, RecordSlot slot)
    {
        string text = m_save.Load(KeyFor(courseId, variant, slot));
        if (!CourseRecord.TryParseStorage(text, out long millis, out string initials))
        {
            return null;
        }

        return new CourseRecord
        {
            CourseId = courseId,
            Variant = variant,
            Slot = slot,
            BestTimeMillis = millis,
            Initials = initials,
        };
    }

    /// <summary>Convenience overload: Standard variant, ranked slot.</summary>
    public CourseRecord Load(string courseId)
    {
        return Load(courseId, CourseVariant.Standard, RecordSlot.Ranked);
    }

    /// <summary>
    /// Submits a time for one slot. Returns true when the time is a NEW record
    /// (nothing stored yet, or strictly faster than the stored best — game-modes
    /// spec: "finishes 0.001 s faster" opens the initials screen) and stores it;
    /// false leaves the stored record untouched.
    /// </summary>
    public bool Submit(string courseId, CourseVariant variant, RecordSlot slot,
        long bestTimeMillis, string initials)
    {
        if (bestTimeMillis < 0)
        {
            return false;
        }

        CourseRecord existing = Load(courseId, variant, slot);
        if (existing != null && bestTimeMillis >= existing.BestTimeMillis)
        {
            return false; // not a record: keep the old time AND its initials
        }

        m_save.Save(KeyFor(courseId, variant, slot), new CourseRecord
        {
            CourseId = courseId,
            Variant = variant,
            Slot = slot,
            BestTimeMillis = bestTimeMillis,
            Initials = CourseRecord.SanitizeInitials(initials),
        }.ToStorageString());
        return true;
    }

    /// <summary>
    /// Erases every record of one course (all orientation variants, both slots)
    /// — the options menu's "Erase Course Records" flow (spec scenario: "the
    /// selected course's times and scores are removed from the saved data").
    /// </summary>
    public void EraseCourse(string courseId)
    {
        foreach (CourseVariant variant in (CourseVariant[])Enum.GetValues(typeof(CourseVariant)))
        {
            foreach (RecordSlot slot in (RecordSlot[])Enum.GetValues(typeof(RecordSlot)))
            {
                m_save.Delete(KeyFor(courseId, variant, slot));
            }
        }
    }

    /// <summary>Erases every record of every known course (full wipe).</summary>
    public void EraseAll()
    {
        foreach (string courseId in KnownCourseIds())
        {
            EraseCourse(courseId);
        }
    }

    /// <summary>
    /// All stored records across known courses (the "See Records" screen):
    /// courses from the three championship circuits plus every lap course in
    /// the library, each in every variant/slot combination that holds data.
    /// Deterministic order: course id, then variant, then slot.
    /// </summary>
    public IReadOnlyList<CourseRecord> All()
    {
        List<CourseRecord> records = new List<CourseRecord>();
        foreach (string courseId in KnownCourseIds())
        {
            foreach (CourseVariant variant in (CourseVariant[])Enum.GetValues(typeof(CourseVariant)))
            {
                foreach (RecordSlot slot in (RecordSlot[])Enum.GetValues(typeof(RecordSlot)))
                {
                    CourseRecord record = Load(courseId, variant, slot);
                    if (record != null)
                    {
                        records.Add(record);
                    }
                }
            }
        }

        return records;
    }

    /// <summary>The records of one course (ranked first, then custom).</summary>
    public IReadOnlyList<CourseRecord> ForCourse(string courseId)
    {
        List<CourseRecord> records = new List<CourseRecord>();
        foreach (CourseVariant variant in (CourseVariant[])Enum.GetValues(typeof(CourseVariant)))
        {
            CourseRecord ranked = Load(courseId, variant, RecordSlot.Ranked);
            if (ranked != null)
            {
                records.Add(ranked);
            }

            CourseRecord custom = Load(courseId, variant, RecordSlot.Custom);
            if (custom != null)
            {
                records.Add(custom);
            }
        }

        return records;
    }

    /// <summary>
    /// Course ids this store can hold records for: the union of the three
    /// championship circuits (static, always available) and the library's lap
    /// courses (Time Trials open every lap course). Duplicates removed,
    /// ordinal-sorted for determinism. The options menu's "Erase Course
    /// Records" screen lists exactly these ids.
    /// </summary>
    public static IReadOnlyList<string> KnownCourseIds()
    {
        SortedSet<string> ids = new SortedSet<string>(StringComparer.Ordinal);
        AddRange(ids, CourseLibrary.NormalCircuit);
        AddRange(ids, CourseLibrary.HardCircuit);
        AddRange(ids, CourseLibrary.ExpertCircuit);
        foreach (CourseDefinition course in CourseLibrary.All)
        {
            if (course.IsLapCourse)
            {
                ids.Add(course.CourseId);
            }
        }

        return new List<string>(ids);
    }

    private static void AddRange(ISet<string> target, IEnumerable<string> source)
    {
        foreach (string id in source)
        {
            target.Add(id);
        }
    }
}