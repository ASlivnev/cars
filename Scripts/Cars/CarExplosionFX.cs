using UnityEngine;

// Взрыв машины (и мины - поменьше). Собирается из систем частиц прямо в коде: вспышка, огненный
// шар, искры, ударная волна по земле, клубы дыма, тлеющие угли, догорающее пламя, всполох света
// без тряски камеры. Цвета подобраны под картинку без HDR и bloom (так рисует WebGL-сборка):
// яркость дают аддитивные слои, которые складываются до белого в центре.
// Материалы - Resources/FX (лежат в Resources, чтобы нужные варианты шейдера попали в сборку).
public static class CarExplosionFX
{
    static Material glow, smoke, shockwave;
    static bool loaded;

    static bool Load()
    {
        if(!loaded){
            loaded = true;
            glow = Resources.Load<Material>("FX/FX_Glow");
            smoke = Resources.Load<Material>("FX/FX_Smoke");
            shockwave = Resources.Load<Material>("FX/FX_Shockwave");
        }
        return glow != null && smoke != null && shockwave != null;
    }

    // false - материалов нет, пусть вызывающий покажет старый эффект.
    public static bool Spawn(Vector3 position, float scale = 1f)
    {
        // Не создаём восемь систем частиц для событий за пределами экрана.
        if(!CameraFollow.NearView(position)) return true;
        if(!Load()) return false;

        var root = new GameObject("Explosion FX");
        root.transform.position = position + Vector3.up * scale;   // центр - над землёй, иначе шар срезан снизу
        root.SetActive(false);   // системы настраиваются выключенными - иначе стартуют с параметрами по умолчанию

        Flash(root.transform, scale);
        Fireball(root.transform, scale);
        Sparks(root.transform, scale);
        Shockwave(root.transform, scale);
        Smoke(root.transform, scale);
        Embers(root.transform, scale);
        Flames(root.transform, scale);
        FlashLight(root, scale);

        root.SetActive(true);
        Object.Destroy(root, 5f);
        return true;
    }

    // ------------------------------------------------------------------ слои

    static void Flash(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Flash", glow, 0.2f);
        var main = ps.main;
        main.startLifetime = 0.2f;
        main.startSize = 8f * s;
        main.startSpeed = 0f;
        Burst(ps, 0f, 3);
        Fade(ps, new Color(1f, 1f, 0.9f), new Color(1f, 0.75f, 0.3f), 0f);
        SizeCurve(ps, 0.7f, 1.2f);
    }

