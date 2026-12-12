using UnityEngine;

// Повесить на машину игрока (тот же объект, где PrometeoCarController). Два пулемёта на
// передней части машины стреляют одновременно по удержанию fireKey. Каждая попавшая пуля
// отнимает 1hp у CarHealth цели (кроме самой машины-стрелка).
[RequireComponent(typeof(PrometeoCarController))]
public class CarMachineGuns : MonoBehaviour
{
    [Tooltip("Клавиша/кнопка стрельбы - можно удерживать, огонь идёт очередью по скорострельности. По умолчанию слева на клавиатуре (не мышь и не ПКМ), т.к. руль и газ висят на стрелочках справа - одной и той же рукой одновременно рулить и стрелять мышью не получится")]
    public KeyCode fireKey = KeyCode.LeftControl;

    [Tooltip("Точка левого пулемёта на передней части машины (пустой дочерний объект на капоте)")]
    public Transform leftGunPoint;
    [Tooltip("Точка правого пулемёта на передней части машины")]
    public Transform rightGunPoint;

    [Header("Настройки стрельбы")]
    [Tooltip("Общее количество патронов на оба пулемёта")]
    public int maxAmmo = 200;
    [Tooltip("Скорострельность - сколько раз в секунду стреляют оба пулемёта одновременно")]
    public float shotsPerSecond = 8f;
    [Tooltip("Длина полёта пули (метры) - после этого расстояния пуля исчезает, даже если ни во что не попала")]
    public float bulletRange = 60f;
    [Tooltip("Скорость полёта пули (м/с)")]
    public float bulletSpeed = 120f;

    [Tooltip("Префаб пули (визуальная модель). Если не назначен, используется простая капсула-заглушка")]
    [SerializeField] GameObject bulletPrefab;
    [Tooltip("AudioSource со звуком выстрела - с назначенным в инспекторе AudioClip, как carEngineSound/tireScreechSound в PrometeoCarController. Проигрывается через PlayOneShot на каждый залп, а не Play() - иначе на высокой скорострельности каждый следующий выстрел обрывал бы звук предыдущего")]
    [SerializeField] AudioSource fireSound;

    const int damagePerBullet = 1;

    public int ammoLeft;
    [Tooltip("Патроны не кончаются (броневик, см. CarBalance)")]
    public bool unlimited = false;

    [Header("Бортовой залп (фрегат)")]
    [Tooltip("Пулемёты смотрят в борта: левый стреляет влево по fireLeftKey, правый вправо по fireRightKey, каждый сам по себе. fireKey не действует")]
    public bool broadside = false;
    public KeyCode fireLeftKey = KeyCode.Q;
    public KeyCode fireRightKey = KeyCode.E;
    // Время последнего залпа - по нему крутятся стволы и вспыхивает дуло (GunBarrelSpin).
    public float LastFireTime { get; private set; } = -10f;
    // То же по бортам - у фрегата каждый пулемёт крутится и вспыхивает, только когда стреляет сам.
    public float LastLeftFireTime { get; private set; } = -10f;
    public float LastRightFireTime { get; private set; } = -10f;

    // Время последнего выстрела ствола с этой точкой (для GunBarrelSpin).
    public float LastFireTimeOf(Transform gun)
    {
        if(!broadside || gun == null) return LastFireTime;
        // Точка выстрела и блок стволов - дети одного держателя (LeftGun / RigthRun).
        if(leftGunPoint != null && gun.IsChildOf(leftGunPoint.parent)) return LastLeftFireTime;
        if(rightGunPoint != null && gun.IsChildOf(rightGunPoint.parent)) return LastRightFireTime;
        return LastFireTime;
    }

    PrometeoCarController car;
    float fireTimer;
    float leftTimer, rightTimer;   // скорострельность бортов отдельно

    void Awake()
    {
        car = GetComponent<PrometeoCarController>();
        ammoLeft = maxAmmo;
    }

    void Update()
    {
        if(Time.timeScale == 0f) return;
        if(!car.enabled) return;

        fireTimer -= Time.deltaTime;
        leftTimer -= Time.deltaTime;
        rightTimer -= Time.deltaTime;

        if(broadside){
            if(car.isPlayerControlled){
                if(Input.GetKey(fireLeftKey) || TouchControls.FireLeft) TryFireSide(-1);
                if(Input.GetKey(fireRightKey) || TouchControls.FireRight) TryFireSide(1);
            }
            return;
        }

        // Input.GetKey* - это глобальный опрос клавиатуры, не привязанный к конкретному объекту.
        // Этот же компонент включён и у противников (см. CarRole) - без проверки isPlayerControlled
        // удержание ЛКМ игроком одновременно открывало бы огонь со всех машин сразу. У противников
        // стрельбой управляет EnemyCarAI через TryFire(), а не эта клавиша.
        if(car.isPlayerControlled && (Input.GetKey(fireKey) || TouchControls.Fire)){
            TryFire();
        }
    }

