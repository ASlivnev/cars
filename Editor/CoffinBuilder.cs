using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Гроб - "мина" катафалка (CadillacCar, см. CarBalance): шестигранный деревянный гроб с крышкой,
// золотым крестом и ручками. Префаб собирается из префаба мины (CarMine, звук взрыва) - меняется
// только вид и коллайдер; кладётся в Resources/Weapons/Coffin, CarBalance подставляет его катафалку.
public static class CoffinBuilder
{
    const string Dir = "Assets/Arena/Weapons";
    const string MinePrefab = "Assets/Prefabs/CarMine.prefab";
    const string CoffinPrefab = "Assets/Resources/Weapons/Coffin.prefab";

    // Контур гроба сверху (x - ширина, z - длина; голова - +z), метры.
    static readonly Vector2[] Outline = {
        new Vector2(-0.17f, 0.58f), new Vector2(0.17f, 0.58f), new Vector2(0.27f, 0.26f),
        new Vector2(0.16f, -0.58f), new Vector2(-0.16f, -0.58f), new Vector2(-0.27f, 0.26f),
    };
    const float Ground = -0.34f;  // низ гроба относительно точки сброса (как у мины)
    const float BodyHeight = 0.22f, LidHeight = 0.06f;
    const float Size = 1.3f;      // весь гроб крупнее базовых размеров (низ остаётся на Ground)

    [MenuItem("Tools/Arena/Build Coffin")]
    public static void Build()
    {
        System.IO.Directory.CreateDirectory(Dir);
        System.IO.Directory.CreateDirectory("Assets/Resources/Weapons");
        Material wood = MakeMaterial("CoffinWood", new Color(0.36f, 0.19f, 0.09f), 0f, 0.35f);
        Material lid = MakeMaterial("CoffinLid", new Color(0.22f, 0.11f, 0.05f), 0f, 0.45f);
        Material gold = MakeMaterial("CoffinGold", new Color(0.9f, 0.68f, 0.22f), 0.9f, 0.6f);
        Mesh mesh = SaveMesh("Coffin", BuildMesh());

        GameObject root = PrefabUtility.LoadPrefabContents(MinePrefab);
        root.name = "Coffin";
        Transform naval = root.transform.Find("NavalMine");
        if(naval != null) Object.DestroyImmediate(naval.gameObject);
        MeshRenderer sphere = root.GetComponent<MeshRenderer>();
        if(sphere != null) sphere.enabled = false;

        Vector3 s = root.transform.localScale;
        Vector3 inv = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        var model = new GameObject("CoffinModel");
        model.transform.SetParent(root.transform, false);
        model.transform.localScale = inv;
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterials = new[]{ wood, lid, gold };

        // Как у мины: первый коллайдер - триггер срабатывания (CarMine делает его триггером),
        // второй - твёрдый корпус, на котором гроб с Rigidbody лежит на земле. С одним триггером
        // гроб проваливался сквозь землю.
        float height = (BodyHeight + LidHeight) * Size;
        var trigger = root.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = Vector3.Scale(new Vector3(0f, Ground + height * 0.5f, 0f), inv);
        trigger.size = Vector3.Scale(new Vector3(0.6f * Size, height + 0.15f, 1.22f * Size), inv);
        var solid = root.AddComponent<BoxCollider>();
        solid.center = trigger.center;
        solid.size = Vector3.Scale(new Vector3(0.5f * Size, height, 1.12f * Size), inv);
        // Сферы мины убираем после того, как появился новый коллайдер (CarMine требует хотя бы один).
        foreach(SphereCollider c in root.GetComponents<SphereCollider>()) Object.DestroyImmediate(c);

        PrefabUtility.SaveAsPrefabAsset(root, CoffinPrefab);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
    }

    static Mesh BuildMesh()
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var sub = new[]{ new List<int>(), new List<int>(), new List<int>() };

