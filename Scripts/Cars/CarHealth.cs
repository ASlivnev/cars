using System.Collections.Generic;
using UnityEngine;

// Повесить на корневой объект машины (туда же, где PrometeoCarController) - у игрока и у
// каждого противника. Урон от столкновений обрабатывается через стандартный Unity OnCollisionEnter.
// Для работы у машины должен быть Collider (например, BoxCollider на корпусе) и настроены слои.
[RequireComponent(typeof(PrometeoCarController))]
[RequireComponent(typeof(Rigidbody))]
public class CarHealth : MonoBehaviour
{
    [Header("Здоровье")]
    public float maxHealth = 100f;
    public float currentHealth;
    public bool isDead;

    [Header("Урон от столкновения")]
    [Tooltip("Скорость (км/ч), при которой столкновение наносит 100% урона")]
    public float speedFor100PercentDamage = 200f;
    [Tooltip("Ниже этой скорости (км/ч) столкновение урона не наносит")]
    public float minDamageSpeed = 2.5f;
    [Tooltip("Минимальный интервал между тиками урона от одного и того же соперника (сек) - чтобы урон не сыпался каждый кадр, пока машины прижаты друг к другу")]
    public float damageCooldown = 0.5f;
    [Tooltip("Слой препятствий (стены, отбойники и т.д.) - столкновение с ним наносит урон машине так же, как удар другой машиной")]
    [SerializeField] LayerMask obstacleLayer;
    [Tooltip("Наносит ли машина обычный урон тараном. Выключает KamikazeCar - его урон фиксированный, от подрыва")]
    public bool dealsRamDamage = true;

    PrometeoCarController car;
    Rigidbody rb;
    Dictionary<CarHealth, float> lastDamageTime = new Dictionary<CarHealth, float>();
    float lastObstacleDamageTime = -999f;

    // Кто нанёс САМЫЙ ПОСЛЕДНИЙ урон - для таблицы фрагов. Перезаписывается на каждый вызов
    // TakeDamage(), даже в null (урон без атакующего - столкновение со стеной/собственная мина) -
    // так фраг в Die() достаётся именно тому, чей удар добил машину, а не тому, кто просто
    // стрелял раньше.
    CarHealth lastAttacker;

    [Header("Эффекты")]
    [SerializeField] GameObject deathEffect;
    [Tooltip("Во сколько раз темнеет цвет кузова при уничтожении (0 = чёрный, 1 = без изменений)")]
    [SerializeField] float deathDarkenFactor = 0.15f;
    [Tooltip("Сила, с которой колёса разлетаются при уничтожении машины")]
    [SerializeField] float wheelBlastForce = 6f;
    [Tooltip("Скорость (м/с) подлёта корпуса вверх при уничтожении - не зависит от массы машины")]
    [SerializeField] float bodyLaunchSpeed = 4f;
    [Tooltip("Линейное демпфирование корпуса, пока он ещё летит вверх - гасит рывок от импульса, отвечает за высоту подлёта")]
    [SerializeField] float bodyLaunchDamping = 1f;
    [Tooltip("Линейное демпфирование корпуса после того, как он долетел до пика и начал падать - 0 значит падение идёт под чистой гравитацией, ничем не гасится")]
    [SerializeField] float bodyFallDamping = 0f;

