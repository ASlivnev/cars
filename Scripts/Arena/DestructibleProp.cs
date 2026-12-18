using System.Collections.Generic;
using UnityEngine;

// Разрушаемый объект арены (ящики, бочки, баррикады, бетонные блоки, светофоры, остановки).
// Повесить на корень префаба рядом с коллайдером. Объект ломается от тарана машиной на достаточной
// скорости или от накопленного урона пулями (CarBullet вызывает TakeDamage).
//
// При разрушении модель раскалывается на куски собственного меша: треугольники делятся на
// fragmentCount областей вокруг случайных точек (диаграмма Вороного), каждая область становится
// отдельным осколком с той же текстурой и своей физикой. Плюс горсть мелкой крошки и облако пыли.
// Так обломки выглядят частями самого объекта, а не одинаковыми кубиками.
//
// Слой - Destructible: он не входит в obstacleLayer у CarHealth, поэтому удар о такой объект не
// наносит урона самой машине. EnemyCarAI замечает такой объект лишь с некоторой вероятностью.
public class DestructibleProp : MonoBehaviour
{
    [Header("Прочность")]
    [Tooltip("Запас прочности - каждая пуля снимает 1, таран ниже instantBreakSpeed снимает часть в зависимости от скорости")]
    public float health = 20f;
    [Tooltip("Скорость удара (км/ч), при которой объект ломается сразу, с одного тарана")]
    public float instantBreakSpeed = 35f;
    [Tooltip("Ниже этой скорости удара (км/ч) таран объект не повреждает - машина просто упирается в него")]
    public float minDamageSpeed = 8f;
    [Tooltip("Какую долю скорости машина сохраняет, проломив объект насквозь (0 - встаёт как вкопанная, 1 - не замечает удара)")]
    [Range(0f, 1f)]
    public float carSpeedKeptOnBreak = 0.75f;

    [Header("Обломки")]
    [Tooltip("На сколько крупных осколков раскалывается модель")]
    public int fragmentCount = 8;
    [Tooltip("Сколько мелкой крошки (5-15 см) разлетается вдобавок к осколкам")]
    public int chipCount = 10;
    [Tooltip("Масса целого объекта (кг) - делится между осколками пропорционально их размеру")]
    public float mass = 80f;
    [Tooltip("Скорость разлёта осколков (м/с)")]
    public float debrisForce = 4f;
    [Tooltip("Через сколько секунд осколки начинают исчезать")]
    public float debrisLifetime = 7f;
    [Tooltip("Материал облака пыли (URP Particles). Без него пыли нет")]
    public Material dustMaterial;
    public Color dustColor = new Color(0.55f, 0.5f, 0.43f, 0.55f);
    [Tooltip("Эффект (взрыв), создаётся в момент разрушения. Необязательно")]
    public GameObject breakEffect;
    [Tooltip("Звук разрушения. Необязательно")]
    public AudioClip breakSound;

    [Header("Взрыв (бочки с топливом)")]
    [Tooltip("Радиус взрыва при разрушении (0 - объект не взрывается)")]
    public float explosionRadius = 0f;
    [Tooltip("Урон машинам в эпицентре взрыва в долях от их maxHealth - к краю радиуса падает до нуля")]
    [Range(0f, 1f)]
    public float explosionDamagePercent = 0.3f;
    [Tooltip("Импульс, которым взрыв отбрасывает машины")]
    public float explosionForce = 8f;

    public bool IsBroken { get; private set; }

