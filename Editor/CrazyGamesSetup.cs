using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// Подготовка проекта к выкладке на CrazyGames (рекомендации docs.crazygames.com/resources/optimization-tips):
//
// 1. Настройки сборки WebGL - сцена Arena2, Brotli, "Disk Size with LTO", IL2CPP "Optimize for
//    code size", .NET Standard, вырезание кода, WebAssembly 2023, кэширование, имена файлов-хеши,
//    без заставки Unity, шаблон CrazyGames, без исключений со стектрейсом.
// 2. Текстуры моделей Meshy: внутри .glb они лежат несжатыми RGBA в 2048 - почти весь вес сборки.
//    Каждую используемую текстуру выгружаем файлом (Assets/Arena/WebTextures; не больше 1024, цветные
//    непрозрачные - JPG, остальные - PNG, чтобы не раздувать репозиторий) с обычным импортом
//    Unity: размер под объект, сжатие DXT/ASTC + crunch, без альфы, где она не нужна, - и
//    переключаем на неё материалы. Пересборка машин и арены (MeshyCarBuilder, RuinedCityBuilder)
//    снова ставит в материалы текстуры из .glb - поэтому шаг входит в каждую сборку.
//    Остальные текстуры (эффекты, старые модели) - не больше 1024 (частицы - 512), crunch.
// 3. Звук: WebGL сам перекодирует звук в AAC и настройки качества/частоты не учитывает - на размер
//    влияет только сам исходник. Здесь - то, что действует: эффекты моно и распаковываются при
//    загрузке, музыка распаковывается при проигрывании (меньше памяти в браузере).
// 4. Рендер: для WebGL используется уровень качества Mobile - без HDR и без пост-обработки (её в
//    игре нет, а шейдеры весят ~1 МБ); уровень PC в WebGL-сборку не попадает.
//
// Сама сборка - сборщиком CrazyGames SDK (ASTC-вариант для телефонов, отчёт о размере).
public static class CrazyGamesSetup
{
    const string GameScene = "Assets/Scenes/Arena2.unity";
    const string WebTexturesDir = "Assets/Arena/WebTextures";
    static readonly string[] SkipFolders = { "Assets/CrazySDK", "Assets/TextMesh Pro", "Assets/_Recovery", "Assets/WebGLTemplates" };

    [MenuItem("Tools/CrazyGames/1. Подготовить проект", priority = 1)]
    public static void PrepareProject()
    {
        ApplyBuildSettings();
        OptimizeRenderPipeline();
        int audio = OptimizeAudio();
        int textures = OptimizeTextures();
        int other = OptimizeOtherTextures();
        AssetDatabase.SaveAssets();
        Debug.Log($"CrazyGamesSetup: проект готов. Текстур из моделей переключено в материалах: {textures}, прочих текстур сжато: {other}, звуков перенастроено: {audio}");
    }

    [MenuItem("Tools/CrazyGames/2. Релизная сборка (с мобильной версией)", priority = 2)]
    public static void ReleaseBuild()
    {
        PrepareProject();
        new CrazyGames.Builder().DoReleaseBuild(new CrazyGames.AdditionalBuildOptions{ supportsMobile = true });
    }

    // ------------------------------------------------------------------ настройки сборки

