using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

// Wave Race 86 — Linux player build (OpenSpec task 7.1).
//
// design.md Decision §9: `Assets/WaveRace86/Editor/LinuxBuild.cs` exposes
// `BuildLinux()` calling `BuildPipeline.BuildPlayer` for StandaloneLinux64 to
// `Builds/WaveRace86/WaveRace86.x86_64`. specs/build-and-release/spec.md
// "Linux build": the build MUST include the Boot, Menu and Race scenes and
// produce `Builds/WaveRace86/WaveRace86.x86_64` plus its `_Data` folder.
//
// Run via:
//   unity build . --target StandaloneLinux64 \
//     -o Builds/WaveRace86/WaveRace86.x86_64 --timeout 1800
// (the unity CLI drives the same BuildPipeline path; this method is the
// editor entry point and the source of truth for scene list and product name)
//
// Builds/ is gitignored (spec "Versioning and git hygiene"); the Unity CLI
// writes its build log to Logs/build-*.log which must stay free of errors.

/// <summary>
/// Editor entry point that builds the StandaloneLinux64 player.
/// </summary>
public static class LinuxBuild
{
    /// <summary>Executable path required by tasks.md 7.1 and the spec scenario.</summary>
    private const string OutputPath = "Builds/WaveRace86/WaveRace86.x86_64";

    /// <summary>Product name so the player executable is named WaveRace86.x86_64.</summary>
    private const string ProductName = "WaveRace86";

    /// <summary>Scenes the build must include, in Boot → Menu → Race order.</summary>
    private static readonly string[] RequiredScenes =
    {
        "Assets/WaveRace86/Scenes/Boot.unity",
        "Assets/WaveRace86/Scenes/Menu.unity",
        "Assets/WaveRace86/Scenes/Race.unity",
    };

    [MenuItem("Wave Race 86/Build Linux Player")]
    public static void BuildLinux()
    {
        // Spec "Linux build": Boot, Menu and Race must all be in the build.
        var enabled = EditorBuildSettings.scenes
            .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
            .Select(s => s.path)
            .ToList();
        var missing = RequiredScenes.Where(required => !enabled.Contains(required)).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                "EditorBuildSettings is missing required scenes: " + string.Join(", ", missing) +
                ". Run SceneBuilder.BuildAll first (task 6.1).");
        }

        // The bootstrap project carried the template product name; the player
        // executable must be WaveRace86.x86_64 (design.md Decision §9 keeps the
        // version in Constants.cs / ProjectSettings).
        PlayerSettings.productName = ProductName;
        PlayerSettings.bundleVersion = Constants.VersionString;

        var options = new BuildPlayerOptions
        {
            scenes = RequiredScenes.ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.StandaloneLinux64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            var builder = new StringBuilder();
            builder.AppendLine($"Linux build FAILED ({report.summary.result}, " +
                               $"{report.summary.totalErrors} error(s)):");
            foreach (var message in report.steps
                         .SelectMany(step => step.messages)
                         .Where(m => m.type == LogType.Error || m.type == LogType.Exception))
            {
                builder.AppendLine("  " + message.content);
            }
            Debug.LogError(builder.ToString());
            throw new InvalidOperationException("Linux build failed; see log above.");
        }

        // Spec scenario: player executable and its _Data folder must exist.
        // Unity 6 names the Linux data folder after the product name:
        // Builds/WaveRace86/WaveRace86_Data.
        string exePath = Path.GetFullPath(OutputPath);
        string dataPath = Path.Combine(Path.GetDirectoryName(exePath)!, ProductName + "_Data");
        if (!File.Exists(exePath))
        {
            throw new InvalidOperationException("Build reported success but " + exePath + " is missing.");
        }
        if (!Directory.Exists(dataPath))
        {
            throw new InvalidOperationException("Build reported success but " + dataPath + " is missing.");
        }

        Debug.Log($"Linux build OK: {exePath} ({report.summary.totalSize / (1024 * 1024)} MB, " +
                  $"{report.summary.totalTime.TotalSeconds:F0}s)");
    }
}