using UnityEngine;

// Блок стволов пулемёта (MachineGunBuilder): раскручивается, пока машина стреляет, и плавно
// останавливается после; на каждый выстрел у дула вспыхивает muzzleFlash.
public class GunBarrelSpin : MonoBehaviour
{
    public float maxSpeed = 1440f;      // град/сек
    public float spinUp = 4000f;        // град/сек²
    public float spinDown = 1200f;
    public GameObject muzzleFlash;
    public float flashTime = 0.045f;

    CarMachineGuns guns;
    float speed;
    float lastSeenShot = -1f;
    float flashUntil;

    void Awake()
    {
        guns = GetComponentInParent<CarMachineGuns>();
        if(muzzleFlash != null) muzzleFlash.SetActive(false);
    }

    void Update()
    {
        float lastShot = guns != null ? guns.LastFireTimeOf(transform) : -10f;
        bool firing = guns != null && Time.time - lastShot < 0.25f;
        speed = Mathf.MoveTowards(speed, firing ? maxSpeed : 0f, (firing ? spinUp : spinDown) * Time.deltaTime);
        if(speed > 0f) transform.Rotate(0f, 0f, speed * Time.deltaTime, Space.Self);

        if(muzzleFlash == null || guns == null) return;
        if(lastShot > lastSeenShot){
            lastSeenShot = lastShot;
            flashUntil = Time.time + flashTime;
            muzzleFlash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            muzzleFlash.transform.localScale = Vector3.one * Random.Range(0.8f, 1.2f);
        }
        bool show = Time.time < flashUntil;
        if(muzzleFlash.activeSelf != show) muzzleFlash.SetActive(show);
    }
}