    // Пополнение патронов (бонус на карте). Если пулемёты на этой машине были выключены через
    // CarRole, бонус их включает и снова показывает стволы.
    // Не больше max патронов. false - уже полный запас, бонус не нужен.
    public bool AddAmmo(int amount, int max)
    {
        if(unlimited && enabled) return false; // и так бесконечно - бонус не тратим
        int current = enabled ? ammoLeft : 0;
        if(current >= max) return false;
        ammoLeft = Mathf.Min(current + amount, max);
        if(!enabled){
            enabled = true;
            CarRole role = GetComponent<CarRole>();
            if(role != null){
                foreach(GameObject obj in role.hideWhenMachineGunsDisabled){
                    if(obj != null) obj.SetActive(true);
                }
            }
        }
        return true;
    }

    // Публичный "спуск курка" на один кадр - используется и игроком (через Update() выше), и
    // EnemyCarAI для ботов. Сам разбирается, можно ли стрелять прямо сейчас (боеприпасы,
    // скорострельность), поэтому вызывающему достаточно звать этот метод, пока хочет стрелять,
    // как при обычном удержании кнопки.
    public void TryFire()
    {
        // enabled - на случай, если этот компонент выключен через CarRole (опциональное
        // вооружение). Вызов публичного метода не блокируется выключенным компонентом сам по
        // себе (это влияет только на автоматические Update/FixedUpdate), поэтому проверяем сами.
        if(!enabled || !car.enabled || fireTimer > 0f || ammoLeft <= 0) return;
        if(JammerAura.IsJammed(this)) return;   // поле помех глушилки

        fireTimer = 1f / shotsPerSecond;
        Fire();
    }

    // Бортовой выстрел: side -1 - левый борт, +1 - правый. Игрок - клавишами выше, бот - EnemyCarAI.
    public void TryFireSide(int side)
    {
        if(!enabled || !car.enabled || ammoLeft <= 0) return;
        if(side < 0 ? leftTimer > 0f : rightTimer > 0f) return;
        if(JammerAura.IsJammed(this)) return;   // поле помех глушилки

        if(side < 0) leftTimer = 1f / shotsPerSecond;
        else rightTimer = 1f / shotsPerSecond;
        LastFireTime = Time.time;
        if(side < 0) LastLeftFireTime = Time.time;
        else LastRightFireTime = Time.time;
        SpawnBullet(side < 0 ? leftGunPoint : rightGunPoint);
        if(fireSound != null) fireSound.PlayOneShot(fireSound.clip);
    }

    void Fire()
    {
        LastFireTime = Time.time;
        SpawnBullet(leftGunPoint);
        SpawnBullet(rightGunPoint);

        if(fireSound != null){
            fireSound.PlayOneShot(fireSound.clip);
        }
    }

    void SpawnBullet(Transform firePoint)
    {
        if(firePoint == null || ammoLeft <= 0) return;
        if(!unlimited) ammoLeft--;

        GameObject bulletObj = bulletPrefab != null
            ? Instantiate(bulletPrefab, firePoint.position, firePoint.rotation)
            : CreateFallbackBullet(firePoint);

        StripPhysicsComponents(bulletObj);

        CarBullet bullet = bulletObj.GetComponent<CarBullet>();
        if(bullet == null) bullet = bulletObj.AddComponent<CarBullet>();

        bullet.speed = bulletSpeed;
        bullet.maxDistance = bulletRange;
        bullet.damage = damagePerBullet;
        bullet.shooterRoot = transform.root;
    }

    // Заглушка на случай, если bulletPrefab не назначен - чтобы пулемёты стреляли "из коробки"
    // ещё до того, как в проект добавят собственную модель пули.
    GameObject CreateFallbackBullet(Transform firePoint)
    {
        GameObject bulletObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        bulletObj.transform.SetPositionAndRotation(firePoint.position, firePoint.rotation * Quaternion.Euler(90f, 0f, 0f));
        bulletObj.transform.localScale = new Vector3(0.05f, 0.15f, 0.05f);
        return bulletObj;
    }

    // Пуля движется и наносит урон вручную через CarBullet (Physics.Raycast), поэтому Collider
    // и Rigidbody ей не нужны - ни на заглушке, ни на пользовательском bulletPrefab. Важно не
    // просто их игнорировать, а именно убрать: пуля спавнится вплотную к корпусу машины (точка
    // вылета стоит на капоте) и физически пересекается с её же коллайдером в момент создания.
    // Пока чужой коллайдер жив хотя бы один физический шаг, PhysX "выталкивает" пересекающиеся
    // объекты друг из друга - а так как у пули нет Rigidbody, весь этот импульс достаётся машине,
    // из-за чего газ/руль глохнут при каждом выстреле. Destroy() удаляет компонент только в конце
    // кадра, поэтому сначала выключаем коллайдер мгновенно (enabled = false), а Destroy() потом
    // просто подчищает компонент за ненадобностью - тот же приём, что и в CarHealth.CleanupWreck().
    void StripPhysicsComponents(GameObject bulletObj)
    {
        foreach(Collider col in bulletObj.GetComponentsInChildren<Collider>()){
            col.enabled = false;
            Destroy(col);
        }
        foreach(Rigidbody rb in bulletObj.GetComponentsInChildren<Rigidbody>()){
            Destroy(rb);
        }
    }
}
