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
//
// Игрок после гибели возрождается не сам: по истечении respawnDelay ArenaHUD показывает кнопку
// "В БОЙ!" и зовёт RespawnPlayer - возможно, с другой машиной из гаража (Garage). Тогда игрок и
// бот на этой машине меняются ролями, а их счёт (фраги, смерти) - местами: счёт идёт за игроком.
// Уничтожив чужую машину, игрок получает её трофеем в гараж (не больше одного за раунд).
[DefaultExecutionOrder(-1000)]
public class ArenaRound : MonoBehaviour
{
    [Tooltip("Длительность раунда (сек)")]
    public float roundDuration = 180f;
    [Tooltip("Через сколько секунд после уничтожения машина возрождается")]
    public float respawnDelay = 6f;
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
    // Игрок выбрал машину на стартовом экране - раунд начался.
    public static event System.Action<PrometeoCarController> PlayerSelected;
    // Игрок вернулся в бой на другой машине (новая машина игрока) - HUD перестраивается.
    public static event System.Action<PrometeoCarController> PlayerSwitched;
    // Игрок уничтожил машину и получил её трофеем в гараж (имя машины).
    public static event System.Action<string> TrophyEarned;

    public float TimeLeft { get; private set; }
    public bool IsOver { get; private set; }
    public bool Paused { get; private set; }
    public ArenaTraining Training { get; private set; }

    public bool TryStartTraining()
    {
        if(!AwaitingPlayerSelection || !ArenaTraining.Needed) return false;
        Entry player = entries.Find(e => e.name == Garage.FreeCar);
        Entry lada = entries.Find(e => e.name == ArenaTraining.Prize);
        Entry chaser = entries.Find(e => e.name == "SmallCar");
        if(player == null || lada == null || chaser == null) return false;
        foreach(Entry e in entries){
            if(e != player && e != lada && e != chaser) e.car.gameObject.SetActive(false);
        }
        entries.RemoveAll(e => e != player && e != lada && e != chaser);
        Training = player.car.gameObject.AddComponent<ArenaTraining>();
        Training.Prepare(lada.car, chaser.car);
        SelectPlayer(player.car);
        return true;
    }

    // Включая разбитые машины, временно отсутствующие в AllCars.
    public IEnumerable<PrometeoCarController> Participants
    {
        get { foreach(Entry e in entries) yield return e.car; }
    }

    public void SetPaused(bool paused)
    {
        if(Paused == paused || AwaitingPlayerSelection || IsOver || CrazyGamesBridge.AdInProgress) return;
        Paused = paused;
        TouchControls.ResetAll();
        bool frozen = paused || (Training != null && Training.Frozen);
        Time.timeScale = frozen ? 0f : 1f;
        AudioListener.pause = frozen;
        if(paused) CrazyGamesBridge.SetGameplay(false);
    }
    // Раунд ещё не начался: игра на паузе, ArenaHUD показывает выбор машины.
    public bool AwaitingPlayerSelection { get; private set; }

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
        CrazyGamesBridge.Init();
        Garage.ResetRound();
        CarHealth.AnyDied += OnAnyDied;

        // Неактивный контейнер: шаблоны внутри него не просыпаются и не участвуют в игре.
        templateRoot = new GameObject("Respawn Templates");
        templateRoot.SetActive(false);
        templateRoot.transform.SetParent(transform, false);

        foreach(PrometeoCarController car in FindObjectsByType<PrometeoCarController>()){
            // Перевёрнутую машину ставит на колёса CarAutoFlip - добавляем его до снятия шаблона,
            // чтобы он был и у всех возрождённых копий.
            if(car.GetComponent<CarAutoFlip>() == null) car.gameObject.AddComponent<CarAutoFlip>();
            if(car.GetComponent<AfkSelfDestruct>() == null) car.gameObject.AddComponent<AfkSelfDestruct>();
            CarBalance.Apply(car);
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

        PlaceCarsRandomly();
        // Уже здесь, а не в Start: ArenaHUD и ArenaMusic смотрят на флаг в своих Awake/Start.
        AwaitingPlayerSelection = true;
    }

    // Start ArenaRound (порядок -1000) идёт раньше Start всех машин: выключаем ботам ИИ до того, как
    // он успеет запуститься, и отбираем управление у всех - пока игрок выбирает машину, никто не
    // ездит и не стреляет. Роли раздаются в SelectPlayer.
    void Start()
    {
        foreach(Entry e in entries){
            if(e.car == null) continue;
            EnemyCarAI ai = e.car.GetComponent<EnemyCarAI>();
            if(ai != null) ai.enabled = false;
            e.car.isPlayerControlled = false;
        }
        AwaitingPlayerSelection = true;
        Time.timeScale = 0f;
        // Звуки машин (моторы играют с playOnAwake) молчат до старта; музыка - ArenaMusic -
        // помечена ignoreListenerPause и играет и на экране выбора.
        AudioListener.pause = true;
    }

