using UnityEngine;
using UnityEngine.AI;

// Подключает заранее запечённый NavMesh арены (его строит Tools > Arena > Build Ruined City).
// Свой компонент вместо NavMeshSurface: NavMesh запекается под размер машины (радиус агента
// carRadius), а не под стандартного агента-человека - иначе маршруты срезали бы углы зданий
// впритирку и машины цеплялись бы за них. EnemyCarAI находит этот NavMesh сам через
// NavMesh.CalculatePath.
public class ArenaNavMesh : MonoBehaviour
{
    public NavMeshData navMeshData;

    NavMeshDataInstance instance;

    void OnEnable()
    {
        if(navMeshData != null){
            instance = NavMesh.AddNavMeshData(navMeshData);
        }
    }

    void OnDisable()
    {
        instance.Remove();
    }
}
