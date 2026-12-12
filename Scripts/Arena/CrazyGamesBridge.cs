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
