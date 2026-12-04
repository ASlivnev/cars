using UnityEngine;

// Вампиризм скорой (Vampulance): любой урон, который машина наносит соперникам (таран, пулемёт,
// мины), часть его возвращается ей прочностью.
public class VampireDrain : MonoBehaviour
{
    [Range(0f, 1f)] public float lifesteal = 0.5f;

    CarHealth health;

    void Awake() => health = GetComponent<CarHealth>();
    void OnEnable() => CarHealth.AnyDamaged += OnAnyDamaged;
    void OnDisable() => CarHealth.AnyDamaged -= OnAnyDamaged;

    void OnAnyDamaged(CarHealth victim, CarHealth attacker, float amount)
    {
        if(attacker != health || victim == health || health == null) return;
        float healed = health.Heal(amount * lifesteal);
        if(healed >= 1f) DamagePopup.ShowHeal(transform.position + Vector3.up * 2.6f, healed);
    }
}