    [Header("Звуки")]
    [Tooltip("AudioSource со звуком взрыва - проигрывается один раз при уничтожении машины. Как и carEngineSound/tireScreechSound в PrometeoCarController, это AudioSource на самой машине (или её дочернем объекте) с уже назначенным в инспекторе AudioClip")]
    [SerializeField] AudioSource explosionSound;
    [Tooltip("AudioSource со звуком удара - проигрывается при столкновении с другой машиной или с препятствием (obstacleLayer), если скорость удара выше minDamageSpeed. Настраивается так же, как explosionSound")]
    [SerializeField] AudioSource collisionSound;
    [Tooltip("Минимальный интервал между проигрываниями звука столкновения (сек) - чтобы звук не сыпался каждый кадр, пока машина прижата к стене/другой машине")]
    [SerializeField] float collisionSoundCooldown = 0.3f;
    [Tooltip("Случайный разброс высоты тона звука удара в обе стороны от 1 (например 0.15 даёт диапазон 0.85-1.15) - у нас всего один звук удара, разброс pitch при каждом ударе мешает ему звучать монотонно одинаково")]
    [SerializeField] float collisionSoundPitchRandomness = 0.15f;
    [Tooltip("Скорость (км/ч), при которой звук удара достигает максимальной громкости и минимального (самого низкого) pitch - слабый скользящий удар звучит тише и выше, сильный лобовой - громче и ниже")]
    [SerializeField] float collisionSoundFullImpactSpeed = 80f;
    [Tooltip("Громкость звука удара на минимальной скорости удара (minDamageSpeed) - на collisionSoundFullImpactSpeed громкость всегда 1")]
    [SerializeField] float collisionSoundMinVolume = 0.4f;
    [Tooltip("Pitch звука удара на максимальной скорости удара (collisionSoundFullImpactSpeed), до применения collisionSoundPitchRandomness - на минимальной скорости удара pitch всегда 1")]
    [SerializeField] float collisionSoundMinPitch = 0.8f;
    float lastCollisionSoundTime = -999f;

    void Awake()
    {
        currentHealth = maxHealth;
        car = GetComponent<PrometeoCarController>();
        rb = GetComponent<Rigidbody>();
    }

    // Столкновение обрабатывается самим движком физики. OnCollisionEnter вызывается
    // на обеих машинах. Урон зависит от того, кем приходится удар:
    // - лоб в лоб: сталкиваются передние части обеих машин — урон получают обе;
    // - в бок или в зад: урон получает тот, в кого врезались (у кого не участвует перед).
    void OnCollisionEnter(Collision collision)
    {
        if(isDead) return;

        bool isObstacle = IsInLayerMask(collision.gameObject.layer, obstacleLayer);

        CarHealth otherHealth = collision.collider.GetComponentInParent<CarHealth>();
        bool isOtherCar = otherHealth != null && otherHealth != this && !otherHealth.isDead && otherHealth.enabled;

        // Звук удара - только при столкновении с другой машиной или с препятствием
        // (obstacleLayer), а не с чем угодно (например, с дорогой).
        if(isOtherCar || isObstacle){
            TryPlayCollisionSound(collision);
        }

        // Препятствие наносит урон самой машине сразу, без учёта перед/зад - в отличие
        // от столкновения машин, тут нет "противника", которому нужно было бы разбираться,
        // чей перед участвовал в ударе.
        if(isObstacle){
            TryDealObstacleDamage(collision);
        }

        if(!isOtherCar) return;
        // Удар в колючую корму "дикобраза" (SpikedRear) ранит не его, а нас - урон наносят шипы.
        if(SpikedRear.HitsSpikes(otherHealth, collision)) return;

        if(collision.contactCount == 0) return;
        Vector3 normal = collision.GetContact(0).normal;

        // normal направлен от чужого коллайдера к нам. По дот-продукту с forward
        // определяем, чей перед участвует в контакте.
        bool ourFrontInvolved = Vector3.Dot(transform.forward, normal) < -0.5f;
        bool otherFrontInvolved = Vector3.Dot(otherHealth.transform.forward, normal) > 0.5f;

        // Если ни один перед не участвует (обе машины ударились боком/задом), урон не наносим.
        if(!ourFrontInvolved && !otherFrontInvolved) return;

        // Наш перед участвует — мы наносим урон противнику.
        // Чужой перед участвует — он нанесёт урон нам в своём событии OnCollisionEnter.
        if(ourFrontInvolved && dealsRamDamage){
            TryDealDamage(otherHealth);
        }
    }

    static bool IsInLayerMask(int layer, LayerMask mask)
    {
        return (mask.value & (1 << layer)) != 0;
    }

