using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Модель мины - красная морская мина: стальной шар со швом-обручем, рожки-взрыватели с колпачками,
// якорная опора снизу и мигающий огонёк (MineBlink) наверху. Меш собирается из встроенных
// примитивов и сохраняется ассетом; в префабе CarMine прежняя сфера остаётся невидимой - её
// коллайдер и логика CarMine не меняются.
public static class MineModelBuilder
{
    const string Dir = "Assets/Arena/Weapons";
    const string PrefabPath = "Assets/Prefabs/CarMine.prefab";
    const string ModelName = "NavalMine";
    const float Radius = 0.3f;

    [MenuItem("Tools/Arena/Apply Naval Mine Model")]
    public static void Apply()
    {
        System.IO.Directory.CreateDirectory(Dir);
        Material red = MakeMaterial("MineRed", new Color(0.8f, 0.08f, 0.06f), 0.1f, 0.5f, Color.black);
        Material dark = MakeMaterial("MineDarkMetal", new Color(0.13f, 0.13f, 0.14f), 0.8f, 0.45f, Color.black);
        Material beaconMat = MakeMaterial("MineBeacon", new Color(1f, 0.2f, 0.15f), 0f, 0.8f, new Color(6f, 0.6f, 0.4f));
        Mesh mesh = SaveMesh("NavalMine", BuildMine());

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        Transform old = root.transform.Find(ModelName);
        if(old != null) Object.DestroyImmediate(old.gameObject);
        MeshRenderer sphere = root.GetComponent<MeshRenderer>();
        if(sphere != null) sphere.enabled = false;

        // Модель - в метрах, независимо от масштаба корня.
        Vector3 s = root.transform.localScale;
        var model = new GameObject(ModelName);
        model.transform.SetParent(root.transform, false);
        model.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterials = new[]{ red, dark };

        GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(beacon.GetComponent<Collider>());
        beacon.name = "Beacon";
        var holder = new GameObject("BeaconHolder");
        holder.transform.SetParent(model.transform, false);
        holder.transform.localPosition = new Vector3(0f, Radius + 0.15f, 0f);
        beacon.transform.SetParent(holder.transform, false);
        beacon.transform.localScale = Vector3.one * 0.07f;
        var br = beacon.GetComponent<MeshRenderer>();
        br.sharedMaterial = beaconMat;
        br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        holder.AddComponent<MineBlink>();

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
    }

    static Mesh BuildMine()
    {
        Mesh sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        Mesh cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var sub = new[]{ new List<int>(), new List<int>() };

        // Встроенные примитивы приводим к "учебным" размерам (сфера радиуса 0.5, цилиндр радиуса 0.5
        // и высоты 2) по их реальным габаритам - в этой версии Unity меши крупнее.
        Matrix4x4 sphereNorm = Matrix4x4.Scale(Div(new Vector3(0.5f, 0.5f, 0.5f), sphere.bounds.extents));
        Matrix4x4 cylNorm = Matrix4x4.Scale(Div(new Vector3(0.5f, 1f, 0.5f), cyl.bounds.extents));

        void Add(Mesh prim, Matrix4x4 m, int submesh){
            m = m * (prim == sphere ? sphereNorm : cylNorm);
            int start = v.Count;
            Matrix4x4 nm = m.inverse.transpose;
            foreach(Vector3 p in prim.vertices) v.Add(m.MultiplyPoint3x4(p));
            foreach(Vector3 q in prim.normals) n.Add(nm.MultiplyVector(q).normalized);
            uv.AddRange(prim.uv);
            foreach(int i in prim.triangles) sub[submesh].Add(start + i);
        }

        // Корпус и шов-обруч.
        Add(sphere, Matrix4x4.Scale(Vector3.one * Radius * 2f), 0);
        Add(cyl, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Radius * 2.06f, 0.018f, Radius * 2.06f)), 1);

        // Рожки: сверху, четыре под 35° вверх и четыре по экватору со сдвигом на 45°.
        var dirs = new List<Vector3>{ Vector3.up };
        for(int i = 0; i < 4; i++) dirs.Add(Quaternion.Euler(-35f, i * 90f, 0f) * Vector3.forward);
        for(int i = 0; i < 4; i++) dirs.Add(Quaternion.Euler(-5f, 45f + i * 90f, 0f) * Vector3.forward);
        foreach(Vector3 d in dirs){
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, d);
            Add(cyl, Matrix4x4.TRS(d * (Radius + 0.05f), rot, new Vector3(0.055f, 0.07f, 0.055f)), 1);        // рожок
            Add(sphere, Matrix4x4.TRS(d * (Radius + 0.12f), rot, new Vector3(0.075f, 0.045f, 0.075f)), 1);   // колпачок
        }

        // Якорная опора.
        Add(cyl, Matrix4x4.TRS(new Vector3(0f, -Radius - 0.02f, 0f), Quaternion.identity, new Vector3(0.22f, 0.04f, 0.22f)), 1);

        var mesh = new Mesh();
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(sub[0], 0); mesh.SetTriangles(sub[1], 1);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Vector3 Div(Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);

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
