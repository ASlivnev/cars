using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Повесить на машину-соперника (тот же префаб, что у игрока, с компонентом PrometeoCarController).
// При добавлении этого скрипта поле isPlayerControlled в PrometeoCarController автоматически
// выключается, чтобы машина не реагировала на WASD игрока.
[RequireComponent(typeof(PrometeoCarController))]
[RequireComponent(typeof(Rigidbody))]
public class EnemyCarAI : MonoBehaviour
{
    [Header("Цель (режим \"все против всех\")")]
    [Tooltip("Как часто выбирать новую случайную цель среди всех машин на карте (цель также меняется сразу, если текущая машина уничтожена)")]
    public float retargetInterval = 15f;
    [Tooltip("Максимум AI, одновременно таранящих одну и ту же машину. При выборе цели AI сперва ищет жертву, у которой атакующих меньше этого числа - без этого несколько ботов могут выбрать одну и ту же цель и всей толпой съехаться в одну точку")]
    public int maxAttackersPerTarget = 2;

    [Header("Разделение (избегание толкучки на подъезде)")]
    [Tooltip("Радиус, в котором другие машины (кроме текущей цели) отталкивают AI в сторону")]
    public float separationRadius = 5f;
    [Tooltip("Сила отталкивания от соседних машин относительно стремления к цели (0 = разделение выключено, 1 = равный вес с целью). Без этого несколько ботов, атакующих одну цель, стремятся в одну и ту же точку и сминаются друг в друга ещё до самого тарана")]
    [Range(0f, 2f)]
    public float separationWeight = 0.8f;

    [Header("Объезд препятствий")]
    public float obstacleCheckDistance = 8f;
    public float obstacleSideOffset = 1.5f;
    [Tooltip("Угол боковых лучей для проверки прохода слева/справа (град.)")]
    public float sideRayAngle = 35f;
    [Tooltip("Угол, на который поворачиваем при объезде стены (град.)")]
    public float obstacleAvoidTurnAngle = 50f;
    [Tooltip("Расстояние рейкастов для поиска свободного направления при отъезде")]
    public float reverseCheckDistance = 6f;
    [Tooltip("Слои препятствий. По умолчанию Everything - стены обнаруживаются вне зависимости от того, на каком они слое; другие машины из объезда исключаются отдельно в коде, они не считаются препятствием")]
    public LayerMask obstacleAvoidMask = ~0;
    [Tooltip("Вероятность (0-1), что бот заметит конкретный разрушаемый объект или брошенную машину и объедет их. Не заметил - едет насквозь")]
    [Range(0f, 1f)]
    public float softObstacleNoticeChance = 0.5f;

    [Header("Навигация по NavMesh (городские арены)")]
    [Tooltip("Если на сцене есть NavMesh, AI объезжает здания по маршруту, а не упирается в них лучами. На сцене без NavMesh (обычная арена) автоматически работает прежний прямой таран")]
    public bool useNavMesh = true;
    [Tooltip("Как часто (сек) пересчитывать маршрут до цели")]
    public float pathRecalcInterval = 0.5f;
    [Tooltip("На каком расстоянии (м) точка маршрута считается пройденной и AI переключается на следующую")]
    public float waypointReachDistance = 6f;

    [Header("Охота за бонусами (ArenaPickup)")]
    [Tooltip("Дальше этого расстояния (м) бот бонус не видит")]
    public float pickupSightRange = 45f;
    [Tooltip("Дистанция (м), на которой интерес к сопернику падает вдвое. Разведчику (CarBalance) - больше")]
    public float targetSightRange = 50f;
    [Tooltip("Слои, которые закрывают обзор на бонус (по умолчанию Obstacles - здания)")]
    public LayerMask pickupSightBlockers = 1 << 6;
    [Tooltip("Ниже этой доли здоровья бот начинает охотиться за аптечками - чем меньше здоровья, тем охотнее")]
    [Range(0f, 1f)]
    public float healthNeedThreshold = 0.7f;
    [Tooltip("Если патронов меньше - бот считает, что они ему нужны")]
    public int lowAmmoThreshold = 15;
    [Tooltip("Как часто (сек) бот пересматривает, за каким бонусом ехать")]
    public float pickupDecisionInterval = 0.5f;
    [Tooltip("Сколько секунд максимум бот гонится за одним бонусом, прежде чем бросить")]
    public float pickupChaseTimeout = 8f;

    [Header("Характер")]
    [Tooltip("Каждому боту при старте выпадают свои агрессивность и мастерство - на арене получаются разные соперники, а не восемь одинаковых клонов")]
    public bool randomizePersonality = true;
    [Tooltip("Агрессивность: чаще мстит обидчику, охотнее добивает слабых, позже отступает при низком здоровье, смелее идёт в лобовую")]
    [Range(0f, 1f)]
    public float aggression = 0.6f;
    [Tooltip("Мастерство: быстрее реагирует, точнее целится и стреляет, чаще уворачивается и вовремя тормозит")]
    [Range(0f, 1f)]
    public float skill = 0.6f;

    [Header("Выбор цели")]
    [Tooltip("Как часто (сек) бот пересматривает цель. Сменит её, только если новая заметно выгоднее текущей")]
    public float targetEvaluationInterval = 2.5f;
    [Tooltip("Сколько секунд бот помнит, кто его ударил - такая цель получает большой приоритет")]
    public float revengeMemory = 6f;

    [Header("Тактика")]
    [Tooltip("Если цель смотрит прямо на бота, он заходит ей во фланг на это расстояние (м) - удар в бок наносит урон только жертве, а лобовой - обоим")]
    public float flankOffset = 7f;
    [Tooltip("Радиус, в котором бот следит за машинами, несущимися на него в лоб")]
    public float evadeCheckRadius = 25f;
    [Tooltip("Сколько секунд длится уклонение в сторону")]
    public float evadeDuration = 0.7f;
    [Tooltip("При низком здоровье бот едет к аптечке, даже если её не видно, если она ближе этого расстояния (м)")]
    public float healthPickupMemoryRange = 150f;
    [Tooltip("Замедление (м/с²), на которое бот рассчитывает при торможении перед стеной - удар о здание наносит урон")]
    public float wallBrakeDeceleration = 9f;

    [Header("Вождение в поворотах")]
    [Tooltip("Угол до цели (град.), выше которого AI дёргает ручник для резкого разворота")]
    public float sharpTurnAngle = 50f;
    [Tooltip("Ручник на резком повороте включается только если скорость (км/ч) выше этого значения")]
    public float minSpeedForHandbrakeTurn = 20f;

    [Header("Несовершенство ИИ")]
    [Tooltip("Как часто AI 'обновляет' в голове положение цели при таране - имитация реакции")]
    public float reactionDelay = 0.15f;
    [Tooltip("Случайный разброс прицеливания при таране (метры)")]
    public float aimErrorRadius = 1.5f;

    [Header("Rubber-banding (подстройка сложности)")]
    [Tooltip("Дистанция до цели, на которой буст скорости уже максимальный")]
    public float rubberBandDistance = 40f;
    [Tooltip("Во сколько раз может вырасти максимальная скорость, если AI сильно отстал")]
    public float maxSpeedBoostMultiplier = 1.3f;
    public float rubberBandUpdateInterval = 1f;

    [Header("Застревание")]
    [Tooltip("Как часто проверять, насколько машина реально сместилась")]
    public float stuckCheckInterval = 1f;
    [Tooltip("Если за stuckCheckInterval машина проехала меньше этого расстояния - считаем, что застряла")]
    public float minMoveDistance = 1.5f;
    [Tooltip("Минимальное время реверса при застревании (сек) - конкретное значение каждый раз случайное между Min и Max, чтобы манёвр не обрывался слишком быстро и машина реально успевала отъехать, а не дёргалась туда-сюда")]
    public float reverseDurationMin = 1f;
    [Tooltip("Максимальное время реверса при застревании (сек)")]
    public float reverseDurationMax = 2f;
    [Tooltip("Пауза после реверса, прежде чем снова можно проверять застревание (чтобы не дёргаться туда-сюда)")]
    public float reverseCooldown = 1.5f;

    [Header("Разъезд из кучи машин")]
    [Tooltip("Радиус, в котором учитываются другие машины при определении, что AI застрял в куче/заторе")]
    public float clumpCheckRadius = 6f;
    [Tooltip("Минимальное количество других живых машин в clumpCheckRadius, чтобы считать себя частью кучи")]
    public int clumpMinNearbyCars = 2;
    [Tooltip("Сколько секунд подряд нужно непрерывно быть в куче, прежде чем AI бросит монетку - решать, отъезжать ли ему")]
    public float clumpTimeToReact = 15f;
    [Tooltip("Вероятность (0-1), что по истечении clumpTimeToReact машина реально отъедет. Меньше 1, чтобы куча не разъезжалась вся разом одним и тем же способом - часть машин остаётся толкаться, а часть уезжает разгоняться")]
    [Range(0f, 1f)]
    public float clumpRetreatChance = 0.5f;
    [Tooltip("На какое расстояние AI отъезжает от кучи, прежде чем снова развернуться в сторону цели (уже с разгона)")]
    public float clumpRetreatDistance = 15f;
    [Tooltip("Максимальное время на сам манёвр отъезда - если что-то мешает отъехать на нужное расстояние (например, стена), всё равно прерываем по таймауту")]
    public float clumpRetreatTimeout = 4f;

