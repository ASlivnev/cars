using UnityEngine;
using UnityEngine.SceneManagement;

// Один заезд на свободной улице Arena2. Только учебные экземпляры меняют
// ограничения движения; после урока сцена загружается с обычной физикой.
public sealed class ArenaTraining : MonoBehaviour
{
    public enum Stage { Countdown, Drive, Approach, Leap, Flight, Chase, Mine, Escape, Target, Boost, Ram, Smashed, Fire, Complete }
    public Stage Step { get; private set; }
    public float StageTime => stageTime;
    public const string Prize = "LadaCar";
    public const string SaveKey = "arena.training.v7";
    public const float CountdownSeconds = 2.4f;
    const float StartZ = 120f;
    const float PointSpacing = 34f;
    // Сначала влево, затем вправо. Оба поворота за две точки.
    static readonly float[] route = { 3f, -3f };
    public int Collected { get; private set; }
    public int PointCount => route.Length;
    public Vector3 Point(int index) => new Vector3(route[index], 0.14f, StartZ - 12f - PointSpacing * index);
    public int TurnHint { get; private set; }
    float forwardSpeed, sideSpeed;
    AudioSource chime;
    const RigidbodyConstraints Lane = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionX;
    const RigidbodyConstraints Parked = Lane | RigidbodyConstraints.FreezePositionZ;
    public static bool Needed => CrazyGamesBridge.GetString(SaveKey, "") != "done";
    public static bool ShowPrize { get; private set; }
    public static void ClearPrize() => ShowPrize = false;

    Rigidbody body, pursuer, lada;
    CarNitro boost;
    CarMineDropper mines;
    CarMachineGuns guns;
    CarHealth target, rival, driver;
    CarJumpBooster jump;
    float stageTime, barrierZ;
    bool leaving;
    Transform barrierSource, barrelSource;
    readonly System.Collections.Generic.List<DestructibleProp> barriers = new System.Collections.Generic.List<DestructibleProp>();
    readonly System.Collections.Generic.List<DestructibleProp> barrels = new System.Collections.Generic.List<DestructibleProp>();
    // В этих шагах время стоит, пока игрок не нажмёт нужную кнопку.
    public bool Frozen => Step == Stage.Mine || Step == Stage.Leap || Step == Stage.Boost;
    public int BarrelsLeft => barrels.FindAll(b => b != null && !b.IsBroken).Count;
    public int BarrelCount => barrels.Count;

    // Яркий момент: HUD показывает крупную надпись по ключу локализации.
    public string Cheer { get; private set; }
    public int CheerCount { get; private set; }
    public float CheerAt { get; private set; } = -10f;

    public void Prepare(PrometeoCarController opponent, PrometeoCarController chaser)
    {
        GameObject props = GameObject.Find("RuinedCity/StreetProps");
        if(props != null){
            foreach(Transform prop in props.GetComponentsInChildren<Transform>(true)){
                if(prop.name == "OilBarrels" && prop.GetComponent<DestructibleProp>() != null){ barrelSource = prop; break; }
            }
            props.SetActive(false);
        }
        GameObject plaza = GameObject.Find("RuinedCity/Plaza");
        if(plaza != null){
            foreach(Transform prop in plaza.transform){
                if(prop.name == "ConcreteBarrier"){ barrierSource = prop; break; }
            }
            plaza.SetActive(false);
        }
        var pickup = ArenaPickup.Available.Find(p => p != null && p.pickupSound != null);
        if(pickup != null){
            chime = gameObject.AddComponent<AudioSource>();
            chime.clip = pickup.pickupSound;
            chime.volume = 0.55f;
        }
        GameObject.Find("RuinedCity/Pickups")?.SetActive(false);
        CameraFollow camera = FindAnyObjectByType<CameraFollow>();
        if(camera != null) camera.offset = new Vector3(0f, 40f, 60f);
        body = GetComponent<Rigidbody>();
        driver = GetComponent<CarHealth>();
        driver.invulnerableUntil = float.PositiveInfinity;
        Place(body, StartZ, 180f);
        body.constraints = RigidbodyConstraints.FreezeRotation;
        lada = opponent.GetComponent<Rigidbody>();
        target = opponent.GetComponent<CarHealth>();
        target.invulnerableUntil = float.PositiveInfinity;
        pursuer = chaser.GetComponent<Rigidbody>();
        rival = chaser.GetComponent<CarHealth>();
        rival.currentHealth = rival.maxHealth * 0.12f;
        foreach(var car in new[]{opponent, chaser}){
            if(car.TryGetComponent(out CarMachineGuns other)) other.enabled = false;
            car.gameObject.SetActive(false);
        }
        boost = GetComponent<CarNitro>();
        mines = GetComponent<CarMineDropper>();
        guns = GetComponent<CarMachineGuns>();
        boost.enabled = mines.enabled = guns.enabled = false;
        guns.unlimited = true;
        jump = GetComponent<CarJumpBooster>();
        if(jump != null) jump.enabled = false;
        body.constraints = Parked;
        CrazyGamesBridge.SetGameplay(false);
        TouchControls.ResetAll();
    }

