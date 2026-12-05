using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CameraFollow : MonoBehaviour {

	[Tooltip("Машина, за которой следит камера. Если не назначить вручную - камера сама найдёт машину игрока среди PrometeoCarController.AllCars (первую, у которой CarRole.isPlayer == true)")]
	public Transform carTransform;
	public PrometeoCarController carController;
	[Tooltip("Смещение камеры от машины в мировых осях (не поворачивается вместе с машиной). Раньше вместо этого поля бралась разница между стартовой позицией камеры В СЦЕНЕ и стартовой позицией машины - это работало только 'случайно', если камеру заранее вручную поставили рядом именно с той машиной, которая окажется игроком. Для любой другой машины (другой префаб, другая точка спавна) смещение получалось совершенно не тем и камера улетала далеко")]
	public Vector3 offset = new Vector3(0f, 5f, -10f);
	[Range(1, 10)]
	public float followSpeed = 2;
	[Range(1, 10)]
	public float lookSpeed = 5;

	[Header("FOV в зависимости от скорости")]
	public float minFOV = 20f;  // FOV, когда машина стоит или едет медленнее speedThreshold
	public float maxFOV = 40f;  // FOV, когда машина едет быстрее speedThreshold
	public float speedThreshold = 15f; // км/ч - порог, ниже которого FOV возвращается к minFOV
	public float fovSmooth = 3f;

	Camera cam;

	// Встряска от взрывов (CarExplosionFX): сила падает с расстоянием до камеры. Смещение
	// накладывается в LateUpdate и снимается перед FixedUpdate - на слежение за машиной не влияет.
	static CameraFollow active;
	float shake;
	Vector3 shakeApplied;

	public static void Shake(Vector3 source, float strength){
		if(active == null) return;
		float distance = Vector3.Distance(active.transform.position, source);
		active.shake = Mathf.Max(active.shake, strength * Mathf.Clamp01(1f - distance / 45f));
	}

	void OnEnable(){ active = this; }

	void LateUpdate(){
		transform.position -= shakeApplied;
		shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 1.5f);
		shakeApplied = shake > 0f ? Random.insideUnitSphere * shake : Vector3.zero;
		transform.position += shakeApplied;
	}

	// minFOV/maxFOV - вертикальный угол для экрана 16:9. В окне уже (телефон вертикально, узкое окно)
	// вертикальный угол растёт, чтобы по ширине было видно примерно столько же, сколько на 16:9,
	// а не узкую щель вокруг машины. Сверху ограничен - иначе картинку сильно искажает.
	const float ReferenceAspect = 16f / 9f;
	const float MaxAdjustedFOV = 75f;

	float AspectAdjusted(float fov){
		float aspect = cam != null ? cam.aspect : ReferenceAspect;
		if(aspect >= ReferenceAspect) return fov;
		float halfWidth = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * ReferenceAspect;
		float adjusted = 2f * Mathf.Atan(halfWidth / aspect) * Mathf.Rad2Deg;
		return Mathf.Min(adjusted, Mathf.Max(fov, MaxAdjustedFOV));
	}

	void Start(){
		if(carTransform == null){
			FindPlayerCar();
		}

		cam = GetComponent<Camera>();
		if(carController == null && carTransform != null){
			carController = carTransform.GetComponent<PrometeoCarController>();
		}

		if(carTransform == null){
			Debug.LogWarning("CameraFollow: машина игрока не найдена на сцене (нет PrometeoCarController с CarRole.isPlayer == true)", this);
			return;
		}

		// Ставим камеру на нужное место сразу, а не даём ей долетать через Lerp в FixedUpdate -
		// иначе при спавне на другой машине (в другой точке сцены) был бы заметный "прилёт"
		// камеры издалека в первые кадры.
		transform.position = carTransform.position + offset;
	}

	// Ищет машину игрока среди всех зарегистрированных машин на сцене - это первая, у которой
	// CarRole.isPlayer == true. CarRole стоит на общем префабе машины (см. CarRole.cs), поэтому
	// именно эта галочка теперь отличает игрока от ботов, без ручного перетаскивания ссылки на
	// конкретный объект в инспекторе камеры.
	void FindPlayerCar(){
		foreach(PrometeoCarController candidate in PrometeoCarController.AllCars){
			if(candidate == null) continue;

			CarRole role = candidate.GetComponent<CarRole>();
			if(role != null && !role.isPlayer) continue;

			carTransform = candidate.transform;
			carController = candidate;
			return;
		}
	}

	void FixedUpdate()
	{
		// Машина могла быть уничтожена (CarHealth.Die() делает Destroy(gameObject)) -
		// без этой проверки камера падает с MissingReferenceException.
		transform.position -= shakeApplied;
		shakeApplied = Vector3.zero;
		if(carTransform == null) return;

		//Look at car
		Vector3 _lookDirection = (new Vector3(carTransform.position.x, carTransform.position.y, carTransform.position.z)) - transform.position;
		Quaternion _rot = Quaternion.LookRotation(_lookDirection, Vector3.up);
		transform.rotation = Quaternion.Lerp(transform.rotation, _rot, lookSpeed * Time.deltaTime);

		//Move to car
		Vector3 _targetPos = carTransform.position + offset;
		transform.position = Vector3.Lerp(transform.position, _targetPos, followSpeed * Time.deltaTime);

		//FOV in function of speed
		if(cam != null && carController != null){
			float targetFOV = AspectAdjusted(Mathf.Abs(carController.carSpeed) >= speedThreshold ? maxFOV : minFOV);
			cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFOV, fovSmooth * Time.deltaTime);
		}

	}

}
