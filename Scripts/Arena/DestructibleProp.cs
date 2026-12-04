using System.Collections.Generic;
using UnityEngine;

// Разрушаемый объект арены (ящики, бочки, баррикады, брошенные машины и т.п.). Повесить на корень
// префаба рядом с коллайдером. Объект ломается от тарана машиной на достаточной скорости или от
// накопленного урона пулями (CarBullet вызывает TakeDamage). При разрушении модель прячется,
// коллайдер выключается, а на её месте разлетаются обломки с материалом самого объекта.
//
// EnemyCarAI не считает такие объекты препятствием (см. EnemyCarAI.IsRealObstacle) - боты таранят
// их насквозь, а не объезжают. Слой - Destructible: он не входит в obstacleLayer у CarHealth,
// поэтому удар о такой объект не наносит урона самой машине.
public class DestructibleProp : MonoBehaviour
{
    [Header("Прочность")]
    [Tooltip("Запас прочности - каждая пуля снимает 1, таран ниже instantBreakSpeed снимает часть в зависимости от скорости")]
    public float health = 20f;
    [Tooltip("Скорость удара (км/ч), при которой объект ломается сразу, с одного тарана")]
    public float instantBreakSpeed = 35f;
    [Tooltip("Ниже этой скорости удара (км/ч) таран объект не повреждает - машина просто упирается в него")]
    public float minDamageSpeed = 8f;
    [Tooltip("Какую долю скорости машина сохраняет, проломив объект насквозь (0 - встаёт как вкопанная, 1 - не замечает удара)")]
    [Range(0f, 1f)]
    public float carSpeedKeptOnBreak = 0.75f;

    [Header("Обломки")]
    [Tooltip("Сколько кусков разлетается при разрушении")]
    public int debrisCount = 8;
    [Tooltip("Сила разлёта обломков")]
    public float debrisForce = 6f;
    [Tooltip("Через сколько секунд обломки исчезают")]
    public float debrisLifetime = 6f;
    [Tooltip("Эффект (взрыв/пыль), создаётся в момент разрушения. Необязательно")]
    public GameObject breakEffect;
    [Tooltip("Звук разрушения. Необязательно")]
    public AudioClip breakSound;

    [Header("Взрыв (бочки с топливом)")]
    [Tooltip("Радиус взрыва при разрушении (0 - объект не взрывается)")]
    public float explosionRadius = 0f;
    [Tooltip("Урон машинам в эпицентре взрыва в долях от их maxHealth - к краю радиуса падает до нуля")]
    [Range(0f, 1f)]
    public float explosionDamagePercent = 0.3f;
    [Tooltip("Импульс, которым взрыв отбрасывает машины")]
    public float explosionForce = 8f;

    public bool IsBroken { get; private set; }

