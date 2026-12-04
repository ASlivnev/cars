using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Материал ядовитого облака "Вонючки" (ToxicAura): мягкое круглое "облачко" с размытыми краями
// на частицах URP (Particles/Unlit, прозрачный). Текстура рисуется процедурно. Лежит в Resources -
// ToxicAura грузит его в рантайме, и он гарантированно попадает в сборку.
public static class ToxicCloudBuilder
{
    const string Dir = "Assets/Resources/Effects";
    const string TexturePath = Dir + "/ToxicPuff.png";
    const string MaterialPath = Dir + "/ToxicCloud.mat";

    [MenuItem("Tools/Arena/Build Toxic Cloud Material")]
    public static void Build()
    {
        Directory.CreateDirectory(Dir);

        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var rnd = new System.Random(7);
        // Несколько перекрывающихся мягких "клубов" - край облачка неровный, не идеальный круг.
        var blobs = new Vector3[6];
        for(int i = 0; i < blobs.Length; i++){
            float a = i / (float)blobs.Length * Mathf.PI * 2f;
            float r = i == 0 ? 0f : 0.22f;
            blobs[i] = new Vector3(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r, i == 0 ? 0.36f : 0.2f + (float)rnd.NextDouble() * 0.06f);
        }
        for(int y = 0; y < size; y++){
            for(int x = 0; x < size; x++){
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size, alpha = 0f;
                foreach(Vector3 b in blobs){
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(b.x, b.y)) / b.z;
                    alpha = Mathf.Max(alpha, Mathf.Exp(-d * d * 2.2f));   // гауссов, без резкого края
                }
                float edge = Mathf.Clamp01((0.5f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f))) * 4f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * edge * edge));
            }
        }
        tex.Apply();
        File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(TexturePath);
        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
        Texture2D puff = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if(mat == null){
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        mat.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        mat.SetTexture("_BaseMap", puff);
        mat.SetColor("_BaseColor", Color.white);
        // Прозрачный режим с обычным альфа-смешиванием (как его выставляет инспектор URP).
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
    }
}
