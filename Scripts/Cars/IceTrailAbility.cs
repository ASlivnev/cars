using System.Collections.Generic;
using UnityEngine;

// "Морозко": фургон мороженщика сыплет позади ледяную дорожку. Каждая полоса льда держится
// patchLifetime секунд; соперник, наехавший на лёд, на slipTime секунд почти теряет сцепление
// колёс (CarSlip) и уходит в занос. Сам фургон на своём льду не скользит.
public class IceTrailAbility : CarAbility
{
    public float dropInterval = 0.12f;
    public float patchLifetime = 8f;
    public Vector3 patchSize = new Vector3(3.2f, 0.6f, 2.6f);

    public override string Title => Loc.T("ability.ice.title");
    public override Color Color => new Color(0.6f, 0.95f, 1f);
    public override string Description => Loc.T("ability.ice.description");

    static Material iceMaterial;
    float dropTimer;

    protected override void Awake()
    {
        base.Awake();
        duration = 4f;
        cooldown = 11f;
    }

    protected override void Begin() => dropTimer = 0f;

    protected override void Tick()
    {
        dropTimer -= Time.deltaTime;
        if(dropTimer > 0f) return;
        dropTimer = dropInterval;
        DropPatch();
    }

    protected override void End() { }

    // Бот: включает, когда соперник висит на хвосте.
    protected override bool AiWantsToUse()
    {
        foreach(PrometeoCarController other in EnemiesWithin(25f)){
            Vector3 to = (other.transform.position - transform.position).normalized;
            if(Vector3.Dot(transform.forward, to) < -0.4f) return true;
        }
        return false;
    }

    void DropPatch()
    {
        Vector3 back = transform.position - transform.forward * 3.2f;
        if(!Physics.Raycast(back + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return;

        var patch = GameObject.CreatePrimitive(PrimitiveType.Cube);
        patch.name = "Ice Patch";
        patch.layer = 2; // Ignore Raycast - пули и камера сквозь
        patch.transform.position = hit.point + Vector3.up * 0.02f;
        patch.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y + Random.Range(-15f, 15f), 0f);
        patch.transform.localScale = new Vector3(patchSize.x * Random.Range(0.85f, 1.15f), 0.03f, patchSize.z);
        var col = patch.GetComponent<BoxCollider>();
        col.isTrigger = true;
        // Высота триггера - чтобы задевал кузов наехавшей машины.
        col.size = new Vector3(1f, patchSize.y / 0.03f, 1f);
        col.center = new Vector3(0f, col.size.y * 0.5f, 0f);
        var r = patch.GetComponent<MeshRenderer>();
        r.sharedMaterial = IceMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        patch.AddComponent<IcePatch>().owner = car;
        Destroy(patch, patchLifetime);
    }

    static Material IceMaterial()
    {
        if(iceMaterial != null) return iceMaterial;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        iceMaterial = new Material(shader);
        iceMaterial.SetColor("_BaseColor", new Color(0.75f, 0.95f, 1f));
        iceMaterial.SetFloat("_Smoothness", 0.95f);
        iceMaterial.EnableKeyword("_EMISSION");
        iceMaterial.SetColor("_EmissionColor", new Color(0.2f, 0.45f, 0.6f));
        return iceMaterial;
    }
}

// Полоса льда: соперник в ней скользит (CarSlip), владелец - нет.
public class IcePatch : MonoBehaviour
{
    public PrometeoCarController owner;

    void OnTriggerStay(Collider other)
    {
        PrometeoCarController car = other.GetComponentInParent<PrometeoCarController>();
        if(car == null || car == owner) return;
        CarSlip slip = car.GetComponent<CarSlip>();
        if(slip == null) slip = car.gameObject.AddComponent<CarSlip>();
        slip.Refresh();
    }
}

// Временная потеря сцепления: жёсткость трения всех колёс падает, пока машину "подпитывает"
// лёд, и плавно возвращается через slipTime секунд после съезда. Плюс случайный разворот.
public class CarSlip : MonoBehaviour
{
    public float slipTime = 1.2f;
    public float gripFactor = 0.22f;

    readonly List<(WheelCollider wheel, float forward, float sideways)> original = new List<(WheelCollider, float, float)>();
    float left;
    bool spun;

    void Awake()
    {
        foreach(WheelCollider w in GetComponentsInChildren<WheelCollider>()){
            original.Add((w, w.forwardFriction.stiffness, w.sidewaysFriction.stiffness));
        }
    }

    public void Refresh()
    {
        left = slipTime;
        if(!spun){
            spun = true;
            Rigidbody rb = GetComponent<Rigidbody>();
            if(rb != null) rb.AddTorque(Vector3.up * Random.Range(-1f, 1f) * 3.5f, ForceMode.VelocityChange);
        }
    }

    void FixedUpdate()
    {
        left -= Time.fixedDeltaTime;
        float grip = left > 0f ? gripFactor : Mathf.MoveTowards(CurrentFactor(), 1f, Time.fixedDeltaTime * 2f);
        Apply(grip);
        if(left <= 0f && grip >= 1f) Destroy(this);
    }

    float CurrentFactor()
    {
        if(original.Count == 0 || original[0].wheel == null || original[0].sideways <= 0f) return 1f;
        return original[0].wheel.sidewaysFriction.stiffness / original[0].sideways;
    }

    void Apply(float factor)
    {
        foreach(var o in original){
            if(o.wheel == null) continue;
            WheelFrictionCurve f = o.wheel.forwardFriction;
            f.stiffness = o.forward * Mathf.Lerp(0.5f, 1f, (factor - gripFactor) / (1f - gripFactor));
            o.wheel.forwardFriction = f;
            WheelFrictionCurve s = o.wheel.sidewaysFriction;
            s.stiffness = o.sideways * factor;
            o.wheel.sidewaysFriction = s;
        }
    }

    void OnDestroy() => Apply(1f);
}
