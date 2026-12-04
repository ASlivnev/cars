using UnityEngine;

// Повесить на машину игрока (тот же объект, где PrometeoCarController). По нажатию activateKey
// подбрасывает машину вертикально вверх - манёвр уклонения, чтобы перепрыгнуть/избежать
// столкновения с соперником.
[RequireComponent(typeof(PrometeoCarController))]
[RequireComponent(typeof(Rigidbody))]
public class CarJumpBooster : MonoBehaviour
{
    [Tooltip("Клавиша активации прыжка")]
    public KeyCode activateKey = KeyCode.R;
    [Tooltip("На сколько высот собственного корпуса подпрыгивает машина")]
    public float jumpHeightInBodies = 4f;
    [Tooltip("Высота корпуса машины (метры) - используется для расчёта высоты прыжка (jumpHeightInBodies * bodyHeight). Если 0 - определяется автоматически в Awake() по размеру самого крупного меша машины, т.к. разные машины (Truck/F1/Lada/SportCar) сильно отличаются по размеру")]
    public float bodyHeight = 0f;
    [Tooltip("Сколько раз за игру можно прыгнуть (0 - нельзя прыгать вообще)")]
    public int maxUses = 2;
    [Tooltip("Прыжки без ограничения (суперспособность LowRider, см. CarBalance) - нужно только стоять на земле")]
    public bool unlimited = false;
    [Tooltip("AudioSource со звуком прыжка - с уже назначенным в инспекторе AudioClip, как и остальные звуки в проекте (nitroSound у CarNitro, fireSound у CarMachineGuns и т.д.)")]
    [SerializeField] AudioSource jumpSound;

    PrometeoCarController car;
    Rigidbody rb;
    int usesLeft;

    void Awake()
    {
        car = GetComponent<PrometeoCarController>();
        rb = GetComponent<Rigidbody>();
        usesLeft = maxUses;

        if(bodyHeight <= 0f){
            bodyHeight = DetectBodyHeight();
        }
    }

    // Ищем среди всех Renderer машины самый крупный по bounds (та же эвристика "кузов - самый
    // крупный меш на машине", что и в CarDeformation.FindLikelyBodyMeshFilter) и берём высоту
    // его bounds - без этого пришлось бы вручную подбирать bodyHeight на каждом из 4 префабов.
    float DetectBodyHeight()
    {
        float bestSize = -1f;
        float height = 1.5f; // разумное значение по умолчанию, если Renderer вообще не нашёлся

        foreach(Renderer candidate in GetComponentsInChildren<Renderer>()){
            float size = candidate.bounds.size.sqrMagnitude;
            if(size > bestSize){
                bestSize = size;
                height = candidate.bounds.size.y;
            }
        }

        return height;
    }

    void Update()
    {
        // Input.GetKey* - это глобальный опрос клавиатуры, не привязанный к конкретному объекту.
        // Этот же компонент может быть включён и у противников (см. CarRole) - без проверки
        // isPlayerControlled нажатие R игроком одновременно подбрасывало бы все машины сразу.
        if(car.isPlayerControlled && (Input.GetKeyDown(activateKey) || TouchControls.Consume(TouchControls.Tap.Jump))){
            TryJump();
        }
    }

    public int UsesLeft => unlimited ? 99 : usesLeft;

    // Пополнение зарядов (бонус на карте), не больше max. Выключенный через CarRole прыжок бонус
    // включает. false - уже полный запас, бонус не нужен.
    public bool AddUses(int amount, int max)
    {
        if(unlimited && enabled) return false; // и так бесконечно - бонус не тратим
        int current = enabled ? usesLeft : 0;
        if(current >= max) return false;
        usesLeft = Mathf.Min(current + amount, max);
        enabled = true;
        return true;
    }

    // Публичный прыжок - на случай, если позже понадобится вызывать его из EnemyCarAI, как и
    // TryFire()/TryActivate()/TryDropMine() у остального вооружения.
    public void TryJump()
    {
        // enabled - на случай, если этот компонент выключен через CarRole (опциональное
        // "вооружение"). Вызов публичного метода не блокируется выключенным компонентом сам по
        // себе (это влияет только на автоматические Update/FixedUpdate), поэтому проверяем сами.
        if(!enabled || !car.enabled || (!unlimited && usesLeft <= 0)) return;
        if(JammerAura.IsJammed(this)) return;   // поле помех глушилки
        if(!IsGrounded()) return;

        if(!unlimited) usesLeft--;

        // v = sqrt(2 * g * h) - классическая формула скорости, нужной для подъёма на высоту h
        // под гравитацией. ForceMode.VelocityChange не зависит от массы машины, поэтому не нужно
        // подбирать число под лёгкий F1 или тяжёлый грузовик отдельно - только jumpHeightInBodies.
        float targetHeight = bodyHeight * jumpHeightInBodies;
        float gravity = Mathf.Abs(Physics.gravity.y);
        float jumpSpeed = Mathf.Sqrt(2f * gravity * targetHeight);

        rb.AddForce(Vector3.up * jumpSpeed, ForceMode.VelocityChange);

        if(jumpSound != null){
            // Свой прыжок слышно всегда (2D), чужие - только рядом (3D), иначе пружины ботов со всей
            // карты звучали бы как свои. Высота чуть плавает - "бвоинг" не надоедает.
            jumpSound.spatialBlend = car.isPlayerControlled ? 0f : 1f;
            jumpSound.rolloffMode = AudioRolloffMode.Linear;
            jumpSound.minDistance = 8f;
            jumpSound.maxDistance = 70f;
            jumpSound.volume = 1f;
            jumpSound.priority = 16;
            jumpSound.pitch = Random.Range(0.92f, 1.12f);
            jumpSound.Play();
        }
    }

    // Прыгать можно только "с земли" - хотя бы одно колесо касается поверхности. Иначе машина
    // могла бы прыгнуть повторно прямо в воздухе, пока не кончились заряды.
    bool IsGrounded()
    {
        return car.frontLeftCollider.isGrounded || car.frontRightCollider.isGrounded
            || car.rearLeftCollider.isGrounded || car.rearRightCollider.isGrounded;
    }
}
