using System;
using System.Collections.Generic;
using UnityEngine;

// Гараж игрока: какие машины ему доступны. Сохраняется между запусками (PlatformBridge).
//
// - Запорожец (FreeCar) открыт всегда.
// - Остальные закрыты, пока игрок не уничтожит такую машину в бою - она становится трофеем и
//   открывается на RentSeconds секунд игры на ней (время идёт, только пока игрок на ней едет).
//   За раунд - не больше одного трофея.
// - Аренда кончилась - машина остаётся трофеем, но закрыта CooldownSeconds секунд реального
//   времени, потом снова открывается на RentSeconds. Rewarded-реклама в гараже открывает её сразу.
public static class Garage
{
    public const string FreeCar = "Zaporozhets";
    public const float RentSeconds = 600f;
    public const float CooldownSeconds = 600f;

    public enum Status { Free, Locked, Available, Cooldown }

    [Serializable]
    class CarState
    {
        public string name;
        public bool trophy;
        public float rentLeft;
        public long cooldownUntil;   // unix-время (сек), до которого машина закрыта
        public long trophyAt;        // unix-время последнего трофея - свежие показываются первыми
    }

    [Serializable]
    class SaveData
    {
        public List<CarState> cars = new List<CarState>();
        public string selected = FreeCar;
    }

    public const string SaveKey = "arena_garage_v1";
    static SaveData data;
    static float unsavedTime;

    // Трофей уже взят в этом раунде (сбрасывает ArenaRound в начале раунда).
    public static bool TrophyTakenThisRound { get; private set; }
    public static void ResetRound() => TrophyTakenThisRound = false;

    static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    static SaveData Data
    {
        get
        {
            if(data == null) Load();
            return data;
        }
    }

    // Перечитать сохранение (после инициализации SDK - данные площадки становятся доступны).
    public static void Load()
    {
        string json = PlatformBridge.GetString(SaveKey, "");
        data = null;
        if(!string.IsNullOrEmpty(json)){
            try{ data = JsonUtility.FromJson<SaveData>(json); }
            catch(Exception e){ Debug.LogWarning("Garage: не удалось прочитать сохранение: " + e.Message); }
        }
        if(data == null) data = new SaveData();
        if(data.cars == null) data.cars = new List<CarState>();
    }

    static void Save()
    {
        unsavedTime = 0f;
        PlatformBridge.SetString(SaveKey, JsonUtility.ToJson(Data));
    }

    static CarState Find(string car, bool create)
    {
        foreach(CarState s in Data.cars){
            if(s.name == car) return s;
        }
        if(!create) return null;
        var state = new CarState{ name = car };
        Data.cars.Add(state);
        return state;
    }

    public static Status StatusOf(string car)
    {
        if(car == FreeCar) return Status.Free;
        CarState s = Find(car, false);
        if(s == null || !s.trophy) return Status.Locked;
        if(s.rentLeft > 0f) return Status.Available;
        if(Now >= s.cooldownUntil){
            // Отстоялась - снова открыта на полный срок.
            s.rentLeft = RentSeconds;
            Save();
            return Status.Available;
        }
        return Status.Cooldown;
    }

    public static bool IsUsable(string car)
    {
        Status status = StatusOf(car);
        return status == Status.Free || status == Status.Available;
    }

    public static float RentLeft(string car) => Find(car, false)?.rentLeft ?? 0f;

    public static float CooldownLeft(string car)
    {
        CarState s = Find(car, false);
        return s == null ? 0f : Mathf.Max(0f, s.cooldownUntil - Now);
    }

    // Машина, выбранная в гараже последней (если она ещё доступна, иначе - Запорожец).
    public static string Selected
    {
        get => !string.IsNullOrEmpty(Data.selected) && IsUsable(Data.selected) ? Data.selected : FreeCar;
        set
        {
            if(Data.selected == value) return;
            Data.selected = value;
            Save();
        }
    }

    // Игрок уничтожил машину car. true - она стала трофеем (или трофей обновился: была закрыта,
    // снова открыта на полный срок). Уже доступные машины и Запорожец трофеем не считаются.
    public static bool TryAddTrophy(string car)
    {
        if(TrophyTakenThisRound || string.IsNullOrEmpty(car)) return false;
        if(StatusOf(car) == Status.Free || StatusOf(car) == Status.Available) return false;
        CarState s = Find(car, true);
        s.trophy = true;
        s.rentLeft = RentSeconds;
        s.cooldownUntil = 0;
        s.trophyAt = Now;
        TrophyTakenThisRound = true;
        Save();
        return true;
    }

    // Игрок едет на машине car - тратится её время аренды. Кончилось - машина уходит на ожидание.
    public static void Tick(string car, float dt)
    {
        if(car == FreeCar) return;
        CarState s = Find(car, false);
        if(s == null || !s.trophy || s.rentLeft <= 0f) return;
        s.rentLeft -= dt;
        unsavedTime += dt;
        if(s.rentLeft <= 0f){
            s.rentLeft = 0f;
            s.cooldownUntil = Now + (long)CooldownSeconds;
            Save();
        }else if(unsavedTime >= 5f){
            Save();
        }
    }

    // Досмотрена rewarded-реклама - трофей открыт сразу на полный срок.
    public static void UnlockByAd(string car)
    {
        CarState s = Find(car, false);
        if(s == null || !s.trophy) return;
        s.rentLeft = RentSeconds;
        s.cooldownUntil = 0;
        Save();
    }

    // Порядок машин в гараже - кольцо, которое листается в обе стороны. В центре (первой на экране)
    // - последний трофей; остальные доступные машины по свежести трофея (Запорожец - после них)
    // ложатся поочерёдно справа и слева от неё, поэтому в какую сторону ни листай, сначала идут
    // доступные. Закрытые - на дальней стороне кольца: ближе к доступным ждущие открытия, потом
    // ещё не добытые.
    public static List<T> GarageOrder<T>(List<T> cars, System.Func<T, string> nameOf)
    {
        int Rank(Status status) => status == Status.Available || status == Status.Free ? 0 : status == Status.Cooldown ? 1 : 2;
        long TrophyAt(string car) => Find(car, false)?.trophyAt ?? 0;

        var sorted = new List<T>(cars);
        sorted.Sort((a, b) => {
            string na = nameOf(a), nb = nameOf(b);
            int ra = Rank(StatusOf(na)), rb = Rank(StatusOf(nb));
            if(ra != rb) return ra.CompareTo(rb);
            if(ra == 0){
                bool fa = na == FreeCar, fb = nb == FreeCar;
                if(fa != fb) return fa ? 1 : -1;
                int byTime = TrophyAt(nb).CompareTo(TrophyAt(na));
                if(byTime != 0) return byTime;
            }
            return string.CompareOrdinal(na, nb);
        });

        var usable = sorted.FindAll(c => Rank(StatusOf(nameOf(c))) == 0);
        var rest = sorted.FindAll(c => Rank(StatusOf(nameOf(c))) != 0);
        var right = new List<T>();
        var left = new List<T>();
        for(int i = 0; i < usable.Count; i++) (i % 2 == 0 ? right : left).Add(usable[i]);
        // Кольцо: [центр и правая сторона] + [закрытые] + [левая сторона в обратном порядке].
        var ring = new List<T>(right);
        ring.AddRange(rest);
        left.Reverse();
        ring.AddRange(left);
        return ring;
    }

    // "7:05" - для таймеров в гараже и HUD.
    public static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return (total / 60) + ":" + (total % 60).ToString("00");
    }
}
