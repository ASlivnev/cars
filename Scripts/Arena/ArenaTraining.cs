using UnityEngine;
using UnityEngine.SceneManagement;

// Один заезд на свободной улице Arena2. Только учебные экземпляры меняют
// ограничения движения; после урока сцена загружается с обычной физикой.
public sealed class ArenaTraining : MonoBehaviour
{
    public enum Stage { Drive, Chase, Mine, Escape, Boost, Ram, Fire, Complete }
    public Stage Step { get; private set; }
    public const string Prize = "LadaCar";
    const string SaveKey = "arena.training.v5";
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
    float stageTime, impactZ;
    bool leaving;
    public bool Frozen => Step == Stage.Mine;

    public void Prepare(PrometeoCarController opponent, PrometeoCarController chaser)
    {
        GameObject.Find("RuinedCity/StreetProps")?.SetActive(false);
        GameObject.Find("RuinedCity/Plaza")?.SetActive(false);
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
        if(TryGetComponent(out CarJumpBooster jump)) jump.enabled = false;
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
        if(!Frozen || ArenaRound.Instance.Paused || leaving) return;
        if(!Input.GetKeyDown(mines.dropKey) && !TouchControls.Consume(TouchControls.Tap.Mines)) return;
        int before = mines.minesLeft;
        mines.TryDropMine();
        if(mines.minesLeft >= before) return;
        Enter(Stage.Escape);
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    void FixedUpdate()
    {
        stageTime += Time.fixedDeltaTime;
        switch(Step){
            case Stage.Drive:
                DriveCourse();
                break;
            case Stage.Chase:
                Cruise(body, 6f);
                Cruise(pursuer, 12f);
                if(pursuer.position.z - body.position.z <= 12f){
                    mines.enabled = true;
                    Enter(Stage.Mine);
                    Time.timeScale = 0f;
                    AudioListener.pause = true;
                    CrazyGamesBridge.SetGameplay(false);
                }
                break;
            case Stage.Escape:
                Cruise(body, 4f);
                if(rival.isDead){
                    if(stageTime >= 2.8f) RevealPrize();
                    break;
                }
                Cruise(pursuer, stageTime < 1.3f ? 4f : 10f);
                // Если физика пропустила контакт, повторяем погоню с новым зарядом.
                if(stageTime > 3f) StartChase();
                break;
            case Stage.Boost:
                if(!boost.IsBoosting) break;
                body.constraints = Lane;
                Enter(Stage.Ram);
                break;
            case Stage.Ram:
                if(stageTime > 2f) RevealPrize();
                break;
            case Stage.Fire:
                // После тарана кузов отлетает на несколько метров и останавливается.
                if(lada.position.z <= impactZ - 4f || stageTime > 0.65f) Stop(lada);
                else Cruise(lada, 8f);
                if(!guns.enabled && stageTime > 0.65f){
                    target.invulnerableUntil = 0f;
                    guns.enabled = true;
                }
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
                StartChase();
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
        forwardSpeed = Mathf.MoveTowards(forwardSpeed, gas ? 10.4f : 0f, 13f * dt);
        sideSpeed = Mathf.MoveTowards(sideSpeed, steering * 6.8f, 36f * dt);
        float vx = Mathf.Clamp(sideSpeed, (-5.4f - pos.x) / dt, (5.4f - pos.x) / dt);
        float speed = Mathf.Min(forwardSpeed, Mathf.Max(0f, ahead * 4f));
        body.linearVelocity = new Vector3(vx, body.linearVelocity.y, -speed);
        body.MoveRotation(Quaternion.Euler(0f, 180f - vx * 4.3f, 0f));
    }

    void StartChase()
    {
        body.constraints = Lane;
        body.rotation = Quaternion.Euler(0f, 180f, 0f);
        Place(pursuer, body.position.z + 20f, 180f, body.position.x);
        pursuer.constraints = Lane;
        mines.AddMines(1, 1);
        mines.enabled = false;
        Enter(Stage.Chase);
    }

    void RevealPrize()
    {
        Stop(body);
        Place(lada, body.position.z - 13f, 90f, body.position.x);
        lada.constraints = Parked;
        boost.enabled = true;
        boost.AddUses(1, 1);
        Enter(Stage.Boost);
    }

    void OnCollisionEnter(Collision collision)
    {
        if(Step != Stage.Ram || collision.rigidbody != lada) return;
        Stop(body);
        impactZ = lada.position.z;
        lada.constraints = Lane;
        // Удар оставляет запас прочности для последнего задания при любой скорости.
        target.currentHealth = Mathf.Min(16f, target.maxHealth * 0.2f);
        Enter(Stage.Fire);
    }

    public void Complete()
    {
        if(Step != Stage.Fire) return;
        Enter(Stage.Complete);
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
