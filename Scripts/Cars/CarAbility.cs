using System.Collections.Generic;
using UnityEngine;

// Особая способность машины (клавиша E / кнопка "СПЕЦ" на телефоне): действует duration секунд,
// потом перезаряжается cooldown секунд. Боты включают её сами, когда это выгодно (AiWantsToUse).
// ArenaHUD показывает её отдельным слотом рядом с оружием.
public abstract class CarAbility : MonoBehaviour
{
    public KeyCode activateKey = KeyCode.E;
    public float duration = 3f;
    public float cooldown = 10f;

    public abstract string Title { get; }
    public abstract Color Color { get; }
    public abstract string Description { get; }
    public bool IsActive => activeLeft > 0f;
    public float CooldownLeft { get; private set; }

    protected PrometeoCarController car;
    protected CarHealth health;
    float activeLeft;

    protected virtual void Awake()
    {
        car = GetComponent<PrometeoCarController>();
        health = GetComponent<CarHealth>();
    }

    protected virtual void Update()
    {
        if(Time.timeScale == 0f) return;
        if(health != null && health.isDead){
            if(IsActive) Stop();
            return;
        }

        // В поле помех глушилки способность обрывается и не включается (перезарядка идёт).
        bool jammed = JammerAura.IsJammed(this);
        if(IsActive && jammed) Stop();

        if(IsActive){
            activeLeft -= Time.deltaTime;
            Tick();
            if(activeLeft <= 0f) Stop();
            return;
        }

        if(CooldownLeft > 0f){
            CooldownLeft -= Time.deltaTime;
            return;
        }

        bool wants = car.isPlayerControlled
            ? Input.GetKeyDown(activateKey) || TouchControls.Consume(TouchControls.Tap.Special)
            : car.enabled && AiWantsToUse();
        if(wants && !jammed){
            activeLeft = duration;
            CooldownLeft = cooldown;
            Begin();
        }
    }

    void Stop()
    {
        activeLeft = 0f;
        End();
    }

    protected abstract void Begin();
    protected abstract void Tick();
    protected abstract void End();
    protected abstract bool AiWantsToUse();

    // Живые соперники в радиусе (без себя). Машины под защитой поля помех глушилки не в счёт.
    protected IEnumerable<PrometeoCarController> EnemiesWithin(float radius)
    {
        foreach(PrometeoCarController other in PrometeoCarController.AllCars){
            if(other == null || other == car) continue;
            CarHealth h = other.GetComponent<CarHealth>();
            if(h != null && h.isDead) continue;
            if(JammerAura.Shields(other)) continue;
            if((other.transform.position - transform.position).sqrMagnitude <= radius * radius) yield return other;
        }
    }
}