    void TryDealDamage(CarHealth target)
    {
        if(target == null || target.isDead) return;

        if(lastDamageTime.TryGetValue(target, out float lastTime) && Time.time - lastTime < damageCooldown) return;
        lastDamageTime[target] = Time.time;
        CleanupDeadEntries();

        float mySpeed = GetActualSpeedKmH();
        if(mySpeed < minDamageSpeed) return;

        float damagePercent = Mathf.Clamp01(mySpeed / speedFor100PercentDamage);
        float damage = target.maxHealth * damagePercent;
        target.TakeDamage(damage, this);
    }

    // Урон от удара о препятствие (obstacleLayer) наносится самой машине по своему отдельному
    // кулдауну (у препятствия нет CarHealth, поэтому lastDamageTime по сопернику тут не подходит).
    // Считается по скорости удара вдоль нормали поверхности, а не по полной скорости машины:
    // лобовой удар в стену на 60 км/ч бьёт как раньше, а касание бортом вскользь на той же скорости -
    // почти не ранит. Раньше любое касание стены стоило столько же, сколько удар в лоб.
    void TryDealObstacleDamage(Collision collision)
    {
        if(Time.time - lastObstacleDamageTime < damageCooldown) return;

        float impactSpeed = GetActualSpeedKmH();
        if(collision.contactCount > 0){
            Vector3 normal = collision.GetContact(0).normal;
            impactSpeed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)) * 3.6f;
        }
        if(impactSpeed < minDamageSpeed) return;
        lastObstacleDamageTime = Time.time;

        float damagePercent = Mathf.Clamp01(impactSpeed / speedFor100PercentDamage);
        float damage = maxHealth * damagePercent;
        TakeDamage(damage);
    }

    float GetActualSpeedKmH()
    {
        return rb.linearVelocity.magnitude * 3.6f;
    }

    // relativeVelocity - это скорость сближения в момент удара (в отличие от GetActualSpeedKmH,
    // которая просто скорость машины) - поэтому звук корректно проигрывается и для лёгкого
    // столкновения на большой скорости, и для сильного лобового удара на встречных курсах.
    void TryPlayCollisionSound(Collision collision)
    {
        if(collisionSound == null) return;

        float impactSpeedKmH = collision.relativeVelocity.magnitude * 3.6f;
        if(impactSpeedKmH < minDamageSpeed) return;

        if(Time.time - lastCollisionSoundTime < collisionSoundCooldown) return;
        lastCollisionSoundTime = Time.time;

        // Сила удара от 0 (minDamageSpeed) до 1 (collisionSoundFullImpactSpeed) - делает слабый
        // скользящий удар тише и выше тоном, а сильный лобовой - громче и ниже, как и ожидаешь
        // от настоящего столкновения разной силы.
        float impactStrength = Mathf.InverseLerp(minDamageSpeed, collisionSoundFullImpactSpeed, impactSpeedKmH);
        collisionSound.volume = Mathf.Lerp(collisionSoundMinVolume, 1f, impactStrength);

        float basePitch = Mathf.Lerp(1f, collisionSoundMinPitch, impactStrength);
        collisionSound.pitch = basePitch + Random.Range(-collisionSoundPitchRandomness, collisionSoundPitchRandomness);

        collisionSound.Play();
    }

    void CleanupDeadEntries()
    {
        List<CarHealth> toRemove = null;
        foreach(var pair in lastDamageTime){
            if(pair.Key == null || pair.Key.isDead){
                if(toRemove == null) toRemove = new List<CarHealth>();
                toRemove.Add(pair.Key);
            }
        }
        if(toRemove != null){
            foreach(var key in toRemove){
                lastDamageTime.Remove(key);
            }
        }
    }

    // До этого момента (Time.time) машина неуязвима - защита сразу после возрождения (ArenaRound).
    [HideInInspector] public float invulnerableUntil;
    public bool IsInvulnerable => Time.time < invulnerableUntil;

    // Колёса, оторванные при уничтожении (DetachWheels) - они отцеплены от машины, поэтому
    // ArenaRound удаляет их отдельно вместе с обломками.
    public readonly List<GameObject> DetachedParts = new List<GameObject>();

    // (атакующий или null, урон) - EnemyCarAI по нему узнаёт, кто его бьёт, и может ответить.
    public event System.Action<CarHealth, float> Damaged;
    // (жертва, атакующий или null, урон) - для всех машин сразу: вампиризм скорой (VampireDrain).
    public static event System.Action<CarHealth, CarHealth, float> AnyDamaged;
    // (жертва, убийца или null) - машина уничтожена. ArenaRound по нему выдаёт трофеи.
    public static event System.Action<CarHealth, CarHealth> AnyDied;

    // Самоуничтожение (AfkSelfDestruct): без фрага, сквозь неуязвимость после возрождения.
    public void SelfDestruct()
    {
        if(isDead) return;
        invulnerableUntil = 0f;
        TakeDamage(currentHealth + 1f, null);
    }

    public void TakeDamage(float amount, CarHealth attacker = null)
    {
        if(isDead || IsInvulnerable) return;

        lastAttacker = attacker;

        currentHealth -= amount;
        Damaged?.Invoke(attacker, amount);
        AnyDamaged?.Invoke(this, attacker, amount);
        DamagePopup.Show(transform.position + Vector3.up * 2.2f, amount);
        if(currentHealth <= 0f){
            currentHealth = 0f;
            Die();
        }
    }

    // Лечение (аптечка на карте). Возвращает, сколько здоровья реально восстановлено - при полном
    // здоровье аптечка не тратится.
    public float Heal(float amount)
    {
        if(isDead) return 0f;
        float healed = Mathf.Min(amount, maxHealth - currentHealth);
        currentHealth += healed;
        return healed;
    }

    void Die()
    {
        isDead = true;
        car.isPlayerControlled = false;
        CameraFollow.ShakeAt(transform.position, 0.8f);

        // Фраг засчитывается только если известен атакующий (столкновение с другой машиной,
        // пуля) - смерть от стены или собственной мины ничей фраг не увеличивает.
        if(lastAttacker != null){
            FragBoard.AddFrag(lastAttacker.gameObject.name);
        }
        AnyDied?.Invoke(this, lastAttacker);

        EnemyCarAI ai = GetComponent<EnemyCarAI>();
        if(ai != null){
            ai.enabled = false;
        }

        // WheelCollider - это отдельная физическая симуляция подвески, которая работает
        // независимо от скрипта PrometeoCarController (отключение скрипта её не останавливает).
        // Пока колёса-коллайдеры живы, подвеска продолжает "прижимать" корпус к земле и гасит
        // почти любой импульс вверх - поэтому удаляем их ДО прыжка, а не после.
        CleanupWreck();

        rb.mass /= 10f;

        // Раньше тут стоял FreezeAll - корпус физически не мог никуда сдвинуться. Вместо этого
        // даём ему подлететь импульсом (VelocityChange не зависит от массы машины, не нужно
        // подбирать число под тяжёлый корпус), а демпфирование гасит вращение/скорость, чтобы
        // машина естественно "приземлилась" и не кувыркалась бесконечно.
        rb.constraints = RigidbodyConstraints.None;
        rb.linearDamping = bodyLaunchDamping;
        rb.angularDamping = 1f;

        Vector3 bodyLaunchDirection = new Vector3(Random.Range(-0.3f, 0.3f), 1f, Random.Range(-0.3f, 0.3f)).normalized;
        rb.AddForce(bodyLaunchDirection * bodyLaunchSpeed, ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * bodyLaunchSpeed * 0.5f, ForceMode.VelocityChange);

        // Пока корпус летит вверх, демпфирование как и раньше гасит рывок от импульса (высота
        // подлёта не меняется). Но то же самое демпфирование потом мешает падению - гасит
        // скорость от гравитации так же, как и скорость от импульса. Поэтому как только корпус
        // долетает до пика (вертикальная скорость обнуляется) и начинает падать, резко снижаем
        // демпфирование, чтобы падение шло быстро, а не "как пёрышко".
        StartCoroutine(SpeedUpFallAfterPeak());

        // Взрыв - CarExplosionFX (яркий и без HDR/bloom, как рисует WebGL); старый эффект из
        // префаба - только если материалов нового нет.
        if(!CarExplosionFX.Spawn(transform.position) && deathEffect != null){
            var explosion = Instantiate(deathEffect, transform.position, transform.rotation);
            Destroy(explosion, 2f);
        }

        if(explosionSound != null){
            explosionSound.Play();
        }

        DarkenBody();
        DetachWheels();

        // CancelInvoke() останавливает CarSpeedUI/CarSounds - PrometeoCarController запускает их
        // через InvokeRepeating, а это не завязано на enabled: отключение компонента само по себе
        // НЕ останавливает уже запущенные Invoke, звук мотора продолжал бы играть и после смерти.
        car.CancelInvoke();
        if(car.carEngineSound != null){
            car.carEngineSound.Stop();
        }
        if(car.tireScreechSound != null){
            car.tireScreechSound.Stop();
        }

        // Отключаем весь контроллер машины ПОСЛЕ отрыва колёс - иначе его Update() каждый кадр
        // насильно подгоняет позицию колёс под WheelCollider (AnimateWheelMeshes) и оторванные
        // колёса не смогут улететь, их будет тянуть обратно.
        car.enabled = false;
    }

    // Ждёт, пока корпус долетит до верхней точки (вертикальная скорость станет <= 0), и только
    // тогда снижает линейное демпфирование - если снизить его сразу, то во время подъёма ничего
    // не изменится (гравитация и так тянет вниз, а вверх корпус уже летит по инерции импульса),
    // а вот на падении демпфирование иначе так и продолжало бы гасить скорость от гравитации.
    System.Collections.IEnumerator SpeedUpFallAfterPeak()
    {
        while(rb != null && rb.linearVelocity.y > 0f){
            yield return null;
        }
        if(rb != null){
            rb.linearDamping = bodyFallDamping;
        }
    }

    // Удаляет всё, что мёртвой машине больше не нужно: WheelCollider (физика подвески, мешает
    // корпусу подлететь), системы частиц (дым/пыль от шин) и следы шин (TrailRenderer).
    void CleanupWreck()
    {
        // Destroy() удаляет компонент только в конце кадра - в момент самого импульса подвеска
        // ещё жива и продолжает давить корпус вниз. enabled = false отключает её мгновенно,
        // а Destroy() потом просто подчищает компонент за ненадобностью.
        DisableAndDestroy(car.frontLeftCollider);
        DisableAndDestroy(car.frontRightCollider);
        DisableAndDestroy(car.rearLeftCollider);
        DisableAndDestroy(car.rearRightCollider);

        if(car.RLWParticleSystem != null) Destroy(car.RLWParticleSystem.gameObject);
        if(car.RRWParticleSystem != null) Destroy(car.RRWParticleSystem.gameObject);
        if(car.RLWTireSkid != null) Destroy(car.RLWTireSkid.gameObject);
        if(car.RRWTireSkid != null) Destroy(car.RRWTireSkid.gameObject);

        // Подчищаем заодно любые другие системы частиц, которые могли остаться в детях
        // (например, эффекты из папки Effects, не привязанные к полям выше явно).
        foreach(ParticleSystem ps in GetComponentsInChildren<ParticleSystem>()){
            if(ps != null){
                Destroy(ps.gameObject);
            }
        }
    }

    void DisableAndDestroy(WheelCollider wheelCollider)
    {
        if(wheelCollider == null) return;
        wheelCollider.enabled = false;
        Destroy(wheelCollider);
    }

    // Затемняет все материалы кузова (через Renderer.materials - создаёт собственную копию
    // материалов для этой машины, не портит общий ассет, которым пользуются другие машины).
    // Раньше брался только первый MeshRenderer, поэтому glTF-модели с несколькими мешами/материалами
    // не темнели при смерти.
    void DarkenBody()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach(Renderer rend in renderers){
            // Только мешевые рендереры (не партиклы/трейлы/спрайты и т.п.).
            if(!(rend is MeshRenderer) && !(rend is SkinnedMeshRenderer)) continue;

            foreach(Material mat in rend.materials){
                if(mat == null) continue;

                DarkenMaterialColor(mat, "_BaseColor");
                DarkenMaterialColor(mat, "_Color");
                DarkenMaterialColor(mat, "_BaseColorFactor");
                DarkenMaterialColor(mat, "baseColorFactor");

                if(mat.HasProperty("_EmissionColor")){
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
        }
    }

    void DarkenMaterialColor(Material mat, string propertyName)
    {
        if(!mat.HasProperty(propertyName)) return;

        Color c = mat.GetColor(propertyName);
        mat.SetColor(propertyName, new Color(
            c.r * deathDarkenFactor,
            c.g * deathDarkenFactor,
            c.b * deathDarkenFactor,
            c.a));
    }

    // Отрывает визуальные меши колёс от машины и раскидывает их в стороны физикой.
    // Сами WheelCollider к этому моменту уже удалены в CleanupWreck().
    void DetachWheels()
    {
        GameObject[] wheelMeshes = { car.frontLeftMesh, car.frontRightMesh, car.rearLeftMesh, car.rearRightMesh };

        // Коллайдеры, которые остаются на машине (корпус + сами WheelCollider подвески) -
        // отлетающие колёса не должны с ними физически сталкиваться, иначе при пересечении
        // объёмов в момент создания коллайдера физика "выталкивает" колесо огромной силой,
        // которая полностью забивает наш собственный (гораздо более слабый) AddForce.
        Collider[] carColliders = GetComponentsInChildren<Collider>();
        List<Collider> detachedWheelColliders = new List<Collider>();

        foreach(GameObject wheelMesh in wheelMeshes){
            if(wheelMesh == null) continue;

            wheelMesh.transform.SetParent(null, true);
            DetachedParts.Add(wheelMesh);

            SphereCollider wheelCollider = wheelMesh.GetComponent<Collider>() as SphereCollider;
            if(wheelCollider == null){
                wheelCollider = wheelMesh.AddComponent<SphereCollider>();
                wheelCollider.radius = 0.3f; // примерно реальный радиус колеса, а не дефолтные 0.5
            }

            foreach(Collider carCollider in carColliders){
                if(carCollider != null){
                    Physics.IgnoreCollision(wheelCollider, carCollider, true);
                }
            }
            foreach(Collider otherWheelCollider in detachedWheelColliders){
                Physics.IgnoreCollision(wheelCollider, otherWheelCollider, true);
            }
            detachedWheelColliders.Add(wheelCollider);

            Rigidbody wheelRb = wheelMesh.AddComponent<Rigidbody>();
            wheelRb.mass = 0.4f; // колесо лёгкое - тот же импульс даёт больше скорости
            // Без затухания круглое колесо с ненулевой угловой скоростью катится по земле
            // практически бесконечно (трения о землю недостаточно, чтобы само погасить вращение
            // за разумное время) - угловое и линейное демпфирование гасят его естественно.
            wheelRb.linearDamping = 0.5f;
            wheelRb.angularDamping = 0.8f;

            // Y всегда заметно больше X/Z - гарантирует, что колесо явно подскочит вверх,
            // а не просто откатится в сторону, и уже потом разлетится по бокам под гравитацией.
            Vector3 launchDirection = new Vector3(Random.Range(-1f, 1f), Random.Range(2f, 3f), Random.Range(-1f, 1f)).normalized;
            wheelRb.AddForce(launchDirection * wheelBlastForce, ForceMode.Impulse);
            wheelRb.AddTorque(Random.insideUnitSphere * wheelBlastForce, ForceMode.Impulse);
        }
    }
}
