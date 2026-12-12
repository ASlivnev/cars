using System.Collections.Generic;
using UnityEngine;

// Повесить на камеру (рядом с CameraFollow). Камера висит высоко и далеко от машины, поэтому в
// городе здания между ней и игроком закрывали бы обзор. Каждый кадр ищем объекты на слоях
// occluderLayers между камерой и машиной игрока и плавно делаем их полупрозрачными, а когда они
// перестают мешать - так же плавно возвращаем.
//
// Материалы моделей Meshy (шейдер UnityGLTF) не умеют прозрачность, поэтому на время перекрытия
// рендереру назначается копия fadeMaterialTemplate (URP Lit, Transparent) с той же текстурой,
// а альфа меняется через MaterialPropertyBlock - отдельно для каждого здания, хотя материал общий.
[RequireComponent(typeof(CameraFollow))]
public class CameraOcclusionHider : MonoBehaviour
{
    [Tooltip("Слои, объекты на которых становятся полупрозрачными, если закрывают машину (по умолчанию Obstacles)")]
    public LayerMask occluderLayers = 1 << 6;
    [Tooltip("Радиус луча от камеры к машине - чем больше, тем шире 'окно' вокруг машины")]
    public float sphereRadius = 3f;
    [Tooltip("Шаблон прозрачного материала (URP Lit, Surface Type = Transparent). Создаётся RuinedCityBuilder. Без него здания просто прячутся, оставляя тень")]
    public Material fadeMaterialTemplate;
    [Tooltip("Прозрачность здания, пока оно закрывает машину (0 - невидимо, 1 - непрозрачно)")]
    [Range(0f, 1f)]
    public float fadedAlpha = 0.25f;
    [Tooltip("Скорость появления/исчезновения прозрачности (единиц альфы в секунду)")]
    public float fadeSpeed = 4f;

    class FadeState
    {
        public Material[] originalMaterials;
        public Color[] tints;
        public UnityEngine.Rendering.ShadowCastingMode originalShadows;
        public float alpha = 1f;
    }

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    CameraFollow follow;
    readonly Dictionary<Renderer, FadeState> faded = new Dictionary<Renderer, FadeState>();
    readonly Dictionary<Material, Material> fadeMaterials = new Dictionary<Material, Material>();
    readonly HashSet<Renderer> occludingNow = new HashSet<Renderer>();
    readonly List<Renderer> finished = new List<Renderer>();
    // Буферы на каждый кадр - без новых массивов (в WebGL сборщик мусора работает каждый кадр).
    readonly RaycastHit[] hitBuffer = new RaycastHit[32];
    readonly List<Renderer> rendererBuffer = new List<Renderer>();
    // Не [SerializeField] - при пересборке скриптов с отключённым Domain Reload (включено в этом
    // проекте) Unity переносит в новый экземпляр компонента только сериализуемые поля, а это
    // остаётся null, даже если было проинициализировано инлайн или в Awake(). Поэтому создаём
    // лениво, прямо в месте использования (см. Block ниже), а не полагаемся на Awake().
    MaterialPropertyBlock block;
    MaterialPropertyBlock Block => block ??= new MaterialPropertyBlock();

    void Awake()
    {
        follow = GetComponent<CameraFollow>();
    }

    void LateUpdate()
    {
        if(Time.deltaTime <= 0f) return;
        CollectOccluders();

        foreach(Renderer rend in occludingNow){
            if(rend != null && !faded.ContainsKey(rend)) StartFade(rend);
        }

        finished.Clear();
        foreach(var pair in faded){
            Renderer rend = pair.Key;
            FadeState state = pair.Value;
            if(rend == null){ finished.Add(rend); continue; }

            float target = occludingNow.Contains(rend) ? fadedAlpha : 1f;
            state.alpha = Mathf.MoveTowards(state.alpha, target, fadeSpeed * Time.deltaTime);

            if(state.alpha >= 1f && target >= 1f){
                Restore(rend, state);
                finished.Add(rend);
            }else{
                ApplyAlpha(rend, state);
            }
        }
        foreach(Renderer rend in finished) faded.Remove(rend);
    }

