using UnityEngine;

// Бездействие timeout секунд - машина самоуничтожается (фраг никому не засчитывается).
// Игрок бездействует, если не трогает управление (клавиатура, мышь, экран) и колёса машины не
// поворачиваются и не крутятся от газа (PrometeoCarController.HasDriverInput). Бот - если стоит на
// месте: застрял и не может выбраться. Пока раунд не идёт (выбор машины, конец), таймер стоит.
// ArenaRound добавляет компонент всем машинам; ArenaHUD по IdleTime предупреждает игрока.
public class AfkSelfDestruct : MonoBehaviour
{
    public float timeout = 10f;
    [Tooltip("Бот медленнее этого (м/с) считается стоящим")]
    public float minBotSpeed = 1.5f;

    public float IdleTime { get; private set; }
    public float TimeLeft => Mathf.Max(0f, timeout - IdleTime);

    PrometeoCarController car;
    CarHealth health;
    Rigidbody rb;

    void Awake()
    {
        car = GetComponent<PrometeoCarController>();
        health = GetComponent<CarHealth>();
        rb = GetComponent<Rigidbody>();
    }

    void Update()
    {
        ArenaRound round = ArenaRound.Instance;
        bool active = car != null && car.enabled && health != null && !health.isDead
            && (round == null || (!round.IsOver && !round.AwaitingPlayerSelection));
        if(!active){
            IdleTime = 0f;
            return;
        }

        if(car.isPlayerControlled ? PlayerActive() : BotMoving()) IdleTime = 0f;
        else IdleTime += Time.deltaTime;

        if(IdleTime >= timeout){
            IdleTime = 0f;
            health.SelfDestruct();
        }
    }

    Vector3 lastMouse;

    bool PlayerActive()
    {
        bool mouseMoved = Input.mousePosition != lastMouse;
        lastMouse = Input.mousePosition;
        return car.HasDriverInput || Input.anyKey || Input.touchCount > 0 || mouseMoved
            || TouchControls.Gas || TouchControls.Reverse || TouchControls.Left || TouchControls.Right
            || TouchControls.Handbrake || TouchControls.Fire || TouchControls.FireLeft || TouchControls.FireRight || TouchControls.StickActive;
    }

    bool BotMoving()
    {
        if(rb == null) return true;
        Vector3 v = rb.linearVelocity;
        v.y = 0f;
        return v.magnitude > minBotSpeed;
    }
}
