using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Собирает играбельные машины из моделей Meshy (Assets/Arena/Cars/Models/*.glb):
// Tools > Arena > Build Meshy Cars (вызывается и из RuinedCityBuilder.BuildAll).
//
// Модель Meshy (Smart Topology) - один меш, но из отдельных несвязанных частей. Колёса находятся
// автоматически: это части у самого низа модели, круглые в профиле, по одной группе в каждом
// углу. Они вырезаются в отдельные меши с центром на оси - и становятся настоящими колёсами,
// которые крутит и поворачивает PrometeoCarController. Всё остальное - кузов.
//
// Физика, оружие, звуки и эффекты берутся у машины-донора (существующий префаб): кузов донора
// заменяется новым, WheelCollider переставляются точно в центры колёс Meshy под их радиус.
public static class MeshyCarBuilder
{
    const string ModelsDir = "Assets/Arena/Cars/Models";
    const string GeneratedDir = "Assets/Arena/Cars/Generated";
    const string PrefabsDir = "Assets/Prefabs";

    public class CarDef
    {
        public string name;
        public string donor;
        public float length;            // длина машины в метрах
        public bool flip = true;        // модели Meshy после импорта смотрят назад (-Z) - разворачиваем на 180
        public bool autoOrient = true;  // длинную сторону модели - вдоль Z (у самолёта размах крыльев больше длины - выключено)
        public float colliderWidth;     // ширина коллайдера кузова, 0 - по габаритам (у самолёта - только фюзеляж)
        public bool gunsOnWings;        // пулемёты под крыльями, а не на передних крыльях машины
        public bool kamikaze;           // добавить KamikazeCar - уникальная механика самолёта
        public System.Type ability;     // особая способность (CarAbility): магнит, лёд...
        public bool toxic;              // ядовитое облако (ToxicAura): соседи заражаются
        public bool jammer;             // поле помех (JammerAura): соседи не могут пользоваться оружием
        public bool broadside;          // пулемёты в бортах дулом вбок (фрегат, CarMachineGuns.broadside)
        public bool turretGun;          // один пулемёт в башне (на верху модели) вместо двух
        public bool removeTurretBarrel; // вырезать из модели ствол пушки башни (там стоит пулемёт)
        public bool keepGunPlacement;   // пулемёты расставлены вручную в префабе - пересборка их не двигает
        public bool vampire;            // вампиризм (VampireDrain): часть нанесённого урона лечит
        public bool spikedRear;         // колючая корма (SpikedRear): таранящий сзади сам получает урон
    }

    // Доноры - копии исходных префабов машин проекта (Prefabs/Donors): физика, звуки, эффекты и
    // оружие берутся оттуда, а сами исходные машины тоже пересобраны из моделей Meshy - чтобы у
    // всех была одинаковая детализация (~3000 треугольников) и стиль.
    const string SportDonor = "Donors/SportCarDonor", TruckDonor = "Donors/TruckCarDonor",
        SmallDonor = "Donors/SmallCarDonor", LadaDonor = "Donors/LadaCarDonor";

    public static readonly CarDef[] Cars = {
        // бывшие машины проекта - по своим же донорам
        new CarDef{ name = "SportCar", donor = SportDonor, length = 5.4f },
        new CarDef{ name = "LadaCar", donor = LadaDonor, length = 4.3f },
        new CarDef{ name = "SmallCar", donor = SmallDonor, length = 2.9f },
        new CarDef{ name = "CadillacCar", donor = "Donors/CadillacCarDonor", length = 5.0f },
        new CarDef{ name = "TruckCar", donor = TruckDonor, length = 5.4f },
        new CarDef{ name = "LowRider", donor = "Donors/LowRiderDonor", length = 5.6f },
        new CarDef{ name = "F1Car", donor = "Donors/F1CarDonor", length = 5.0f, keepGunPlacement = true },
        // машины Meshy
        new CarDef{ name = "Interceptor", donor = SportDonor, length = 4.9f },
        new CarDef{ name = "Bukhanka", donor = TruckDonor, length = 4.4f },
        new CarDef{ name = "Zaporozhets", donor = SmallDonor, length = 3.7f },
        new CarDef{ name = "Kamikaze", donor = SportDonor, length = 5.5f, autoOrient = false, colliderWidth = 1.6f, gunsOnWings = true, kamikaze = true },
        new CarDef{ name = "Rampage", donor = TruckDonor, length = 5.6f, spikedRear = true },
        new CarDef{ name = "Magnetron", donor = TruckDonor, length = 6.4f, ability = typeof(MagnetAbility) },
        new CarDef{ name = "Frosty", donor = LadaDonor, length = 4.8f, ability = typeof(IceTrailAbility) },
        new CarDef{ name = "Vampulance", donor = TruckDonor, length = 4.5f, ability = typeof(SirenAbility), vampire = true },
        new CarDef{ name = "Stinker", donor = TruckDonor, length = 6.0f, toxic = true },
        new CarDef{ name = "Jammer", donor = TruckDonor, length = 5.4f, jammer = true },
        new CarDef{ name = "Frigate", donor = TruckDonor, length = 6.0f, broadside = true, keepGunPlacement = true },
        new CarDef{ name = "Bronevik", donor = TruckDonor, length = 5.8f, turretGun = true, removeTurretBarrel = true, keepGunPlacement = true },
    };

    [MenuItem("Tools/Arena/Build Meshy Cars")]
    public static void BuildAll()
    {
        Directory.CreateDirectory(GeneratedDir);
        AssetDatabase.Refresh();
        foreach(CarDef def in Cars){
            Build(def);
        }
        AssetDatabase.SaveAssets();
    }

    public static string PrefabPath(CarDef def) => PrefabsDir + "/" + def.name + ".prefab";

    class Island
    {
        public List<int> triangles = new List<int>();
        public Bounds bounds;
        public bool hasBounds;
    }

    class Wheel
    {
        public HashSet<int> triangles = new HashSet<int>();
        public Bounds bounds;
    }

    static GameObject Build(CarDef def)
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsDir + "/" + def.name + ".glb");
        GameObject donor = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/" + def.donor + ".prefab");
        if(model == null || donor == null){
            Debug.LogWarning($"MeshyCarBuilder: нет модели {def.name}.glb или донора {def.donor} - машина пропущена");
            return null;
        }

        MeshFilter sourceFilter = model.GetComponentInChildren<MeshFilter>();
        Mesh source = sourceFilter.sharedMesh;
        Material material = ConvertMaterial(sourceFilter.GetComponent<MeshRenderer>().sharedMaterial, def.name);

        // --- вершины модели в "машинных" осях: длинная сторона вдоль Z, перед - +Z
        Vector3[] rawVerts = source.vertices;
        Vector3[] rawNormals = source.normals;
        Vector2[] uvs = source.uv;
        int[] tris = source.triangles;

        Matrix4x4 node = sourceFilter.transform.localToWorldMatrix;
        Bounds rawBounds = TransformedBounds(rawVerts, node);
        Quaternion orient = Quaternion.identity;
        if(def.kamikaze){
            // Самолёт: размах крыльев больше длины, поэтому фюзеляж - более КОРОТКАЯ горизонтальная ось.
            if(rawBounds.size.z > rawBounds.size.x) orient = Quaternion.Euler(0f, 90f, 0f);
        }else if(def.autoOrient && rawBounds.size.x > rawBounds.size.z){
            orient = Quaternion.Euler(0f, 90f, 0f);
        }
        if(def.flip) orient = Quaternion.Euler(0f, 180f, 0f) * orient;

        Vector3[] verts, normals;
        Bounds all;
        List<Island> islands;
        Wheel propeller = null;
        TransformModel(rawVerts, rawNormals, Matrix4x4.Rotate(orient) * node, out verts, out normals, out all);
        islands = FindIslands(verts, tris);
        if(def.kamikaze){
            // Нос самолёта - там, где пропеллер. Не нашёлся спереди - разворачиваем модель.
            propeller = FindPropeller(islands, all);
            if(propeller == null){
                orient = Quaternion.Euler(0f, 180f, 0f) * orient;
                TransformModel(rawVerts, rawNormals, Matrix4x4.Rotate(orient) * node, out verts, out normals, out all);
                islands = FindIslands(verts, tris);
                propeller = FindPropeller(islands, all);
            }
        }
        float scale = def.length / all.size.z;

        // --- колёса: все четыре, или только передняя пара (шасси самолёта: два колеса спереди и
        // маленькое хвостовое по центру - его заменяет невидимая задняя пара коллайдеров)
        // У самолёта габаритная ширина - размах крыльев, колёса шасси ближе к центру в долях от неё.
        Wheel[] wheels = FindWheels(islands, all, def.gunsOnWings ? 0.05f : 0.15f, out List<Wheel> extraWheels); // FL, FR, RL, RR, могут быть null
        bool frontFound = wheels[0] != null && wheels[1] != null;
        bool allFound = frontFound && wheels[2] != null && wheels[3] != null;
        int realWheels = allFound ? 4 : frontFound ? 2 : 0;
        var cutTriangles = new HashSet<int>();
        for(int i = 0; i < realWheels; i++) cutTriangles.UnionWith(wheels[i].triangles);
        foreach(Wheel w in extraWheels) cutTriangles.UnionWith(w.triangles);
        if(realWheels < 4){
            Debug.LogWarning($"MeshyCarBuilder: у {def.name} выделено колёс: {realWheels} из 4 - остальные коллайдеры колёс будут невидимыми");
        }

        if(propeller != null) cutTriangles.UnionWith(propeller.triangles);
        if(def.removeTurretBarrel){
            int removed = 0;
            foreach(Island barrel in FindTurretBarrel(islands, all)){ cutTriangles.UnionWith(barrel.triangles); removed++; }
            Debug.Log($"MeshyCarBuilder: {def.name} - деталей ствола башни вырезано: {removed}");
        }

        // --- донор
        // Ручная расстановка пулемётов из текущего префаба - вернём её после пересборки.
        Dictionary<string, (Vector3 pos, Quaternion rot)> manualGuns = def.keepGunPlacement ? ReadGunPlacement(PrefabPath(def)) : null;

        var car = (GameObject)PrefabUtility.InstantiatePrefab(donor);
        PrefabUtility.UnpackPrefabInstance(car, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        car.name = def.name;
        CarRole carRole = car.GetComponent<CarRole>();
        if(carRole != null) carRole.isPlayer = false; // соперник, а не машина игрока, как у донора
        car.transform.position = Vector3.zero;
        car.transform.rotation = Quaternion.identity;
        PrometeoCarController controller = car.GetComponent<PrometeoCarController>();
        WheelCollider[] colliders = { controller.frontLeftCollider, controller.frontRightCollider, controller.rearLeftCollider, controller.rearRightCollider };
        GameObject[] oldWheelMeshes = { controller.frontLeftMesh, controller.frontRightMesh, controller.rearLeftMesh, controller.rearRightMesh };

        // Центры колёс донора в покое, в осях машины.
        var donorCenters = new Vector3[4];
        for(int i = 0; i < 4; i++) donorCenters[i] = RestWheelCenter(colliders[i], car.transform);

        // Сдвиг кузова: центр найденных колёс Meshy совпадает с центром тех же колёс донора. Если
        // колёс нет совсем - низ модели ставится на уровень низа колёс донора.
        Vector3 offset;
        if(realWheels > 0){
            Vector3 meshMean = Vector3.zero, donorMean = Vector3.zero;
            for(int i = 0; i < realWheels; i++){
                meshMean += wheels[i].bounds.center * scale;
                donorMean += donorCenters[i];
            }
            offset = (donorMean - meshMean) / realWheels;
            if(realWheels == 2){
                // По Z ставим середину машины, а не передние колёса на место передних колёс донора.
                offset.z = -all.center.z * scale;
            }
        }else{
            float donorBottom = (donorCenters[0].y + donorCenters[1].y + donorCenters[2].y + donorCenters[3].y) / 4f - colliders[0].radius;
            offset = new Vector3(0f, donorBottom - all.min.y * scale, -all.center.z * scale);
        }
        offset.x = -all.center.x * scale;

        RemoveDonorBody(car, controller, oldWheelMeshes);

        // --- кузов
        Mesh bodyMesh = BuildMesh(def.name + "_Body", verts, normals, uvs, tris, t => !cutTriangles.Contains(t), Vector3.zero, scale);
        var body = new GameObject("CarBody");
        body.layer = car.layer;
        body.transform.SetParent(car.transform, false);
        body.transform.localPosition = offset;
        body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
        body.AddComponent<MeshRenderer>().sharedMaterial = material;
        // Коробка по габаритам кузова: выпуклая оболочка детального меша не укладывается в лимит
        // PhysX (256 граней) и получается обрезанной. Чуть уже кузова - чтобы зеркала и бамперы
        // не цеплялись за углы зданий. У самолёта - только по фюзеляжу, крылья проходят насквозь.
        BoxCollider bodyCollider = body.AddComponent<BoxCollider>();
        Bounds mb = bodyMesh.bounds;
        // Низ коллайдера - не ниже осей колёс: на земле машину держат только WheelCollider. Иначе у
        // моделей с колёсами, слитыми с кузовом (шасси самолёта), коробка лежала бы на асфальте и
        // тормозила трением - машина не могла сдвинуться с места.
        float wheelAxleLocal = (donorCenters[0].y + donorCenters[1].y + donorCenters[2].y + donorCenters[3].y) / 4f - offset.y;
        if(realWheels > 0) wheelAxleLocal = wheels[0].bounds.center.y * scale;
        float bottom = Mathf.Max(mb.min.y, wheelAxleLocal);
        Vector3 colliderSize = new Vector3(mb.size.x * 0.94f, mb.max.y - bottom, mb.size.z * 0.98f);
        if(def.colliderWidth > 0f) colliderSize.x = def.colliderWidth;
        bodyCollider.center = new Vector3(def.colliderWidth > 0f ? 0f : mb.center.x, (bottom + mb.max.y) * 0.5f, mb.center.z);
        bodyCollider.size = colliderSize;

        CarDeformation deformation = car.GetComponent<CarDeformation>();
        if(deformation != null) deformation.bodyMeshFilter = body.GetComponent<MeshFilter>();

        // --- колёса: найденные - свои меши с WheelCollider в их центрах, недостающие - невидимые
        string[] names = { "FrontLeftWheel", "FrontRightWheel", "RearLeftWheel", "RearRightWheel" };
        var newWheels = new GameObject[4];
        float frontRadius = 0.35f;
        for(int i = 0; i < 4; i++){
            var wheelGo = new GameObject(names[i]);
            wheelGo.layer = car.layer;
            wheelGo.transform.SetParent(car.transform, false);
            newWheels[i] = wheelGo;

            if(i < realWheels){
                // Колесо Meshy вырезано из кузова; на его место - стандартное колесо проекта нужного
                // размера (у сгенерированных колёс "грязная" текстура и форма).
                Wheel w = wheels[i];
                Vector3 carCenter = w.bounds.center * scale + offset;
                wheelGo.transform.localPosition = carCenter;
                float radius = Mathf.Max(w.bounds.size.y, w.bounds.size.z) * 0.5f * scale;
                AddStandardWheel(wheelGo.transform, names[i], radius, w.bounds.size.x * scale);
                if(i == 0) frontRadius = radius;
                PlaceWheelCollider(colliders[i], carCenter, radius, car.transform);
            }else if(realWheels == 2){
                // Задняя пара под хвостом самолёта, на высоте передних колёс - машина едет ровно.
                Vector3 front = newWheels[i - 2].transform.localPosition;
                float tailZ = (all.min.z + all.size.z * 0.15f) * scale + offset.z;
                Vector3 carCenter = new Vector3(Mathf.Sign(front.x) * 0.6f, front.y, tailZ);
                wheelGo.transform.localPosition = carCenter;
                PlaceWheelCollider(colliders[i], carCenter, frontRadius, car.transform);
            }else{
                wheelGo.transform.position = colliders[i].transform.position;
            }
        }
        // Лишние колёса (средняя ось) - тоже стандартные, неподвижные, на кузове.
        foreach(Wheel w in extraWheels){
            var extra = new GameObject("ExtraWheel");
            extra.layer = car.layer;
            extra.transform.SetParent(body.transform, false);
            extra.transform.localPosition = w.bounds.center * scale;
            bool left = w.bounds.center.x < all.center.x;
            AddStandardWheel(extra.transform, left ? "RearLeftWheel" : "RearRightWheel", Mathf.Max(w.bounds.size.y, w.bounds.size.z) * 0.5f * scale, w.bounds.size.x * scale);
        }

        controller.frontLeftMesh = newWheels[0];
        controller.frontRightMesh = newWheels[1];
        controller.rearLeftMesh = newWheels[2];
        controller.rearRightMesh = newWheels[3];
        MoveRearEffects(controller, newWheels, colliders);

        // --- пропеллер: отдельный меш, крутится PropellerSpin
        if(propeller != null){
            Vector3 center = propeller.bounds.center;
            Mesh propMesh = BuildMesh(def.name + "_Propeller", verts, normals, uvs, tris, t => propeller.triangles.Contains(t), center, scale);
            var prop = new GameObject("Propeller");
            prop.layer = car.layer;
            prop.transform.SetParent(body.transform, false);
            prop.transform.localPosition = center * scale;
            prop.AddComponent<MeshFilter>().sharedMesh = propMesh;
            prop.AddComponent<MeshRenderer>().sharedMaterial = material;
            prop.AddComponent<PropellerSpin>();
        }

        float ground = RestWheelCenter(colliders[2], car.transform).y - colliders[2].radius;
        FitGunsAndMines(car, bodyMesh, offset, def.gunsOnWings, ground, ground + frontRadius * 2f);
        if(manualGuns != null) ApplyGunPlacement(car, manualGuns);
        else if(def.broadside) PlaceBroadsideGuns(car, bodyMesh, offset, ground + frontRadius * 2f);
        // Пулемёт в башне: при ручной расстановке (keepGunPlacement) не двигаем - только убираем
        // второй ствол.
        if(def.turretGun) PlaceTurretGun(car, bodyMesh, offset, manualGuns == null);

        if(def.ability != null && car.GetComponent(def.ability) == null) car.AddComponent(def.ability);
        if(def.spikedRear && car.GetComponent<SpikedRear>() == null) car.AddComponent<SpikedRear>();
        if(def.vampire && car.GetComponent<VampireDrain>() == null) car.AddComponent<VampireDrain>();
        if(def.toxic && car.GetComponent<ToxicAura>() == null) car.AddComponent<ToxicAura>();
        if(def.jammer && car.GetComponent<JammerAura>() == null) car.AddComponent<JammerAura>();

        if(def.kamikaze && car.GetComponent<KamikazeCar>() == null){
            car.AddComponent<KamikazeCar>();
        }

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(car, PrefabPath(def));
        Object.DestroyImmediate(car);
        Debug.Log($"MeshyCarBuilder: {def.name} собран (донор {def.donor}, колёс выделено {realWheels}{(def.kamikaze ? ", пропеллер " + (propeller != null ? "выделен" : "не найден") : "")})");
        return prefab;
    }

    // ------------------------------------------------------------------ бортовые пулемёты

    // Фрегат: пулемёты в бортах посередине корпуса, над колёсами, дулом наружу - левый влево,
    // правый вправо. Казённая часть утоплена в борт, ствол торчит из него, как пушка из порта.
    static void PlaceBroadsideGuns(GameObject car, Mesh body, Vector3 offset, float wheelTop)
    {
        Bounds b = body.bounds;
        b.center += offset;
        Vector3[] vertices = body.vertices;
        float gunY = wheelTop + 0.45f;
        float midZ = b.center.z;

        foreach(string name in new[]{ "LeftGun", "RigthRun" }){
            Transform gun = FindChild(car.transform, name);
            if(gun == null) continue;
            float side = name == "LeftGun" ? -1f : 1f;
            MeshFilter filter = gun.GetComponent<MeshFilter>();
            float halfLength = filter != null ? GunBounds(filter).extents.z : 0.5f;

            float edge = 0f;
            foreach(Vector3 v in vertices){
                Vector3 p = v + offset;
                if(Mathf.Abs(p.y - gunY) > 0.2f || Mathf.Abs(p.z - midZ) > 0.5f) continue;
                edge = Mathf.Max(edge, p.x * side);
            }
            if(edge <= 0f) edge = b.extents.x;

            gun.rotation = car.transform.rotation * Quaternion.Euler(0f, side * 90f, 0f);
            Vector3 center = filter != null ? car.transform.InverseTransformPoint(GunBounds(filter).center) : gun.localPosition;
            Vector3 target = new Vector3(side * (edge + 0.1f), gunY, midZ);
            gun.position += car.transform.TransformVector(target - center);
            Debug.Log($"MeshyCarBuilder: {car.name} - бортовой пулемёт {name} в {target.ToString("F2")}, длина {halfLength * 2f:F2}");
        }
    }

    // ------------------------------------------------------------------ пулемёт в башне

    // Башня - верх модели: 97-й процентиль высоты (антенна выше и тоньше - в счёт не идёт), её
    // центр и передний край - по вершинам в верхних 0.3 м. Левый ствол ставится в башню дулом
    // вперёд, правый убирается.
    static void PlaceTurretGun(GameObject car, Mesh body, Vector3 offset, bool move)
    {
        Vector3[] vertices = body.vertices;
        var ys = new List<float>(vertices.Length);
        foreach(Vector3 v in vertices) ys.Add(v.y + offset.y);
        ys.Sort();
        float top = ys[(int)((ys.Count - 1) * 0.97f)];

        Vector3 sum = Vector3.zero;
        int count = 0;
        float frontZ = float.MinValue;
        foreach(Vector3 v in vertices){
            Vector3 p = v + offset;
            if(p.y < top - 0.3f || p.y > top + 0.05f) continue;
            sum += p; count++;
            frontZ = Mathf.Max(frontZ, p.z);
        }
        if(count == 0) return;
        Vector3 center = sum / count;

        Transform left = FindChild(car.transform, "LeftGun");
        Transform right = FindChild(car.transform, "RigthRun");
        CarMachineGuns guns = car.GetComponent<CarMachineGuns>();
        if(left == null) return;

        if(move){
            Bounds gunBounds = GunBounds(left.GetComponent<MeshFilter>());
            Vector3 gunLocal = car.transform.InverseTransformPoint(gunBounds.center);
            Vector3 target = new Vector3(center.x, top - 0.12f, frontZ + 0.15f - gunBounds.extents.z);
            left.position += car.transform.TransformVector(target - gunLocal);
        }

        if(right != null) right.gameObject.SetActive(false);
        if(guns != null) guns.rightGunPoint = null;
    }

    // Ствол пушки башни - длинные тонкие детали вдоль машины в верхней части модели (антенна
    // тоже тонкая, но вертикальная - не подходит). Модель Meshy разбита на отдельные детали, ствол
    // обычно - одна-две из них (труба, дульный тормоз).
    static List<Island> FindTurretBarrel(List<Island> islands, Bounds all)
    {
        var result = new List<Island>();
        foreach(Island island in islands){
            Bounds b = island.bounds;
            bool high = b.min.y > all.min.y + all.size.y * 0.55f;
            float thick = Mathf.Max(b.size.x, b.size.y);
            bool alongCar = b.size.z > thick * 3f && b.size.z > all.size.z * 0.06f;
            bool forward = b.center.z > all.center.z - all.size.z * 0.1f;
            if(high && alongCar && forward) result.Add(island);
        }
        // Дульный тормоз, кольца - мелкие детали на самом стволе.
        var extra = new List<Island>();
        foreach(Island barrel in result){
            Bounds region = barrel.bounds;
            region.Expand(new Vector3(0.02f, 0.02f, 0.02f) * all.size.y);
            foreach(Island island in islands){
                if(result.Contains(island) || extra.Contains(island)) continue;
                if(region.Contains(island.bounds.min) && region.Contains(island.bounds.max)) extra.Add(island);
            }
        }
        result.AddRange(extra);
        return result;
    }

    // ------------------------------------------------------------------ ручная расстановка пулемётов

    static readonly string[] GunTransforms = { "Guns", "LeftGun", "RigthRun" };

    static Dictionary<string, (Vector3 pos, Quaternion rot)> ReadGunPlacement(string prefabPath)
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if(existing == null) return null;
        var result = new Dictionary<string, (Vector3, Quaternion)>();
        foreach(string n in GunTransforms){
            Transform t = FindChild(existing.transform, n);
            if(t != null) result[n] = (t.localPosition, t.localRotation);
        }
        return result.Count > 0 ? result : null;
    }

    static void ApplyGunPlacement(GameObject car, Dictionary<string, (Vector3 pos, Quaternion rot)> placement)
    {
        foreach(var pair in placement){
            Transform t = FindChild(car.transform, pair.Key);
            if(t != null) t.SetLocalPositionAndRotation(pair.Value.pos, pair.Value.rot);
        }
    }

    // ------------------------------------------------------------------ стандартные колёса

    // Колёса берутся из префаба машины проекта (меши Prometheus: у левых и правых колёс
    // свои, зеркальные), центр меша - в оси колеса, ось - вдоль X.
    const string StandardWheelsPrefab = PrefabsDir + "/Donors/SportCarDonor.prefab";

    static void AddStandardWheel(Transform wheel, string wheelName, float radius, float width)
    {
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(StandardWheelsPrefab);
        Transform src = source != null ? FindChild(source.transform, wheelName) : null;
        MeshFilter srcFilter = src != null ? src.GetComponent<MeshFilter>() : null;
        if(srcFilter == null || srcFilter.sharedMesh == null){
            Debug.LogWarning("MeshyCarBuilder: нет стандартного колеса " + wheelName + " в " + StandardWheelsPrefab);
            return;
        }
        Mesh mesh = srcFilter.sharedMesh;
        Bounds mb = mesh.bounds;
        float diameter = Mathf.Max(mb.size.y, mb.size.z);
        float k = radius * 2f / diameter;
        // Ширина - по колесу Meshy, но в разумных пропорциях к диаметру.
        float kx = Mathf.Clamp(width, radius * 0.5f, radius * 1.2f) / mb.size.x;

        var tire = new GameObject("Tire");
        tire.layer = wheel.gameObject.layer;
        tire.transform.SetParent(wheel, false);
        tire.transform.localScale = new Vector3(kx, k, k);
        tire.transform.localPosition = -Vector3.Scale(mb.center, tire.transform.localScale);
        tire.AddComponent<MeshFilter>().sharedMesh = mesh;
        tire.AddComponent<MeshRenderer>().sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
    }

    // ------------------------------------------------------------------ анализ меша

    static void TransformModel(Vector3[] rawVerts, Vector3[] rawNormals, Matrix4x4 toCar, out Vector3[] verts, out Vector3[] normals, out Bounds all)
    {
        verts = new Vector3[rawVerts.Length];
        normals = new Vector3[rawVerts.Length];
        for(int i = 0; i < verts.Length; i++){
            verts[i] = toCar.MultiplyPoint3x4(rawVerts[i]);
            normals[i] = rawNormals.Length == verts.Length ? toCar.MultiplyVector(rawNormals[i]).normalized : Vector3.up;
        }
        all = new Bounds(verts[0], Vector3.zero);
        foreach(Vector3 v in verts) all.Encapsulate(v);
    }

    static Bounds TransformedBounds(Vector3[] verts, Matrix4x4 m)
    {
        Bounds b = new Bounds(m.MultiplyPoint3x4(verts[0]), Vector3.zero);
        foreach(Vector3 v in verts) b.Encapsulate(m.MultiplyPoint3x4(v));
        return b;
    }

    // Связные части меша. Вершины на швах UV продублированы, поэтому связность считается по
    // совпадающим позициям, а не по индексам.
    static List<Island> FindIslands(Vector3[] verts, int[] tris)
    {
        var weld = new int[verts.Length];
        var keys = new Dictionary<Vector3Int, int>();
        for(int i = 0; i < verts.Length; i++){
            Vector3Int k = Vector3Int.RoundToInt(verts[i] * 10000f);
            if(!keys.TryGetValue(k, out int id)){ id = keys.Count; keys[k] = id; }
            weld[i] = id;
        }

        var parent = new int[keys.Count];
        for(int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int x){ while(parent[x] != x){ parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        void Union(int a, int b){ a = Find(a); b = Find(b); if(a != b) parent[a] = b; }

        for(int t = 0; t < tris.Length; t += 3){
            Union(weld[tris[t]], weld[tris[t + 1]]);
            Union(weld[tris[t]], weld[tris[t + 2]]);
        }

        var byRoot = new Dictionary<int, Island>();
        for(int t = 0; t < tris.Length / 3; t++){
            int root = Find(weld[tris[t * 3]]);
            if(!byRoot.TryGetValue(root, out Island island)){ island = new Island(); byRoot[root] = island; }
            island.triangles.Add(t);
            for(int k = 0; k < 3; k++){
                Vector3 v = verts[tris[t * 3 + k]];
                if(!island.hasBounds){ island.bounds = new Bounds(v, Vector3.zero); island.hasBounds = true; }
                else island.bounds.Encapsulate(v);
            }
        }
        return new List<Island>(byRoot.Values);
    }

    // Колесо - части у самого низа модели, сбоку от центра, примерно круглые в профиле (высота
    // близка к длине по Z). В каждом из четырёх углов берётся самая крупная такая часть, и к ней
    // добавляются все мелкие части внутри её габаритов (диск, колпак, ступица).
    static Wheel[] FindWheels(List<Island> islands, Bounds all, float sideFraction) => FindWheels(islands, all, sideFraction, out _);

    // extras - остальные колёса сверх четырёх (средняя ось грузовика): их тоже вырезаем из кузова.
    static Wheel[] FindWheels(List<Island> islands, Bounds all, float sideFraction, out List<Wheel> extras)
    {
        float h = all.size.y, w = all.size.x;
        var candidates = new List<Island>();
        foreach(Island island in islands){
            Bounds b = island.bounds;
            bool low = b.min.y < all.min.y + h * 0.12f;
            bool sized = b.size.y > h * 0.15f && b.size.y < h * 0.65f;
            bool round = b.size.z > b.size.y * 0.6f && b.size.z < b.size.y * 1.6f;
            bool side = Mathf.Abs(b.center.x - all.center.x) > w * sideFraction;
            bool notWholeLength = b.size.z < all.size.z * 0.4f;
            if(low && sized && round && side && notWholeLength) candidates.Add(island);
        }

        var wheels = new Wheel[4];
        for(int q = 0; q < 4; q++){
            bool front = q < 2, left = q % 2 == 0;
            Island best = null;
            foreach(Island c in candidates){
                bool cFront = c.bounds.center.z > all.center.z;
                bool cLeft = c.bounds.center.x < all.center.x;
                if(cFront != front || cLeft != left) continue;
                if(best == null || c.bounds.size.y > best.bounds.size.y) best = c;
            }
            if(best != null) wheels[q] = GrowPart(best, islands, h);
        }

        extras = new List<Wheel>();
        float sumD = 0f, minY = 0f;
        int found = 0;
        foreach(Wheel wheel in wheels){
            if(wheel == null) continue;
            sumD += wheel.bounds.size.y; minY += wheel.bounds.min.y; found++;
        }
        if(found < 4) return wheels;
        float meanD = sumD / found;
        minY /= found;
        foreach(Island c in candidates){
            // Только настоящие колёса: того же диаметра и на той же высоте, что найденные четыре.
            if(Mathf.Abs(c.bounds.size.y - meanD) > meanD * 0.25f) continue;
            if(Mathf.Abs(c.bounds.min.y - minY) > meanD * 0.2f) continue;
            bool taken = false;
            foreach(Wheel wheel in wheels){
                if(wheel != null && wheel.bounds.Intersects(c.bounds)){ taken = true; break; }
            }
            foreach(Wheel extra in extras){
                if(extra.bounds.Intersects(c.bounds)){ taken = true; break; }
            }
            if(!taken) extras.Add(GrowPart(c, islands, h));
        }
        return wheels;
    }

    // Деталь целиком: найденная часть плюс все мелкие части внутри её габаритов (диск, колпак,
    // ступица у колеса; кок и лопасти у пропеллера).
    static Wheel GrowPart(Island seed, List<Island> islands, float h)
    {
        var part = new Wheel{ bounds = seed.bounds };
        Bounds region = seed.bounds;
        region.Expand(new Vector3(0.02f, 0.02f, 0.02f) * h);
        foreach(Island island in islands){
            if(island == seed || (region.Contains(island.bounds.min) && region.Contains(island.bounds.max))){
                part.triangles.UnionWith(island.triangles);
                part.bounds.Encapsulate(island.bounds);
            }
        }
        return part;
    }

    // Пропеллер - самые передние части по центру носа, плоские вдоль оси (тонкие по Z) и
    // заметного диаметра.
    static Wheel FindPropeller(List<Island> islands, Bounds all)
    {
        Island best = null;
        foreach(Island island in islands){
            Bounds b = island.bounds;
            bool atNose = b.max.z > all.max.z - all.size.z * 0.06f;
            bool centered = Mathf.Abs(b.center.x - all.center.x) < all.size.x * 0.05f;
            bool flat = b.size.z < all.size.z * 0.08f;
            bool wide = Mathf.Max(b.size.x, b.size.y) > all.size.y * 0.3f;
            if(atNose && centered && flat && wide && (best == null || b.size.x > best.bounds.size.x)) best = island;
        }
        return best != null ? GrowPart(best, islands, all.size.y) : null;
    }

    static Mesh BuildMesh(string meshName, Vector3[] verts, Vector3[] normals, Vector2[] uvs, int[] tris, System.Func<int, bool> include, Vector3 pivot, float scale)
    {
        var remap = new Dictionary<int, int>();
        var outVerts = new List<Vector3>();
        var outNormals = new List<Vector3>();
        var outUvs = new List<Vector2>();
        var outTris = new List<int>();
        for(int t = 0; t < tris.Length / 3; t++){
            if(!include(t)) continue;
            for(int k = 0; k < 3; k++){
                int index = tris[t * 3 + k];
                if(!remap.TryGetValue(index, out int n)){
                    n = outVerts.Count;
                    remap[index] = n;
                    outVerts.Add((verts[index] - pivot) * scale);
                    outNormals.Add(normals[index]);
                    outUvs.Add(uvs.Length == verts.Length ? uvs[index] : Vector2.zero);
                }
                outTris.Add(n);
            }
        }

        var mesh = new Mesh{ name = meshName };
        if(outVerts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(outVerts);
        mesh.SetNormals(outNormals);
        mesh.SetUVs(0, outUvs);
        mesh.SetTriangles(outTris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        // Ассет обновляется на месте (тот же GUID) - ссылки в сцене и префабах не рвутся.
        string path = GeneratedDir + "/" + meshName + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(existing == null){
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        EditorUtility.CopySerialized(mesh, existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }

    // Материал на стандартном URP Lit с базовой текстурой Meshy (шейдер UnityGLTF в этом проекте
    // рисовался розовым, см. RuinedCityBuilder).
    static Material ConvertMaterial(Material source, string carName)
    {
        string path = GeneratedDir + "/Mat_" + carName + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if(mat == null){
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = lit;
        mat.shaderKeywords = new string[0];
        Texture baseMap = source != null && source.HasProperty("baseColorTexture") ? source.GetTexture("baseColorTexture") : source != null ? source.mainTexture : null;
        mat.SetTexture("_BaseMap", baseMap);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Metallic", 0.25f);
        mat.SetFloat("_Smoothness", 0.55f);
        mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ------------------------------------------------------------------ донор

    // Центр колеса в покое: подвеска сжата до targetPosition.
    static Vector3 RestWheelCenter(WheelCollider wc, Transform root)
    {
        Vector3 local = root.InverseTransformPoint(wc.transform.TransformPoint(wc.center));
        float drop = wc.suspensionDistance * (1f - wc.suspensionSpring.targetPosition);
        return local - Vector3.up * drop;
    }

    static void PlaceWheelCollider(WheelCollider wc, Vector3 restCenter, float radius, Transform root)
    {
        float drop = wc.suspensionDistance * (1f - wc.suspensionSpring.targetPosition);
        Vector3 local = restCenter + Vector3.up * drop - wc.center;
        wc.transform.position = root.TransformPoint(local);
        wc.radius = radius;
    }

    // Убираем кузов донора: все меши, кроме оружия, эффектов и колёс, и коллайдеры кузова
    // (выпуклый MeshCollider по старой модели). Старые колёса удаляются - их заменят колёса Meshy.
    static void RemoveDonorBody(GameObject car, PrometeoCarController controller, GameObject[] oldWheels)
    {
        var keep = new HashSet<Transform>();
        foreach(Transform t in car.GetComponentsInChildren<Transform>(true)){
            if(t.name == "Guns" || t.name == "Effects" || t.name == "Sounds"){
                foreach(Transform c in t.GetComponentsInChildren<Transform>(true)) keep.Add(c);
            }
        }

        foreach(MeshCollider mc in car.GetComponentsInChildren<MeshCollider>(true)){
            if(!keep.Contains(mc.transform)) Object.DestroyImmediate(mc);
        }

        foreach(MeshRenderer mr in car.GetComponentsInChildren<MeshRenderer>(true)){
            if(keep.Contains(mr.transform)) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            Object.DestroyImmediate(mr);
            if(mf != null) Object.DestroyImmediate(mf);
        }
        foreach(SkinnedMeshRenderer smr in car.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
            if(!keep.Contains(smr.transform)) Object.DestroyImmediate(smr);
        }
    }

    // Дым из-под колёс и следы шин - к задним колёсам на новом месте.
    static void MoveRearEffects(PrometeoCarController controller, GameObject[] wheels, WheelCollider[] colliders)
    {
        Transform root = controller.transform;
        void Move(Component effect, int wheel){
            if(effect == null) return;
            Vector3 p = root.InverseTransformPoint(effect.transform.position);
            Vector3 w = wheels[wheel].transform.localPosition;
            effect.transform.position = root.TransformPoint(new Vector3(w.x, w.y - colliders[wheel].radius + 0.05f, w.z));
        }
        Move(controller.RLWParticleSystem, 2);
        Move(controller.RRWParticleSystem, 3);
        Move(controller.RLWTireSkid, 2);
        Move(controller.RRWTireSkid, 3);
    }

    // Стволы пулемётов (у доноров это бруски по бокам передней части) ставятся каждый на своё
    // крыло новой машины: по высоте и ширине кузова в передней трети, носом чуть позади бампера.
    // Мины - за задний бампер.
    static void FitGunsAndMines(GameObject car, Mesh body, Vector3 offset, bool onWings, float ground, float wheelTop)
    {
        Bounds b = body.bounds;
        b.center += offset;
        Vector3[] vertices = body.vertices;
        float halfWidth = b.extents.x;

        CarRole role = car.GetComponent<CarRole>();
        if(role != null){
            foreach(GameObject gun in role.hideWhenMachineGunsDisabled){
                if(gun == null) continue;
                MeshFilter gunFilter = gun.GetComponent<MeshFilter>();
                if(gunFilter == null || gunFilter.sharedMesh == null) continue;
                Bounds gunBounds = GunBounds(gunFilter);

                Vector3 gunLocal = car.transform.InverseTransformPoint(gunBounds.center);
                float side = gunLocal.x >= 0f ? 1f : -1f;
                // Модель пулемёта (MachineGunBuilder) ниже куба-держателя: рукоять и короб уходят на
                // ~0.15 м под ось - иначе ствол утопал бы в капоте.
                float gunHalfHeight = Mathf.Max(gunBounds.extents.y, 0.16f);
                float gunHalfLength = gunBounds.extents.z;

                if(onWings){
                    PlaceUnderWing(car, gun, gunBounds, vertices, offset, halfWidth, side);
                    continue;
                }

                // Крепление сбоку: ствол вдоль борта снаружи кузова, вплотную к нему, над колёсами
                // (на уровне пояса кузова - пули идут в корпуса соперников), дуло чуть выступает за
                // передний бампер. Борт ищем по вершинам кузова в полосе высоты и длины ствола.
                float gunY = Mathf.Max(ground + 0.85f, wheelTop + gunHalfHeight + 0.04f);
                float frontZ = float.MinValue;
                foreach(Vector3 v in vertices){
                    Vector3 p = v + offset;
                    if(Mathf.Abs(p.y - gunY) < 0.25f) frontZ = Mathf.Max(frontZ, p.z);
                }
                if(frontZ == float.MinValue) frontZ = b.max.z;
                float gunZ = frontZ + 0.12f - gunHalfLength;
                float edge = 0f;
                foreach(Vector3 v in vertices){
                    Vector3 p = v + offset;
                    if(Mathf.Abs(p.y - gunY) > 0.2f || p.z < gunZ - gunHalfLength || p.z > gunZ + gunHalfLength) continue;
                    edge = Mathf.Max(edge, p.x * side);
                }
                if(edge <= 0f) edge = halfWidth;
                Vector3 target = new Vector3(side * (edge + 0.07f), gunY, gunZ);
                gun.transform.position += car.transform.TransformVector(target - gunLocal);
            }
        }

        Transform mine = FindChild(car.transform, "MineDropPoint");
        if(mine != null){
            mine.position = car.transform.TransformPoint(new Vector3(0f, b.min.y + 0.3f, b.min.z - 0.6f));
        }
    }

    // Самолёт: ствол под крылом дальше стоек шасси, передним концом у передней кромки крыла. Стойки
    // и колёса шасси (низко над землёй) в расчёт высоты крыла не берутся.
    // Габариты ствола в мире - по мешу куба-держателя (его рендерер выключен: вместо куба виден
    // GunModel из MachineGunBuilder, а у выключенного рендерера bounds пустые).
    static Bounds GunBounds(MeshFilter filter)
    {
        Bounds local = filter.sharedMesh.bounds;
        Bounds world = new Bounds(filter.transform.TransformPoint(local.center), Vector3.zero);
        for(int i = 0; i < 8; i++){
            Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            world.Encapsulate(filter.transform.TransformPoint(corner));
        }
        return world;
    }

    static void PlaceUnderWing(GameObject car, GameObject gun, Bounds gunBounds, Vector3[] vertices, Vector3 offset, float halfWidth, float side)
    {
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach(Vector3 v in vertices){ minY = Mathf.Min(minY, v.y + offset.y); maxY = Mathf.Max(maxY, v.y + offset.y); }
        float gearTop = minY + (maxY - minY) * 0.3f;

        var heights = new List<float>();
        float leadingEdge = float.MinValue;
        foreach(Vector3 v in vertices){
            Vector3 p = v + offset;
            float x = p.x * side;
            if(x < halfWidth * 0.4f || x > halfWidth * 0.6f || p.y < gearTop) continue;
            heights.Add(p.y);
            leadingEdge = Mathf.Max(leadingEdge, p.z);
        }
        if(heights.Count == 0) return;
        heights.Sort();
        float underside = heights[(int)((heights.Count - 1) * 0.1f)];

        Vector3 gunLocal = car.transform.InverseTransformPoint(gunBounds.center);
        Vector3 target = new Vector3(side * halfWidth * 0.5f, underside - gunBounds.extents.y, leadingEdge - gunBounds.extents.z * 0.6f);
        gun.transform.position += car.transform.TransformVector(target - gunLocal);
    }

    static Transform FindChild(Transform root, string childName)
    {
        foreach(Transform t in root.GetComponentsInChildren<Transform>(true)){
            if(t.name == childName) return t;
        }
        return null;
    }
}