    void CollectOccluders()
    {
        occludingNow.Clear();
        if(follow.carTransform == null) return;

        Vector3 target = follow.carTransform.position + Vector3.up;
        Vector3 toTarget = target - transform.position;
        float distance = toTarget.magnitude - sphereRadius;
        if(distance <= 0f) return;

        int count = Physics.SphereCastNonAlloc(transform.position, sphereRadius, toTarget.normalized, hitBuffer, distance, occluderLayers, QueryTriggerInteraction.Ignore);
        for(int i = 0; i < count; i++){
            FindOccluderRoot(hitBuffer[i].collider.transform).GetComponentsInChildren(rendererBuffer);
            foreach(Renderer rend in rendererBuffer) occludingNow.Add(rend);
        }
    }

    void StartFade(Renderer rend)
    {
        var state = new FadeState{ originalMaterials = rend.sharedMaterials, originalShadows = rend.shadowCastingMode };

        if(fadeMaterialTemplate == null){
            // Запасной вариант без шаблона - прячем меш, тень остаётся.
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            state.alpha = 0f;
            faded[rend] = state;
            return;
        }

        var replaced = new Material[state.originalMaterials.Length];
        state.tints = new Color[replaced.Length];
        for(int i = 0; i < replaced.Length; i++){
            replaced[i] = GetFadeMaterial(state.originalMaterials[i]);
            state.tints[i] = replaced[i] != null && replaced[i].HasProperty(BaseColorId) ? replaced[i].GetColor(BaseColorId) : Color.white;
        }
        rend.sharedMaterials = replaced;
        faded[rend] = state;
        ApplyAlpha(rend, state);
    }

    void ApplyAlpha(Renderer rend, FadeState state)
    {
        if(fadeMaterialTemplate == null) return;

        for(int i = 0; i < state.tints.Length; i++){
            rend.GetPropertyBlock(Block, i);
            Color c = state.tints[i];
            c.a *= state.alpha;
            Block.SetColor(BaseColorId, c);
            rend.SetPropertyBlock(Block, i);
        }
    }

    void Restore(Renderer rend, FadeState state)
    {
        rend.sharedMaterials = state.originalMaterials;
        rend.shadowCastingMode = state.originalShadows;
        for(int i = 0; i < state.originalMaterials.Length; i++){
            rend.SetPropertyBlock(null, i);
        }
    }

    // Одна прозрачная копия на каждый исходный материал: текстура и цвет переносятся из материала
    // UnityGLTF (baseColorTexture/baseColorFactor) или обычного URP (_BaseMap/_BaseColor).
    Material GetFadeMaterial(Material original)
    {
        if(original == null) return null;
        if(fadeMaterials.TryGetValue(original, out Material cached)) return cached;

        var mat = new Material(fadeMaterialTemplate){ name = original.name + " (Fade)" };

        Texture baseMap = null;
        if(original.HasProperty("baseColorTexture")) baseMap = original.GetTexture("baseColorTexture");
        else if(original.HasProperty("_BaseMap")) baseMap = original.GetTexture("_BaseMap");
        else baseMap = original.mainTexture;
        mat.SetTexture("_BaseMap", baseMap);

        Color tint = Color.white;
        if(original.HasProperty("baseColorFactor")) tint = original.GetColor("baseColorFactor");
        else if(original.HasProperty("_BaseColor")) tint = original.GetColor("_BaseColor");
        tint.a = 1f;
        mat.SetColor(BaseColorId, tint);

        Texture normal = original.HasProperty("normalTexture") ? original.GetTexture("normalTexture") : null;
        if(normal != null){
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
        }

        fadeMaterials[original] = mat;
        return mat;
    }

    // Коллайдер может висеть на одной из частей модели - поднимаемся по иерархии, пока родитель на
    // том же слое препятствий, и обрабатываем здание целиком. Группы-контейнеры в сцене лежат на
    // слое Default, поэтому подъём останавливается на корне префаба, а не захватывает весь город.
    Transform FindOccluderRoot(Transform start)
    {
        Transform current = start;
        while(current.parent != null && (occluderLayers.value & (1 << current.parent.gameObject.layer)) != 0){
            current = current.parent;
        }
        return current;
    }

    void OnDestroy()
    {
        foreach(Material mat in fadeMaterials.Values){
            if(mat != null) Destroy(mat);
        }
    }
}