    [Header("Стрельба из пулемёта")]
    [Tooltip("Минимальный кулдаун (сек) между очередями - AI не стреляет непрерывно, конкретное значение каждый раз выбирается случайно между Min и Max")]
    public float shootCooldownMin = 10f;
    [Tooltip("Максимальный кулдаун (сек) между очередями")]
    public float shootCooldownMax = 15f;
    [Tooltip("Как долго (сек) держится нажатым курок за одну очередь")]
    public float burstDuration = 1f;
    [Tooltip("Максимальная дистанция до цели, на которой AI вообще пытается стрелять")]
    public float fireRange = 60f;
    [Tooltip("Угол (град.) между направлением машины и целью, в пределах которого цель считается 'на линии огня'")]
    public float fireAngleThreshold = 8f;

    [Header("Бортовой бой (фрегат, CarMachineGuns.broadside)")]
    [Tooltip("Пулемёты смотрят вбок: бот не таранит, а кружит вокруг цели на этом расстоянии (м), подставляя ей борт")]
    public float broadsideDistance = 14f;
    [Tooltip("Дальше этого расстояния (м) бот просто едет к цели, ближе - начинает кружить")]
    public float broadsideApproachDistance = 40f;
    [Tooltip("Угол (град.) от перпендикуляра к борту, в пределах которого соперник считается под огнём борта")]
    public float broadsideArc = 14f;

    [Header("Форсаж (нитро) при таране")]
    [Tooltip("Кулдаун (сек) между использованиями нитро для тарана")]
    public float nitroCooldown = 15f;
    [Tooltip("Вероятность (0-1), что при удачной возможности для тарана AI реально включит нитро - не каждый раз, чтобы это не выглядело как гарантированная реакция")]
    [Range(0f, 1f)]
    public float nitroUseChance = 0.5f;
    [Tooltip("Минимальная дистанция до цели (метры) для использования нитро - вплотную разгоняться уже поздно и бессмысленно")]
    public float nitroMinDistance = 10f;
    [Tooltip("Максимальная дистанция до цели (метры) для использования нитро - слишком далеко, и цель успеет свернуть с курса за время разгона")]
    public float nitroMaxDistance = 35f;
    [Tooltip("Угол (град.) между направлением машины и целью, в пределах которого таран форсажем считается удачной возможностью")]
    public float nitroAngleThreshold = 20f;

    [Header("Мины от преследователя сзади")]
    [Tooltip("Кулдаун (сек) между установками мины")]
    public float mineDropCooldown = 10f;
    [Tooltip("Вероятность (0-1), что при обнаружении преследователя сзади AI реально поставит мину")]
    [Range(0f, 1f)]
    public float mineDropChance = 0.5f;
    [Tooltip("Максимальная дистанция сзади (метры), на которой другая машина считается 'пристроившейся сзади'")]
    public float tailgateCheckDistance = 12f;
    [Tooltip("Угол (град.) от направления строго назад, в пределах которого машина сзади считается преследователем (а не просто едущей мимо сбоку). 40 - довольно узкий конус: на короткой дистанции даже небольшое смещение в сторону от идеальной линии уже даёт большой угол, поэтому по умолчанию сделан шире")]
    public float tailgateAngleThreshold = 75f;

    [Header("Прыжок-уклонение от столкновения")]
    [Tooltip("Радиус, в котором учитываются другие машины при проверке 'кто-то приближается слишком быстро'")]
    public float jumpDetectionRadius = 15f;
    [Tooltip("Скорость сближения (км/ч) с другой машиной, выше которой AI решает подпрыгнуть, чтобы избежать столкновения")]
    public float jumpClosingSpeedThreshold = 60f;
    [Tooltip("Кулдаун (сек) между попытками уклонения прыжком - независимо от общего лимита прыжков у CarJumpBooster (Max Uses)")]
    public float jumpDodgeCooldown = 2f;

    PrometeoCarController car;
    Rigidbody rb;
    CarMachineGuns guns;
    CarNitro nitro;
    CarMineDropper mineDropper;
    CarJumpBooster jumpBooster;

    Transform currentTarget;
    Rigidbody currentTargetRb;
    float retargetTimer;

    Vector3 perceivedTargetPoint;
    float reactionTimer;

    bool isHandbraking;

    int baseMaxSpeed;
    float rubberBandTimer;

    Vector3 lastCheckPosition;
    float stuckCheckTimer;
    float reverseCooldownTimer;
    bool isReversing;
    float reverseTimer;
    Vector3 reverseTargetDirection;

    float clumpTimer;
    bool wasInClump;
    bool isRetreatingFromClump;
    float panicUntil;
    Vector3 panicSource;
    Vector3 retreatDirection;
    Vector3 retreatStartPosition;
    float retreatManeuverTimer;

    float shootCooldownTimer;
    bool isBursting;
    float burstTimer;

    float nitroCooldownTimer;

    float mineDropCooldownTimer;

    float jumpDodgeCooldownTimer;

    CarHealth myHealth;
    ArenaPickup chasedPickup;
    float chaseGiveUpTime;
    float pickupDecisionTimer;

    CarHealth lastAttacker;
    // Камикадзе (KamikazeCar) взрывается от любого касания соперника - ему не нужны фланг,
    // уклонение, отступление и аптечки: только кратчайший путь в цель.
    bool isKamikaze;
    int stuckCount;
    int ramBackoffCount;
    float closeStallTimer;
    float lastRamBackoffTime = -999f;
    Transform ignoredTarget;
    float ignoreTargetUntil;
    float lastStuckTime = -999f;
    float lastAttackedTime = -999f;
    float targetEvaluationTimer;
    float evadeTimer;
    float evadeCooldownTimer;
    Vector3 evadeDirection;
    Vector3 fleePoint;
    float fleePointTimer;

    NavMeshPath navPath;
    Vector3[] pathCorners = new Vector3[64];
    int cornerCount;
    RaycastHit[] obstacleHits = new RaycastHit[16];
    int pathCornerIndex;
    float pathRecalcTimer;
    bool directLineToTargetClear = true;

    // Реестр всех живых EnemyCarAI на карте - нужен, чтобы при выборе цели можно было
    // посчитать, сколько ботов уже атакует конкретную машину (см. CountAttackers).
    static readonly List<EnemyCarAI> AllEnemies = new List<EnemyCarAI>();

    // Режим "все против игрока" - выставляется GameManager'ом в его Awake() по галочке в
    // инспекторе. Общий на всех ботов (один переключатель на игру), поэтому статический.
    public static bool AllAgainstPlayer = false;

    void OnEnable()
    {
        AllEnemies.Add(this);
    }

    void OnDisable()
    {
        AllEnemies.Remove(this);
    }

    void Start()
    {
        car = GetComponent<PrometeoCarController>();
        car.isPlayerControlled = false;
        rb = GetComponent<Rigidbody>();
        guns = GetComponent<CarMachineGuns>();
        nitro = GetComponent<CarNitro>();
        mineDropper = GetComponent<CarMineDropper>();
        jumpBooster = GetComponent<CarJumpBooster>();
        myHealth = GetComponent<CarHealth>();
        if(myHealth != null) myHealth.Damaged += OnDamaged;
        isKamikaze = GetComponent<KamikazeCar>() != null;
        ApplyPersonality();
        baseMaxSpeed = car.GetMaxSpeed();
        lastCheckPosition = transform.position;
        PickRandomTarget();
        pickupDecisionTimer = Random.Range(0f, pickupDecisionInterval);
        targetEvaluationTimer = Random.Range(0f, targetEvaluationInterval);

        // Случайный старт кулдаунов - чтобы все боты не открывали огонь/форсаж/мины синхронно
        // в один момент.
        shootCooldownTimer = Random.Range(shootCooldownMin, shootCooldownMax);
        nitroCooldownTimer = Random.Range(0f, nitroCooldown);
        mineDropCooldownTimer = Random.Range(0f, mineDropCooldown);
    }

    void Update()
    {
        if(Time.timeScale == 0f) return;
        // Машина разбита (CarHealth.Die выключает контроллер и удаляет WheelCollider) или раунд
        // окончен - управлять больше нечем.
        if(car == null || !car.enabled || car.frontLeftCollider == null) return;

        if(reverseCooldownTimer > 0f){
            reverseCooldownTimer -= Time.deltaTime;
        }

        retargetTimer -= Time.deltaTime;
        if(retargetTimer <= 0f || currentTarget == null || IsTargetDead()){
            PickRandomTarget();
        }

        targetEvaluationTimer -= Time.deltaTime;
        if(targetEvaluationTimer <= 0f){
            targetEvaluationTimer = targetEvaluationInterval;
            if(!AllAgainstPlayer) ChooseBestTarget(false);
        }

        UpdateEvasion();

        UpdateRubberBanding();
        HandleShooting();
        HandleNitroUsage();
        HandleMineDropping();
        HandleJumpDodge();

        if(isReversing){
            HandleReverse();
            return;
        }

        if(isRetreatingFromClump){
            HandleRetreatFromClump();
            return;
        }

        if(currentTarget != null){
            Ram();
        }

        CheckIfStuck();
        CheckCloseStall();
        CheckClump();
    }

    // Выбирает случайную живую машину среди ВСЕХ на карте (реестр PrometeoCarController.AllCars,
    // куда сама себя регистрирует и игрок, и любой другой противник) - без учёта дистанции или
    // видимости, поэтому AI всегда знает, куда ехать, и не зависит от настройки слоёв рейкастов.
    void PickRandomTarget()
    {
        retargetTimer = retargetInterval;

        if(AllAgainstPlayer){
            PickPlayerTarget();
            return;
        }

        ChooseBestTarget(true);
    }