    // attacker - машина, которая сломала объект (тараном или пулей). Нужен только для взрыва:
    // если бочка добьёт соперника, фраг достанется тому, кто её взорвал.
    public void TakeDamage(float amount, CarHealth attacker = null)
    {
        if(IsBroken) return;

        health -= amount;
        if(health <= 0f){
            Break(transform.position + Vector3.up, Vector3.zero, attacker);
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if(IsBroken) return;

        Rigidbody carRb = collision.rigidbody;
        if(carRb == null || carRb.GetComponent<PrometeoCarController>() == null) return;

        float impactSpeedKmH = collision.relativeVelocity.magnitude * 3.6f;
        if(impactSpeedKmH < minDamageSpeed) return;

        Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        CarHealth attacker = carRb.GetComponent<CarHealth>();

        if(impactSpeedKmH >= instantBreakSpeed){
            Break(hitPoint, collision.relativeVelocity, attacker);
            KeepCarMoving(carRb, collision.relativeVelocity.magnitude);
        }else{
            // Таран медленнее instantBreakSpeed копит урон: два-три несильных толчка тоже ломают объект.
            TakeDamage(health * impactSpeedKmH / instantBreakSpeed, attacker);
        }
    }

    // Физика к этому моменту уже погасила скорость машины об объект - возвращаем ей часть скорости,
    // иначе таран сквозь ящик ощущался бы как удар о бетонную стену.
    void KeepCarMoving(Rigidbody carRb, float speedBeforeImpact)
    {
        Vector3 forward = carRb.transform.forward;
        float forwardSpeed = Vector3.Dot(carRb.linearVelocity, forward);
        float keptSpeed = speedBeforeImpact * carSpeedKeptOnBreak;
        if(forwardSpeed >= 0f && forwardSpeed < keptSpeed){
            carRb.linearVelocity += forward * (keptSpeed - forwardSpeed);
        }
    }

    void Break(Vector3 hitPoint, Vector3 impactVelocity, CarHealth attacker)
    {
        IsBroken = true;

        Renderer sourceRenderer = GetComponentInChildren<Renderer>();
        Material debrisMaterial = sourceRenderer != null ? sourceRenderer.sharedMaterial : null;
        Bounds bounds = CalculateBounds();

        foreach(Collider col in GetComponentsInChildren<Collider>()){
            col.enabled = false;
        }
        foreach(Renderer rend in GetComponentsInChildren<Renderer>()){
            rend.enabled = false;
        }

        SpawnDebris(bounds, debrisMaterial, hitPoint, impactVelocity);

        if(breakEffect != null){
            GameObject effect = Instantiate(breakEffect, bounds.center, Quaternion.identity);
            Destroy(effect, 3f);
        }
        if(breakSound != null){
            AudioSource.PlayClipAtPoint(breakSound, bounds.center);
        }
        if(explosionRadius > 0f){
            Explode(bounds.center, attacker);
        }

        Destroy(gameObject, 0.1f);
    }

    // Урон и отброс всем живым машинам в радиусе. Тот, кто взорвал объект, тоже получает урон,
    // если стоит рядом - таранить бочку вплотную рискованно.
    void Explode(Vector3 center, CarHealth attacker)
    {
        HashSet<CarHealth> damaged = new HashSet<CarHealth>();
        foreach(Collider col in Physics.OverlapSphere(center, explosionRadius)){
            CarHealth car = col.GetComponentInParent<CarHealth>();
            if(car == null || car.isDead || !damaged.Add(car)) continue;

            float distance = Vector3.Distance(center, car.transform.position);
            float falloff = 1f - Mathf.Clamp01(distance / explosionRadius);
            car.TakeDamage(car.maxHealth * explosionDamagePercent * falloff, car != attacker ? attacker : null);

            Rigidbody carRb = car.GetComponent<Rigidbody>();
            if(carRb != null){
                carRb.AddExplosionForce(explosionForce * falloff, center, explosionRadius, 0.5f, ForceMode.VelocityChange);
            }
        }

        // Взрыв ломает и соседние разрушаемые объекты - бочки рядом детонируют цепочкой.
        foreach(Collider col in Physics.OverlapSphere(center, explosionRadius * 0.6f)){
            DestructibleProp prop = col.GetComponentInParent<DestructibleProp>();
            if(prop != null && prop != this){
                prop.TakeDamage(prop.health, attacker);
            }
        }
    }

    Bounds CalculateBounds()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if(renderers.Length == 0) return new Bounds(transform.position + Vector3.up * 0.5f, Vector3.one);

        Bounds bounds = renderers[0].bounds;
        for(int i = 1; i < renderers.Length; i++){
            bounds.Encapsulate(renderers[i].bounds);
        }
        return bounds;
    }

    // Обломки - простые кубики с материалом объекта. Слой Ignore Raycast: пули и рейкасты объезда
    // EnemyCarAI их не видят, иначе боты шарахались бы от каждого куска на дороге.
    void SpawnDebris(Bounds bounds, Material material, Vector3 hitPoint, Vector3 impactVelocity)
    {
        float pieceSize = Mathf.Clamp(Mathf.Pow(bounds.size.x * bounds.size.y * bounds.size.z / Mathf.Max(1, debrisCount), 1f / 3f), 0.15f, 1.2f);
        int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");

        for(int i = 0; i < debrisCount; i++){
            GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = "Debris";
            piece.layer = ignoreRaycastLayer;
            piece.transform.position = new Vector3(
                Random.Range(bounds.min.x, bounds.max.x),
                Random.Range(bounds.min.y, bounds.max.y),
                Random.Range(bounds.min.z, bounds.max.z));
            piece.transform.rotation = Random.rotation;
            piece.transform.localScale = new Vector3(
                pieceSize * Random.Range(0.6f, 1.4f),
                pieceSize * Random.Range(0.4f, 1f),
                pieceSize * Random.Range(0.6f, 1.4f));

            if(material != null){
                piece.GetComponent<Renderer>().sharedMaterial = material;
            }

            Rigidbody pieceRb = piece.AddComponent<Rigidbody>();
            pieceRb.mass = 0.3f;
            pieceRb.linearDamping = 0.3f;
            pieceRb.angularDamping = 0.5f;

            Vector3 away = piece.transform.position - hitPoint;
            away.y = Mathf.Abs(away.y) + 0.5f;
            pieceRb.AddForce(away.normalized * debrisForce + impactVelocity * 0.3f, ForceMode.VelocityChange);
            pieceRb.AddTorque(Random.insideUnitSphere * debrisForce, ForceMode.VelocityChange);

            Destroy(piece, debrisLifetime + Random.Range(0f, 1.5f));
        }
    }
}
