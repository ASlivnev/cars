using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Игровой интерфейс арены. Повесить на пустой объект в сцене (один на сцену) - весь UI строится
// кодом при старте, как и CarHealthBar, руками в иерархии ничего собирать не нужно:
//  - слева сверху: таблица соперников (цвет, имя, здоровье, фраги) и сколько их осталось;
//  - справа сверху: радар - цветные треугольные стрелки показывают, в какой стороне каждый враг
//    (ближе к центру - ближе враг), в центре - машина игрока;
//  - над каждым видимым врагом - маленький треугольник того же цвета;
//  - снизу: прочность игрока, слоты оружия с клавишами и зарядами, спидометр;
//  - по центру сверху - всплывающие сообщения (подобранный бонус, уничтоженный соперник);
//  - экраны победы/поражения с кнопкой перезапуска - назначаются в GameManager.winUI/loseUI.
public class ArenaHUD : MonoBehaviour
{
    [Tooltip("Шрифт для крупных цифр (например, Teko-Bold). Необязательно - без него используется шрифт TextMeshPro по умолчанию")]
    public Font numberFont;
    [Tooltip("Цвета соперников по порядку - стрелки радара, метки над машинами и строки в таблице")]
    public Color[] enemyColors = {
        new Color(1f, 0.27f, 0.27f), new Color(1f, 0.6f, 0.15f), new Color(1f, 0.92f, 0.2f), new Color(0.45f, 1f, 0.3f),
        new Color(0.2f, 0.95f, 0.95f), new Color(0.35f, 0.55f, 1f), new Color(0.85f, 0.4f, 1f), new Color(1f, 0.45f, 0.75f),
        new Color(0.6f, 0.4f, 0.2f), new Color(0.75f, 0.85f, 1f), new Color(0.1f, 0.6f, 0.35f), new Color(1f, 1f, 1f),
    };
    [Tooltip("Дистанция (м), соответствующая краю радара. Враги дальше рисуются на краю, полупрозрачными")]
    public float radarRange = 160f;
    [Tooltip("Показывать экранное (сенсорное) управление и в редакторе/на ПК - для проверки мобильной раскладки. На телефонах и планшетах включается само")]
    public bool forceTouchControls = false;

    bool touchMode;

