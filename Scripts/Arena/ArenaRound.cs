using System.Collections.Generic;
using UnityEngine;

// Раунд на время: roundDuration секунд все против всех, уничтоженная машина (и игрок, и бот)
// через respawnDelay секунд возрождается в случайной свободной точке spawnPoints с короткой
// неуязвимостью. По истечении времени все машины останавливаются, а ArenaHUD показывает таблицу
// лидеров (GetStandings). Повесить на пустой объект в сцене, один на сцену.
//
// Возрождение - это новый экземпляр машины: в Awake, до того как машины успеют проснуться, с каждой
// из них снимается неактивная копия-шаблон. Обломки старой машины удаляются в момент возрождения.
// Имя машины сохраняется - по нему FragBoard считает фраги.
[DefaultExecutionOrder(-1000)]
public class ArenaRound : MonoBehaviour
{
    [Tooltip("Длительность раунда (сек)")]
    public float roundDuration = 180f;
    [Tooltip("Через сколько секунд после уничтожения машина возрождается")]
    public float respawnDelay = 3f;
    [Tooltip("Сколько секунд после возрождения машина неуязвима")]
    public float spawnProtection = 2f;
    [Tooltip("Точки возрождения (y не важен). Выбирается случайная, рядом с которой нет других машин")]
    public Vector3[] spawnPoints = new Vector3[0];
    [Tooltip("Точка не используется, если ближе этого расстояния (м) есть живая машина")]
    public float minDistanceToOtherCars = 30f;

    public static ArenaRound Instance { get; private set; }

    // (старая машина, новая машина) - HUD и камера переключаются на новый экземпляр.
    public static event System.Action<PrometeoCarController, PrometeoCarController> CarRespawned;
    public static event System.Action RoundEnded;

    public float TimeLeft { get; private set; }
    public bool IsOver { get; private set; }

    public struct Standing
    {
        public string name;
        public int frags;
        public int deaths;
        public bool isPlayer;
    }

    class Entry
    {
        public string name;
        public bool isPlayer;
        public GameObject template;
        public PrometeoCarController car;
        public CarHealth health;
        public int deaths;
        public float respawnTimer = -1f;
    }

    readonly List<Entry> entries = new List<Entry>();
    GameObject templateRoot;

    void Awake()
    {
        Instance = this;
        TimeLeft = roundDuration;

        // Неактивный контейнер: шаблоны внутри него не просыпаются и не участвуют в игре.
        templateRoot = new GameObject("Respawn Templates");
        templateRoot.SetActive(false);
        templateRoot.transform.SetParent(transform, false);

        foreach(PrometeoCarController car in FindObjectsByType<PrometeoCarController>()){
            // Перевёрнутую машину ставит на колёса CarAutoFlip - добавляем его до снятия шаблона,
            // чтобы он был и у всех возрождённых копий.
            if(car.GetComponent<CarAutoFlip>() == null) car.gameObject.AddComponent<CarAutoFlip>();
            GameObject template = Instantiate(car.gameObject, templateRoot.transform);
            template.name = car.name;
            CarRole role = car.GetComponent<CarRole>();
            entries.Add(new Entry{
                name = car.name,
                isPlayer = role != null && role.isPlayer,
                template = template,
                car = car,
                health = car.GetComponent<CarHealth>(),
            });
        }
    }

    void OnDestroy()
    {
        if(Instance == this) Instance = null;
    }

    void Update()
    {
        if(IsOver) return;

        TimeLeft -= Time.deltaTime;
        if(TimeLeft <= 0f){
            TimeLeft = 0f;
            EndRound();
            return;
        }

        foreach(Entry e in entries){
            if(e.respawnTimer < 0f){
                if(e.health != null && e.health.isDead){
                    e.deaths++;
                    e.respawnTimer = respawnDelay;
                }
                continue;
            }

            e.respawnTimer -= Time.deltaTime;
            if(e.respawnTimer <= 0f){
                Respawn(e);
            }
        }
    }

    void Respawn(Entry e)
    {
        e.respawnTimer = -1f;
        PrometeoCarController oldCar = e.car;

        if(oldCar != null){
            CarHealth oldHealth = oldCar.GetComponent<CarHealth>();
            if(oldHealth != null){
                foreach(GameObject part in oldHealth.DetachedParts){
                    if(part != null) Destroy(part);
                }
            }
            Destroy(oldCar.gameObject);
        }

        Vector3 point = PickSpawnPoint();
        Vector3 toCenter = -point;
        toCenter.y = 0f;
        float yaw = (toCenter.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toCenter).eulerAngles.y : 0f) + Random.Range(-30f, 30f);

        GameObject spawned = Instantiate(e.template, new Vector3(point.x, 0.5f, point.z), Quaternion.Euler(0f, yaw, 0f));
        spawned.name = e.name;
        e.car = spawned.GetComponent<PrometeoCarController>();
        e.health = spawned.GetComponent<CarHealth>();
        e.health.invulnerableUntil = Time.time + spawnProtection;

        if(e.isPlayer){
            CameraFollow follow = FindAnyObjectByType<CameraFollow>();
            if(follow != null){
                follow.carTransform = spawned.transform;
                follow.carController = e.car;
            }
        }

        CarRespawned?.Invoke(oldCar, e.car);
    }

    Vector3 PickSpawnPoint()
    {
        if(spawnPoints.Length == 0) return Vector3.zero;

        var free = new List<Vector3>();
        foreach(Vector3 p in spawnPoints){
            bool occupied = false;
            foreach(PrometeoCarController car in PrometeoCarController.AllCars){
                if(car == null) continue;
                Vector3 d = car.transform.position - p;
                d.y = 0f;
                if(d.magnitude < minDistanceToOtherCars){ occupied = true; break; }
            }
            if(!occupied) free.Add(p);
        }

        List<Vector3> pool = free.Count > 0 ? free : new List<Vector3>(spawnPoints);
        return pool[Random.Range(0, pool.Count)];
    }

    // Конец раунда: машины глушатся и тормозят, боты выключаются, возрождений больше нет.
    void EndRound()
    {
        IsOver = true;
        foreach(PrometeoCarController car in PrometeoCarController.AllCars.ToArray()){
            if(car == null) continue;
            EnemyCarAI ai = car.GetComponent<EnemyCarAI>();
            if(ai != null) ai.enabled = false;
            car.ThrottleOff();
            car.isPlayerControlled = false;
            Rigidbody rb = car.GetComponent<Rigidbody>();
            if(rb != null) rb.linearDamping = 2f;
            car.enabled = false;
        }
        RoundEnded?.Invoke();
    }

    // Секунд до возрождения машины с этим именем (0 - машина жива).
    public float RespawnTimeLeft(string carName)
    {
        foreach(Entry e in entries){
            if(e.name == carName) return Mathf.Max(0f, e.respawnTimer);
        }
        return 0f;
    }

    public int DeathsOf(string carName)
    {
        foreach(Entry e in entries){
            if(e.name == carName) return e.deaths;
        }
        return 0;
    }

    // Таблица лидеров: больше фрагов - выше, при равенстве - меньше смертей.
    public List<Standing> GetStandings()
    {
        var list = new List<Standing>();
        foreach(Entry e in entries){
            list.Add(new Standing{ name = e.name, frags = FragBoard.GetFrags(e.name), deaths = e.deaths, isPlayer = e.isPlayer });
        }
        list.Sort((a, b) => a.frags != b.frags ? b.frags.CompareTo(a.frags) : a.deaths.CompareTo(b.deaths));
        return list;
    }
}
