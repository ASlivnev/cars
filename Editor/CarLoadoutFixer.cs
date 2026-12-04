using UnityEditor;
using UnityEngine;

// Единый набор оружия для всех машин (Tools > Arena > Ensure Car Weapons, вызывается и из
// RuinedCityBuilder.BuildAll):
//  - все машины изначально вооружены всем: мина 1, пулемёт 30 патронов, нитро 1, прыжок 1
//    (StartMines/StartAmmo/StartNitro/StartJumps), всё оружие включено в CarRole;
//  - стволы пулемётов на модели видны;
//  - у всех есть прыжок (CarJumpBooster). Раньше он был только у LowRider - у TruckCar и других
//    галочка enableJumpBooster стояла, а самого компонента не было, и машина не прыгала.
// Настройки прыжка и его звук копируются с LowRider, чтобы все машины прыгали одинаково.
public static class CarLoadoutFixer
{
    const string ReferencePrefab = "Assets/Prefabs/LowRider.prefab";

    public const int StartMines = 1;
    public const int StartAmmo = 30;
    public const int StartNitro = 1;
    public const int StartJumps = 1;

    [MenuItem("Tools/Arena/Ensure Car Weapons")]
    public static void FixAllPrefabs()
    {
        GameObject reference = AssetDatabase.LoadAssetAtPath<GameObject>(ReferencePrefab);
        CarJumpBooster referenceJump = reference != null ? reference.GetComponent<CarJumpBooster>() : null;
        AudioSource referenceSound = referenceJump != null ? GetJumpSound(referenceJump) : null;

        foreach(string guid in AssetDatabase.FindAssets("t:Prefab", new[]{ "Assets/Prefabs" })){
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(asset == null || asset.GetComponent<PrometeoCarController>() == null) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            bool changed = FixCar(root, referenceJump, referenceSound);
            if(changed){
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("CarLoadoutFixer: " + path + " - оружие приведено к общему набору");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
    }

    // Для машины в сцене: тот же стартовый набор поверх возможных переопределений экземпляра.
    public static void FixSceneCar(GameObject car)
    {
        CarRole role = car.GetComponent<CarRole>();
        if(role == null) return;
        EnableAll(role);
        PrefabUtility.RecordPrefabInstancePropertyModifications(role);
        foreach(Component c in ApplyStartCounts(car)){
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        }
    }

    static void EnableAll(CarRole role)
    {
        role.enableMachineGuns = true;
        role.enableJumpBooster = true;
        role.enableNitro = true;
        role.enableMines = true;
    }

    // Стартовые заряды. Возвращает изменённые компоненты.
    static System.Collections.Generic.List<Component> ApplyStartCounts(GameObject car)
    {
        var changed = new System.Collections.Generic.List<Component>();
        CarMachineGuns guns = car.GetComponent<CarMachineGuns>();
        if(guns != null && guns.maxAmmo != StartAmmo){ guns.maxAmmo = StartAmmo; changed.Add(guns); }
        CarNitro nitro = car.GetComponent<CarNitro>();
        if(nitro != null && nitro.maxUses != StartNitro){ nitro.maxUses = StartNitro; changed.Add(nitro); }
        CarMineDropper mines = car.GetComponent<CarMineDropper>();
        if(mines != null && mines.maxMines != StartMines){ mines.maxMines = StartMines; changed.Add(mines); }
        CarJumpBooster jump = car.GetComponent<CarJumpBooster>();
        if(jump != null && jump.maxUses != StartJumps){ jump.maxUses = StartJumps; changed.Add(jump); }
        return changed;
    }

    static bool FixCar(GameObject root, CarJumpBooster referenceJump, AudioSource referenceSound)
    {
        bool changed = false;

        CarRole role = root.GetComponent<CarRole>();
        if(role != null){
            if(!role.enableMachineGuns || !role.enableJumpBooster || !role.enableNitro || !role.enableMines) changed = true;
            EnableAll(role);

            // У некоторых префабов (SmallCar) список стволов пуст - заполняем его объектами, на
            // которых висят точки выстрела пулемётов. По этому списку CarRole прячет стволы, а
            // MeshyCarBuilder ставит их на крылья новых машин.
            CarMachineGuns guns = root.GetComponent<CarMachineGuns>();
            if((role.hideWhenMachineGunsDisabled == null || role.hideWhenMachineGunsDisabled.Length == 0) && guns != null){
                var barrels = new System.Collections.Generic.List<GameObject>();
                foreach(Transform point in new[]{ guns.leftGunPoint, guns.rightGunPoint }){
                    if(point != null && point.parent != null && point.parent.GetComponent<Renderer>() != null){
                        barrels.Add(point.parent.gameObject);
                    }
                }
                role.hideWhenMachineGunsDisabled = barrels.ToArray();
                changed = true;
            }
            // Ствол и вся цепочка его родителей должны быть включены - у SmallCar была выключена
            // целиком группа Guns, и стволов не было видно даже с включённым пулемётом.
            foreach(GameObject gun in role.hideWhenMachineGunsDisabled){
                for(Transform t = gun != null ? gun.transform : null; t != null && t != root.transform; t = t.parent){
                    if(!t.gameObject.activeSelf){ t.gameObject.SetActive(true); changed = true; }
                }
            }
        }

        CarJumpBooster jump = root.GetComponent<CarJumpBooster>();
        if(jump == null){
            jump = root.AddComponent<CarJumpBooster>();
            if(referenceJump != null){
                jump.activateKey = referenceJump.activateKey;
                jump.jumpHeightInBodies = referenceJump.jumpHeightInBodies;
                jump.bodyHeight = referenceJump.bodyHeight;
                jump.maxUses = referenceJump.maxUses;
            }
            changed = true;
        }

        if(GetJumpSound(jump) == null){
            Transform sounds = root.transform.Find("Sounds");
            var soundGo = new GameObject("CarSpring");
            soundGo.transform.SetParent(sounds != null ? sounds : root.transform, false);
            AudioSource source = soundGo.AddComponent<AudioSource>();
            if(referenceSound != null){
                EditorUtility.CopySerialized(referenceSound, source);
            }else{
                source.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sounds/CarSpring.mp3");
                source.playOnAwake = false;
            }
            SetJumpSound(jump, source);
            changed = true;
        }

        if(ApplyStartCounts(root).Count > 0) changed = true;
        return changed;
    }

    // jumpSound - приватное [SerializeField] поле, поэтому через SerializedObject.
    static AudioSource GetJumpSound(CarJumpBooster jump)
    {
        return new SerializedObject(jump).FindProperty("jumpSound").objectReferenceValue as AudioSource;
    }

    static void SetJumpSound(CarJumpBooster jump, AudioSource source)
    {
        var so = new SerializedObject(jump);
        so.FindProperty("jumpSound").objectReferenceValue = source;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
