using System.Collections.Generic;
using System.Text;
using UnityEngine;
using TMPro;

// Повесить на любой объект в сцене (один на сцену), назначить TMP_Text на Canvas в поле
// Frag Text - показывает таблицу фрагов. "Имя игрока" - это gameObject.name машины (например,
// "SportCar", "LowRider (1)"), как и было указано в задаче. CarHealth.Die() вызывает
// AddFrag(), когда известно, кто нанёс смертельный удар.
public class FragBoard : MonoBehaviour
{
    [Tooltip("TMP_Text (TextMeshPro, на Canvas), куда выводится таблица фрагов")]
    public TMP_Text fragText;

    static FragBoard instance;
    static readonly Dictionary<string, int> frags = new Dictionary<string, int>();

    void Awake()
    {
        instance = this;

        // frags - static, поэтому переживает SceneManager.LoadScene() (как раз то, что вызывает
        // GameManager.RestartScene()) - без явной очистки старые фраги тянулись бы в новый матч.
        // Никакого PlayerPrefs/сохранения на диск тут нет и не должно быть - таблица только
        // в памяти на время текущего запуска игры.
        frags.Clear();
    }

    void Start()
    {
        RefreshText();
    }

    // killerName - имя машины-убийцы (gameObject.name). Вызывается извне (CarHealth.Die()),
    // а не каждый кадр - таблица меняется только по факту убийства, поэтому обновляем текст
    // сразу здесь же, а не пересчитываем его заново в Update() понапрасну.
    public static void AddFrag(string killerName)
    {
        if(string.IsNullOrEmpty(killerName)) return;

        frags[killerName] = frags.TryGetValue(killerName, out int current) ? current + 1 : 1;

        if(instance != null){
            instance.RefreshText();
        }
    }

    // Игрок пересел на другую машину (ArenaRound.RespawnPlayer): счёт идёт за игроком, а не за
    // машиной - фраги двух имён меняются местами.
    public static void Swap(string a, string b)
    {
        int fa = GetFrags(a), fb = GetFrags(b);
        frags[a] = fb;
        frags[b] = fa;
        if(instance != null) instance.RefreshText();
    }

    // Для ArenaHUD - он рисует фраги в своей таблице соперников.
    public static int GetFrags(string carName)
    {
        return frags.TryGetValue(carName, out int value) ? value : 0;
    }

    void RefreshText()
    {
        if(fragText == null) return;

        List<KeyValuePair<string, int>> sorted = new List<KeyValuePair<string, int>>(frags);
        sorted.Sort((a, b) => b.Value.CompareTo(a.Value));

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("<b><size=120%>FRAG BOARD</size></b>");

        if(sorted.Count == 0){
            // У <alpha=#80> в TMP нет закрывающего тега (не парный, в отличие от <color>) -
            // альфа-канал задаём прямо в HEX цвета (8 знаков: RRGGBBAA), у <color> закрывающий
            // тег есть.
            sb.Append("<i><color=#FFFFFF80>no kills yet</color></i>");
        }else{
            for(int i = 0; i < sorted.Count; i++){
                int place = i + 1;
                KeyValuePair<string, int> entry = sorted[i];

                // Топ-3 - золото/серебро/бронза, жирным; остальные - обычным белым.
                string color = PlaceColor(place);
                string line = $"{place}. {entry.Key} — {entry.Value}";

                if(place <= 3){
                    sb.AppendLine($"<b><color={color}>{line}</color></b>");
                }else{
                    sb.AppendLine($"<color={color}>{line}</color>");
                }
            }
        }

        fragText.text = sb.ToString();
    }

    static string PlaceColor(int place)
    {
        if(place == 1) return "#FFD700"; // золото
        if(place == 2) return "#C0C0C0"; // серебро
        if(place == 3) return "#CD7F32"; // бронза
        return "#FFFFFF";
    }
}
