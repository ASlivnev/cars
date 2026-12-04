using System.Collections.Generic;
using UnityEngine;

// Трамплин на корме машины (MeshyCarBuilder ставит его на машины с CarDef.rearRamp): выпуклый
// клин-коллайдер rampCollider со скользкой поверхностью. Кто таранит такую машину сзади, не
// врезается, а въезжает на рампу и улетает вверх-вперёд - подброс тем сильнее, чем быстрее заезд.
// Касание рампы - не удар: CarHealth/CarDeformation пропускают его (RampSurface.IsRamp).
// Висит на корне машины: события столкновений составного тела приходят объекту с Rigidbody.
public class RampLauncher : MonoBehaviour
{
    [Tooltip("Коллайдер-клин трамплина (дочерний объект с RampSurface)")]
    public Collider rampCollider;
    [Tooltip("Минимальная скорость заезда на рампу (м/с) относительно машины с трамплином")]
    public float minApproachSpeed = 3f;
    [Tooltip("Вертикальная скорость (м/с) на каждый м/с скорости заезда")]
    public float liftPerSpeed = 0.5f;
    public float minLift = 5f;
    public float maxLift = 13f;
    [Tooltip("Какую долю скорости заезда сохранить вперёд при взлёте")]
    public float forwardKeep = 0.9f;
    [Tooltip("Подброс одной и той же машины - не чаще раза в N секунд")]
    public float cooldown = 1.2f;

    Rigidbody ownBody;
    readonly Dictionary<Rigidbody, float> lastLaunch = new Dictionary<Rigidbody, float>();

    void Awake()
    {
        ownBody = GetComponent<Rigidbody>();
    }

    void OnCollisionEnter(Collision collision) => TryLaunch(collision);
    void OnCollisionStay(Collision collision) => TryLaunch(collision);

    void TryLaunch(Collision collision)
    {
        Rigidbody other = collision.rigidbody;
        if(other == null || other == ownBody || !TouchesRamp(collision)) return;
        if(other.GetComponent<PrometeoCarController>() == null) return;
        CarHealth otherHealth = other.GetComponent<CarHealth>();
        if(otherHealth != null && otherHealth.isDead) return;
        if(lastLaunch.TryGetValue(other, out float t) && Time.time - t < cooldown) return;

        // Скорость заезда - вдоль "вперёд" машины с трамплином (рампа поднимается от кормы к кабине).
        Transform car = transform;
        Vector3 ownVelocity = ownBody != null ? ownBody.linearVelocity : Vector3.zero;
        float approach = Vector3.Dot(other.linearVelocity - ownVelocity, car.forward);
        if(approach < minApproachSpeed) return;

        lastLaunch[other] = Time.time;
        float lift = Mathf.Clamp(approach * liftPerSpeed, minLift, maxLift);
        Vector3 velocity = ownVelocity + car.forward * approach * forwardKeep + Vector3.up * lift;
        other.linearVelocity = velocity;
        // Немного задираем нос - красивее смотрится взлёт с трамплина.
        other.angularVelocity += other.transform.right * -1.2f;
    }

    bool TouchesRamp(Collision collision)
    {
        for(int i = 0; i < collision.contactCount; i++){
            if(collision.GetContact(i).thisCollider == rampCollider) return true;
        }
        return false;
    }
}

// Маркер поверхности трамплина: контакт с ним не считается тараном.
public class RampSurface : MonoBehaviour
{
    public static bool IsRamp(Collision collision)
    {
        if(collision.collider != null && collision.collider.GetComponent<RampSurface>() != null) return true;
        return collision.contactCount > 0 && collision.GetContact(0).thisCollider != null
            && collision.GetContact(0).thisCollider.GetComponent<RampSurface>() != null;
    }
}
