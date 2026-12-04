using System.Collections.Generic;
using UnityEngine;

// "Глушилка" (Jammer): вокруг машины - поле помех radius метров. Соперник внутри не может включить
// нитро, стрелять, ставить мины, прыгать и применять спецспособность, а уже идущие форсаж и
// способность обрываются. Ядовитое облако "Вонючки" в поле тоже не действует. Сама глушилка своим
// оружием пользуется как обычно. Проверку IsJammed делает каждое оружие при срабатывании.
// Чужие способности (магнит, сирена) на машины в поле - и на саму глушилку - тоже не действуют
// (Shields, CarAbility.EnemiesWithin): поле работает и как щит от них.
// Граница поля - голубое кольцо на земле, от машины к нему расходятся волны помех.
public class JammerAura : MonoBehaviour
{
    public float radius = 15f;

    public static readonly Color JamColor = new Color(0.25f, 0.95f, 1f);
    static readonly List<JammerAura> Active = new List<JammerAura>();

    CarHealth health;
    LineRenderer edge, wave;
    const int Segments = 72;

    void Awake()
    {
        health = GetComponent<CarHealth>();
        edge = CreateRing("Jammer Edge", 0.18f);
        wave = CreateRing("Jammer Wave", 0.12f);
    }

    void OnEnable() => Active.Add(this);
    void OnDisable() => Active.Remove(this);

    bool Working => health == null || !health.isDead;

    // Заглушена ли машина: в поле чужой живой глушилки.
    public static bool IsJammed(Component car)
    {
        if(car == null || Active.Count == 0) return false;
        Transform root = car.transform.root;
        Vector3 position = root.position;
        foreach(JammerAura jammer in Active){
            if(jammer == null || !jammer.Working || jammer.transform.root == root) continue;
            Vector3 offset = position - jammer.transform.position;
            offset.y = 0f;
            if(offset.sqrMagnitude <= jammer.radius * jammer.radius) return true;
        }
        return false;
    }

    // Машина в поле любой живой глушилки, включая собственное, - чужие способности её не достают.
    public static bool Shields(Component car)
    {
        if(car == null || Active.Count == 0) return false;
        Vector3 position = car.transform.root.position;
        foreach(JammerAura jammer in Active){
            if(jammer == null || !jammer.Working) continue;
            Vector3 offset = position - jammer.transform.position;
            offset.y = 0f;
            if(offset.sqrMagnitude <= jammer.radius * jammer.radius) return true;
        }
        return false;
    }

    void LateUpdate()
    {
        bool working = Working;
        edge.enabled = wave.enabled = working;
        if(!working) return;

        // Кольца лежат на земле горизонтально, как бы ни наклонялась машина.
        Vector3 center = transform.position;
        edge.transform.rotation = wave.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        float ground = center.y - 0.35f;
        float pulse = 0.55f + 0.25f * Mathf.Sin(Time.time * 6f);
        SetRing(edge, center, ground, radius, pulse);

        float t = Mathf.Repeat(Time.time * 0.8f, 1f);
        SetRing(wave, center, ground, radius * t, 0.6f * (1f - t));
    }

    void SetRing(LineRenderer ring, Vector3 center, float y, float r, float alpha)
    {
        for(int i = 0; i < Segments; i++){
            float a = i * Mathf.PI * 2f / Segments;
            ring.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * r, y, center.z + Mathf.Sin(a) * r));
        }
        Color c = JamColor;
        c.a = alpha;
        ring.startColor = ring.endColor = c;
    }

    static Material ringMaterial;

    LineRenderer CreateRing(string name, float width)
    {
        if(ringMaterial == null) ringMaterial = new Material(Shader.Find("Sprites/Default"));
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = Segments;
        line.widthMultiplier = width;
        line.sharedMaterial = ringMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.alignment = LineAlignment.TransformZ;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        return line;
    }
}
