using System.Collections.Generic;
using UnityEngine;

// Бонус на карте: аптечка или пополнение оружия (форсаж, пулемёт, мины, прыгалка). Подбирается
// любой живой машиной (и игроком, и ботами), наехавшей в триггер, затем исчезает и через
// respawnTime появляется снова на том же месте. Модель внутри (дочерний объект visual) вращается
// и покачивается, под ней светится кольцо цвета бонуса.
//
// Префабы бонусов собирает RuinedCityBuilder. Слой - Ignore Raycast: пули и лучи объезда
// EnemyCarAI проходят сквозь бонус, как будто его нет.
[RequireComponent(typeof(SphereCollider))]
public class ArenaPickup : MonoBehaviour
{
    public enum PickupType { Health, Nitro, MachineGun, Mines, Jump }

    public PickupType type;
    [Tooltip("Сколько даёт бонус: здоровье - в долях от maxHealth (0.4 = 40%), нитро и прыжок - зарядов, пулемёт - патронов, мины - штук")]
    public float amount = 1f;
    [Tooltip("Максимум зарядов нитро, мин и прыжков (и ящиков патронов - для пулемёта это maxCharges * amount патронов). Если запас уже полный, бонус не подбирается")]
    public int maxCharges = 3;
    [Tooltip("Через сколько секунд бонус появляется снова после подбора")]
    public float respawnTime = 25f;

    [Header("Внешний вид")]
    public Transform visual;
    public float spinSpeed = 90f;
    public float bobHeight = 0.3f;
    public float bobSpeed = 2f;
    public AudioClip pickupSound;

    // Все бонусы на сцене, доступные для подбора прямо сейчас - EnemyCarAI ищет здесь аптечки.
    public static readonly List<ArenaPickup> Available = new List<ArenaPickup>();

    // HUD показывает всплывающую надпись "+40 HP" и т.п., когда бонус подобрал игрок.
    public static event System.Action<ArenaPickup, CarHealth> PickedUp;

    SphereCollider trigger;
    Vector3 visualBasePosition;
    float respawnTimer;
    float appearTimer = 1f;
    float bobPhase;

    public bool IsAvailable => trigger.enabled;

    void Awake()
    {
        trigger = GetComponent<SphereCollider>();
        trigger.isTrigger = true;
        if(visual != null) visualBasePosition = visual.localPosition;
        bobPhase = Random.value * Mathf.PI * 2f;
    }

    void OnEnable() { if(trigger.enabled) Available.Add(this); }
    void OnDisable() { Available.Remove(this); }

    void Update()
    {
        if(Time.deltaTime <= 0f) return;
        if(!trigger.enabled){
            respawnTimer -= Time.deltaTime;
            if(respawnTimer <= 0f) SetAvailable(true);
            return;
        }

        if(visual != null){
            if(appearTimer < 1f){
                appearTimer = Mathf.Min(1f, appearTimer + Time.deltaTime * 2f);
                visual.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, appearTimer);
            }
            if(!CameraFollow.NearView(transform.position)) return;
            visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            visual.localPosition = visualBasePosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + bobPhase) * bobHeight);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if(!trigger.enabled) return;

        CarHealth car = other.GetComponentInParent<CarHealth>();
        if(car == null || car.isDead) return;
        if(car.GetComponent<NoPickups>() != null) return;   // броневику бонусы недоступны
        if(!Apply(car)) return;

        SpatialAudio.PlayAt(pickupSound, transform.position);
        PickedUp?.Invoke(this, car);
        SetAvailable(false);
    }

    // false - бонус машине не пригодился (аптечка при полном здоровье, пулемёт на машине без
    // стволов) и остаётся лежать.
    //
    // Запас каждого оружия ограничен maxCharges: если он уже полный, бонус машине не нужен и
    // остаётся лежать. Нитро, мины и прыжок можно подобрать, даже если у машины этого оружия не было
    // вовсе - компонент добавляется на лету и сразу получает заряды бонуса. Пулемёту нужны точки
    // стволов на модели, поэтому без CarMachineGuns на префабе он не подбирается.
    bool Apply(CarHealth car)
    {
        int count = Mathf.RoundToInt(amount);
        switch(type){
            case PickupType.Health:
                return car.Heal(car.maxHealth * amount) > 0f;
            case PickupType.Nitro:
                return GetOrAdd<CarNitro>(car).AddUses(count, maxCharges);
            case PickupType.MachineGun:
                CarMachineGuns guns = car.GetComponent<CarMachineGuns>();
                return guns != null && guns.AddAmmo(count, count * maxCharges);
            case PickupType.Mines:
                return GetOrAdd<CarMineDropper>(car).AddMines(count, maxCharges);
            case PickupType.Jump:
                return GetOrAdd<CarJumpBooster>(car).AddUses(count, maxCharges);
        }
        return false;
    }

    // Добавленный на лету компонент выключается до пополнения: его стартовые заряды по умолчанию
    // (maxUses/maxMines) не в счёт, машина получает ровно то, что даёт бонус.
    static T GetOrAdd<T>(CarHealth car) where T : Behaviour
    {
        T component = car.GetComponent<T>();
        if(component != null) return component;
        component = car.gameObject.AddComponent<T>();
        component.enabled = false;
        return component;
    }

    void SetAvailable(bool available)
    {
        trigger.enabled = available;
        foreach(Renderer rend in GetComponentsInChildren<Renderer>()) rend.enabled = available;
        foreach(Light light in GetComponentsInChildren<Light>()) light.enabled = available;

        if(available){
            appearTimer = 0f;
            if(!Available.Contains(this)) Available.Add(this);
        }else{
            respawnTimer = respawnTime;
            Available.Remove(this);
        }
    }

    // Цвет бонуса - общий для кольца на земле и иконок в HUD.
    public static Color ColorOf(PickupType type)
    {
        switch(type){
            case PickupType.Health: return new Color(0.25f, 0.95f, 0.4f);
            case PickupType.Nitro: return new Color(0.2f, 0.75f, 1f);
            case PickupType.MachineGun: return new Color(1f, 0.78f, 0.2f);
            case PickupType.Mines: return new Color(1f, 0.35f, 0.25f);
            default: return new Color(0.75f, 0.45f, 1f);
        }
    }

    public static string LabelOf(PickupType type)
    {
        switch(type){
            case PickupType.Health: return Loc.T("pickup.label.health");
            case PickupType.Nitro: return Loc.T("pickup.label.nitro");
            case PickupType.MachineGun: return Loc.T("pickup.label.ammo");
            case PickupType.Mines: return Loc.T("pickup.label.mines");
            default: return Loc.T("pickup.label.jump");
        }
    }
}