        // Призма по контуру: боковые грани и верх/низ, плоское затенение.
        void Prism(float scale, float y0, float y1, int submesh){
            int count = Outline.Length;
            var pts = new Vector3[count];
            for(int i = 0; i < count; i++) pts[i] = new Vector3(Outline[i].x * scale, 0f, Outline[i].y * scale);
            for(int i = 0; i < count; i++){
                Vector3 a = pts[i], b = pts[(i + 1) % count];
                Vector3 normal = Vector3.Cross(Vector3.up, b - a).normalized;
                Quad(a + Vector3.up * y0, b + Vector3.up * y0, b + Vector3.up * y1, a + Vector3.up * y1, normal, submesh);
            }
            Cap(pts, y1, Vector3.up, submesh);
            Cap(pts, y0, Vector3.down, submesh);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, int submesh){
            int i = v.Count;
            v.AddRange(new[]{ a, b, c, d });
            for(int k = 0; k < 4; k++) n.Add(normal);
            uv.AddRange(new[]{ Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
            // порядок обхода - лицом по нормали
            if(Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) sub[submesh].AddRange(new[]{ i, i + 1, i + 2, i, i + 2, i + 3 });
            else sub[submesh].AddRange(new[]{ i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        void Cap(Vector3[] pts, float y, Vector3 normal, int submesh){
            int start = v.Count;
            foreach(Vector3 p in pts){ v.Add(p + Vector3.up * y); n.Add(normal); uv.Add(new Vector2(p.x, p.z)); }
            for(int i = 1; i < pts.Length - 1; i++){
                int a = start, b = start + i, c = start + i + 1;
                bool up = Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), normal) > 0f;
                if(up) sub[submesh].AddRange(new[]{ a, b, c }); else sub[submesh].AddRange(new[]{ a, c, b });
            }
        }

        void Box(Vector3 center, Vector3 size, int submesh){
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(-1,-1, 1), P( 1,-1, 1), P( 1, 1, 1), P(-1, 1, 1), Vector3.forward, submesh);
            Quad(P( 1,-1,-1), P(-1,-1,-1), P(-1, 1,-1), P( 1, 1,-1), Vector3.back, submesh);
            Quad(P(-1, 1,-1), P(-1, 1, 1), P( 1, 1, 1), P( 1, 1,-1), Vector3.up, submesh);
            Quad(P(-1,-1, 1), P(-1,-1,-1), P( 1,-1,-1), P( 1,-1, 1), Vector3.down, submesh);
            Quad(P( 1,-1, 1), P( 1,-1,-1), P( 1, 1,-1), P( 1, 1, 1), Vector3.right, submesh);
            Quad(P(-1,-1,-1), P(-1,-1, 1), P(-1, 1, 1), P(-1, 1,-1), Vector3.left, submesh);
        }

        float top = Ground + BodyHeight;
        Prism(1f, Ground, top, 0);                                  // корпус
        Prism(1.07f, top, top + LidHeight, 1);                      // крышка с выступом
        float lidTop = top + LidHeight;
        Box(new Vector3(0f, lidTop + 0.012f, 0.12f), new Vector3(0.06f, 0.024f, 0.5f), 2);   // крест: вертикаль
        Box(new Vector3(0f, lidTop + 0.012f, 0.24f), new Vector3(0.28f, 0.024f, 0.06f), 2);  // крест: перекладина
        foreach(float side in new[]{ -1f, 1f }){                    // ручки по бокам
            foreach(float z in new[]{ -0.25f, 0.12f }){
                float x = side * (Mathf.Lerp(0.16f, 0.27f, Mathf.InverseLerp(-0.58f, 0.26f, z)) + 0.02f);
                Box(new Vector3(x, Ground + BodyHeight * 0.55f, z), new Vector3(0.03f, 0.04f, 0.16f), 2);
            }
        }

        // Увеличение на Size от низа гроба.
        for(int i = 0; i < v.Count; i++) v[i] = new Vector3(v[i].x * Size, Ground + (v[i].y - Ground) * Size, v[i].z * Size);

        var mesh = new Mesh();
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 3;
        for(int i = 0; i < 3; i++) mesh.SetTriangles(sub[i], i);
        mesh.RecalculateBounds();
        return mesh;
    }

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

    static Material MakeMaterial(string name, Color color, float metallic, float smoothness)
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
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
