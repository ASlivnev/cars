using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Строит арену "Городские развалины" в сцене Arena2: Tools > Arena > Build Ruined City (Arena2).
//
// 1. Из моделей Meshy (Assets/Arena/RuinedCity/Models/*.glb) собирает префабы в
//    Assets/Prefabs/RuinedCity: здания на слое Obstacles (боты объезжают, удар наносит урон),
//    мелкие объекты на слое Destructible с компонентом DestructibleProp (ломаются тараном и пулями).
// 2. Генерирует дороги, тротуары, разметку, стены по периметру и трамплины.
// 3. Удаляет из Arena2 старое окружение (машины, камера, свет, UI и GameManager остаются),
//    расставляет город, переносит машины на точки спавна и запекает NavMesh под размер машины.
//
// Повторный запуск полностью пересобирает город - раскладка детерминирована (фиксированный seed).
public static class RuinedCityBuilder
{
    const string ArenaDir = "Assets/Arena/RuinedCity";
    const string ModelsDir = ArenaDir + "/Models";
    const string GeneratedDir = ArenaDir + "/Generated";
    const string PrefabsDir = "Assets/Prefabs/RuinedCity";
    const string ScenePath = "Assets/Scenes/Arena2.unity";
    const string CityRootName = "RuinedCity";

    const int DefaultLayer = 0;
    const int ObstaclesLayer = 6;
    const int DestructibleLayer = 7;
    const string DestructibleLayerName = "Destructible";

    // Игровая зона - квадрат 2*HalfSize, по краю - стена. Улицы идут сеткой по StreetLines в обе
    // стороны, между ними кварталы 44x44. Четыре центральных квартала объединены в площадь.
    const float HalfSize = 160f;
    const float StreetHalfWidth = 8f;
    const float BlockHalf = 22f;
    const float PlazaHalf = 52f;
    static readonly float[] StreetLines = { -120f, -60f, 0f, 60f, 120f };
    static readonly float[] BlockCenters = { -90f, -30f, 30f, 90f };

    class PropDef
    {
        public string name;
        public bool destructible;
        public bool meshCollider;
        public float length;          // наибольший горизонтальный размер после масштабирования
        public float height;          // если > 0 - масштаб по высоте (length тогда - ограничение)
        public float health = 10f;
        public float instantBreakSpeed = 30f;
        public int debris = 8;
        public float explosionRadius;
        public bool footprintCollider; // коллайдер только вокруг основания (столбы)
        public float metallic;         // Meshy отдаёт metallicFactor = 1, из-за чего бетон блестит как металл
    }

    static readonly PropDef[] Defs = {
        new PropDef{ name = "RuinedApartment", meshCollider = true, height = 24f, length = 16f },
        new PropDef{ name = "BrokenSkyscraper", meshCollider = true, height = 40f, length = 26f },
        new PropDef{ name = "BurnedShop", meshCollider = true, length = 17f },
        new PropDef{ name = "RubblePile", meshCollider = true, length = 14f },
        new PropDef{ name = "RuinedGasStation", meshCollider = true, length = 30f, metallic = 0.1f },
        new PropDef{ name = "BurnedBus", length = 11f, metallic = 0.3f },
        new PropDef{ name = "WreckedCar", destructible = true, length = 4.6f, health = 30f, instantBreakSpeed = 60f, debris = 14, metallic = 0.3f },
        new PropDef{ name = "ConcreteBarrier", destructible = true, length = 3.2f, health = 25f, instantBreakSpeed = 50f, debris = 10 },
        new PropDef{ name = "CrateStack", destructible = true, length = 2.6f, health = 6f, instantBreakSpeed = 15f, debris = 10 },
        new PropDef{ name = "OilBarrels", destructible = true, length = 2.2f, health = 5f, instantBreakSpeed = 20f, debris = 8, explosionRadius = 8f, metallic = 0.3f },
        new PropDef{ name = "BrokenTrafficLight", destructible = true, height = 6f, length = 5f, health = 8f, instantBreakSpeed = 25f, debris = 6, footprintCollider = true, metallic = 0.3f },
        new PropDef{ name = "WoodBarricade", destructible = true, length = 4.2f, health = 10f, instantBreakSpeed = 25f, debris = 12 },
        new PropDef{ name = "RuinedBusStop", destructible = true, length = 5f, health = 15f, instantBreakSpeed = 35f, debris = 12, metallic = 0.2f },
    };

    static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    static readonly Dictionary<string, Vector2> footprints = new Dictionary<string, Vector2>();
    static readonly List<Vector3> occupied = new List<Vector3>(); // x, z, радиус
    static System.Random rnd;

    static Material asphaltMat, sidewalkMat, plazaMat, dirtMat, markingMat, wallMat, rampMat;

    // Точки спавна машин (позиция x/z и поворот) - на кольцевой улице и на въездах к площади.
    static readonly Vector3[] SpawnPoints = {
        new Vector3(0f, -120f, 0f),
        new Vector3(-120f, -120f, 45f),
        new Vector3(120f, -120f, -45f),
        new Vector3(-120f, 0f, 90f),
        new Vector3(120f, 0f, -90f),
        new Vector3(-120f, 120f, 135f),
        new Vector3(120f, 120f, -135f),
        new Vector3(0f, 120f, 180f),
    };

    [MenuItem("Tools/Arena/Build Ruined City (Arena2)")]
    public static void BuildAll()
    {
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        rnd = new System.Random(2026);
        occupied.Clear();

        EnsureFolders();
        EnsureLayer(DestructibleLayer, DestructibleLayerName);
        CreateMaterials();
        BuildPrefabs();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        CleanupScene();

        GameObject city = new GameObject(CityRootName);
        BuildGround(city.transform);
        BuildBoundary(city.transform);
        ReserveSpawnPoints();
        BuildPlaza(city.transform);
        BuildBlocks(city.transform);
        BuildOuterStrips(city.transform);
        BuildStreetProps(city.transform);
        BuildSkyline(city.transform);

        PlaceCars();
        SetupCameraAndLighting();
        BakeNavMesh(city);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("RuinedCityBuilder: арена построена и сохранена в " + ScenePath);
    }

