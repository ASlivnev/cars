using UnityEngine;
using UnityEngine.EventSystems;

// Состояние экранных кнопок (мобильное управление). Кнопки строит ArenaHUD, читают
// PrometeoCarController и оружие - вместе с клавиатурой, поэтому оба способа работают одновременно.
public static class TouchControls
{
    public enum Tap { Nitro, Mines, Jump, Special }

    // Удерживаемые кнопки.
    public static bool Gas, Reverse, Left, Right, Handbrake, Fire;
    public static bool FireLeft, FireRight;   // бортовые пулемёты фрегата (CarMachineGuns.broadside)

    // Джойстик слева: направление на экране, длина 0..1. Машина едет туда, куда он отклонён.
    public static Vector2 Stick;
    public const float StickDeadZone = 0.25f;
    public static bool StickActive => Stick.sqrMagnitude > StickDeadZone * StickDeadZone;

    static readonly bool[] pendingTaps = new bool[4];

    public static void Press(Tap tap) => pendingTaps[(int)tap] = true;

    // Одноразовое нажатие: true один раз, затем сбрасывается.
    public static bool Consume(Tap tap)
    {
        if(!pendingTaps[(int)tap]) return false;
        pendingTaps[(int)tap] = false;
        return true;
    }

    public static void ResetAll()
    {
        Gas = Reverse = Left = Right = Handbrake = Fire = FireLeft = FireRight = false;
        Stick = Vector2.zero;
        for(int i = 0; i < pendingTaps.Length; i++) pendingTaps[i] = false;
    }
}

// Экранная кнопка "пока держишь": палец вниз - true, вверх или ушёл с кнопки - false.
public class TouchHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public System.Action<bool> onChanged;
    bool held;
    public bool Held => held;

    public void OnPointerDown(PointerEventData eventData) => Set(true);
    public void OnPointerUp(PointerEventData eventData) => Set(false);
    public void OnPointerExit(PointerEventData eventData) => Set(false);
    void OnDisable() => Set(false);

    // TouchControls.ResetAll (пауза, смена шага урока) не должен отпускать кнопку под пальцем.
    void Update()
    {
        if(held) onChanged?.Invoke(true);
    }

    void Set(bool value)
    {
        if(held == value) return;
        held = value;
        if(!keepScale) transform.localScale = Vector3.one * (value ? 0.92f : 1f);
        onChanged?.Invoke(value);
    }

    // Масштаб кнопки задаёт сам HUD (слоты оружия) - кнопка его не трогает.
    public bool keepScale;
}

// Экранная кнопка "нажал": срабатывает в момент касания, не дожидаясь отпускания.
public class TouchTapButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public System.Action onTap;
    public bool Down { get; private set; }

    public void OnPointerDown(PointerEventData eventData)
    {
        Down = true;
        onTap?.Invoke();
    }

    public void OnPointerUp(PointerEventData eventData) => Down = false;
    void OnDisable() => Down = false;
}

// Плавающий джойстик: касание в любом месте зоны ставит туда основание, ручка идёт за пальцем.
// Отпустил - джойстик возвращается на место покоя. Каждое касание EventSystem ведёт отдельно,
// поэтому одновременно можно рулить и жать кнопки справа.
public class TouchJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public RectTransform zone, baseRing, knob;
    public float radius = 120f;
    public System.Action<bool> onHeld;
    Vector2 restPosition;
    bool held;

    public bool Held => held;

    public void SetRest(Vector2 position)
    {
        restPosition = position;
        if(!held) baseRing.anchoredPosition = position;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if(!Local(eventData, out Vector2 local)) return;
        held = true;
        baseRing.anchoredPosition = local;
        Move(eventData);
        onHeld?.Invoke(true);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if(held) Move(eventData);
    }

    public void OnPointerUp(PointerEventData eventData) => Release();
    void OnDisable() => Release();

    // Палец мог стоять неподвижно, пока TouchControls.ResetAll обнулял направление.
    void Update()
    {
        if(held) TouchControls.Stick = knob.anchoredPosition / radius;
    }

    void Release()
    {
        if(!held) return;
        held = false;
        TouchControls.Stick = Vector2.zero;
        knob.anchoredPosition = Vector2.zero;
        baseRing.anchoredPosition = restPosition;
        onHeld?.Invoke(false);
    }

    void Move(PointerEventData eventData)
    {
        if(!Local(eventData, out Vector2 local)) return;
        Vector2 offset = Vector2.ClampMagnitude(local - baseRing.anchoredPosition, radius);
        knob.anchoredPosition = offset;
        TouchControls.Stick = offset / radius;
    }

    bool Local(PointerEventData eventData, out Vector2 local)
    {
        bool ok = RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, eventData.position, eventData.pressEventCamera, out local);
        // Основание привязано к левому нижнему углу зоны.
        local += zone.rect.size * zone.pivot;
        return ok;
    }
}
