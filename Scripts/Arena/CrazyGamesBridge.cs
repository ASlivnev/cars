#if PLAYGAMA
using System;
using System.Collections.Generic;
using Playgama;
using Playgama.Modules.Advertisement;
using Playgama.Modules.Platform;
using UnityEngine;

// Сборка для Playgama (флаг PLAYGAMA ставит PlaygamaSetup.ReleaseBuild): тот же интерфейс, что и
// для CrazyGames ниже, поверх Playgama Bridge. Bridge инициализирует шаблон страницы ещё до запуска
// Unity, поэтому здесь остаётся дочитать сохранения: хранилище площадки асинхронное, а игра читает
// их синхронно - все ключи загружаются заранее, до Ready.
public static class CrazyGamesBridge
{
    // Все ключи, которые игра хранит через GetString/SetString.
    static readonly List<string> SavedKeys = new List<string>{ "arena_garage_v1", ArenaTraining.SaveKey, "arena.bestKills.v1" };
    static readonly Dictionary<string, string> saved = new Dictionary<string, string>();
    static readonly List<Action> whenReady = new List<Action>();
    static bool initStarted, levelStarted, gameplayRunning;

    static bool Usable => Application.platform == RuntimePlatform.WebGLPlayer;

    public static bool Ready { get; private set; } = Application.platform != RuntimePlatform.WebGLPlayer;

    public static void Init()
    {
        Application.runInBackground = true;
        if(initStarted || !Usable) return;
        initStarted = true;
        Debug.Log("CrazyGamesBridge: Playgama init, platform " + Bridge.platform.id);
        PlatformMuted = !Bridge.platform.isAudioEnabled;
        Bridge.platform.audioStateChanged += enabled => {
            if(PlatformMuted == !enabled) return;
            PlatformMuted = !enabled;
            PlatformMuteChanged?.Invoke();
        };
        Bridge.platform.pauseStateChanged += paused => { platformPaused = paused; ApplySuspend(); };
        Bridge.advertisement.interstitialStateChanged += OnInterstitial;
        Bridge.advertisement.rewardedStateChanged += OnRewarded;
        Debug.Log("CrazyGamesBridge: loading saves");
        Bridge.storage.Get(SavedKeys, (ok, values) => {
            Debug.Log("CrazyGamesBridge: saves loaded, ok=" + ok);
            // Опоздавший ответ не затирает то, что игра уже успела сохранить сама.
            for(int i = 0; ok && values != null && i < values.Count && i < SavedKeys.Count; i++){
                if(!string.IsNullOrEmpty(values[i]) && !saved.ContainsKey(SavedKeys[i])) saved[SavedKeys[i]] = values[i];
            }
            if(Ready) Garage.Load();
            BecomeReady();
        });
        // Хранилище площадки может не ответить - игра всё равно стартует (с чистыми сохранениями).
        new GameObject("Bridge Storage Timeout").AddComponent<StorageTimeout>();
    }

    // Реальное время: пока игрок выбирает машину, игровое время стоит (timeScale = 0).
    sealed class StorageTimeout : MonoBehaviour
    {
        float deadline;
        void Start() => deadline = Time.realtimeSinceStartup + 3f;
        void Update()
        {
            if(Ready){ Destroy(gameObject); return; }
            if(Time.realtimeSinceStartup < deadline) return;
            Debug.LogWarning("CrazyGamesBridge: хранилище Playgama не ответило за 3 с");
            BecomeReady();
            Destroy(gameObject);
        }
    }

    static void BecomeReady()
    {
        if(Ready) return;
        Ready = true;
        // Сначала - сигнал площадке: без него Playgama не убирает свою заставку.
        Bridge.platform.SendMessage(PlatformMessage.GameReady);
        Debug.Log("CrazyGamesBridge: game_ready sent");
        Loc.Reset();   // язык площадки
        foreach(Action action in whenReady.ToArray()) action();
        whenReady.Clear();
    }

    public static bool PlatformMuted { get; private set; }
    public static event Action PlatformMuteChanged;

    public static string Locale => Usable ? Bridge.platform.language ?? "" : "";

    public static bool IsMobileDevice
    {
        get
        {
            if(Usable){
                var type = Bridge.device.type;
                return type == Playgama.Modules.Device.DeviceType.Mobile || type == Playgama.Modules.Device.DeviceType.Tablet;
            }
            return Application.isMobilePlatform;
        }
    }

    public static void WhenReady(Action action)
    {
        if(Ready) action();
        else whenReady.Add(action);
    }

    // ------------------------------------------------------------------ события игры

    public static void SetGameplay(bool running)
    {
        if(running == gameplayRunning || !Usable || !Ready) return;
        gameplayRunning = running;
        PlatformMessage message = running ? (levelStarted ? PlatformMessage.LevelResumed : PlatformMessage.LevelStarted) : PlatformMessage.LevelPaused;
        levelStarted = true;
        Bridge.platform.SendMessage(message);
    }

