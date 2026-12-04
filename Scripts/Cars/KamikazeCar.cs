using UnityEngine;

// Уникальная механика машины "Камикадзе" (самолёт): при первом же касании живого соперника
// взрывается сам - и погибает, - но наносит сопернику damagePercent от его здоровья. Обычного
// урона от тарана камикадзе при этом не наносит (CarHealth.dealsRamDamage = false), поэтому
// урон ровно damagePercent, с какой бы стороны и скоростью ни случилось касание.
//
// Есть только у префаба Kamikaze - у других машин такого поведения нет. Фраг за уничтоженного
// камикадзе соперника засчитывается камикадзе; его собственная гибель ничья.
[RequireComponent(typeof(CarHealth))]
public class KamikazeCar : MonoBehaviour
{
    [Tooltip("Урон сопернику при подрыве, в долях от его maxHealth")]
    [Range(0f, 1f)]
    public float damagePercent = 0.5f;
    [Tooltip("Импульс, которым взрыв отбрасывает соперника")]
    public float blastForce = 6f;

    CarHealth health;
    bool aliveAtStepStart;
    bool detonated;

    void Awake()
    {
        health = GetComponent<CarHealth>();
        health.dealsRamDamage = false;
    }

    // Колбэки столкновений приходят после FixedUpdate того же шага физики. Если соперник своим
    // тараном добил камикадзе в этом же шаге, взрыв всё равно должен сработать - поэтому смотрим,
    // был ли камикадзе жив в начале шага, а не в момент колбэка.
    void FixedUpdate()
    {
        aliveAtStepStart = !health.isDead;
    }

    void OnCollisionEnter(Collision collision)
    {
        if(detonated || !aliveAtStepStart) return;

        CarHealth target = collision.collider.GetComponentInParent<CarHealth>();
        if(target == null || target == health || target.isDead || target.IsInvulnerable) return;

        detonated = true;

        target.TakeDamage(target.maxHealth * damagePercent, health);
        Rigidbody targetRb = target.GetComponent<Rigidbody>();
        if(targetRb != null){
            targetRb.AddExplosionForce(blastForce, transform.position, 8f, 0.5f, ForceMode.VelocityChange);
        }

        // Самоуничтожение: снимаем защиту после возрождения и добиваем себя без атакующего -
        // гибель камикадзе никому не засчитывается.
        health.invulnerableUntil = 0f;
        health.TakeDamage(health.maxHealth * 10f);
    }
}
