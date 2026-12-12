using UnityEngine;
using UnityEngine.SceneManagement;

// Уровень 0 живёт в отдельном запуске Arena2. Перезагрузка после урока
// возвращает целый город, исходные машины и чистый счёт.
public sealed class ArenaTraining : MonoBehaviour
{
    public enum Stage { Drive, Boost, Mine, Fire, Complete }
    public Stage Step { get; private set; }
    public const string Prize = "LadaCar";
    const string SaveKey = "arena.training.v1";
    const float StartZ = -66f;
    const RigidbodyConstraints Lane = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionX;
    const RigidbodyConstraints Parked = Lane | RigidbodyConstraints.FreezePositionZ;

    public static bool Needed => CrazyGamesBridge.GetString(SaveKey, "") != "done"
        && Garage.StatusOf(Prize) == Garage.Status.Locked;
    static bool launchPrize;

    public static bool TryEnterMatch(ArenaRound round)
    {
        if(!launchPrize) return false;
        launchPrize = false;
        var lada = PrometeoCarController.AllCars.Find(c => c != null && c.name == Prize);
        if(lada == null || !Garage.IsUsable(Prize)) return false;
        round.SelectPlayer(lada);
        return true;
    }

    Rigidbody body;
    CarNitro boost;
    CarMineDropper mines;
    CarMachineGuns guns;
    CarHealth target;
    bool accelerating, leaving;
    float stopAt;

    public void Prepare(PrometeoCarController player, PrometeoCarController lada)
    {
        GameObject.Find("RuinedCity/StreetProps")?.SetActive(false);
        GameObject.Find("RuinedCity/Pickups")?.SetActive(false);
        CameraFollow camera = FindAnyObjectByType<CameraFollow>();
        if(camera != null) camera.offset = new Vector3(0f, 40f, 60f);
        body = Place(player, StartZ, 180f);
        body.constraints = Lane;
        Place(lada, StartZ - 24f, 90f).constraints = Parked;
        player.GetComponent<CarHealth>().invulnerableUntil = float.PositiveInfinity;
        target = lada.GetComponent<CarHealth>();
        target.invulnerableUntil = float.PositiveInfinity;
        target.currentHealth = target.maxHealth = 18f;
        boost = player.GetComponent<CarNitro>();
        mines = player.GetComponent<CarMineDropper>();
        guns = player.GetComponent<CarMachineGuns>();
        boost.enabled = mines.enabled = guns.enabled = false;
        guns.unlimited = true;
        if(player.TryGetComponent(out CarJumpBooster jump)) jump.enabled = false;
        if(lada.TryGetComponent(out CarMachineGuns other)) other.enabled = false;
        TouchControls.ResetAll();
    }

    static Rigidbody Place(PrometeoCarController car, float z, float yaw)
    {
        car.GetComponent<AfkSelfDestruct>().enabled = false;
        var rb = car.GetComponent<Rigidbody>();
        rb.position = new Vector3(0f, 0.5f, z);
        rb.rotation = Quaternion.Euler(0f, yaw, 0f);
        car.transform.SetPositionAndRotation(rb.position, rb.rotation);
        return rb;
    }

    void Park()
    {
        body.linearVelocity = Vector3.zero;
        body.constraints = Parked;
    }

    void FixedUpdate()
    {
        if(Step == Stage.Drive){
            if(body.position.z > StartZ){
                body.position = new Vector3(0f, body.position.y, StartZ);
                body.linearVelocity = Vector3.zero;
            }
            if(body.position.z > StartZ - 3f) return;
            Park();
            boost.enabled = true;
            Step = Stage.Boost;
        }else if(Step == Stage.Boost){
            if(!accelerating){
                if(!boost.IsBoosting && boost.UsesLeft > 0) return;
                accelerating = true;
                body.constraints = Lane;
                stopAt = Time.time + 1.2f;
            }
            if(body.position.z > StartZ - 16f && Time.time < stopAt) return;
            Park();
            TouchControls.ResetAll();
            mines.enabled = true;
            Step = Stage.Mine;
        }else if(Step == Stage.Mine && mines.minesLeft < mines.maxMines){
            target.invulnerableUntil = 0f;
            guns.enabled = true;
            Step = Stage.Fire;
        }
    }

    public void Complete()
    {
        if(Step != Stage.Fire) return;
        Step = Stage.Complete;
        guns.enabled = false;
        Garage.Selected = Prize;
        CrazyGamesBridge.SetString(SaveKey, "done");
        CrazyGamesBridge.SetGameplay(false);
    }

    public void Leave()
    {
        if(leaving) return;
        leaving = true;
        launchPrize = Step == Stage.Complete;
        if(Step != Stage.Complete) CrazyGamesBridge.SetString(SaveKey, "done");
        CrazyGamesBridge.SetGameplay(false);
        TouchControls.ResetAll();
        SceneManager.LoadScene(gameObject.scene.buildIndex);
    }
}
