using UnityEngine;

// Мина, оставленная машиной через CarMineDropper. Взрывается, когда на неё наезжает ЛЮБАЯ
// машина - включая ту, что её поставила. Коллайдер - триггер: мина не должна физически толкать
// машину как препятствие, только регистрировать наезд.
[RequireComponent(typeof(Collider))]
public class CarMine : MonoBehaviour
{
    [Tooltip("Через сколько секунд после установки мина взводится и начинает реагировать на наезд. Нужна не для защиты владельца навсегда, а только чтобы мина не срабатывала мгновенно от коллайдера самой машины, которая её только что поставила и в этот момент стоит прямо на ней")]
    public float armDelay = 1f;

    [HideInInspector] public float damagePercent;
    // >0 - фиксированный урон вместо доли прочности (гроб катафалка).
    [HideInInspector] public float flatDamage;
    [HideInInspector] public GameObject explosionEffectPrefab;
    // Кто поставил мину - ему засчитывается фраг, если мина добьёт соперника.
    [HideInInspector] public CarHealth owner;

    [Tooltip("AudioSource со звуком взрыва - с уже назначенным в инспекторе AudioClip, как и остальные звуки в проекте (explosionSound/collisionSound у CarHealth и т.д.). Настраивается прямо на префабе мины")]
    [SerializeField] AudioSource explosionSound;

    float armTime;

    // Все мины на карте - EnemyCarAI объезжает те, что видит перед собой, и не сдаёт на них назад.
    public static readonly System.Collections.Generic.List<CarMine> Active = new System.Collections.Generic.List<CarMine>();

    void OnEnable() { Active.Add(this); }
    void OnDisable() { Active.Remove(this); }

    void Awake()
    {
        // isTrigger выставляем здесь, а не полагаемся на настройку в префабе - если забыть
        // поставить галочку на префабе мины, она бы толкала машины физикой как обычная стена.
        GetComponent<Collider>().isTrigger = true;
        armTime = Time.time + armDelay;
        SpatialAudio.ApplyAll(gameObject);   // взрыв мины/гроба слышно только рядом
    }

    void OnTriggerEnter(Collider other)
    {
        if(Time.time < armTime) return;

        CarHealth health = other.GetComponentInParent<CarHealth>();
        if(health == null || health.isDead) return;

        health.TakeDamage(flatDamage > 0f ? flatDamage : health.maxHealth * damagePercent, owner != health ? owner : null);
        Explode();
    }

    void Explode()
    {
        // Взрыв поменьше машинного; старый эффект - только если нового нет (см. CarExplosionFX).
        if(!CarExplosionFX.Spawn(transform.position, 0.7f) && explosionEffectPrefab != null){
            GameObject explosion = Instantiate(explosionEffectPrefab, transform.position, transform.rotation);
            Destroy(explosion, 2f);
        }

        // Коллайдер и меши прячем сразу - взорвавшаяся мина не должна сработать повторно или
        // висеть в воздухе, пока играет звук. Сам объект уничтожаем с задержкой на длину клипа,
        // иначе обычный Destroy(gameObject) этим же кадром оборвал бы Play(), не дав ему начаться.
        // Все коллайдеры: кроме триггера у мины/гроба есть твёрдый, на котором она лежит на земле.
        foreach(Collider c in GetComponents<Collider>()) c.enabled = false;
        Rigidbody body = GetComponent<Rigidbody>();
        if(body != null) body.isKinematic = true;
        foreach(Renderer meshRenderer in GetComponentsInChildren<Renderer>()){
            meshRenderer.enabled = false;
        }

        float destroyDelay = 0f;
        if(explosionSound != null){
            explosionSound.Play();
            destroyDelay = explosionSound.clip != null ? explosionSound.clip.length : 0f;
        }

        Destroy(gameObject, destroyDelay);
    }
}