    static void Place(Rigidbody car, float z, float yaw, float x = 0f)
    {
        car.GetComponent<AfkSelfDestruct>().enabled = false;
        car.gameObject.SetActive(true);
        car.linearVelocity = car.angularVelocity = Vector3.zero;
        car.position = new Vector3(x, 0.5f, z);
        car.rotation = Quaternion.Euler(0f, yaw, 0f);
        car.transform.SetPositionAndRotation(car.position, car.rotation);
        car.interpolation = RigidbodyInterpolation.Interpolate;
    }

    void Enter(Stage stage)
    {
        Step = stage;
        stageTime = 0f;
    }

    void Celebrate(string key, int count = 0)
    {
        Cheer = key;
        CheerCount = count;
        CheerAt = Time.unscaledTime;
    }

    static void Stop(Rigidbody car)
    {
        car.linearVelocity = Vector3.zero;
        car.constraints = Parked;
    }

    static void Cruise(Rigidbody car, float speed)
    {
        car.linearVelocity = new Vector3(0f, car.linearVelocity.y, -speed);
    }

    // В учебной паузе обычный ввод машин выключен. Принимаем только нужное
    // действие, в том числе с сенсорной кнопки, и продолжаем тот же заезд.
    void Update()
    {
        if(leaving || ArenaRound.Instance.Paused) return;
        if(Step == Stage.Leap){
            if(!Input.GetKeyDown(jump.activateKey) && !TouchControls.Consume(TouchControls.Tap.Jump)) return;
            Resume();
            jump.TryJump();
            Enter(Stage.Flight);
            Celebrate("training.cheer_jump");
            return;
        }
        if(Step == Stage.Boost){
            if(!Input.GetKeyDown(boost.activateKey) && !TouchControls.Consume(TouchControls.Tap.Nitro)) return;
            Resume();
            boost.TryActivate();
            Enter(Stage.Ram);
            return;
        }
        if(Step != Stage.Mine) return;
        if(!Input.GetKeyDown(mines.dropKey) && !TouchControls.Consume(TouchControls.Tap.Mines)) return;
        int before = mines.minesLeft;
        mines.TryDropMine();
        if(mines.minesLeft >= before) return;
        Enter(Stage.Escape);
        Resume();
    }

    void Freeze(Stage stage)
    {
        Enter(stage);
        Time.timeScale = 0f;
        AudioListener.pause = true;
        CrazyGamesBridge.SetGameplay(false);
    }

