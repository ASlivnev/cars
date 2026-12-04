using UnityEditor;

// Одноразовый запуск RuinedCityBuilder.BuildAll после компиляции (если редактор в Play Mode -
// после выхода из него): сначала удаляет сам себя, чтобы не сработать повторно, затем собирает
// арену в Arena2. Дальше пересборка - через меню Tools > Arena > Build Ruined City (Arena2).
[InitializeOnLoad]
static class RuinedCityAutoBuild
{
    const string SelfPath = "Assets/Editor/RuinedCityAutoBuild.cs";

    static RuinedCityAutoBuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode){
            EditorApplication.playModeStateChanged += state => {
                if(state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Build;
            };
        }else{
            EditorApplication.delayCall += Build;
        }
    }

    static void Build()
    {
        if(AssetDatabase.LoadAssetAtPath<MonoScript>(SelfPath) == null) return;
        AssetDatabase.DeleteAsset(SelfPath);
        RuinedCityBuilder.BuildAll();
    }
}