    // Режим "все против игрока" (см. AllAgainstPlayer) - других ботов вообще не рассматриваем
    // как цель, ищем именно машину с CarRole.isPlayer == true (та же логика, что и в
    // GameManager.FindPlayerHealth/CameraFollow.FindPlayerCar).
    void PickPlayerTarget()
    {
        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate == car) continue;

            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;

            CarRole role = candidate.GetComponent<CarRole>();
            if(role == null || !role.isPlayer) continue;

            currentTarget = candidate.transform;
            currentTargetRb = candidate.GetComponent<Rigidbody>();
            return;
        }

        // Игрок мёртв или не найден на сцене - цели нет (к этому моменту игра, скорее всего,
        // уже завершена через GameManager).
        currentTarget = null;
        currentTargetRb = null;
    }

    int CountAttackers(Transform target)
    {
        int count = 0;
        foreach(EnemyCarAI enemy in AllEnemies){
            if(enemy != null && enemy != this && enemy.currentTarget == target){
                count++;
            }
        }
        return count;
    }

    bool IsTargetDead()
    {
        CarHealth health = currentTarget.GetComponent<CarHealth>();
        return health != null && health.isDead;
    }

    // Таран: едем в цель с упреждением по её скорости, отталкиваясь от соседних машин
    // (кроме самой цели) и объезжая препятствия на пути.
    void Ram()
    {
        UpdatePerceivedTarget();

        // Приоритеты: увернуться от летящего в лоб > подобрать нужный бонус > при низком здоровье
        // уехать к аптечке или от преследователя > атаковать (по возможности во фланг).
        ArenaPickup pickup = FindPickupToGrab();
        Vector3 goal;
        if(Time.time < panicUntil) goal = PanicGoal();
        else if(pickup != null) goal = pickup.transform.position;
        else if(IsRetreating()) goal = RetreatGoal();
        else goal = AttackPoint();

        Vector3 desiredDirection;
        if(evadeTimer > 0f){
            desiredDirection = evadeDirection;
        }else{
            desiredDirection = GetNavigationPoint(goal) - transform.position;
            desiredDirection.y = 0f;
            desiredDirection = desiredDirection.sqrMagnitude > 0.01f ? desiredDirection.normalized : transform.forward;
        }

        Vector3 combinedDirection = desiredDirection + ComputeSeparation() * separationWeight + ComputeMineAvoidance() + ComputeSpikeAvoidance();
        Vector3 finalDirection = combinedDirection.sqrMagnitude > 0.01f
            ? AvoidObstacles(combinedDirection.normalized)
            : transform.forward;

        if(isReversing) return;

        DriveTowards(transform.position + finalDirection * 10f);
    }

    // Текущее состояние бота одной строкой - для отладки (видно в инспекторе через Debug-режим
    // или в логах тестов).
    public string DebugState =>
        $"target={(currentTarget != null ? currentTarget.name : "-")} dist={(currentTarget != null ? FlatDistance(transform.position, currentTarget.position) : 0f):F0} " +
        $"speed={car.carSpeed:F0} retreat={IsRetreating()} evade={evadeTimer > 0f} pickup={(chasedPickup != null ? chasedPickup.type.ToString() : "-")} " +
        $"tilt={Vector3.Angle(transform.up, Vector3.up):F0} y={transform.position.y:F1} reversing={isReversing} clump={isRetreatingFromClump} path={(directLineToTargetClear ? "direct" : cornerCount + " corners")}";

    // ------------------------------------------------------------------ характер

    // Мастерство задаёт реакцию, точность и частоту стрельбы. Неопытный бот медленнее замечает
    // манёвры цели, сильнее мажет и реже стреляет.
    void ApplyPersonality()
    {
        if(randomizePersonality){
            aggression = Random.Range(0.3f, 1f);
            skill = Random.Range(0.35f, 1f);
        }
        reactionDelay = Mathf.Lerp(0.3f, 0.08f, skill);
        aimErrorRadius = Mathf.Lerp(3f, 0.6f, skill);
        shootCooldownMin = Mathf.Lerp(9f, 3f, skill);
        shootCooldownMax = shootCooldownMin + 3f;
        burstDuration = Mathf.Lerp(0.8f, 1.6f, skill);
        fireAngleThreshold = Mathf.Lerp(5f, 10f, skill);
    }

    void OnDestroy()
    {
        if(myHealth != null) myHealth.Damaged -= OnDamaged;
    }

    // Кто-то ударил бота - запоминаем обидчика, и (чем агрессивнее бот, тем вероятнее) сразу
    // переключаемся на него.
    void OnDamaged(CarHealth attacker, float amount)
    {
        if(attacker == null || attacker == myHealth || attacker.isDead) return;
        lastAttacker = attacker;
        lastAttackedTime = Time.time;

        if(AllAgainstPlayer || attacker.transform == currentTarget) return;
        if(Random.value < 0.3f + 0.6f * aggression){
            SetTarget(attacker.GetComponent<PrometeoCarController>());
        }
    }

    void SetTarget(PrometeoCarController target)
    {
        if(target == null) return;
        currentTarget = target.transform;
        currentTargetRb = target.GetComponent<Rigidbody>();
        retargetTimer = retargetInterval;
        reactionTimer = 0f;
    }

    // ------------------------------------------------------------------ выбор цели

    // Цель выбирается по очкам: ближе, слабее (добить), обидчик, видна напрямую - лучше;
    // неуязвимая после возрождения не рассматривается, а уже "разобранная" другими ботами
    // (maxAttackersPerTarget) - сильно хуже. force=false - сменить цель, только если новая
    // заметно лучше текущей, чтобы бот не метался между двумя одинаковыми вариантами.
    void ChooseBestTarget(bool force)
    {
        PrometeoCarController best = null;
        float bestScore = 0f;
        float currentScore = -1f;

        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate == car) continue;
            float score = TargetScore(candidate);
            if(score <= 0f) continue;

            if(candidate.transform == currentTarget) currentScore = score;
            score += Random.value * 0.15f;
            if(score > bestScore){
                bestScore = score;
                best = candidate;
            }
        }

        if(best == null){
            if(force){
                currentTarget = null;
                currentTargetRb = null;
            }
            return;
        }

        if(force || currentScore <= 0f || bestScore > currentScore * 1.3f){
            SetTarget(best);
        }
    }

    float TargetScore(PrometeoCarController candidate)
    {
        CarHealth health = candidate.GetComponent<CarHealth>();
        if(health == null || health.isDead || health.IsInvulnerable) return -1f;
        if(candidate.transform == ignoredTarget && Time.time < ignoreTargetUntil) return -1f;

        float distance = FlatDistance(transform.position, candidate.transform.position);
        float score = 1.5f / (1f + distance / targetSightRange);

        float hp = health.currentHealth / health.maxHealth;
        score += (1f - hp) * (0.4f + 0.6f * aggression);

        if(health == lastAttacker && Time.time - lastAttackedTime < revengeMemory){
            score += 1f;
        }

        int attackers = CountAttackers(candidate.transform);
        if(attackers >= maxAttackersPerTarget) score *= 0.35f;

        if(CanSee(candidate.transform.position)) score += 0.3f;
        return score;
    }

    // ------------------------------------------------------------------ атака

    // Урон получает тот, в кого врезались передом (см. CarHealth.OnCollisionEnter), а в лобовой
    // достаётся обоим. Поэтому если цель смотрит прямо на бота, он не лезет в лоб, а заходит
    // сбоку - на точку flankOffset метров от борта цели. Вплотную, издалека, или если бот заметно
    // сильнее и агрессивен - просто таранит.
    Vector3 AttackPoint()
    {
        if(currentTarget == null || isKamikaze) return perceivedTargetPoint;
        if(guns != null && guns.broadside) return BroadsideAttackPoint();
        if(BehindSpikedRear(currentTarget, out Vector3 aroundSpikes)) return aroundSpikes;

        Vector3 toMe = transform.position - currentTarget.position;
        toMe.y = 0f;
        float distance = toMe.magnitude;
        if(distance < 9f || distance > 60f) return perceivedTargetPoint;

        float facing = Vector3.Dot(currentTarget.forward, toMe / distance);
        if(facing < 0.55f) return perceivedTargetPoint;

        CarHealth targetHealth = currentTarget.GetComponent<CarHealth>();
        float myRatio = myHealth != null ? myHealth.currentHealth / myHealth.maxHealth : 1f;
        float targetRatio = targetHealth != null ? targetHealth.currentHealth / targetHealth.maxHealth : 1f;
        bool goHeadOn = aggression > 0.75f && myRatio > targetRatio + 0.25f;
        if(goHeadOn) return perceivedTargetPoint;

        float side = Vector3.Dot(currentTarget.right, toMe) >= 0f ? 1f : -1f;
        return currentTarget.position + currentTarget.right * side * flankOffset + currentTarget.forward * 3f;
    }

    // ------------------------------------------------------------------ паника

    // Сирена скорой (SirenAbility): несколько секунд бот не атакует, а уезжает прочь от источника.
    public void Panic(Vector3 source, float seconds)
    {
        if(isKamikaze) return;
        panicSource = source;
        panicUntil = Mathf.Max(panicUntil, Time.time + seconds);
    }

    Vector3 PanicGoal()
    {
        Vector3 away = transform.position - panicSource;
        away.y = 0f;
        if(away.sqrMagnitude < 0.01f) away = transform.forward;
        return transform.position + away.normalized * 35f;
    }

    // ------------------------------------------------------------------ отступление

    // Порог отступления зависит от характера: осторожный бот уходит уже на 40% здоровья,
    // самый агрессивный - только на 15%.
    bool IsRetreating()
    {
        if(myHealth == null || isKamikaze) return false;
        return myHealth.currentHealth / myHealth.maxHealth < Mathf.Lerp(0.4f, 0.15f, aggression);
    }

    // Куда ехать при отступлении: к ближайшей доступной аптечке (бот помнит, где они, даже если не
    // видит), иначе прочь от ближайшего соперника. Если угрозы рядом нет - продолжает атаку.
    Vector3 RetreatGoal()
    {
        ArenaPickup nearestHealth = null;
        float nearestDistance = healthPickupMemoryRange;
        foreach(ArenaPickup pickup in ArenaPickup.Available){
            if(pickup.type != ArenaPickup.PickupType.Health) continue;
            float d = FlatDistance(transform.position, pickup.transform.position);
            if(d < nearestDistance){
                nearestDistance = d;
                nearestHealth = pickup;
            }
        }
        if(nearestHealth != null) return nearestHealth.transform.position;

        fleePointTimer -= Time.deltaTime;
        if(fleePointTimer > 0f) return fleePoint;
        fleePointTimer = 2f;

        Transform threat = null;
        float threatDistance = 45f;
        foreach(PrometeoCarController other in PrometeoCarController.AllCars){
            if(other == null || other == car) continue;
            CarHealth h = other.GetComponent<CarHealth>();
            if(h != null && h.isDead) continue;
            float d = FlatDistance(transform.position, other.transform.position);
            if(d < threatDistance){
                threatDistance = d;
                threat = other.transform;
            }
        }

        if(threat == null){
            fleePoint = perceivedTargetPoint;
            return fleePoint;
        }

        Vector3 away = transform.position - threat.position;
        away.y = 0f;
        Vector3 candidate = transform.position + away.normalized * 40f;
        fleePoint = NavMesh.SamplePosition(candidate, out NavMeshHit hit, 15f, NavMesh.AllAreas) ? hit.position : candidate;
        return fleePoint;
    }

    // ------------------------------------------------------------------ уклонение

    // Если кто-то несётся на бота передом (а не просто едет мимо) и бот не собирается сам идти с
    // ним в лоб - короткий рывок вбок, прочь с линии удара. Опытные боты уворачиваются чаще.
    void UpdateEvasion()
    {
        if(isKamikaze) return;
        if(evadeTimer > 0f){
            evadeTimer -= Time.deltaTime;
            return;
        }
        evadeCooldownTimer -= Time.deltaTime;
        if(evadeCooldownTimer > 0f) return;

        foreach(PrometeoCarController other in PrometeoCarController.AllCars){
            if(other == null || other == car) continue;
            CarHealth h = other.GetComponent<CarHealth>();
            if(h != null && h.isDead) continue;

            Vector3 toMe = transform.position - other.transform.position;
            toMe.y = 0f;
            float distance = toMe.magnitude;
            if(distance > evadeCheckRadius || distance < 3f) continue;

            if(Vector3.Dot(other.transform.forward, toMe / distance) < 0.9f) continue;

            Rigidbody otherRb = other.GetComponent<Rigidbody>();
            if(otherRb == null) continue;
            float closingSpeed = Vector3.Dot(otherRb.linearVelocity - rb.linearVelocity, toMe / distance);
            if(closingSpeed < 7f) continue;

            // Свою цель, если мы сильнее, встречаем лбом - уворачиваться незачем.
            bool isMyTarget = other.transform == currentTarget;
            float myRatio = myHealth != null ? myHealth.currentHealth / myHealth.maxHealth : 1f;
            float otherRatio = h != null ? h.currentHealth / h.maxHealth : 1f;
            if(isMyTarget && myRatio > otherRatio) continue;

            evadeCooldownTimer = 1.5f;
            if(Random.value > Mathf.Lerp(0.3f, 0.9f, skill)) return;

            float side = Vector3.Dot(other.transform.right, toMe) >= 0f ? 1f : -1f;
            evadeDirection = (other.transform.right * side + transform.forward * 0.4f).normalized;
            evadeDirection.y = 0f;
            evadeTimer = evadeDuration;
            return;
        }
    }

    // ------------------------------------------------------------------ торможение

    bool ShouldBrake(Vector3 targetPosition)
    {
        float speedKmH = car.carSpeed;
        if(speedKmH < 25f) return false;

        // Луч только по зданиям (pickupSightBlockers = Obstacles): машины по курсу - это таран, а не
        // повод тормозить. Новичок замечает стену позже (короче дистанция проверки) и чаще в неё врезается.
        float speed = speedKmH / 3.6f;
        float stoppingDistance = (speed * speed / (2f * wallBrakeDeceleration) + 3f) * Mathf.Lerp(0.6f, 1.1f, skill);
        Vector3 origin = transform.position + Vector3.up * 0.6f;
        if(Physics.Raycast(origin, transform.forward, stoppingDistance, pickupSightBlockers, QueryTriggerInteraction.Ignore)){
            return true;
        }

        // Впереди крутой поворот маршрута - сбрасываем скорость заранее, по тормозному пути.
        if(GetUpcomingTurn(out float turnDistance, out float safeSpeed) && speedKmH > safeSpeed){
            float safe = safeSpeed / 3.6f;
            float brakingDistance = (speed * speed - safe * safe) / (2f * wallBrakeDeceleration);
            if(turnDistance < brakingDistance + 4f) return true;
        }

        // Слишком крутой поворот на высокой скорости - сначала сбросить скорость.
        return speedKmH > 60f && Mathf.Abs(GetSignedAngleTo(targetPosition)) > 75f;
    }

    // Бонус, за которым бот едет сейчас (null - едем к цели как обычно). Решение пересматривается
    // раз в pickupDecisionInterval, а за выбранным бонусом бот гонится не дольше pickupChaseTimeout -
    // иначе мог бы вечно кружить вокруг бонуса, который не может взять.
    ArenaPickup FindPickupToGrab()
    {
        if(GetComponent<NoPickups>() != null) return null;   // бонусы этой машине недоступны
        if(chasedPickup != null && (!chasedPickup.IsAvailable || Time.time > chaseGiveUpTime)){
            chasedPickup = null;
        }

        pickupDecisionTimer -= Time.deltaTime;
        if(pickupDecisionTimer > 0f) return chasedPickup;
        pickupDecisionTimer = pickupDecisionInterval * (AdaptiveQuality.Lightweight ? 1.5f : 1f);

        // Подобранный бонус мог добавить машине нитро/мины/прыжок, которых не было на старте.
        if(nitro == null) nitro = GetComponent<CarNitro>();
        if(mineDropper == null) mineDropper = GetComponent<CarMineDropper>();
        if(jumpBooster == null) jumpBooster = GetComponent<CarJumpBooster>();

        ArenaPickup best = null;
        float bestScore = 0.15f; // ниже - бонус не стоит того, чтобы отвлекаться от цели
        foreach(ArenaPickup pickup in ArenaPickup.Available){
            float need = PickupNeed(pickup.type);
            if(need <= 0f) continue;

            Vector3 toPickup = pickup.transform.position - transform.position;
            toPickup.y = 0f;
            float distance = toPickup.magnitude;
            if(distance > pickupSightRange || !CanSee(pickup.transform.position)) continue;

            // Нужнее и ближе - лучше. Бонус позади ценится меньше: за ним придётся разворачиваться.
            float behindPenalty = Vector3.Dot(transform.forward, toPickup.normalized) < -0.3f ? 0.6f : 1f;
            float score = need * behindPenalty / (1f + distance / 20f);
            if(score > bestScore){
                bestScore = score;
                best = pickup;
            }
        }

        if(best != chasedPickup){
            chasedPickup = best;
            chaseGiveUpTime = Time.time + pickupChaseTimeout;
        }
        return chasedPickup;
    }

    // Насколько боту нужен бонус этого типа (0 - не нужен совсем).
    float PickupNeed(ArenaPickup.PickupType type)
    {
        switch(type){
            case ArenaPickup.PickupType.Health:
                if(myHealth == null) myHealth = GetComponent<CarHealth>();
                if(myHealth == null || isKamikaze) return 0f;
                float ratio = myHealth.currentHealth / myHealth.maxHealth;
                return ratio < healthNeedThreshold ? (1f - ratio) * 2f : 0f;
            case ArenaPickup.PickupType.Nitro:
                return nitro == null || !nitro.enabled || nitro.UsesLeft == 0 ? 0.6f : 0f;
            case ArenaPickup.PickupType.MachineGun:
                // Пулемёт без стволов на модели подобрать нельзя (см. ArenaPickup.Apply).
                if(guns == null) return 0f;
                return !guns.enabled || guns.ammoLeft < lowAmmoThreshold ? 0.7f : 0f;
            case ArenaPickup.PickupType.Mines:
                return mineDropper == null || !mineDropper.enabled || mineDropper.minesLeft == 0 ? 0.5f : 0f;
            default:
                return jumpBooster == null || !jumpBooster.enabled || jumpBooster.UsesLeft == 0 ? 0.4f : 0f;
        }
    }

    bool CanSee(Vector3 point)
    {
        Vector3 eye = transform.position + Vector3.up * 1.2f;
        return !Physics.Linecast(eye, point + Vector3.up, pickupSightBlockers, QueryTriggerInteraction.Ignore);
    }

    // Точка, к которой нужно рулить прямо сейчас. Если между AI и целью стоит здание, едем по
    // углам маршрута NavMesh; если путь до цели свободен (или NavMesh на сцене нет) - прямо в цель,
    // как и раньше, чтобы таран с упреждением работал без изменений.
    Vector3 GetNavigationPoint(Vector3 targetPoint)
    {
        if(!useNavMesh) return targetPoint;

        pathRecalcTimer -= Time.deltaTime;
        if(pathRecalcTimer <= 0f){
            pathRecalcTimer = pathRecalcInterval * (AdaptiveQuality.Lightweight ? 1.3f : 1f);
            RecalculatePath(targetPoint);
        }

        if(directLineToTargetClear || cornerCount < 2) return targetPoint;

        // К следующему углу маршрута переходим, только когда до него есть свободный проезд шириной
        // с машину (или когда уже вплотную к текущему углу). Раньше переключение шло за 6 м до угла
        // по расстоянию, и бот начинал поворачивать слишком рано - срезал угол и бился о здание.
        while(pathCornerIndex < cornerCount - 1){
            float distanceToCorner = FlatDistance(transform.position, pathCorners[pathCornerIndex]);
            bool reached = distanceToCorner < 2.5f;
            bool canCut = distanceToCorner < waypointReachDistance * 2f && IsCorridorClear(transform.position, pathCorners[pathCornerIndex + 1]);
            if(!reached && !canCut) break;
            pathCornerIndex++;
        }

        // Последний угол - это сама цель, к ней едем напрямую с упреждением.
        if(pathCornerIndex >= cornerCount - 1) return targetPoint;
        return pathCorners[pathCornerIndex];
    }

    void RecalculatePath(Vector3 targetPoint)
    {
        Vector3 origin = transform.position + Vector3.up * 0.5f;
        Vector3 toTarget = targetPoint - transform.position;
        toTarget.y = 0f;
        // Тонкий луч из центра машины проходил мимо угла здания, в который упирался борт, - поэтому
        // здания проверяем коридором шириной с машину, а мягкие препятствия (ящики, бочки) - лучом.
        directLineToTargetClear = toTarget.sqrMagnitude < 0.01f
            || (IsCorridorClear(transform.position, targetPoint) && !IsRealObstacle(origin, toTarget.normalized, toTarget.magnitude));

        cornerCount = 0;
        if(directLineToTargetClear) return;

        if(navPath == null) navPath = new NavMeshPath();
        if(!NavMesh.SamplePosition(transform.position, out NavMeshHit fromHit, 5f, NavMesh.AllAreas)) return;
        if(!NavMesh.SamplePosition(targetPoint, out NavMeshHit toHit, 8f, NavMesh.AllAreas)) return;
        if(!NavMesh.CalculatePath(fromHit.position, toHit.position, NavMesh.AllAreas, navPath)) return;
        if(navPath.status == NavMeshPathStatus.PathInvalid) return;

        cornerCount = navPath.GetCornersNonAlloc(pathCorners);
        if(cornerCount == pathCorners.Length){
            pathCorners = navPath.corners;
            cornerCount = pathCorners.Length;
            System.Array.Resize(ref pathCorners, cornerCount + 16);
        }
        pathCornerIndex = 1;
    }

    // Свободен ли проезд по прямой шириной с машину - сферический луч по зданиям (Obstacles).
    bool IsCorridorClear(Vector3 from, Vector3 to)
    {
        Vector3 origin = from + Vector3.up * 0.8f;
        Vector3 delta = to + Vector3.up * 0.8f - origin;
        delta.y = 0f;
        float distance = delta.magnitude;
        if(distance < 0.1f) return true;
        return !Physics.SphereCast(origin, 1.3f, delta / distance, out _, distance, pickupSightBlockers, QueryTriggerInteraction.Ignore);
    }

    // Безопасная скорость (км/ч) для ближайшего поворота маршрута и расстояние до него. Чем круче
    // поворот, тем медленнее надо в него входить.
    bool GetUpcomingTurn(out float distance, out float safeSpeed)
    {
        distance = 0f;
        safeSpeed = float.MaxValue;
        if(directLineToTargetClear || pathCornerIndex >= cornerCount - 1 || pathCornerIndex < 1) return false;

        Vector3 corner = pathCorners[pathCornerIndex];
        Vector3 inDir = corner - transform.position;
        Vector3 outDir = pathCorners[pathCornerIndex + 1] - corner;
        inDir.y = 0f;
        outDir.y = 0f;
        float turn = Vector3.Angle(inDir, outDir);
        if(turn < 35f) return false;

        distance = inDir.magnitude;
        safeSpeed = turn > 75f ? 40f : 60f;
        return true;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // Мины впереди по курсу (в том числе свои - они взрываются под кем угодно) отталкивают бота в
    // сторону так же, как соседние машины. Чем ближе мина, тем сильнее отворот.
    // ------------------------------------------------------------------ колючая корма (дикобраз)

    // Цель с шипами на корме (SpikedRear), а бот сзади - таранить в корму нельзя (сам получит урон).
    // Объезжаем: точка сбоку и впереди цели, на той стороне, где бот уже есть, - заход в борт.
    bool BehindSpikedRear(Transform target, out Vector3 point)
    {
        point = Vector3.zero;
        if(target == null || target.GetComponent<SpikedRear>() == null) return false;
        Vector3 toMe = transform.position - target.position;
        toMe.y = 0f;
        float distance = toMe.magnitude;
        if(distance > 45f || distance < 0.1f) return false;
        if(Vector3.Dot(target.forward, toMe / distance) > -0.3f) return false;   // не сзади

        float side = Vector3.Dot(target.right, toMe) >= 0f ? 1f : -1f;
        point = target.position + target.right * side * (flankOffset + 2f) + target.forward * 5f;
        return true;
    }

    // Любая колючая машина рядом (не только цель): если бот сзади неё и едет ей в корму -
    // отворачивает в сторону, тем сильнее, чем ближе.
    Vector3 ComputeSpikeAvoidance()
    {
        Vector3 push = Vector3.zero;
        if(isKamikaze) return push;   // камикадзе взрывается от касания - шипы ему не помеха
        foreach(SpikedRear spiked in SpikedRear.All){
            if(spiked == null || spiked.transform.root == transform.root) continue;
            Transform other = spiked.transform;
            Vector3 toMe = transform.position - other.position;
            toMe.y = 0f;
            float distance = toMe.magnitude;
            if(distance > 14f || distance < 0.1f) continue;
            if(Vector3.Dot(other.forward, toMe / distance) > -0.3f) continue;     // не сзади
            if(Vector3.Dot(transform.forward, -toMe / distance) < 0.4f) continue; // не к нему
            float side = Vector3.Dot(other.right, toMe) >= 0f ? 1f : -1f;
            push += other.right * side * (1f - distance / 14f) * 2.5f;
        }
        return push;
    }

    Vector3 ComputeMineAvoidance()
    {
        Vector3 push = Vector3.zero;
        foreach(CarMine mine in CarMine.Active){
            if(mine == null) continue;
            Vector3 toMine = mine.transform.position - transform.position;
            toMine.y = 0f;
            float distance = toMine.magnitude;
            if(distance > 12f || distance < 0.01f) continue;
            if(Vector3.Dot(transform.forward, toMine / distance) < 0.3f) continue;

            // Отворачиваем вбок от линии на мину, в ту сторону, где она не лежит.
            float side = Vector3.Dot(transform.right, toMine) > 0f ? -1f : 1f;
            push += transform.right * side * (1f - distance / 12f) * 1.5f;
        }
        return push;
    }

    bool IsMineBehind(float range)
    {
        foreach(CarMine mine in CarMine.Active){
            if(mine == null) continue;
            Vector3 toMine = mine.transform.position - transform.position;
            toMine.y = 0f;
            float distance = toMine.magnitude;
            if(distance < range && Vector3.Dot(-transform.forward, toMine / Mathf.Max(distance, 0.01f)) > 0.5f) return true;
        }
        return false;
    }

    // Отталкивание от соседних машин (кроме текущей цели - её как раз нужно таранить, а не
    // избегать). Без этого несколько ботов, атакующих одну и ту же цель, стремятся в одну и ту
    // же точку и сминаются друг в друга ещё на подъезде, вместо того чтобы обступить цель
    // с разных сторон. Сила отталкивания растёт линейно по мере приближения к соседу.
    Vector3 ComputeSeparation()
    {
        Vector3 push = Vector3.zero;
        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate == car) continue;
            if(candidate.transform == currentTarget) continue;

            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;

            Vector3 offset = transform.position - candidate.transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            if(distance > 0.01f && distance < separationRadius){
                push += offset.normalized * (1f - distance / separationRadius);
            }
        }
        return push;
    }

    // Имитация реакции водителя: реальную позицию/скорость цели AI "считывает" не каждый кадр,
    // а раз в reactionDelay, плюс добавляет случайный промах прицеливания.
    void UpdatePerceivedTarget()
    {
        reactionTimer -= Time.deltaTime;
        if(reactionTimer > 0f) return;
        reactionTimer = reactionDelay;

        // Упреждение - по времени, за которое бот долетит до цели на своей скорости (а не
        // фиксированные полсекунды): издалека метит туда, где цель будет, вплотную - в неё саму.
        Vector3 targetPoint = currentTarget.position;
        if(currentTargetRb != null){
            float distance = FlatDistance(transform.position, currentTarget.position);
            float leadTime = Mathf.Clamp(distance / Mathf.Max(rb.linearVelocity.magnitude, 8f), 0f, 1.5f) * Mathf.Lerp(0.5f, 1f, skill);
            Vector3 targetVelocity = currentTargetRb.linearVelocity;
            targetVelocity.y = 0f;
            targetPoint += targetVelocity * leadTime;
        }

        Vector2 aimError = Random.insideUnitCircle * aimErrorRadius;
        targetPoint += new Vector3(aimError.x, 0f, aimError.y);

        perceivedTargetPoint = targetPoint;
    }

    // Стрельба отдельна от манёвров тарана - AI не палит непрерывно, а раз в случайные
    // shootCooldownMin..shootCooldownMax секунд решает открыть короткую очередь длиной
    // burstDuration, если в этот момент цель на линии огня. Работает независимо от того,
    // едет ли машина вперёд, отъезжает от кучи или сдаёт назад (см. вызов в Update()).
    void HandleShooting()
    {
        if(guns == null) return;
        if(guns.broadside){
            HandleBroadsideShooting();
            return;
        }
        if(currentTarget == null) return;

        if(isBursting){
            if(IsTargetInLineOfFire()){
                guns.TryFire();
            }

            burstTimer -= Time.deltaTime;
            if(burstTimer <= 0f){
                isBursting = false;
                shootCooldownTimer = Random.Range(shootCooldownMin, shootCooldownMax);
            }
            return;
        }

        shootCooldownTimer -= Time.deltaTime;
        if(shootCooldownTimer <= 0f && IsTargetInLineOfFire()){
            isBursting = true;
            burstTimer = burstDuration;
            guns.TryFire();
        }
    }

    // ------------------------------------------------------------------ бортовой бой

    // Пулемёты фрегата бьют только вбок, поэтому таранить бесполезно: издалека бот едет к цели, а
    // вблизи кружит вокруг неё на broadsideDistance, держа её у борта. Направление обхода - то, что
    // ближе к текущему курсу (без разворотов); удаление поправляется сносом к цели или от неё.
    Vector3 BroadsideAttackPoint()
    {
        Vector3 target = perceivedTargetPoint;
        Vector3 fromTarget = transform.position - target;
        fromTarget.y = 0f;
        float distance = fromTarget.magnitude;
        if(distance > broadsideApproachDistance || distance < 0.1f) return target;

        Vector3 radial = fromTarget / distance;
        Vector3 tangent = Vector3.Cross(Vector3.up, radial);
        if(Vector3.Dot(tangent, transform.forward) < 0f) tangent = -tangent;
        float tooFar = Mathf.Clamp((distance - broadsideDistance) / 8f, -1f, 1f);
        Vector3 direction = (tangent - radial * tooFar).normalized;
        return transform.position + direction * 15f;
    }

    // Огонь каждым бортом, как только сбоку - любой живой соперник (не только цель): патроны
    // бесконечные, экономить нечего. Проверка раз в 0.1 с.
    float broadsideCheckTimer;
    bool enemyOnLeft, enemyOnRight;

    void HandleBroadsideShooting()
    {
        broadsideCheckTimer -= Time.deltaTime;
        if(broadsideCheckTimer <= 0f){
            broadsideCheckTimer = 0.1f;
            enemyOnLeft = EnemyOnSide(-1);
            enemyOnRight = EnemyOnSide(1);
        }
        if(enemyOnLeft) guns.TryFireSide(-1);
        if(enemyOnRight) guns.TryFireSide(1);
    }

    bool EnemyOnSide(int side)
    {
        Vector3 aim = transform.right * side;
        aim.y = 0f;
        foreach(PrometeoCarController other in PrometeoCarController.AllCars){
            if(other == null || other == car) continue;
            CarHealth otherHealth = other.GetComponent<CarHealth>();
            if(otherHealth != null && otherHealth.isDead) continue;

            Vector3 toOther = other.transform.position - transform.position;
            toOther.y = 0f;
            float distance = toOther.magnitude;
            if(distance > fireRange || distance < 0.5f) continue;
            if(Vector3.Angle(aim, toOther) > broadsideArc) continue;
            if(Physics.Raycast(transform.position + Vector3.up * 0.8f, toOther / distance, out RaycastHit hit, distance, ~0, QueryTriggerInteraction.Ignore)
                && hit.transform.root != other.transform.root && hit.transform.root != transform.root) continue;
            return true;
        }
        return false;
    }

    // Цель "на линии огня", если она в пределах fireRange, в пределах угла fireAngleThreshold
    // от направления машины, и между машиной и целью нет препятствия (стены/другой машины) -
    // иначе бот открывал бы огонь в стену или в спину случайно проезжающему мимо сопернику.
    bool IsTargetInLineOfFire()
    {
        Vector3 toTarget = currentTarget.position - transform.position;
        toTarget.y = 0f;

        float distance = toTarget.magnitude;
        if(distance > fireRange || distance < 0.01f) return false;

        float angle = Vector3.Angle(transform.forward, toTarget);
        if(angle > fireAngleThreshold) return false;

        if(Physics.Raycast(transform.position + Vector3.up * 0.5f, toTarget.normalized, out RaycastHit hit, distance)){
            if(hit.transform.root != currentTarget.root) return false;
        }

        return true;
    }

    // Форсаж, как и стрельба, доступен не постоянно - раз в nitroCooldown секунд AI проверяет,
    // есть ли удачная возможность для тарана, и с вероятностью nitroUseChance решает
    // воспользоваться нитро. Кулдаун списывается независимо от результата монетки - иначе при
    // неудачном броске AI пробовал бы снова в следующем же кадре, и вероятность 50/50 ничего
    // не значила бы (за секунду набралось бы десятки попыток).
    void HandleNitroUsage()
    {
        if(nitro == null || currentTarget == null) return;

        nitroCooldownTimer -= Time.deltaTime;
        if(nitroCooldownTimer > 0f) return;
        bool escaping = IsRetreating() && IsSomeoneTailgating();
        if(!escaping && !IsGoodRammingOpportunity()) return;

        nitroCooldownTimer = nitroCooldown;

        if(Random.value < nitroUseChance){
            nitro.TryActivate();
        }
    }

    // "Удачная возможность для тарана" - цель в разумном диапазоне дистанций (не вплотную, но и
    // не так далеко, чтобы машина успела свернуть с курса за время разгона), почти прямо по
    // курсу машины, и между нами нет препятствия - иначе AI на форсаже впечатался бы в стену.
    bool IsGoodRammingOpportunity()
    {
        Vector3 toTarget = currentTarget.position - transform.position;
        toTarget.y = 0f;

        float distance = toTarget.magnitude;
        if(distance < nitroMinDistance || distance > nitroMaxDistance) return false;

        float angle = Vector3.Angle(transform.forward, toTarget);
        if(angle > nitroAngleThreshold) return false;

        if(Physics.Raycast(transform.position + Vector3.up * 0.5f, toTarget.normalized, out RaycastHit hit, distance)){
            if(hit.transform.root != currentTarget.root) return false;
        }

        return true;
    }

    // Мина, как и стрельба/форсаж, доступна не постоянно - раз в mineDropCooldown секунд AI
    // проверяет, не пристроился ли кто-то сзади, и с вероятностью mineDropChance решает
    // сбросить мину. Кулдаун списывается независимо от результата монетки - иначе при неудаче
    // AI пробовал бы снова в следующем же кадре, и вероятность 50/50 ничего не значила бы.
    void HandleMineDropping()
    {
        if(mineDropper == null) return;

        mineDropCooldownTimer -= Time.deltaTime;
        if(mineDropCooldownTimer > 0f) return;
        if(!IsSomeoneTailgating()) return;

        mineDropCooldownTimer = mineDropCooldown;

        if(Random.value < mineDropChance){
            mineDropper.TryDropMine();
        }
    }

    // Ищет ЛЮБУЮ живую машину (не только currentTarget - от преследователя надо отбиваться
    // независимо от того, кого AI сейчас таранит), которая находится в узком секторе позади
    // машины и достаточно близко - именно "пристроилась в хвост", а не просто едет мимо сбоку.
    bool IsSomeoneTailgating()
    {
        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate.transform == transform) continue;

            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;

            Vector3 toOther = candidate.transform.position - transform.position;
            toOther.y = 0f;

            float distance = toOther.magnitude;
            if(distance < 0.01f) continue;

            float angleFromBehind = Vector3.Angle(-transform.forward, toOther);

            if(distance <= tailgateCheckDistance && angleFromBehind <= tailgateAngleThreshold){
                return true;
            }
        }

        return false;
    }

    // Прыжок-уклонение - если кто-то приближается очень быстро (высокая скорость сближения, а не
    // просто высокая скорость мимо), AI подпрыгивает, чтобы попытаться избежать столкновения.
    // Не привязано к currentTarget - опасность может исходить от любой машины поблизости,
    // включая ту, кого AI сам сейчас не таранит.
    void HandleJumpDodge()
    {
        if(jumpBooster == null) return;

        jumpDodgeCooldownTimer -= Time.deltaTime;
        if(jumpDodgeCooldownTimer > 0f) return;

        if(!IsFastApproachThreat()) return;

        jumpDodgeCooldownTimer = jumpDodgeCooldown;

        jumpBooster.TryJump();
    }

    // closingSpeed - скорость сокращения дистанции между машинами (проекция относительной
    // скорости на направление "от угрозы к нам"). Положительное значение и есть "приближается";
    // просто высокая скорость мимо (курсы не пересекаются) даст низкий или отрицательный
    // closingSpeed и не вызовет прыжок.
    bool IsFastApproachThreat()
    {
        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate.transform == transform) continue;

            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;

            Vector3 toSelf = transform.position - candidate.transform.position;
            toSelf.y = 0f;

            float distance = toSelf.magnitude;
            if(distance < 0.01f || distance > jumpDetectionRadius) continue;

            Rigidbody otherRb = candidate.GetComponent<Rigidbody>();
            if(otherRb == null) continue;

            Vector3 relativeVelocity = otherRb.linearVelocity - rb.linearVelocity;
            float closingSpeedKmH = Vector3.Dot(relativeVelocity, toSelf.normalized) * 3.6f;

            if(closingSpeedKmH >= jumpClosingSpeedThreshold){
                return true;
            }
        }
        return false;
    }

    // Три луча (центр, слева, справа) впереди машины. Если центр упирается в препятствие -
    // машина уходит в свободную сторону; если свободно нигде - начинает сдавать назад в
    // наиболее свободном направлении. Другие машины намеренно НЕ считаются препятствием
    // (см. IsRealObstacle) - иначе AI сворачивал бы прочь от той машины, которую пытается таранить.
    Vector3 AvoidObstacles(Vector3 desiredDirection)
    {
        Vector3 origin = transform.position + Vector3.up * 0.5f;

        if(!IsRealObstacle(origin, desiredDirection)){
            return desiredDirection;
        }

        // Прямой путь заблокирован - смотрим, куда можно уйти вбок.
        Vector3 rightDir = Quaternion.Euler(0f, sideRayAngle, 0f) * transform.forward;
        Vector3 leftDir = Quaternion.Euler(0f, -sideRayAngle, 0f) * transform.forward;

        bool rightBlocked = IsRealObstacle(origin + transform.right * obstacleSideOffset, rightDir);
        bool leftBlocked = IsRealObstacle(origin - transform.right * obstacleSideOffset, leftDir);

        if(!rightBlocked && leftBlocked){
            return Quaternion.Euler(0f, obstacleAvoidTurnAngle, 0f) * transform.forward;
        }else if(!leftBlocked && rightBlocked){
            return Quaternion.Euler(0f, -obstacleAvoidTurnAngle, 0f) * transform.forward;
        }else if(!leftBlocked && !rightBlocked){
            // Обе стороны свободны - выбираем ту, что ближе к целевому направлению.
            float rightDot = Vector3.Dot(rightDir, desiredDirection);
            float leftDot = Vector3.Dot(leftDir, desiredDirection);
            float turn = rightDot >= leftDot ? obstacleAvoidTurnAngle : -obstacleAvoidTurnAngle;
            return Quaternion.Euler(0f, turn, 0f) * transform.forward;
        }

        // Тупик: вперёд и в обе стороны заблокированы - сдаём назад в самое свободное направление.
        if(reverseCooldownTimer <= 0f){
            reverseTargetDirection = FindBestReverseDirection();
            reverseTimer = Random.Range(reverseDurationMin, reverseDurationMax);
            isReversing = true;
        }

        return -transform.forward;
    }

    bool IsRealObstacle(Vector3 origin, Vector3 direction)
    {
        return IsRealObstacle(origin, direction, obstacleCheckDistance);
    }

    bool IsRealObstacle(Vector3 origin, Vector3 direction, float distance)
    {
        int count;
        while((count = Physics.RaycastNonAlloc(origin, direction, obstacleHits, distance, obstacleAvoidMask)) == obstacleHits.Length)
            System.Array.Resize(ref obstacleHits, obstacleHits.Length * 2);
        for(int i = 0; i < count; i++){
            RaycastHit hit = obstacleHits[i];
            // Столкнулись с другой машиной - это не препятствие для объезда, а потенциальная цель.
            if(hit.collider.GetComponentInParent<PrometeoCarController>() != null) continue;
            // Разрушаемые объекты и брошенные машины - "мягкие" препятствия: каждый бот замечает
            // конкретный объект лишь с вероятностью softObstacleNoticeChance, остальные таранит.
            Component soft = hit.collider.GetComponentInParent<DestructibleProp>();
            if(soft == null) soft = hit.collider.GetComponentInParent<PropDeformation>();
            if(soft != null && !NoticesSoftObstacle(soft)) continue;
            return true;
        }
        return false;
    }

    // Решение "вижу / не вижу" постоянно для пары бот-объект (хеш от их ID), а не бросается заново
    // каждый кадр - иначе бот дёргался бы, то объезжая ящик, то снова направляясь в него.
    bool NoticesSoftObstacle(Component obstacle)
    {
        unchecked{
            uint hash = (uint)(GetHashCode() * 73856093) ^ (uint)(obstacle.gameObject.GetHashCode() * 19349663);
            hash ^= hash >> 13;
            hash *= 0x5bd1e995;
            hash ^= hash >> 15;
            return (hash % 1000u) / 1000f < softObstacleNoticeChance;
        }
    }

    // Ищет наиболее свободное направление позади машины (и сбоку), чтобы отъехать от стены/застревания.
    Vector3 FindBestReverseDirection()
    {
        Vector3 origin = transform.position + Vector3.up * 0.5f;
        float[] angles = { 180f, 135f, -135f, 90f, -90f };

        Vector3 bestDir = -transform.forward;
        float bestDistance = 0f;

        foreach(float angle in angles){
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * transform.forward;
            float distance = ObstacleDistance(origin, dir, reverseCheckDistance);
            if(distance > bestDistance){
                bestDistance = distance;
                bestDir = dir;
            }
        }

        return bestDir;
    }

    // Расстояние до первого препятствия по направлению - в отличие от IsRealObstacle (объезд на
    // подъезде к цели), здесь другие машины СЧИТАЮТСЯ препятствием. Если застревание вызвано тем,
    // что машины "слиплись" вплотную друг к другу, для отъезда нужно искать направление, реально
    // свободное от других машин, а не только от стен - иначе можно "отъехать" прямо в ту же машину,
    // в которую уже упирались.
    float ObstacleDistance(Vector3 origin, Vector3 direction, float maxDistance)
    {
        if(Physics.Raycast(origin, direction, out RaycastHit hit, maxDistance, obstacleAvoidMask)){
            return hit.distance;
        }
        return maxDistance;
    }

    // Рулит в сторону точки. Газ при этом не отпускаем: у машины на WheelCollider руль
    // доворачивает корпус только пока есть движение вперёд, поэтому обнуление газа в
    // повороте останавливает саму возможность довернуть - машина зависает с большим углом.
    void DriveTowards(Vector3 targetPosition)
    {
        SteerTowards(targetPosition);

        // Удар о здание наносит урон - перед стеной по курсу и перед крутым поворотом на большой
        // скорости бот сбрасывает газ и тормозит. Тормозной путь считается по текущей скорости.
        if(ShouldBrake(targetPosition)){
            if(isHandbraking){
                car.RecoverTraction();
                isHandbraking = false;
            }
            car.ThrottleOff();
            car.Brakes();
            return;
        }

        bool fastEnoughToDrift = Mathf.Abs(car.carSpeed) > minSpeedForHandbrakeTurn;
        bool forwardBlocked = IsRealObstacle(transform.position + Vector3.up * 0.5f, transform.forward);

        // Рядом со стеной не дрифтуем ручником - машина просто врежется в стену боком.
        if(!forwardBlocked && Mathf.Abs(GetSignedAngleTo(targetPosition)) > sharpTurnAngle && fastEnoughToDrift){
            car.Handbrake();
            isHandbraking = true;
        }else if(isHandbraking){
            car.RecoverTraction();
            isHandbraking = false;
        }

        car.GoForward();
    }

    // Аналог DriveTowards, но движется задним ходом (без ручника).
    void ReverseTowards(Vector3 targetPosition)
    {
        SteerTowards(targetPosition);
        if(isHandbraking){
            car.RecoverTraction();
            isHandbraking = false;
        }
        car.GoReverse();
    }

    // Поворачивает руль в сторону целевой точки, не нажимая газ/тормоз/ручник.
    void SteerTowards(Vector3 targetPosition)
    {
        Vector3 flatDirection = targetPosition - transform.position;
        flatDirection.y = 0f;

        if(flatDirection.sqrMagnitude > 0.01f){
            float signedAngle = Vector3.SignedAngle(transform.forward, flatDirection, Vector3.up);
            if(signedAngle > 3f){
                car.TurnRight();
            }else if(signedAngle < -3f){
                car.TurnLeft();
            }else{
                car.ResetSteeringAngle();
            }
        }
    }

    float GetSignedAngleTo(Vector3 targetPosition)
    {
        Vector3 flatDirection = targetPosition - transform.position;
        flatDirection.y = 0f;
        if(flatDirection.sqrMagnitude <= 0.01f) return 0f;
        return Vector3.SignedAngle(transform.forward, flatDirection, Vector3.up);
    }

    // Если текущая цель сильно оторвалась, временно поднимаем потолок скорости AI, чтобы он мог
    // догнать; если AI близко или обгоняет - потолок возвращается к обычному значению.
    void UpdateRubberBanding()
    {
        rubberBandTimer -= Time.deltaTime;
        if(rubberBandTimer > 0f) return;
        rubberBandTimer = rubberBandUpdateInterval;

        if(currentTarget == null){
            car.SetMaxSpeed(baseMaxSpeed);
            return;
        }

        float distance = Vector3.Distance(transform.position, currentTarget.position);
        float t = Mathf.Clamp01(distance / rubberBandDistance);
        float multiplier = Mathf.Lerp(1f, maxSpeedBoostMultiplier, t);
        car.SetMaxSpeed(Mathf.RoundToInt(baseMaxSpeed * multiplier));
    }

    // Раз в stuckCheckInterval проверяем реальное смещение машины (а не мгновенную скорость).
    // Если машина застряла - сдаёт назад, затем берёт паузу (reverseCooldown).
    void CheckIfStuck()
    {
        stuckCheckTimer += Time.deltaTime;
        if(stuckCheckTimer < stuckCheckInterval) return;

        float movedDistance = Vector3.Distance(transform.position, lastCheckPosition);
        lastCheckPosition = transform.position;
        stuckCheckTimer = 0f;

        if(movedDistance < minMoveDistance && reverseCooldownTimer <= 0f){
            // Сцепились с целью бампер в бампер - это не застревание, а таран без скорости. Урон
            // зависит от скорости удара, поэтому толкаться бесполезно: отъезжаем прямо назад и
            // разгоняемся для нового удара.
            if(currentTarget != null && FlatDistance(transform.position, currentTarget.position) < 7f){
                StartRamBackoff();
                return;
            }

            // Застревает снова и снова в одном месте (зацепился за угол, обломки, автобус) -
            // обычного короткого отъезда не хватает: сдаём назад дольше, пробуем подпрыгнуть
            // и строим маршрут заново.
            stuckCount = Time.time - lastStuckTime < 10f ? stuckCount + 1 : 1;
            lastStuckTime = Time.time;

            isReversing = true;
            reverseTargetDirection = FindBestReverseDirection();
            if(stuckCount >= 3){
                reverseTimer = Random.Range(2.5f, 3.5f);
                if(jumpBooster != null) jumpBooster.TryJump();
                pathRecalcTimer = 0f;
                stuckCount = 0;
            }else{
                reverseTimer = Random.Range(reverseDurationMin, reverseDurationMax);
            }
        }
    }

    // Отъезд для нового разгона после тарана без скорости. Третий отъезд подряд за 12 секунд, а
    // разогнаться так и не выходит (сцепились, позади стена) - откатываемся подальше в самую
    // свободную сторону и на время бросаем эту цель.
    void StartRamBackoff()
    {
        closeStallTimer = 0f;
        ramBackoffCount = Time.time - lastRamBackoffTime < 12f ? ramBackoffCount + 1 : 1;
        lastRamBackoffTime = Time.time;
        isReversing = true;

        if(ramBackoffCount >= 3){
            ramBackoffCount = 0;
            reverseTimer = Random.Range(2f, 3f);
            reverseTargetDirection = FindBestReverseDirection();
            ignoredTarget = currentTarget;
            ignoreTargetUntil = Time.time + 6f;
            ChooseBestTarget(true);
            return;
        }

        reverseTimer = Random.Range(1.2f, 1.8f);
        reverseTargetDirection = transform.forward;
    }

    // Упёрлись в цель и толкаем её почти без скорости - урона от этого нет (он зависит от
    // скорости удара). Машину при этом слегка покачивает, и проверка застревания по смещению
    // такое не ловит - поэтому отдельный таймер "медленно и вплотную к цели".
    void CheckCloseStall()
    {
        bool stalled = currentTarget != null && !isReversing && reverseCooldownTimer <= 0f
            && FlatDistance(transform.position, currentTarget.position) < 7f && Mathf.Abs(car.carSpeed) < 8f;
        closeStallTimer = stalled ? closeStallTimer + Time.deltaTime : 0f;
        if(closeStallTimer > 1.5f) StartRamBackoff();
    }

    void HandleReverse()
    {
        // Мина прямо позади - назад нельзя, прерываем манёвр (дальше бот её объедет передом).
        if(IsMineBehind(5f)){
            isReversing = false;
            reverseCooldownTimer = reverseCooldown;
            stuckCheckTimer = 0f;
            lastCheckPosition = transform.position;
            return;
        }

        SteerTowards(transform.position + reverseTargetDirection * 10f);
        if(isHandbraking){
            car.RecoverTraction();
            isHandbraking = false;
        }
        car.GoReverse();
        reverseTimer -= Time.deltaTime;
        if(reverseTimer <= 0f){
            isReversing = false;
            reverseCooldownTimer = reverseCooldown;
            stuckCheckTimer = 0f;
            lastCheckPosition = transform.position;
        }
    }

    // Считает, сколько ДРУГИХ живых машин находится в clumpCheckRadius - если их несколько,
    // AI, скорее всего, застрял в толпе, а не просто едет рядом с одной машиной.
    int CountNearbyCars()
    {
        int count = 0;
        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate == car) continue;
            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;
            if(Vector3.Distance(transform.position, candidate.transform.position) <= clumpCheckRadius){
                count++;
            }
        }
        return count;
    }

    // Копит clumpTimer, пока рядом держится куча машин; вне кучи таймер сразу сбрасывается -
    // важна именно непрерывность, а не суммарное время за всю игру. По истечении таймера решение
    // отъезжать принимается не гарантированно, а с вероятностью clumpRetreatChance - иначе вся
    // куча срывалась бы отъезжать одновременно и синхронно, что выглядело бы неестественно.
    // Кому не повезло - остаётся толкаться дальше и получит следующий шанс через clumpTimeToReact.
    void CheckClump()
    {
        bool inClump = CountNearbyCars() >= clumpMinNearbyCars;
        if(inClump){
            // Как только AI оказался в толпе, сразу меняем цель на самую дальнюю живую машину,
            // чтобы боты не кружились вокруг одной точки, а разъезжались по арене.
            if(!wasInClump){
                PickFarTarget();
            }

            clumpTimer += Time.deltaTime;
            if(clumpTimer >= clumpTimeToReact){
                clumpTimer = 0f;
                if(Random.value <= clumpRetreatChance){
                    StartRetreatFromClump();
                }
            }
            wasInClump = true;
        }else{
            clumpTimer = 0f;
            wasInClump = false;
        }
    }

    void StartRetreatFromClump()
    {
        isRetreatingFromClump = true;
        clumpTimer = 0f;
        retreatManeuverTimer = clumpRetreatTimeout;
        retreatStartPosition = transform.position;
        retreatDirection = ComputeRetreatDirection();

        // Обычный PickRandomTarget() не учитывает дистанцию - мог бы снова выбрать кого-то
        // из той же кучи, и после отъезда бот тут же вернулся бы обратно в то же скопление.
        // Явно берём самую ДАЛЬНЮЮ живую цель - это уводит бота в сторону от толпы, а не по
        // кругу в то же место.
        PickFarTarget();
    }

    // См. комментарий в StartRetreatFromClump() - выбирает самую дальнюю живую машину, а не
    // случайную, как обычный PickRandomTarget().
    void PickFarTarget()
    {
        retargetTimer = retargetInterval;

        // В режиме "все против игрока" цель всегда одна - сам игрок, "дальняя цель" тут не имеет
        // смысла (менять её на другого бота было бы нарушением режима). Сам отъезд от кучи
        // (retreatDirection) уже физически уводит машину в сторону - этого достаточно.
        if(AllAgainstPlayer){
            PickPlayerTarget();
            return;
        }

        PrometeoCarController best = null;
        float bestDistance = -1f;

        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate == car) continue;

            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;

            float distance = Vector3.Distance(transform.position, candidate.transform.position);
            if(distance > bestDistance){
                bestDistance = distance;
                best = candidate;
            }
        }

        if(best == null){
            currentTarget = null;
            currentTargetRb = null;
            return;
        }

        currentTarget = best.transform;
        currentTargetRb = best.GetComponent<Rigidbody>();
    }

    // Направление - прочь от СРЕДНЕЙ точки соседних машин, а не просто назад: если куча
    // сбоку или спереди, банальный реверс уткнётся в ту же кучу под другим углом.
    Vector3 ComputeRetreatDirection()
    {
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
            if(candidate == null || candidate == car) continue;
            CarHealth health = candidate.GetComponent<CarHealth>();
            if(health != null && health.isDead) continue;
            if(Vector3.Distance(transform.position, candidate.transform.position) <= clumpCheckRadius){
                sum += candidate.transform.position;
                count++;
            }
        }
        if(count == 0) return -transform.forward;

        Vector3 clumpCenter = sum / count;
        Vector3 direction = transform.position - clumpCenter;
        direction.y = 0f;

        // Машины могут стоять почти вплотную друг на друге - тогда направление "прочь от
        // центра" вырождается в почти нулевой вектор. Берём случайное направление вместо него.
        if(direction.sqrMagnitude < 0.01f){
            Vector2 randomFlat = Random.insideUnitCircle;
            direction = new Vector3(randomFlat.x, 0f, randomFlat.y);
        }

        return direction.normalized;
    }

    // Едет прочь от кучи (объезжая стены на пути так же, как при таране), пока не отъедет
    // на clumpRetreatDistance или не истечёт таймаут - после этого управление возвращается
    // обычному Ram(), который уже сам разгонится в сторону цели с появившейся дистанции.
    void HandleRetreatFromClump()
    {
        retreatManeuverTimer -= Time.deltaTime;

        float distanceFromStart = Vector3.Distance(transform.position, retreatStartPosition);
        if(distanceFromStart >= clumpRetreatDistance || retreatManeuverTimer <= 0f){
            isRetreatingFromClump = false;
            return;
        }

        Vector3 finalDirection = AvoidObstacles(retreatDirection);
        if(isReversing) return;

        Vector3 targetPoint = transform.position + finalDirection * 10f;
        if(Vector3.Dot(transform.forward, finalDirection) < -0.2f){
            ReverseTowards(targetPoint);
        }else{
            DriveTowards(targetPoint);
        }
    }

    void OnDrawGizmosSelected()
    {
        if(currentTarget != null){
            Gizmos.color = Color.red;
            Gizmos.DrawLine(transform.position, currentTarget.position);
        }
    }
}