    // attacker - машина, которая сломала объект (тараном или пулей). Нужен только для взрыва:
    // если бочка добьёт соперника, фраг достанется тому, кто её взорвал.
    public void TakeDamage(float amount, CarHealth attacker = null)
    {
        if(IsBroken) return;

        health -= amount;
        if(health <= 0f){
            Break(transform.position + Vector3.up, Vector3.zero, attacker);
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if(IsBroken) return;

        Rigidbody carRb = collision.rigidbody;
        if(carRb == null || carRb.GetComponent<PrometeoCarController>() == null) return;

        float impactSpeedKmH = collision.relativeVelocity.magnitude * 3.6f;
        if(impactSpeedKmH < minDamageSpeed) return;

        Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        CarHealth attacker = carRb.GetComponent<CarHealth>();

        if(impactSpeedKmH >= instantBreakSpeed){
            Break(hitPoint, carRb.linearVelocity + collision.relativeVelocity * 0.5f, attacker);
            KeepCarMoving(carRb, collision.relativeVelocity.magnitude);
        }else{
            // Таран медленнее instantBreakSpeed копит урон: два-три несильных толчка тоже ломают объект.
            TakeDamage(health * impactSpeedKmH / instantBreakSpeed, attacker);
        }
    }

    // Физика к этому моменту уже погасила скорость машины об объект - возвращаем ей часть скорости,
    // иначе таран сквозь ящик ощущался бы как удар о бетонную стену.
    void KeepCarMoving(Rigidbody carRb, float speedBeforeImpact)
    {
        Vector3 forward = carRb.transform.forward;
        float forwardSpeed = Vector3.Dot(carRb.linearVelocity, forward);
        float keptSpeed = speedBeforeImpact * carSpeedKeptOnBreak;
        if(forwardSpeed >= 0f && forwardSpeed < keptSpeed){
            carRb.linearVelocity += forward * (keptSpeed - forwardSpeed);
        }
    }

    void Break(Vector3 hitPoint, Vector3 impactVelocity, CarHealth attacker)
    {
        IsBroken = true;

        Bounds bounds = CalculateBounds();
        Material chipMaterial = null;

        foreach(Collider col in GetComponentsInChildren<Collider>()){
            col.enabled = false;
        }

        // Осколки строятся из ещё видимых рендереров, а потом сами рендереры прячутся.
        bool lightweight = AdaptiveQuality.Lightweight;
        bool showDebris = !lightweight;
        foreach(MeshRenderer rend in GetComponentsInChildren<MeshRenderer>()){
            showDebris |= rend.isVisible;
            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if(chipMaterial == null) chipMaterial = rend.sharedMaterial;
            if(!lightweight && mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable){
                SpawnFragments(mf, rend.sharedMaterial, bounds, hitPoint, impactVelocity);
            }
            rend.enabled = false;
        }

        if(showDebris){
            if(lightweight) debrisLifetime = Mathf.Min(debrisLifetime, 2f);
            SpawnChips(bounds, chipMaterial, hitPoint, impactVelocity);
            SpawnDust(bounds);
        }

        if(breakEffect != null){
            GameObject effect = Instantiate(breakEffect, bounds.center, Quaternion.identity);
            Destroy(effect, 3f);
        }
        if(breakSound != null){
            SpatialAudio.PlayAt(breakSound, bounds.center);
        }
        if(explosionRadius > 0f){
            Explode(bounds.center, attacker);
        }

        Destroy(gameObject, 0.1f);
    }

    Bounds CalculateBounds()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if(renderers.Length == 0) return new Bounds(transform.position + Vector3.up * 0.5f, Vector3.one);

        Bounds bounds = renderers[0].bounds;
        for(int i = 1; i < renderers.Length; i++){
            bounds.Encapsulate(renderers[i].bounds);
        }
        return bounds;
    }

