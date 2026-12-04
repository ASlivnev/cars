using UnityEngine;

// Машина, перевернувшаяся на крышу или бок (после трамплина, взрыва бочки или тарана), сама
// ехать уже не может - ни бот, ни игрок. Если машина почти не движется и лежит так дольше
// flipDelay секунд, её аккуратно ставят на колёса на том же месте, сохранив направление.
// ArenaRound добавляет этот компонент всем машинам сам, руками вешать не нужно.
[RequireComponent(typeof(Rigidbody))]
public class CarAutoFlip : MonoBehaviour
{
    [Tooltip("Сколько секунд машина должна пролежать на крыше/боку, прежде чем её перевернёт")]
    public float flipDelay = 2f;
    [Tooltip("Машина считается перевёрнутой, если её 'верх' отклонён от вертикали сильнее этого угла (град.)")]
    public float tiltAngle = 70f;

    Rigidbody rb;
    CarHealth health;
    float tippedTime;

    public bool IsTipped => Vector3.Angle(transform.up, Vector3.up) > tiltAngle;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        health = GetComponent<CarHealth>();
    }

    void FixedUpdate()
    {
        if(health != null && health.isDead) return;

        if(IsTipped && rb.linearVelocity.magnitude < 3f){
            tippedTime += Time.fixedDeltaTime;
            if(tippedTime >= flipDelay){
                Flip();
                tippedTime = 0f;
            }
        }else{
            tippedTime = 0f;
        }
    }

    void Flip()
    {
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if(forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(transform.up, Vector3.up);
        if(forward.sqrMagnitude < 0.01f) forward = Vector3.forward;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.position = transform.position + Vector3.up * 1.5f;
        rb.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
    }
}
