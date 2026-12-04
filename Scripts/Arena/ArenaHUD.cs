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
    };
    [Tooltip("Дистанция (м), соответствующая краю радара. Враги дальше рисуются на краю, полупрозрачными")]
    public float radarRange = 160f;

    static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.78f);
    static readonly Color AccentColor = new Color(1f, 0.62f, 0.16f);
    static readonly Color DimTextColor = new Color(1f, 1f, 1f, 0.55f);

    class EnemyEntry
    {
        public PrometeoCarController car;
        public CarHealth health;
        public Color color;
        public RectTransform radarArrow;
        public Image radarImage;
        public RectTransform marker;
        public RectTransform rowHealthFill;
        public TMP_Text rowName;
        public TMP_Text rowFrags;
        public CanvasGroup rowGroup;
        public bool wasDead;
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
    WeaponSlot nitroSlot, gunsSlot, minesSlot, jumpSlot;

    RectTransform healthFill, healthTrail;
    Image healthFillImage;
    TMP_Text healthValue;
    float trailRatio = 1f;

    Image speedArc;
    TMP_Text speedValue;
    RectTransform radarPlayer;
    RectTransform radarRoot;
    TMP_Text enemiesLeftText;
    RectTransform scoreboard;
    RectTransform toastRoot;
    RectTransform markersRoot;
    TMP_Text playerFragsText;
    int lastPlayerFrags;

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

        BuildCanvas();
        BuildEndScreens();
        EnsureEventSystem();

        // GameManager сам выключит эти экраны в своём Start() и включит в конце матча.
        gameManager = FindAnyObjectByType<GameManager>();
        if(gameManager != null){
            gameManager.winUI = winScreen;
            gameManager.loseUI = loseScreen;
        }

        ArenaPickup.PickedUp += OnPickedUp;
    }

    void OnDestroy()
    {
        ArenaPickup.PickedUp -= OnPickedUp;
    }

    // Машины регистрируются в PrometeoCarController.AllCars в OnEnable - к Start() все уже там.
    void Start()
    {
        int colorIndex = 0;
        foreach(PrometeoCarController car in PrometeoCarController.AllCars){
            if(car == null) continue;
            CarRole role = car.GetComponent<CarRole>();
            if(role != null && role.isPlayer && playerCar == null){
                playerCar = car;
                continue;
            }
            var entry = new EnemyEntry{ car = car, health = car.GetComponent<CarHealth>(), color = enemyColors[colorIndex++ % enemyColors.Length] };
            enemies.Add(entry);
        }

        if(playerCar != null){
            playerHealth = playerCar.GetComponent<CarHealth>();
            playerNitro = playerCar.GetComponent<CarNitro>();
            playerGuns = playerCar.GetComponent<CarMachineGuns>();
            playerMines = playerCar.GetComponent<CarMineDropper>();
            playerJump = playerCar.GetComponent<CarJumpBooster>();
        }

        BuildScoreboard();
        BuildRadarArrows();
        BuildWeaponSlots();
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
        canvasGo.AddComponent<GraphicRaycaster>();
        canvasRect = (RectTransform)canvasGo.transform;

        // Метки над врагами - самым нижним слоем, чтобы не перекрывать панели.
        markersRoot = NewRect("Enemy Markers", canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        BuildHealthPanel();
        BuildSpeedometer();
        BuildRadar();

        toastRoot = NewRect("Toasts", canvasRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(700f, 300f));

        TMP_Text hint = Txt("Controls Hint", canvasRect, "СТРЕЛКИ — ЕЗДА    ПРОБЕЛ — РУЧНИК", 15, DimTextColor, TextAlignmentOptions.Center);
        Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 148f), new Vector2(700f, 24f));
        hint.characterSpacing = 4f;
    }

    void BuildHealthPanel()
    {
        RectTransform panel = Panel("Health Panel", canvasRect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 30f), new Vector2(430f, 104f));

        TMP_Text label = Txt("Label", panel, "ПРОЧНОСТЬ", 17, DimTextColor, TextAlignmentOptions.TopLeft);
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

        TMP_Text units = Txt("Units", root, "КМ/Ч", 16, DimTextColor, TextAlignmentOptions.Center);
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

        TMP_Text label = Txt("Label", radarRoot, "РАДАР", 13, DimTextColor, TextAlignmentOptions.Center);
        Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(120f, 20f));
        label.characterSpacing = 6f;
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

    void BuildScoreboard()
    {
        const float rowHeight = 32f;
        float height = 64f + rowHeight * (enemies.Count + (playerCar != null ? 1 : 0)) + 10f;
        scoreboard = Panel("Scoreboard", canvasRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -30f), new Vector2(380f, height));

        TMP_Text title = Txt("Title", scoreboard, "СОПЕРНИКИ", 17, DimTextColor, TextAlignmentOptions.TopLeft);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -16f), new Vector2(200f, 24f));
        title.characterSpacing = 6f;

        enemiesLeftText = Txt("Left", scoreboard, "", 34, AccentColor, TextAlignmentOptions.TopRight, numberFontAsset);
        Place(enemiesLeftText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -6f), new Vector2(150f, 44f));

        TMP_Text fragsHeader = Txt("Frags Header", scoreboard, "ФРАГИ", 12, DimTextColor, TextAlignmentOptions.Right);
        Place(fragsHeader.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -46f), new Vector2(80f, 16f));

        float y = -64f;
        if(playerCar != null){
            RectTransform row = NewRect("Row You", scoreboard, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, rowHeight));
            Image icon = Img("Icon", row, CircleSprite(), Color.white);
            Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(32f, 0f), new Vector2(12f, 12f));
            TMP_Text name = Txt("Name", row, "ВЫ · " + playerCar.name, 19, Color.white, TextAlignmentOptions.Left);
            Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(220f, rowHeight));
            name.fontStyle = FontStyles.Bold;
            playerFragsText = Txt("Frags", row, "0", 26, AccentColor, TextAlignmentOptions.Right, numberFontAsset);
            Place(playerFragsText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(60f, rowHeight));
            y -= rowHeight;
        }

        foreach(EnemyEntry e in enemies){
            RectTransform row = NewRect("Row " + e.car.name, scoreboard, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, rowHeight));
            e.rowGroup = row.gameObject.AddComponent<CanvasGroup>();

            Image icon = Img("Icon", row, TriangleSprite(), e.color);
            Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(32f, 0f), new Vector2(14f, 16f));

            e.rowName = Txt("Name", row, e.car.name, 19, Color.white, TextAlignmentOptions.Left);
            Place(e.rowName.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(170f, rowHeight));

            RectTransform barBg = Img("Health Bg", row, RoundedSprite(), new Color(1f, 1f, 1f, 0.1f)).rectTransform;
            Place(barBg, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(222f, 0f), new Vector2(76f, 8f));
            e.rowHealthFill = Img("Health", barBg, RoundedSprite(), e.color).rectTransform;
            Stretch(e.rowHealthFill);

            e.rowFrags = Txt("Frags", row, "0", 26, Color.white, TextAlignmentOptions.Right, numberFontAsset);
            Place(e.rowFrags.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(60f, rowHeight));
            y -= rowHeight;
        }
    }

    void BuildWeaponSlots()
    {
        RectTransform bar = NewRect("Weapons", canvasRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(4 * 150f + 3 * 14f, 104f));

        nitroSlot = WeaponSlotUI(bar, 0, "НИТРО", KeyName(playerNitro != null ? playerNitro.activateKey : KeyCode.Q), ArenaPickup.ColorOf(ArenaPickup.PickupType.Nitro));
        gunsSlot = WeaponSlotUI(bar, 1, "ПУЛЕМЁТ", KeyName(playerGuns != null ? playerGuns.fireKey : KeyCode.LeftControl), ArenaPickup.ColorOf(ArenaPickup.PickupType.MachineGun));
        minesSlot = WeaponSlotUI(bar, 2, "МИНЫ", KeyName(playerMines != null ? playerMines.dropKey : KeyCode.F), ArenaPickup.ColorOf(ArenaPickup.PickupType.Mines));
        jumpSlot = WeaponSlotUI(bar, 3, "ПРЫЖОК", KeyName(playerJump != null ? playerJump.activateKey : KeyCode.R), ArenaPickup.ColorOf(ArenaPickup.PickupType.Jump));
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
        winScreen = EndScreen("Win Screen", "ПОБЕДА", new Color(1f, 0.82f, 0.25f), out winSubtitle);
        loseScreen = EndScreen("Lose Screen", "ПОРАЖЕНИЕ", new Color(1f, 0.3f, 0.25f), out loseSubtitle);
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
        Button btn = button.gameObject.AddComponent<Button>();
        ColorBlock colors = btn.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        btn.colors = colors;
        btn.onClick.AddListener(() => { if(gameManager != null) gameManager.RestartScene(); });

        TMP_Text label = Txt("Label", button, "ИГРАТЬ СНОВА", 26, new Color(0.08f, 0.08f, 0.1f), TextAlignmentOptions.Center);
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
        if(cam == null) cam = Camera.main;

        UpdateHealth();
        UpdateSpeed();
        UpdateWeapons();
        UpdateEnemies();
        UpdateToasts();
        UpdateEndScreens();
    }

    void UpdateHealth()
    {
        if(playerHealth == null) return;
        float ratio = Mathf.Clamp01(playerHealth.currentHealth / playerHealth.maxHealth);

        healthFill.anchorMax = new Vector2(ratio, 1f);
        healthFillImage.color = ratio > 0.5f
            ? Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(0.3f, 0.95f, 0.45f), (ratio - 0.5f) * 2f)
            : Color.Lerp(new Color(1f, 0.22f, 0.2f), new Color(1f, 0.85f, 0.2f), ratio * 2f);

        // Белый "след" урона догоняет заливку с задержкой - видно, сколько только что сняли.
        trailRatio = ratio > trailRatio ? ratio : Mathf.MoveTowards(trailRatio, ratio, Time.deltaTime * 0.35f);
        healthTrail.anchorMax = new Vector2(trailRatio, 1f);

        healthValue.text = Mathf.CeilToInt(playerHealth.currentHealth).ToString();
        healthValue.color = ratio < 0.3f ? Color.Lerp(Color.white, new Color(1f, 0.3f, 0.25f), Mathf.PingPong(Time.time * 3f, 1f)) : Color.white;
    }

    void UpdateSpeed()
    {
        if(playerCar == null) return;
        float speed = Mathf.Abs(playerCar.carSpeed);
        float maxShown = Mathf.Max(120f, playerCar.GetMaxSpeed() * 1.4f);
        speedArc.fillAmount = Mathf.Lerp(speedArc.fillAmount, 0.75f * Mathf.Clamp01(speed / maxShown), Time.deltaTime * 10f);
        speedArc.color = playerNitro != null && playerNitro.IsBoosting ? ArenaPickup.ColorOf(ArenaPickup.PickupType.Nitro) : AccentColor;
        speedValue.text = Mathf.RoundToInt(speed).ToString();
    }

    void UpdateWeapons()
    {
        // Бонус может добавить оружие, которого у машины не было, - подхватываем его.
        if(playerCar != null){
            if(playerNitro == null) playerNitro = playerCar.GetComponent<CarNitro>();
            if(playerMines == null) playerMines = playerCar.GetComponent<CarMineDropper>();
            if(playerJump == null) playerJump = playerCar.GetComponent<CarJumpBooster>();
        }

        UpdateSlot(nitroSlot, playerNitro, playerNitro != null ? playerNitro.UsesLeft : 0);
        UpdateSlot(gunsSlot, playerGuns, playerGuns != null ? playerGuns.ammoLeft : 0);
        UpdateSlot(minesSlot, playerMines, playerMines != null ? playerMines.minesLeft : 0);
        UpdateSlot(jumpSlot, playerJump, playerJump != null ? playerJump.UsesLeft : 0);
    }

    void UpdateSlot(WeaponSlot slot, Behaviour weapon, int value)
    {
        if(slot == null) return;
        bool available = weapon != null && weapon.enabled;

        if(slot.lastValue >= 0 && value > slot.lastValue) slot.pulse = 1f;
        slot.lastValue = value;

        slot.count.text = available ? value.ToString() : "—";
        slot.group.alpha = available && value > 0 ? 1f : 0.4f;

        slot.pulse = Mathf.MoveTowards(slot.pulse, 0f, Time.deltaTime * 2.5f);
        slot.root.localScale = Vector3.one * (1f + 0.12f * slot.pulse);
        slot.accent.color = Color.Lerp(slot.color, Color.white, slot.pulse);
    }

    void UpdateEnemies()
    {
        int alive = 0;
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

        int playerFrags = playerCar != null ? FragBoard.GetFrags(playerCar.name) : 0;

        foreach(EnemyEntry e in enemies){
            bool dead = e.car == null || (e.health != null && e.health.isDead);
            if(!dead) alive++;

            if(dead && !e.wasDead){
                e.wasDead = true;
                string carName = e.car != null ? e.car.name : "Соперник";
                if(playerFrags > lastPlayerFrags) ShowToast("ВЫ УНИЧТОЖИЛИ " + carName.ToUpper(), AccentColor);
                else ShowToast(carName.ToUpper() + " УНИЧТОЖЕН", e.color);
            }

            if(e.car != null){
                e.rowFrags.text = FragBoard.GetFrags(e.car.name).ToString();
            }
            float hp = dead || e.health == null ? 0f : Mathf.Clamp01(e.health.currentHealth / e.health.maxHealth);
            e.rowHealthFill.anchorMax = new Vector2(hp, 1f);
            e.rowGroup.alpha = dead ? 0.35f : 1f;
            e.rowName.fontStyle = dead ? FontStyles.Strikethrough : FontStyles.Normal;

            UpdateRadarArrow(e, dead, playerPos, screenUp, screenRight);
            UpdateMarker(e, dead);
        }

        lastPlayerFrags = playerFrags;
        if(playerFragsText != null) playerFragsText.text = playerFrags.ToString();
        enemiesLeftText.text = alive + " / " + enemies.Count;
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

        float t = Mathf.Clamp01(distance / radarRange);
        float radius = Mathf.Lerp(26f, 100f, t);
        e.radarArrow.anchoredPosition = dir * radius;
        e.radarArrow.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
        e.radarArrow.localScale = Vector3.one * Mathf.Lerp(1.35f, 0.85f, t);

        Color c = e.color;
        c.a = distance > radarRange ? 0.55f : 1f;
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
            winSubtitle.text = "Арена зачищена. Ваших фрагов: " + frags;
            FadeIn(winScreen);
        }
        if(loseScreen.activeSelf){
            loseSubtitle.text = "Ваша машина уничтожена. Осталось соперников: " + alive;
            FadeIn(loseScreen);
        }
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
            case ArenaPickup.PickupType.Health: text = "+" + Mathf.RoundToInt(pickup.amount * 100f) + "% ПРОЧНОСТИ"; break;
            case ArenaPickup.PickupType.Nitro: text = "+" + pickup.amount + " НИТРО"; break;
            case ArenaPickup.PickupType.MachineGun: text = "+" + pickup.amount + " ПАТРОНОВ"; break;
            case ArenaPickup.PickupType.Mines: text = "+" + pickup.amount + " МИНЫ"; break;
            default: text = "+" + pickup.amount + " ПРЫЖОК"; break;
        }
        ShowToast(text, ArenaPickup.ColorOf(pickup.type));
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
            case KeyCode.Mouse0: return "ЛКМ";
            case KeyCode.Mouse1: return "ПКМ";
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
