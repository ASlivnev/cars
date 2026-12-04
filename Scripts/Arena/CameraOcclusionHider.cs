using System.Collections.Generic;
using UnityEngine;

// Повесить на камеру (рядом с CameraFollow). Камера висит высоко и далеко от машины, поэтому в
// городе здания между ней и игроком закрывали бы обзор. Каждый кадр ищем объекты на слоях
// occluderLayers между камерой и машиной игрока и переводим их рендереры в режим ShadowsOnly -
// сам меш не рисуется, но тень от здания на дороге остаётся. Как только здание перестаёт мешать,
// возвращаем ему исходный режим. Материалы не трогаем - не нужны прозрачные шейдеры.
[RequireComponent(typeof(CameraFollow))]
public class CameraOcclusionHider : MonoBehaviour
{
    [Tooltip("Слои, объекты на которых прячутся, если закрывают машину (по умолчанию Obstacles)")]
    public LayerMask occluderLayers = 1 << 6;
    [Tooltip("Радиус луча от камеры к машине - чем больше, тем шире 'окно' вокруг машины")]
    public float sphereRadius = 3f;

    CameraFollow follow;
    readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> hidden = new Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
    readonly HashSet<Renderer> occludingNow = new HashSet<Renderer>();
    readonly List<Renderer> toRestore = new List<Renderer>();

    void Awake()
    {
        follow = GetComponent<CameraFollow>();
    }

    void LateUpdate()
    {
        occludingNow.Clear();

        if(follow.carTransform != null){
            Vector3 target = follow.carTransform.position + Vector3.up;
            Vector3 toTarget = target - transform.position;
            float distance = toTarget.magnitude - sphereRadius;

            if(distance > 0f){
                RaycastHit[] hits = Physics.SphereCastAll(transform.position, sphereRadius, toTarget.normalized, distance, occluderLayers, QueryTriggerInteraction.Ignore);
                foreach(RaycastHit hit in hits){
                    foreach(Renderer rend in FindOccluderRoot(hit.collider.transform).GetComponentsInChildren<Renderer>()){
                        occludingNow.Add(rend);
                    }
                }
            }
        }

        foreach(Renderer rend in occludingNow){
            if(rend == null || hidden.ContainsKey(rend)) continue;
            hidden[rend] = rend.shadowCastingMode;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        toRestore.Clear();
        foreach(var pair in hidden){
            if(!occludingNow.Contains(pair.Key)) toRestore.Add(pair.Key);
        }
        foreach(Renderer rend in toRestore){
            if(rend != null) rend.shadowCastingMode = hidden[rend];
            hidden.Remove(rend);
        }
    }

    // Коллайдер может висеть на одной из частей модели - поднимаемся по иерархии, пока родитель на
    // том же слое препятствий, и прячем здание целиком. Группы-контейнеры в сцене лежат на слое
    // Default, поэтому подъём останавливается на корне префаба, а не прячет весь город.
    Transform FindOccluderRoot(Transform start)
    {
        Transform current = start;
        while(current.parent != null && (occluderLayers.value & (1 << current.parent.gameObject.layer)) != 0){
            current = current.parent;
        }
        return current;
    }
}