    // Раскол меша на fragmentCount кусков. Вершины переводятся в мировые координаты, треугольник
    // уходит в осколок, к затравочной точке которого ближе его центр. Каждый осколок - отдельный
    // меш с центром в своём пивоте, BoxCollider и Rigidbody.
    void SpawnFragments(MeshFilter source, Material material, Bounds bounds, Vector3 hitPoint, Vector3 impactVelocity)
    {
        Mesh mesh = source.sharedMesh;
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        Vector2[] uvs = mesh.uv;
        int[] triangles = mesh.triangles;
        if(triangles.Length < 3) return;

        Matrix4x4 toWorld = source.transform.localToWorldMatrix;
        var worldVerts = new Vector3[vertices.Length];
        var worldNormals = new Vector3[vertices.Length];
        for(int i = 0; i < vertices.Length; i++){
            worldVerts[i] = toWorld.MultiplyPoint3x4(vertices[i]);
            worldNormals[i] = normals.Length == vertices.Length ? toWorld.MultiplyVector(normals[i]).normalized : Vector3.up;
        }

        int triangleCount = triangles.Length / 3;
        int count = Mathf.Clamp(fragmentCount, 1, triangleCount);

        // Затравки - центры случайных треугольников: они всегда лежат на поверхности модели,
        // поэтому пустых осколков почти не бывает. Плотнее у точки удара - там кусков мельче.
        var seeds = new Vector3[count];
        for(int s = 0; s < count; s++){
            int t = Random.Range(0, triangleCount);
            Vector3 c = (worldVerts[triangles[t * 3]] + worldVerts[triangles[t * 3 + 1]] + worldVerts[triangles[t * 3 + 2]]) / 3f;
            seeds[s] = s < count / 3 ? Vector3.Lerp(c, hitPoint, 0.4f) : c;
        }

        var owner = new int[triangleCount];
        for(int t = 0; t < triangleCount; t++){
            Vector3 c = (worldVerts[triangles[t * 3]] + worldVerts[triangles[t * 3 + 1]] + worldVerts[triangles[t * 3 + 2]]) / 3f;
            int best = 0;
            float bestDistance = float.MaxValue;
            for(int s = 0; s < count; s++){
                float d = (c - seeds[s]).sqrMagnitude;
                if(d < bestDistance){ bestDistance = d; best = s; }
            }
            owner[t] = best;
        }

        float totalVolume = Mathf.Max(0.001f, bounds.size.x * bounds.size.y * bounds.size.z);
        var remap = new int[vertices.Length];
        var fragVerts = new List<Vector3>();
        var fragNormals = new List<Vector3>();
        var fragUvs = new List<Vector2>();
        var fragTris = new List<int>();

        for(int s = 0; s < count; s++){
            fragVerts.Clear(); fragNormals.Clear(); fragUvs.Clear(); fragTris.Clear();
            for(int i = 0; i < remap.Length; i++) remap[i] = -1;

            for(int t = 0; t < triangleCount; t++){
                if(owner[t] != s) continue;
                for(int k = 0; k < 3; k++){
                    int index = triangles[t * 3 + k];
                    if(remap[index] < 0){
                        remap[index] = fragVerts.Count;
                        fragVerts.Add(worldVerts[index]);
                        fragNormals.Add(worldNormals[index]);
                        fragUvs.Add(uvs.Length == vertices.Length ? uvs[index] : Vector2.zero);
                    }
                    fragTris.Add(remap[index]);
                }
            }
            if(fragTris.Count == 0) continue;

            Bounds fb = new Bounds(fragVerts[0], Vector3.zero);
            foreach(Vector3 v in fragVerts) fb.Encapsulate(v);
            Vector3 pivot = fb.center;
            for(int i = 0; i < fragVerts.Count; i++) fragVerts[i] -= pivot;

            // Осколок - тонкая оболочка, поэтому видна и его изнанка. С нормалями лицевой стороны она
            // освещалась бы "наоборот" и выглядела чёрной - добавляем изнанку отдельными гранями с
            // развёрнутыми нормалями и обратным порядком вершин.
            int frontVerts = fragVerts.Count;
            int frontTris = fragTris.Count;
            for(int i = 0; i < frontVerts; i++){
                fragVerts.Add(fragVerts[i]);
                fragNormals.Add(-fragNormals[i]);
                fragUvs.Add(fragUvs[i]);
            }
            for(int i = 0; i < frontTris; i += 3){
                fragTris.Add(fragTris[i] + frontVerts);
                fragTris.Add(fragTris[i + 2] + frontVerts);
                fragTris.Add(fragTris[i + 1] + frontVerts);
            }

            var fragMesh = new Mesh{ name = "Fragment" };
            if(fragVerts.Count > 65000) fragMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            fragMesh.SetVertices(fragVerts);
            fragMesh.SetNormals(fragNormals);
            fragMesh.SetUVs(0, fragUvs);
            fragMesh.SetTriangles(fragTris, 0);
            fragMesh.RecalculateBounds();

            var piece = new GameObject("Fragment");
            piece.layer = LayerMask.NameToLayer("Ignore Raycast");
            piece.transform.position = pivot;
            piece.AddComponent<MeshFilter>().sharedMesh = fragMesh;
            piece.AddComponent<MeshRenderer>().sharedMaterial = CulledMaterial(material);

            // Осколок - это оболочка поверхности, поэтому коллайдер - коробка по его габаритам,
            // не тоньше 6 см, чтобы плоские куски не проваливались сквозь землю.
            BoxCollider box = piece.AddComponent<BoxCollider>();
            box.size = Vector3.Max(fb.size, Vector3.one * 0.06f);

            float share = Mathf.Clamp01(fb.size.x * fb.size.y * fb.size.z / totalVolume);
            // Не тяжелее 40 кг: машина (около тонны) должна расталкивать осколки, а не спотыкаться о них.
            Launch(piece, Mathf.Clamp(mass * Mathf.Max(share, 0.02f), 0.3f, 40f), hitPoint, impactVelocity, 1f);
            piece.AddComponent<DebrisFader>().Init(debrisLifetime + Random.Range(0f, 2f), fragMesh);
        }
    }