    static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.78f);
    static readonly Color AccentColor = new Color(1f, 0.62f, 0.16f);
    static readonly Color DimTextColor = new Color(1f, 1f, 1f, 0.55f);

    class EnemyEntry
    {
        public string carName;
        public PrometeoCarController car;
        public CarHealth health;
        public Color color;
        public RectTransform radarArrow;
        public Image radarImage;
        public RectTransform marker;
        public RectTransform row;
        public RectTransform rowHealthFill;
        public TMP_Text rowName;
        public TMP_Text rowFrags;
        public TMP_Text rowDeaths;
        public TMP_Text rowRank;
        public CanvasGroup rowGroup;
    }

    class WeaponSlot
    {
        public RectTransform root;
        public CanvasGroup group;
        public TMP_Text count;
        public Image accent;
        public Color color;
        public int lastValue = -1;
        public float pulse;
        public float baseScale = 1f;            // на телефоне кнопки оружия разного размера
        public System.Func<bool> pressed;       // палец на кнопке - слот чуть утапливается
    }

    class Toast
    {
        public RectTransform rect;
        public CanvasGroup group;
        public float age;
    }

    GameManager gameManager;
    Camera cam;
    RectTransform canvasRect;
    TMP_FontAsset numberFontAsset;

    PrometeoCarController playerCar;
    CarHealth playerHealth;
    CarNitro playerNitro;
    CarMachineGuns playerGuns;
    CarMineDropper playerMines;
    CarJumpBooster playerJump;

    readonly List<EnemyEntry> enemies = new List<EnemyEntry>();
    readonly List<Toast> toasts = new List<Toast>();
    WeaponSlot nitroSlot, gunsSlot, minesSlot, jumpSlot, abilitySlot;
    WeaponSlot rightBroadsideSlot;   // фрегат: gunsSlot - левый борт, этот - правый
    CarAbility playerAbility;

    RectTransform healthFill, healthTrail;
    Image healthFillImage;
    TMP_Text healthValue;
    float trailRatio = 1f;

    Image speedArc;
    TMP_Text speedValue;
    RectTransform radarPlayer;
    RectTransform radarRoot;
    TMP_Text radarLabel;
    TMP_Text jammedText;     // "ПОМЕХИ" над оружием, пока игрок в поле глушилки
    CanvasGroup weaponsGroup;

    // Разведчик (CarBalance.ScoutCar): радар дальнобойнее и показывает бонусы - точки цвета бонуса.
    bool playerIsScout;
    readonly List<RectTransform> pickupBlips = new List<RectTransform>();
    readonly List<Image> pickupBlipColors = new List<Image>();
    float RadarRange => playerIsScout ? CarBalance.ScoutRadarRange : radarRange;
    TMP_Text playerDeathsText;
    TMP_Text timerText;
    GameObject deathOverlay;
    TMP_Text deathCountdown;
    GameObject leaderboardScreen;
    GameObject selectionScreen;
    CanvasScaler hudScaler;
    RectTransform playerRow;
    RectTransform scoreboard;
    RectTransform toastRoot;
    RectTransform markersRoot;
    TMP_Text playerFragsText;
    int streak, bestStreak;
    RectTransform pauseButton;
    GameObject pauseScreen;
    TMP_Text pauseStats;
    Image damageFlash;
    static Sprite vignette;
    static Sprite studioBackdrop;
    float nextStatusUpdate;
    int arenaMask;
    bool arenaHidden;
    TMP_Text playerRankText, scoreDots;
    RectTransform weaponsBar, touchRoot;

    // Гараж (Garage): тот же экран выбора машины, открытый посреди раунда с экрана гибели.
    bool garageMode;
    string respawnCar;              // на какой машине игрок вернётся в бой
    string pendingTrophy;
    bool wasPlayerDead;
    PrometeoCarController pendingSwitch;   // ArenaRound.PlayerSwitched - HUD перестраивается
    TMP_Text deathCarText, respawnHint;
    string deathCarShown;
    int deathRentShown;
    GameObject respawnButton;

    CanvasGroup trophyBanner;
    TMP_Text trophyName;
    float trophyAge = -1f;
    TMP_Text rentText, afkText;
    LineRenderer playerRing, playerRingPulse;
    PrometeoCarController ringCar;
    float ringRadius;

    GameObject winScreen, loseScreen;
    TMP_Text winSubtitle, loseSubtitle;

    static Sprite roundedSprite, circleSprite, ringSprite, triangleSprite;

    // ------------------------------------------------------------------ построение

    void Awake()
    {
        cam = Camera.main;
        if(numberFont != null){
            numberFontAsset = TMP_FontAsset.CreateFontAsset(numberFont);
            if(numberFontAsset != null && TMP_Settings.defaultFontAsset != null){
                numberFontAsset.fallbackFontAssetTable = new List<TMP_FontAsset>{ TMP_Settings.defaultFontAsset };
            }
        }

        DetectTouchMode();
        TouchControls.ResetAll();

        // Пока CrazyGames SDK не готов и гаража нет - заставка во весь экран, а не голый город.
        if(ArenaRound.Instance != null && ArenaRound.Instance.AwaitingPlayerSelection) BuildLoadingCover();
        EnsureEventSystem();
        BuildMuteButton();
        if(GetComponent<ArenaMusic>() == null) gameObject.AddComponent<ArenaMusic>();
        if(GetComponent<AdaptiveQuality>() == null) gameObject.AddComponent<AdaptiveQuality>();
        gameManager = FindAnyObjectByType<GameManager>();

        ArenaPickup.PickedUp += OnPickedUp;
        CarHealth.AnyDied += OnCarDied;
        CarHealth.AnyDamaged += OnCarDamaged;
        ArenaRound.CarRespawned += OnCarRespawned;
        ArenaRound.RoundEnded += OnRoundEnded;
        ArenaRound.PlayerSelected += OnPlayerSelected;
        ArenaRound.PlayerSwitched += OnPlayerSwitched;
        ArenaRound.TrophyEarned += OnTrophyEarned;
        CrazyGamesBridge.PlatformMuteChanged += ApplyMute;
        // Тексты интерфейса - на языке игрока, а его сообщает CrazyGames SDK: строим после его готовности.
        CrazyGamesBridge.WhenReady(BuildHud);
    }

    void BuildHud()
    {
        BuildCanvas();
        BuildEndScreens();
        // Экраны конца раунда включает GameManager в конце матча.
        winScreen.SetActive(false);
        loseScreen.SetActive(false);
        if(gameManager != null){
            gameManager.winUI = winScreen;
            gameManager.loseUI = loseScreen;
        }
        if(ArenaRound.Instance != null) BuildRoundUI();
    }

    void OnDestroy()
    {
        RestoreArena();
        ArenaPickup.PickedUp -= OnPickedUp;
        CarHealth.AnyDied -= OnCarDied;
        CarHealth.AnyDamaged -= OnCarDamaged;
        ArenaRound.CarRespawned -= OnCarRespawned;
        ArenaRound.RoundEnded -= OnRoundEnded;
        ArenaRound.PlayerSelected -= OnPlayerSelected;
        ArenaRound.PlayerSwitched -= OnPlayerSwitched;
        ArenaRound.TrophyEarned -= OnTrophyEarned;
        CrazyGamesBridge.PlatformMuteChanged -= ApplyMute;
        if(playerRing != null) Destroy(playerRing.transform.parent.gameObject);
    }

    // Машины регистрируются в PrometeoCarController.AllCars в OnEnable - к Start() все уже там.
    // На арене с раундом игрок сначала выбирает машину - остальной HUD строится после выбора.
    void Start()
    {
        if(ArenaRound.Instance != null && ArenaRound.Instance.AwaitingPlayerSelection){
            // Гараж читается из сохранений площадки - только после инициализации SDK.
            CrazyGamesBridge.WhenReady(() => {
                Garage.Load();
                DetectTouchMode();
                if(ArenaTraining.ShowPrize){
                    ArenaTraining.ClearPrize();
                    selectionRestoreCar = ArenaTraining.Prize;
                    BuildSelectionScreen();
                    return;
                }
                if(ArenaRound.Instance.TryStartTraining()) return;
                BuildSelectionScreen();
            });
            return;
        }
        CrazyGamesBridge.WhenReady(() => BuildPlayerUI(null));
    }

    void OnPlayerSelected(PrometeoCarController selected)
    {
        CloseSelectionScreen();
        CloseLoadingCover();
        BuildPlayerUI(selected);
        if(ArenaRound.Instance.Training != null){
            BuildTraining(ArenaRound.Instance.Training);
            return;
        }
        ShowToast(Loc.T("round.goal"), AccentColor);
    }

    void CloseSelectionScreen()
    {
        RestoreArena();
        if(selectionScreen != null) Destroy(selectionScreen);
        selectionScreen = null;
        if(previewStage != null) Destroy(previewStage.gameObject);
        previewStage = null;
        selectionCars.Clear();
        selectionDots.Clear();
        garageMode = false;
        canvasRect.GetComponent<Canvas>().enabled = true;
    }

    // Игрок вернулся в бой на другой машине: таблица, радар, оружие - под новую машину. Старые
    // экземпляры уничтожаются в конце кадра - перестраиваем HUD в следующем (Update).
    void OnPlayerSwitched(PrometeoCarController newCar) => pendingSwitch = newCar;

    void RebuildPlayerUI(PrometeoCarController newCar)
    {
        foreach(EnemyEntry e in enemies){
            if(e.radarArrow != null) Destroy(e.radarArrow.gameObject);
            if(e.marker != null) Destroy(e.marker.gameObject);
        }
        enemies.Clear();
        if(scoreboard != null) Destroy(scoreboard.gameObject);
        if(weaponsBar != null) Destroy(weaponsBar.gameObject);
        if(jammedText != null) Destroy(jammedText.gameObject);
        if(touchRoot != null) Destroy(touchRoot.gameObject);
        nitroSlot = gunsSlot = minesSlot = jumpSlot = abilitySlot = rightBroadsideSlot = null;
        playerRow = null;
        playerCar = null;
        TouchControls.ResetAll();
        BuildPlayerUI(newCar);
        trailRatio = 1f;
        ShowToast(Loc.F("hud.in_battle", Loc.CarName(newCar.name).ToUpper()), AccentColor);
    }

    // selected == null - игрок тот, у кого CarRole.isPlayer (сцена без выбора машины).
    void BuildPlayerUI(PrometeoCarController selected)
    {
        int colorIndex = 0;
        IEnumerable<PrometeoCarController> cars = ArenaRound.Instance != null
            ? ArenaRound.Instance.Participants : PrometeoCarController.AllCars;
        foreach(PrometeoCarController car in cars){
            if(car == null) continue;
            CarRole role = car.GetComponent<CarRole>();
            bool isPlayer = selected != null ? car == selected : role != null && role.isPlayer;
            if(isPlayer && playerCar == null){
                playerCar = car;
                continue;
            }
            var entry = new EnemyEntry{ carName = car.name, car = car, health = car.GetComponent<CarHealth>(), color = enemyColors[colorIndex++ % enemyColors.Length] };
            enemies.Add(entry);
        }

        if(playerCar != null){
            playerHealth = playerCar.GetComponent<CarHealth>();
            playerNitro = playerCar.GetComponent<CarNitro>();
            playerGuns = playerCar.GetComponent<CarMachineGuns>();
            playerMines = playerCar.GetComponent<CarMineDropper>();
            playerJump = playerCar.GetComponent<CarJumpBooster>();
            playerAbility = playerCar.GetComponent<CarAbility>();
            respawnCar = playerCar.name;
        }
        SetScoutRadar(playerCar != null && playerCar.name == CarBalance.ScoutCar);

        BuildScoreboard();
        BuildRadarArrows();
        BuildWeaponSlots();
        if(touchMode) BuildTouchControls();
        ApplyLayout();
    }

    // ------------------------------------------------------------------ выбор машины
    // Стартовый экран - слайдер: 3D-модель машины на подиуме (CarPreviewStage), стрелки по бокам,
    // характеристики и кнопка "В БОЙ". Игра стоит на паузе (Time.timeScale = 0), UI работает -
    // EventSystem и вся анимация экрана идут по unscaled time.
    // Управление: стрелки/A,D - листать, Enter/Space - выбрать, мышь - крутить модель.

    class StatBar
    {
        public RectTransform fill;
        public TMP_Text value;
        public float shown;
        public float max;
    }

    readonly List<PrometeoCarController> selectionCars = new List<PrometeoCarController>();
    int selectionIndex;
    CarPreviewStage previewStage;
    TMP_Text selectionName, selectionCounter, selectionSpecial, selectionStatus, selectionAdNote, goLabel;
    Image goImage, adButton;
    RawImage selectionView;
    GameObject selectionLock;
    StatBar healthStat, speedStat, massStat;
    readonly List<Image> selectionDots = new List<Image>();
    RectTransform selectionNameRoot;
    float selectionPulse;
    RectTransform selectionCanvasRect, selectionContent;
    bool selectionPortrait;

    // Раскладка экрана выбора: горизонтальная (окно с моделью посередине, стрелки по бокам) и
    // вертикальная для телефона в портретной ориентации (всё столбиком, крупная кнопка).
    struct SelectionLayout
    {
        public Vector2 size;
        public float titleY, viewW, viewH, viewY, arrowX;
        public float nameY, counterY, specialY, specialW, specialH;
        public float statY, statStep, dotsY, goY, hintY;
        public Vector2 goSize, backPos;
    }

    static readonly SelectionLayout LandscapeSelection = new SelectionLayout{
        size = new Vector2(1600f, 1080f), titleY = 490f, viewW = 1040f, viewH = 520f, viewY = 170f, arrowX = 600f,
        nameY = -140f, counterY = -188f, specialY = -218f, specialW = 1100f, specialH = 26f,
        statY = -258f, statStep = 34f, dotsY = -366f, goY = -428f, hintY = -500f,
        goSize = new Vector2(360f, 72f), backPos = new Vector2(-560f, 490f),
    };

    static readonly SelectionLayout PortraitSelection = new SelectionLayout{
        size = new Vector2(1000f, 1800f), titleY = 820f, viewW = 940f, viewH = 760f, viewY = 380f, arrowX = 410f,
        nameY = -60f, counterY = -110f, specialY = -160f, specialW = 940f, specialH = 60f,
        statY = -240f, statStep = 40f, dotsY = -370f, goY = -470f, hintY = -570f,
        goSize = new Vector2(480f, 100f), backPos = new Vector2(-390f, 880f),
    };

    SelectionLayout CurrentSelectionLayout => selectionPortrait ? PortraitSelection : LandscapeSelection;

    // Макет целиком вписывается в текущий размер canvas (масштаб по меньшей стороне).
    void FitSelectionContent()
    {
        Vector2 size = selectionCanvasRect.rect.size;
        if(size.x <= 0f || size.y <= 0f) return;
        Vector2 layout = CurrentSelectionLayout.size;
        float scale = Mathf.Min(size.x / layout.x, size.y / layout.y);
        selectionContent.localScale = Vector3.one * scale;
    }

    // Телефон повернули - экран выбора собирается заново в другой раскладке, на той же машине.
    void RebuildSelectionScreen()
    {
        string current = selectionCars.Count > 0 ? selectionCars[selectionIndex].name : null;
        bool garage = garageMode;
        if(selectionScreen != null) Destroy(selectionScreen);
        if(previewStage != null) Destroy(previewStage.gameObject);
        previewStage = null;
        selectionCars.Clear();
        selectionDots.Clear();
        garageMode = garage;
        selectionRestoreCar = current;
        BuildSelectionScreen();
    }

    string selectionRestoreCar;

    // Гараж посреди раунда (с экрана гибели): игра не на паузе, выбор только запоминается - в бой
    // игрок возвращается кнопкой "В БОЙ!" экрана гибели.
    void OpenGarage()
    {
        if(selectionScreen != null) return;
        garageMode = true;
        BuildSelectionScreen();
    }

    void RestoreArena()
    {
        if(arenaHidden && cam != null) cam.cullingMask = arenaMask;
        arenaHidden = false;
    }

    static Sprite StudioBackdrop()
    {
        if(studioBackdrop != null) return studioBackdrop;
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false){ wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for(int y = 0; y < size; y++){
            for(int x = 0; x < size; x++){
                float u = Mathf.Abs(x - 127.5f) / 128f;
                float v = y / 255f;
                float glow = Mathf.Clamp01(1f - u * u - 2f * (v - 0.68f) * (v - 0.68f));
                Color c = Color.Lerp(new Color(0.018f, 0.025f, 0.042f), new Color(0.11f, 0.16f, 0.22f), glow);
                float diagonal = u - v * 0.35f;
                if(diagonal > 0.44f && diagonal < 0.65f) c += AccentColor * (0.09f * Mathf.Sin((diagonal - 0.44f) * 15f));
                pixels[y * size + x] = c;
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        studioBackdrop = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect);
        return studioBackdrop;
    }

    void BuildSelectionScreen()
    {
        // Модели - с нетронутых шаблонов возрождения (живые машины бывают помяты и разбиты).
        if(ArenaRound.Instance != null) selectionCars.AddRange(ArenaRound.Instance.CarTemplates);
        if(selectionCars.Count == 0){
            foreach(PrometeoCarController car in PrometeoCarController.AllCars){
                if(car != null) selectionCars.Add(car);
            }
        }
        // Умный порядок (Garage.GarageOrder): первой - последний трофей, доступные машины - рядом с
        // ней в обе стороны, закрытые - дальше всего.
        List<PrometeoCarController> ordered = Garage.GarageOrder(selectionCars, c => c.name);
        selectionCars.Clear();
        selectionCars.AddRange(ordered);
        selectionIndex = 0;
        // Поворот телефона пересобирает экран - остаёмся на той же машине.
        if(!string.IsNullOrEmpty(selectionRestoreCar)) selectionIndex = Mathf.Max(0, selectionCars.FindIndex(c => c.name == selectionRestoreCar));
        selectionRestoreCar = null;
        selectionPortrait = IsPortrait;
        SelectionLayout L = CurrentSelectionLayout;

        // Свой Canvas поверх всего; игровой HUD на время выбора скрыт (включает OnPlayerSelected).
        var canvasGo = new GameObject("Car Selection", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = selectionPortrait ? new Vector2(1080f, 1920f) : new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        canvasRect.GetComponent<Canvas>().enabled = false;
        selectionCanvasRect = (RectTransform)canvasGo.transform;
        CloseLoadingCover();

        // Затемнение ловит клики, чтобы они не уходили в HUD под ним.
        Image dim = Img("Dim", selectionCanvasRect, StudioBackdrop(), Color.white);
        dim.raycastTarget = true;
        Stretch(dim.rectTransform);

        // Весь экран свёрстан в макете SelectionLayout и целиком вписывается в окно любой формы
        // (UpdateSelection): ничего не налезает друг на друга ни в 16:9, ни в 4:3, ни в узком окне.
        RectTransform root = NewRect("Content", selectionCanvasRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, L.size);
        selectionContent = root;
        FitSelectionContent();

        TMP_Text title = Txt("Title", root, Loc.T(garageMode ? "garage.title" : "select.title"), 58, AccentColor, TextAlignmentOptions.Center, numberFontAsset);
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, L.titleY), new Vector2(L.size.x - 40f, 80f));
        title.enableAutoSizing = true;
        title.fontSizeMin = 30f;
        title.fontSizeMax = 58f;
        title.characterSpacing = 8f;
        if(numberFontAsset == null) title.fontStyle = FontStyles.Bold;

        // Окно с моделью.
        float viewW = L.viewW, viewH = L.viewH, viewY = L.viewY;
        // Текстура - в пропорциях окна, иначе модель растягивается.
        float resolution = Mathf.Clamp(Screen.width / L.size.x, 0.55f, AdaptiveQuality.Lightweight ? 0.8f : touchMode ? 1f : 1.25f);
        previewStage = CarPreviewStage.Create(Mathf.RoundToInt(viewW * resolution), Mathf.RoundToInt(viewH * resolution));
        // За непрозрачным меню не рисуем город второй камерой.
        if(!arenaHidden && cam != null){
            arenaMask = cam.cullingMask;
            cam.cullingMask = 0;
            arenaHidden = true;
        }
        RectTransform frame = Panel("Preview Frame", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, viewY), new Vector2(viewW + 12f, viewH + 12f));
        RawImage view = new GameObject("Preview", typeof(RectTransform)).AddComponent<RawImage>();
        view.rectTransform.SetParent(frame, false);
        Stretch(view.rectTransform, 6f);
        view.texture = previewStage.Texture;
        view.raycastTarget = true;
        view.gameObject.AddComponent<CarPreviewDrag>().stage = previewStage;
        selectionView = view;

        // Закрытая машина: модель затемнена, поверх - "ЗАКРЫТА".
        TMP_Text lockText = Txt("Lock", frame, Loc.T("select.locked"), 72, new Color(1f, 1f, 1f, 0.85f), TextAlignmentOptions.Center, numberFontAsset);
        Stretch(lockText.rectTransform);
        lockText.characterSpacing = 12f;
        if(numberFontAsset == null) lockText.fontStyle = FontStyles.Bold;
        selectionLock = lockText.gameObject;

        RectTransform accent = Img("Accent", frame, RoundedSprite(), AccentColor).rectTransform;
        accent.anchorMin = new Vector2(0f, 0f);
        accent.anchorMax = new Vector2(1f, 0f);
        accent.pivot = new Vector2(0.5f, 1f);
        accent.offsetMin = new Vector2(60f, -4f);
        accent.offsetMax = new Vector2(-60f, 2f);

        ArrowButton("Prev", root, -1, new Vector2(-L.arrowX, viewY));
        ArrowButton("Next", root, +1, new Vector2(L.arrowX, viewY));

        // Имя, номер, особенность.
        selectionNameRoot = NewRect("Name Root", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, L.nameY), new Vector2(900f, 70f));
        selectionName = Txt("Name", selectionNameRoot, "", 64, Color.white, TextAlignmentOptions.Center, numberFontAsset);
        Stretch(selectionName.rectTransform);
        selectionName.characterSpacing = 6f;
        if(numberFontAsset == null) selectionName.fontStyle = FontStyles.Bold;
        selectionCounter = Txt("Counter", root, "", 18, DimTextColor, TextAlignmentOptions.Center);
        Place(selectionCounter.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, L.counterY), new Vector2(300f, 24f));
        selectionCounter.characterSpacing = 4f;
        selectionSpecial = Txt("Special", root, "", 18, new Color(1f, 0.4f, 0.3f), TextAlignmentOptions.Center);
        Place(selectionSpecial.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, L.specialY), new Vector2(L.specialW, L.specialH));
        selectionSpecial.enableAutoSizing = true;
        selectionSpecial.fontSizeMin = 12f;
        selectionSpecial.fontSizeMax = 18f;
        selectionSpecial.fontStyle = FontStyles.Bold;
        selectionSpecial.characterSpacing = 2f;

        // Доступность машины в гараже (Garage) - внизу окна с моделью; у закрытой на время машины
        // посреди окна - кнопка rewarded-рекламы (необязательная, открывает машину сразу).
        RectTransform statusBack = Img("Status Back", root, RoundedSprite(), new Color(0f, 0f, 0f, 0.55f)).rectTransform;
        Place(statusBack, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, viewY - viewH * 0.5f + 34f), new Vector2(viewW - 40f, 46f));
        selectionStatus = Txt("Status", statusBack, "", 24, Color.white, TextAlignmentOptions.Center);
        Stretch(selectionStatus.rectTransform, 8f);
        selectionStatus.enableAutoSizing = true;
        selectionStatus.fontSizeMin = 12f;
        selectionStatus.fontSizeMax = 24f;
        selectionStatus.fontStyle = FontStyles.Bold;
        selectionStatus.characterSpacing = 2f;
        adButton = TextButton(root, "Ad Button", Loc.T("select.watch_ad"), new Color(0.3f, 0.85f, 0.4f), new Vector2(0f, viewY - 100f), new Vector2(540f, 66f), 22, WatchAdForSelected, out TMP_Text adLabel);
        adLabel.characterSpacing = 1f;
        selectionAdNote = Txt("Ad Note", root, "", 16, new Color(1f, 1f, 1f, 0.8f), TextAlignmentOptions.Center);
        Place(selectionAdNote.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, viewY - 148f), new Vector2(600f, 24f));

        // Характеристики - относительно лучшей машины арены.
        float maxHealth = 1f, maxSpeed = 1f, maxMass = 1f;
        foreach(PrometeoCarController car in selectionCars){
            CarHealth h = car.GetComponent<CarHealth>();
            Rigidbody rb = car.GetComponent<Rigidbody>();
            if(h != null) maxHealth = Mathf.Max(maxHealth, h.maxHealth);
            maxSpeed = Mathf.Max(maxSpeed, car.GetMaxSpeed());
            if(rb != null) maxMass = Mathf.Max(maxMass, rb.mass);
        }
        healthStat = StatRow(root, Loc.T("stat.durability"), new Color(0.35f, 0.95f, 0.45f), L.statY, maxHealth);
        speedStat = StatRow(root, Loc.T("stat.speed"), new Color(0.3f, 0.75f, 1f), L.statY - L.statStep, maxSpeed);
        massStat = StatRow(root, Loc.T("stat.mass"), AccentColor, L.statY - L.statStep * 2f, maxMass);

        // Точки-индикатор.
        const float dotGap = 22f;
        for(int i = 0; i < selectionCars.Count; i++){
            Image dot = Img("Dot " + i, root, CircleSprite(), Color.white);
            Place(dot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - (selectionCars.Count - 1) * 0.5f) * dotGap, L.dotsY), new Vector2(10f, 10f));
            selectionDots.Add(dot);
        }

        // Кнопка старта.
        goImage = Img("Go Button", root, RoundedSprite(), Color.white);
        goImage.raycastTarget = true;
        Place(goImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, L.goY), L.goSize);
        Button goButton = goImage.gameObject.AddComponent<Button>();
        goButton.targetGraphic = goImage;
        ColorBlock colors = goButton.colors;
        colors.normalColor = AccentColor;
        colors.highlightedColor = Color.Lerp(AccentColor, Color.white, 0.35f);
        colors.selectedColor = AccentColor;
        colors.pressedColor = Color.Lerp(AccentColor, Color.black, 0.25f);
        goButton.colors = colors;
        goButton.onClick.AddListener(ConfirmSelection);
        goLabel = Txt("Label", goImage.rectTransform, Loc.T(garageMode ? "select.choose" : "select.go"), 34, new Color(0.08f, 0.08f, 0.1f), TextAlignmentOptions.Center);
        Stretch(goLabel.rectTransform);
        goLabel.fontStyle = FontStyles.Bold;
        goLabel.characterSpacing = 8f;

        // В гараже посреди раунда - выход без смены машины.
        if(garageMode){
            TextButton(root, "Back Button", Loc.T("select.back"), new Color(1f, 1f, 1f, 0.75f), L.backPos, new Vector2(200f, 60f), 24, CloseSelectionScreen, out _);
        }

        TMP_Text hint = Txt("Hint", root, Loc.T(touchMode ? "select.hint_touch" : garageMode ? "garage.hint_keys" : "select.hint_keys"), touchMode ? 20 : 15, DimTextColor, TextAlignmentOptions.Center);
        Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, L.hintY), new Vector2(L.size.x - 40f, 28f));
        hint.enableAutoSizing = true;
        hint.fontSizeMin = 10f;
        hint.fontSizeMax = touchMode ? 20f : 15f;
        hint.characterSpacing = 3f;

        selectionScreen = canvasGo;
        ShowSelected(0);
    }

    // Кнопка с надписью (гараж, экран гибели).
    Image TextButton(RectTransform parent, string objectName, string label, Color color, Vector2 position, Vector2 size, float fontSize, UnityEngine.Events.UnityAction onClick, out TMP_Text text)
    {
        Image image = Img(objectName, parent, RoundedSprite(), Color.white);
        image.raycastTarget = true;
        Place(image.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = color;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.35f);
        colors.selectedColor = color;
        colors.pressedColor = Color.Lerp(color, Color.black, 0.25f);
        colors.disabledColor = new Color(0.35f, 0.35f, 0.38f, 0.6f);
        button.colors = colors;
        button.onClick.AddListener(() => { onClick(); EventSystem.current?.SetSelectedGameObject(null); });
        text = Txt("Label", image.rectTransform, label, fontSize, new Color(0.08f, 0.08f, 0.1f), TextAlignmentOptions.Center);
        Stretch(text.rectTransform, 6f);
        text.fontStyle = FontStyles.Bold;
        text.characterSpacing = 3f;
        return image;
    }

    // Доступность выбранной в слайдере машины: подпись, замок, кнопки "В БОЙ" и рекламы.
    void UpdateSelectionStatus()
    {
        nextStatusUpdate = Time.unscaledTime + 0.2f;
        if(selectionCars.Count == 0 || selectionStatus == null) return;
        string car = selectionCars[selectionIndex].name;
        Garage.Status status = Garage.StatusOf(car);
        bool usable = status == Garage.Status.Free || status == Garage.Status.Available;

        switch(status){
            case Garage.Status.Free:
                selectionStatus.text = Loc.T("status.free");
                selectionStatus.color = new Color(0.4f, 0.95f, 0.5f);
                break;
            case Garage.Status.Available:
                selectionStatus.text = Loc.F("status.available", Garage.FormatTime(Garage.RentLeft(car)));
                selectionStatus.color = new Color(0.4f, 0.95f, 0.5f);
                break;
            case Garage.Status.Cooldown:
                selectionStatus.text = Loc.F("status.cooldown", Garage.FormatTime(Garage.CooldownLeft(car)));
                selectionStatus.color = AccentColor;
                break;
            default:
                selectionStatus.text = Loc.T("status.locked");
                selectionStatus.color = new Color(1f, 0.4f, 0.3f);
                break;
        }

        selectionLock.SetActive(!usable);
        selectionView.color = usable ? Color.white : new Color(0.35f, 0.35f, 0.38f);
        goImage.GetComponent<Button>().interactable = usable;
        goLabel.text = Loc.T(usable ? (garageMode ? "select.choose" : "select.go") : "select.locked");

        bool canWatch = status == Garage.Status.Cooldown;
        adButton.gameObject.SetActive(canWatch);
        adButton.GetComponent<Button>().interactable = CrazyGamesBridge.RewardedAvailable && !CrazyGamesBridge.AdInProgress;
        selectionAdNote.gameObject.SetActive(canWatch);
        if(canWatch && selectionAdNote.text == "") selectionAdNote.text = Loc.T(CrazyGamesBridge.RewardedAvailable ? "ad.note" : "ad.unavailable");

        for(int i = 0; i < selectionDots.Count; i++){
            bool dotUsable = Garage.IsUsable(selectionCars[i].name);
            Color c = i == selectionIndex ? AccentColor : new Color(1f, 1f, 1f, dotUsable ? 0.45f : 0.12f);
            selectionDots[i].color = c;
        }
    }

    void WatchAdForSelected()
    {
        if(selectionCars.Count == 0) return;
        string car = selectionCars[selectionIndex].name;
        CrazyGamesBridge.ShowRewarded(
            () => {
                Garage.UnlockByAd(car);
                if(selectionAdNote != null) selectionAdNote.text = "";
                selectionPulse = 1f;
                ShowToast(Loc.F("ad.unlocked", Loc.CarName(car).ToUpper()), new Color(0.4f, 0.95f, 0.5f));
            },
            () => {
                if(selectionAdNote != null) selectionAdNote.text = Loc.T("ad.failed");
            });
    }

    void ArrowButton(string objectName, RectTransform parent, int direction, Vector2 position)
    {
        Image bg = Img(objectName, parent, CircleSprite(), Color.white);
        bg.raycastTarget = true;
        Place(bg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, new Vector2(84f, 84f));
        Button btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        ColorBlock colors = btn.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0.08f);
        colors.highlightedColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.5f);
        colors.selectedColor = colors.normalColor;
        colors.pressedColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.9f);
        btn.colors = colors;
        // Снимаем выделение: иначе Enter/Space сначала "нажали" бы выделенную стрелку
        // (EventSystem Submit) и выбор уехал бы на соседнюю машину.
        btn.onClick.AddListener(() => { ShowSelected(direction); EventSystem.current?.SetSelectedGameObject(null); });

        Image arrow = Img("Arrow", bg.rectTransform, TriangleSprite(), Color.white);
        Place(arrow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(direction * 3f, 0f), new Vector2(30f, 34f));
        arrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, direction > 0 ? -90f : 90f);
    }

    StatBar StatRow(RectTransform parent, string label, Color color, float y, float max)
    {
        RectTransform row = NewRect("Stat " + label, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(620f, 26f));
        TMP_Text name = Txt("Label", row, label, 16, DimTextColor, TextAlignmentOptions.Left);
        Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(150f, 26f));
        name.characterSpacing = 4f;

        RectTransform barBg = Img("Bar", row, RoundedSprite(), new Color(1f, 1f, 1f, 0.08f)).rectTransform;
        Place(barBg, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(160f, 0f), new Vector2(380f, 12f));
        RectTransform fill = Img("Fill", barBg, RoundedSprite(), color).rectTransform;
        Stretch(fill);
        fill.anchorMax = new Vector2(0f, 1f);

        TMP_Text value = Txt("Value", row, "", 24, Color.white, TextAlignmentOptions.Right, numberFontAsset);
        Place(value.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(70f, 30f));
        return new StatBar{ fill = fill, value = value, max = max };
    }

    // direction: -1/+1 - пролистать, 0 - показать текущую без анимации.
    void ShowSelected(int direction)
    {
        if(selectionCars.Count == 0) return;
        selectionIndex = (selectionIndex + direction + selectionCars.Count) % selectionCars.Count;
        PrometeoCarController car = selectionCars[selectionIndex];
        previewStage.Show(car, direction);

        selectionName.text = Loc.CarName(car.name).ToUpper();
        selectionCounter.text = (selectionIndex + 1) + " / " + selectionCars.Count;
        CarAbility ability = car.GetComponent<CarAbility>();
        selectionSpecial.text = car.GetComponent<KamikazeCar>() != null ? Loc.T("special.kamikaze")
            : car.GetComponent<SpikedRear>() != null ? Loc.T("special.spiked")
            : UnlimitedJumps(car) ? Loc.T("special.jumps")
            : car.name == CarBalance.FrigateCar ? Loc.F("special.frigate", touchMode ? Loc.T("slot.left") : "Q", touchMode ? Loc.T("slot.right") : "E")
            : car.name == CarBalance.ScoutCar ? Loc.F("special.scout", (CarBalance.ScoutRadarRange / radarRange).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))
            : car.name == "Bronevik" ? Loc.T("special.armored")
            : car.GetComponent<JammerAura>() != null ? Loc.F("special.jammer", Mathf.RoundToInt(car.GetComponent<JammerAura>().radius))
            : car.GetComponent<ToxicAura>() != null ? Loc.T("special.toxic")
            : car.name == "CadillacCar" ? Loc.F("special.hearse", Mathf.RoundToInt(CarBalance.CoffinDamage))
            : car.name == "LadaCar" ? Loc.F("special.lada", CarBalance.LadaExtraAmmo)
            : ability != null ? Loc.F("special.ability", touchMode ? Loc.T("key.special_touch") : KeyName(ability.activateKey), ability.Description)
                + (car.name == "Magnetron" ? Loc.T("special.no_mines") : "")
            : "";

        CarHealth health = car.GetComponent<CarHealth>();
        Rigidbody rb = car.GetComponent<Rigidbody>();
        healthStat.value.text = health != null ? Mathf.RoundToInt(health.maxHealth).ToString() : "-";
        speedStat.value.text = car.GetMaxSpeed().ToString();
        massStat.value.text = rb != null ? Mathf.RoundToInt(rb.mass).ToString() : "-";
        healthStat.shown = health != null ? health.maxHealth / healthStat.max : 0f;
        speedStat.shown = car.GetMaxSpeed() / speedStat.max;
        massStat.shown = rb != null ? rb.mass / massStat.max : 0f;

        for(int i = 0; i < selectionDots.Count; i++){
            selectionDots[i].rectTransform.sizeDelta = Vector2.one * (i == selectionIndex ? 14f : 10f);
        }
        if(selectionAdNote != null) selectionAdNote.text = "";
        UpdateSelectionStatus();
        selectionPulse = 1f;
    }

    static bool UnlimitedJumps(PrometeoCarController car)
    {
        CarJumpBooster jump = car.GetComponent<CarJumpBooster>();
        return jump != null && jump.unlimited;
    }

    void ConfirmSelection()
    {
        if(selectionCars.Count == 0) return;
        string car = selectionCars[selectionIndex].name;
        if(!Garage.IsUsable(car)) return;
        Garage.Selected = car;

        if(garageMode){
            respawnCar = car;
            CloseSelectionScreen();
            return;
        }
        PrometeoCarController live = PrometeoCarController.AllCars.Find(c => c != null && c.name == car);
        if(ArenaRound.Instance != null && live != null) ArenaRound.Instance.SelectPlayer(live);
    }

    void UpdateSelection()
    {
        if(IsPortrait != selectionPortrait){
            RebuildSelectionScreen();
            return;
        }
        if(garageMode && Input.GetKeyDown(KeyCode.Escape)){
            CloseSelectionScreen();
            return;
        }
        if(Time.unscaledTime >= nextStatusUpdate) UpdateSelectionStatus();
        if(Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) ShowSelected(+1);
        if(Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) ShowSelected(-1);
        if(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)){
            ConfirmSelection();
            return;
        }

        FitSelectionContent();
        float dt = Time.unscaledDeltaTime;
        float k = 1f - Mathf.Exp(-dt * 10f);
        AnimateStat(healthStat);
        AnimateStat(speedStat);
        AnimateStat(massStat);
        void AnimateStat(StatBar bar){
            float x = Mathf.Lerp(bar.fill.anchorMax.x, Mathf.Clamp01(bar.shown), k);
            bar.fill.anchorMax = new Vector2(x, 1f);
        }
        selectionPulse = Mathf.MoveTowards(selectionPulse, 0f, dt * 4f);
        selectionNameRoot.localScale = Vector3.one * (1f + 0.08f * selectionPulse);
    }

    // ------------------------------------------------------------------ звук (mute)
    // Кнопка в правом верхнем углу (рядом с радаром) на своём canvas - видна и на экране выбора.
    // Выключает весь звук (AudioListener.volume), состояние запоминается между запусками. M - то же.

    const string MutedPref = "ArenaMuted";
    Image muteIcon;
    CanvasScaler muteScaler;
    static Sprite soundOnSprite, soundOffSprite;

    static bool Muted => PlayerPrefs.GetInt(MutedPref, 0) == 1;

    // ------------------------------------------------------------------ заставка
    // После загрузки WebGL ждём SDK с такой же полосой на тёмном фоне.

    GameObject loadingCover;
    RectTransform loadingBar;

    void BuildLoadingCover()
    {
        var go = new GameObject("Loading Cover", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)go.transform;

        Stretch(Img("Background", root, StudioBackdrop(), Color.white).rectTransform);
        Vector2 center = Vector2.one * 0.5f;
        var track = Img("Track", root, null, new Color(1f, 1f, 1f, 0.14f));
        Place(track.rectTransform, center, center, Vector2.zero, new Vector2(640f, 12f));
        loadingBar = Img("Progress", track.transform, null, AccentColor).rectTransform;
        Place(loadingBar, center, center, Vector2.zero, new Vector2(200f, 12f));
        loadingCover = go;
    }

    void CloseLoadingCover()
    {
        if(loadingCover != null) Destroy(loadingCover);
        loadingCover = null;
        loadingBar = null;
    }

    void BuildMuteButton()
    {
        var go = new GameObject("Sound Toggle", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        muteScaler = go.AddComponent<CanvasScaler>();
        muteScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        muteScaler.referenceResolution = new Vector2(1920f, 1080f);
        go.AddComponent<GraphicRaycaster>();

        Image bg = Img("Button", (RectTransform)go.transform, CircleSprite(), PanelColor);
        bg.raycastTarget = true;
        Place(bg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-290f, -30f), new Vector2(72f, 72f));
        muteButton = bg.rectTransform;
        Button btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(() => { ToggleMute(); EventSystem.current?.SetSelectedGameObject(null); });

        muteIcon = Img("Icon", bg.rectTransform, null, Color.white);
        Stretch(muteIcon.rectTransform, 14f);
        ApplyMute();
    }

    void ToggleMute()
    {
        PlayerPrefs.SetInt(MutedPref, Muted ? 0 : 1);
        PlayerPrefs.Save();
        ApplyMute();
    }

    // Звук выключен кнопкой игры или настройкой игрока на CrazyGames.
    void ApplyMute()
    {
        bool muted = Muted || CrazyGamesBridge.PlatformMuted;
        AudioListener.volume = muted ? 0f : 1f;
        if(muteIcon != null){
            muteIcon.sprite = SpeakerSprite(!muted);
            muteIcon.color = muted ? new Color(1f, 0.4f, 0.3f) : Color.white;
        }
    }

    // Динамик: корпус + раструб, справа - две волны (звук есть) или крестик (звука нет).
    static Sprite SpeakerSprite(bool on)
    {
        if(on && soundOnSprite != null) return soundOnSprite;
        if(!on && soundOffSprite != null) return soundOffSprite;
        const int size = 64;
        Sprite sprite = MakeSprite(size, (x, y) => {
            float a = 0f;
            if(x >= 8f && x <= 19f && Mathf.Abs(y - 32f) <= 8f) a = 1f;                              // корпус
            if(x >= 19f && x <= 32f && Mathf.Abs(y - 32f) <= 8f + (x - 19f) * 1.15f) a = 1f;         // раструб
            if(on){
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(30f, 32f));
                bool rightSide = x > 36f;
                if(rightSide && (Mathf.Abs(d - 13f) < 2.4f || Mathf.Abs(d - 22f) < 2.4f) && Mathf.Abs(y - 32f) < d * 0.8f) a = 1f;
            }else{
                // крестик
                float u = x - 48f, v = y - 32f;
                if(Mathf.Abs(u) < 10f && Mathf.Abs(v) < 10f && (Mathf.Abs(u - v) < 3.2f || Mathf.Abs(u + v) < 3.2f)) a = 1f;
            }
            return a;
        }, Vector4.zero);
        if(on) soundOnSprite = sprite; else soundOffSprite = sprite;
        return sprite;
    }

    // ------------------------------------------------------------------ мобильное управление
    // На телефоне/планшете (или с forceTouchControls в редакторе): слева - джойстик направления,
    // справа - кнопки оружия под большой палец: слоты оружия переезжают из нижней панели к правому
    // краю (со своими счётчиками), пулемёт - большая кнопка огня, выше - задний ход и ручник. Прочность переезжает наверх под таймер, спидометр - под радар, подсказки клавиш скрываются.

    // Экранные кнопки - только на телефоне и планшете. На CrazyGames тип устройства берём у площадки
    // (CrazyGamesBridge.IsMobileDevice), а не по наличию сенсорного экрана: у многих ноутбуков он
    // тоже есть, и им кнопки не нужны.
    void DetectTouchMode()
    {
        bool touch = forceTouchControls || CrazyGamesBridge.IsMobileDevice;
        if(touch && !touchMode) SetupMobileScreen();
        touchMode = touch;
    }

    // Телефон можно держать как угодно: HUD, кнопки и экраны перестраиваются при повороте (ApplyLayout).
    void SetupMobileScreen()
    {
        Screen.autorotateToPortrait = true;
        Screen.autorotateToPortraitUpsideDown = true;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.AutoRotation;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        // В браузере частотой кадров управляет сам браузер - targetFrameRate там только мешает
        // (рекомендация CrazyGames). В нативной мобильной сборке - 60.
        if(Application.platform != RuntimePlatform.WebGLPlayer) Application.targetFrameRate = 60;
    }

    // ------------------------------------------------------------------ раскладка под экран
    // Три раскладки HUD: ПК (как было), телефон горизонтально и вертикально (портрет). Canvas в
    // портрете считается от эталона 1080x1920 - элементы того же физического размера, что и в
    // горизонтальной ориентации. Раскладка переключается на лету при повороте телефона или
    // изменении размера окна (UpdateScreenLayout в Update).

    bool IsPortrait => Screen.height > Screen.width;
    bool layoutPortrait, layoutApplied;
    RectTransform muteButton, deathContent;

    void UpdateScreenLayout()
    {
        bool portrait = IsPortrait;
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        Vector2 reference = portrait ? new Vector2(1080f, 1920f) : new Vector2(1920f, 1080f);
        // Окно шире эталона - масштаб по высоте, уже - по ширине: ничего не уезжает за край и
        // панели по углам не наезжают друг на друга.
        float match = aspect >= reference.x / reference.y ? 1f : 0f;
        hudScaler.referenceResolution = muteScaler.referenceResolution = reference;
        hudScaler.matchWidthOrHeight = muteScaler.matchWidthOrHeight = match;
        if(!layoutApplied || portrait != layoutPortrait || Screen.safeArea != lastSafeArea){
            layoutPortrait = portrait;
            layoutApplied = true;
            lastSafeArea = Screen.safeArea;
            ApplyLayout();
        }
    }

    // Отступы безопасной зоны экрана (вырез камеры, скруглённые углы, полоска жестов) в единицах
    // canvas: в приложении CrazyGames игра идёт на весь экран телефона. Элементы у края сдвигаются
    // внутрь на отступ своей стороны.
    Vector4 safeInsets;   // слева, справа, снизу, сверху
    Rect lastSafeArea;

    void UpdateSafeInsets()
    {
        Rect safe = Screen.safeArea;
        Vector2 canvasSize = canvasRect.rect.size;
        if(Screen.width <= 0 || Screen.height <= 0 || canvasSize.x <= 0f) return;
        float kx = canvasSize.x / Screen.width, ky = canvasSize.y / Screen.height;
        safeInsets = new Vector4(safe.xMin * kx, (Screen.width - safe.xMax) * kx, safe.yMin * ky, (Screen.height - safe.yMax) * ky);
    }

    void Put(RectTransform rect, Vector2 anchor, Vector2 position, float scale = 1f)
    {
        if(rect == null) return;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        if(anchor.x == 0f) position.x += safeInsets.x;
        if(anchor.x == 1f) position.x -= safeInsets.y;
        if(anchor.y == 0f) position.y += safeInsets.z;
        if(anchor.y == 1f) position.y -= safeInsets.w;
        rect.anchoredPosition = position;
        rect.localScale = Vector3.one * scale;
    }

    void Put(TMP_Text text, Vector2 anchor, Vector2 position, float scale = 1f)
    {
        if(text != null) Put(text.rectTransform, anchor, position, scale);
    }

    void ApplyLayout()
    {
        if(canvasRect == null) return;
        UpdateSafeInsets();
        bool portrait = layoutPortrait;
        Vector2 top = new Vector2(0.5f, 1f), bottom = new Vector2(0.5f, 0f), center = new Vector2(0.5f, 0.5f);
        Vector2 topLeft = new Vector2(0f, 1f), topRight = new Vector2(1f, 1f);
        var health = canvasRect.Find("Health Panel") as RectTransform;
        var speedo = canvasRect.Find("Speedometer") as RectTransform;
        var timer = canvasRect.Find("Timer") as RectTransform;
        Transform hint = canvasRect.Find("Controls Hint");
        if(hint != null && leaderboardScreen == null) hint.gameObject.SetActive(!touchMode && !portrait && training == null);
        RectTransform trophy = trophyBanner != null ? (RectTransform)trophyBanner.transform : null;

        if(portrait){
            // Верх: таблица слева, таймер, звук и радар справа; ниже - прочность и спидометр.
            // Низ: кнопки управления, над ними оружие.
            Put(scoreboard, topLeft, new Vector2(16f, -16f), 0.68f);
            Put(timer, top, new Vector2(0f, -16f), 0.8f);
            Put(radarRoot, topRight, new Vector2(-16f, -16f), 0.72f);
            Put(muteButton, topRight, new Vector2(-200f, -20f));
            Put(pauseButton, topRight, new Vector2(-200f, -104f));
            Put(health, top, new Vector2(0f, -116f), 0.7f);
            Put(speedo, topRight, new Vector2(-16f, -200f), 0.55f);
            Put(rentText, top, new Vector2(0f, -196f));
            Put(toastRoot, top, new Vector2(0f, -236f));
            Put(trophy, center, new Vector2(0f, 330f), 0.9f);
            Put(afkText, center, new Vector2(0f, 260f));
            if(!touchMode) Put(weaponsBar, bottom, new Vector2(0f, 20f), 0.8f);
            Put(jammedText, bottom, new Vector2(0f, touchMode ? 600f : 115f));
        }else{
            Put(scoreboard, topLeft, new Vector2(30f, -30f), touchMode ? 0.8f : 1f);
            Put(timer, top, new Vector2(0f, -24f));
            Put(radarRoot, topRight, new Vector2(-30f, -30f));
            Put(muteButton, topRight, new Vector2(-290f, -30f));
            Put(pauseButton, topRight, new Vector2(-376f, -30f));
            if(touchMode){
                Put(health, top, new Vector2(0f, -110f), 0.75f);
                Put(speedo, topRight, new Vector2(-60f, -290f), 0.6f);
                Put(rentText, top, new Vector2(0f, -196f));
                Put(toastRoot, top, new Vector2(0f, -236f));
            }else{
                Put(health, Vector2.zero, new Vector2(30f, 30f));
                Put(speedo, new Vector2(1f, 0f), new Vector2(-30f, 30f));
                Put(rentText, top, new Vector2(0f, -126f));
                Put(toastRoot, top, new Vector2(0f, -160f));
            }
            Put(trophy, center, new Vector2(0f, 190f));
            Put(afkText, center, new Vector2(0f, 200f));
            if(!touchMode) Put(weaponsBar, bottom, new Vector2(0f, 30f));
            Put(jammedText, bottom, new Vector2(0f, touchMode ? 640f : 144f));
        }

        if(training != null){
            Put(trainingSkip.rectTransform, topLeft, new Vector2(24f, -26f));
            Put(trainingCard, top, new Vector2(0f, portrait ? -122f : -24f));
            Put(muteButton, topRight, new Vector2(-24f, -24f));
            Put(pauseButton, topRight, new Vector2(-110f, -24f));
            if(!touchMode) weaponsBar.sizeDelta = new Vector2(4 * 150f + 3 * 14f, 104f);
        }

        // Экран гибели: в узком экране - помельче, чтобы кнопки и надписи влезли по ширине.
        if(deathContent != null) deathContent.localScale = Vector3.one * (portrait ? 0.82f : 1f);

        // Сенсорное управление: джойстик слева, задний ход и ручник - у края справа над оружием.
        if(touchRoot != null){
            Vector2 right = new Vector2(1f, 0f);
            float s = portrait ? 0.9f : 1f;
            RectTransform zone = touchRoot.Find("Stick") as RectTransform;
            zone.anchorMin = Vector2.zero;
            zone.anchorMax = portrait ? new Vector2(0.55f, 0.5f) : new Vector2(0.45f, 0.72f);
            zone.pivot = Vector2.zero;
            zone.offsetMin = new Vector2(safeInsets.x, safeInsets.z);
            zone.offsetMax = Vector2.zero;
            touchStick.SetRest(portrait ? new Vector2(220f, 260f) : new Vector2(250f, 230f));
            Put(touchRoot.Find("Handbrake") as RectTransform, right, portrait ? new Vector2(-24f, 600f) : new Vector2(-40f, 560f), s);
            Put(touchRoot.Find("Brake") as RectTransform, right, portrait ? new Vector2(-218f, 600f) : new Vector2(-240f, 560f), s);
            LayoutTouchWeapons(portrait);
        }
    }

    // Кнопки оружия на телефоне - гроздью над педалями: огонь (пулемёт) - крупно над газом, нитро -
    // над ручником, прыжок и мины - выше, способность - слева от нитро. Панель оружия растянута на
    // весь экран, слоты прижаты к правому нижнему углу.
    void LayoutTouchWeapons(bool portrait)
    {
        if(weaponsBar == null) return;
        weaponsBar.anchorMin = Vector2.zero;
        weaponsBar.anchorMax = Vector2.one;
        weaponsBar.offsetMin = weaponsBar.offsetMax = Vector2.zero;
        weaponsBar.localScale = Vector3.one;
        if(rightBroadsideSlot != null){
            // Фрегат: правый борт - на месте огня, левый - левее.
            PutSlot(rightBroadsideSlot, portrait ? new Vector2(-24f, 290f) : new Vector2(-40f, 330f), portrait ? 1.25f : 1.4f);
            PutSlot(gunsSlot, portrait ? new Vector2(-238f, 300f) : new Vector2(-280f, 350f), portrait ? 1.1f : 1.2f);
            return;
        }
        // Огонь - самая крупная кнопка под большим пальцем, остальное дугой вокруг неё.
        float small = portrait ? 1.05f : 1.15f;
        PutSlot(gunsSlot, portrait ? new Vector2(-24f, 40f) : new Vector2(-40f, 40f), portrait ? 1.5f : 1.7f);
        PutSlot(nitroSlot, portrait ? new Vector2(-270f, 40f) : new Vector2(-330f, 40f), small);
        PutSlot(jumpSlot, portrait ? new Vector2(-24f, 220f) : new Vector2(-40f, 240f), small);
        PutSlot(minesSlot, portrait ? new Vector2(-200f, 220f) : new Vector2(-235f, 240f), small);
        PutSlot(abilitySlot, portrait ? new Vector2(-270f, 400f) : new Vector2(-430f, 240f), small);
    }

    void PutSlot(WeaponSlot slot, Vector2 position, float scale)
    {
        if(slot == null) return;
        slot.baseScale = scale;
        Put(slot.root, new Vector2(1f, 0f), position, scale);
    }

    void BuildTouchControls()
    {
        RectTransform root = NewRect("Touch Controls", canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        Stretch(root);
        touchRoot = root;
        root.SetSiblingIndex(1); // под панелями HUD, над метками врагов

        BuildJoystick(root);

        // Задний ход (выбраться из тупика) и ручник (занос).
        HoldButton(root, "Brake", new Vector2(1f, 0f), new Vector2(-240f, 560f), new Vector2(170f, 120f), 180f, Loc.T("touch.brake"), v => TouchControls.Reverse = v);
        HoldButton(root, "Handbrake", new Vector2(1f, 0f), new Vector2(-40f, 560f), new Vector2(170f, 120f), float.NaN, Loc.T("touch.handbrake"), v => TouchControls.Handbrake = v);

        // Слоты оружия - кнопки (раскладка - LayoutTouchWeapons). Пулемёт - кнопка "ОГОНЬ".
        if(rightBroadsideSlot == null && gunsSlot != null){
            var gunTitle = gunsSlot.root.Find("Title")?.GetComponent<TMP_Text>();
            if(gunTitle != null) gunTitle.text = Loc.T("touch.fire");
        }
        MakeTap(nitroSlot, () => TouchControls.Press(TouchControls.Tap.Nitro));
        MakeTap(minesSlot, () => TouchControls.Press(TouchControls.Tap.Mines));
        MakeTap(jumpSlot, () => TouchControls.Press(TouchControls.Tap.Jump));
        MakeTap(abilitySlot, () => TouchControls.Press(TouchControls.Tap.Special));
        if(rightBroadsideSlot != null){
            MakeHold(gunsSlot, v => TouchControls.FireLeft = v);
            MakeHold(rightBroadsideSlot, v => TouchControls.FireRight = v);
        }else{
            MakeHold(gunsSlot, v => TouchControls.Fire = v);
        }
    }

    TouchJoystick touchStick;

    // Невидимая зона на левой части экрана ловит касание, кольцо с ручкой показывает направление.
    void BuildJoystick(RectTransform root)
    {
        Image zone = Img("Stick", root, null, new Color(0f, 0f, 0f, 0f));
        zone.raycastTarget = true;
        Vector2 corner = Vector2.zero, center = Vector2.one * 0.5f;
        Image ring = Img("Base", zone.rectTransform, CircleSprite(), new Color(1f, 1f, 1f, 0.1f));
        Place(ring.rectTransform, corner, corner, new Vector2(250f, 230f), new Vector2(280f, 280f));
        ring.rectTransform.pivot = center;
        Image edge = Img("Edge", ring.rectTransform, RingSprite(), new Color(1f, 1f, 1f, 0.35f));
        Stretch(edge.rectTransform);
        Image knob = Img("Knob", ring.rectTransform, CircleSprite(), new Color(1f, 1f, 1f, 0.55f));
        Place(knob.rectTransform, center, center, Vector2.zero, new Vector2(130f, 130f));
        touchStick = zone.gameObject.AddComponent<TouchJoystick>();
        touchStick.zone = zone.rectTransform;
        touchStick.baseRing = ring.rectTransform;
        touchStick.knob = knob.rectTransform;
        touchStick.radius = 115f;
        touchStick.onHeld = v => {
            knob.color = v ? new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.85f) : new Color(1f, 1f, 1f, 0.55f);
            ring.color = new Color(1f, 1f, 1f, v ? 0.16f : 0.1f);
        };
        foreach(Image image in new[]{ ring, edge, knob }) image.raycastTarget = false;
    }

    static void MakeHold(WeaponSlot slot, System.Action<bool> onChanged)
    {
        if(slot == null) return;
        PrepareTouchSlot(slot);
        var button = slot.root.gameObject.AddComponent<TouchHoldButton>();
        button.onChanged = onChanged;
        button.keepScale = true;
        slot.pressed = () => button.Held;
    }

    static void MakeTap(WeaponSlot slot, System.Action action)
    {
        if(slot == null) return;
        PrepareTouchSlot(slot);
        var button = slot.root.gameObject.AddComponent<TouchTapButton>();
        button.onTap = action;
        slot.pressed = () => button.Down;
    }

    // Слот как кнопка: ловит касания, значок клавиши клавиатуры не нужен.
    static void PrepareTouchSlot(WeaponSlot slot)
    {
        slot.root.GetComponent<Image>().raycastTarget = true;
        Transform key = slot.root.Find("Key");
        if(key != null) key.gameObject.SetActive(false);
    }

    // arrowAngle: угол стрелки (0 - вверх), NaN - без стрелки; label - подпись.
    void HoldButton(RectTransform parent, string objectName, Vector2 anchor, Vector2 position, Vector2 size, float arrowAngle, string label, System.Action<bool> onChanged, Color? tint = null)
    {
        Image bg = Img(objectName, parent, RoundedSprite(), new Color(1f, 1f, 1f, 0.13f));
        bg.raycastTarget = true;
        Place(bg.rectTransform, anchor, anchor, position, size);
        bg.gameObject.AddComponent<TouchHoldButton>().onChanged = v => {
            bg.color = v ? new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.45f) : new Color(1f, 1f, 1f, 0.13f);
            onChanged(v);
        };

        Color iconColor = tint ?? Color.white;
        if(!float.IsNaN(arrowAngle)){
            Image arrow = Img("Arrow", bg.rectTransform, TriangleSprite(), new Color(iconColor.r, iconColor.g, iconColor.b, 0.85f));
            Place(arrow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, label != null ? 14f : 0f), new Vector2(64f, 70f));
            arrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, arrowAngle);
        }
        if(label != null){
            TMP_Text text = Txt("Label", bg.rectTransform, label, 22, iconColor, TextAlignmentOptions.Center);
            Place(text.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, float.IsNaN(arrowAngle) ? size.y * 0.5f - 16f : 14f), new Vector2(size.x, 32f));
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = 3f;
        }
    }

    void BuildCanvas()
    {
        var canvasGo = new GameObject("ArenaHUD Canvas", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        hudScaler = scaler;
        canvasGo.AddComponent<GraphicRaycaster>();
        canvasRect = (RectTransform)canvasGo.transform;

        if(vignette == null){
            vignette = MakeSprite(128, (x, y) => {
                float edge = Mathf.Max(Mathf.Abs(x - 64f), Mathf.Abs(y - 64f)) / 64f;
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 1f, edge));
            }, Vector4.zero);
        }
        damageFlash = Img("Damage", canvasRect, vignette, Color.clear);
        Stretch(damageFlash.rectTransform);
        damageFlash.enabled = false;

        // Метки над врагами - самым нижним слоем, чтобы не перекрывать панели.
        markersRoot = NewRect("Enemy Markers", canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        BuildHealthPanel();
        BuildSpeedometer();
        BuildRadar();

        toastRoot = NewRect("Toasts", canvasRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(700f, 300f));

        TMP_Text hint = Txt("Controls Hint", canvasRect, Loc.T("hud.controls_hint"), 15, DimTextColor, TextAlignmentOptions.Center);
        Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 148f), new Vector2(700f, 24f));
        hint.characterSpacing = 4f;
    }

    void BuildHealthPanel()
    {
        RectTransform panel = Panel("Health Panel", canvasRect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 30f), new Vector2(430f, 104f));

        TMP_Text label = Txt("Label", panel, Loc.T("stat.durability"), 17, DimTextColor, TextAlignmentOptions.TopLeft);
        Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -14f), new Vector2(200f, 24f));
        label.characterSpacing = 6f;

        healthValue = Txt("Value", panel, "100", 48, Color.white, TextAlignmentOptions.TopRight, numberFontAsset);
        Place(healthValue.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -2f), new Vector2(160f, 56f));

        RectTransform barBg = Img("Bar Background", panel, RoundedSprite(), new Color(1f, 1f, 1f, 0.08f)).rectTransform;
        barBg.anchorMin = new Vector2(0f, 0f);
        barBg.anchorMax = new Vector2(1f, 0f);
        barBg.pivot = new Vector2(0.5f, 0f);
        barBg.offsetMin = new Vector2(22f, 20f);
        barBg.offsetMax = new Vector2(-22f, 44f);

        healthTrail = Img("Trail", barBg, RoundedSprite(), new Color(1f, 1f, 1f, 0.55f)).rectTransform;
        Stretch(healthTrail);
        Image fill = Img("Fill", barBg, RoundedSprite(), Color.green);
        healthFill = fill.rectTransform;
        healthFillImage = fill;
        Stretch(healthFill);
    }

    void BuildSpeedometer()
    {
        RectTransform root = NewRect("Speedometer", canvasRect, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 30f), new Vector2(230f, 230f));
        Image bg = Img("Background", root, CircleSprite(), PanelColor);
        Stretch(bg.rectTransform);

        Image track = Img("Track", root, RingSprite(), new Color(1f, 1f, 1f, 0.1f));
        Stretch(track.rectTransform, 14f);
        SetupGaugeArc(track, 0.75f);

        speedArc = Img("Arc", root, RingSprite(), AccentColor);
        Stretch(speedArc.rectTransform, 14f);
        SetupGaugeArc(speedArc, 0f);

        speedValue = Txt("Value", root, "0", 86, Color.white, TextAlignmentOptions.Center, numberFontAsset);
        Place(speedValue.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 8f), new Vector2(200f, 100f));

        TMP_Text units = Txt("Units", root, Loc.T("hud.kmh"), 16, DimTextColor, TextAlignmentOptions.Center);
        Place(units.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -44f), new Vector2(120f, 24f));
        units.characterSpacing = 6f;
    }

    // Дуга 270 градусов с разрывом внизу: заливка начинается снизу-слева и идёт по часовой.
    static void SetupGaugeArc(Image image, float amount)
    {
        image.type = UnityEngine.UI.Image.Type.Filled;
        image.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
        image.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Bottom;
        image.fillClockwise = true;
        image.fillAmount = amount;
        image.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
    }

    void BuildRadar()
    {
        radarRoot = NewRect("Radar", canvasRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(240f, 240f));
        Stretch(Img("Background", radarRoot, CircleSprite(), PanelColor).rectTransform);
        Stretch(Img("Outer Ring", radarRoot, RingSprite(), new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.45f)).rectTransform, 4f);
        Stretch(Img("Inner Ring", radarRoot, RingSprite(), new Color(1f, 1f, 1f, 0.08f)).rectTransform, 62f);

        Image cross = Img("Cross H", radarRoot, null, new Color(1f, 1f, 1f, 0.06f));
        Place(cross.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 2f));
        cross = Img("Cross V", radarRoot, null, new Color(1f, 1f, 1f, 0.06f));
        Place(cross.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 200f));

        radarPlayer = Img("Player", radarRoot, TriangleSprite(), Color.white).rectTransform;
        Place(radarPlayer, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 20f));

        radarLabel = Txt("Label", radarRoot, Loc.T("hud.radar"), 13, DimTextColor, TextAlignmentOptions.Center);
        Place(radarLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(160f, 20f));
        radarLabel.characterSpacing = 6f;
    }

    void SetScoutRadar(bool scout)
    {
        playerIsScout = scout;
        if(radarLabel != null) radarLabel.text = Loc.T(scout ? "hud.radar_scout" : "hud.radar");
        if(!scout) foreach(RectTransform blip in pickupBlips) blip.gameObject.SetActive(false);
    }

    // Точка бонуса на радаре: тёмная обводка и цветная середина. Лежит под стрелками врагов.
    void AddPickupBlip()
    {
        Image outline = Img("Pickup Blip", radarRoot, CircleSprite(), new Color(0f, 0f, 0f, 0.75f));
        RectTransform blip = outline.rectTransform;
        Place(blip, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15f, 15f));
        blip.SetSiblingIndex(radarPlayer.GetSiblingIndex());
        Image fill = Img("Fill", blip, CircleSprite(), Color.white);
        Place(fill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
        pickupBlips.Add(blip);
        pickupBlipColors.Add(fill);
    }

    // Бонусы в пределах дальности радара - на своих местах (центр - машина игрока, масштаб
    // линейный), дальние не показываются. Точки слегка пульсируют, чтобы их было видно на ходу.
    void UpdatePickupBlips(Vector3 playerPos, Vector3 screenUp, Vector3 screenRight)
    {
        if(!playerIsScout) return;
        bool alive = playerCar != null && !(playerHealth != null && playerHealth.isDead);
        float range = RadarRange;
        int used = 0;
        if(alive){
            foreach(ArenaPickup pickup in ArenaPickup.Available){
                if(pickup == null || !pickup.IsAvailable) continue;
                Vector3 toPickup = pickup.transform.position - playerPos;
                toPickup.y = 0f;
                float distance = toPickup.magnitude;
                if(distance > range) continue;

                if(used == pickupBlips.Count) AddPickupBlip();
                RectTransform blip = pickupBlips[used];
                blip.gameObject.SetActive(true);
                Vector2 pos = new Vector2(Vector3.Dot(toPickup, screenRight), Vector3.Dot(toPickup, screenUp)) / range * 104f;
                blip.anchoredPosition = pos;
                blip.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.time * 5f + used));
                pickupBlipColors[used].color = ArenaPickup.ColorOf(pickup.type);
                used++;
            }
        }
        for(int i = used; i < pickupBlips.Count; i++) pickupBlips[i].gameObject.SetActive(false);
    }

    void BuildRadarArrows()
    {
        foreach(EnemyEntry e in enemies){
            e.radarImage = Img("Enemy Arrow", radarRoot, TriangleSprite(), e.color);
            e.radarArrow = e.radarImage.rectTransform;
            Place(e.radarArrow, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 22f));

            Image marker = Img("Marker " + e.car.name, markersRoot, TriangleSprite(), e.color);
            e.marker = marker.rectTransform;
            Place(e.marker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20f, 16f));
            e.marker.localEulerAngles = new Vector3(0f, 0f, 180f);
            e.marker.anchorMin = e.marker.anchorMax = Vector2.zero;
        }
    }

    // Таблица во время раунда - три лидера и, если игрок не среди них, "..." и строка игрока со
    // своим местом (SortScoreboard). Строка игрока подсвечена. Полная таблица - в конце раунда.
    const int ScoreboardTop = 3;

    void BuildScoreboard()
    {
        scoreDirty = true;
        nextRadarUpdate = 0f;
        const float rowHeight = 32f;
        float height = 64f + rowHeight * (ScoreboardTop + 2) + 10f;
        scoreboard = Panel("Scoreboard", canvasRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -30f), new Vector2(430f, height));
        if(touchMode) scoreboard.localScale = Vector3.one * 0.8f;

        TMP_Text title = Txt("Title", scoreboard, Loc.T("hud.scoreboard"), 17, DimTextColor, TextAlignmentOptions.TopLeft);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -18f), new Vector2(200f, 24f));
        title.characterSpacing = 6f;

        TMP_Text fragsHeader = Txt("Frags Header", scoreboard, Loc.T("hud.frags"), 12, DimTextColor, TextAlignmentOptions.Right);
        Place(fragsHeader.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-78f, -44f), new Vector2(60f, 16f));
        TMP_Text deathsHeader = Txt("Deaths Header", scoreboard, Loc.T("hud.deaths"), 12, DimTextColor, TextAlignmentOptions.Right);
        Place(deathsHeader.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -44f), new Vector2(60f, 16f));

        float y = -64f;
        if(playerCar != null){
            RectTransform row = NewRect("Row You", scoreboard, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, rowHeight));
            playerRow = row;
            RectTransform highlight = Img("Highlight", row, RoundedSprite(), new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.22f)).rectTransform;
            Stretch(highlight);
            highlight.offsetMin = new Vector2(8f, 1f);
            highlight.offsetMax = new Vector2(-8f, -1f);
            playerRankText = RankText(row, AccentColor);
            Image icon = Img("Icon", row, CircleSprite(), Color.white);
            Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(32f, 0f), new Vector2(12f, 12f));
            TMP_Text name = Txt("Name", row, Loc.F("hud.you", Loc.CarName(playerCar.name)), 19, Color.white, TextAlignmentOptions.Left);
            Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(220f, rowHeight));
            name.fontStyle = FontStyles.Bold;
            playerFragsText = Txt("Frags", row, "0", 26, AccentColor, TextAlignmentOptions.Right, numberFontAsset);
            Place(playerFragsText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-78f, 0f), new Vector2(60f, rowHeight));
            playerDeathsText = Txt("Deaths", row, "0", 26, DimTextColor, TextAlignmentOptions.Right, numberFontAsset);
            Place(playerDeathsText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(60f, rowHeight));
            y -= rowHeight;
        }

        foreach(EnemyEntry e in enemies){
            RectTransform row = NewRect("Row " + e.car.name, scoreboard, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, rowHeight));
            e.row = row;
            e.rowGroup = row.gameObject.AddComponent<CanvasGroup>();

            Image icon = Img("Icon", row, TriangleSprite(), e.color);
            Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(32f, 0f), new Vector2(14f, 16f));
            e.rowRank = RankText(row, DimTextColor);

            e.rowName = Txt("Name", row, Loc.CarName(e.car.name), 19, Color.white, TextAlignmentOptions.Left);
            Place(e.rowName.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(170f, rowHeight));

            RectTransform barBg = Img("Health Bg", row, RoundedSprite(), new Color(1f, 1f, 1f, 0.1f)).rectTransform;
            Place(barBg, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(222f, 0f), new Vector2(76f, 8f));
            e.rowHealthFill = Img("Health", barBg, RoundedSprite(), e.color).rectTransform;
            Stretch(e.rowHealthFill);

            e.rowFrags = Txt("Frags", row, "0", 26, Color.white, TextAlignmentOptions.Right, numberFontAsset);
            Place(e.rowFrags.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-78f, 0f), new Vector2(60f, rowHeight));
            e.rowDeaths = Txt("Deaths", row, "0", 26, DimTextColor, TextAlignmentOptions.Right, numberFontAsset);
            Place(e.rowDeaths.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(60f, rowHeight));
            y -= rowHeight;
        }

        scoreDots = Txt("Dots", scoreboard, "· · ·", 22, DimTextColor, TextAlignmentOptions.Center);
        Place(scoreDots.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -64f - ScoreboardTop * rowHeight - rowHeight * 0.5f), new Vector2(200f, rowHeight));
        scoreDots.gameObject.SetActive(false);
    }

    // Место в таблице - слева от значка строки.
    TMP_Text RankText(RectTransform row, Color color)
    {
        TMP_Text rank = Txt("Rank", row, "", 17, color, TextAlignmentOptions.Right);
        Place(rank.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(24f, 32f));
        rank.fontStyle = FontStyles.Bold;
        return rank;
    }

    void BuildWeaponSlots()
    {
        RectTransform bar = NewRect("Weapons", canvasRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(4 * 150f + 3 * 14f, 104f));
        weaponsBar = bar;
        weaponsGroup = bar.gameObject.AddComponent<CanvasGroup>();
        jammedText = Txt("Jammed", canvasRect, Loc.T("hud.jammed"), 22, JammerAura.JamColor, TextAlignmentOptions.Center);
        Place(jammedText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 144f), new Vector2(600f, 30f));
        jammedText.characterSpacing = 4f;
        jammedText.gameObject.SetActive(false);

        // Фрегат: только два бортовых пулемёта - огонь влево и огонь вправо.
        if(playerCar != null && playerCar.name == CarBalance.FrigateCar){
            bar.sizeDelta = new Vector2(2 * 150f + 14f, 104f);
            Color gunColor = ArenaPickup.ColorOf(ArenaPickup.PickupType.MachineGun);
            gunsSlot = WeaponSlotUI(bar, 0, Loc.T("slot.left"), KeyName(playerGuns != null ? playerGuns.fireLeftKey : KeyCode.Q), gunColor);
            rightBroadsideSlot = WeaponSlotUI(bar, 1, Loc.T("slot.right"), KeyName(playerGuns != null ? playerGuns.fireRightKey : KeyCode.E), gunColor);
            return;
        }

        nitroSlot = WeaponSlotUI(bar, 0, Loc.T("slot.nitro"), KeyName(playerNitro != null ? playerNitro.activateKey : KeyCode.Q), ArenaPickup.ColorOf(ArenaPickup.PickupType.Nitro));
        gunsSlot = WeaponSlotUI(bar, 1, Loc.T("slot.gun"), KeyName(playerGuns != null ? playerGuns.fireKey : KeyCode.LeftControl), ArenaPickup.ColorOf(ArenaPickup.PickupType.MachineGun));
        minesSlot = WeaponSlotUI(bar, 2, playerMines != null && playerMines.flatDamage > 0f ? Loc.T("slot.coffins") : Loc.T("slot.mines"), KeyName(playerMines != null ? playerMines.dropKey : KeyCode.F), ArenaPickup.ColorOf(ArenaPickup.PickupType.Mines));
        jumpSlot = WeaponSlotUI(bar, 3, Loc.T("slot.jump"), KeyName(playerJump != null ? playerJump.activateKey : KeyCode.R), ArenaPickup.ColorOf(ArenaPickup.PickupType.Jump));

        // Особая способность машины (магнит, лёд...) - пятый слот; без неё бар из четырёх.
        playerAbility = playerCar != null ? playerCar.GetComponent<CarAbility>() : null;
        if(playerAbility != null){
            bar.sizeDelta = new Vector2(5 * 150f + 4 * 14f, 104f);
            abilitySlot = WeaponSlotUI(bar, 4, playerAbility.Title, KeyName(playerAbility.activateKey), playerAbility.Color);
        }
    }

    WeaponSlot WeaponSlotUI(RectTransform bar, int index, string title, string key, Color color)
    {
        var slot = new WeaponSlot{ color = color };
        slot.root = Panel("Slot " + title, bar, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(index * 164f, 0f), new Vector2(150f, 104f));
        slot.root.pivot = new Vector2(0.5f, 0f);
        slot.root.anchoredPosition = new Vector2(index * 164f + 75f, 0f);
        slot.group = slot.root.gameObject.AddComponent<CanvasGroup>();

        slot.accent = Img("Accent", slot.root, RoundedSprite(), color);
        RectTransform accent = slot.accent.rectTransform;
        accent.anchorMin = new Vector2(0f, 1f);
        accent.anchorMax = new Vector2(1f, 1f);
        accent.pivot = new Vector2(0.5f, 1f);
        accent.offsetMin = new Vector2(14f, -7f);
        accent.offsetMax = new Vector2(-14f, -3f);

        RectTransform badge = Img("Key", slot.root, RoundedSprite(), new Color(1f, 1f, 1f, 0.12f)).rectTransform;
        Place(badge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -16f), new Vector2(Mathf.Max(30f, key.Length * 12f + 14f), 26f));
        TMP_Text keyText = Txt("Key Text", badge, key, 15, Color.white, TextAlignmentOptions.Center);
        Stretch(keyText.rectTransform);
        keyText.fontStyle = FontStyles.Bold;

        TMP_Text titleText = Txt("Title", slot.root, title, 15, color, TextAlignmentOptions.BottomLeft);
        Place(titleText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 12f), new Vector2(130f, 22f));
        titleText.characterSpacing = 3f;
        titleText.fontStyle = FontStyles.Bold;

        slot.count = Txt("Count", slot.root, "0", 54, Color.white, TextAlignmentOptions.Right, numberFontAsset);
        Place(slot.count.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -8f), new Vector2(100f, 62f));
        return slot;
    }

    void BuildEndScreens()
    {
        winScreen = EndScreen("Win Screen", Loc.T("end.victory"), new Color(1f, 0.82f, 0.25f), out winSubtitle);
        loseScreen = EndScreen("Lose Screen", Loc.T("end.defeat"), new Color(1f, 0.3f, 0.25f), out loseSubtitle);
    }

    GameObject EndScreen(string objectName, string title, Color color, out TMP_Text subtitle)
    {
        RectTransform root = NewRect(objectName, canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        root.gameObject.AddComponent<CanvasGroup>().alpha = 0f; // FadeIn() проявит экран
        Stretch(Img("Dim", root, null, new Color(0f, 0f, 0f, 0.7f)).rectTransform);

        RectTransform card = Panel("Card", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720f, 380f));
        card.pivot = new Vector2(0.5f, 0.5f);
        card.anchoredPosition = Vector2.zero;

        RectTransform stripe = Img("Stripe", card, RoundedSprite(), color).rectTransform;
        stripe.anchorMin = new Vector2(0f, 1f);
        stripe.anchorMax = new Vector2(1f, 1f);
        stripe.pivot = new Vector2(0.5f, 1f);
        stripe.offsetMin = new Vector2(40f, -10f);
        stripe.offsetMax = new Vector2(-40f, -4f);

        TMP_Text titleText = Txt("Title", card, title, 130, color, TextAlignmentOptions.Center, numberFontAsset);
        Place(titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(680f, 150f));
        titleText.characterSpacing = 8f;
        if(numberFontAsset == null) titleText.fontStyle = FontStyles.Bold;

        subtitle = Txt("Subtitle", card, "", 26, DimTextColor, TextAlignmentOptions.Center);
        Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(680f, 40f));

        RectTransform button = Img("Restart Button", card, RoundedSprite(), color).rectTransform;
        Place(button, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(320f, 76f));
        button.GetComponent<Image>().raycastTarget = true;
        Button btn = button.gameObject.AddComponent<Button>();
        ColorBlock colors = btn.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        btn.colors = colors;
        btn.onClick.AddListener(() => { if(gameManager != null) gameManager.RestartScene(); });

        TMP_Text label = Txt("Label", button, Loc.T("end.play_again"), 26, new Color(0.08f, 0.08f, 0.1f), TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
        label.fontStyle = FontStyles.Bold;
        label.characterSpacing = 4f;

        root.gameObject.SetActive(false);
        return root.gameObject;
    }

    static void EnsureEventSystem()
    {
        if(FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        go.AddComponent<StandaloneInputModule>();
    }

    // ------------------------------------------------------------------ обновление

    void Update()
    {
        if(Input.GetKeyDown(KeyCode.M)) ToggleMute();
        if(loadingBar != null) loadingBar.anchoredPosition = new Vector2(220f * Mathf.Sin(Time.unscaledTime * 4f), 0f);
        if(canvasRect == null) return;   // интерфейс ещё не построен - ждём CrazyGames SDK
        UpdateScreenLayout();

        // Пока идёт выбор машины, игрока ещё нет - работает только экран выбора. Гараж посреди
        // раунда закрывается сам, если раунд кончился.
        if(selectionScreen != null){
            if(garageMode && ArenaRound.Instance != null && ArenaRound.Instance.IsOver) CloseSelectionScreen();
            else{
                UpdateSelection();
                return;
            }
        }
        ArenaRound round = ArenaRound.Instance;
        if(round != null && round.IsOver){
            UpdateRound();
            return;
        }
        if(round != null && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))) TogglePause();
        if(round != null && round.Paused) return;
        if(cam == null) cam = Camera.main;
        if(pendingSwitch != null){
            PrometeoCarController newCar = pendingSwitch;
            pendingSwitch = null;
            RebuildPlayerUI(newCar);
        }

        UpdateHealth();
        UpdateSpeed();
        UpdateWeapons();
        SortScoreboard();
        UpdateToasts();
        UpdateEndScreens();
        UpdateRound();
        UpdateTrophyBanner();
        UpdateRentAndAfk();
    }

    void LateUpdate()
    {
        if(Time.deltaTime <= 0f || selectionScreen != null || leaderboardScreen != null || playerCar == null) return;
        UpdateEnemies();
        UpdatePlayerRing();
        if(courseRoot != null) DrawCourse();
    }

    // ------------------------------------------------------------------ раунд (ArenaRound)

    ArenaTraining training;
    ArenaTraining.Stage? shownStep;
    TMP_Text trainingTitle, trainingHint;
    Image trainingSkip, trainingContinue, trainingHighlight;
    RectTransform trainingCard;
    GameObject courseRoot;
    LineRenderer checkpoint, previewPoint, collectionPulse;
    Image checkpointBadge;
    TMP_Text checkpointLabel;
    Image[] courseTicks;
    int shownCount = -1, shownDirection = -2;
    float collectedAt = -10f;
    static readonly Color CourseColor = new Color(0.12f, 1f, 0.84f);

    void BuildCourse()
    {
        courseRoot = new GameObject("Checkpoint route");
        checkpoint = CreateRing(courseRoot.transform, 0.16f);
        previewPoint = CreateRing(courseRoot.transform, 0.1f);
        collectionPulse = CreateRing(courseRoot.transform, 0.13f);
        checkpointBadge = Img("Checkpoint number", markersRoot, CircleSprite(), CourseColor);
        Vector2 center = Vector2.one * 0.5f;
        Place(checkpointBadge.rectTransform, center, center, Vector2.zero, new Vector2(56f, 56f));
        checkpointLabel = Txt("Number", checkpointBadge.transform, "", 32, PanelColor, TextAlignmentOptions.Center, numberFontAsset);
        Stretch(checkpointLabel.rectTransform);
        Image arrow = Img("Arrow", checkpointBadge.transform, TriangleSprite(), CourseColor);
        Place(arrow.rectTransform, center, center, new Vector2(0f,-36f), new Vector2(22f,16f));
        arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        courseTicks = new Image[training.PointCount];
        float stride = 720f / courseTicks.Length;
        for(int i = 0; i < courseTicks.Length; i++){
            courseTicks[i] = Img("Progress", trainingCard, RoundedSprite(), DimTextColor);
            Place(courseTicks[i].rectTransform, center, center, new Vector2(-360f + (i + 0.5f) * stride, -59f), new Vector2(stride - 6f, 7f));
        }
    }

    void DrawCourse()
    {
        int count = training.Collected;
        bool done = count == training.PointCount;
        if(count != shownCount){
            shownCount = count;
            if(count > 0) collectedAt = Time.time;
            for(int i = 0; i < courseTicks.Length; i++){
                courseTicks[i].color = i < count ? CourseColor : i == count ? AccentColor : new Color(1f,1f,1f,0.23f);
                courseTicks[i].gameObject.SetActive(!done);
            }
            checkpoint.enabled = !done;
            checkpointBadge.gameObject.SetActive(!done);
            previewPoint.enabled = count + 1 < training.PointCount;
            if(previewPoint.enabled){
                Vector3 next = training.Point(count + 1);
                SetRing(previewPoint, next, next.y, 2f, new Color(0.13f, 0.9f, 1f, 0.42f));
            }
            if(!done){
                trainingTitle.text = Loc.F("training.points", count, training.PointCount);
                checkpointLabel.text = (count + 1).ToString();
            }
        }
        float pulse = (Time.time - collectedAt) / 0.52f;
        collectionPulse.enabled = pulse < 1f && count > 0;
        if(collectionPulse.enabled){
            Vector3 point = training.Point(count - 1);
            Color flash = CourseColor;
            flash.a = 1f - pulse;
            SetRing(collectionPulse, point, point.y, 2f + 2.4f * pulse, flash);
        }
        if(done){
            if(pulse >= 1f) Destroy(courseRoot);
            return;
        }
        Vector3 goal = training.Point(count);
        float bob = Mathf.Sin(Time.time * 5f);
        SetRing(checkpoint, goal, goal.y, 2f + 0.12f * bob, CourseColor);
        if(cam != null){
            Vector3 screen = cam.WorldToScreenPoint(goal + Vector3.up * (2.3f + 0.16f * bob));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(markersRoot, screen, null, out Vector2 local);
            // Дальняя точка может быть за кадром. Оставляем её номер под подсказкой.
            float cardBottom = markersRoot.InverseTransformPoint(trainingCard.position).y - trainingCard.rect.height;
            local.y = Mathf.Min(local.y, cardBottom - 40f);
            checkpointBadge.rectTransform.anchoredPosition = local;
        }
        if(training.Step == ArenaTraining.Stage.Countdown) return;
        int dir = training.TurnHint;
        if(dir == shownDirection) return;
        shownDirection = dir;
        string action = dir == 0 ? "drive" : dir > 0 ? "left" : "right";
        trainingHint.text = Loc.T("training." + action + (touchMode ? "_touch" : ""));
        if(touchRoot != null){
            trainingHighlight.rectTransform.SetParent(touchStick.baseRing, false);
            trainingHighlight.rectTransform.SetAsFirstSibling();
            Stretch(trainingHighlight.rectTransform, -6f);
        }
    }

    void BuildTraining(ArenaTraining lesson)
    {
        training = lesson;
        scoreboard.gameObject.SetActive(false);
        radarRoot.gameObject.SetActive(false);
        timerText.transform.parent.gameObject.SetActive(false);
        canvasRect.Find("Health Panel").gameObject.SetActive(false);
        jumpSlot.root.gameObject.SetActive(false);
        if(touchRoot != null){
            foreach(Transform control in touchRoot) control.gameObject.SetActive(control.name == "Stick");
        }
        Vector2 top = new Vector2(0.5f, 1f);
        trainingCard = Panel("Training", canvasRect, top, top, new Vector2(0f, -32f), new Vector2(800f, 140f));
        trainingTitle = Txt("Progress", trainingCard, "", 23, AccentColor, TextAlignmentOptions.Center);
        Place(trainingTitle.rectTransform, top, top, new Vector2(0f, -16f), new Vector2(750f, 34f));
        trainingTitle.characterSpacing = 5f;
        trainingHint = Txt("Task", trainingCard, "", 35, Color.white, TextAlignmentOptions.Center);
        Place(trainingHint.rectTransform, top, top, new Vector2(0f, -52f), new Vector2(748f, 68f));
        trainingHint.fontStyle = FontStyles.Bold;
        trainingHint.enableAutoSizing = true;
        trainingHint.fontSizeMin = 18f;
        trainingHint.fontSizeMax = 35f;
        trainingSkip = TextButton(canvasRect, "Skip", Loc.T("training.skip"), Color.white, Vector2.zero,
            new Vector2(240f, 68f), 23, lesson.Leave, out _);
        trainingContinue = TextButton(canvasRect, "Continue", Loc.T("training.next"), AccentColor,
            new Vector2(0f, -140f), new Vector2(500f, 90f), 29, lesson.Leave, out _);
        trainingContinue.gameObject.SetActive(false);
        trainingHighlight = Img("Guide", canvasRect, RoundedSprite(), AccentColor);
        BuildKeyPrompt();
        BuildCourse();
        ApplyLayout();
        UpdateTraining();
    }

    void UpdateTraining()
    {
        ArenaTraining.Stage step = training.Step;
        if(shownStep != step){
            shownStep = step;
            bool complete = step == ArenaTraining.Stage.Complete;
            trainingTitle.text = complete ? Loc.T("trophy.title") : Loc.F("training.level", TrainingNumber(step));
            bool driving = step == ArenaTraining.Stage.Countdown || step == ArenaTraining.Stage.Drive;
            weaponsBar.gameObject.SetActive(!driving && !complete);
            jumpSlot.root.gameObject.SetActive(!driving && playerJump != null);
            trainingSkip.gameObject.SetActive(!complete);
            trainingContinue.gameObject.SetActive(complete);
            pauseButton.gameObject.SetActive(!complete);
            if(complete){
                trainingHint.text = Loc.T("training.reward");
                trainingTitle.color = new Color(1f, 0.84f, 0.28f);
                trainingHighlight.gameObject.SetActive(false);
                ShowKeys(null, null);
                weaponsBar.gameObject.SetActive(false);
                if(touchRoot != null) touchRoot.gameObject.SetActive(false);
                return;
            }
            RectTransform target = null;
            string action, key;
            switch(step){
                case ArenaTraining.Stage.Countdown:
                    action = "countdown";
                    key = "";
                    ShowKeys("training.hold", null, Cap("←", KeyCode.LeftArrow), Cap("↑", KeyCode.UpArrow), Cap("→", KeyCode.RightArrow));
                    if(touchRoot != null) target = touchStick.baseRing;
                    break;
                case ArenaTraining.Stage.Drive:
                    action = "drive";
                    key = "↑";
                    ShowKeys("training.hold", touchStick != null ? touchStick.baseRing : null, Cap("←", KeyCode.LeftArrow), Cap("↑", KeyCode.UpArrow), Cap("→", KeyCode.RightArrow));
                    if(touchRoot != null) target = touchStick.baseRing;
                    break;
                case ArenaTraining.Stage.Approach:
                case ArenaTraining.Stage.Flight:
                    action = step == ArenaTraining.Stage.Approach ? "approach" : "flight";
                    key = "";
                    break;
                case ArenaTraining.Stage.Leap:
                    action = "leap";
                    key = KeyName(playerJump.activateKey);
                    target = jumpSlot.root;
                    ShowKeys("training.press", target, Cap(key, playerJump.activateKey));
                    break;
                case ArenaTraining.Stage.Chase:
                    action = "chase";
                    key = "";
                    break;
                case ArenaTraining.Stage.Escape:
                    action = "escape";
                    key = "";
                    break;
                case ArenaTraining.Stage.Ram:
                case ArenaTraining.Stage.Smashed:
                    action = "ram";
                    key = "";
                    break;
                case ArenaTraining.Stage.Target:
                    action = "target";
                    key = "";
                    break;
                case ArenaTraining.Stage.Boost:
                    action = "boost";
                    key = KeyName(playerNitro.activateKey);
                    target = nitroSlot.root;
                    ShowKeys("training.press", target, Cap(key, playerNitro.activateKey));
                    break;
                case ArenaTraining.Stage.Mine:
                    action = "mine";
                    key = KeyName(playerMines.dropKey);
                    target = minesSlot.root;
                    ShowKeys("training.press", target, Cap(key, playerMines.dropKey));
                    break;
                default:
                    action = "fire";
                    key = KeyName(playerGuns.fireKey);
                    target = gunsSlot.root;
                    ShowKeys("training.hold", target, Cap(key, playerGuns.fireKey));
                    break;
            }
            bool prompt = step == ArenaTraining.Stage.Countdown || step == ArenaTraining.Stage.Drive || step == ArenaTraining.Stage.Leap
                || step == ArenaTraining.Stage.Mine || step == ArenaTraining.Stage.Boost || step == ArenaTraining.Stage.Fire;
            if(!prompt) ShowKeys(null, null);
            string hintKey = "training." + action;
            trainingHint.text = Loc.F(touchMode && Loc.Has(hintKey + "_touch") ? hintKey + "_touch" : hintKey, key);
            trainingCard.GetComponent<Image>().color = training.Frozen
                ? new Color(0.33f, 0.05f, 0.02f, 0.94f) : PanelColor;
            TouchControls.ResetAll();
            if(touchRoot != null){
                touchRoot.Find("Stick").gameObject.SetActive(step == ArenaTraining.Stage.Drive || step == ArenaTraining.Stage.Countdown);
            }
            trainingHighlight.gameObject.SetActive(target != null);
            if(target != null){
                trainingHighlight.rectTransform.SetParent(target, false);
                trainingHighlight.rectTransform.SetAsFirstSibling();
                Stretch(trainingHighlight.rectTransform, -6f);
            }
        }
        if(step == ArenaTraining.Stage.Complete){
            if(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) training.Leave();
        }else{
            trainingHighlight.color = new Color(1f, 0.62f, 0.16f, 0.28f + 0.14f * Mathf.Sin(Time.unscaledTime * 6f));
        }
        AnimateKeyPrompt(step);
        AnimateSplash(step);
    }

    // ------------------------------------------------------------------ экранные клавиши урока
    // На ПК - нарисованные клавиши: нужная пульсирует, нажатая горит зелёным. На телефоне -
    // прыгающая стрелка над кнопкой. В стоп-кадре экран темнеет, клавиши - по центру крупно.

    class KeyCap
    {
        public string label;
        public KeyCode key;
        public RectTransform root;
        public Image face;
        public TMP_Text text;
    }

    static KeyCap Cap(string label, KeyCode key) => new KeyCap{ label = label, key = key };

    readonly List<KeyCap> keyCaps = new List<KeyCap>();
    RectTransform keysRoot, keysRow, pointerRoot, pointerTarget;
    TMP_Text keysCaption, pointerLabel, trainingSplash;
    Image trainingDim;
    float shownCheerAt = -10f;
    int shownCountdown = -1;
    static readonly Color KeyIdle = new Color(0.86f, 0.88f, 0.93f);
    static readonly Color KeyPressed = new Color(0.32f, 0.92f, 0.45f);

    void BuildKeyPrompt()
    {
        Vector2 center = Vector2.one * 0.5f;
        trainingDim = Img("Freeze", canvasRect, null, new Color(0.02f, 0.03f, 0.06f, 0.55f));
        Stretch(trainingDim.rectTransform);
        trainingDim.rectTransform.SetSiblingIndex(1);   // над городом, под кнопками и панелями
        trainingDim.gameObject.SetActive(false);

        keysRoot = NewRect("Keys", canvasRect, center, center, center, Vector2.zero, new Vector2(600f, 220f));
        keysCaption = Txt("Caption", keysRoot, "", 30, AccentColor, TextAlignmentOptions.Center);
        Place(keysCaption.rectTransform, center, center, new Vector2(0f, 82f), new Vector2(600f, 44f));
        keysCaption.fontStyle = FontStyles.Bold;
        keysCaption.characterSpacing = 8f;
        keysRow = NewRect("Row", keysRoot, center, center, center, new Vector2(0f, -14f), new Vector2(600f, 130f));

        pointerRoot = NewRect("Pointer", canvasRect, center, center, center, Vector2.zero, new Vector2(220f, 130f));
        Image arrow = Img("Arrow", pointerRoot, TriangleSprite(), AccentColor);
        Place(arrow.rectTransform, center, center, new Vector2(0f, -34f), new Vector2(64f, 52f));
        arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        pointerLabel = Txt("Verb", pointerRoot, "", 34, AccentColor, TextAlignmentOptions.Center);
        Place(pointerLabel.rectTransform, center, center, new Vector2(0f, 26f), new Vector2(260f, 50f));
        pointerLabel.fontStyle = FontStyles.Bold;
        pointerLabel.characterSpacing = 6f;
        pointerLabel.outlineWidth = 0.25f;
        pointerLabel.outlineColor = new Color32(10, 12, 16, 255);

        trainingSplash = Txt("Splash", canvasRect, "", 150, AccentColor, TextAlignmentOptions.Center, numberFontAsset);
        Place(trainingSplash.rectTransform, center, center, new Vector2(0f, 90f), new Vector2(1400f, 220f));
        trainingSplash.outlineWidth = 0.2f;
        trainingSplash.outlineColor = new Color32(10, 12, 16, 255);
        trainingSplash.gameObject.SetActive(false);
        foreach(Graphic g in new Graphic[]{ trainingDim, arrow, pointerLabel, keysCaption, trainingSplash }) g.raycastTarget = false;
        ShowKeys(null, null);
    }

    // captionKey == null - подсказка скрыта. touchTarget - кнопка, над которой стрелка на телефоне.
    void ShowKeys(string captionKey, RectTransform touchTarget, params KeyCap[] caps)
    {
        foreach(KeyCap cap in keyCaps) Destroy(cap.root.gameObject);
        keyCaps.Clear();
        pointerTarget = captionKey != null && touchMode ? touchTarget : null;
        string pointerVerb = touchStick != null && touchTarget == touchStick.baseRing ? "training.pull"
            : captionKey == "training.hold" ? "training.hold" : "training.tap";
        pointerRoot.gameObject.SetActive(pointerTarget != null);
        if(pointerTarget != null) pointerLabel.text = Loc.T(pointerVerb);
        bool show = captionKey != null && !touchMode && caps.Length > 0;
        keysRoot.gameObject.SetActive(show);
        if(!show) return;
        keysCaption.text = Loc.T(captionKey);
        Vector2 center = Vector2.one * 0.5f;
        const float size = 116f, gap = 20f;
        for(int i = 0; i < caps.Length; i++){
            KeyCap cap = caps[i];
            float width = Mathf.Max(size, 44f + 30f * cap.label.Length);
            float x = (i - (caps.Length - 1) * 0.5f) * (size + gap);
            cap.root = NewRect(cap.label, keysRow, center, center, center, new Vector2(x, 0f), new Vector2(width, size));
            Image lip = Img("Lip", cap.root, RoundedSprite(), new Color(0.03f, 0.04f, 0.06f, 0.85f));
            Stretch(lip.rectTransform);
            lip.rectTransform.offsetMin = new Vector2(0f, -10f);
            lip.rectTransform.offsetMax = new Vector2(0f, -10f);
            cap.face = Img("Face", cap.root, RoundedSprite(), KeyIdle);
            Stretch(cap.face.rectTransform);
            cap.text = Txt("Label", cap.face.rectTransform, cap.label, cap.label.Length > 1 ? 40 : 64, PanelColor, TextAlignmentOptions.Center);
            Stretch(cap.text.rectTransform);
            cap.text.fontStyle = FontStyles.Bold;
            lip.raycastTarget = cap.face.raycastTarget = cap.text.raycastTarget = false;
            cap.root.gameObject.AddComponent<CanvasGroup>();
            keyCaps.Add(cap);
        }
    }

    bool WantedKey(KeyCap cap, ArenaTraining.Stage step)
    {
        if(step != ArenaTraining.Stage.Drive) return step != ArenaTraining.Stage.Countdown;
        int dir = training.TurnHint;
        return cap.key == KeyCode.UpArrow || (dir > 0 && cap.key == KeyCode.LeftArrow) || (dir < 0 && cap.key == KeyCode.RightArrow);
    }

    void AnimateKeyPrompt(ArenaTraining.Stage step)
    {
        bool frozen = training.Frozen;
        trainingDim.gameObject.SetActive(frozen);
        float t = Time.unscaledTime;
        if(keysRoot.gameObject.activeSelf){
            // В стоп-кадре - по центру и крупно, иначе - над панелью оружия.
            Put(keysRoot, new Vector2(0.5f, frozen ? 0.5f : 0f), frozen ? new Vector2(0f, -60f) : new Vector2(0f, 150f), frozen ? 1.35f : 0.9f);
            foreach(KeyCap cap in keyCaps){
                bool pressed = Input.GetKey(cap.key);
                bool wanted = WantedKey(cap, step);
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 7f);
                cap.face.color = pressed ? KeyPressed : wanted ? Color.Lerp(KeyIdle, AccentColor, pulse) : KeyIdle;
                cap.root.GetComponent<CanvasGroup>().alpha = pressed || wanted ? 1f : 0.4f;
                cap.face.rectTransform.anchoredPosition = new Vector2(0f, pressed ? -8f : 0f);
                cap.root.localScale = Vector3.one * (wanted && !pressed ? 1f + 0.06f * pulse : 1f);
            }
        }
        if(pointerTarget != null && pointerTarget.gameObject.activeInHierarchy){
            Vector3 top = pointerTarget.TransformPoint(new Vector3(pointerTarget.rect.center.x, pointerTarget.rect.yMax, 0f));
            pointerRoot.position = top;
            pointerRoot.anchoredPosition += new Vector2(0f, 75f + 14f * Mathf.Abs(Mathf.Sin(t * 5f)));
            pointerRoot.localScale = Vector3.one;
        }
    }

    // Отсчёт 3-2-1 и крупные надписи ярких моментов (training.Cheer).
    void AnimateSplash(ArenaTraining.Stage step)
    {
        float age;
        if(step == ArenaTraining.Stage.Countdown){
            const float beat = ArenaTraining.CountdownSeconds / 3f;
            int digit = Mathf.Clamp(Mathf.CeilToInt((ArenaTraining.CountdownSeconds - training.StageTime) / beat), 1, 3);
            if(digit != shownCountdown){
                shownCountdown = digit;
                trainingSplash.text = digit.ToString();
                trainingSplash.color = Color.white;
            }
            age = Mathf.Repeat(training.StageTime, beat) / beat * 0.9f;
        }else{
            if(training.CheerAt != shownCheerAt){
                shownCheerAt = training.CheerAt;
                trainingSplash.text = Loc.F(training.Cheer, training.CheerCount);
                trainingSplash.color = training.Cheer == "training.cheer_trophy" ? new Color(1f, 0.84f, 0.28f)
                    : training.Cheer == "training.cheer_chase" ? new Color(1f, 0.25f, 0.2f) : AccentColor;
            }
            age = (Time.unscaledTime - shownCheerAt) / 1.4f;
        }
        bool visible = age >= 0f && age < 1f && !string.IsNullOrEmpty(trainingSplash.text);
        trainingSplash.gameObject.SetActive(visible);
        if(!visible) return;
        float punch = Mathf.Clamp01(age / 0.12f);
        trainingSplash.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.7f, 1f, punch * (2f - punch));
        Color c = trainingSplash.color;
        c.a = age < 0.75f ? 1f : 1f - (age - 0.75f) / 0.25f;
        trainingSplash.color = c;
    }

    static int TrainingNumber(ArenaTraining.Stage step)
    {
        switch(step){
            case ArenaTraining.Stage.Countdown:
            case ArenaTraining.Stage.Drive: return 1;
            case ArenaTraining.Stage.Approach:
            case ArenaTraining.Stage.Leap:
            case ArenaTraining.Stage.Flight: return 2;
            case ArenaTraining.Stage.Chase:
            case ArenaTraining.Stage.Mine:
            case ArenaTraining.Stage.Escape: return 3;
            case ArenaTraining.Stage.Target:
            case ArenaTraining.Stage.Boost:
            case ArenaTraining.Stage.Ram:
            case ArenaTraining.Stage.Smashed: return 4;
            default: return 5;
        }
    }

    void BuildPause()
    {
        Vector2 center = Vector2.one * 0.5f;
        Image icon = Img("Pause", canvasRect, CircleSprite(), PanelColor);
        pauseButton = icon.rectTransform;
        pauseButton.sizeDelta = new Vector2(72f, 72f);
        icon.raycastTarget = true;
        Button button = icon.gameObject.AddComponent<Button>();
        button.targetGraphic = icon;
        button.onClick.AddListener(TogglePause);
        for(int i = -1; i <= 1; i += 2){
            Image bar = Img("Bar", pauseButton, null, Color.white);
            Place(bar.rectTransform, center, center, new Vector2(i * 8f, 0f), new Vector2(9f, 30f));
        }

        Image dim = Img("Pause Overlay", canvasRect, null, new Color(0.01f, 0.02f, 0.04f, 0.82f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        pauseScreen = dim.gameObject;
        RectTransform card = Panel("Card", dim.rectTransform, center, center, Vector2.zero, new Vector2(820f, 480f));
        TMP_Text Line(string key, float y, int size, Color color){
            TMP_Text text = Txt(key, card, Loc.T(key), size, color, TextAlignmentOptions.Center);
            Place(text.rectTransform, center, center, new Vector2(0f, y), new Vector2(760f, size + 24f));
            text.enableAutoSizing = true;
            text.fontSizeMin = 16f;
            text.fontSizeMax = size;
            return text;
        }
        Line("pause.title", 162f, 54, AccentColor).fontStyle = FontStyles.Bold;
        pauseStats = Line("hud.round", 95f, 27, Color.white);
        Line("round.goal", 22f, 28, Color.white);
        Line("round.tie", -20f, 22, DimTextColor);
        Line(touchMode ? "pause.touch" : "hud.controls_hint", -78f, 21, Color.white);
        TextButton(card, "Resume", Loc.T("pause.resume"), AccentColor, new Vector2(0f, -164f),
            new Vector2(430f, 82f), 30, TogglePause, out _);
        pauseScreen.SetActive(false);
    }

    void TogglePause()
    {
        ArenaRound round = ArenaRound.Instance;
        if(round == null || round.IsOver || selectionScreen != null || pauseScreen == null || CrazyGamesBridge.AdInProgress) return;
        if(training != null && training.Step == ArenaTraining.Stage.Complete && !round.Paused) return;
        round.SetPaused(!round.Paused);
        EventSystem.current?.SetSelectedGameObject(null);
        pauseScreen.SetActive(round.Paused);
        if(!round.Paused) return;
        pauseScreen.transform.SetAsLastSibling();
        if(playerCar != null) pauseStats.text = Loc.F("pause.stats", FragBoard.GetFrags(playerCar.name), round.DeathsOf(playerCar.name));
    }

    void OnApplicationFocus(bool focused)
    {
        ArenaRound round = ArenaRound.Instance;
        if(!focused && round != null && !round.Paused && !round.AwaitingPlayerSelection) TogglePause();
    }

    void BuildRoundUI()
    {
        RectTransform timerPanel = Panel("Timer", canvasRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(210f, 74f));
        timerText = Txt("Time", timerPanel, "3:00", 60, Color.white, TextAlignmentOptions.Center, numberFontAsset);
        Stretch(timerText.rectTransform);
        TMP_Text caption = Txt("Caption", timerPanel, Loc.T("hud.round"), 11, DimTextColor, TextAlignmentOptions.Center);
        Place(caption.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(120f, 16f));
        caption.characterSpacing = 6f;

        // Пока машина игрока уничтожена - затемнение и обратный отсчёт до возрождения.
        RectTransform overlay = NewRect("Death Overlay", canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        Stretch(Img("Dim", overlay, null, new Color(0.25f, 0f, 0f, 0.35f)).rectTransform);
        TMP_Text title = Txt("Title", overlay, Loc.T("death.title"), 72, new Color(1f, 0.32f, 0.25f), TextAlignmentOptions.Center);
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1000f, 100f));
        title.fontStyle = FontStyles.Bold;
        title.characterSpacing = 6f;
        title.rectTransform.anchoredPosition = new Vector2(0f, 150f);
        deathCarText = Txt("Car", overlay, "", 26, Color.white, TextAlignmentOptions.Center);
        Place(deathCarText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 75f), new Vector2(1200f, 40f));
        deathCarText.fontStyle = FontStyles.Bold;
        deathCarText.characterSpacing = 3f;
        deathCountdown = Txt("Countdown", overlay, "", 30, Color.white, TextAlignmentOptions.Center);
        Place(deathCountdown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(800f, 50f));

        // "В БОЙ!" - только после отсчёта; сам игрок не возрождается. Гараж - в любой момент.
        respawnButton = TextButton(overlay, "Respawn Button", Loc.T("death.fight"), AccentColor, new Vector2(0f, -70f), new Vector2(380f, 84f), 38, RespawnPlayer, out TMP_Text respawnLabel).gameObject;
        respawnLabel.characterSpacing = 8f;
        TextButton(overlay, "Garage Button", Loc.T("death.garage"), new Color(1f, 1f, 1f, 0.85f), new Vector2(0f, -172f), new Vector2(300f, 64f), 28, OpenGarage, out _);
        respawnHint = Txt("Hint", overlay, touchMode ? "" : Loc.T("death.hint"), 15, DimTextColor, TextAlignmentOptions.Center);
        Place(respawnHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -232f), new Vector2(800f, 24f));
        respawnHint.characterSpacing = 4f;
        // Всё, кроме затемнения, - в центральный контейнер: его масштаб подстраивает ApplyLayout.
        deathContent = NewRect("Content", overlay, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300f, 600f));
        var moved = new List<Transform>();
        foreach(Transform child in overlay){
            if(child.name != "Dim" && child != deathContent) moved.Add(child);
        }
        foreach(Transform child in moved) child.SetParent(deathContent, false);
        deathCarText.enableAutoSizing = true;
        deathCarText.fontSizeMin = 14f;
        deathCarText.fontSizeMax = 26f;
        deathOverlay = overlay.gameObject;
        deathOverlay.SetActive(false);

        // Время аренды машины (Garage) - под таймером раунда.
        rentText = Txt("Rent", canvasRect, "", 18, DimTextColor, TextAlignmentOptions.Center);
        Place(rentText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(760f, 26f));
        rentText.fontStyle = FontStyles.Bold;
        rentText.characterSpacing = 3f;

        // Предупреждение о бездействии (AfkSelfDestruct).
        afkText = Txt("AFK", canvasRect, "", 34, new Color(1f, 0.32f, 0.25f), TextAlignmentOptions.Center);
        Place(afkText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), new Vector2(1000f, 50f));
        afkText.fontStyle = FontStyles.Bold;
        afkText.characterSpacing = 4f;
        afkText.enableAutoSizing = true;
        afkText.fontSizeMin = 16f;
        afkText.fontSizeMax = 34f;
        rentText.enableAutoSizing = true;
        rentText.fontSizeMin = 11f;
        rentText.fontSizeMax = 18f;
        afkText.gameObject.SetActive(false);

        BuildTrophyBanner();
        BuildPause();

        // Сообщения сдвигаем под таймер и время машины.
        toastRoot.anchoredPosition = new Vector2(0f, -140f);
    }

    // Трофей - большая золотая плашка посреди верхней части экрана: игра не прерывается.
    void BuildTrophyBanner()
    {
        Color gold = new Color(1f, 0.82f, 0.25f);
        RectTransform banner = Panel("Trophy Banner", canvasRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(820f, 170f));
        banner.pivot = new Vector2(0.5f, 0.5f);
        banner.anchoredPosition = new Vector2(0f, 190f);
        RectTransform stripe = Img("Stripe", banner, RoundedSprite(), gold).rectTransform;
        stripe.anchorMin = new Vector2(0f, 1f);
        stripe.anchorMax = new Vector2(1f, 1f);
        stripe.pivot = new Vector2(0.5f, 1f);
        stripe.offsetMin = new Vector2(20f, -9f);
        stripe.offsetMax = new Vector2(-20f, -3f);

        TMP_Text title = Txt("Title", banner, Loc.T("trophy.title"), 60, gold, TextAlignmentOptions.Center, numberFontAsset);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(800f, 70f));
        title.characterSpacing = 10f;
        if(numberFontAsset == null) title.fontStyle = FontStyles.Bold;
        trophyName = Txt("Name", banner, "", 30, Color.white, TextAlignmentOptions.Center);
        Place(trophyName.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(800f, 40f));
        trophyName.fontStyle = FontStyles.Bold;
        trophyName.characterSpacing = 3f;
        TMP_Text hint = Txt("Hint", banner, Loc.T("trophy.hint"), 16, DimTextColor, TextAlignmentOptions.Center);
        Place(hint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(800f, 26f));
        hint.characterSpacing = 2f;

        trophyBanner = banner.gameObject.AddComponent<CanvasGroup>();
        trophyBanner.alpha = 0f;
        trophyBanner.blocksRaycasts = false;
        banner.gameObject.SetActive(false);
    }

    void OnTrophyEarned(string carName)
    {
        pendingTrophy = carName;
        if(trophyBanner == null) return;
        trophyName.text = Loc.F("trophy.added", Loc.CarName(carName).ToUpper());
        trophyBanner.gameObject.SetActive(true);
        trophyAge = 0f;
    }

    // 5 секунд: выскакивает с подскоком, держится, гаснет.
    void UpdateTrophyBanner()
    {
        if(trophyBanner == null || trophyAge < 0f) return;
        trophyAge += Time.unscaledDeltaTime;
        const float life = 5f;
        if(trophyAge >= life){
            trophyAge = -1f;
            trophyBanner.gameObject.SetActive(false);
            return;
        }
        float pop = Mathf.Clamp01(trophyAge / 0.35f);
        float scale = pop < 1f ? Mathf.Lerp(0.6f, 1f, pop) + Mathf.Sin(pop * Mathf.PI) * 0.18f : 1f + Mathf.Sin(trophyAge * 6f) * 0.015f;
        trophyBanner.transform.localScale = Vector3.one * scale;
        trophyBanner.alpha = Mathf.Min(pop * 3f, Mathf.Clamp01((life - trophyAge) / 0.6f));
    }

    // Время аренды машины игрока и предупреждение о самоуничтожении при бездействии.
    void UpdateRentAndAfk()
    {
        bool alive = playerCar != null && playerHealth != null && !playerHealth.isDead
            && ArenaRound.Instance != null && !ArenaRound.Instance.IsOver;
        if(rentText != null){
            string car = playerCar != null ? playerCar.name : "";
            Garage.Status status = alive ? Garage.StatusOf(car) : Garage.Status.Free;
            rentText.gameObject.SetActive(alive && status != Garage.Status.Free);
            if(status == Garage.Status.Available){
                float left = Garage.RentLeft(car);
                int total = Mathf.CeilToInt(left);
                rentText.SetText(Loc.T("rent.left"), (float)(total / 60), total % 60);
                rentText.color = left < 60f ? Color.Lerp(AccentColor, Color.white, Mathf.PingPong(Time.time * 2f, 1f)) : DimTextColor;
            }else if(status != Garage.Status.Free){
                rentText.text = Loc.T("rent.expired");
                rentText.color = new Color(1f, 0.4f, 0.3f);
            }
        }

        if(afkText != null){
            AfkSelfDestruct afk = alive ? playerCar.GetComponent<AfkSelfDestruct>() : null;
            bool warn = afk != null && afk.IdleTime >= 4f;
            afkText.gameObject.SetActive(warn);
            if(warn){
                afkText.SetText(Loc.T("afk.warning"), Mathf.CeilToInt(afk.TimeLeft));
                afkText.alpha = 0.6f + 0.4f * Mathf.Sin(Time.time * 10f);
            }
        }
    }

    // Кружок на земле под машиной игрока - чтобы сразу найти себя в куче машин.
    void UpdatePlayerRing()
    {
        bool show = playerCar != null && playerHealth != null && !playerHealth.isDead;
        if(playerRing == null){
            if(!show) return;
            var root = new GameObject("Player Ring");
            playerRing = CreateRing(root.transform, 0.22f);
            playerRingPulse = CreateRing(root.transform, 0.12f);
        }
        playerRing.transform.parent.gameObject.SetActive(show);
        if(!show) return;

        if(ringCar != playerCar){
            ringCar = playerCar;
            ringRadius = 2f;
            Bounds bounds = new Bounds(playerCar.transform.position, Vector3.zero);
            bool any = false;
            foreach(Renderer r in playerCar.GetComponentsInChildren<Renderer>()){
                if(r is LineRenderer || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                if(any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
            }
            if(any) ringRadius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.5f, 1.8f, 4.5f);
        }

        Vector3 center = playerCar.transform.position;
        float y = center.y - 0.3f;
        if(Physics.Raycast(center + Vector3.up, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore)
            && hit.transform.root != playerCar.transform.root) y = hit.point.y + 0.06f;
        Color c = AccentColor;
        c.a = 0.85f + 0.15f * Mathf.Sin(Time.time * 4f);
        SetRing(playerRing, center, y, ringRadius, c);
        float t = Mathf.Repeat(Time.time * 0.7f, 1f);
        c.a = 0.6f * (1f - t);
        SetRing(playerRingPulse, center, y, ringRadius * (1f + t * 0.6f), c);
    }

    static Material ringMaterial;

    static LineRenderer CreateRing(Transform parent, float width)
    {
        if(ringMaterial == null) ringMaterial = new Material(Shader.Find("Sprites/Default"));
        var go = new GameObject("Ring");
        go.transform.SetParent(parent, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = 64;
        var points = new Vector3[line.positionCount];
        for(int i = 0; i < points.Length; i++){
            float a = i * Mathf.PI * 2f / points.Length;
            points[i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
        }
        line.SetPositions(points);
        line.widthMultiplier = width;
        line.sharedMaterial = ringMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.alignment = LineAlignment.TransformZ;
        return line;
    }

    static void SetRing(LineRenderer ring, Vector3 center, float y, float radius, Color color)
    {
        ring.transform.position = new Vector3(center.x, y, center.z);
        ring.transform.localScale = Vector3.one * radius;
        ring.startColor = ring.endColor = color;
    }

    // Кнопка "В БОЙ!": на машине из гаража; если она уже закрыта (аренда кончилась) - на Запорожце.
    void RespawnPlayer()
    {
        ArenaRound round = ArenaRound.Instance;
        if(round == null || !round.PlayerCanRespawn) return;
        if(string.IsNullOrEmpty(respawnCar) || !Garage.IsUsable(respawnCar)) respawnCar = Garage.Selected;
        round.RespawnPlayer(respawnCar);
    }

    void UpdateRound()
    {
        ArenaRound round = ArenaRound.Instance;
        if(round == null || timerText == null) return;
        if(training != null){
            UpdateTraining();
            return;
        }
        if(leaderboardScreen != null){
            FadeIn(leaderboardScreen);
            FitToScreen(leaderboardScreen);
        }

        int seconds = Mathf.CeilToInt(round.TimeLeft);
        timerText.SetText("{0}:{1:00}", (float)(seconds / 60), seconds % 60);
        timerText.color = seconds <= 10 && !round.IsOver
            ? Color.Lerp(Color.white, new Color(1f, 0.3f, 0.25f), Mathf.PingPong(Time.time * 2f, 1f))
            : Color.white;

        bool playerDead = playerHealth != null && playerHealth.isDead && !round.IsOver;
        deathOverlay.SetActive(playerDead);

        // Один автоматический вход на каждую гибель. «Назад» не открывает гараж повторно.
        if(playerDead && !wasPlayerDead){
            wasPlayerDead = true;
            if(string.IsNullOrEmpty(respawnCar) || !Garage.IsUsable(respawnCar)) respawnCar = Garage.Selected;
            selectionRestoreCar = pendingTrophy ?? respawnCar;
            pendingTrophy = null;
            OpenGarage();
            return;
        }
        wasPlayerDead = playerDead;

        if(playerDead && playerCar != null){
            bool ready = round.PlayerCanRespawn;
            respawnButton.SetActive(ready);
            deathCountdown.gameObject.SetActive(!ready);
            deathCountdown.SetText(Loc.T("death.countdown"), Mathf.CeilToInt(round.RespawnTimeLeft(playerCar.name)));
            if(respawnHint != null) respawnHint.gameObject.SetActive(ready && !touchMode);

            string car = string.IsNullOrEmpty(respawnCar) ? Garage.Selected : respawnCar;
            Garage.Status status = Garage.StatusOf(car);
            // Строка пересобирается, только когда меняется машина или секунда аренды.
            int rentSeconds = status == Garage.Status.Available ? Mathf.CeilToInt(Garage.RentLeft(car)) : -1;
            if(car != deathCarShown || rentSeconds != deathRentShown){
                deathCarShown = car;
                deathRentShown = rentSeconds;
                string carTitle = Loc.CarName(car).ToUpper();
                deathCarText.text = rentSeconds >= 0 ? Loc.F("death.car_rent", carTitle, Garage.FormatTime(rentSeconds)) : Loc.F("death.car", carTitle);
            }
            if(ready && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) RespawnPlayer();
            if(Input.GetKeyDown(KeyCode.G)) OpenGarage();
        }
    }

    // Машина возродилась новым экземпляром - переключаем на него строку таблицы, стрелку радара и
    // (если это игрок) прочность, спидометр и оружие.
    void OnCarRespawned(PrometeoCarController oldCar, PrometeoCarController newCar)
    {
        if(oldCar == playerCar || (playerCar == null && newCar.GetComponent<CarRole>()?.isPlayer == true)){
            playerCar = newCar;
            playerHealth = newCar.GetComponent<CarHealth>();
            playerNitro = newCar.GetComponent<CarNitro>();
            playerGuns = newCar.GetComponent<CarMachineGuns>();
            playerMines = newCar.GetComponent<CarMineDropper>();
            playerJump = newCar.GetComponent<CarJumpBooster>();
            playerAbility = newCar.GetComponent<CarAbility>();
            SetScoutRadar(newCar.name == CarBalance.ScoutCar);
            foreach(WeaponSlot slot in new[]{ nitroSlot, gunsSlot, minesSlot, jumpSlot }){
                if(slot != null) slot.lastValue = -1;
            }
            trailRatio = 1f;
            ShowToast(Loc.T("hud.back_in_game"), AccentColor);
            return;
        }

        foreach(EnemyEntry e in enemies){
            if(e.car == oldCar || e.carName == newCar.name){
                e.car = newCar;
                e.health = newCar.GetComponent<CarHealth>();
                return;
            }
        }
    }

    // Конец раунда: таблица лидеров с местами, фрагами и смертями.
    void OnRoundEnded()
    {
        ArenaRound round = ArenaRound.Instance;
        if(round == null || leaderboardScreen != null) return;
        if(playerRing != null) playerRing.transform.parent.gameObject.SetActive(false);

        List<ArenaRound.Standing> standings = round.GetStandings();
        int playerPlace = standings.FindIndex(s => s.isPlayer) + 1;
        bool won = playerPlace == 1;

        // HUD под таблицей прячем - иначе таймер и оружие просвечивают сквозь карточку.
        foreach(Transform child in canvasRect) child.gameObject.SetActive(false);

        const float rowHeight = 44f;
        RectTransform root = NewRect("Leaderboard", canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        root.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
        Stretch(Img("Dim", root, null, new Color(0f, 0f, 0f, 0.8f)).rectTransform);

        float height = 250f + standings.Count * rowHeight + 120f;
        RectTransform card = Panel("Card", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, height));

        Color titleColor = won ? new Color(1f, 0.82f, 0.25f) : AccentColor;
        RectTransform stripe = Img("Stripe", card, RoundedSprite(), titleColor).rectTransform;
        stripe.anchorMin = new Vector2(0f, 1f);
        stripe.anchorMax = new Vector2(1f, 1f);
        stripe.pivot = new Vector2(0.5f, 1f);
        stripe.offsetMin = new Vector2(40f, -10f);
        stripe.offsetMax = new Vector2(-40f, -4f);

        TMP_Text title = Txt("Title", card, won ? Loc.T("end.victory") : Loc.F("end.place", playerPlace), 110, titleColor, TextAlignmentOptions.Center, numberFontAsset);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(700f, 130f));
        title.characterSpacing = 8f;
        int kills = playerPlace > 0 ? standings[playerPlace - 1].frags : 0;
        const string recordKey = "arena.bestKills.v1";
        int record = 0;
        int.TryParse(CrazyGamesBridge.GetString(recordKey, "0"), out record);
        bool newRecord = kills > record;
        if(newRecord){
            record = kills;
            CrazyGamesBridge.SetString(recordKey, record.ToString());
        }
        string summary = Loc.F(newRecord ? "end.new_record" : "end.stats", record, bestStreak);
        TMP_Text subtitle = Txt("Subtitle", card, summary, 22, newRecord ? AccentColor : Color.white, TextAlignmentOptions.Center);
        Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(700f, 30f));

        TMP_Text fragsHeader = Txt("Frags Header", card, Loc.T("hud.frags"), 13, DimTextColor, TextAlignmentOptions.Right);
        Place(fragsHeader.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-150f, -206f), new Vector2(90f, 18f));
        TMP_Text deathsHeader = Txt("Deaths Header", card, Loc.T("hud.deaths"), 13, DimTextColor, TextAlignmentOptions.Right);
        Place(deathsHeader.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-50f, -206f), new Vector2(90f, 18f));

        float y = -230f;
        for(int i = 0; i < standings.Count; i++){
            ArenaRound.Standing s = standings[i];
            RectTransform row = NewRect("Row " + s.name, card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-60f, rowHeight - 6f));
            Image bg = row.gameObject.AddComponent<Image>();
            bg.sprite = RoundedSprite();
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = s.isPlayer ? new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.22f) : new Color(1f, 1f, 1f, i % 2 == 0 ? 0.05f : 0.02f);
            bg.raycastTarget = false;

            Color placeColor = i == 0 ? new Color(1f, 0.84f, 0.2f) : i == 1 ? new Color(0.8f, 0.82f, 0.86f) : i == 2 ? new Color(0.85f, 0.55f, 0.3f) : Color.white;
            TMP_Text place = Txt("Place", row, (i + 1).ToString(), 34, placeColor, TextAlignmentOptions.Center, numberFontAsset);
            Place(place.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(40f, rowHeight));

            Image icon = Img("Icon", row, s.isPlayer ? CircleSprite() : TriangleSprite(), ColorOfCar(s.name));
            Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(76f, 0f), s.isPlayer ? new Vector2(14f, 14f) : new Vector2(16f, 18f));

            TMP_Text name = Txt("Name", row, s.isPlayer ? Loc.F("hud.you", Loc.CarName(s.name)) : Loc.CarName(s.name), 24, Color.white, TextAlignmentOptions.Left);
            Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(98f, 0f), new Vector2(360f, rowHeight));
            if(s.isPlayer) name.fontStyle = FontStyles.Bold;

            TMP_Text frags = Txt("Frags", row, s.frags.ToString(), 34, AccentColor, TextAlignmentOptions.Right, numberFontAsset);
            Place(frags.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, 0f), new Vector2(80f, rowHeight));
            TMP_Text deaths = Txt("Deaths", row, s.deaths.ToString(), 34, DimTextColor, TextAlignmentOptions.Right, numberFontAsset);
            Place(deaths.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(80f, rowHeight));
            y -= rowHeight;
        }

        RectTransform button = Img("Restart Button", card, RoundedSprite(), titleColor).rectTransform;
        Place(button, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(320f, 70f));
        Image buttonImage = button.GetComponent<Image>();
        buttonImage.raycastTarget = true;
        Button btn = button.gameObject.AddComponent<Button>();
        btn.targetGraphic = buttonImage;
        btn.onClick.AddListener(() => { if(gameManager != null) gameManager.RestartScene(); });
        TMP_Text label = Txt("Label", button, Loc.T("end.play_again"), 26, new Color(0.08f, 0.08f, 0.1f), TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
        label.fontStyle = FontStyles.Bold;
        label.characterSpacing = 4f;

        leaderboardScreen = root.gameObject;
        deathOverlay.SetActive(false);
    }

    Color ColorOfCar(string carName)
    {
        foreach(EnemyEntry e in enemies){
            if(e.carName == carName) return e.color;
        }
        return Color.white;
    }

    void UpdateHealth()
    {
        if(playerHealth == null) return;
        float ratio = Mathf.Clamp01(playerHealth.currentHealth / playerHealth.maxHealth);
        if(damageFlash.enabled){
            Color tint = damageFlash.color;
            tint.a = Mathf.MoveTowards(tint.a, 0f, Time.deltaTime * 1.3f);
            damageFlash.color = tint;
            damageFlash.enabled = tint.a > 0f;
        }

        healthFill.anchorMax = new Vector2(ratio, 1f);
        healthFillImage.color = ratio > 0.5f
            ? Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(0.3f, 0.95f, 0.45f), (ratio - 0.5f) * 2f)
            : Color.Lerp(new Color(1f, 0.22f, 0.2f), new Color(1f, 0.85f, 0.2f), ratio * 2f);

        // Белый "след" урона догоняет заливку с задержкой - видно, сколько только что сняли.
        trailRatio = ratio > trailRatio ? ratio : Mathf.MoveTowards(trailRatio, ratio, Time.deltaTime * 0.35f);
        healthTrail.anchorMax = new Vector2(trailRatio, 1f);

        healthValue.SetText("{0}", Mathf.CeilToInt(playerHealth.currentHealth));
        healthValue.color = ratio < 0.3f ? Color.Lerp(Color.white, new Color(1f, 0.3f, 0.25f), Mathf.PingPong(Time.time * 3f, 1f)) : Color.white;
    }

    void UpdateSpeed()
    {
        if(playerCar == null) return;
        float speed = Mathf.Abs(playerCar.carSpeed);
        float maxShown = Mathf.Max(120f, playerCar.GetMaxSpeed() * 1.4f);
        speedArc.fillAmount = Mathf.Lerp(speedArc.fillAmount, 0.75f * Mathf.Clamp01(speed / maxShown), Time.deltaTime * 10f);
        speedArc.color = playerNitro != null && playerNitro.IsBoosting ? ArenaPickup.ColorOf(ArenaPickup.PickupType.Nitro) : AccentColor;
        speedValue.SetText("{0}", Mathf.RoundToInt(speed));
    }

    void UpdateWeapons()
    {
        bool jammed = playerCar != null && JammerAura.IsJammed(playerCar);
        if(jammedText != null){
            jammedText.gameObject.SetActive(jammed);
            if(jammed) jammedText.alpha = 0.6f + 0.4f * Mathf.Sin(Time.time * 10f);
        }
        if(weaponsGroup != null) weaponsGroup.alpha = jammed ? 0.45f : 1f;

        // Бонус может добавить оружие, которого у машины не было, - подхватываем его.
        if(playerCar != null){
            if(playerNitro == null) playerNitro = playerCar.GetComponent<CarNitro>();
            if(playerMines == null) playerMines = playerCar.GetComponent<CarMineDropper>();
            if(playerJump == null) playerJump = playerCar.GetComponent<CarJumpBooster>();
        }

        UpdateSlot(nitroSlot, playerNitro, playerNitro != null ? playerNitro.UsesLeft : 0);
        UpdateSlot(gunsSlot, playerGuns, playerGuns != null ? playerGuns.ammoLeft : 0);
        if(playerGuns != null && playerGuns.unlimited && playerGuns.enabled) gunsSlot.count.text = "∞";
        if(rightBroadsideSlot != null){
            UpdateSlot(rightBroadsideSlot, playerGuns, playerGuns != null ? playerGuns.ammoLeft : 0);
            if(playerGuns != null && playerGuns.unlimited && playerGuns.enabled) rightBroadsideSlot.count.text = "∞";
        }
        UpdateSlot(minesSlot, playerMines, playerMines != null ? playerMines.minesLeft : 0);
        UpdateSlot(jumpSlot, playerJump, playerJump != null ? playerJump.UsesLeft : 0);
        if(playerJump != null && playerJump.unlimited && playerJump.enabled) jumpSlot.count.text = "∞";
        if(abilitySlot != null){
            if(playerAbility == null && playerCar != null) playerAbility = playerCar.GetComponent<CarAbility>();
            // Готова - "1"; включена - "ВКЛ"; на перезарядке - секунды до готовности.
            bool ready = playerAbility != null && !playerAbility.IsActive && playerAbility.CooldownLeft <= 0f;
            UpdateSlot(abilitySlot, playerAbility, ready ? 1 : 0);
            if(playerAbility != null && playerAbility.IsActive) abilitySlot.count.text = Loc.T("hud.ability_on");
            else if(playerAbility != null && !ready) abilitySlot.count.SetText("{0}", Mathf.CeilToInt(playerAbility.CooldownLeft));
        }
    }

    void UpdateSlot(WeaponSlot slot, Behaviour weapon, int value)
    {
        if(slot == null) return;
        bool available = weapon != null && weapon.enabled;

        if(slot.lastValue >= 0 && value > slot.lastValue) slot.pulse = 1f;
        slot.lastValue = value;

        if(available) slot.count.SetText("{0}", value);
        else slot.count.text = "—";
        slot.group.alpha = available && value > 0 ? 1f : 0.4f;

        slot.pulse = Mathf.MoveTowards(slot.pulse, 0f, Time.deltaTime * 2.5f);
        bool pressed = slot.pressed != null && slot.pressed();
        slot.root.localScale = Vector3.one * (slot.baseScale * (1f + 0.12f * slot.pulse) * (pressed ? 0.9f : 1f));
        slot.accent.color = Color.Lerp(slot.color, Color.white, slot.pulse);
    }

    readonly List<(RectTransform row, TMP_Text rank, int frags, int deaths)> scoreOrder = new List<(RectTransform, TMP_Text, int, int)>();

    // Строки таблицы плавно переезжают на свои места: больше фрагов - выше, при равенстве - меньше
    // смертей (как и в итоговой таблице ArenaRound.GetStandings).
    bool scoreDirty;
    int playerIndex;
    float nextRadarUpdate;

    void RefreshScores()
    {
        ArenaRound round = ArenaRound.Instance;

        scoreOrder.Clear();
        if(playerRow != null && playerCar != null){
            string carName = playerCar.name;
            int frags = FragBoard.GetFrags(carName), deaths = round != null ? round.DeathsOf(carName) : 0;
            scoreOrder.Add((playerRow, playerRankText, frags, deaths));
            playerFragsText.SetText("{0}", frags);
            playerDeathsText.SetText("{0}", deaths);
        }
        foreach(EnemyEntry e in enemies){
            if(e.row == null) continue;
            int frags = FragBoard.GetFrags(e.carName), deaths = round != null ? round.DeathsOf(e.carName) : 0;
            scoreOrder.Add((e.row, e.rowRank, frags, deaths));
            e.rowFrags.SetText("{0}", frags);
            e.rowDeaths.SetText("{0}", deaths);
        }
        // Сортировка устойчивая (вставками), чтобы строки с равным счётом не прыгали между кадрами.
        for(int i = 1; i < scoreOrder.Count; i++){
            var item = scoreOrder[i];
            int j = i - 1;
            while(j >= 0 && (scoreOrder[j].frags < item.frags || (scoreOrder[j].frags == item.frags && scoreOrder[j].deaths > item.deaths))){
                scoreOrder[j + 1] = scoreOrder[j];
                j--;
            }
            scoreOrder[j + 1] = item;
        }

        playerIndex = scoreOrder.FindIndex(s => s.row == playerRow);
        for(int i = 0; i < scoreOrder.Count; i++){
            if(scoreOrder[i].rank != null) scoreOrder[i].rank.SetText("{0}", i + 1);
        }
        scoreDirty = false;
    }

    void SortScoreboard()
    {
        if(scoreboard == null) return;
        if(scoreDirty) RefreshScores();
        const float rowHeight = 32f;
        bool playerBelowTop = playerIndex >= ScoreboardTop;
        for(int i = 0; i < scoreOrder.Count; i++){
            RectTransform row = scoreOrder[i].row;
            bool visible = i < ScoreboardTop || i == playerIndex;
            int slot = i < ScoreboardTop ? i : ScoreboardTop + 1;
            Vector2 pos = row.anchoredPosition;
            float targetY = -64f - slot * rowHeight;
            if(visible && !row.gameObject.activeSelf){
                row.gameObject.SetActive(true);
                pos.y = targetY;   // появилась - сразу на месте, без проезда через всю таблицу
            }else if(!visible){
                if(row.gameObject.activeSelf) row.gameObject.SetActive(false);
                continue;
            }
            pos.y = Mathf.Lerp(pos.y, targetY, Time.unscaledDeltaTime * 10f);
            row.anchoredPosition = pos;
        }
        scoreDots.gameObject.SetActive(playerBelowTop);
        float height = 64f + rowHeight * (playerBelowTop ? ScoreboardTop + 2 : ScoreboardTop) + 10f;
        Vector2 size = scoreboard.sizeDelta;
        size.y = Mathf.Lerp(size.y, height, Time.unscaledDeltaTime * 10f);
        scoreboard.sizeDelta = size;
    }

    void UpdateEnemies()
    {
        // Проекция меток нужна каждый кадр, радару достаточно 20 обновлений/с.
        foreach(EnemyEntry e in enemies){
            UpdateMarker(e, e.car == null || !e.car.gameObject.activeInHierarchy || (e.health != null && e.health.isDead));
        }
        if(Time.time < nextRadarUpdate) return;
        nextRadarUpdate = Time.time + 0.05f;
        Vector3 playerPos = playerCar != null ? playerCar.transform.position : Vector3.zero;

        // Оси экрана на земле: камера смотрит сверху под углом, "вверх по экрану" - это её
        // forward, спроецированный на горизонтальную плоскость.
        Vector3 screenUp = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
        Vector3 screenRight = cam != null ? Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized : Vector3.right;

        if(playerCar != null){
            Vector3 fwd = playerCar.transform.forward;
            float heading = Mathf.Atan2(Vector3.Dot(fwd, screenRight), Vector3.Dot(fwd, screenUp)) * Mathf.Rad2Deg;
            radarPlayer.localEulerAngles = new Vector3(0f, 0f, -heading);
        }
        UpdatePickupBlips(playerPos, screenUp, screenRight);

        foreach(EnemyEntry e in enemies){
            bool dead = e.car == null || (e.health != null && e.health.isDead);
            UpdateRadarArrow(e, dead, playerPos, screenUp, screenRight);
            if(!e.row.gameObject.activeSelf) continue;
            float hp = dead || e.health == null ? 0f : Mathf.Clamp01(e.health.currentHealth / e.health.maxHealth);
            e.rowHealthFill.anchorMax = new Vector2(hp, 1f);
            e.rowGroup.alpha = dead ? 0.35f : 1f;
            e.rowName.fontStyle = dead ? FontStyles.Strikethrough : FontStyles.Normal;

        }
    }

    // Стрелка на радаре: направление - куда ехать к врагу относительно экрана, расстояние от
    // центра - насколько он далеко. Близкие враги - крупнее, дальше radarRange - прижаты к краю
    // и полупрозрачны.
    void UpdateRadarArrow(EnemyEntry e, bool dead, Vector3 playerPos, Vector3 screenUp, Vector3 screenRight)
    {
        if(dead || playerCar == null){
            e.radarArrow.gameObject.SetActive(false);
            return;
        }
        e.radarArrow.gameObject.SetActive(true);

        Vector3 toEnemy = e.car.transform.position - playerPos;
        toEnemy.y = 0f;
        float distance = toEnemy.magnitude;
        Vector2 dir = new Vector2(Vector3.Dot(toEnemy, screenRight), Vector3.Dot(toEnemy, screenUp));
        dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.up;

        float t = Mathf.Clamp01(distance / RadarRange);
        float radius = Mathf.Lerp(26f, 100f, t);
        e.radarArrow.anchoredPosition = dir * radius;
        e.radarArrow.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
        e.radarArrow.localScale = Vector3.one * Mathf.Lerp(1.35f, 0.85f, t);

        Color c = e.color;
        c.a = distance > RadarRange ? 0.55f : 1f;
        e.radarImage.color = c;
    }

    void UpdateMarker(EnemyEntry e, bool dead)
    {
        if(dead || cam == null){
            e.marker.gameObject.SetActive(false);
            return;
        }

        Vector3 screen = cam.WorldToScreenPoint(e.car.transform.position + Vector3.up * 3.2f);
        bool visible = screen.z > 0f && screen.x > 0f && screen.x < Screen.width && screen.y > 0f && screen.y < Screen.height;
        e.marker.gameObject.SetActive(visible);
        if(!visible) return;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(markersRoot, screen, null, out Vector2 local);
        e.marker.anchoredPosition = local + markersRoot.rect.size * 0.5f + Vector2.up * (Mathf.Sin(Time.time * 4f) * 4f);
    }

    void UpdateEndScreens()
    {
        int alive = 0;
        foreach(EnemyEntry e in enemies) if(e.health != null && !e.health.isDead) alive++;
        int frags = playerCar != null ? FragBoard.GetFrags(playerCar.name) : 0;

        if(winScreen.activeSelf){
            winSubtitle.SetText(Loc.T("end.win_subtitle"), frags);
            FadeIn(winScreen);
            FitToScreen(winScreen);
        }
        if(loseScreen.activeSelf){
            loseSubtitle.SetText(Loc.T("end.lose_subtitle"), alive);
            FadeIn(loseScreen);
            FitToScreen(loseScreen);
        }
    }

    // Карточка целиком вписывается в окно любого размера: при нехватке места - уменьшается
    // (FadeIn перед этим задал масштаб появления, его домножаем).
    void FitToScreen(GameObject screen)
    {
        RectTransform card = screen.transform.Find("Card") as RectTransform;
        if(card == null) return;
        Vector2 space = canvasRect.rect.size - new Vector2(40f, 40f);
        Vector2 size = card.sizeDelta;
        float fit = Mathf.Min(1f, space.x / Mathf.Max(1f, size.x), space.y / Mathf.Max(1f, size.y));
        card.localScale *= fit;
    }

    static void FadeIn(GameObject screen)
    {
        CanvasGroup group = screen.GetComponent<CanvasGroup>();
        group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime * 2.5f);
        Transform card = screen.transform.Find("Card");
        if(card != null) card.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, group.alpha);
    }

    void OnPickedUp(ArenaPickup pickup, CarHealth car)
    {
        if(car != playerHealth) return;

        string text;
        switch(pickup.type){
            case ArenaPickup.PickupType.Health: text = Loc.F("pickup.health", Mathf.RoundToInt(pickup.amount * 100f)); break;
            case ArenaPickup.PickupType.Nitro: text = Loc.F("pickup.nitro", pickup.amount); break;
            case ArenaPickup.PickupType.MachineGun: text = Loc.F("pickup.ammo", pickup.amount); break;
            case ArenaPickup.PickupType.Mines: text = Loc.F("pickup.mines", pickup.amount); break;
            default: text = Loc.F("pickup.jump", pickup.amount); break;
        }
        ShowToast(text, ArenaPickup.ColorOf(pickup.type));
    }

    void OnCarDamaged(CarHealth victim, CarHealth attacker, float amount)
    {
        if(victim != playerHealth || damageFlash == null || leaderboardScreen != null) return;
        float alpha = Mathf.Clamp(0.12f + amount / Mathf.Max(1f, victim.maxHealth), 0.12f, 0.42f);
        damageFlash.color = new Color(1f, 0.12f, 0.04f, Mathf.Max(damageFlash.color.a, alpha));
        damageFlash.enabled = true;
    }

    void OnCarDied(CarHealth victim, CarHealth killer)
    {
        if(training != null) return;
        scoreDirty = true;
        nextRadarUpdate = 0f;
        if(playerHealth == null || leaderboardScreen != null) return;
        if(victim == playerHealth){
            streak = 0;
            TouchControls.ResetAll();
        }else if(killer == playerHealth){
            streak++;
            bestStreak = Mathf.Max(bestStreak, streak);
            string target = Loc.CarName(victim.name).ToUpper();
            ShowToast(streak > 1 ? Loc.F("toast.streak", streak, target) : Loc.F("toast.you_destroyed", target), AccentColor);
        }
    }

    void ShowToast(string message, Color color)
    {
        RectTransform rect = Panel("Toast", toastRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(520f, 54f));
        rect.pivot = new Vector2(0.5f, 1f);

        RectTransform stripe = Img("Stripe", rect, RoundedSprite(), color).rectTransform;
        stripe.anchorMin = new Vector2(0f, 0f);
        stripe.anchorMax = new Vector2(0f, 1f);
        stripe.pivot = new Vector2(0f, 0.5f);
        stripe.offsetMin = new Vector2(8f, 10f);
        stripe.offsetMax = new Vector2(14f, -10f);

        TMP_Text text = Txt("Text", rect, message, 24, color, TextAlignmentOptions.Center);
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(22f, 3f);
        text.rectTransform.offsetMax = new Vector2(-18f, -3f);
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = 24f;
        text.fontStyle = FontStyles.Bold;
        text.characterSpacing = 3f;

        var toast = new Toast{ rect = rect, group = rect.gameObject.AddComponent<CanvasGroup>() };
        toasts.Insert(0, toast);
        if(toasts.Count > 4){
            Destroy(toasts[4].rect.gameObject);
            toasts.RemoveAt(4);
        }
    }

    void UpdateToasts()
    {
        for(int i = toasts.Count - 1; i >= 0; i--){
            Toast toast = toasts[i];
            toast.age += Time.deltaTime;
            if(toast.age > 3f){
                Destroy(toast.rect.gameObject);
                toasts.RemoveAt(i);
                continue;
            }
            toast.group.alpha = Mathf.Min(Mathf.Clamp01(toast.age * 6f), Mathf.Clamp01((3f - toast.age) * 2f));
            float targetY = -i * 62f;
            Vector2 pos = toast.rect.anchoredPosition;
            pos.y = Mathf.Lerp(pos.y, targetY, Time.deltaTime * 12f);
            toast.rect.anchoredPosition = pos;
            toast.rect.localScale = Vector3.one * Mathf.Lerp(1.15f, 1f, Mathf.Clamp01(toast.age * 5f));
        }
    }

    // ------------------------------------------------------------------ helpers

    static string KeyName(KeyCode key)
    {
        switch(key){
            case KeyCode.LeftControl: case KeyCode.RightControl: return "CTRL";
            case KeyCode.LeftShift: case KeyCode.RightShift: return "SHIFT";
            case KeyCode.Space: return "SPACE";
            case KeyCode.Mouse0: return Loc.T("key.lmb");
            case KeyCode.Mouse1: return Loc.T("key.rmb");
            default: return key.ToString().ToUpper();
        }
    }

    static RectTransform NewRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
    {
        var go = new GameObject(objectName, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }

    static RectTransform Panel(string objectName, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        RectTransform rect = NewRect(objectName, parent, anchor, anchor, pivot, position, size);
        Image bg = rect.gameObject.AddComponent<Image>();
        bg.sprite = RoundedSprite();
        bg.type = UnityEngine.UI.Image.Type.Sliced;
        bg.color = PanelColor;
        bg.raycastTarget = false;
        return rect;
    }

    static Image Img(string objectName, Transform parent, Sprite sprite, Color color)
    {
        var go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        if(sprite == roundedSprite && sprite != null) image.type = UnityEngine.UI.Image.Type.Sliced;
        return image;
    }

    static TMP_Text Txt(string objectName, Transform parent, string value, float size, Color color, TextAlignmentOptions alignment, TMP_FontAsset font = null)
    {
        var go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if(font != null) text.font = font;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }

    // Спрайты рисуются процедурно один раз - в проекте не нужно хранить картинки для UI.
    static Sprite RoundedSprite()
    {
        if(roundedSprite == null){
            const int size = 64;
            const float radius = 18f;
            roundedSprite = MakeSprite(size, (x, y) => {
                float dx = Mathf.Max(Mathf.Abs(x - size * 0.5f) - (size * 0.5f - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y - size * 0.5f) - (size * 0.5f - radius), 0f);
                return Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
            }, new Vector4(24f, 24f, 24f, 24f));
        }
        return roundedSprite;
    }

    static Sprite CircleSprite()
    {
        if(circleSprite == null){
            const int size = 256;
            circleSprite = MakeSprite(size, (x, y) => {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(size * 0.5f, size * 0.5f));
                return Mathf.Clamp01(size * 0.5f - 1f - d + 0.5f);
            }, Vector4.zero);
        }
        return circleSprite;
    }

    static Sprite RingSprite()
    {
        if(ringSprite == null){
            const int size = 256;
            ringSprite = MakeSprite(size, (x, y) => {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(size * 0.5f, size * 0.5f));
                float outer = size * 0.5f - 1f, inner = outer - 12f;
                return Mathf.Clamp01(Mathf.Min(outer - d, d - inner) + 0.5f);
            }, Vector4.zero);
        }
        return ringSprite;
    }

    // Треугольник остриём вверх - повёрнутый по направлению, он и есть стрелка.
    static Sprite TriangleSprite()
    {
        if(triangleSprite == null){
            const int size = 64;
            Vector2 a = new Vector2(size * 0.5f, size - 3f), b = new Vector2(4f, 4f), c = new Vector2(size - 4f, 4f);
            triangleSprite = MakeSprite(size, (x, y) => {
                Vector2 p = new Vector2(x, y);
                float d = Mathf.Min(EdgeDistance(p, a, b), Mathf.Min(EdgeDistance(p, b, c), EdgeDistance(p, c, a)));
                return Mathf.Clamp01(d + 0.5f);
            }, Vector4.zero);
        }
        return triangleSprite;
    }

    // Знаковое расстояние от точки до ребра треугольника (положительное - внутри при обходе против часовой).
    static float EdgeDistance(Vector2 p, Vector2 from, Vector2 to)
    {
        Vector2 edge = (to - from).normalized;
        Vector2 normal = new Vector2(edge.y, -edge.x);
        return -Vector2.Dot(p - from, normal);
    }

    static Sprite MakeSprite(int size, System.Func<float, float, float> alpha, Vector4 border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false){ wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var pixels = new Color32[size * size];
        for(int y = 0; y < size; y++){
            for(int x = 0; x < size; x++){
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha(x + 0.5f, y + 0.5f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }
}
