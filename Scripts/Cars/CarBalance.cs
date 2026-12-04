using UnityEngine;

// Баланс машин арены: у каждой своя прочность, предельная скорость и разгон. Применяется
// ArenaRound в начале раунда (до снятия шаблонов возрождения - возрождённые машины те же).
//
// Разгон задан "на тонну": тяга PrometeoCarController пропорциональна accelerationMultiplier,
// а ускорение - тяге, делённой на массу, поэтому множитель пересчитывается от массы машины.
// Идея баланса - треугольник "скорость / прочность / разгон": быстрые - хрупкие, тяжёлые -
// медленные танки, середина - универсалы.
public static class CarBalance
{
    struct Stats
    {
        public string name;
        public float health;
        public int maxSpeed;       // км/ч
        public float accelPerTon;  // accelerationMultiplier на 1000 кг массы
        public Stats(string name, float health, int maxSpeed, float accelPerTon)
        {
            this.name = name; this.health = health; this.maxSpeed = maxSpeed; this.accelPerTon = accelPerTon;
        }
    }

    static readonly Stats[] Table = {
        //            машина          прочн. скор. разгон
        new Stats("F1Car",          60, 175, 34),  // болид: самый быстрый, разваливается от пары ударов
        new Stats("Kamikaze",       55, 170, 32),  // самолёт: долетел - взорвал, иначе сбит
        new Stats("SportCar",       85, 160, 26),
        new Stats("SmallCar",       80, 150, 30),  // разведчик: слабая, лучший разгон, + радар бонусов
        new Stats("Interceptor",   100, 155, 24),  // полицейский перехватчик - быстрый универсал
        new Stats("LowRider",       90, 145, 22),  // + бесконечные прыжки
        new Stats("LadaCar",       105, 135, 20),  // классика - середина во всём
        new Stats("Zaporozhets",    75, 120, 22),  // слабый и медленный, зато недорого его не жалко
        new Stats("CadillacCar",   125, 140, 17),  // тяжёлый лимузин
        new Stats("Frosty",        115, 125, 18),  // + ледяная дорожка
        new Stats("Bukhanka",      140, 120, 16),
        new Stats("Vampulance",    120, 140, 19),  // + сирена и вампиризм
        new Stats("Stinker",       160, 115, 14),  // + ядовитое облако
        new Stats("Jammer",        130, 130, 17),  // + поле помех: соседи без оружия
        new Stats("Frigate",       150, 125, 15),  // + бортовые пулемёты, бесконечные
        new Stats("Rampage",       150, 130, 16),  // + колючая корма
        new Stats("TruckCar",      190, 115, 13),  // грузовик-танк
        new Stats("Magnetron",     210, 105, 12),  // + магнит
        new Stats("Bronevik",      280,  95,  9),  // самый крепкий, самый медленный и неповоротливый
    };

    // Машины с бесконечными прыжками.
    static readonly string[] UnlimitedJumps = { "LowRider" };

    public const int StartAmmo = 30;
    public const int LadaExtraAmmo = 15;     // у "Жигулей" патронов чуть больше, чем у всех
    public const float CoffinDamage = 65f;   // гроб катафалка - фиксированный урон

    // Разведчик: на радаре игрока видны бонусы, сам радар дальнобойнее. Бот-разведчик замечает
    // бонусы и соперников вдвое дальше обычного.
    public const string ScoutCar = "SmallCar";
    public const float ScoutRadarRange = 260f;   // у остальных ArenaHUD.radarRange (160)
    public const float ScoutSightMultiplier = 2f;

    // Броневик: единственная фишка - бесконечный пулемёт. Нитро, мин и прыжка нет, бонусы на карте
    // ему недоступны (NoPickups), руль тугой - колёса поворачиваются меньше и медленнее.
    static void ApplyArmoredCar(PrometeoCarController car)
    {
        OnlyUnlimitedGuns(car);
        car.SetHandling(16, 0.22f);
    }

    // Фрегат: пулемёты стоят в бортах и стреляют вбок - влево и вправо, каждый своей клавишей
    // (CarMachineGuns.broadside). Патроны бесконечные, остального оружия и бонусов нет.
    public const string FrigateCar = "Frigate";
    static void ApplyFrigate(PrometeoCarController car)
    {
        OnlyUnlimitedGuns(car);
        CarMachineGuns guns = car.GetComponent<CarMachineGuns>();
        if(guns != null) guns.broadside = true;
    }

    static void OnlyUnlimitedGuns(PrometeoCarController car)
    {
        CarMachineGuns guns = car.GetComponent<CarMachineGuns>();
        if(guns != null) guns.unlimited = true;

        CarRole role = car.GetComponent<CarRole>();   // CarRole.Awake (идёт после) выключит оружие
        if(role != null){
            role.enableNitro = false;
            role.enableMines = false;
            role.enableJumpBooster = false;
        }
        CarMineDropper mines = car.GetComponent<CarMineDropper>();
        if(mines != null){ mines.forbidden = true; mines.minesLeft = 0; }
        if(car.GetComponent<NoPickups>() == null) car.gameObject.AddComponent<NoPickups>();
    }

    public static void Apply(PrometeoCarController car)
    {
        foreach(Stats s in Table){
            if(s.name != car.name) continue;

            CarHealth health = car.GetComponent<CarHealth>();
            if(health != null){
                health.maxHealth = s.health;
                health.currentHealth = s.health;
            }
            Rigidbody rb = car.GetComponent<Rigidbody>();
            float mass = rb != null ? rb.mass : 1000f;
            car.SetMaxSpeed(s.maxSpeed);
            car.SetAccelerationMultiplier(Mathf.Max(2, Mathf.RoundToInt(s.accelPerTon * mass / 1000f)));
            break;
        }

        CarJumpBooster jump = car.GetComponent<CarJumpBooster>();
        if(jump != null && System.Array.IndexOf(UnlimitedJumps, car.name) >= 0) jump.unlimited = true;

        // Патроны выдаются в CarMachineGuns.Awake (ammoLeft = maxAmmo) - баланс применяется раньше.
        CarMachineGuns guns = car.GetComponent<CarMachineGuns>();
        if(guns != null && car.name == "LadaCar") guns.maxAmmo = StartAmmo + LadaExtraAmmo;

        if(car.name == "Bronevik") ApplyArmoredCar(car);
        if(car.name == FrigateCar) ApplyFrigate(car);

        EnemyCarAI ai = car.GetComponent<EnemyCarAI>();
        if(ai != null && car.name == ScoutCar){
            ai.pickupSightRange *= ScoutSightMultiplier;
            ai.targetSightRange *= ScoutSightMultiplier;
        }

        CarMineDropper mines = car.GetComponent<CarMineDropper>();
        if(mines != null && car.name == "Magnetron"){
            // Мин нет совсем: CarRole.Awake (идёт после) выключит минёр, бонус его не включит.
            mines.forbidden = true;
            mines.minesLeft = 0;
            CarRole role = car.GetComponent<CarRole>();
            if(role != null) role.enableMines = false;
        }
        if(mines != null && car.name == "CadillacCar"){
            // Катафалк вместо мин сбрасывает гробы.
            mines.SetMinePrefab(Resources.Load<GameObject>("Weapons/Coffin"));
            mines.flatDamage = CoffinDamage;
        }
    }
}
