using UnityEngine;

// "Магнетрон": электромагнит тянет к себе всех соперников в радиусе - под свой таран.
// Чем ближе цель, тем слабее тяга (у самого кузова не "прилипает" намертво). Пока магнит
// включён, над машиной мигает синий свет.
public class MagnetAbility : CarAbility
{
    public float radius = 28f;
    [Tooltip("Ускорение притяжения (м/с²) на краю радиуса")]
    public float pull = 22f;

    public override string Title => Loc.T("ability.magnet.title");
    public override Color Color => new Color(0.35f, 0.7f, 1f);
    public override string Description => Loc.T("ability.magnet.description");

    Light glow;

    protected override void Awake()
    {
        base.Awake();
        var go = new GameObject("Magnet Glow");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 3.2f, 0f);
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = Color;
        glow.range = 14f;
        glow.intensity = 0f;
        glow.enabled = false;
    }

    protected override void Begin() => glow.enabled = true;

    protected override void Tick()
    {
        glow.intensity = 6f + Mathf.Sin(Time.time * 30f) * 3f;
        foreach(PrometeoCarController other in EnemiesWithin(radius)){
            Rigidbody rb = other.GetComponent<Rigidbody>();
            if(rb == null) continue;
            Vector3 to = transform.position - other.transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if(d < 3f) continue;
            float k = Mathf.Clamp01(d / radius) * 0.7f + 0.3f;
            rb.AddForce(to / d * pull * k, ForceMode.Acceleration);
        }
    }

    protected override void End()
    {
        glow.enabled = false;
    }

    // Бот: включает, когда хотя бы один соперник в радиусе впереди - притянуть под таран.
    protected override bool AiWantsToUse()
    {
        foreach(PrometeoCarController other in EnemiesWithin(radius * 0.8f)){
            Vector3 to = (other.transform.position - transform.position).normalized;
            if(Vector3.Dot(transform.forward, to) > 0.3f) return true;
        }
        return false;
    }
}
