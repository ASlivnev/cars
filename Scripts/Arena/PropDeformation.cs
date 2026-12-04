using UnityEngine;

// Брошенная машина и другие лёгкие физические объекты арены: не ломаются, а мнутся. Повесить на
// корень префаба рядом с Rigidbody - объект толкается машинами и пулями, а каждый удар продавливает
// вершины меша вокруг точки контакта. В отличие от CarDeformation, все размеры здесь в метрах
// мира, а не в локальных единицах меша: модели Meshy сильно отмасштабированы, и локальный радиус
// вмятины пришлось бы подбирать под каждую модель отдельно.
//
// EnemyCarAI считает такие объекты "мягким" препятствием (как DestructibleProp) - каждый бот
// замечает конкретный объект только с некоторой вероятностью и иначе таранит его.
[RequireComponent(typeof(Rigidbody))]
public class PropDeformation : MonoBehaviour
{
    [Tooltip("Минимальная скорость удара (м/с), ниже которой вмятин нет")]
    public float minImpactSpeed = 2f;
    [Tooltip("Радиус вмятины (м)")]
    public float dentRadius = 1.6f;
    [Tooltip("Глубина вмятины (м) на каждый м/с скорости удара")]
    public float dentPerSpeed = 0.035f;
    [Tooltip("Максимальная глубина вмятины одной вершины от исходной формы (м)")]
    public float maxDentDepth = 0.9f;
    [Tooltip("Случайный разброс смещения вершин - мятый металл неровный, а не гладкая ямка")]
    [Range(0f, 1f)]
    public float crumpleNoise = 0.35f;

    MeshFilter[] filters;
    Mesh[] meshes;
    Vector3[][] vertices;
    Vector3[][] original;
    Rigidbody rb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        filters = GetComponentsInChildren<MeshFilter>();
        meshes = new Mesh[filters.Length];
        vertices = new Vector3[filters.Length][];
        original = new Vector3[filters.Length][];
    }

    void OnCollisionEnter(Collision collision)
    {
        float impactSpeed = collision.relativeVelocity.magnitude;
        if(impactSpeed < minImpactSpeed || collision.contactCount == 0) return;

        // Пыль и мелкие обломки не мнут кузов.
        if(collision.rigidbody != null && collision.rigidbody.mass < 5f) return;

        Dent(collision.GetContact(0).point, impactSpeed);
    }

    // Вызывается и из CarBullet - пули оставляют мелкие вмятины.
    public void Dent(Vector3 worldPoint, float impactSpeed)
    {
        if(filters == null) return;

        float depth = Mathf.Min(impactSpeed * dentPerSpeed, maxDentDepth);
        Vector3 center = rb.worldCenterOfMass;

        for(int f = 0; f < filters.Length; f++){
            MeshFilter mf = filters[f];
            if(mf == null || mf.sharedMesh == null) continue;
            if(meshes[f] == null){
                if(!mf.sharedMesh.isReadable) continue;
                meshes[f] = mf.mesh; // собственная копия меша для этого экземпляра
                vertices[f] = meshes[f].vertices;
                original[f] = (Vector3[])vertices[f].Clone();
            }

            Transform t = mf.transform;
            Vector3[] v = vertices[f];
            bool changed = false;

            for(int i = 0; i < v.Length; i++){
                Vector3 world = t.TransformPoint(v[i]);
                float distance = Vector3.Distance(world, worldPoint);
                if(distance > dentRadius) continue;

                // Вминаем к центру объекта - так вмятина всегда идёт внутрь кузова, с какой бы
                // стороны ни пришёлся удар.
                float falloff = 1f - distance / dentRadius;
                falloff *= falloff;
                float noise = 1f + (Mathf.PerlinNoise(world.x * 3.1f, world.z * 3.1f) - 0.5f) * 2f * crumpleNoise;
                Vector3 inward = (center - world).normalized;
                Vector3 dented = world + inward * depth * falloff * noise;

                Vector3 local = t.InverseTransformPoint(dented);
                Vector3 fromOriginal = local - original[f][i];
                float maxLocal = maxDentDepth / Mathf.Max(0.0001f, t.lossyScale.x);
                if(fromOriginal.magnitude > maxLocal){
                    local = original[f][i] + fromOriginal.normalized * maxLocal;
                }
                v[i] = local;
                changed = true;
            }

            if(changed){
                meshes[f].vertices = v;
                meshes[f].RecalculateNormals();
                meshes[f].RecalculateBounds();
            }
        }
    }
}
