using UnityEngine;

// Фоновая музыка арены (Resources/Music/ArenaTheme - бесшовный цикл). ArenaHUD добавляет компонент
// сам. На экране выбора машины трек звучит приглушённо (фильтр низких частот, "за стенкой
// гаража"), со стартом раунда фильтр открывается, по окончании раунда музыка затихает.
// M - выключить/включить музыку.
public class ArenaMusic : MonoBehaviour
{
    [Tooltip("Путь к треку внутри Resources")]
    public string clipPath = "Music/ArenaTheme";
    [Range(0f, 1f)] public float volume = 0.45f;
    [Tooltip("Громкость на экране выбора машины и после конца раунда (доля от volume)")]
    [Range(0f, 1f)] public float menuVolumeFactor = 0.7f;
    [Tooltip("Частота среза фильтра на экране выбора машины (Гц)")]
    public float menuCutoff = 900f;
    public KeyCode muteKey = KeyCode.M;

    AudioSource source;
    AudioLowPassFilter lowPass;
    bool muted;

    void Awake()
    {
        AudioClip clip = Resources.Load<AudioClip>(clipPath);
        if(clip == null){
            Debug.LogWarning("ArenaMusic: не найден трек Resources/" + clipPath, this);
            enabled = false;
            return;
        }

        source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.spatialBlend = 0f;
        source.priority = 0;
        // Звуки машин на экране выбора на паузе (AudioListener.pause), музыка - нет.
        source.ignoreListenerPause = true;
        source.volume = 0f;
        lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = InMenu() ? menuCutoff : 22000f;
        source.Play();
    }

    static bool InMenu()
    {
        ArenaRound round = ArenaRound.Instance;
        return round != null && (round.AwaitingPlayerSelection || round.IsOver);
    }

    void Update()
    {
        if(Input.GetKeyDown(muteKey)) muted = !muted;

        bool menu = InMenu();
        float targetVolume = muted ? 0f : volume * (menu ? menuVolumeFactor : 1f);
        float targetCutoff = menu ? menuCutoff : 22000f;

        // unscaledDeltaTime - на экране выбора Time.timeScale = 0.
        float dt = Time.unscaledDeltaTime;
        source.volume = Mathf.MoveTowards(source.volume, targetVolume, dt * 0.6f);
        lowPass.cutoffFrequency = Mathf.Exp(Mathf.MoveTowards(Mathf.Log(lowPass.cutoffFrequency), Mathf.Log(targetCutoff), dt * 2.5f));
    }
}
