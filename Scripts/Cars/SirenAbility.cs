using UnityEngine;

// Сирена скорой-вампира: пока воет, боты в радиусе впадают в панику и разъезжаются от неё
// (EnemyCarAI.Panic), мигалка на крыше мигает красным и синим.
public class SirenAbility : CarAbility
{
    public float radius = 30f;
    public float panicTime = 3f;

    public override string Title => "СИРЕНА";
    public override Color Color => new Color(1f, 0.25f, 0.3f);
    public override string Description => "СИРЕНА — ВРАГИ В ПАНИКЕ РАЗЪЕЗЖАЮТСЯ; ВАМПИРИЗМ: ПОЛОВИНА УРОНА ЛЕЧИТ";

    static AudioClip sirenClip;
    Light flasher;
    AudioSource sirenSource;

    protected override void Awake()
    {
        base.Awake();
        duration = 4f;
        cooldown = 12f;

        var go = new GameObject("Siren Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 2.6f, 0.8f);
        flasher = go.AddComponent<Light>();
        flasher.type = LightType.Point;
        flasher.range = 12f;
        flasher.intensity = 7f;
        flasher.enabled = false;

        if(sirenClip == null) sirenClip = Resources.Load<AudioClip>("Sounds/Siren");
        sirenSource = gameObject.AddComponent<AudioSource>();
        sirenSource.clip = sirenClip;
        sirenSource.loop = true;
        sirenSource.playOnAwake = false;
        sirenSource.rolloffMode = AudioRolloffMode.Linear;
        sirenSource.minDistance = 10f;
        sirenSource.maxDistance = 80f;
    }

    protected override void Begin()
    {
        flasher.enabled = true;
        if(sirenSource.clip != null){
            sirenSource.spatialBlend = car.isPlayerControlled ? 0f : 1f;
            sirenSource.Play();
        }
    }

    protected override void Tick()
    {
        flasher.color = Mathf.Repeat(Time.time * 4f, 1f) < 0.5f ? new Color(1f, 0.1f, 0.1f) : new Color(0.2f, 0.35f, 1f);
        foreach(PrometeoCarController other in EnemiesWithin(radius)){
            EnemyCarAI ai = other.GetComponent<EnemyCarAI>();
            if(ai != null && ai.enabled) ai.Panic(transform.position, panicTime);
        }
    }

    protected override void End()
    {
        flasher.enabled = false;
        sirenSource.Stop();
    }

    // Бот: включает, когда рядом двое и больше соперников или когда сам сильно побит.
    protected override bool AiWantsToUse()
    {
        int near = 0;
        foreach(PrometeoCarController other in EnemiesWithin(radius * 0.7f)) near++;
        bool hurt = health != null && health.currentHealth < health.maxHealth * 0.5f;
        return near >= 2 || (hurt && near >= 1);
    }
}