    public static void HappyTime() { }

    // ------------------------------------------------------------------ пауза на время рекламы

    // Реклама и сама площадка (вкладка скрыта) останавливают игру и звук. Время возвращается
    // прежним: игра могла уже стоять на своей паузе.
    static bool platformPaused, suspended;
    static float savedTimeScale = 1f;
    static bool savedAudioPause;

    static void ApplySuspend()
    {
        bool suspend = platformPaused || AdInProgress;
        if(suspend == suspended) return;
        suspended = suspend;
        if(suspend){
            savedTimeScale = Time.timeScale;
            savedAudioPause = AudioListener.pause;
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }else{
            Time.timeScale = savedTimeScale;
            AudioListener.pause = savedAudioPause;
        }
    }

    // ------------------------------------------------------------------ реклама

    public static bool RewardedAvailable => Usable && Ready && Bridge.advertisement.isRewardedSupported;
    public static bool AdInProgress { get; private set; }

    static Action interstitialDone, rewardedDone, rewardedFailed;
    static bool rewardEarned;

    public static void ShowBetweenRounds(Action continueGame)
    {
        if(AdInProgress) return;
        if(!Usable || !Ready || !Bridge.advertisement.isInterstitialSupported){
            continueGame();
            return;
        }
        SetGameplay(false);
        AdInProgress = true;
        interstitialDone = continueGame;
        Bridge.advertisement.ShowInterstitial();
    }

    static void OnInterstitial(InterstitialState state)
    {
        if(interstitialDone == null) return;
        if(state == InterstitialState.Opened) ApplySuspend();
        if(state != InterstitialState.Closed && state != InterstitialState.Failed) return;
        Action done = interstitialDone;
        interstitialDone = null;
        AdInProgress = false;
        ApplySuspend();
        done();
    }

    public static void ShowRewarded(Action onReward, Action onFailed)
    {
        if(!RewardedAvailable || AdInProgress){
            onFailed?.Invoke();
            return;
        }
        AdInProgress = true;
        SetGameplay(false);
        rewardEarned = false;
        rewardedDone = onReward;
        rewardedFailed = onFailed;
        Bridge.advertisement.ShowRewarded();
    }

    static void OnRewarded(RewardedState state)
    {
        if(rewardedDone == null && rewardedFailed == null) return;
        if(state == RewardedState.Opened) ApplySuspend();
        if(state == RewardedState.Rewarded) rewardEarned = true;
        if(state != RewardedState.Closed && state != RewardedState.Failed) return;
        Action done = rewardEarned ? rewardedDone : rewardedFailed;
        rewardedDone = rewardedFailed = null;
        AdInProgress = false;
        ApplySuspend();
        done?.Invoke();
    }

    // ------------------------------------------------------------------ сохранения

    public static string GetString(string key, string defaultValue)
    {
        if(Usable) return saved.TryGetValue(key, out string value) ? value : defaultValue;
        return PlayerPrefs.GetString(key, defaultValue);
    }

    public static void SetString(string key, string value)
    {
        if(Usable){
            if(!SavedKeys.Contains(key)) Debug.LogWarning("CrazyGamesBridge: ключ не загружается при старте - " + key);
            saved[key] = value;
            Bridge.storage.Set(key, value);
            return;
        }
        PlayerPrefs.SetString(key, value);
        PlayerPrefs.Save();
    }
}
#else
using System;
using System.Collections.Generic;
using CrazyGames;
using UnityEngine;

// Всё общение игры с CrazyGames SDK (Assets/CrazySDK) - в одном месте. Вне CrazyGames (сборка на
// другой площадке, не WebGL) SDK недоступен: тогда сохранения идут в PlayerPrefs, реклама не
// показывается (награду за неё не дают), события gameplay/happytime просто пропускаются.
//
// Init вызывает ArenaRound.Awake (SDK просит не инициализировать его из RuntimeInitializeOnLoadMethod).
// Rewarded - в гараже, Midgame - по кнопке «Играть снова» после раунда.
// На время ролика SDK сам ставит игру на паузу и глушит звук (CrazyGamesSettings.pauseGameDuringAd).
public static class CrazyGamesBridge
{
    static bool initStarted;
    static readonly List<Action> whenReady = new List<Action>();

    static bool Usable => CrazySDK.IsAvailable && (Application.isEditor || Application.platform == RuntimePlatform.WebGLPlayer);

    // SDK готов к работе (или его нет - тогда работаем без него).
    public static bool Ready => !Usable || CrazySDK.IsInitialized;

