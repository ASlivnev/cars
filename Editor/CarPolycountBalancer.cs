using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Выравнивает детализацию машин: у префабов, где видимых треугольников больше MaxTriangles,
// меши упрощаются (MeshLodUtility - meshoptimizer внутри Unity) до TargetTriangles ±15%.
// Упрощение не двигает вершины, а только выбрасывает треугольники - UV и текстуры сохраняются.
// Исходные модели (fbx/blend/glb) не меняются: упрощённые копии сохраняются в SimplifiedDir и
// подставляются в MeshFilter префаба. Повторный запуск берёт исходный меш заново.
public static class CarPolycountBalancer
{
    const string PrefabsDir = "Assets/Prefabs";
    const string SimplifiedDir = "Assets/Arena/Cars/Simplified";
    public const int TargetTriangles = 3000;
    public const int MaxTriangles = 3450;    // +15%
    public const int MinTriangles = 2400;

    class Part
    {
        public MeshFilter filter;
        public Mesh source;          // исходный меш (не упрощённая копия)
        public Mesh lodMesh;         // копия источника с уровнями детализации
        public List<int> levelTris = new List<int>();
        public int level;
        public int Tris => levelTris[level];
    }

    [MenuItem("Tools/Arena/Balance Car Polycount")]
    public static void BalanceAll()
    {
        Directory.CreateDirectory(SimplifiedDir);
        var report = new StringBuilder();
        foreach(string guid in AssetDatabase.FindAssets("t:Prefab", new[]{ PrefabsDir })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(asset == null || asset.GetComponent<PrometeoCarController>() == null) continue;
            report.AppendLine(Balance(path));
        }
        AssetDatabase.SaveAssets();
        Debug.Log("CarPolycountBalancer:\n" + report);
    }

    static string Balance(string prefabPath)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try{
            var parts = new List<Part>();
            foreach(MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true)){
                Renderer r = mf.GetComponent<Renderer>();
                if(r == null || !r.enabled || !Active(mf.transform) || mf.sharedMesh == null) continue;
                Mesh source = SourceOf(mf.sharedMesh);
                parts.Add(new Part{ filter = mf, source = source });
            }

            int sourceTotal = 0;
            foreach(Part p in parts) sourceTotal += Triangles(p.source);
            if(sourceTotal <= MaxTriangles){
                // В норме - возвращаем исходные меши, если раньше упрощали.
                bool changed = false;
                foreach(Part p in parts){
                    if(p.filter.sharedMesh != p.source){ p.filter.sharedMesh = p.source; changed = true; }
                }
                if(changed) PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return $"{root.name}: {sourceTotal} - в норме";
            }

            // Уровни детализации каждой части.
            var lodCache = new Dictionary<Mesh, Part>();
            foreach(Part p in parts){
                if(lodCache.TryGetValue(p.source, out Part same)){
                    p.lodMesh = same.lodMesh;
                    p.levelTris = same.levelTris;
                    continue;
                }
                p.lodMesh = Object.Instantiate(p.source);
                MeshLodUtility.GenerateMeshLods(p.lodMesh, 8);
                for(int level = 0; level < Mathf.Max(1, p.lodMesh.lodCount); level++){
                    int tris = 0;
                    for(int s = 0; s < p.lodMesh.subMeshCount; s++){
                        tris += p.lodMesh.lodCount > 0 ? (int)p.lodMesh.GetLod(s, level).indexCount / 3 : (int)p.lodMesh.GetIndexCount(s) / 3;
                    }
                    p.levelTris.Add(tris);
                }
                lodCache[p.source] = p;
            }

            // Сначала упрощаем повторяющиеся детали (четыре одинаковых колеса заметны меньше
            // кузова), среди равных - дающие больший выигрыш. Шаг, после которого машина ушла бы
            // ниже MinTriangles, не делаем.
            int total = sourceTotal;
            while(total > MaxTriangles){
                Mesh best = null;
                int bestCount = 0, bestGain = 0;
                var groups = new Dictionary<Mesh, (int count, int gain)>();
                foreach(Part p in parts){
                    if(p.level + 1 >= p.levelTris.Count || p.levelTris[p.level + 1] < 60) continue;
                    groups.TryGetValue(p.source, out var g);
                    groups[p.source] = (g.count + 1, g.gain + p.Tris - p.levelTris[p.level + 1]);
                }
                foreach(var pair in groups){
                    var g = pair.Value;
                    if(total - g.gain < MinTriangles) continue;
                    if(g.count > bestCount || (g.count == bestCount && g.gain > bestGain)){
                        best = pair.Key; bestCount = g.count; bestGain = g.gain;
                    }
                }
                if(best == null) break;
                foreach(Part p in parts){
                    if(p.source != best) continue;
                    total -= p.Tris - p.levelTris[p.level + 1];
                    p.level++;
                }
            }

