using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Модель пулемёта вместо куба-заглушки: шестиствольный "миниган" - ствольная коробка, планка,
// рукоять, патронный короб с лентоприёмником и вращающийся блок стволов (GunBarrelSpin) со
// вспышкой у дула. Меши собираются из встроенных примитивов и сохраняются ассетами; модель
// вешается дочерним объектом на каждый ствол машины (CarRole.hideWhenMachineGunsDisabled),
// а сам куб остаётся невидимым держателем - точки выстрела и логика оружия не меняются.
// Модель занимает объём куба: 1 м вдоль Z, дуло - у переднего края.
public static class MachineGunBuilder
{
    const string Dir = "Assets/Arena/Weapons";
    const string PrefabsDir = "Assets/Prefabs";
    const string ModelName = "GunModel";

    [MenuItem("Tools/Arena/Apply Machine Gun Models")]
    public static void ApplyToAllCars()
    {
        System.IO.Directory.CreateDirectory(Dir);
        Material metal = MakeMaterial("Gunmetal", new Color(0.16f, 0.17f, 0.19f), 0.85f, 0.55f, Color.black);
        Material olive = MakeMaterial("AmmoBoxOlive", new Color(0.27f, 0.31f, 0.16f), 0.1f, 0.3f, Color.black);
        Material flash = MakeMaterial("MuzzleFlash", new Color(1f, 0.75f, 0.3f), 0f, 0f, new Color(4f, 2.2f, 0.6f));
        Mesh body = SaveMesh("MachineGun_Body", BuildBody());
        Mesh barrels = SaveMesh("MachineGun_Barrels", BuildBarrels());
        Mesh flashMesh = SaveMesh("MachineGun_Flash", BuildFlash());

        foreach(string guid in AssetDatabase.FindAssets("t:Prefab", new[]{ PrefabsDir })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(asset == null || asset.GetComponent<CarRole>() == null) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            CarRole role = root.GetComponent<CarRole>();
            foreach(GameObject gun in role.hideWhenMachineGunsDisabled){
                if(gun != null) Attach(gun.transform, body, barrels, flashMesh, metal, olive, flash);
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
    }

    static void Attach(Transform gun, Mesh body, Mesh barrels, Mesh flashMesh, Material metal, Material olive, Material flash)
    {
        Transform old = gun.Find(ModelName);
        if(old != null) Object.DestroyImmediate(old.gameObject);

        // Куб - невидимый держатель (рендерер выключен, меш остаётся - по нему считаются габариты).
        MeshRenderer cube = gun.GetComponent<MeshRenderer>();
        if(cube != null) cube.enabled = false;

        // Компенсируем растяжение куба: модель - в метрах, без искажений.
        Vector3 s = gun.localScale;
        var model = new GameObject(ModelName);
        model.layer = gun.gameObject.layer;
        model.transform.SetParent(gun, false);
        model.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z) * s.z;
        // Патронный короб у модели слева (-X): у левого ствола отражаем - короб к кузову, стволы наружу.
        Transform car = gun.GetComponentInParent<CarRole>().transform;
        if(car.InverseTransformPoint(gun.position).x < 0f){
            Vector3 ls = model.transform.localScale;
            model.transform.localScale = new Vector3(-ls.x, ls.y, ls.z);
        }
        model.AddComponent<MeshFilter>().sharedMesh = body;
        var r = model.AddComponent<MeshRenderer>();
        r.sharedMaterials = new[]{ metal, olive };

        var barrel = new GameObject("Barrels");
        barrel.layer = model.layer;
        barrel.transform.SetParent(model.transform, false);
        barrel.AddComponent<MeshFilter>().sharedMesh = barrels;
        barrel.AddComponent<MeshRenderer>().sharedMaterial = metal;

        var muzzle = new GameObject("MuzzleFlash");
        muzzle.layer = model.layer;
        muzzle.transform.SetParent(model.transform, false);
        muzzle.transform.localPosition = new Vector3(0f, 0f, 0.56f);
        muzzle.AddComponent<MeshFilter>().sharedMesh = flashMesh;
        var fr = muzzle.AddComponent<MeshRenderer>();
        fr.sharedMaterial = flash;
        fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        muzzle.SetActive(false);

        barrel.AddComponent<GunBarrelSpin>().muzzleFlash = muzzle;
    }

    // ------------------------------------------------------------------ геометрия

    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] sub = { new List<int>(), new List<int>() };

        public void Add(Mesh prim, Matrix4x4 m, int submesh)
        {
            int start = v.Count;
            Matrix4x4 nm = m.inverse.transpose;
            foreach(Vector3 p in prim.vertices) v.Add(m.MultiplyPoint3x4(p));
            foreach(Vector3 q in prim.normals) n.Add(nm.MultiplyVector(q).normalized);
            uv.AddRange(prim.uv);
            foreach(int i in prim.triangles) sub[submesh].Add(start + i);
        }

