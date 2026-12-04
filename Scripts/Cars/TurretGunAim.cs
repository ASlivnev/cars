using UnityEngine;

// Пулемёт в башне (броневик, MeshyCarBuilder CarDef.turretGun): башня высокая, и горизонтальные
// пули шли бы над кузовами соперников, поэтому ствол сам доворачивается к ближайшей машине впереди
// - в пределах maxYaw по горизонтали и наклона [maxUp, maxDown]. Без цели смотрит прямо, чуть вниз.
// Пули вылетают по направлению ствола (точка выстрела - дочерняя), так что наводка - это прицел.
public class TurretGunAim : MonoBehaviour
{
    public float range = 50f;
    public float maxYaw = 30f;
    public float maxUp = 6f;
    public float maxDown = 16f;
    public float turnSpeed = 140f;   // град/сек
    public float idlePitch = 3f;

    PrometeoCarController car;
    Quaternion rest;

    void Awake()
    {
        car = GetComponentInParent<PrometeoCarController>();
        rest = transform.localRotation;
    }

    void LateUpdate()
    {
        Transform parent = transform.parent;
        Quaternion target = rest * Quaternion.Euler(idlePitch, 0f, 0f);
        float best = float.MaxValue;

        foreach(PrometeoCarController other in PrometeoCarController.AllCars){
            if(other == null || other == car) continue;
            CarHealth h = other.GetComponent<CarHealth>();
            if(h != null && h.isDead) continue;
            Vector3 aimPoint = other.transform.position + Vector3.up * 0.7f;
            Vector3 dir = parent.InverseTransformDirection(aimPoint - transform.position);
            float distance = dir.magnitude;
            if(distance > range || distance < 1f) continue;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            if(Mathf.Abs(yaw) > maxYaw) continue;
            float pitch = -Mathf.Asin(dir.y / distance) * Mathf.Rad2Deg;
            float score = distance * (1f + Mathf.Abs(yaw) / maxYaw);   // ближе и прямее - приоритетнее
            if(score < best){
                best = score;
                target = rest * Quaternion.Euler(Mathf.Clamp(pitch, -maxUp, maxDown), yaw, 0f);
            }
        }
        transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, turnSpeed * Time.deltaTime);
    }
}
