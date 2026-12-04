using UnityEngine;

// Единственный AudioListener сцены. Раньше слушатель стоял на префабах машин, и звук зависел от
// выбранной машины: у F1, SmallCar и Zaporozhets его не было вовсе (тишина), у LowRider их два
// (второй оставался включённым и у бота - звук шёл с его места), а на экране выбора машины
// слушателя не было ни у кого. Теперь слушатели на машинах выключены (CarRole), а этот сам
// ездит за машиной игрока; пока её нет (экран выбора, между гибелью и возрождением) - стоит
// на месте. Создаётся сам, первым CarRole.
public class PlayerAudioListener : MonoBehaviour
{
    static PlayerAudioListener instance;
    Transform target;

    public static void Ensure()
    {
        if(instance != null) return;
        var go = new GameObject("Player Audio Listener");
        instance = go.AddComponent<PlayerAudioListener>();
        go.AddComponent<AudioListener>();
    }

    void OnDestroy()
    {
        if(instance == this) instance = null;
    }

    void LateUpdate()
    {
        if(target == null || !IsPlayer(target)) target = FindPlayer();
        if(target != null) transform.SetPositionAndRotation(target.position, target.rotation);
    }

    static bool IsPlayer(Transform car)
    {
        CarRole role = car.GetComponent<CarRole>();
        return role != null && role.isPlayer;
    }

    static Transform FindPlayer()
    {
        foreach(PrometeoCarController car in PrometeoCarController.AllCars){
            if(car != null && car.isActiveAndEnabled && IsPlayer(car.transform)) return car.transform;
        }
        return null;
    }
}
