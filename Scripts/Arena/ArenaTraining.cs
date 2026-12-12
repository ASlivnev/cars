using UnityEngine;
using UnityEngine.SceneManagement;

// Один заезд на свободной улице Arena2. Только учебные экземпляры меняют
// ограничения движения; после урока сцена загружается с обычной физикой.
public sealed class ArenaTraining : MonoBehaviour
{
    public enum Stage { Drive, Left, Right, Chase, Mine, Escape, Boost, Ram, Fire, Complete }
    public Stage Step { get; private set; }
    public const string Prize = "LadaCar";
    const string SaveKey = "arena.training.v2";
    const float StartZ = -66f;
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
    float stageTime, turnProgress, impactZ;
    bool leaving;
    public bool Frozen => Step == Stage.Mine;

    public void Prepare(PrometeoCarController opponent, PrometeoCarController chaser)
    {
        GameObject.Find("RuinedCity/StreetProps")?.SetActive(false);
        GameObject.Find("RuinedCity/Pickups")?.SetActive(false);
        CameraFollow camera = FindAnyObjectByType<CameraFollow>();
        if(camera != null) camera.offset = new Vector3(0f, 40f, 60f);
        body = GetComponent<Rigidbody>();
        driver = GetComponent<CarHealth>();
        driver.invulnerableUntil = float.PositiveInfinity;
        Place(body, StartZ, 180f);
        body.constraints = Lane;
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

    static void Place(Rigidbody car, float z, float yaw)
    {
        car.GetComponent<AfkSelfDestruct>().enabled = false;
        car.gameObject.SetActive(true);
        car.linearVelocity = car.angularVelocity = Vector3.zero;
        car.position = new Vector3(0f, 0.5f, z);
        car.rotation = Quaternion.Euler(0f, yaw, 0f);
        car.transform.SetPositionAndRotation(car.position, car.rotation);
        car.interpolation = RigidbodyInterpolation.Interpolate;
    }

    void Enter(Stage stage)
    {
        Step = stage;
        stageTime = 0f;
        turnProgress = 0f;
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
                if(body.position.z > StartZ){
                    body.position = new Vector3(0f, body.position.y, StartZ);
                    body.linearVelocity = Vector3.zero;
                }
                if(body.position.z <= StartZ - 6f){
                    body.constraints = RigidbodyConstraints.FreezeRotation;
                    Enter(Stage.Left);
                }
                break;
            case Stage.Left:
            case Stage.Right:
                Turn();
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

    // Две дуги на дороге. Газ поддерживается автоматически, но без руля
    // игрока дуга не проходится. При отпускании можно спокойно прочитать подсказку.
    void Turn()
    {
        bool left = Step == Stage.Left;
        bool steering = left ? Input.GetKey(KeyCode.LeftArrow) || TouchControls.Left
                             : Input.GetKey(KeyCode.RightArrow) || TouchControls.Right;
        if(steering) turnProgress = Mathf.Min(1f, turnProgress + Time.fixedDeltaTime / 1.1f);
        float t = turnProgress;
        float x = Mathf.SmoothStep(0f, 3.2f, left ? t : 1f - t);
        float z = StartZ - 6f - (left ? 0f : 7f) - 7f * t;
        Vector3 v = body.linearVelocity;
        v.x = (x - body.position.x) / Time.fixedDeltaTime;
        v.z = (z - body.position.z) / Time.fixedDeltaTime;
        body.linearVelocity = Vector3.ClampMagnitude(v, 11f);
        body.MoveRotation(Quaternion.Euler(0f, 180f + (left ? -32f : 32f) * Mathf.Sin(t * Mathf.PI), 0f));
        if(t < 1f) return;
        if(left) Enter(Stage.Right);
        else StartChase();
    }

    void StartChase()
    {
        body.constraints = Lane;
        body.rotation = Quaternion.Euler(0f, 180f, 0f);
        Place(pursuer, body.position.z + 20f, 180f);
        pursuer.constraints = Lane;
        mines.AddMines(1, 1);
        mines.enabled = false;
        Enter(Stage.Chase);
    }

    void RevealPrize()
    {
        Stop(body);
        Place(lada, body.position.z - 13f, 90f);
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