    void OnDestroy()
    {
        CarHealth.AnyDied -= OnAnyDied;
        CrazyGamesBridge.SetGameplay(false);
        if(AwaitingPlayerSelection || Paused){
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
        if(Instance == this) Instance = null;
    }

    // Каждая машина - на свою случайную точку из spawnPoints, носом примерно к центру арены.
    void PlaceCarsRandomly()
    {
        if(spawnPoints.Length == 0) return;

        var points = new List<Vector3>(spawnPoints);
        for(int i = points.Count - 1; i > 0; i--){
            int j = Random.Range(0, i + 1);
            (points[i], points[j]) = (points[j], points[i]);
        }

        for(int i = 0; i < entries.Count; i++){
            Vector3 p = points[i % points.Count];
            Vector3 toCenter = new Vector3(-p.x, 0f, -p.z);
            float yaw = (toCenter.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toCenter).eulerAngles.y : 0f) + Random.Range(-30f, 30f);
            Vector3 position = new Vector3(p.x, 0.5f, p.z);
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);

            Transform t = entries[i].car.transform;
            t.SetPositionAndRotation(position, rotation);
            Rigidbody rb = t.GetComponent<Rigidbody>();
            if(rb != null){
                rb.position = position;
                rb.rotation = rotation;
            }
        }
    }

    // Выбранная машина становится игроком, остальные - ботами. Роль записывается и в шаблон
    // возрождения, чтобы после гибели машина вернулась с той же ролью (её применит CarRole.Awake).
    public void SelectPlayer(PrometeoCarController selected)
    {
        if(!AwaitingPlayerSelection || selected == null) return;

        foreach(Entry e in entries){
            bool player = e.car == selected;
            e.isPlayer = player;
            CarRole templateRole = e.template.GetComponent<CarRole>();
            if(templateRole != null) templateRole.isPlayer = player;
            if(e.car == null) continue;

            CarRole role = e.car.GetComponent<CarRole>();
            if(role != null){
                role.isPlayer = player;
                if(player && e.car.carSpeedText == null){
                    GameObject speedText = GameObject.Find(role.speedTextObjectName);
                    if(speedText != null) e.car.carSpeedText = speedText.GetComponent<UnityEngine.UI.Text>();
                }
            }
            e.car.useUI = player;
            e.car.isPlayerControlled = player;
            // У игрока ИИ так и не запускался; у ботов EnemyCarAI.Start сам снимет isPlayerControlled.
            EnemyCarAI ai = e.car.GetComponent<EnemyCarAI>();
            if(ai != null) ai.enabled = !player && Training == null;
        }

        CameraFollow follow = FindAnyObjectByType<CameraFollow>();
        if(follow != null) follow.Focus(selected);

        AwaitingPlayerSelection = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        PlayerSelected?.Invoke(selected);
    }

    void Update()
    {
        if(IsOver || AwaitingPlayerSelection || Paused) return;
        if(Training != null){
            ArenaTraining.Stage step = Training.Step;
            CrazyGamesBridge.SetGameplay(!Training.Frozen && step != ArenaTraining.Stage.Countdown && step != ArenaTraining.Stage.Complete);
            return;
        }

        TimeLeft -= Time.deltaTime;
        if(TimeLeft <= 0f){
            TimeLeft = 0f;
            EndRound();
            return;
        }

        foreach(Entry e in entries){
            if(e.respawnTimer < 0f){
                if(e.health != null && e.health.isDead){
                    e.respawnTimer = respawnDelay;
                }
                continue;
            }

            e.respawnTimer -= Time.deltaTime;
            if(e.respawnTimer <= 0f){
                // Игрок возвращается в бой сам - кнопкой "В БОЙ!" (RespawnPlayer).
                if(e.isPlayer){
                    e.respawnTimer = 0f;
                    continue;
                }
                Respawn(e);
            }
        }

        // Время аренды машины игрока (Garage) идёт, пока он на ней едет.
        Entry player = PlayerEntry;
        bool playerAlive = player != null && player.health != null && !player.health.isDead;
        if(playerAlive) Garage.Tick(player.name, Time.deltaTime);
        CrazyGamesBridge.SetGameplay(playerAlive);
    }

    Entry PlayerEntry => entries.Find(e => e.isPlayer);

    // Нетронутые копии всех машин арены (шаблоны возрождения) - для гаража: живые экземпляры
    // бывают помяты или разбиты. Компоненты читать можно, сами объекты выключены.
    public List<PrometeoCarController> CarTemplates
    {
        get
        {
            var list = new List<PrometeoCarController>();
            foreach(Entry e in entries){
                PrometeoCarController car = e.template != null ? e.template.GetComponent<PrometeoCarController>() : null;
                if(car != null) list.Add(car);
            }
            return list;
        }
    }

    // Игрок уничтожен и отсчёт возрождения кончился - можно вернуться в бой.
    public bool PlayerCanRespawn
    {
        get
        {
            Entry player = PlayerEntry;
            return player != null && !IsOver && player.health != null && player.health.isDead && player.respawnTimer == 0f;
        }
    }

    // Кнопка "В БОЙ!": игрок возрождается на машине carName (выбор в гараже). Если это другая
    // машина - игрок и бот на ней меняются ролями и счётом, бот возрождается на старой машине
    // игрока, а прежний экземпляр машины carName убирается без засчёта смерти.
    public void RespawnPlayer(string carName)
    {
        if(!PlayerCanRespawn) return;
        Entry player = PlayerEntry;
        Entry target = entries.Find(e => e.name == carName);
        if(target == null || target == player){
            Respawn(player);
            return;
        }

        player.isPlayer = false;
        target.isPlayer = true;
        (player.deaths, target.deaths) = (target.deaths, player.deaths);
        FragBoard.Swap(player.name, target.name);
        target.respawnTimer = -1f;

        switchingPlayer = true;
        Respawn(target);
        Respawn(player);
        switchingPlayer = false;
        PlayerSwitched?.Invoke(target.car);
    }

    bool switchingPlayer;

    // Трофей: игрок уничтожил чужую машину.
    void OnAnyDied(CarHealth victim, CarHealth killer)
    {
        if(IsOver || victim == null) return;
        // Учитываем гибель сразу, даже в последнем физическом кадре матча.
        foreach(Entry e in entries){
            if(e.health == victim){ e.deaths++; break; }
        }
        if(killer == null) return;
        Entry player = PlayerEntry;
        if(player == null || killer != player.health || victim == player.health) return;
        if(Training != null){
            if(victim.name == ArenaTraining.Prize) Training.Complete();
            return;
        }
        if(!Garage.TryAddTrophy(victim.gameObject.name)) return;
        CrazyGamesBridge.HappyTime();
        TrophyEarned?.Invoke(victim.gameObject.name);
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

        // Роль - в шаблон до копирования: CarRole.Awake копии включит/выключит ИИ по ней.
        CarRole templateRole = e.template.GetComponent<CarRole>();
        if(templateRole != null) templateRole.isPlayer = e.isPlayer;
        GameObject spawned = Instantiate(e.template, new Vector3(point.x, 0.5f, point.z), Quaternion.Euler(0f, yaw, 0f));
        spawned.name = e.name;
        e.car = spawned.GetComponent<PrometeoCarController>();
        e.health = spawned.GetComponent<CarHealth>();
        e.health.invulnerableUntil = Time.time + spawnProtection;
        e.car.isPlayerControlled = e.isPlayer;
        e.car.useUI = e.isPlayer;
        if(e.isPlayer && e.car.carSpeedText == null && templateRole != null){
            GameObject speedText = GameObject.Find(templateRole.speedTextObjectName);
            if(speedText != null) e.car.carSpeedText = speedText.GetComponent<UnityEngine.UI.Text>();
        }

        if(e.isPlayer){
            CameraFollow follow = FindAnyObjectByType<CameraFollow>();
            if(follow != null) follow.Focus(e.car);
        }

        // При пересадке игрока (RespawnPlayer) HUD перестраивается целиком по PlayerSwitched.
        if(!switchingPlayer) CarRespawned?.Invoke(oldCar, e.car);
    }

    Vector3 PickSpawnPoint()
    {
        if(spawnPoints.Length == 0) return Vector3.zero;

        int free = 0;
        float safest = -1f;
        Vector3 selected = spawnPoints[0];
        float minSqr = minDistanceToOtherCars * minDistanceToOtherCars;
        foreach(Vector3 p in spawnPoints){
            float nearest = float.PositiveInfinity;
            foreach(PrometeoCarController car in PrometeoCarController.AllCars){
                if(car == null) continue;
                Vector3 d = car.transform.position - p;
                d.y = 0f;
                nearest = Mathf.Min(nearest, d.sqrMagnitude);
            }
            if(nearest >= minSqr){
                if(Random.Range(0, ++free) == 0) selected = p;
            }else if(free == 0 && nearest > safest){
                safest = nearest;
                selected = p;
            }
        }
        return selected;
    }

    // Конец раунда: машины глушатся и тормозят, боты выключаются, возрождений больше нет.
    void EndRound()
    {
        IsOver = true;
        CrazyGamesBridge.SetGameplay(false);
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
        list.Sort((a, b) => {
            if(a.frags != b.frags) return b.frags.CompareTo(a.frags);
            if(a.deaths != b.deaths) return a.deaths.CompareTo(b.deaths);
            // Как в HUD: при полном равенстве игрок первый в группе.
            return b.isPlayer.CompareTo(a.isPlayer);
        });
        return list;
    }
}
