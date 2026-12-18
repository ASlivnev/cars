using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Качество картинки под устройство. ArenaHUD добавляет компонент сам.
// На телефоне сразу облегчённый режим: 3D рисуется в меньшем разрешении (интерфейс - в полном),
// тени ближе, дальние кварталы прячутся в пыльной дымке и не рисуются. Дальше по ходу боя: если
// кадров стабильно мало - отключаем тени и снижаем разрешение в несколько этапов.
// Для повышения нужен длительный запас FPS. Ступень
// помнится до перезапуска игры (смена языка и "играть снова" перезагружают сцену).
public class AdaptiveQuality : MonoBehaviour
{
    const int MaxLevel = 3;
    const float MeasureSeconds = 2f;

    // Ступень на всю игру: 0 - как настроено в проекте.
    static int level;
    static bool mobilePreset;
    static bool lowPower;
    public static bool Lightweight => lowPower || mobilePreset || level >= 1;
    Camera worldCamera;
    float farClip, fogStart, fogEnd;
    static bool originalsSaved;
    static float originalScale, originalShadowDistance;

    UniversalRenderPipelineAsset asset;
    Light sun;
    LightShadows sunShadows;
    float measuredTime, settleTime;
    int measuredFrames;
    int fastWindows;
    float cameraDistance;

    void Start()
    {
        int cores = SystemInfo.processorCount;
        lowPower = cores > 0 && cores <= 4;
        worldCamera = Camera.main;
        if(worldCamera != null) farClip = worldCamera.farClipPlane;
        fogStart = RenderSettings.fogStartDistance;
        fogEnd = RenderSettings.fogEndDistance;
        asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        CameraFollow follow = FindAnyObjectByType<CameraFollow>();
        cameraDistance = follow != null ? follow.offset.magnitude : 0f;
        if(asset != null && !originalsSaved){
            originalsSaved = true;
            originalScale = asset.renderScale;
            originalShadowDistance = asset.shadowDistance;
        }
        sun = RenderSettings.sun;
        if(sun == null){
            foreach(Light light in FindObjectsByType<Light>(FindObjectsSortMode.None)){
                if(light.type == LightType.Directional){ sun = light; break; }
            }
        }
        if(sun != null) sunShadows = sun.shadows;

        // Тип устройства площадка сообщает после инициализации (PlatformBridge).
        PlatformBridge.WhenReady(() => {
            if(this == null) return;
            mobilePreset = PlatformBridge.IsMobileDevice || Application.isMobilePlatform;
            Apply();
        });
    }

    void OnDestroy()
    {
        // Ассет рендера общий для всего проекта - в редакторе изменения иначе остались бы в файле.
        if(asset != null && originalsSaved){
            asset.renderScale = originalScale;
            asset.shadowDistance = originalShadowDistance;
        }
    }

    void Apply()
    {
        bool noShadows = lowPower || level >= 1;
        if(asset != null){
            float scale = mobilePreset ? Mathf.Min(originalScale, 0.7f) : Mathf.Min(originalScale, 0.85f);
            if(level >= 1) scale *= 0.83f;
            if(level >= 2) scale *= 0.85f;
            if(level >= 3) scale *= 0.9f;
            asset.renderScale = Mathf.Max(0.45f, scale);
            // Дальность URP отсчитывается от камеры, не от машины.
            float margin = mobilePreset ? 10f : 18f;
            asset.shadowDistance = noShadows ? 0f : cameraDistance + margin;
        }
        if(sun != null) sun.shadows = noShadows ? LightShadows.None : sunShadows;

        // Телефон: дымка гуще, дальше неё камера не рисует - меньше домов в кадре.
        float range = level >= 2 ? 155f : noShadows ? 195f : mobilePreset ? 255f : farClip;
        if(worldCamera != null) worldCamera.farClipPlane = Mathf.Min(farClip, range);
        if(RenderSettings.fog && RenderSettings.fogMode == FogMode.Linear){
            RenderSettings.fogEndDistance = Lightweight ? Mathf.Min(fogEnd, range - 10f) : fogEnd;
            RenderSettings.fogStartDistance = Lightweight ? Mathf.Min(fogStart, 80f) : fogStart;
        }
        settleTime = 1f;
        fastWindows = 0;
        measuredTime = 0f;
        measuredFrames = 0;
    }

    void Update()
    {
        if(!PlatformBridge.Ready) return;
        // Меряем только сам бой: на экране выбора, в паузе, после раунда и в фоне - нет.
        ArenaRound round = ArenaRound.Instance;
        bool fighting = Time.timeScale > 0f && Application.isFocused && (round == null || (!round.AwaitingPlayerSelection && !round.IsOver));
        if(!fighting){
            measuredTime = 0f;
            measuredFrames = 0;
            fastWindows = 0;
            return;
        }
        float dt = Time.unscaledDeltaTime;
        if(settleTime > 0f){ settleTime -= dt; return; }
        if(dt > 0.5f) return;   // разовый рывок (загрузка, реклама) - не показатель

        measuredTime += dt;
        measuredFrames++;
        if(measuredTime < MeasureSeconds) return;

        float fps = measuredFrames / measuredTime;
        measuredTime = 0f;
        measuredFrames = 0;
        fastWindows = fps >= 55f ? fastWindows + 1 : 0;
        if(level > 0 && fastWindows >= 8){
            level--;
            Apply();
        }else if(level < MaxLevel && fps < (mobilePreset ? 28f : 45f)){
            level++;
            Debug.Log("AdaptiveQuality: " + fps.ToString("0") + " FPS - ступень " + level);
            Apply();
        }
    }
}