    public static void Init()
    {
        // Загрузка и инициализация SDK идут и без фокуса на игре (см. CrazyGamesSetup).
        Application.runInBackground = true;
        if(initStarted || !Usable) return;
        initStarted = true;
        CrazySDK.Init(() => {
            // Площадка может попросить выключить звук (настройка игрока на CrazyGames).
            ApplySettings(CrazySDK.Game.Settings);
            CrazySDK.Game.AddSettingsChangeListener(ApplySettings);
            Loc.Reset();   // язык теперь известен - берём его у площадки
            foreach(Action action in whenReady.ToArray()) action();
            whenReady.Clear();
        });
    }

    // Звук выключен на площадке - глушим всё, иначе действует кнопка звука игры (ArenaHUD).
    public static bool PlatformMuted { get; private set; }
    public static event Action PlatformMuteChanged;

    static void ApplySettings(GameSettings settings)
    {
        bool muted = settings != null && settings.muteAudio;
        if(muted == PlatformMuted) return;
        PlatformMuted = muted;
        PlatformMuteChanged?.Invoke();
    }

    // Язык игрока по данным площадки ("en-US", "ru-RU"). Пусто - SDK нет (Loc берёт язык системы).
    public static string Locale
    {
        get
        {
            if(Usable && CrazySDK.IsInitialized) return CrazySDK.User.SystemInfo?.locale ?? "";
            return "";
        }
    }

    // Телефон или планшет. На CrazyGames - по данным площадки о устройстве: определять по сенсорному
    // экрану площадка запрещает (он есть у многих ноутбуков). Вне площадки - как говорит Unity.
    public static bool IsMobileDevice
    {
        get
        {
            if(Usable && CrazySDK.IsInitialized && !Application.isEditor){
                string type = CrazySDK.User.SystemInfo?.device?.type;
                if(!string.IsNullOrEmpty(type)) return type == "mobile" || type == "tablet";
            }
            return Application.isMobilePlatform;
        }
    }

    public static void WhenReady(Action action)
    {
        if(Ready) action();
        else whenReady.Add(action);
    }

    // ------------------------------------------------------------------ события игры

    static bool gameplayRunning;

    // Игрок в бою (едет на машине). Останавливается на экране гибели, в гараже и в конце раунда.
    public static void SetGameplay(bool running)
    {
        if(running == gameplayRunning || !Usable || !CrazySDK.IsInitialized) return;
        gameplayRunning = running;
        if(running) CrazySDK.Game.GameplayStart();
        else CrazySDK.Game.GameplayStop();
    }

    // Яркий момент (трофей) - площадка может показать конфетти и т.п.
    public static void HappyTime()
    {
        if(Usable && CrazySDK.IsInitialized) CrazySDK.Game.HappyTime();
    }

    // ------------------------------------------------------------------ реклама

    public static bool RewardedAvailable => Usable && CrazySDK.IsInitialized;
    public static bool AdInProgress { get; private set; }

    public static void ShowBetweenRounds(Action continueGame)
    {
        if(AdInProgress) return;
        if(!Usable || !CrazySDK.IsInitialized){
            continueGame();
            return;
        }
        SetGameplay(false);
        AdInProgress = true;
        bool completed = false;
        void Finish(){
            if(completed) return;
            completed = true;
            AdInProgress = false;
            continueGame();
        }
        try{
            CrazySDK.Ad.RequestAd(CrazyAdType.Midgame, () => {}, error => Finish(), Finish);
        }catch(Exception ex){
            Debug.LogWarning("Midgame: " + ex.Message);
            Finish();
        }
    }

    // onReward - только если ролик досмотрен (adFinished). При ошибке (нет рекламы, блокировщик)
    // награды нет - onFailed.
    public static void ShowRewarded(Action onReward, Action onFailed)
    {
        if(!RewardedAvailable || AdInProgress){
            onFailed?.Invoke();
            return;
        }
        AdInProgress = true;
        SetGameplay(false);
        CrazySDK.Ad.RequestAd(CrazyAdType.Rewarded,
            () => { },
            error => {
                AdInProgress = false;
                Debug.Log("CrazyGamesBridge: rewarded ad error " + error);
                onFailed?.Invoke();
            },
            () => {
                AdInProgress = false;
                onReward?.Invoke();
            });
    }

    // ------------------------------------------------------------------ сохранения

    // На CrazyGames данные хранятся у площадки (CrazySDK.Data - переживают смену устройства),
    // иначе - PlayerPrefs.
    public static string GetString(string key, string defaultValue)
    {
        if(Usable && CrazySDK.IsInitialized) return CrazySDK.Data.GetString(key, defaultValue);
        return PlayerPrefs.GetString(key, defaultValue);
    }

    public static void SetString(string key, string value)
    {
        if(Usable && CrazySDK.IsInitialized){
            CrazySDK.Data.SetString(key, value);
            return;
        }
        PlayerPrefs.SetString(key, value);
        PlayerPrefs.Save();
    }
}
#endif
