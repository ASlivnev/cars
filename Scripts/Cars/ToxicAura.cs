using UnityEngine;

// "Вонючка" (Stinker): вокруг машины - ядовитое облако. Соперник, оказавшийся в radius, заражается
// (Infection): infectionTime секунд у него отнимается damagePerTick прочности каждые tickInterval
// секунд; пока он рядом, заражение продлевается. Фраг за смерть от заразы - владельцу облака.
public class ToxicAura : MonoBehaviour
{
    public float radius = 8f;
    public float infectionTime = 3f;
    public float damagePerTick = 1f;
    public float tickInterval = 1f;

    public static readonly Color ToxicColor = new Color(0.45f, 1f, 0.2f, 0.45f);

    CarHealth health;
    ParticleSystem cloud;
    float checkTimer;

    void Awake()
    {
        health = GetComponent<CarHealth>();
        cloud = CreateCloud(transform, CloudMaterial(), radius * 0.45f, 28f);
    }

    void Update()
    {
        // При гибели CarHealth.Die удаляет все частицы машины, в том числе облако.
        if(health != null && health.isDead) return;
        if(cloud == null) return;
        if(JammerAura.IsJammed(this)) return;   // в поле помех глушилки облако не заражает

        checkTimer -= Time.deltaTime;
        if(checkTimer > 0f) return;
        checkTimer = 0.25f;

        foreach(PrometeoCarController other in PrometeoCarController.AllCars){
            if(other == null || other.transform == transform) continue;
            if((other.transform.position - transform.position).sqrMagnitude > radius * radius) continue;
            CarHealth victim = other.GetComponent<CarHealth>();
            if(victim == null || victim.isDead) continue;
            Infection infection = other.GetComponent<Infection>();
            if(infection == null) infection = other.gameObject.AddComponent<Infection>();
            infection.Refresh(this);
        }
    }

    // Мягкое прозрачное "облачко" (ToxicCloudBuilder, Resources/Effects/ToxicCloud).
    static Material cloudMaterial;
    public static Material CloudMaterial()
    {
        if(cloudMaterial == null) cloudMaterial = Resources.Load<Material>("Effects/ToxicCloud");
        return cloudMaterial;
    }

    public static ParticleSystem CreateCloud(Transform parent, Material material, float shapeRadius, float rate)
    {
        var go = new GameObject("Toxic Cloud");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.up * 0.6f;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);   // клубы не одинаковые
        main.startColor = new ParticleSystem.MinMaxGradient(ToxicColor, new Color(0.25f, 0.7f, 0.1f, 0.35f));
        main.gravityModifier = -0.03f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;
        var emission = ps.emission;
        emission.rateOverTime = rate;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = shapeRadius;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[]{ new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[]{ new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        if(material != null) r.sharedMaterial = material;
        ps.Play();
        return ps;
    }
}

// Заражение от ToxicAura: пока действует - урон по таймеру и зелёный дымок над машиной.
public class Infection : MonoBehaviour
{
    ToxicAura source;
    CarHealth health;
    float timeLeft;
    float tickTimer;
    ParticleSystem puff;

    void Awake()
    {
        health = GetComponent<CarHealth>();
        puff = ToxicAura.CreateCloud(transform, ToxicAura.CloudMaterial(), 0.6f, 10f);
        puff.transform.localPosition = Vector3.up * 1.4f;
    }

    public void Refresh(ToxicAura from)
    {
        if(timeLeft <= 0f) tickTimer = from.tickInterval;   // первый урон - через интервал
        source = from;
        timeLeft = from.infectionTime;
    }

    void Update()
    {
        if(health == null || health.isDead || source == null){
            Finish();
            return;
        }
        timeLeft -= Time.deltaTime;
        tickTimer -= Time.deltaTime;
        if(tickTimer <= 0f && timeLeft > -0.01f){
            tickTimer = source.tickInterval;
            health.TakeDamage(source.damagePerTick, source.GetComponent<CarHealth>());
        }
        if(timeLeft <= 0f) Finish();
    }

    // Облачко могло исчезнуть раньше компонента (машину уничтожили или пересоздали) - проверяем.
    void Finish()
    {
        if(puff != null) Destroy(puff.gameObject);
        puff = null;
        enabled = false;
        Destroy(this);
    }

    void OnDestroy()
    {
        if(puff != null) Destroy(puff.gameObject);
    }
}