    [MenuItem("Tools/Arena/Rebuild Ruined City Prefabs Only")]
    public static void BuildPrefabsOnly()
    {
        EnsureFolders();
        EnsureLayer(DestructibleLayer, DestructibleLayerName);
        CreateMaterials();
        BuildPrefabs();
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ подготовка

    static void EnsureFolders()
    {
        Directory.CreateDirectory(ModelsDir);
        Directory.CreateDirectory(GeneratedDir);
        Directory.CreateDirectory(PrefabsDir);
        AssetDatabase.Refresh();
    }

    static void EnsureLayer(int index, string layerName)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layer = tagManager.FindProperty("layers").GetArrayElementAtIndex(index);
        if(string.IsNullOrEmpty(layer.stringValue)){
            layer.stringValue = layerName;
            tagManager.ApplyModifiedProperties();
        }else if(layer.stringValue != layerName){
            Debug.LogWarning($"RuinedCityBuilder: слой {index} уже занят ('{layer.stringValue}'), разрушаемые объекты всё равно кладутся на него");
        }
    }

    static void CreateMaterials()
    {
        asphaltMat = MakeMaterial("Asphalt", MakeNoiseTexture("Asphalt", new Color(0.13f, 0.13f, 0.14f), new Color(0.26f, 0.25f, 0.25f), 0, 40), Color.white, 0.12f);
        sidewalkMat = MakeMaterial("Sidewalk", MakeNoiseTexture("Sidewalk", new Color(0.36f, 0.35f, 0.33f), new Color(0.52f, 0.5f, 0.47f), 64, 25), Color.white, 0.08f);
        plazaMat = MakeMaterial("Plaza", MakeNoiseTexture("Plaza", new Color(0.4f, 0.36f, 0.31f), new Color(0.58f, 0.53f, 0.46f), 32, 30), Color.white, 0.08f);
        dirtMat = MakeMaterial("Dirt", MakeNoiseTexture("Dirt", new Color(0.26f, 0.21f, 0.15f), new Color(0.43f, 0.36f, 0.27f), 0, 10), Color.white, 0.03f);
        markingMat = MakeMaterial("Marking", null, new Color(0.78f, 0.72f, 0.5f), 0.1f);
        wallMat = MakeMaterial("Wall", MakeNoiseTexture("Wall", new Color(0.33f, 0.32f, 0.3f), new Color(0.5f, 0.48f, 0.44f), 128, 35), Color.white, 0.05f);
        rampMat = MakeMaterial("Ramp", MakeNoiseTexture("RampMetal", new Color(0.3f, 0.2f, 0.12f), new Color(0.5f, 0.35f, 0.2f), 0, 20), Color.white, 0.3f);
    }

