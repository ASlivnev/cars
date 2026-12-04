using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Кириллица в UI берётся из динамического запасного шрифта (LiberationSans SDF - Fallback): его
// атлас дорисовывается на лету и в редакторе сохраняется прямо в файл шрифта. В проекте выключена
// перезагрузка домена при входе в Play Mode, и если файл шрифта поменялся снаружи (git, пересборка),
// в памяти остаётся старая таблица символов со ссылками на уже несуществующую текстуру атласа -
// русские буквы рисуются кусками чужих глифов. Поэтому перед загрузкой сцены динамические шрифты
// сбрасываются, и атлас собирается заново из тех символов, что реально нужны.
static class TmpDynamicFontReset
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ResetDynamicFonts()
    {
        var visited = new HashSet<TMP_FontAsset>();
        Reset(TMP_Settings.defaultFontAsset, visited);
        if(TMP_Settings.fallbackFontAssets != null){
            foreach(TMP_FontAsset font in TMP_Settings.fallbackFontAssets) Reset(font, visited);
        }
    }

    static void Reset(TMP_FontAsset font, HashSet<TMP_FontAsset> visited)
    {
        if(font == null || !visited.Add(font)) return;
        if(font.atlasPopulationMode == AtlasPopulationMode.Dynamic) font.ClearFontAssetData();
        if(font.fallbackFontAssetTable == null) return;
        foreach(TMP_FontAsset fallback in font.fallbackFontAssetTable) Reset(fallback, visited);
    }
}