    // Материалы моделей рисуют обе стороны граней (Cull Off), а у осколков изнанка уже есть
    // отдельными гранями - иначе лицо и изнанка мерцали бы друг сквозь друга. Одна копия с
    // обычным отсечением задних граней на каждый исходный материал.
    static readonly Dictionary<Material, Material> culledMaterials = new Dictionary<Material, Material>();

    static Material CulledMaterial(Material source)
    {
        if(source == null || !source.HasProperty("_Cull")) return source;
        if(culledMaterials.TryGetValue(source, out Material cached) && cached != null) return cached;

        var culled = new Material(source){ name = source.name + " (Fragments)" };
        culled.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
        culledMaterials[source] = culled;
        return culled;
    }

    // Мелкая крошка: щепки/куски бетона 5-15 см с текстурой объекта. Масса крошечная - на ходу
    // машины её просто расталкивают.
    void SpawnChips(Bounds bounds, Material material, Vector3 hitPoint, Vector3 impactVelocity)
    {
        int count = AdaptiveQuality.Lightweight ? Mathf.Min(chipCount, 4) : chipCount;
        for(int i = 0; i < count; i++){
            GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chip.name = "Chip";
            chip.layer = LayerMask.NameToLayer("Ignore Raycast");
            chip.transform.position = Vector3.Lerp(new Vector3(
                Random.Range(bounds.min.x, bounds.max.x),
                Random.Range(bounds.min.y, bounds.max.y),
                Random.Range(bounds.min.z, bounds.max.z)), hitPoint, 0.3f);
            chip.transform.rotation = Random.rotation;
            float size = Random.Range(0.05f, 0.15f);
            chip.transform.localScale = new Vector3(size * Random.Range(0.6f, 1.6f), size * Random.Range(0.3f, 0.8f), size * Random.Range(0.6f, 1.6f));
            if(material != null) chip.GetComponent<Renderer>().sharedMaterial = material;
            chip.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Launch(chip, 0.05f, hitPoint, impactVelocity, 1.6f);
            chip.AddComponent<DebrisFader>().Init(debrisLifetime * 0.6f + Random.Range(0f, 1.5f), null);
        }
    }

