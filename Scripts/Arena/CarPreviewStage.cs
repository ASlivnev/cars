using UnityEngine;
using UnityEngine.EventSystems;

// "Студия" для экрана выбора машины: далеко под картой стоит подиум со своим светом и камерой,
// которая рендерит в RenderTexture (её показывает RawImage в ArenaHUD). На подиум ставится
// визуальная копия машины - только меши и материалы, без скриптов, коллайдеров и физики, -
// поэтому показ никак не влияет на саму машину на арене. Всё живёт на отдельном слое PreviewLayer,
// который основная камера не видит. Время в игре на паузе - анимация идёт по unscaledDeltaTime.
public class CarPreviewStage : MonoBehaviour
{
    public const int PreviewLayer = 31;
    static readonly Vector3 StageOrigin = new Vector3(0f, -600f, 0f);
    const float ModelLength = 4.6f;   // все машины подгоняются под одну длину кадра
    const float SpinSpeed = 22f;      // град/сек, когда игрок не крутит модель сам
    const float SlideDistance = 7f;

    public RenderTexture Texture { get; private set; }

    Camera previewCamera;
    Transform turntable;
    Transform model;
    Material floorMat, rimMat;
    float yaw = 205f;
    float slide;        // смещение новой модели при пролистывании, плавно уходит в 0
    float manualUntil;  // пока игрок крутит мышью - автоповорот на паузе

    public static CarPreviewStage Create(int width, int height)
    {
        var go = new GameObject("Car Preview Stage");
        go.transform.position = StageOrigin;
        var stage = go.AddComponent<CarPreviewStage>();
        stage.Build(width, height);
        return stage;
    }