            // Сохраняем упрощённые копии и подставляем в префаб.
            var saved = new Dictionary<(Mesh, int), Mesh>();
            foreach(Part p in parts){
                if(p.level == 0){
                    p.filter.sharedMesh = p.source;
                    continue;
                }
                if(!saved.TryGetValue((p.source, p.level), out Mesh simplified)){
                    simplified = ExtractLod(p.lodMesh, p.level, p.source.name);
                    string assetPath = $"{SimplifiedDir}/{root.name}_{Safe(p.source.name)}_lod{p.level}.asset";
                    Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                    if(existing == null) AssetDatabase.CreateAsset(simplified, assetPath);
                    else { EditorUtility.CopySerialized(simplified, existing); Object.DestroyImmediate(simplified); simplified = existing; }
                    // Откуда копия - чтобы повторный запуск упрощал исходник, а не уже упрощённое.
                    AssetImporter importer = AssetImporter.GetAtPath(assetPath);
                    importer.userData = AssetDatabase.GetAssetPath(p.source) + "|" + p.source.name;
                    importer.SaveAndReimport();
                    simplified = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                    saved[(p.source, p.level)] = simplified;
                }
                p.filter.sharedMesh = simplified;
            }
            foreach(Part p in lodCache.Values) Object.DestroyImmediate(p.lodMesh);

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return $"{root.name}: {sourceTotal} -> {total}";
        }finally{
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Новый меш: те же вершины, индексы - уровня level каждого подмеша.
    static Mesh ExtractLod(Mesh lodMesh, int level, string sourceName)
    {
        var result = new Mesh{ name = sourceName + "_lod" + level };
        result.indexFormat = lodMesh.indexFormat;
        result.vertices = lodMesh.vertices;
        result.normals = lodMesh.normals;
        result.tangents = lodMesh.tangents;
        result.colors32 = lodMesh.colors32;
        var uv = new List<Vector4>();
        for(int channel = 0; channel < 8; channel++){
            if(!lodMesh.HasVertexAttribute(VertexAttribute.TexCoord0 + channel)) continue;
            lodMesh.GetUVs(channel, uv);
            result.SetUVs(channel, uv);
        }
        result.subMeshCount = lodMesh.subMeshCount;

        using(Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(lodMesh)){
            Mesh.MeshData md = data[0];
            bool wide = md.indexFormat == IndexFormat.UInt32;
            NativeArray<int> idx32 = wide ? md.GetIndexData<int>() : default;
            NativeArray<ushort> idx16 = wide ? default : md.GetIndexData<ushort>();
            for(int s = 0; s < lodMesh.subMeshCount; s++){
                MeshLodRange range = lodMesh.GetLod(s, level);
                var tris = new int[range.indexCount];
                for(int i = 0; i < tris.Length; i++){
                    int k = (int)range.indexStart + i;
                    tris[i] = wide ? idx32[k] : idx16[k];
                }
                result.SetTriangles(tris, s, false);
            }
        }
        result.RecalculateBounds();
        return result;
    }

    // Если в префабе уже стоит наша упрощённая копия - находим исходник по имени (до "_lod").
    static Mesh SourceOf(Mesh mesh)
    {
        string path = AssetDatabase.GetAssetPath(mesh);
        if(!path.StartsWith(SimplifiedDir)) return mesh;
        string origin = AssetImporter.GetAtPath(path)?.userData;
        if(string.IsNullOrEmpty(origin) || !origin.Contains("|")) return mesh;
        string[] parts = origin.Split('|');
        foreach(Object o in AssetDatabase.LoadAllAssetsAtPath(parts[0])){
            if(o is Mesh m && m.name == parts[1]) return m;
        }
        return mesh;
    }

    static int Triangles(Mesh m)
    {
        int t = 0;
        for(int s = 0; s < m.subMeshCount; s++) t += (int)m.GetIndexCount(s) / 3;
        return t;
    }

    static bool Active(Transform t)
    {
        for(; t != null; t = t.parent) if(!t.gameObject.activeSelf) return false;
        return true;
    }

    static string Safe(string s)
    {
        foreach(char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Replace(' ', '_').Replace('.', '_');
    }
}