    void Launch(GameObject piece, float pieceMass, Vector3 hitPoint, Vector3 impactVelocity, float speedScale)
    {
        Rigidbody rb = piece.AddComponent<Rigidbody>();
        rb.mass = pieceMass;
        rb.linearDamping = 0.15f;
        rb.angularDamping = 0.3f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Vector3 away = piece.transform.position - hitPoint;
        away.y = Mathf.Abs(away.y);
        Vector3 velocity = away.normalized * debrisForce * Random.Range(0.4f, 1.2f) * speedScale
            + Vector3.up * Random.Range(1f, 3f) * speedScale
            + impactVelocity * Random.Range(0.25f, 0.5f);
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 8f * speedScale;
    }

    // Облако пыли из частиц: медленно расползается и оседает. Создаётся кодом, материал (URP
    // Particles) задаёт RuinedCityBuilder - без него облако не создаётся.
    void SpawnDust(Bounds bounds)
    {
        if(dustMaterial == null) return;

        var go = new GameObject("Dust");
        go.transform.position = bounds.center;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.4f);
        float scale = Mathf.Clamp(bounds.size.magnitude, 1f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.6f * scale, 1.3f * scale);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = dustColor;
        main.gravityModifier = -0.02f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[]{ new ParticleSystem.Burst(0f, (short)Mathf.RoundToInt(8 * scale), (short)Mathf.RoundToInt(14 * scale)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = bounds.size;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f));

        var color = ps.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]{ new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]{ new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = dustMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        ps.Play();
    }

    // Урон и отброс всем живым машинам в радиусе. Тот, кто взорвал объект, тоже получает урон,
    // если стоит рядом - таранить бочку вплотную рискованно.
    void Explode(Vector3 center, CarHealth attacker)
    {
        CameraFollow.ShakeAt(center, 0.7f);
        HashSet<CarHealth> damaged = new HashSet<CarHealth>();
        foreach(Collider col in Physics.OverlapSphere(center, explosionRadius)){
            CarHealth car = col.GetComponentInParent<CarHealth>();
            if(car == null || car.isDead || !damaged.Add(car)) continue;

            float distance = Vector3.Distance(center, car.transform.position);
            float falloff = 1f - Mathf.Clamp01(distance / explosionRadius);
            car.TakeDamage(car.maxHealth * explosionDamagePercent * falloff, car != attacker ? attacker : null);

            Rigidbody carRb = car.GetComponent<Rigidbody>();
            if(carRb != null){
                carRb.AddExplosionForce(explosionForce * falloff, center, explosionRadius, 0.5f, ForceMode.VelocityChange);
            }
        }

        // Взрыв ломает и соседние разрушаемые объекты - бочки рядом детонируют цепочкой.
        foreach(Collider col in Physics.OverlapSphere(center, explosionRadius * 0.6f)){
            DestructibleProp prop = col.GetComponentInParent<DestructibleProp>();
            if(prop != null && prop != this){
                prop.TakeDamage(prop.health, attacker);
            }
        }
    }
}

// Обломок живёт lifetime секунд, затем за секунду уменьшается до нуля и удаляется вместе со своим
// сгенерированным мешем (меши, созданные кодом, сами из памяти не выгружаются).
public class DebrisFader : MonoBehaviour
{
    float lifetime;
    float age;
    Vector3 startScale;
    Mesh ownedMesh;

    public void Init(float life, Mesh mesh)
    {
        lifetime = life;
        ownedMesh = mesh;
        startScale = transform.localScale;
    }

    void Update()
    {
        age += Time.deltaTime;
        if(age < lifetime) return;

        float t = (age - lifetime) / 1f;
        if(t >= 1f){
            Destroy(gameObject);
            return;
        }
        transform.localScale = startScale * (1f - t);
    }

    void OnDestroy()
    {
        if(ownedMesh != null) Destroy(ownedMesh);
    }
}