    static Material MakeMaterial(string matName, Texture2D tex, Color color, float smoothness)
    {
        string path = GeneratedDir + "/" + matName + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if(mat == null){
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetTexture("_BaseMap", tex);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Бесшовная текстура: несколько октав value noise на зацикленной решётке + опционально швы
    // плитки (tileSize пикселей) и трещины. UV у дорог и тротуаров - мировые координаты, поэтому
    // текстура повторяется по всей арене без видимых стыков.
    static Texture2D MakeNoiseTexture(string texName, Color dark, Color light, int tileSize, int crackCount)
    {
        const int size = 256;
        var random = new System.Random(texName.GetHashCode());
        var pixels = new Color[size * size];

        float[][] octaves = { Lattice(random, 8), Lattice(random, 16), Lattice(random, 64) };
        int[] periods = { 8, 16, 64 };
        float[] weights = { 0.5f, 0.3f, 0.2f };

        for(int y = 0; y < size; y++){
            for(int x = 0; x < size; x++){
                float n = 0f;
                for(int o = 0; o < octaves.Length; o++){
                    n += SampleLattice(octaves[o], periods[o], x / (float)size, y / (float)size) * weights[o];
                }
                Color c = Color.Lerp(dark, light, n);
                if(tileSize > 0 && (x % tileSize < 2 || y % tileSize < 2)){
                    c *= 0.72f;
                }
                c.a = 1f;
                pixels[y * size + x] = c;
            }
        }

        for(int i = 0; i < crackCount; i++){
            float px = random.Next(size), py = random.Next(size);
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            int length = random.Next(10, 50);
            for(int s = 0; s < length; s++){
                angle += ((float)random.NextDouble() - 0.5f) * 0.8f;
                px += Mathf.Cos(angle);
                py += Mathf.Sin(angle);
                int ix = ((int)px % size + size) % size;
                int iy = ((int)py % size + size) % size;
                pixels[iy * size + ix] *= 0.55f;
                pixels[iy * size + ix].a = 1f;
            }
        }

        var tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        tex.SetPixels(pixels);
        tex.Apply();

        string path = GeneratedDir + "/" + texName + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 4;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static float[] Lattice(System.Random random, int period)
    {
        var values = new float[period * period];
        for(int i = 0; i < values.Length; i++) values[i] = (float)random.NextDouble();
        return values;
    }

    static float SampleLattice(float[] lattice, int period, float u, float v)
    {
        float x = u * period, y = v * period;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = Mathf.SmoothStep(0f, 1f, x - x0), fy = Mathf.SmoothStep(0f, 1f, y - y0);
        int x1 = (x0 + 1) % period, y1 = (y0 + 1) % period;
        x0 %= period; y0 %= period;
        float a = Mathf.Lerp(lattice[y0 * period + x0], lattice[y0 * period + x1], fx);
        float b = Mathf.Lerp(lattice[y1 * period + x0], lattice[y1 * period + x1], fx);
        return Mathf.Lerp(a, b, fy);
    }

    // ------------------------------------------------------------------ префабы

    static void BuildPrefabs()
    {
        prefabs.Clear();
        footprints.Clear();

        GameObject explosion = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Effects/Explosion/BigExplosion.prefab");
        AudioClip boom = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sounds/CarBoom.mp3");
        AudioClip hit = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sounds/CarHit.mp3");

        foreach(PropDef def in Defs){
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsDir + "/" + def.name + ".glb");
            if(model == null){
                Debug.LogWarning("RuinedCityBuilder: нет модели " + def.name + ".glb в " + ModelsDir + " - объект пропущен");
                continue;
            }

            var root = new GameObject(def.name);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
            visual.name = "Model";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            ReplaceMaterials(visual, def);

            // Длинную сторону модели разворачиваем вдоль локальной Z - тогда поворот yaw при
            // расстановке однозначен: yaw вдоль улицы ставит машину/автобус/блок вдоль улицы.
            Bounds b = RendererBounds(visual);
            if(b.size.x > b.size.z){
                visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                b = RendererBounds(visual);
            }
            float horizontal = Mathf.Max(b.size.x, b.size.z);
            float scale = def.height > 0f
                ? Mathf.Min(def.height / b.size.y, def.length / horizontal)
                : def.length / horizontal;
            visual.transform.localScale = Vector3.one * scale;

            // Пивот - в центре основания: объекты ставятся на землю просто по позиции.
            b = RendererBounds(visual);
            float sink = def.destructible ? 0.02f : 0.15f;
            visual.transform.localPosition = new Vector3(-b.center.x, -b.min.y - sink, -b.center.z);
            b = RendererBounds(visual);

            int layer = def.destructible ? DestructibleLayer : ObstaclesLayer;

            if(def.meshCollider){
                foreach(MeshFilter mf in visual.GetComponentsInChildren<MeshFilter>()){
                    if(mf.sharedMesh == null) continue;
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
            }else{
                BoxCollider box = root.AddComponent<BoxCollider>();
                Bounds colliderBounds = def.footprintCollider ? FootprintBounds(visual, b) : b;
                box.center = colliderBounds.center;
                box.size = new Vector3(colliderBounds.size.x * 0.92f, colliderBounds.size.y, colliderBounds.size.z * 0.92f);
            }

            if(def.destructible){
                DestructibleProp prop = root.AddComponent<DestructibleProp>();
                prop.health = def.health;
                prop.instantBreakSpeed = def.instantBreakSpeed;
                prop.debrisCount = def.debris;
                prop.explosionRadius = def.explosionRadius;
                prop.breakEffect = def.explosionRadius > 0f ? explosion : null;
                prop.breakSound = def.explosionRadius > 0f ? boom : hit;
            }

            SetLayerRecursively(root, layer);
            if(!def.destructible){
                foreach(Transform t in root.GetComponentsInChildren<Transform>()){
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                }
            }

            SavePrefab(root, def.name);
            footprints[def.name] = new Vector2(b.size.x, b.size.z);
        }

        BuildRampPrefab();
        BuildWallPrefab();
    }

    // Материалы внутри .glb только для чтения - делаем копии рядом (Generated/Mat_*.mat) с
    // приглушённой металличностью и назначаем их в префабе.
    static void ReplaceMaterials(GameObject visual, PropDef def)
    {
        int index = 0;
        foreach(Renderer rend in visual.GetComponentsInChildren<Renderer>()){
            Material[] mats = rend.sharedMaterials;
            for(int i = 0; i < mats.Length; i++){
                if(mats[i] == null) continue;
                var copy = new Material(mats[i]);
                if(copy.HasProperty("metallicFactor")) copy.SetFloat("metallicFactor", def.metallic);
                if(copy.HasProperty("_Metallic")) copy.SetFloat("_Metallic", def.metallic);

                string path = GeneratedDir + "/Mat_" + def.name + (index > 0 ? "_" + index : "") + ".mat";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(copy, path);
                mats[i] = copy;
                index++;
            }
            rend.sharedMaterials = mats;
        }
    }

    static Bounds RendererBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if(renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = renderers[0].bounds;
        for(int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return b;
    }

    // Для столбов (светофор): коробка только вокруг вершин ниже 1.5 м - иначе наклонённая стрела
    // светофора давала бы огромный невидимый коллайдер поперёк дороги.
    static Bounds FootprintBounds(GameObject visual, Bounds full)
    {
        bool any = false;
        Bounds b = new Bounds();
        foreach(MeshFilter mf in visual.GetComponentsInChildren<MeshFilter>()){
            if(mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Matrix4x4 m = mf.transform.localToWorldMatrix;
            foreach(Vector3 v in mf.sharedMesh.vertices){
                Vector3 w = m.MultiplyPoint3x4(v);
                if(w.y > 1.5f) continue;
                if(!any){ b = new Bounds(w, Vector3.zero); any = true; }
                else b.Encapsulate(w);
            }
        }
        if(!any) return full;

        Vector3 size = new Vector3(Mathf.Max(b.size.x, 0.6f), Mathf.Min(full.size.y, 4f), Mathf.Max(b.size.z, 0.6f));
        return new Bounds(new Vector3(b.center.x, size.y * 0.5f, b.center.z), size);
    }

    static void SetLayerRecursively(GameObject go, int layer)
    {
        foreach(Transform t in go.GetComponentsInChildren<Transform>(true)){
            t.gameObject.layer = layer;
        }
    }

    static void SavePrefab(GameObject root, string prefabName)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsDir + "/" + prefabName + ".prefab");
        Object.DestroyImmediate(root);
        prefabs[prefabName] = prefab;
    }

    // Трамплин - клин 5x9 м высотой 1.6 м. Слой Default: удар о него не наносит урона, а NavMesh
    // проходит по нему как по обычной дороге.
    static void BuildRampPrefab()
    {
        const float w = 5f, l = 9f, h = 1.6f;
        Vector3 a = new Vector3(-w / 2, 0, 0), bb = new Vector3(w / 2, 0, 0);
        Vector3 c = new Vector3(-w / 2, 0, l), d = new Vector3(w / 2, 0, l);
        Vector3 e = new Vector3(-w / 2, h, l), f = new Vector3(w / 2, h, l);

        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();
        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3){
            int i = verts.Count;
            verts.AddRange(new[]{ p0, p1, p2, p3 });
            uvs.AddRange(new[]{ new Vector2(0, 0), new Vector2(0, 2), new Vector2(1, 2), new Vector2(1, 0) });
            tris.AddRange(new[]{ i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        void Tri(Vector3 p0, Vector3 p1, Vector3 p2){
            int i = verts.Count;
            verts.AddRange(new[]{ p0, p1, p2 });
            uvs.AddRange(new[]{ new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1) });
            tris.AddRange(new[]{ i, i + 1, i + 2 });
        }
        Quad(a, e, f, bb);   // наклонная поверхность
        Quad(d, f, e, c);    // задняя стенка
        Quad(a, bb, d, c);   // дно
        Tri(a, c, e);        // левый бок
        Tri(bb, f, d);       // правый бок

        var mesh = new Mesh{ name = "RampMesh" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetUVs(0, uvs);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh = SaveMeshAsset(mesh, "RampMesh");

        var root = new GameObject("Ramp");
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterial = rampMat;
        var col = root.AddComponent<MeshCollider>();
        col.sharedMesh = mesh;
        col.convex = true;
        GameObjectUtility.SetStaticEditorFlags(root, StaticEditorFlags.BatchingStatic);
        SavePrefab(root, "Ramp");
    }

    // Сегмент бетонной стены периметра 20x6x2 м. Слой Obstacles - как стены на обычной арене.
    static void BuildWallPrefab()
    {
        var root = new GameObject("CityWallSegment");
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 3f, 0f);
        body.transform.localScale = new Vector3(20f, 6f, 2f);
        body.GetComponent<Renderer>().sharedMaterial = wallMat;

        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cap.name = "Cap";
        cap.transform.SetParent(root.transform, false);
        cap.transform.localPosition = new Vector3(0f, 6.2f, 0f);
        cap.transform.localScale = new Vector3(20.2f, 0.4f, 2.4f);
        cap.GetComponent<Renderer>().sharedMaterial = rampMat;
        Object.DestroyImmediate(cap.GetComponent<Collider>());

        SetLayerRecursively(root, ObstaclesLayer);
        foreach(Transform t in root.GetComponentsInChildren<Transform>()){
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }
        SavePrefab(root, "CityWallSegment");
    }

    static Mesh SaveMeshAsset(Mesh mesh, string meshName)
    {
        string path = GeneratedDir + "/" + meshName + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // ------------------------------------------------------------------ сцена

    // Оставляем всё игровое (машины, камера, свет, UI, GameManager, звуки), удаляем окружение
    // старой арены и предыдущую сборку города.
    static void CleanupScene()
    {
        foreach(GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects()){
            bool keep = root.GetComponentInChildren<PrometeoCarController>(true) != null
                || root.GetComponentInChildren<Camera>(true) != null
                || root.GetComponentInChildren<Light>(true) != null
                || root.GetComponentInChildren<Canvas>(true) != null
                || root.GetComponentInChildren<GameManager>(true) != null
                || root.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) != null
                || root.name == "Sounds";
            if(root.name == CityRootName || root.name == "ArenaNavMesh") keep = false;
            if(!keep) Object.DestroyImmediate(root);
        }
    }

    static Transform Group(Transform parent, string groupName)
    {
        var go = new GameObject(groupName);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static void BuildGround(Transform city)
    {
        Transform ground = Group(city, "Ground");

        // Физическая земля - одна большая коробка, верх на y = 0. Покрытия сверху - плоские меши без
        // коллайдеров, чтобы колёса не цеплялись за стыки.
        GameObject floor = new GameObject("GroundCollider");
        floor.transform.SetParent(ground, false);
        BoxCollider box = floor.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, -0.5f, 0f);
        box.size = new Vector3(480f, 1f, 480f);

        var asphalt = new List<Rect>{ Rect.MinMaxRect(-HalfSize, -HalfSize, HalfSize, HalfSize) };
        var dirt = new List<Rect>{
            Rect.MinMaxRect(-240f, -240f, 240f, -HalfSize), Rect.MinMaxRect(-240f, HalfSize, 240f, 240f),
            Rect.MinMaxRect(-240f, -HalfSize, -HalfSize, HalfSize), Rect.MinMaxRect(HalfSize, -HalfSize, 240f, HalfSize),
        };
        var sidewalk = new List<Rect>();
        var plaza = new List<Rect>{ Rect.MinMaxRect(-PlazaHalf, -PlazaHalf, PlazaHalf, PlazaHalf) };
        var markings = new List<Rect>();

        foreach(float bx in BlockCenters){
            foreach(float bz in BlockCenters){
                if(IsPlazaBlock(bx, bz)) continue;
                if(BlockType(bx, bz) == "Parking") continue; // у стоянки асфальт с разметкой
                sidewalk.Add(Rect.MinMaxRect(bx - BlockHalf, bz - BlockHalf, bx + BlockHalf, bz + BlockHalf));
            }
        }
        // Полосы между кольцевой улицей и стеной.
        float inner = 120f + StreetHalfWidth;
        sidewalk.Add(Rect.MinMaxRect(-HalfSize, -HalfSize, HalfSize, -inner));
        sidewalk.Add(Rect.MinMaxRect(-HalfSize, inner, HalfSize, HalfSize));
        sidewalk.Add(Rect.MinMaxRect(-HalfSize, -inner, -inner, inner));
        sidewalk.Add(Rect.MinMaxRect(inner, -inner, HalfSize, inner));

        // Прерывистая осевая разметка и пешеходные переходы.
        foreach(float s in StreetLines){
            for(float t = -inner; t < inner; t += 6f){
                if(NearIntersection(t)) continue;
                if(Mathf.Abs(s) < PlazaHalf && Mathf.Abs(t) < PlazaHalf) continue;
                markings.Add(Rect.MinMaxRect(t, s - 0.12f, t + 3f, s + 0.12f));
                markings.Add(Rect.MinMaxRect(s - 0.12f, t, s + 0.12f, t + 3f));
            }
        }
        foreach(float sx in StreetLines){
            foreach(float sz in StreetLines){
                if(Mathf.Abs(sx) < PlazaHalf && Mathf.Abs(sz) < PlazaHalf) continue;
                foreach(int dir in new[]{ -1, 1 }){
                    float cx = sx + dir * (StreetHalfWidth + 2f);
                    float cz = sz + dir * (StreetHalfWidth + 2f);
                    for(float k = -StreetHalfWidth + 1f; k < StreetHalfWidth - 1f; k += 1.4f){
                        if(Mathf.Abs(cx) < inner) markings.Add(Rect.MinMaxRect(cx - 1.5f, sz + k, cx + 1.5f, sz + k + 0.6f));
                        if(Mathf.Abs(cz) < inner) markings.Add(Rect.MinMaxRect(sx + k, cz - 1.5f, sx + k + 0.6f, cz + 1.5f));
                    }
                }
            }
        }
        // Разметка парковочных мест на стоянках.
        foreach(float bx in BlockCenters){
            foreach(float bz in BlockCenters){
                if(BlockType(bx, bz) != "Parking") continue;
                foreach(float row in new[]{ -12f, 0f, 12f }){
                    for(float x = -20f; x <= 20f; x += 5f){
                        markings.Add(Rect.MinMaxRect(bx + x - 0.1f, bz + row - 2.6f, bx + x + 0.1f, bz + row + 2.6f));
                    }
                }
            }
        }

        AddFlatMesh(ground, "Asphalt", asphalt, asphaltMat, 0f, 8f);
        AddFlatMesh(ground, "Dirt", dirt, dirtMat, 0f, 10f);
        AddFlatMesh(ground, "Sidewalks", sidewalk, sidewalkMat, 0.02f, 6f);
        AddFlatMesh(ground, "Plaza", plaza, plazaMat, 0.025f, 8f);
        AddFlatMesh(ground, "Markings", markings, markingMat, 0.035f, 4f);
    }

    static bool NearIntersection(float t)
    {
        foreach(float s in StreetLines){
            if(Mathf.Abs(t - s) < StreetHalfWidth + 4f || Mathf.Abs(t + 3f - s) < StreetHalfWidth + 4f) return true;
        }
        return false;
    }

    static void AddFlatMesh(Transform parent, string meshName, List<Rect> rects, Material mat, float y, float uvTile)
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        foreach(Rect r in rects){
            int i = verts.Count;
            verts.Add(new Vector3(r.xMin, y, r.yMin));
            verts.Add(new Vector3(r.xMin, y, r.yMax));
            verts.Add(new Vector3(r.xMax, y, r.yMax));
            verts.Add(new Vector3(r.xMax, y, r.yMin));
            uvs.Add(new Vector2(r.xMin, r.yMin) / uvTile);
            uvs.Add(new Vector2(r.xMin, r.yMax) / uvTile);
            uvs.Add(new Vector2(r.xMax, r.yMax) / uvTile);
            uvs.Add(new Vector2(r.xMax, r.yMin) / uvTile);
            tris.AddRange(new[]{ i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        var mesh = new Mesh{ name = "City_" + meshName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        mesh = SaveMeshAsset(mesh, "City_" + meshName);

        var go = new GameObject(meshName);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    static void BuildBoundary(Transform city)
    {
        Transform walls = Group(city, "BoundaryWalls");
        float wallPos = HalfSize + 1f;
        for(float t = -HalfSize; t <= HalfSize; t += 20f){
            Place("CityWallSegment", new Vector3(t, 0f, -wallPos), 0f, walls, 1f);
            Place("CityWallSegment", new Vector3(t, 0f, wallPos), 180f, walls, 1f);
            Place("CityWallSegment", new Vector3(-wallPos, 0f, t), 90f, walls, 1f);
            Place("CityWallSegment", new Vector3(wallPos, 0f, t), -90f, walls, 1f);
        }
    }

    static void ReserveSpawnPoints()
    {
        foreach(Vector3 sp in SpawnPoints){
            occupied.Add(new Vector3(sp.x, sp.y, 14f));
        }
    }

    // Центральная площадь: груда обломков-памятник в центре, кольцо бетонных блоков вокруг неё,
    // трамплины на четырёх лучах, автобус-баррикада и россыпь бочек/ящиков.
    static void BuildPlaza(Transform city)
    {
        Transform plaza = Group(city, "Plaza");

        PlaceChecked("RubblePile", 0f, 0f, Rand(0f, 360f), plaza, 1.5f, 11f);
        for(int i = 0; i < 10; i++){
            float angle = i * 36f + 18f;
            Vector3 p = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 17f;
            PlaceChecked("ConcreteBarrier", p.x, p.z, angle + 90f, plaza, 1f, 1.6f);
        }

        float[][] ramps = { new[]{ 32f, 8f, 90f }, new[]{ -32f, -8f, -90f }, new[]{ -8f, 32f, 0f }, new[]{ 8f, -32f, 180f } };
        foreach(float[] r in ramps){
            PlaceChecked("Ramp", r[0], r[1], r[2], plaza, 1f, 6f);
        }

        PlaceChecked("BurnedBus", -34f, 30f, 35f, plaza, 1f, 7f);
        PlaceChecked("BurnedBus", 36f, -30f, -60f, plaza, 1f, 7f);

        float[][] clusters = { new[]{ 24f, 24f }, new[]{ -24f, -24f }, new[]{ 40f, 14f }, new[]{ -40f, -14f }, new[]{ 14f, -42f }, new[]{ -14f, 42f } };
        string[] clusterProps = { "OilBarrels", "CrateStack", "WreckedCar", "WoodBarricade" };
        foreach(float[] c in clusters){
            int count = rnd.Next(2, 4);
            for(int i = 0; i < count; i++){
                string prop = clusterProps[rnd.Next(clusterProps.Length)];
                PlaceChecked(prop, c[0] + Rand(-5f, 5f), c[1] + Rand(-5f, 5f), Rand(0f, 360f), plaza, 1f, 2.5f);
            }
        }

        float[][] corners = { new[]{ 49f, 49f }, new[]{ -49f, 49f }, new[]{ 49f, -49f }, new[]{ -49f, -49f } };
        foreach(float[] c in corners){
            PlaceChecked("BrokenTrafficLight", c[0], c[1], Rand(0f, 360f), plaza, 1f, 1.5f);
        }
        PlaceChecked("RuinedBusStop", 0f, 48f, 0f, plaza, 1f, 3f);
        PlaceChecked("RuinedBusStop", 0f, -48f, 180f, plaza, 1f, 3f);
    }

    static bool IsPlazaBlock(float bx, float bz)
    {
        return Mathf.Abs(bx) < PlazaHalf && Mathf.Abs(bz) < PlazaHalf;
    }

    // Раскладка кварталов задана вручную - чтобы разные части города отличались и в каждом
    // районе был свой ориентир (небоскрёб, заправка, стоянка, развалины).
    static string BlockType(float bx, float bz)
    {
        int ix = System.Array.IndexOf(BlockCenters, bx);
        int iz = System.Array.IndexOf(BlockCenters, bz);
        string[,] layout = {
            // ix = 0       1             2             3          (iz снизу вверх)
            { "Tower",      "Apartments", "Ruins",      "Parking"    }, // ix 0 (x = -90): iz 0..3
            { "Apartments", "Plaza",      "Plaza",      "Tower"      }, // ix 1 (x = -30)
            { "Parking",    "Plaza",      "Plaza",      "Ruins"      }, // ix 2 (x =  30)
            { "Apartments", "GasStation", "Tower",      "Apartments" }, // ix 3 (x =  90)
        };
        return layout[ix, iz];
    }

    static void BuildBlocks(Transform city)
    {
        Transform blocks = Group(city, "Blocks");
        foreach(float bx in BlockCenters){
            foreach(float bz in BlockCenters){
                string type = BlockType(bx, bz);
                if(type == "Plaza") continue;

                Transform block = Group(blocks, $"{type} ({bx}, {bz})");
                int k = rnd.Next(4); // поворот раскладки квартала на k*90 - одинаковые типы выглядят по-разному
                var c = new Vector2(bx, bz);

                switch(type){
                    case "Apartments": BuildApartmentsBlock(block, c, k); break;
                    case "Tower": BuildTowerBlock(block, c, k); break;
                    case "GasStation": BuildGasStationBlock(block, c, k); break;
                    case "Parking": BuildParkingBlock(block, c, k); break;
                    case "Ruins": BuildRuinsBlock(block, c, k); break;
                }
            }
        }
    }

    // Две многоэтажки вдоль одной стороны, сгоревший магазин и груда обломков напротив, между
    // ними - проезд-переулок с ящиками и бочками.
    static void BuildApartmentsBlock(Transform block, Vector2 c, int k)
    {
        PlaceFit("RuinedApartment", RotRect(c, Rect.MinMaxRect(-21f, 5f, -5f, 21f), k), block);
        PlaceFit("RuinedApartment", RotRect(c, Rect.MinMaxRect(5f, 5f, 21f, 21f), k), block);
        PlaceFit("BurnedShop", RotRect(c, Rect.MinMaxRect(-21f, -21f, -5f, -7f), k), block);
        if(rnd.NextDouble() < 0.5){
            PlaceFit("RubblePile", RotRect(c, Rect.MinMaxRect(6f, -21f, 21f, -8f), k), block);
        }else{
            PlaceLocal("WreckedCar", c, new Vector2(10f, -14f), k, Rand(0f, 360f), block);
            PlaceLocal("WreckedCar", c, new Vector2(17f, -10f), k, Rand(0f, 360f), block);
            PlaceLocal("CrateStack", c, new Vector2(14f, -19f), k, Rand(0f, 360f), block);
        }
        PlaceLocal("CrateStack", c, new Vector2(-10f, -1f), k, Rand(0f, 360f), block);
        PlaceLocal("OilBarrels", c, new Vector2(4f, 0f), k, Rand(0f, 360f), block);
        PlaceLocal("WoodBarricade", c, new Vector2(-2f, -3f), k, Rand(-20f, 20f) + 90f * k, block);
    }

    // Небоскрёб-ориентир в центре квартала, обнесённый бетонными блоками.
    static void BuildTowerBlock(Transform block, Vector2 c, int k)
    {
        PlaceFit("BrokenSkyscraper", RotRect(c, Rect.MinMaxRect(-14f, -14f, 14f, 14f), k), block);
        Vector2[] barriers = { new Vector2(-19f, -19f), new Vector2(19f, -19f), new Vector2(-19f, 19f), new Vector2(19f, 19f), new Vector2(0f, -19f), new Vector2(0f, 19f) };
        foreach(Vector2 p in barriers){
            PlaceLocal("ConcreteBarrier", c, p, k, Rand(0f, 360f), block);
        }
        PlaceLocal("OilBarrels", c, new Vector2(-19f, 0f), k, Rand(0f, 360f), block);
        PlaceLocal("CrateStack", c, new Vector2(19f, 2f), k, Rand(0f, 360f), block);
    }

    // Заправка с бочками у колонок - бочки взрываются, у заправки опасно.
    static void BuildGasStationBlock(Transform block, Vector2 c, int k)
    {
        PlaceFit("RuinedGasStation", RotRect(c, Rect.MinMaxRect(-20f, -8f, 20f, 20f), k), block);
        Vector2[] barrels = { new Vector2(-14f, -14f), new Vector2(-6f, -16f), new Vector2(6f, -14f), new Vector2(15f, -17f) };
        foreach(Vector2 p in barrels){
            PlaceLocal("OilBarrels", c, p, k, Rand(0f, 360f), block);
        }
        PlaceLocal("WreckedCar", c, new Vector2(-1f, -12f), k, Rand(0f, 360f), block);
        PlaceLocal("WreckedCar", c, new Vector2(11f, -19f), k, 90f * k + Rand(-20f, 20f), block);
    }

    // Открытая стоянка с рядами брошенных машин - их можно таранить насквозь.
    static void BuildParkingBlock(Transform block, Vector2 c, int k)
    {
        foreach(float row in new[]{ -12f, 0f, 12f }){
            for(float x = -17.5f; x <= 17.5f; x += 5f){
                if(rnd.NextDouble() > 0.55) continue;
                float yaw = (rnd.NextDouble() < 0.5 ? 0f : 180f) + Rand(-8f, 8f);
                PlaceAt("WreckedCar", c.x + x, c.y + row, yaw, block, 1f, 2.5f);
            }
        }
        // Разметка стоянки не поворачивается, поэтому и остальное здесь ставим без поворота k.
        PlaceLocal("Ramp", c, new Vector2(0f, -20f), 0, 90f, block);
        PlaceLocal("WoodBarricade", c, new Vector2(-20f, 6f), 0, 0f, block);
        PlaceLocal("WoodBarricade", c, new Vector2(20f, -6f), 0, 0f, block);
        PlaceLocal("RuinedBusStop", c, new Vector2(0f, 20.5f), 0, 90f, block);
    }

    // Развалины: две груды обломков, полуразрушенный магазин и трамплин между ними.
    static void BuildRuinsBlock(Transform block, Vector2 c, int k)
    {
        PlaceFit("RubblePile", RotRect(c, Rect.MinMaxRect(-21f, -21f, -3f, -3f), k), block, 1.3f);
        PlaceFit("RubblePile", RotRect(c, Rect.MinMaxRect(4f, 4f, 21f, 21f), k), block, 1.2f);
        PlaceFit("BurnedShop", RotRect(c, Rect.MinMaxRect(4f, -21f, 21f, -6f), k), block);
        PlaceLocal("Ramp", c, new Vector2(-10f, 12f), k, 90f * k + 45f, block);
        PlaceLocal("CrateStack", c, new Vector2(0f, 0f), k, Rand(0f, 360f), block);
        PlaceLocal("OilBarrels", c, new Vector2(-17f, 4f), k, Rand(0f, 360f), block);
    }

    // Полосы между кольцевой улицей и стеной: вдоль стены стоят дома и груды обломков, но не
    // сплошняком - между ними остаются карманы, куда можно заехать.
    static void BuildOuterStrips(Transform city)
    {
        Transform strips = Group(city, "OuterStrips");
        string[] options = { "RuinedApartment", "BurnedShop", "RubblePile", "BurnedShop", null };
        for(int side = 0; side < 4; side++){
            for(float t = -126f; t <= 126f; t += 36f){
                string pick = options[rnd.Next(options.Length)];
                if(pick == null) continue;
                // Локальная полоса у южной стены, затем поворот на side*90.
                Rect local = Rect.MinMaxRect(t - 15f, -HalfSize + 2f, t + 15f, -HalfSize + 20f);
                PlaceFit(pick, RotRect(Vector2.zero, local, side), strips);
            }
        }
    }

    // Мусор на улицах: брошенные машины у обочин, баррикады-шиканы поперёк части дороги,
    // светофоры на перекрёстках, остановки, бочки и ящики, сгоревшие автобусы и трамплины.
    static void BuildStreetProps(Transform city)
    {
        Transform street = Group(city, "StreetProps");

        foreach(float sx in StreetLines){
            foreach(float sz in StreetLines){
                if(Mathf.Abs(sx) < PlazaHalf && Mathf.Abs(sz) < PlazaHalf) continue;
                if(rnd.NextDouble() < 0.6){
                    float ox = (rnd.NextDouble() < 0.5 ? -1f : 1f) * (StreetHalfWidth + 1f);
                    float oz = (rnd.NextDouble() < 0.5 ? -1f : 1f) * (StreetHalfWidth + 1f);
                    PlaceChecked("BrokenTrafficLight", sx + ox, sz + oz, Rand(0f, 360f), street, 1f, 1.5f);
                }
            }
        }

        // Отрезки улиц между перекрёстками.
        var segments = new List<(Vector2 a, Vector2 b)>();
        foreach(float s in StreetLines){
            for(int i = 0; i < StreetLines.Length - 1; i++){
                float t0 = StreetLines[i] + StreetHalfWidth, t1 = StreetLines[i + 1] - StreetHalfWidth;
                if(Mathf.Abs(s) < PlazaHalf && Mathf.Abs((t0 + t1) * 0.5f) < PlazaHalf) continue;
                segments.Add((new Vector2(t0, s), new Vector2(t1, s)));   // вдоль X
                segments.Add((new Vector2(s, t0), new Vector2(s, t1)));   // вдоль Z
            }
        }

        int barricadeCount = 0;
        foreach(var seg in segments){
            Vector2 dir = (seg.b - seg.a).normalized;
            Vector2 side = new Vector2(-dir.y, dir.x);
            float length = Vector2.Distance(seg.a, seg.b);
            float yawAlong = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

            // Брошенные машины вдоль обочины.
            int cars = rnd.Next(0, 3);
            for(int i = 0; i < cars; i++){
                Vector2 p = seg.a + dir * Rand(4f, length - 4f) + side * ((rnd.NextDouble() < 0.5 ? -1f : 1f) * Rand(5f, 6.5f));
                PlaceChecked("WreckedCar", p.x, p.y, yawAlong + Rand(-15f, 15f) + (rnd.NextDouble() < 0.5 ? 180f : 0f), street, 1f, 3f);
            }

            // Мусор у тротуара.
            if(rnd.NextDouble() < 0.5){
                Vector2 p = seg.a + dir * Rand(4f, length - 4f) + side * ((rnd.NextDouble() < 0.5 ? -1f : 1f) * 6.5f);
                PlaceChecked(rnd.NextDouble() < 0.5 ? "OilBarrels" : "CrateStack", p.x, p.y, Rand(0f, 360f), street, 1f, 2f);
            }

            // Остановка на тротуаре.
            if(rnd.NextDouble() < 0.2){
                float sign = rnd.NextDouble() < 0.5 ? -1f : 1f;
                Vector2 p = seg.a + dir * (length * 0.5f) + side * sign * (StreetHalfWidth + 2.5f);
                PlaceChecked("RuinedBusStop", p.x, p.y, yawAlong + (sign > 0 ? 90f : -90f), street, 1f, 3f);
            }

            // Шикана: баррикада перекрывает больше половины дороги с одной стороны.
            if(barricadeCount < 14 && rnd.NextDouble() < 0.3){
                barricadeCount++;
                float sign = rnd.NextDouble() < 0.5 ? -1f : 1f;
                Vector2 center = seg.a + dir * (length * Rand(0.35f, 0.65f));
                string piece = rnd.NextDouble() < 0.5 ? "ConcreteBarrier" : "WoodBarricade";
                float step = piece == "ConcreteBarrier" ? 3.1f : 4f;
                for(float off = 1f; off < StreetHalfWidth; off += step){
                    Vector2 p = center + side * sign * (StreetHalfWidth - off - step * 0.5f + 1f);
                    PlaceChecked(piece, p.x, p.y, yawAlong + 90f + Rand(-6f, 6f), street, 1f, 1.4f);
                }
            }
        }

        // Сгоревшие автобусы - статичные препятствия вдоль дорог.
        PlaceChecked("BurnedBus", -90f, -60f + 4.5f, 90f + 4f, street, 1f, 7f);
        PlaceChecked("BurnedBus", 60f - 4f, 90f, -6f, street, 1f, 7f);
        PlaceChecked("BurnedBus", 90f, 60f - 4.5f, 95f, street, 1f, 7f);
        PlaceChecked("BurnedBus", -60f + 4f, -90f, 8f, street, 1f, 7f);
        PlaceChecked("BurnedBus", 120f - 4f, -30f, 3f, street, 1f, 7f);

        // Трамплины посреди длинных улиц.
        PlaceChecked("Ramp", -90f, 120f, 90f, street, 1f, 6f);
        PlaceChecked("Ramp", 90f, -120f, -90f, street, 1f, 6f);
        PlaceChecked("Ramp", -120f, -60f + 30f, 0f, street, 1f, 6f);
        PlaceChecked("Ramp", 120f, 90f, 180f, street, 1f, 6f);
        PlaceChecked("Ramp", 60f, -90f, 0f, street, 1f, 6f);
    }

    // Силуэт города за стеной - недоступен для езды, только для вида.
    static void BuildSkyline(Transform city)
    {
        Transform skyline = Group(city, "Skyline");
        string[] options = { "BrokenSkyscraper", "BrokenSkyscraper", "RuinedApartment", "BurnedShop" };
        for(int side = 0; side < 4; side++){
            for(float t = -200f; t <= 200f; t += 30f){
                string pick = options[rnd.Next(options.Length)];
                Vector3 local = new Vector3(t + Rand(-6f, 6f), 0f, -HalfSize - Rand(22f, 45f));
                Vector3 p = Quaternion.Euler(0f, side * 90f, 0f) * local;
                PlaceAt(pick, p.x, p.z, Rand(0f, 360f), skyline, Rand(0.9f, 1.4f), 0f);
            }
        }
    }

    // ------------------------------------------------------------------ расстановка

    static float Rand(float min, float max)
    {
        return min + (float)rnd.NextDouble() * (max - min);
    }

    static Vector2 Rot(Vector2 v, int k)
    {
        for(int i = 0; i < k; i++) v = new Vector2(v.y, -v.x);
        return v;
    }

    static Rect RotRect(Vector2 center, Rect local, int k)
    {
        Vector2 a = Rot(new Vector2(local.xMin, local.yMin), k);
        Vector2 b = Rot(new Vector2(local.xMax, local.yMax), k);
        return Rect.MinMaxRect(center.x + Mathf.Min(a.x, b.x), center.y + Mathf.Min(a.y, b.y), center.x + Mathf.Max(a.x, b.x), center.y + Mathf.Max(a.y, b.y));
    }

    static GameObject PlaceLocal(string prefabName, Vector2 center, Vector2 local, int k, float yaw, Transform parent)
    {
        Vector2 p = center + Rot(local, k);
        return PlaceChecked(prefabName, p.x, p.y, yaw, parent, 1f, 1.5f);
    }

    // Вписывает объект в прямоугольник: длинная сторона модели - вдоль длинной стороны
    // прямоугольника, при необходимости объект уменьшается, чтобы не вылезать за границы.
    static GameObject PlaceFit(string prefabName, Rect area, Transform parent, float maxScale = 1f)
    {
        if(!footprints.TryGetValue(prefabName, out Vector2 fp)) return null;

        bool areaWide = area.width >= area.height;
        bool modelWide = fp.x >= fp.y;
        float yaw = (areaWide == modelWide ? 0f : 90f) + (rnd.NextDouble() < 0.5 ? 0f : 180f);
        Vector2 rotated = Mathf.Approximately(yaw % 180f, 0f) ? fp : new Vector2(fp.y, fp.x);

        float scale = Mathf.Min(maxScale, area.width / rotated.x, area.height / rotated.y);
        GameObject go = PlaceAt(prefabName, area.center.x, area.center.y, yaw, parent, scale, 0f);
        occupied.Add(new Vector3(area.center.x, area.center.y, Mathf.Min(area.width, area.height) * 0.5f));
        return go;
    }

    // Ставит объект, только если рядом нет другого (по радиусу radius) - чтобы случайные объекты
    // не втыкались друг в друга и не перекрывали точки спавна.
    static GameObject PlaceChecked(string prefabName, float x, float z, float yaw, Transform parent, float scale, float radius)
    {
        foreach(Vector3 o in occupied){
            float dx = o.x - x, dz = o.y - z;
            if(dx * dx + dz * dz < (o.z + radius) * (o.z + radius)) return null;
        }
        return PlaceAt(prefabName, x, z, yaw, parent, scale, radius);
    }

    static GameObject PlaceAt(string prefabName, float x, float z, float yaw, Transform parent, float scale, float radius)
    {
        GameObject go = Place(prefabName, new Vector3(x, 0f, z), yaw, parent, scale);
        if(go != null && radius > 0f){
            occupied.Add(new Vector3(x, z, radius));
        }
        return go;
    }

    static GameObject Place(string prefabName, Vector3 position, float yaw, Transform parent, float scale)
    {
        if(!prefabs.TryGetValue(prefabName, out GameObject prefab) || prefab == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;
        return go;
    }

    // ------------------------------------------------------------------ машины, камера, NavMesh

    // Игрок (CarRole.isPlayer) - на первую точку спавна, остальные - по порядку на остальные точки.
    static void PlaceCars()
    {
        var cars = new List<PrometeoCarController>(Object.FindObjectsByType<PrometeoCarController>(FindObjectsInactive.Include));
        cars.Sort((a, b) => IsPlayer(b).CompareTo(IsPlayer(a)));

        for(int i = 0; i < cars.Count; i++){
            Vector3 sp = SpawnPoints[i % SpawnPoints.Length];
            Undo.RecordObject(cars[i].transform, "Place car");
            cars[i].transform.position = new Vector3(sp.x, 0.4f, sp.y);
            cars[i].transform.rotation = Quaternion.Euler(0f, sp.z, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cars[i].transform);
        }
    }

    static bool IsPlayer(PrometeoCarController car)
    {
        CarRole role = car.GetComponent<CarRole>();
        return role != null && role.isPlayer;
    }

    static void SetupCameraAndLighting()
    {
        foreach(CameraFollow follow in Object.FindObjectsByType<CameraFollow>()){
            if(follow.GetComponent<CameraOcclusionHider>() == null){
                follow.gameObject.AddComponent<CameraOcclusionHider>();
            }
            Camera cam = follow.GetComponent<Camera>();
            if(cam != null) cam.farClipPlane = Mathf.Max(cam.farClipPlane, 800f);
        }

        // Пыльная дымка, мутное небо и тёплый низкий свет - атмосфера заброшенного города. Модели
        // Meshy тёмные и полуглянцевые: с обычным голубым небом они отражали его и казались синими,
        // поэтому небо - пыльное, ambient - тёплый трёхцветный, а отражения окружения приглушены.
        string skyPath = GeneratedDir + "/DustySky.mat";
        Material sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if(sky == null){
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, skyPath);
        }
        sky.SetColor("_SkyTint", new Color(0.78f, 0.62f, 0.45f));
        sky.SetColor("_GroundColor", new Color(0.36f, 0.31f, 0.26f));
        sky.SetFloat("_AtmosphereThickness", 2.4f);
        sky.SetFloat("_Exposure", 1.1f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.56f, 0.5f);
        RenderSettings.ambientEquatorColor = new Color(0.5f, 0.45f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.27f, 0.24f, 0.2f);
        RenderSettings.reflectionIntensity = 0.3f;
        DynamicGI.UpdateEnvironment();

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.62f, 0.55f, 0.45f);
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 480f;

        foreach(Light light in Object.FindObjectsByType<Light>()){
            if(light.type != LightType.Directional) continue;
            light.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            light.color = new Color(1f, 0.86f, 0.68f);
            light.shadows = LightShadows.Soft;
        }
    }

    // NavMesh запекается под машину (радиус агента 1.8 м), а не под стандартного человечка -
    // маршруты ботов огибают углы зданий с запасом. Учитываются только земля, трамплины и здания;
    // разрушаемые объекты (слой Destructible) в NavMesh не попадают - боты едут сквозь них.
    static void BakeNavMesh(GameObject city)
    {
        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 1.8f;
        settings.agentHeight = 2f;
        settings.agentClimb = 0.5f;
        settings.agentSlope = 35f;

        var sources = new List<NavMeshBuildSource>();
        int mask = (1 << DefaultLayer) | (1 << ObstaclesLayer);
        UnityEngine.AI.NavMeshBuilder.CollectSources(city.transform, mask, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);

        var bounds = new Bounds(Vector3.zero, new Vector3(HalfSize * 2f + 4f, 80f, HalfSize * 2f + 4f));
        NavMeshData data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        if(data == null){
            Debug.LogError("RuinedCityBuilder: не удалось запечь NavMesh");
            return;
        }

        string path = ArenaDir + "/Arena2_NavMesh.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(data, path);

        var navGo = new GameObject("ArenaNavMesh");
        navGo.AddComponent<ArenaNavMesh>().navMeshData = data;
    }
}
