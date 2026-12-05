using UnityEngine;

// Объёмный звук арены: рядом - громко, вдали - тихо, дальше MaxDistance - не слышно совсем.
// Слушатель - машина игрока (PlayerAudioListener). В префабах звуки 2D и слышны одинаково громко
// с любого конца карты, поэтому всё, что звучит на арене (машины, мины, гробы, разрушения),
// настраивается здесь. 2D остаются только музыка и звуки интерфейса.
public static class SpatialAudio
{
    public const float MinDistance = 5f;    // ближе - полная громкость
    public const float MaxDistance = 80f;   // дальше - тишина

    // Спад громкости по доле от MaxDistance: быстро падает в первой трети (как в жизни - обратно
    // пропорционально расстоянию), к краю плавно уходит в ноль, а не обрывается.
    static AnimationCurve rolloff;
    static AnimationCurve Rolloff => rolloff ??= new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(MinDistance / MaxDistance, 1f),
        new Keyframe(0.15f, 0.55f),
        new Keyframe(0.3f, 0.25f),
        new Keyframe(0.55f, 0.08f),
        new Keyframe(1f, 0f));

    public static void Apply(AudioSource source)
    {
        if(source == null) return;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.spread = 0f;
        source.minDistance = MinDistance;
        source.maxDistance = MaxDistance;
        source.rolloffMode = AudioRolloffMode.Custom;
        source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff);
    }

    // Все источники объекта и его детей (в том числе выключенных).
    public static void ApplyAll(GameObject root)
    {
        foreach(AudioSource source in root.GetComponentsInChildren<AudioSource>(true)) Apply(source);
    }

    // Разовый звук в точке (вместо AudioSource.PlayClipAtPoint с его 2D-подобным спадом на 500 м).
    public static void PlayAt(AudioClip clip, Vector3 position, float volume = 1f)
    {
        if(clip == null) return;
        var go = new GameObject("One Shot " + clip.name);
        go.transform.position = position;
        AudioSource source = go.AddComponent<AudioSource>();
        Apply(source);
        source.clip = clip;
        source.volume = volume;
        source.Play();
        Object.Destroy(go, clip.length + 0.1f);
    }
}
