// Wave Race 86 — real save-data service (OpenSpec task 6.4).
//
// Binding from openspec/changes/build-wave-race-86/tasks.md 6.4:
// "Implement Scripts/Core/SaveService.cs (JSON in persistentDataPath) ... swap
// SaveServiceStub from 3.4". specs/game-modes/spec.md ("persistence") requires
// options, records and unlocked circuits to survive a game restart, which the
// in-memory SaveServiceStub cannot do.
//
// Design (design/assumptions-log.md, task 6.4):
//   * One JSON document per game: <SaveDataDirectory>/save.json with
//     { "version": 1, "entries": [ { "key": ..., "value": ... }, ... ] }.
//   * The directory comes from IPlatformServices.SaveDataDirectory (which is
//     Application.persistentDataPath on desktop) so the platform boundary holds;
//     the task-binding path puts this file in Scripts/Core/ — the IPlatformServices
//     header keeps System.IO out of gameplay namespaces (Race/, Courses/, AI/,
//     Stunt/, UI/, Audio/), and Core/ save infrastructure is not gameplay code.
//   * ISaveService is implemented unchanged, so every 3.4 caller (TuningStore)
//     keeps working untouched — the swap is injection-only.
//   * Keys are opaque strings; values are strings. JsonUtility cannot serialise
//     Dictionary<string,string>, hence the entry list wrapper.
//   * Durability over speed: every mutation writes the whole document
//     immediately (the file is a few KB), so a crash or power loss never loses
//     a confirmed Save. A corrupt/missing file degrades to an empty store
//     instead of throwing — the game must boot even with bad save data.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// JSON file-backed <see cref="ISaveService"/>: key/value save data in
/// <c>save.json</c> under <see cref="IPlatformServices.SaveDataDirectory"/>
/// (persistentDataPath), surviving real game restarts. Headless-testable: the
/// directory-injecting constructor takes any writable folder, so the self-test
/// exercises the real file round-trip without Unity's player paths.
/// </summary>
public sealed class SaveService : ISaveService
{
    /// <summary>Save file name inside the save directory.</summary>
    public const string FileName = "save.json";

    /// <summary>Current document format version.</summary>
    public const int CurrentVersion = 1;

    private readonly string m_FilePath;
    private readonly Dictionary<string, string> m_Entries =
        new Dictionary<string, string>(StringComparer.Ordinal);
    private bool m_Loaded;
    private bool m_LastWriteFailed;

    /// <summary>True when the most recent write to disk failed (diagnostics).</summary>
    public bool LastWriteFailed => m_LastWriteFailed;

    /// <summary>Production constructor: directory from the platform boundary.</summary>
    public SaveService(IPlatformServices services)
        : this(services != null ? services.SaveDataDirectory : null)
    {
    }

    /// <summary>
    /// Directory-injecting constructor for headless tests and tooling.
    /// <paramref name="saveDirectory"/> is created on first write if missing.
    /// </summary>
    public SaveService(string saveDirectory)
    {
        m_FilePath = Path.Combine(saveDirectory ?? string.Empty, FileName);
    }

    /// <summary>Absolute path of the save file (diagnostics/tests).</summary>
    public string FilePath => m_FilePath;

    /// <summary>Number of stored entries (loads the document if needed).</summary>
    public int Count
    {
        get
        {
            EnsureLoaded();
            return m_Entries.Count;
        }
    }

    public string Load(string key)
    {
        EnsureLoaded();
        if (key == null)
        {
            return null;
        }

        return m_Entries.TryGetValue(key, out string value) ? value : null;
    }

    public bool Save(string key, string value)
    {
        if (key == null || value == null)
        {
            return false;
        }

        EnsureLoaded();
        m_Entries[key] = value;
        return WriteDocument();
    }

    public bool Delete(string key)
    {
        if (key == null)
        {
            return false;
        }

        EnsureLoaded();
        if (!m_Entries.Remove(key))
        {
            return false;
        }

        return WriteDocument();
    }

