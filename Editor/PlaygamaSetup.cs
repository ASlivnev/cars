using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Сборка для Playgama: та же игра и те же оптимизации, что для CrazyGames (CrazyGamesSetup), но с
// шаблоном Assets/WebGLTemplates/Playgama и флагом PLAYGAMA - CrazyGamesBridge работает через
// Playgama Bridge. Флаг передаётся только этой сборке, проект остаётся настроенным на CrazyGames.
//
// Две сборки, как у CrazyGames: ASTC (телефоны) - только файл данных, он кладётся рядом как
// Build/astc_*.data.br; основная - DXT. Шаблон выбирает данные по поддержке ASTC.
public static class PlaygamaSetup
{
    public const string OutputPath = "Builds/PlaygamaRelease";

    [MenuItem("Tools/Playgama/Релизная сборка", priority = 1)]
    public static void ReleaseBuild()
    {
        CrazyGamesSetup.PrepareProject();
        PlayerSettings.WebGL.template = "PROJECT:Playgama";
        // Хостинг площадок не всегда отдаёт Content-Encoding: br - Unity распакует сама.
        PlayerSettings.WebGL.decompressionFallback = true;
        WebGLTextureSubtarget subtarget = EditorUserBuildSettings.webGLBuildSubtarget;
        string astcPath = OutputPath + "_astc";
        try{
            var options = new BuildPlayerOptions{
                scenes = new[]{ "Assets/Scenes/Arena2.unity" },
                target = BuildTarget.WebGL,
                extraScriptingDefines = new[]{ "PLAYGAMA" },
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
            PlayerSettings.WebGL.template = "PROJECT:CrazyGames";
            PlayerSettings.WebGL.decompressionFallback = false;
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
