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