    static void Fireball(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Fireball", glow, 0.3f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(3f * s, 6f * s);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f * s, 9f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.25f;
        Shape(ps, ParticleSystemShapeType.Sphere, 0.8f * s);
        Burst(ps, 0f, 24);
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 1.5f * s;
        limit.dampen = 0.25f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = Gradient(
            new[]{ new GradientColorKey(new Color(1f, 1f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.7f, 0.2f), 0.2f),
                   new GradientColorKey(new Color(1f, 0.32f, 0.05f), 0.5f), new GradientColorKey(new Color(0.35f, 0.07f, 0.02f), 1f) },
            new[]{ new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.45f), new GradientAlphaKey(0f, 1f) });
        SizeCurve(ps, 0.6f, 1.4f);
    }

    static void Sparks(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Sparks", glow, 0.3f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f * s, 0.35f * s);
        main.startSpeed = new ParticleSystem.MinMaxCurve(12f * s, 28f * s);
        main.gravityModifier = 1.4f;
        Shape(ps, ParticleSystemShapeType.Hemisphere, 0.5f * s);
        Burst(ps, 0f, 50);
        Fade(ps, new Color(1f, 0.95f, 0.7f), new Color(1f, 0.45f, 0.1f), 0f);
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 2f;
    }

    static void Shockwave(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Shockwave", shockwave, 0.5f);
        ps.transform.localPosition = new Vector3(0f, 0.3f - s, 0f);   // у самой земли
        var main = ps.main;
        main.startLifetime = 0.45f;
        main.startSize = 18f * s;
        main.startSpeed = 0f;
        Burst(ps, 0f, 1);
        Fade(ps, new Color(1f, 0.85f, 0.6f), new Color(1f, 0.5f, 0.2f), 0f);
        SizeCurve(ps, 0.05f, 1f);
        ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
    }

    static void Smoke(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Smoke", smoke, 0.5f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(3f * s, 6f * s);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f * s, 4.5f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.12f;
        Shape(ps, ParticleSystemShapeType.Hemisphere, 1.2f * s);
        Burst(ps, 0.08f, 16);
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 1f * s;
        limit.dampen = 0.15f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        // Сначала подсвечен огнём снизу, потом - чёрный жирный дым.
        col.color = Gradient(
            new[]{ new GradientColorKey(new Color(0.55f, 0.3f, 0.15f), 0f), new GradientColorKey(new Color(0.14f, 0.12f, 0.11f), 0.25f),
                   new GradientColorKey(new Color(0.2f, 0.19f, 0.18f), 1f) },
            new[]{ new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.1f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
        SizeCurve(ps, 0.7f, 2.2f);
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        ps.GetComponent<ParticleSystemRenderer>().sortingFudge = 10f;   // дым позади огня
    }

    static void Embers(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Embers", glow, 0.4f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f * s, 0.22f * s);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f * s, 7f * s);
        main.gravityModifier = -0.15f;
        Shape(ps, ParticleSystemShapeType.Sphere, 1f * s);
        Burst(ps, 0.05f, 30);
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 1.5f;
        noise.frequency = 0.8f;
        Fade(ps, new Color(1f, 0.8f, 0.35f), new Color(1f, 0.3f, 0.05f), 0f);
    }

    // Догорающее пламя на месте взрыва.
    static void Flames(Transform root, float s)
    {
        ParticleSystem ps = NewSystem(root, "Flames", glow, 2.5f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(1f * s, 2.2f * s);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f * s, 3f * s);
        main.startDelay = 0.3f;
        var shape = Shape(ps, ParticleSystemShapeType.Cone, 0.8f * s);
        shape.rotation = new Vector3(-90f, 0f, 0f);
        shape.angle = 12f;
        var emission = ps.emission;
        emission.rateOverTime = new ParticleSystem.MinMaxCurve(22f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = Gradient(
            new[]{ new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.05f), 0.5f), new GradientColorKey(new Color(0.3f, 0.05f, 0f), 1f) },
            new[]{ new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.15f), new GradientAlphaKey(0f, 1f) });
        SizeCurve(ps, 1f, 0.3f);
    }

    static void FlashLight(GameObject root, float s)
    {
        var go = new GameObject("Flash Light");
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = new Vector3(0f, 2f, 0f);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.6f, 0.25f);
        light.range = 22f * s;
        light.intensity = 0f;
        light.shadows = LightShadows.None;
        go.AddComponent<ExplosionLightFade>().peak = 14f;
    }

    // ------------------------------------------------------------------ общее

    static ParticleSystem NewSystem(Transform root, string name, Material material, float duration)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = duration;
        main.loop = false;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    static void Burst(ParticleSystem ps, float time, int count)
    {
        var emission = ps.emission;
        emission.SetBursts(new[]{ new ParticleSystem.Burst(time, (short)count) });
    }

    static ParticleSystem.ShapeModule Shape(ParticleSystem ps, ParticleSystemShapeType type, float radius)
    {
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = type;
        shape.radius = radius;
        return shape;
    }

    static void Fade(ParticleSystem ps, Color start, Color end, float endAlpha)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = Gradient(
            new[]{ new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
            new[]{ new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(endAlpha, 1f) });
    }

    static void SizeCurve(ParticleSystem ps, float from, float to)
    {
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, from), new Keyframe(1f, to)));
    }

    static Gradient Gradient(GradientColorKey[] colors, GradientAlphaKey[] alphas)
    {
        var g = new Gradient();
        g.SetKeys(colors, alphas);
        return g;
    }
}

// Всполох света от взрыва: резко вспыхивает и гаснет за полсекунды.
public class ExplosionLightFade : MonoBehaviour
{
    public float peak = 10f;
    public float duration = 0.6f;
    Light lightSource;
    float age;

    void Awake() => lightSource = GetComponent<Light>();

    void Update()
    {
        age += Time.deltaTime;
        float t = age / duration;
        lightSource.intensity = t < 0.08f ? peak * t / 0.08f : peak * Mathf.Clamp01(1f - (t - 0.08f) / 0.92f) * Mathf.Clamp01(1f - (t - 0.08f) / 0.92f);
        if(t >= 1f) Destroy(gameObject);
    }
}
