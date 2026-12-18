using UnityEngine;

// До меток HUD и проверки зданий, но после интерполяции физики Unity.
[DefaultExecutionOrder(-100)]
public class CameraFollow : MonoBehaviour {

	[Tooltip("Машина, за которой следит камера. Если не назначить вручную - камера сама найдёт машину игрока среди PrometeoCarController.AllCars (первую, у которой CarRole.isPlayer == true)")]
	public Transform carTransform;
	public PrometeoCarController carController;
	[Tooltip("Смещение камеры от машины в мировых осях (не поворачивается вместе с машиной). Раньше вместо этого поля бралась разница между стартовой позицией камеры В СЦЕНЕ и стартовой позицией машины - это работало только 'случайно', если камеру заранее вручную поставили рядом именно с той машиной, которая окажется игроком. Для любой другой машины (другой префаб, другая точка спавна) смещение получалось совершенно не тем и камера улетала далеко")]
	public Vector3 offset = new Vector3(0f, 5f, -10f);
	[Tooltip("Сглаживание высоты камеры на кочках и трамплинах")]
	[Range(1, 10)] public float lookSpeed = 5;

	[Header("FOV в зависимости от скорости")]
	public float minFOV = 20f;  // FOV, когда машина стоит или едет медленнее speedThreshold
	public float maxFOV = 40f;  // FOV, когда машина едет быстрее speedThreshold
	public float speedThreshold = 15f; // км/ч - порог, ниже которого FOV возвращается к minFOV
	public float fovSmooth = 3f;

	Camera cam;

	static CameraFollow active;
	float height;

	// Тряска от взрывов и ударов: сила 0..1, гаснет примерно за полсекунды.
	float trauma;

	public static void Shake(float strength){
		if(active != null) active.trauma = Mathf.Clamp01(Mathf.Max(active.trauma, strength));
	}

	// Взрыв в точке: чем дальше от машины игрока, тем слабее.
	public static void ShakeAt(Vector3 position, float strength){
		if(active == null || active.carTransform == null) return;
		float distance = Vector3.Distance(position, active.carTransform.position);
		Shake(strength * (1f - Mathf.Clamp01(distance / 35f)));
	}

	// Запас по краям: анимация уже работает, когда объект въезжает в кадр.
	public static bool NearView(Vector3 position){
		if(active == null || active.cam == null) return true;
		if(active.cam.cullingMask == 0) return false;
		Vector3 p = active.cam.WorldToViewportPoint(position);
		return p.z > 0f && p.x > -0.2f && p.x < 1.2f && p.y > -0.2f && p.y < 1.2f;
	}

	void OnEnable(){ active = this; }
	void OnDisable(){ if(active == this) active = null; }

	public void Focus(PrometeoCarController target){
		carController = target;
		carTransform = target.transform;
		// Физика идёт с частотой 50 Гц. Кузов и камера должны видеть одну
		// и ту же промежуточную позу, в том числе после смены машины.
		if(target.TryGetComponent(out Rigidbody body)) body.interpolation = RigidbodyInterpolation.Interpolate;
		height = carTransform.position.y;
		transform.SetPositionAndRotation(carTransform.position + offset, Quaternion.LookRotation(-offset, Vector3.up));
		if(cam != null) cam.fieldOfView = AspectAdjusted(minFOV);
	}

	void LateUpdate(){
		float dt = Time.deltaTime;
		if(dt <= 0f || carTransform == null) return;
		// По горизонтали следуем без запаздывания и доворота: при разгоне,
		// заносе и торможении машина не плавает относительно центра экрана.
		Vector3 focus = carTransform.position;
		height = Mathf.Lerp(height, focus.y, 1f - Mathf.Exp(-lookSpeed * dt));
		focus.y = height;
		transform.position = focus + offset;
		if(trauma > 0f){
			trauma = Mathf.Max(0f, trauma - 2f * dt);
			float amount = trauma * trauma * 1.6f, t = Time.time * 25f;
			transform.position += transform.right * (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f * amount
				+ transform.up * (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * amount;
		}

		if(cam != null && carController != null){
			float speed = Mathf.InverseLerp(speedThreshold, speedThreshold + 45f, Mathf.Abs(carController.carSpeed));
			float targetFOV = AspectAdjusted(Mathf.SmoothStep(minFOV, maxFOV, speed));
			cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFOV, 1f - Mathf.Exp(-fovSmooth * dt));
		}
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

		if(carController != null && ArenaRound.Instance == null) Focus(carController);
		else{
			height = carTransform.position.y;
			transform.SetPositionAndRotation(carTransform.position + offset, Quaternion.LookRotation(-offset, Vector3.up));
		}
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

}
