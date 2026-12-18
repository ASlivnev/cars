using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL
using Playgama;
using Playgama.Modules.Advertisement;
using Playgama.Modules.Platform;
#endif

// Всё общение игры с площадкой - через Playgama Bridge (пакет com.playgama.bridge). Bridge
// инициализирует шаблон страницы ещё до запуска Unity, поэтому здесь остаётся дочитать сохранения:
// хранилище площадки асинхронное, а игра читает их синхронно - все ключи загружаются заранее, до Ready.
// Вне WebGL-сборки (редактор, другие платформы) площадки нет: сохранения в PlayerPrefs, реклама
// не показывается. Код пакета сам компилируется только под WebGL - отсюда #if UNITY_WEBGL.
//
// Init вызывает ArenaRound.Awake. Rewarded - в гараже, Interstitial - по кнопке «Играть снова».
public static class PlatformBridge
{
    // Все ключи, которые игра хранит через GetString/SetString.
    static readonly List<string> SavedKeys = new List<string>{ Garage.SaveKey, ArenaTraining.SaveKey, "arena.bestKills.v1" };
    static readonly Dictionary<string, string> saved = new Dictionary<string, string>();
    static readonly List<Action> whenReady = new List<Action>();
    static bool initStarted;

#if UNITY_WEBGL && !UNITY_EDITOR
    const bool Usable = true;
#else
    const bool Usable = false;
#endif

    public static bool Ready { get; private set; } = !Usable;

    public static void Init()
    {
        Application.runInBackground = true;
        if(initStarted || !Usable) return;
        initStarted = true;
#if UNITY_WEBGL
        Debug.Log("PlatformBridge: Playgama init, platform " + Bridge.platform.id);
        PlatformMuted = !Bridge.platform.isAudioEnabled;
        Bridge.platform.audioStateChanged += enabled => {
            if(PlatformMuted == !enabled) return;
            PlatformMuted = !enabled;
            PlatformMuteChanged?.Invoke();
        };
        Bridge.platform.pauseStateChanged += paused => { platformPaused = paused; ApplySuspend(); };
        Bridge.advertisement.interstitialStateChanged += OnInterstitial;
        Bridge.advertisement.rewardedStateChanged += OnRewarded;
        Debug.Log("PlatformBridge: loading saves");
        Bridge.storage.Get(SavedKeys, (ok, values) => {
            Debug.Log("PlatformBridge: saves loaded, ok=" + ok);
            // Опоздавший ответ не затирает то, что игра уже успела сохранить сама.
            for(int i = 0; ok && values != null && i < values.Count && i < SavedKeys.Count; i++){
                if(!string.IsNullOrEmpty(values[i]) && !saved.ContainsKey(SavedKeys[i])) saved[SavedKeys[i]] = values[i];
            }
            if(Ready) Garage.Load();
            BecomeReady();
        });
        // Хранилище площадки может не ответить - игра всё равно стартует (с чистыми сохранениями).
        new GameObject("Bridge Storage Timeout").AddComponent<StorageTimeout>();
#endif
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
            Debug.LogWarning("PlatformBridge: хранилище Playgama не ответило за 3 с");
            BecomeReady();
            Destroy(gameObject);
        }
    }

    static void BecomeReady()
    {
        if(Ready) return;
        Ready = true;
#if UNITY_WEBGL
        // Сначала - сигнал площадке: без него Playgama не убирает свою заставку.
        Bridge.platform.SendMessage(PlatformMessage.GameReady);
        Debug.Log("PlatformBridge: game_ready sent");
#endif
        Loc.Reset();   // язык площадки
        foreach(Action action in whenReady.ToArray()) action();
        whenReady.Clear();
    }

    public static void WhenReady(Action action)
    {
        if(Ready) action();
        else whenReady.Add(action);
    }

    // Звук выключен на площадке - глушим всё, иначе действует кнопка звука игры (ArenaHUD).
    public static bool PlatformMuted { get; private set; }
    public static event Action PlatformMuteChanged;

    // Язык игрока по данным площадки ("ru", "en"). Пусто - площадки нет (Loc берёт язык системы).
    public static string Locale
    {
        get
        {
#if UNITY_WEBGL
            if(Usable) return Bridge.platform.language ?? "";
#endif
            return "";
        }
    }

    // Телефон или планшет - по данным площадки, не по сенсорному экрану (он есть у многих ноутбуков).
    public static bool IsMobileDevice
    {
        get
        {
#if UNITY_WEBGL
            if(Usable){
                var type = Bridge.device.type;
                return type == Playgama.Modules.Device.DeviceType.Mobile || type == Playgama.Modules.Device.DeviceType.Tablet;
            }
#endif
            return Application.isMobilePlatform;
        }
    }

    // ------------------------------------------------------------------ события игры

    static bool levelStarted, gameplayRunning;

    // Игрок в бою (едет на машине). Останавливается на экране гибели, в гараже и в конце раунда.
    public static void SetGameplay(bool running)
    {
        if(running == gameplayRunning || !Usable || !Ready) return;
        gameplayRunning = running;
        Debug.Log(running ? "PlatformBridge: gameplay start" : "PlatformBridge: gameplay stop");
#if UNITY_WEBGL
        PlatformMessage message = running ? (levelStarted ? PlatformMessage.LevelResumed : PlatformMessage.LevelStarted) : PlatformMessage.LevelPaused;
        Bridge.platform.SendMessage(message);
#endif
        levelStarted = true;
    }

    // Яркий момент (трофей). У Playgama отдельного события нет.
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

    public static bool AdInProgress { get; private set; }

    public static bool RewardedAvailable
    {
        get
        {
#if UNITY_WEBGL
            if(Usable && Ready) return Bridge.advertisement.isRewardedSupported;
#endif
            return false;
        }
    }

    static Action interstitialDone, rewardedDone, rewardedFailed;
    static bool rewardEarned;

    // Межстраничная реклама между раундами. Нет рекламы - игра просто продолжается.
    public static void ShowBetweenRounds(Action continueGame)
    {
        if(AdInProgress) return;
#if UNITY_WEBGL
        if(Usable && Ready && Bridge.advertisement.isInterstitialSupported){
            SetGameplay(false);
            AdInProgress = true;
            interstitialDone = continueGame;
            Bridge.advertisement.ShowInterstitial();
            return;
        }
#endif
        continueGame();
    }

    // onReward - только если ролик досмотрен. Ошибка или закрыли раньше - onFailed.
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
#if UNITY_WEBGL
        Bridge.advertisement.ShowRewarded();
#endif
    }

#if UNITY_WEBGL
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
#endif

    // ------------------------------------------------------------------ сохранения

    public static string GetString(string key, string defaultValue)
    {
        if(Usable) return saved.TryGetValue(key, out string value) ? value : defaultValue;
        return PlayerPrefs.GetString(key, defaultValue);
    }

    public static void SetString(string key, string value)
    {
        if(Usable){
            if(!SavedKeys.Contains(key)) Debug.LogWarning("PlatformBridge: ключ не загружается при старте - " + key);
            // Гараж сохраняется часто (аренда) - в консоль только остальные ключи.
            if(key != Garage.SaveKey) Debug.Log("PlatformBridge: saved " + key + " = " + value);
            saved[key] = value;
#if UNITY_WEBGL
            Bridge.storage.Set(key, value);
#endif
            return;
        }
        PlayerPrefs.SetString(key, value);
        PlayerPrefs.Save();
    }
}