    public static void ApplyBuildSettings()
    {
        EditorBuildSettings.scenes = new[]{ new EditorBuildSettingsScene(GameScene, true) };

        NamedBuildTarget webgl = NamedBuildTarget.WebGL;
        PlayerSettings.SetApiCompatibilityLevel(webgl, ApiCompatibilityLevel.NET_Standard);
        PlayerSettings.SetManagedStrippingLevel(webgl, ManagedStrippingLevel.Medium);   // что нужно сохранить - Assets/link.xml
        PlayerSettings.SetIl2CppCodeGeneration(webgl, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.stripEngineCode = true;
        // Игра грузится и доходит до готовности, даже если вкладка/окно не в фокусе (требование
        // CrazyGames): без этого Unity в браузере засыпает, пока игрок не кликнет по игре.
        PlayerSettings.runInBackground = true;
        PlayerSettings.mipStripping = true;
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.SplashScreen.showUnityLogo = false;

        PlayerSettings.WebGL.template = "PROJECT:CrazyGames";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.nameFilesAsHashes = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
        PlayerSettings.WebGL.showDiagnostics = false;
        PlayerSettings.WebGL.wasm2023 = true;
        PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
        UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO;
        EditorUserBuildSettings.development = false;
    }

    // ------------------------------------------------------------------ рендер

    public static void OptimizeRenderPipeline()
    {
        SetProperty("Assets/Settings/Mobile_RPAsset.asset", "m_SupportsHDR", p => p.boolValue = false);
        SetProperty("Assets/Settings/Mobile_Renderer.asset", "postProcessData", p => p.objectReferenceValue = null);

        // Уровень PC (SSAO, тени 2048, 4 каскада) - только для ПК-сборки, в WebGL его нет.
        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        SerializedProperty levels = quality.FindProperty("m_QualitySettings");
        for(int i = 0; i < levels.arraySize; i++){
            SerializedProperty level = levels.GetArrayElementAtIndex(i);
            if(level.FindPropertyRelative("name").stringValue != "PC") continue;
            SerializedProperty excluded = level.FindPropertyRelative("excludedTargetPlatforms");
            bool has = false;
            for(int j = 0; j < excluded.arraySize; j++) has |= excluded.GetArrayElementAtIndex(j).stringValue == "WebGL";
            if(!has){
                excluded.InsertArrayElementAtIndex(excluded.arraySize);
                excluded.GetArrayElementAtIndex(excluded.arraySize - 1).stringValue = "WebGL";
            }
        }
        quality.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetProperty(string assetPath, string property, System.Action<SerializedProperty> set)
    {
        Object asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
        if(asset == null){ Debug.LogWarning("CrazyGamesSetup: нет " + assetPath); return; }
        var so = new SerializedObject(asset);
        SerializedProperty p = so.FindProperty(property);
        if(p == null){ Debug.LogWarning($"CrazyGamesSetup: у {assetPath} нет поля {property}"); return; }
        set(p);
        if(so.ApplyModifiedPropertiesWithoutUndo()) EditorUtility.SetDirty(asset);
    }

    // ------------------------------------------------------------------ звук

    public static int OptimizeAudio()
    {
        int changed = 0;
        foreach(string guid in AssetDatabase.FindAssets("t:AudioClip", new[]{ "Assets" })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if(Skipped(path)) continue;
            if(!(AssetImporter.GetAtPath(path) is AudioImporter importer)) continue;

            bool music = path.Contains("/Music/");
            AudioImporterSampleSettings s = importer.defaultSampleSettings;
            var target = s;
            target.loadType = music ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            bool mono = !music;

            if(target.Equals(s) && importer.forceToMono == mono && importer.loadInBackground == music) continue;
            importer.defaultSampleSettings = target;
            importer.forceToMono = mono;
            importer.loadInBackground = music;
            importer.SaveAndReimport();
            changed++;
        }
        return changed;
    }

    // ------------------------------------------------------------------ текстуры

    public static int OptimizeTextures()
    {
        Directory.CreateDirectory(WebTexturesDir);
        var cache = new Dictionary<Texture2D, Texture2D>();
        int remapped = 0;
        foreach(string guid in AssetDatabase.FindAssets("t:Material", new[]{ "Assets" })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if(Skipped(path) || !path.EndsWith(".mat")) continue;
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material == null) continue;

            bool dirty = false;
            foreach(string property in material.GetTexturePropertyNames()){
                if(!(material.GetTexture(property) is Texture2D texture)) continue;
                string texturePath = AssetDatabase.GetAssetPath(texture);
                if(!texturePath.EndsWith(".glb") && !texturePath.EndsWith(".gltf")) continue;

                if(!cache.TryGetValue(texture, out Texture2D web)){
                    web = ExtractTexture(texture, texturePath, property);
                    cache[texture] = web;
                }
                if(web == null) continue;
                material.SetTexture(property, web);
                dirty = true;
                remapped++;
            }
            if(dirty) EditorUtility.SetDirty(material);
        }

        // Настройки импорта - всем выгруженным текстурам при каждом прогоне (материалы могли
        // переключиться на них ещё в прошлый раз).
        foreach(string guid in AssetDatabase.FindAssets("t:Texture2D", new[]{ WebTexturesDir })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if(!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            string model = Path.GetFileNameWithoutExtension(path).Split('_')[0];
            bool isCar = File.Exists("Assets/Arena/Cars/Models/" + model + ".glb");
            ConfigureWebTexture(importer, isCar ? "/Cars/" + model : "/RuinedCity/" + model,
                importer.textureType == TextureImporterType.NormalMap, !importer.sRGBTexture, importer.alphaSource != TextureImporterAlphaSource.None);
        }
        return remapped;
    }

    // Текстуры с обычным импортом Unity: эффекты (частицы на экране мелкие) - 512, остальное - 1024;
    // сжатие + crunch. Шрифты, UI-спрайты и уже выгруженные WebTextures не трогаем.
    public static int OptimizeOtherTextures()
    {
        int changed = 0;
        foreach(string guid in AssetDatabase.FindAssets("t:Texture2D", new[]{ "Assets" })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if(Skipped(path) || path.StartsWith(WebTexturesDir) || path.StartsWith("Assets/Fonts")) continue;
            if(!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            if(importer.textureType == TextureImporterType.Sprite || importer.textureType == TextureImporterType.GUI) continue;

            int cap = path.StartsWith("Assets/Effects") ? 512 : 1024;
            bool dirty = false;
            if(importer.maxTextureSize > cap){ importer.maxTextureSize = cap; dirty = true; }
            if(importer.textureCompression == TextureImporterCompression.Uncompressed){ importer.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
            if(!importer.crunchedCompression){ importer.crunchedCompression = true; importer.compressionQuality = 50; dirty = true; }
            if(!dirty) continue;
            importer.SaveAndReimport();
            changed++;
        }
        return changed;
    }

    static readonly string[] NormalProperties = { "_BumpMap", "_NormalMap", "normalTexture" };
    static readonly string[] LinearProperties = { "_BumpMap", "_NormalMap", "normalTexture", "_MetallicGlossMap", "_OcclusionMap", "_SpecGlossMap", "_ParallaxMap", "metallicRoughnessTexture", "occlusionTexture" };

    // Размер текстуры по объекту: крупные здания - 1024; машины (камера сверху, на экране 100-200 px),
    // мелкий реквизит и бонусы - 512.
    static readonly string[] LargeBuildings = { "RuinedApartment", "BrokenSkyscraper", "RuinedGasStation", "BurnedShop", "RuinedBusStop", "BurnedBus" };

    static int MaxSizeFor(string modelPath)
    {
        foreach(string building in LargeBuildings){
            if(modelPath.EndsWith("/" + building) || modelPath.Contains("/" + building + ".")) return 1024;
        }
        return 512;
    }

    const int SourceMaxSize = 1024;

    static Texture2D ExtractTexture(Texture2D source, string modelPath, string property)
    {
        string baseName = WebTexturesDir + "/" + Path.GetFileNameWithoutExtension(modelPath) + "_" + Sanitize(source.name);
        bool normal = System.Array.IndexOf(NormalProperties, property) >= 0;
        bool linear = System.Array.IndexOf(LinearProperties, property) >= 0;

        string outPath = File.Exists(baseName + ".png") ? baseName + ".png" : baseName + ".jpg";
        bool hasAlpha = true;
        if(!File.Exists(outPath)){
            Texture2D readable = ReadablePixels(source, linear, SourceMaxSize);
            if(readable == null) return null;
            hasAlpha = UsesAlpha(readable);
            // JPG - только цветным непрозрачным: в картах нормалей и масках сжатие с потерями заметно.
            bool jpg = !hasAlpha && !normal && !linear;
            outPath = baseName + (jpg ? ".jpg" : ".png");
            File.WriteAllBytes(outPath, jpg ? readable.EncodeToJPG(92) : readable.EncodeToPNG());
            if(readable != source) Object.DestroyImmediate(readable);
            AssetDatabase.ImportAsset(outPath);
        }else{
            var existing = AssetImporter.GetAtPath(outPath) as TextureImporter;
            if(existing != null) hasAlpha = existing.alphaSource != TextureImporterAlphaSource.None;
        }

        var importer = AssetImporter.GetAtPath(outPath) as TextureImporter;
        if(importer == null) return null;
        ConfigureWebTexture(importer, modelPath, normal, linear, hasAlpha);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
    }

    static void ConfigureWebTexture(TextureImporter importer, string modelPath, bool normal, bool linear, bool hasAlpha)
    {
        bool changed = false;
        void Set<T>(T current, T value, System.Action<T> apply){ if(!EqualityComparer<T>.Default.Equals(current, value)){ apply(value); changed = true; } }
        Set(importer.textureType, normal ? TextureImporterType.NormalMap : TextureImporterType.Default, v => importer.textureType = v);
        Set(importer.sRGBTexture, !linear, v => importer.sRGBTexture = v);
        Set(importer.alphaSource, hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None, v => importer.alphaSource = v);
        Set(importer.maxTextureSize, MaxSizeFor(modelPath), v => importer.maxTextureSize = v);
        Set(importer.textureCompression, TextureImporterCompression.Compressed, v => importer.textureCompression = v);
        Set(importer.crunchedCompression, true, v => importer.crunchedCompression = v);
        Set(importer.compressionQuality, 50, v => importer.compressionQuality = v);
        Set(importer.mipmapEnabled, true, v => importer.mipmapEnabled = v);
        Set(importer.isReadable, false, v => importer.isReadable = v);
        if(changed) importer.SaveAndReimport();
    }

    // Пиксели текстуры из .glb, уменьшенные до maxSize (через RenderTexture - с билинейной фильтрацией).
    static Texture2D ReadablePixels(Texture2D source, bool linear, int maxSize)
    {
        int width = source.width, height = source.height;
        while(width > maxSize || height > maxSize){ width /= 2; height /= 2; }
        if(width == source.width && source.isReadable && !GraphicsFormatUtility.IsCompressedFormat(source.graphicsFormat)) return source;
        var rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
        Graphics.Blit(source, rt);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D(width, height, TextureFormat.RGBA32, false, linear);
        copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        copy.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return copy;
    }

    // Альфа нужна, только если где-то она не полностью непрозрачна (иначе DXT1 - вдвое меньше DXT5).
    static bool UsesAlpha(Texture2D texture)
    {
        foreach(Color32 c in texture.GetPixels32()){
            if(c.a < 250) return true;
        }
        return false;
    }

    static string Sanitize(string name)
    {
        foreach(char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Replace(' ', '_');
    }

    static bool Skipped(string path)
    {
        foreach(string folder in SkipFolders){
            if(path.StartsWith(folder)) return true;
        }
        return false;
    }
}