    void Resume()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        CrazyGamesBridge.SetGameplay(true);
    }

    void FixedUpdate()
    {
        stageTime += Time.fixedDeltaTime;
        switch(Step){
            case Stage.Countdown:
                if(stageTime < CountdownSeconds) break;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                CrazyGamesBridge.SetGameplay(true);
                Celebrate("training.go");
                Enter(Stage.Drive);
                break;
            case Stage.Drive:
                DriveCourse();
                break;
            case Stage.Approach:
                Cruise(body, 12f);
                // Время замирает на ходу: после прыжка машина летит с той же скоростью.
                if(body.position.z - barrierZ <= 8.5f) Freeze(Stage.Leap);
                break;
            case Stage.Flight:
                Cruise(body, 12f);
                // Приземлились за баррикадой - начинается погоня.
                if(body.position.z < barrierZ - 6f && stageTime > 0.6f && body.linearVelocity.y <= 0.1f && body.position.y < 1.2f){
                    CameraFollow.Shake(0.45f);
                    StartChase();
                }else if(stageTime > 4f) StartChase();
                break;
            case Stage.Chase:
                Cruise(body, 9f);
                Cruise(pursuer, 17f);
                SmashBarricade();
                if(pursuer.position.z - body.position.z <= 12f){
                    mines.enabled = true;
                    Freeze(Stage.Mine);
                }
                break;
            case Stage.Escape:
                Cruise(body, 8f);
                if(rival.isDead){
                    if(Cheer != "training.cheer_mine") Celebrate("training.cheer_mine");
                    if(stageTime >= 1.4f) StartTarget();
                    break;
                }
                Cruise(pursuer, 12f);
                // Если физика пропустила контакт, повторяем погоню с новым зарядом.
                if(stageTime > 2.5f) StartChase();
                break;
            case Stage.Target:
                Cruise(body, 10f);
                if(body.position.z - lada.position.z <= 16f) Freeze(Stage.Boost);
                break;
            case Stage.Ram:
                Cruise(body, 26f);
                if(body.position.z - lada.position.z < 3.2f || stageTime > 1.5f) SmashLada();
                break;
            case Stage.Smashed:
                Cruise(body, 9f);
                if(stageTime > 0.9f) StartBarrels();
                break;
            case Stage.Fire:
                Cruise(body, 6f);
                int left = BarrelsLeft;
                if(left < shownBarrels){
                    // Взрыв ломает соседние кучи в том же кадре - цепная реакция.
                    int chain = shownBarrels - left;
                    shownBarrels = left;
                    if(chain >= 2) Celebrate("training.cheer_combo", chain);
                    else Celebrate(left == 0 ? "training.cheer_barrels" : "training.cheer_barrel");
                    if(left == 0) barrelsDoneAt = stageTime;
                }
                if((left == 0 && stageTime - barrelsDoneAt > 0.8f) || stageTime > 14f) Complete();
                break;
        }
    }

    // Игрок выбирает траекторию. Если проехал мимо, притормаживаем в створе:
    // достаточно подрулить к пропущенному кольцу, не нужно сдавать назад.
    void DriveCourse()
    {
        float dt = Time.fixedDeltaTime;
        Vector3 pos = body.position;
        Vector3 point = Point(Collected);
        float dx = point.x - pos.x;
        float ahead = pos.z - point.z;
        if(ahead <= 1.2f && Mathf.Abs(dx) <= 1.8f){
            Collected++;
            if(chime != null){
                chime.pitch = 0.95f + 0.035f * Collected;
                chime.Play();
            }
            if(Collected == PointCount){
                StartJump();
                return;
            }
            point = Point(Collected);
            dx = point.x - pos.x;
            ahead = pos.z - point.z;
        }
        // Камера урока смотрит вдоль пути: джойстик вправо - вправо по ходу машины.
        Vector2 stick = TouchControls.Stick;
        bool gas = Input.GetKey(KeyCode.UpArrow) || TouchControls.Gas || TouchControls.StickActive;
        bool left = Input.GetKey(KeyCode.LeftArrow) || TouchControls.Left || stick.x < -0.35f;
        bool right = Input.GetKey(KeyCode.RightArrow) || TouchControls.Right || stick.x > 0.35f;
        float steering = (gas || forwardSpeed > 0.5f) ? (left ? 1f : 0f) - (right ? 1f : 0f) : 0f;
        TurnHint = Mathf.Abs(dx) < 1.25f ? 0 : dx > 0f ? 1 : -1;
        forwardSpeed = Mathf.MoveTowards(forwardSpeed, gas ? 13f : 0f, 16f * dt);
        sideSpeed = Mathf.MoveTowards(sideSpeed, steering * 6.8f, 36f * dt);
        float vx = Mathf.Clamp(sideSpeed, (-5.4f - pos.x) / dt, (5.4f - pos.x) / dt);
        float speed = Mathf.Min(forwardSpeed, Mathf.Max(0f, ahead * 4f));
        body.linearVelocity = new Vector3(vx, body.linearVelocity.y, -speed);
        body.MoveRotation(Quaternion.Euler(0f, 180f - vx * 4.3f, 0f));
    }

    // Баррикада поперёк улицы. Только картинка: перелёт гарантирован, игра ждёт прыжка.
    void StartJump()
    {
        if(jump == null || barrierSource == null){
            StartChase();
            return;
        }
        body.constraints = Lane;
        body.rotation = Quaternion.Euler(0f, 180f, 0f);
        barrierZ = body.position.z - 24f;
        for(int i = -1; i <= 1; i++){
            Transform block = Instantiate(barrierSource, new Vector3(i * 3.3f, 0f, barrierZ), Quaternion.identity);
            block.gameObject.SetActive(true);
            foreach(Behaviour part in block.GetComponentsInChildren<Behaviour>()) part.enabled = false;
            if(block.TryGetComponent(out DestructibleProp prop)) barriers.Add(prop);
            foreach(Collider part in block.GetComponentsInChildren<Collider>()) part.enabled = false;
            foreach(Rigidbody part in block.GetComponentsInChildren<Rigidbody>()) part.isKinematic = true;
            Bounds bounds = new Bounds(block.position, Vector3.zero);
            foreach(Renderer part in block.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(part.bounds);
            if(bounds.size.z > bounds.size.x) block.rotation = Quaternion.Euler(0f, 90f, 0f);
        }
        jump.AddUses(1, 1);
        Enter(Stage.Approach);
    }

    void StartChase()
    {
        body.constraints = Lane;
        body.rotation = Quaternion.Euler(0f, 180f, 0f);
        Place(pursuer, body.position.z + 20f, 180f, body.position.x);
        pursuer.constraints = Lane;
        mines.AddMines(1, 1);
        mines.enabled = false;
        if(Step != Stage.Escape) Celebrate("training.cheer_chase");
        Enter(Stage.Chase);
    }

    // Преследователь проламывает баррикаду: блоки разлетаются обломками.
    void SmashBarricade()
    {
        if(barriers.Count == 0 || pursuer.position.z - barrierZ > 2.5f) return;
        foreach(DestructibleProp block in barriers){
            if(block != null) block.TakeDamage(block.health + 1f, rival);
        }
        barriers.Clear();
    }

    // «Жигули» стоят поперёк дороги впереди. Стоп-кадр - нитро - таран.
    void StartTarget()
    {
        // Взрыв мины может забросить обломки преследователя вперёд - на пути тарана.
        if(rival.isDead) pursuer.gameObject.SetActive(false);
        SmashBarricade();
        body.constraints = Lane;
        Place(lada, body.position.z - 34f, 90f, body.position.x);
        lada.constraints = Parked;
        boost.enabled = true;
        boost.AddUses(1, 1);
        Enter(Stage.Target);
    }

    void OnCollisionEnter(Collision collision)
    {
        if(Step == Stage.Ram && collision.rigidbody == lada) SmashLada();
    }

    // Таран на нитро разносит «Жигули» в хлам и отбрасывает с дороги.
    void SmashLada()
    {
        if(Step != Stage.Ram) return;
        Enter(Stage.Smashed);
        Celebrate("training.cheer_ram");
        CameraFollow.Shake(1f);
        lada.constraints = RigidbodyConstraints.None;
        target.invulnerableUntil = 0f;
        target.TakeDamage(target.currentHealth + 1f, driver);
        float side = body.position.x > 0f ? -1f : 1f;
        lada.linearVelocity = new Vector3(side * 11f, 10f, -14f);
        lada.angularVelocity = new Vector3(6f, 3f, side * 9f);
    }

    int shownBarrels;
    float barrelsDoneAt;

    // Три кучи бочек на дороге - расстрелять из пулемёта. Взрываются, наехать тоже можно.
    void StartBarrels()
    {
        guns.enabled = true;
        if(barrelSource != null){
            // Одна куча, потом плотная группа из трёх: попадание в первую взрывает остальные.
            float[] ahead = { 18f, 32f, 35f, 38f };
            float[] side = { 0f, 0f, 1.6f, -1.6f };
            for(int i = 0; i < ahead.Length; i++){
                Transform pile = Instantiate(barrelSource, new Vector3(body.position.x + side[i], 0f, body.position.z - ahead[i]), Quaternion.Euler(0f, 90f * i, 0f));
                pile.gameObject.SetActive(true);
                if(pile.TryGetComponent(out DestructibleProp prop)) barrels.Add(prop);
            }
        }
        shownBarrels = barrels.Count;
        Enter(Stage.Fire);
    }

    public void Complete()
    {
        if(Step != Stage.Fire) return;
        Enter(Stage.Complete);
        Stop(body);
        Celebrate("training.cheer_trophy");
        guns.enabled = false;
        Garage.TryAddTrophy(Prize);
        CrazyGamesBridge.SetString(SaveKey, "done");
        CrazyGamesBridge.SetGameplay(false);
        CrazyGamesBridge.HappyTime();
    }

    public void Leave()
    {
        if(leaving) return;
        leaving = true;
        ShowPrize = Step == Stage.Complete;
        if(!ShowPrize) CrazyGamesBridge.SetString(SaveKey, "done");
        Time.timeScale = 1f;
        AudioListener.pause = false;
        CrazyGamesBridge.SetGameplay(false);
        TouchControls.ResetAll();
        SceneManager.LoadScene(gameObject.scene.buildIndex);
    }
}
