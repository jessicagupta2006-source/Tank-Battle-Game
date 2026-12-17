using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Adds a "Tanks" menu that sets the project up for an Android phone and builds the APK.
public static class AndroidBuilder
{
    private const string k_OutputPath = "Builds/Android/Tanks.apk";
    private const string k_DefaultApplicationId = "com.tanksduel.game";


    [MenuItem("Tanks/Apply Android Settings")]
    public static void ApplySettings()
    {
        // Portrait only: auto-rotation would swap which player owns which end of the phone.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;

        string id = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);

        // Replaces Unity's placeholder ids only; an id you chose yourself is kept.
        if (string.IsNullOrEmpty(id) || id.Contains("DefaultCompany") || id == "com.Company.ProductName")
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, k_DefaultApplicationId);

        // 64-bit support needs IL2CPP. ARMv7 stays on for older phones.
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;

        AssetDatabase.SaveAssets();
        Debug.Log("Android settings applied: portrait, IL2CPP, ARMv7 + ARM64, id " +
                  PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android));
    }


    [MenuItem("Tanks/Build Android APK")]
    public static void BuildApk()
    {
        ApplySettings();
        EditorUserBuildSettings.buildAppBundle = false;
        Directory.CreateDirectory(Path.GetDirectoryName(k_OutputPath));

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/_Complete-Game.unity" },
            locationPathName = k_OutputPath,
            targetGroup = BuildTargetGroup.Android,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);

        if (report.summary.result == BuildResult.Succeeded)
            Debug.Log("APK built: " + Path.GetFullPath(k_OutputPath));
        else
            Debug.LogError("Android build " + report.summary.result + " with " + report.summary.totalErrors + " error(s).");

        // Makes a command line build report failure through its exit code.
        if (Application.isBatchMode)
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
