using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Релизная сборка для Playgama: оптимизации WebBuildSetup и шаблон Assets/WebGLTemplates/Playgama.
// Две сборки: ASTC (телефоны) - только файл данных, он кладётся рядом как Build/astc_*.data;
// основная - DXT. Шаблон выбирает данные по поддержке ASTC.
public static class PlaygamaSetup
{
    public const string OutputPath = "Builds/PlaygamaRelease";

    [MenuItem("Tools/Playgama/Релизная сборка", priority = 1)]
    public static void ReleaseBuild()
    {
        WebBuildSetup.PrepareProject();
        WebGLTextureSubtarget subtarget = EditorUserBuildSettings.webGLBuildSubtarget;
        string astcPath = OutputPath + "_astc";
        try{
            var options = new BuildPlayerOptions{
                scenes = new[]{ "Assets/Scenes/Arena2.unity" },
                target = BuildTarget.WebGL,
            };
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;
            options.locationPathName = astcPath;
            Build(options);
            string astcData = Path.Combine(astcPath, "Build", DataFile(astcPath));

            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.DXT;
            if(Directory.Exists(OutputPath)) Directory.Delete(OutputPath, true);
            options.locationPathName = OutputPath;
            Build(options);
            File.Copy(astcData, Path.Combine(OutputPath, "Build", "astc_" + DataFile(OutputPath)), true);
            Debug.Log("PlaygamaSetup: Build succeeded - " + OutputPath);
        }finally{
            if(Directory.Exists(astcPath)) Directory.Delete(astcPath, true);
            EditorUserBuildSettings.webGLBuildSubtarget = subtarget;
            AssetDatabase.SaveAssets();
        }
    }

    static void Build(BuildPlayerOptions options)
    {
        BuildReport report = BuildPipeline.BuildPlayer(options);
        // Первая сборка после переимпорта пакетов иногда падает внутри системы сборки Unity
        // ("Backend has requested a buildprogram run 6 times") - повтор проходит.
        if(report.summary.result != BuildResult.Succeeded) report = BuildPipeline.BuildPlayer(options);
        if(report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Playgama build failed: " + options.locationPathName);
    }

    static string DataFile(string buildPath)
    {
        foreach(string file in Directory.GetFiles(Path.Combine(buildPath, "Build"), "*.data*")) return Path.GetFileName(file);
        throw new BuildFailedException("No data file in " + buildPath);
    }
}