        public Mesh ToMesh(int submeshes)
        {
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = submeshes;
            for(int i = 0; i < submeshes; i++) mesh.SetTriangles(sub[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static Mesh Prim(string name) => Resources.GetBuiltinResource<Mesh>(name);

    // Куб size в center.
    static Matrix4x4 Box(Vector3 center, Vector3 size) => Matrix4x4.TRS(center, Quaternion.identity, size);

    // Цилиндр вдоль Z: радиус r, длина len, центр center (у примитива высота 2, радиус 0.5, ось Y).
    static Matrix4x4 TubeZ(Vector3 center, float r, float len) =>
        Matrix4x4.TRS(center, Quaternion.Euler(90f, 0f, 0f), new Vector3(r * 2f, len * 0.5f, r * 2f));

    static Mesh BuildBody()
    {
        Mesh cube = Prim("Cube.fbx"), cyl = Prim("Cylinder.fbx");
        var b = new Builder();
        // металл
        b.Add(cube, Box(new Vector3(0f, 0f, -0.29f), new Vector3(0.2f, 0.19f, 0.38f)), 0);       // ствольная коробка
        b.Add(cube, Box(new Vector3(0f, 0.11f, -0.29f), new Vector3(0.05f, 0.03f, 0.34f)), 0);   // планка сверху
        b.Add(cube, Box(new Vector3(0f, -0.14f, -0.4f), new Vector3(0.05f, 0.12f, 0.06f)), 0);   // рукоять
        b.Add(cube, Box(new Vector3(0f, -0.09f, -0.18f), new Vector3(0.08f, 0.03f, 0.1f)), 0);   // крепление
        b.Add(cyl, TubeZ(new Vector3(0f, -0.075f, -0.06f), 0.04f, 0.12f), 0);                    // мотор привода
        b.Add(cyl, TubeZ(new Vector3(0f, 0f, -0.08f), 0.075f, 0.04f), 0);                        // передний фланец
        // олива
        b.Add(cube, Box(new Vector3(-0.17f, -0.03f, -0.3f), new Vector3(0.12f, 0.15f, 0.22f)), 1); // патронный короб
        b.Add(cube, Box(new Vector3(-0.095f, 0.035f, -0.24f), new Vector3(0.05f, 0.035f, 0.1f)), 1); // лентоприёмник
        return b.ToMesh(2);
    }

    static Mesh BuildBarrels()
    {
        Mesh cyl = Prim("Cylinder.fbx");
        var b = new Builder();
        const float zBack = -0.08f, zFront = 0.53f;
        float len = zFront - zBack, mid = (zFront + zBack) * 0.5f;
        for(int i = 0; i < 6; i++){
            float a = i * Mathf.PI / 3f;
            b.Add(cyl, TubeZ(new Vector3(Mathf.Cos(a) * 0.046f, Mathf.Sin(a) * 0.046f, mid), 0.02f, len), 0);
        }
        b.Add(cyl, TubeZ(new Vector3(0f, 0f, mid), 0.022f, len * 0.9f), 0);   // ось
        b.Add(cyl, TubeZ(new Vector3(0f, 0f, 0.2f), 0.064f, 0.018f), 0);      // средняя обойма
        b.Add(cyl, TubeZ(new Vector3(0f, 0f, 0.47f), 0.064f, 0.022f), 0);     // передняя обойма
        return b.ToMesh(1);
    }

    // Вспышка: три скрещенные "лепестковые" пластины-конуса вперёд.
    static Mesh BuildFlash()
    {
        Mesh cube = Prim("Cube.fbx");
        var b = new Builder();
        for(int i = 0; i < 3; i++){
            Quaternion rot = Quaternion.Euler(0f, 0f, i * 60f);
            b.Add(cube, Matrix4x4.TRS(new Vector3(0f, 0f, 0.09f), rot, new Vector3(0.2f, 0.01f, 0.18f)), 0);
        }
        b.Add(cube, Matrix4x4.TRS(new Vector3(0f, 0f, 0.02f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.11f, 0.11f, 0.03f)), 0);
        return b.ToMesh(1);
    }

    // ------------------------------------------------------------------ ассеты

    static Mesh SaveMesh(string name, Mesh mesh)
    {
        mesh.name = name;
        string path = Dir + "/" + name + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(existing == null){ AssetDatabase.CreateAsset(mesh, path); return mesh; }
        EditorUtility.CopySerialized(mesh, existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }

    static Material MakeMaterial(string name, Color color, float metallic, float smoothness, Color emission)
    {
        string path = Dir + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if(mat == null){
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if(emission.maxColorComponent > 0f){
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
