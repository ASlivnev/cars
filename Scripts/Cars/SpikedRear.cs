using System.Collections.Generic;
using UnityEngine;

// "Дикобраз" (Rampage): корма утыкана шипами. Кто таранит машину сзади, получает урон сам - тем
// больше, чем сильнее удар, - и отлетает назад. Сама машина от удара в корму урона не получает
// (CarHealth атакующего пропускает такой удар через HitsSpikes). MeshyCarBuilder вешает
// компонент на машины с CarDef.spikedRear.
public class SpikedRear : MonoBehaviour
{
    [Tooltip("Какая доля длины машины от кормы считается колючей")]
    [Range(0.1f, 0.6f)] public float spikedShare = 0.35f;
    [Tooltip("Удар слабее этой скорости сближения (км/ч) не ранит")]
    public float minImpactSpeed = 12f;
    [Tooltip("Скорость сближения (км/ч), на которой атакующий теряет maxShare своей прочности")]
    public float fullImpactSpeed = 90f;
    [Range(0f, 1f)] public float minShare = 0.12f;
    [Range(0f, 1f)] public float maxShare = 0.55f;
    [Tooltip("Скорость (м/с), с которой атакующего отбрасывает от шипов")]
    public float knockback = 7f;
    public float cooldown = 1f;

    CarHealth health;
    float rearZ;
    readonly Dictionary<CarHealth, float> lastHit = new Dictionary<CarHealth, float>();

    // Все колючие машины на сцене - боты объезжают их корму (EnemyCarAI).
    public static readonly List<SpikedRear> All = new List<SpikedRear>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Awake()
    {
        health = GetComponent<CarHealth>();

        // Габарит машины по коллайдерам кузова в её осях - отсюда граница колючей зоны.
        float minZ = float.MaxValue, maxZ = float.MinValue;
        foreach(Collider c in GetComponentsInChildren<Collider>()){
            if(c.isTrigger || c is WheelCollider) continue;
            Bounds b = c.bounds;
            foreach(Vector3 corner in new[]{ b.min, b.max }){
                float z = transform.InverseTransformPoint(corner).z;
                minZ = Mathf.Min(minZ, z);
                maxZ = Mathf.Max(maxZ, z);
            }
        }
        if(minZ > maxZ){ minZ = -2.5f; maxZ = 2.5f; }
        rearZ = minZ + (maxZ - minZ) * spikedShare;
    }

    // Удар пришёлся в колючую корму машины spiked?
    public static bool HitsSpikes(CarHealth spiked, Collision collision)
    {
        if(spiked == null || collision.contactCount == 0) return false;
        SpikedRear spikes = spiked.GetComponent<SpikedRear>();
        return spikes != null && spikes.IsRearContact(collision);
    }

    bool IsRearContact(Collision collision)
    {
        for(int i = 0; i < collision.contactCount; i++){
            if(transform.InverseTransformPoint(collision.GetContact(i).point).z < rearZ) return true;
        }
        return false;
    }

    void OnCollisionEnter(Collision collision)
    {
        if(health != null && health.isDead) return;
        CarHealth attacker = collision.collider.GetComponentInParent<CarHealth>();
        if(attacker == null || attacker == health || attacker.isDead || !IsRearContact(collision)) return;

        float impact = collision.relativeVelocity.magnitude * 3.6f;
        if(impact < minImpactSpeed) return;
        if(lastHit.TryGetValue(attacker, out float t) && Time.time - t < cooldown) return;
        lastHit[attacker] = Time.time;

        float share = Mathf.Lerp(minShare, maxShare, Mathf.InverseLerp(minImpactSpeed, fullImpactSpeed, impact));
        attacker.TakeDamage(attacker.maxHealth * share, health);

        Rigidbody rb = attacker.GetComponent<Rigidbody>();
        if(rb != null && !attacker.isDead){
            Vector3 away = attacker.transform.position - transform.position;
            away.y = 0f;
            rb.linearVelocity = away.normalized * knockback + Vector3.up * 2.5f;
        }
    }
}