    public bool ContainsKey(string key)
    {
        if (key == null)
        {
            return false;
        }

        EnsureLoaded();
        return m_Entries.ContainsKey(key);
    }

    /// <summary>
    /// Removes every entry and rewrites the (empty) document. Used by the
    /// options menu's "Erase Course Records" flow only when the caller wants a
    /// full wipe; RecordStore.EraseAll prefers targeted deletes.
    /// </summary>
    public void EraseAll()
    {
        EnsureLoaded();
        m_Entries.Clear();
        WriteDocument();
    }

    /// <summary>
    /// Drops the in-memory cache so the next access re-reads the file from
    /// disk. The options menu's "Save And Load" entry uses this to prove the
    /// round-trip: what is on disk is what the game plays with.
    /// </summary>
    public void ReloadFromDisk()
    {
        m_Loaded = false;
        m_Entries.Clear();
        EnsureLoaded();
    }

    private void EnsureLoaded()
    {
        if (m_Loaded)
        {
            return;
        }

        m_Loaded = true;
        m_Entries.Clear();

        string json;
        try
        {
            if (!File.Exists(m_FilePath))
            {
                return; // first run: empty store, file appears on first save
            }

            json = File.ReadAllText(m_FilePath);
        }
        catch (Exception)
        {
            return; // unreadable file degrades to empty, never throws at boot
        }

        try
        {
            SaveDocument document = JsonUtility.FromJson<SaveDocument>(json);
            if (document == null || document.entries == null)
            {
                return;
            }

            foreach (SaveEntry entry in document.entries)
            {
                if (!string.IsNullOrEmpty(entry.key) && entry.value != null)
                {
                    m_Entries[entry.key] = entry.value;
                }
            }
        }
        catch (Exception)
        {
            // Corrupt JSON degrades to an empty store (fresh game) instead of
            // blocking boot; the next save overwrites the bad file.
        }
    }

    private bool WriteDocument()
    {
        try
        {
            string directory = Path.GetDirectoryName(m_FilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            SaveDocument document = new SaveDocument
            {
                version = CurrentVersion,
                entries = new List<SaveEntry>(m_Entries.Count),
            };
            foreach (KeyValuePair<string, string> pair in m_Entries)
            {
                document.entries.Add(new SaveEntry { key = pair.Key, value = pair.Value });
            }

            File.WriteAllText(m_FilePath, JsonUtility.ToJson(document, true));
            m_LastWriteFailed = false;
            return true;
        }
        catch (Exception)
        {
            m_LastWriteFailed = true;
            return false;
        }
    }

    [Serializable]
    private sealed class SaveDocument
    {
        public int version;
        public List<SaveEntry> entries;
    }

    [Serializable]
    private sealed class SaveEntry
    {
        public string key;
        public string value;
    }
}

/// <summary>
/// Process-wide save-service accessor — the production "swap" of the task 3.4
/// <see cref="SaveServiceStub"/>: gameplay/UI code asks <see cref="Instance"/>
/// for the real JSON <see cref="SaveService"/> (persistentDataPath via
/// IPlatformServices.SaveDataDirectory) instead of the in-memory stub. The
/// stub stays available for the 3.4 seam tests; <see cref="SetInstance"/> lets
/// tests and tooling inject one. Headless-safe: constructing
/// <see cref="DesktopPlatformServices"/> touches no OS state until a save is
/// written (Application.persistentDataPath resolves in batch mode too).
/// </summary>
public static class GameSave
{
    private static ISaveService s_instance;

    /// <summary>The process-wide save service (created on first use).</summary>
    public static ISaveService Instance
    {
        get
        {
            if (s_instance == null)
            {
                s_instance = new SaveService(new DesktopPlatformServices());
            }
            return s_instance;
        }
    }

    /// <summary>Overrides the process-wide service (tests/tooling). Passing
    /// null restores the lazy default.</summary>
    public static void SetInstance(ISaveService service)
    {
        s_instance = service;
    }
}