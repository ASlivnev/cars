using UnityEngine;

// Мигающий огонёк на мине (MineModelBuilder): видно, что на дороге взведённая мина.
public class MineBlink : MonoBehaviour
{
    public float period = 0.6f;
    public float onShare = 0.35f;
    float offset;

    void Awake() => offset = Random.value * period;

    void Update()
    {
        bool on = Mathf.Repeat(Time.time + offset, period) < period * onShare;
        transform.localScale = Vector3.one * (on ? 1f : 0.001f);
    }
}