    void Build(int width, int height)
    {
        var descriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24);
        descriptor.msaaSamples = CrazyGamesBridge.IsMobileDevice ? 2 : 4;
        descriptor.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor);
        Texture = new RenderTexture(descriptor){ name = "Car Preview" };

        var camGo = new GameObject("Preview Camera");
        camGo.transform.SetParent(transform, false);
        camGo.transform.localPosition = new Vector3(0f, 2.1f, -8.6f);
        camGo.transform.LookAt(transform.position + new Vector3(0f, 0.55f, 0f));
        previewCamera = camGo.AddComponent<Camera>();
        previewCamera.cullingMask = 1 << PreviewLayer;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0.055f, 0.06f, 0.075f, 1f);
        previewCamera.fieldOfView = 30f;
        previewCamera.nearClipPlane = 0.3f;
        previewCamera.farClipPlane = 60f;
        previewCamera.targetTexture = Texture;

        // Остальные камеры студию не видят.
        foreach(Camera c in Camera.allCameras){
            if(c != previewCamera) c.cullingMask &= ~(1 << PreviewLayer);
        }

        turntable = new GameObject("Turntable").transform;
        turntable.SetParent(transform, false);

        // Подиум: тёмный диск с оранжевым кантом.
        floorMat = NewMaterial(new Color(0.12f, 0.12f, 0.14f), 0.35f);
        rimMat = NewMaterial(new Color(1f, 0.55f, 0.12f), 0.6f);
        if(rimMat != null){
            rimMat.EnableKeyword("_EMISSION");
            rimMat.SetColor("_EmissionColor", new Color(1f, 0.42f, 0.06f) * 0.9f);
        }
        // У цилиндра Unity высота 2 и радиус 0.5: верх пола - ровно на y = 0, кант чуть ниже и шире.
        Primitive(PrimitiveType.Cylinder, new Vector3(0f, -0.07f, 0f), new Vector3(7.4f, 0.04f, 7.4f), rimMat);
        Primitive(PrimitiveType.Cylinder, new Vector3(0f, -0.05f, 0f), new Vector3(7.1f, 0.05f, 7.1f), floorMat);

        // Парные световые полосы на задней стене студии.
        for(int side = -1; side <= 1; side += 2){
            for(int i = 0; i < 3; i++){
                float x = side * (3.65f + i * 0.42f);
                Transform strip = Primitive(PrimitiveType.Cube, new Vector3(x, 1.6f, 4f), new Vector3(0.11f, 4.8f, 0.1f), rimMat);
                strip.localRotation = Quaternion.Euler(0f, 0f, -side * 22f);
            }
        }

        // Свет студии - точечный, с ограниченной дальностью: на арену не попадает.
        Light("Key", new Vector3(-4f, 5f, -5f), new Color(1f, 0.95f, 0.88f), 60f, 16f);
        Light("Fill", new Vector3(5f, 2.5f, -3.5f), new Color(0.55f, 0.7f, 1f), 25f, 14f);
        Light("Rim", new Vector3(0f, 3.5f, 6f), new Color(1f, 0.6f, 0.25f), 45f, 14f);
    }

    static Material NewMaterial(Color color, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if(shader == null) return null;
        var mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        return mat;
    }

    Transform Primitive(PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.layer = PreviewLayer;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        if(mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    void Light(string lightName, Vector3 localPos, Color color, float intensity, float range)
    {
        var go = new GameObject(lightName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.cullingMask = 1 << PreviewLayer;
    }

    // direction: +1 - листаем вправо (новая модель въезжает справа), -1 - влево, 0 - без анимации.
    public void Show(PrometeoCarController car, int direction)
    {
        if(model != null) Destroy(model.gameObject);
        model = BuildVisualCopy(car);
        model.SetParent(turntable, false);
        slide = direction * SlideDistance;
        Apply();
    }

    public void Rotate(float degrees)
    {
        yaw += degrees;
        manualUntil = Time.unscaledTime + 2.5f;
    }

    // Копия всех видимых мешей машины в её же локальных координатах, отцентрованная по подиуму и
    // приведённая к одной длине.
    static Transform BuildVisualCopy(PrometeoCarController car)
    {
        var root = new GameObject("Preview " + car.name).transform;
        Transform src = car.transform;
        Matrix4x4 toLocal = src.worldToLocalMatrix;

        var bounds = new Bounds();
        bool hasBounds = false;
        // Машина может быть шаблоном возрождения (ArenaRound.CarTemplates) - он лежит в выключенном
        // контейнере, поэтому активность деталей проверяем только в пределах самой машины.
        foreach(Renderer r in car.GetComponentsInChildren<Renderer>(true)){
            if(!r.enabled || !ActiveWithin(r.transform, src)) continue;
            Mesh mesh = null;
            if(r is MeshRenderer){
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if(mf != null) mesh = mf.sharedMesh;
            }else if(r is SkinnedMeshRenderer smr){
                mesh = smr.sharedMesh;
            }
            if(mesh == null) continue;

            var part = new GameObject(r.name);
            part.layer = PreviewLayer;
            part.transform.SetParent(root, false);
            Matrix4x4 m = toLocal * r.transform.localToWorldMatrix;
            part.transform.localPosition = m.GetColumn(3);
            part.transform.localRotation = m.rotation;
            part.transform.localScale = m.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = part.AddComponent<MeshRenderer>();
            mr.sharedMaterials = r.sharedMaterials;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Bounds b = GeometryUtility.CalculateBounds(BoxCorners(mesh.bounds), m);
            if(hasBounds) bounds.Encapsulate(b); else { bounds = b; hasBounds = true; }
        }

        // Центр - над серединой подиума, низ - на подиуме; длина (большая из сторон) = ModelLength.
        var pivot = new GameObject("Pivot").transform;
        float size = hasBounds ? Mathf.Max(bounds.size.x, bounds.size.z, 0.01f) : 1f;
        float scale = ModelLength / size;
        root.localScale = Vector3.one * scale;
        root.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        root.SetParent(pivot, false);
        return pivot;
    }

    static bool ActiveWithin(Transform t, Transform root)
    {
        for(; t != null; t = t.parent){
            if(!t.gameObject.activeSelf) return false;
            if(t == root) return true;
        }
        return true;
    }

    static Vector3[] BoxCorners(Bounds b)
    {
        Vector3 c = b.center, e = b.extents;
        return new[]{
            c + new Vector3(-e.x, -e.y, -e.z), c + new Vector3(e.x, -e.y, -e.z), c + new Vector3(-e.x, e.y, -e.z), c + new Vector3(e.x, e.y, -e.z),
            c + new Vector3(-e.x, -e.y, e.z), c + new Vector3(e.x, -e.y, e.z), c + new Vector3(-e.x, e.y, e.z), c + new Vector3(e.x, e.y, e.z),
        };
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if(Time.unscaledTime > manualUntil) yaw += SpinSpeed * dt;
        // Пружинное "доезжание" новой модели на центр.
        slide = Mathf.Lerp(slide, 0f, 1f - Mathf.Exp(-dt * 9f));
        Apply();
    }

    void Apply()
    {
        turntable.localRotation = Quaternion.Euler(0f, yaw, 0f);
        if(model != null) model.position = transform.position + new Vector3(slide, 0f, 0f);
    }

    void OnDestroy()
    {
        if(floorMat != null) Destroy(floorMat);
        if(rimMat != null) Destroy(rimMat);
        if(Texture != null){
            if(previewCamera != null) previewCamera.targetTexture = null;
            Texture.Release();
            Destroy(Texture);
        }
    }
}

// Повесить на RawImage с превью: перетаскивание мышью крутит модель на подиуме.
public class CarPreviewDrag : MonoBehaviour, IDragHandler
{
    public CarPreviewStage stage;

    public void OnDrag(PointerEventData eventData)
    {
        if(stage != null) stage.Rotate(-eventData.delta.x * 0.45f);
    }
}
