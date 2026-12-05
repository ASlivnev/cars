using System;
using System.Collections.Generic;
using CrazyGames;
using UnityEngine;

// Всё общение игры с CrazyGames SDK (Assets/CrazySDK) - в одном месте. Вне CrazyGames (сборка на
// другой площадке, не WebGL) SDK недоступен: тогда сохранения идут в PlayerPrefs, реклама не
// показывается (награду за неё не дают), события gameplay/happytime просто пропускаются.
//
// Init вызывает ArenaRound.Awake (SDK просит не инициализировать его из RuntimeInitializeOnLoadMethod).
// Реклама - только rewarded и только по кнопке в гараже: посреди боя реклама не показывается.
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
        if(initStarted || !Usable) return;
        initStarted = true;
        CrazySDK.Init(() => {
            foreach(Action action in whenReady.ToArray()) action();
            whenReady.Clear();
        });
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
