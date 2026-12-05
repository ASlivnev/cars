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

    void OnEnable() => AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;

    void OnDestroy()
    {
        AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
        if(instance == this) instance = null;
    }

    // Сменилось устройство вывода (наушники подключили/отключили, Bluetooth перешёл в режим
    // гарнитуры с другой частотой) - без перезапуска звук на macOS может играть медленно и ниже
    // тоном. Перезапускаем звук с настройками нового устройства; перезапуск останавливает все
    // источники - зацикленные (моторы, музыка) включаем обратно.
    void OnAudioConfigurationChanged(bool deviceWasChanged)
    {
        if(!deviceWasChanged) return;
        AudioSettings.Reset(AudioSettings.GetConfiguration());
        foreach(AudioSource source in FindObjectsByType<AudioSource>()){
            if(source.loop && source.isActiveAndEnabled && source.clip != null) source.Play();
        }
    }

    void LateUpdate()
    {
        if(target == null || !IsPlayer(target)) target = FindPlayer();
        if(target == null) return;
        // Лево/право - как на экране: слушатель смотрит туда же, куда камера (по горизонтали),
        // а не по курсу машины, иначе на развороте звуки "менялись бы ушами".
        Camera cam = Camera.main;
        float yaw = cam != null ? cam.transform.eulerAngles.y : target.eulerAngles.y;
        transform.SetPositionAndRotation(target.position, Quaternion.Euler(0f, yaw, 0f));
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
