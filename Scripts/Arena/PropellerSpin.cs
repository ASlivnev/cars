using UnityEngine;

// Вращает пропеллер самолёта "Камикадзе" вокруг его оси (локальная Z): на холостых медленно,
// с ростом скорости машины - быстрее. Пропеллер - отдельный меш, вырезанный MeshyCarBuilder из
// модели Meshy, с центром на оси вращения.
public class PropellerSpin : MonoBehaviour
{
    public float idleSpeed = 600f;      // град/с на месте
    public float speedPerKmH = 25f;     // прибавка град/с на каждый км/ч

    PrometeoCarController car;

    void Awake()
    {
        car = GetComponentInParent<PrometeoCarController>();
    }

    void Update()
    {
        float kmh = car != null && car.enabled ? Mathf.Abs(car.carSpeed) : 0f;
        if(car != null && !car.enabled) return; // разбитый самолёт - пропеллер стоит
        transform.Rotate(0f, 0f, (idleSpeed + kmh * speedPerKmH) * Time.deltaTime, Space.Self);
    }
}
