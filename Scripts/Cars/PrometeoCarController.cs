/*
MESSAGE FROM CREATOR: This script was coded by Mena. You can use it in your games either these are commercial or
personal projects. You can even add or remove functions as you wish. However, you cannot sell copies of this
script by itself, since it is originally distributed as a free product.
I wish you the best for your project. Good luck!

P.S: If you need more cars, you can check my other vehicle assets on the Unity Asset Store, perhaps you could find
something useful for your game. Best regards, Mena.
*/

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PrometeoCarController : MonoBehaviour
{

    //CAR SETUP
  
      [Space(20)]
      //[Header("CAR SETUP")]
      [Space(10)]
      public bool isPlayerControlled = true;
      
      // Эти параметры настроены и захардкожены под геймплей - убраны из инспектора,
      // чтобы их случайно не открутили в другое значение через слайдеры.
      [SerializeField] private int maxSpeed = 90; //The maximum speed that the car can reach in km/h.
      [SerializeField] private int maxReverseSpeed = 45; //The maximum speed that the car can reach while going on reverse in km/h.
      [SerializeField] private int accelerationMultiplier = 2; // How fast the car can accelerate. 1 is a slow acceleration and 10 is the fastest.
      [SerializeField] private int maxSteeringAngle = 27; // The maximum angle that the tires can reach while rotating the steering wheel.
      [SerializeField] private float steeringSpeed = 0.5f; // How fast the steering wheel turns.
      [SerializeField] private int brakeForce = 350; // The strength of the wheel brakes.
      [SerializeField] private int decelerationMultiplier = 2; // How fast the car decelerates when the user is not using the throttle.
      [SerializeField] private int handbrakeDriftMultiplier = 5; // How much grip the car loses when the user hit the handbrake.
      [Space(10)]
      public Vector3 bodyMassCenter; // This is a vector that contains the center of mass of the car. I recommend to set this value
                                    // in the points x = 0 and z = 0 of your car. You can select the value that you want in the y axis,
                                    // however, you must notice that the higher this value is, the more unstable the car becomes.
                                    // Usually the y value goes from 0 to 1.5.

    //WHEELS

      //[Header("WHEELS")]

      /*
      The following variables are used to store the wheels' data of the car. We need both the mesh-only game objects and wheel
      collider components of the wheels. The wheel collider components and 3D meshes of the wheels cannot come from the same
      game object; they must be separate game objects.
      */
      public GameObject frontLeftMesh;
      public WheelCollider frontLeftCollider;
      [Space(10)]
      public GameObject frontRightMesh;
      public WheelCollider frontRightCollider;
      [Space(10)]
      public GameObject rearLeftMesh;
      public WheelCollider rearLeftCollider;
      [Space(10)]
      public GameObject rearRightMesh;
      public WheelCollider rearRightCollider;

    //PARTICLE SYSTEMS

      [Space(20)]
      //[Header("EFFECTS")]
      [Space(10)]
      //The following variable lets you to set up particle systems in your car
      public bool useEffects = false;

      // The following particle systems are used as tire smoke when the car drifts.
      public ParticleSystem RLWParticleSystem;
      public ParticleSystem RRWParticleSystem;

      [Space(10)]
      // The following trail renderers are used as tire skids when the car loses traction.
      public TrailRenderer RLWTireSkid;
      public TrailRenderer RRWTireSkid;

    //SPEED TEXT (UI)

      [Space(20)]
      //[Header("UI")]
      [Space(10)]
      //The following variable lets you to set up a UI text to display the speed of your car.
      public bool useUI = false;
      public Text carSpeedText; // Used to store the UI object that is going to show the speed of the car.

    //SOUNDS

      [Space(20)]
      //[Header("Sounds")]
      [Space(10)]
      //The following variable lets you to set up sounds for your car such as the car engine or tire screech sounds.
      public bool useSounds = false;
      public AudioSource carEngineSound; // This variable stores the sound of the car engine.
      public AudioSource tireScreechSound; // This variable stores the sound of the tire screech (when the car is drifting).
      float initialCarEngineSoundPitch; // Used to store the initial pitch of the car engine sound.
      float initialTireScreechSoundVolume; // Used to store the initial volume of the tire screech sound.
      // Мы используем для визга шин всего один звук, поэтому каждый раз, когда он начинает
      // проигрываться заново (после Stop()/Play()), слегка меняем pitch и громкость в зависимости
      // от скорости машины - иначе один и тот же клип будет звучать одинаково при каждом торможении/дрифте.
      [Tooltip("Случайный разброс высоты тона звука визга шин в обе стороны от 1 при каждом новом проигрывании - у нас всего один звук, разброс pitch делает его не таким монотонным")]
      public float tireScreechSoundPitchRandomness = 0.1f;
      [Tooltip("Скорость (км/ч), на которой звук визга шин достигает максимальной громкости и pitch - на меньшей скорости звук тише и ниже тоном")]
      public float tireScreechSoundFullSpeed = 60f;
      [Tooltip("Множитель громкости звука визга шин на малой скорости (0 км/ч) относительно громкости, выставленной в AudioSource")]
      public float tireScreechSoundMinVolumeFactor = 0.5f;
      [Tooltip("Pitch звука визга шин на малой скорости (0 км/ч), до применения tireScreechSoundPitchRandomness - на tireScreechSoundFullSpeed pitch всегда 1")]
      public float tireScreechSoundMinPitch = 0.85f;
      [Tooltip("Скорость (км/ч), на которой звук мотора выходит на полную громкость. Стоящая машина не гудит - громкость растёт от 0 вместе со скоростью")]
      public float engineSoundFullVolumeSpeed = 40f;
      float initialCarEngineSoundVolume;
      bool handbrakeHeld;
      // CarSounds (10 раз в секунду) задаёт цель, а Update плавно к ней подводит - иначе громкость
      // и тон мотора менялись ступеньками, и звук "кашлял". Визг шин не обрывается Stop(), а
      // затухает и звучит не меньше screechMinTime - иначе на границе заноса он то обрывался, то
      // начинался заново.
      float engineTargetVolume, engineTargetPitch = 1f;
      float screechTargetVolume, screechStartedAt;
      const float screechMinTime = 0.35f;

    //CONTROLS

      [Space(20)]
      //[Header("CONTROLS")]
      [Space(10)]
      //The following variables lets you to set up touch controls for mobile devices.
      public bool useTouchControls = false;
      // Если выключить (false), Update() перестаёт читать WASD/тач-инпут, и управлять машиной
      // можно только вызывая публичные методы (GoForward, TurnLeft и т.д.) из другого скрипта —
      // используется для AI-машин.

      public GameObject throttleButton;
      PrometeoTouchInput throttlePTI;
      public GameObject reverseButton;
      PrometeoTouchInput reversePTI;
      public GameObject turnRightButton;
      PrometeoTouchInput turnRightPTI;
      public GameObject turnLeftButton;
      PrometeoTouchInput turnLeftPTI;
      public GameObject handbrakeButton;
      PrometeoTouchInput handbrakePTI;

    //CAR DATA

      [HideInInspector]
      public float carSpeed; // Used to store the speed of the car.
      [HideInInspector]
      public bool isDrifting; // Used to know whether the car is drifting or not.
      [HideInInspector]
      public bool isTractionLocked; // Used to know whether the traction of the car is locked or not.

    //PRIVATE VARIABLES

      /*
      IMPORTANT: The following variables should not be modified manually since their values are automatically given via script.
      */
      Rigidbody carRigidbody; // Stores the car's rigidbody.
      float steeringAxis; // Used to know whether the steering wheel has reached the maximum value. It goes from -1 to 1.
      float throttleAxis; // Used to know whether the throttle has reached the maximum value. It goes from -1 to 1.
      // Водитель что-то делает: крутит руль или жмёт газ/тормоз (AfkSelfDestruct).
      public bool HasDriverInput => steeringAxis != 0f || throttleAxis != 0f;
      float driftingAxis;
      float localVelocityZ;
      float localVelocityX;
      float smoothedCarSpeed;
      bool deceleratingCar;
      bool touchControlsSetup = false;
      /*
      The following variables are used to store information about sideways friction of the wheels (such as
      extremumSlip,extremumValue, asymptoteSlip, asymptoteValue and stiffness). We change this values to
      make the car to start drifting.
      */
      WheelFrictionCurve FLwheelFriction;
      float FLWextremumSlip;
      WheelFrictionCurve FRwheelFriction;
      float FRWextremumSlip;
      WheelFrictionCurve RLwheelFriction;
      float RLWextremumSlip;
      WheelFrictionCurve RRwheelFriction;
      float RRWextremumSlip;

    // Общий список всех машин на сцене (игрок и AI) - используется EnemyCarAI, чтобы находить
    // ближайшую цель для тарана среди вообще всех машин, а не только заранее назначенного игрока.
    public static readonly List<PrometeoCarController> AllCars = new List<PrometeoCarController>();

    void OnEnable(){
      AllCars.Add(this);
    }

    void OnDisable(){
      AllCars.Remove(this);
    }

    // Start is called before the first frame update
    void Start()
    {
      //In this part, we set the 'carRigidbody' value with the Rigidbody attached to this
      //gameObject. Also, we define the center of mass of the car with the Vector3 given
      //in the inspector.
      carRigidbody = gameObject.GetComponent<Rigidbody>();
      carRigidbody.centerOfMass = bodyMassCenter;

      //Initial setup to calculate the drift value of the car. This part could look a bit
      //complicated, but do not be afraid, the only thing we're doing here is to save the default
      //friction values of the car wheels so we can set an appropiate drifting value later.
      FLwheelFriction = new WheelFrictionCurve ();
        FLwheelFriction.extremumSlip = frontLeftCollider.sidewaysFriction.extremumSlip;
        FLWextremumSlip = frontLeftCollider.sidewaysFriction.extremumSlip;
        FLwheelFriction.extremumValue = frontLeftCollider.sidewaysFriction.extremumValue;
        FLwheelFriction.asymptoteSlip = frontLeftCollider.sidewaysFriction.asymptoteSlip;
        FLwheelFriction.asymptoteValue = frontLeftCollider.sidewaysFriction.asymptoteValue;
        FLwheelFriction.stiffness = frontLeftCollider.sidewaysFriction.stiffness;
      FRwheelFriction = new WheelFrictionCurve ();
        FRwheelFriction.extremumSlip = frontRightCollider.sidewaysFriction.extremumSlip;
        FRWextremumSlip = frontRightCollider.sidewaysFriction.extremumSlip;
        FRwheelFriction.extremumValue = frontRightCollider.sidewaysFriction.extremumValue;
        FRwheelFriction.asymptoteSlip = frontRightCollider.sidewaysFriction.asymptoteSlip;
        FRwheelFriction.asymptoteValue = frontRightCollider.sidewaysFriction.asymptoteValue;
        FRwheelFriction.stiffness = frontRightCollider.sidewaysFriction.stiffness;
      RLwheelFriction = new WheelFrictionCurve ();
        RLwheelFriction.extremumSlip = rearLeftCollider.sidewaysFriction.extremumSlip;
        RLWextremumSlip = rearLeftCollider.sidewaysFriction.extremumSlip;
        RLwheelFriction.extremumValue = rearLeftCollider.sidewaysFriction.extremumValue;
        RLwheelFriction.asymptoteSlip = rearLeftCollider.sidewaysFriction.asymptoteSlip;
        RLwheelFriction.asymptoteValue = rearLeftCollider.sidewaysFriction.asymptoteValue;
        RLwheelFriction.stiffness = rearLeftCollider.sidewaysFriction.stiffness;
      RRwheelFriction = new WheelFrictionCurve ();
        RRwheelFriction.extremumSlip = rearRightCollider.sidewaysFriction.extremumSlip;
        RRWextremumSlip = rearRightCollider.sidewaysFriction.extremumSlip;
        RRwheelFriction.extremumValue = rearRightCollider.sidewaysFriction.extremumValue;
        RRwheelFriction.asymptoteSlip = rearRightCollider.sidewaysFriction.asymptoteSlip;
        RRwheelFriction.asymptoteValue = rearRightCollider.sidewaysFriction.asymptoteValue;
        RRwheelFriction.stiffness = rearRightCollider.sidewaysFriction.stiffness;

        // We save the initial pitch of the car engine sound.
        if(carEngineSound != null){
          initialCarEngineSoundPitch = carEngineSound.pitch;
          engineTargetPitch = initialCarEngineSoundPitch;
          initialCarEngineSoundVolume = carEngineSound.volume;
          // На стоящей машине мотор молчит - громкость поднимает CarSounds() вместе со скоростью.
          carEngineSound.volume = 0f;
          MakeSpatial(carEngineSound);
        }
        if(tireScreechSound != null){
          initialTireScreechSoundVolume = tireScreechSound.volume;
          MakeSpatial(tireScreechSound);
        }

        // We invoke 2 methods inside this script. CarSpeedUI() changes the text of the UI object that stores
        // the speed of the car and CarSounds() controls the engine and drifting sounds. Both methods are invoked
        // in 0 seconds, and repeatedly called every 0.1 seconds.
        if(useUI){
          InvokeRepeating("CarSpeedUI", 0f, 0.1f);
        }else if(!useUI){
          if(carSpeedText != null){
            carSpeedText.text = "0";
          }
        }

        if(useSounds){
          InvokeRepeating("CarSounds", 0f, 0.1f);
        }else if(!useSounds){
          if(carEngineSound != null){
            carEngineSound.Stop();
          }
          if(tireScreechSound != null){
            tireScreechSound.Stop();
          }
        }

        if(!useEffects){
          if(RLWParticleSystem != null){
            RLWParticleSystem.Stop();
          }
          if(RRWParticleSystem != null){
            RRWParticleSystem.Stop();
          }
          if(RLWTireSkid != null){
            RLWTireSkid.emitting = false;
          }
          if(RRWTireSkid != null){
            RRWTireSkid.emitting = false;
          }
        }

        if(useTouchControls){
          if(throttleButton != null && reverseButton != null &&
          turnRightButton != null && turnLeftButton != null
          && handbrakeButton != null){

            throttlePTI = throttleButton.GetComponent<PrometeoTouchInput>();
            reversePTI = reverseButton.GetComponent<PrometeoTouchInput>();
            turnLeftPTI = turnLeftButton.GetComponent<PrometeoTouchInput>();
            turnRightPTI = turnRightButton.GetComponent<PrometeoTouchInput>();
            handbrakePTI = handbrakeButton.GetComponent<PrometeoTouchInput>();
            touchControlsSetup = true;

          }else{
            String ex = "Touch controls are not completely set up. You must drag and drop your scene buttons in the" +
            " PrometeoCarController component.";
            Debug.LogWarning(ex);
          }
        }

    }

    // Update is called once per frame
    void Update()
    {
      if(Time.timeScale == 0f) return;

      //CAR DATA

      // We determine the speed of the car.
      // Скорость считаем по проекции физической скорости кузова на направление машины,
      // а не по rpm одного колеса. rpm отдельного WheelCollider’а скачет при проскальзывании
      // и отрыве от земли — из-за этого у тяжёлого грузовика спидометр и звук мотора
      // постоянно «сбрасывались» вниз.
      Vector3 localVelocity = transform.InverseTransformDirection(carRigidbody.linearVelocity);
      carSpeed = localVelocity.z * 3.6f;
      SmoothSounds();
      // Save the local velocity of the car in the x axis. Used to know if the car is drifting.
      localVelocityX = localVelocity.x;
      // Save the local velocity of the car in the z axis. Used to know if the car is going forward or backwards.
      localVelocityZ = localVelocity.z;

      // Плавное сглаживание значения для UI, чтобы цифры не дёргались.
      smoothedCarSpeed = Mathf.Lerp(smoothedCarSpeed, carSpeed, 12f * Time.deltaTime);

      //CAR PHYSICS

      /*
      The next part is regarding to the car controller. First, it checks if the user wants to use touch controls (for
      mobile devices) or analog input controls (WASD + Space).

      The following methods are called whenever a certain key is pressed. For example, in the first 'if' we call the
      method GoForward() if the user has pressed W.

      In this part of the code we specify what the car needs to do if the user presses W (throttle), S (reverse),
      A (turn left), D (turn right) or Space bar (handbrake).
      */
      if(isPlayerControlled){

        if (useTouchControls && touchControlsSetup){

          if(throttlePTI.buttonPressed){
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            GoForward();
          }
          if(reversePTI.buttonPressed){
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            GoReverse();
          }

          if(turnLeftPTI.buttonPressed){
            TurnLeft();
          }
          if(turnRightPTI.buttonPressed){
            TurnRight();
          }
          if(handbrakePTI.buttonPressed){
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            Handbrake();
          }
          if(!handbrakePTI.buttonPressed){
            RecoverTraction();
          }
          if((!throttlePTI.buttonPressed && !reversePTI.buttonPressed)){
            ThrottleOff();
          }
          if((!reversePTI.buttonPressed && !throttlePTI.buttonPressed) && !handbrakePTI.buttonPressed && !deceleratingCar){
            InvokeRepeating("DecelerateCar", 0f, 0.1f);
            deceleratingCar = true;
          }
          if(!turnLeftPTI.buttonPressed && !turnRightPTI.buttonPressed && steeringAxis != 0f){
            ResetSteeringAngle();
          }

        }else{

          // Клавиатура и экранные кнопки (TouchControls, мобильное управление) - одновременно.
          bool gas = Input.GetKey(KeyCode.UpArrow) || TouchControls.Gas;
          bool reverse = Input.GetKey(KeyCode.DownArrow) || TouchControls.Reverse;
          bool left = Input.GetKey(KeyCode.LeftArrow) || TouchControls.Left;
          bool right = Input.GetKey(KeyCode.RightArrow) || TouchControls.Right;
          bool handbrake = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || TouchControls.Handbrake;
          bool stick = !left && !right && TouchControls.StickActive && StickSteering(reverse);
          if(stick && !reverse) gas = true;

          if(gas){
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            GoForward();
          }
          if(reverse){
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            GoReverse();
          }

          if(left){
            TurnLeft();
          }
          if(right){
            TurnRight();
          }
          if(handbrake){
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            Handbrake();
          }
          if(handbrakeHeld && !handbrake){
            RecoverTraction();
          }
          handbrakeHeld = handbrake;
          if(!reverse && !gas){
            ThrottleOff();
          }
          if(!reverse && !gas && !handbrake && !deceleratingCar){
            InvokeRepeating("DecelerateCar", 0f, 0.1f);
            deceleratingCar = true;
          }
          if(!left && !right && !stick && steeringAxis != 0f){
            ResetSteeringAngle();
          }

        }

      }


      // We call the method AnimateWheelMeshes() in order to match the wheel collider movements with the 3D meshes of the wheels.
      if(isPlayerControlled || CameraFollow.NearView(transform.position)) AnimateWheelMeshes();

    }

    // This method converts the car speed data from float to string, and then set the text of the UI carSpeedText with this value.
    public void CarSpeedUI(){

      // carSpeedText может быть не назначен (например, на противниках, которые используют тот же
      // префаб, что и игрок, но не должны показывать спидометр) - раньше это кидало
      // NullReferenceException каждые 0.1 сек (метод вызывается через InvokeRepeating).
      if(useUI && carSpeedText != null){
          float absoluteCarSpeed = Mathf.Abs(smoothedCarSpeed);
          carSpeedText.text = Mathf.RoundToInt(absoluteCarSpeed).ToString();
      }

    }

    // This method controls the car sounds. For example, the car engine will sound slow when the car speed is low because the
    // pitch of the sound will be at its lowest point. On the other hand, it will sound fast when the car speed is high because
    // the pitch of the sound will be the sum of the initial pitch + the car speed divided by 100f.
    // Apart from that, the tireScreechSound will play whenever the car starts drifting or losing traction.
    // В префабах звуки 2D - тогда моторы всех машин арены слышны одинаково громко, где бы они ни
    // были. Делаем их 3D: свою машину слышно (AudioListener на ней), чужие - только рядом.
    void MakeSpatial(AudioSource source){
      SpatialAudio.Apply(source);
    }

    void SmoothSounds(){
      if(!useSounds) return;
      float dt = Time.deltaTime;
      if(carEngineSound != null){
        carEngineSound.volume = Mathf.MoveTowards(carEngineSound.volume, engineTargetVolume, initialCarEngineSoundVolume * 2f * dt);
        carEngineSound.pitch = Mathf.MoveTowards(carEngineSound.pitch, engineTargetPitch, 3f * dt);
      }
      if(tireScreechSound != null && tireScreechSound.isPlaying){
        tireScreechSound.volume = Mathf.MoveTowards(tireScreechSound.volume, screechTargetVolume, initialTireScreechSoundVolume * 6f * dt);
        if(screechTargetVolume <= 0f && tireScreechSound.volume <= 0.001f) tireScreechSound.Stop();
      }
    }

    public void CarSounds(){

      if(useSounds){
        try{
          if(carEngineSound != null){
            engineTargetPitch = initialCarEngineSoundPitch + (Mathf.Abs(carRigidbody.linearVelocity.magnitude) / 25f);
            float loudness = Mathf.SmoothStep(0f, 1f, Mathf.Abs(carSpeed) / engineSoundFullVolumeSpeed);
            engineTargetVolume = initialCarEngineSoundVolume * loudness;
          }
          if((isDrifting) || (isTractionLocked && Mathf.Abs(carSpeed) > 12f)){
            if(!tireScreechSound.isPlaying || screechTargetVolume <= 0f){
              // Разброс pitch + масштабирование pitch/громкости от скорости - у нас всего один
              // звук визга шин, без этого он бы звучал абсолютно одинаково при каждом торможении.
              float speedFactor = Mathf.Clamp01(Mathf.Abs(carSpeed) / tireScreechSoundFullSpeed);
              float basePitch = Mathf.Lerp(tireScreechSoundMinPitch, 1f, speedFactor);
              screechTargetVolume = initialTireScreechSoundVolume * Mathf.Lerp(tireScreechSoundMinVolumeFactor, 1f, speedFactor);
              if(!tireScreechSound.isPlaying){
                tireScreechSound.pitch = basePitch + UnityEngine.Random.Range(-tireScreechSoundPitchRandomness, tireScreechSoundPitchRandomness);
                tireScreechSound.volume = screechTargetVolume * 0.5f;
                tireScreechSound.Play();
                screechStartedAt = Time.time;
              }
            }
          }else if(Time.time - screechStartedAt >= screechMinTime){
            screechTargetVolume = 0f;   // затухает в SmoothSounds, там же и останавливается
          }
        }catch(Exception ex){
          Debug.LogWarning(ex);
        }
      }else if(!useSounds){
        if(carEngineSound != null && carEngineSound.isPlaying){
          carEngineSound.Stop();
        }
        if(tireScreechSound != null && tireScreechSound.isPlaying){
          tireScreechSound.Stop();
        }
      }

    }

    //
    //STEERING METHODS
    //

    // Джойстик задаёт направление на экране. Камера смотрит сверху и не вращается вместе с машиной,
    // поэтому переводим его в мировое направление и рулим пропорционально углу до него.
    // На заднем ходу руль обратный: к джойстику поворачивается корма.
    Camera stickCamera;
    bool StickSteering(bool reversing){
      if(stickCamera == null) stickCamera = Camera.main;
      if(stickCamera == null) return false;
      Transform view = stickCamera.transform;
      Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
      if(forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(view.up, Vector3.up);
      Vector3 screenRight = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
      Vector3 wanted = screenRight * TouchControls.Stick.x + forward.normalized * TouchControls.Stick.y;
      Vector3 heading = reversing ? -transform.forward : transform.forward;
      float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(heading, Vector3.up), wanted, Vector3.up);
      float target = Mathf.Clamp(angle / 35f, -1f, 1f) * (reversing ? -1f : 1f);
      steeringAxis = Mathf.MoveTowards(steeringAxis, target, Time.deltaTime * 10f * steeringSpeed);
      var steeringAngle = steeringAxis * maxSteeringAngle;
      frontLeftCollider.steerAngle = Mathf.Lerp(frontLeftCollider.steerAngle, steeringAngle, steeringSpeed);
      frontRightCollider.steerAngle = Mathf.Lerp(frontRightCollider.steerAngle, steeringAngle, steeringSpeed);
      return true;
    }

    //The following method turns the front car wheels to the left. The speed of this movement will depend on the steeringSpeed variable.
    public void TurnLeft(){
      steeringAxis = steeringAxis - (Time.deltaTime * 10f * steeringSpeed);
      if(steeringAxis < -1f){
        steeringAxis = -1f;
      }
      var steeringAngle = steeringAxis * maxSteeringAngle;
      frontLeftCollider.steerAngle = Mathf.Lerp(frontLeftCollider.steerAngle, steeringAngle, steeringSpeed);
      frontRightCollider.steerAngle = Mathf.Lerp(frontRightCollider.steerAngle, steeringAngle, steeringSpeed);
    }

    //The following method turns the front car wheels to the right. The speed of this movement will depend on the steeringSpeed variable.
    public void TurnRight(){
      steeringAxis = steeringAxis + (Time.deltaTime * 10f * steeringSpeed);
      if(steeringAxis > 1f){
        steeringAxis = 1f;
      }
      var steeringAngle = steeringAxis * maxSteeringAngle;
      frontLeftCollider.steerAngle = Mathf.Lerp(frontLeftCollider.steerAngle, steeringAngle, steeringSpeed);
      frontRightCollider.steerAngle = Mathf.Lerp(frontRightCollider.steerAngle, steeringAngle, steeringSpeed);
    }

    //The following method takes the front car wheels to their default position (rotation = 0). The speed of this movement will depend
    // on the steeringSpeed variable.
    public void ResetSteeringAngle(){
      if(steeringAxis < 0f){
        steeringAxis = steeringAxis + (Time.deltaTime * 10f * steeringSpeed);
      }else if(steeringAxis > 0f){
        steeringAxis = steeringAxis - (Time.deltaTime * 10f * steeringSpeed);
      }
      if(Mathf.Abs(frontLeftCollider.steerAngle) < 1f){
        steeringAxis = 0f;
      }
      var steeringAngle = steeringAxis * maxSteeringAngle;
      frontLeftCollider.steerAngle = Mathf.Lerp(frontLeftCollider.steerAngle, steeringAngle, steeringSpeed);
      frontRightCollider.steerAngle = Mathf.Lerp(frontRightCollider.steerAngle, steeringAngle, steeringSpeed);
    }

    // This method matches both the position and rotation of the WheelColliders with the WheelMeshes.
    void AnimateWheelMeshes(){
      try{
        Quaternion FLWRotation;
        Vector3 FLWPosition;
        frontLeftCollider.GetWorldPose(out FLWPosition, out FLWRotation);
        frontLeftMesh.transform.SetPositionAndRotation(FLWPosition, FLWRotation);

        Quaternion FRWRotation;
        Vector3 FRWPosition;
        frontRightCollider.GetWorldPose(out FRWPosition, out FRWRotation);
        frontRightMesh.transform.SetPositionAndRotation(FRWPosition, FRWRotation);

        Quaternion RLWRotation;
        Vector3 RLWPosition;
        rearLeftCollider.GetWorldPose(out RLWPosition, out RLWRotation);
        rearLeftMesh.transform.SetPositionAndRotation(RLWPosition, RLWRotation);

        Quaternion RRWRotation;
        Vector3 RRWPosition;
        rearRightCollider.GetWorldPose(out RRWPosition, out RRWRotation);
        rearRightMesh.transform.SetPositionAndRotation(RRWPosition, RRWRotation);
      }catch(Exception ex){
        Debug.LogWarning(ex);
      }
    }

    //
    //ENGINE AND BRAKING METHODS
    //

    // This method apply positive torque to the wheels in order to go forward.
    public void GoForward(){
      //If the forces aplied to the rigidbody in the 'x' asis are greater than
      //3f, it means that the car is losing traction, then the car will start emitting particle systems.
      if(Mathf.Abs(localVelocityX) > 2.5f){
        isDrifting = true;
        DriftCarPS();
      }else{
        isDrifting = false;
        DriftCarPS();
      }
      // The following part sets the throttle power to 1 smoothly.
      throttleAxis = throttleAxis + (Time.deltaTime * 3f);
      if(throttleAxis > 1f){
        throttleAxis = 1f;
      }
      //If the car is going backwards, then apply brakes in order to avoid strange
      //behaviours. If the local velocity in the 'z' axis is less than -1f, then it
      //is safe to apply positive torque to go forward.
      if(localVelocityZ < -1f){
        Brakes();
      }else{
        // Раньше тяга обрубалась резким скачком (100% -> 0%) ровно в момент пересечения
        // maxSpeed - вместо этого плавно снижаем тягу на последних 20% разгона.
        float taperStart = maxSpeed * 0.8f;
        float torqueScale = 1f - Mathf.Clamp01((carSpeed - taperStart) / (maxSpeed - taperStart));
        float torque = (accelerationMultiplier * 50f) * throttleAxis * torqueScale;

        frontLeftCollider.brakeTorque = 0;
        frontLeftCollider.motorTorque = torque;
        frontRightCollider.brakeTorque = 0;
        frontRightCollider.motorTorque = torque;
        rearLeftCollider.brakeTorque = 0;
        rearLeftCollider.motorTorque = torque;
        rearRightCollider.brakeTorque = 0;
        rearRightCollider.motorTorque = torque;
      }
    }

    // This method apply negative torque to the wheels in order to go backwards.
    public void GoReverse(){
      //If the forces aplied to the rigidbody in the 'x' asis are greater than
      //3f, it means that the car is losing traction, then the car will start emitting particle systems.
      if(Mathf.Abs(localVelocityX) > 2.5f){
        isDrifting = true;
        DriftCarPS();
      }else{
        isDrifting = false;
        DriftCarPS();
      }
      // The following part sets the throttle power to -1 smoothly.
      throttleAxis = throttleAxis - (Time.deltaTime * 3f);
      if(throttleAxis < -1f){
        throttleAxis = -1f;
      }
      //If the car is still going forward, then apply brakes in order to avoid strange
      //behaviours. If the local velocity in the 'z' axis is greater than 1f, then it
      //is safe to apply negative torque to go reverse.
      if(localVelocityZ > 1f){
        Brakes();
      }else{
        // См. комментарий в GoForward() - та же плавная отсечка тяги вместо резкого
        // скачка 100% -> 0%, чтобы не было "качелей" на пороге maxReverseSpeed.
        float taperStart = maxReverseSpeed * 0.8f;
        float torqueScale = 1f - Mathf.Clamp01((Mathf.Abs(carSpeed) - taperStart) / (maxReverseSpeed - taperStart));
        float torque = (accelerationMultiplier * 50f) * throttleAxis * torqueScale;

        frontLeftCollider.brakeTorque = 0;
        frontLeftCollider.motorTorque = torque;
        frontRightCollider.brakeTorque = 0;
        frontRightCollider.motorTorque = torque;
        rearLeftCollider.brakeTorque = 0;
        rearLeftCollider.motorTorque = torque;
        rearRightCollider.brakeTorque = 0;
        rearRightCollider.motorTorque = torque;
      }
    }

    //The following function set the motor torque to 0 (in case the user is not pressing either W or S).
    public void ThrottleOff(){
      frontLeftCollider.motorTorque = 0;
      frontRightCollider.motorTorque = 0;
      rearLeftCollider.motorTorque = 0;
      rearRightCollider.motorTorque = 0;
    }

    // The following method decelerates the speed of the car according to the decelerationMultiplier variable, where
    // 1 is the slowest and 10 is the fastest deceleration. This method is called by the function InvokeRepeating,
    // usually every 0.1f when the user is not pressing W (throttle), S (reverse) or Space bar (handbrake).
    public void DecelerateCar(){
      if(Mathf.Abs(localVelocityX) > 2.5f){
        isDrifting = true;
        DriftCarPS();
      }else{
        isDrifting = false;
        DriftCarPS();
      }
      // The following part resets the throttle power to 0 smoothly.
      if(throttleAxis != 0f){
        if(throttleAxis > 0f){
          throttleAxis = throttleAxis - (Time.deltaTime * 10f);
        }else if(throttleAxis < 0f){
            throttleAxis = throttleAxis + (Time.deltaTime * 10f);
        }
        if(Mathf.Abs(throttleAxis) < 0.15f){
          throttleAxis = 0f;
        }
      }
      carRigidbody.linearVelocity = carRigidbody.linearVelocity * (1f / (1f + (0.025f * decelerationMultiplier)));
      // Since we want to decelerate the car, we are going to remove the torque from the wheels of the car.
      frontLeftCollider.motorTorque = 0;
      frontRightCollider.motorTorque = 0;
      rearLeftCollider.motorTorque = 0;
      rearRightCollider.motorTorque = 0;
      // If the magnitude of the car's velocity is less than 0.25f (very slow velocity), then stop the car completely and
      // also cancel the invoke of this method.
      if(carRigidbody.linearVelocity.magnitude < 0.25f){
        carRigidbody.linearVelocity = Vector3.zero;
        CancelInvoke("DecelerateCar");
      }
    }

    // Даёт скриптам (например, AI-водителю) доступ на чтение/изменение maxSpeed, которое
    // спрятано из инспектора (private), но должно оставаться программно управляемым
    // (например, для rubber-banding - временного буста скорости отстающего соперника).
    public int GetMaxSpeed(){
      return maxSpeed;
    }

    // Баланс машин (CarBalance) - разгон задаётся в начале раунда.
    public void SetAccelerationMultiplier(int value){
      accelerationMultiplier = value;
    }

    // Баланс машин (CarBalance): управляемость - предельный угол колёс и скорость руления.
    public void SetHandling(int steeringAngle, float steeringRate){
      maxSteeringAngle = steeringAngle;
      steeringSpeed = steeringRate;
    }

    public void SetMaxSpeed(int newMaxSpeed){
      maxSpeed = newMaxSpeed;
    }

    // This function applies brake torque to the wheels according to the brake force given by the user.
    public void Brakes(){
      frontLeftCollider.brakeTorque = brakeForce;
      frontRightCollider.brakeTorque = brakeForce;
      rearLeftCollider.brakeTorque = brakeForce;
      rearRightCollider.brakeTorque = brakeForce;
    }

    // This function is used to make the car lose traction. By using this, the car will start drifting. The amount of traction lost
    // will depend on the handbrakeDriftMultiplier variable. If this value is small, then the car will not drift too much, but if
    // it is high, then you could make the car to feel like going on ice.
    public void Handbrake(){
      CancelInvoke("RecoverTraction");
      // We are going to start losing traction smoothly, there is were our 'driftingAxis' variable takes
      // place. This variable will start from 0 and will reach a top value of 1, which means that the maximum
      // drifting value has been reached. It will increase smoothly by using the variable Time.deltaTime.
      driftingAxis = driftingAxis + (Time.deltaTime);
      float secureStartingPoint = driftingAxis * FLWextremumSlip * handbrakeDriftMultiplier;

      if(secureStartingPoint < FLWextremumSlip){
        driftingAxis = FLWextremumSlip / (FLWextremumSlip * handbrakeDriftMultiplier);
      }
      if(driftingAxis > 1f){
        driftingAxis = 1f;
      }
      //If the forces aplied to the rigidbody in the 'x' asis are greater than
      //3f, it means that the car lost its traction, then the car will start emitting particle systems.
      if(Mathf.Abs(localVelocityX) > 2.5f){
        isDrifting = true;
      }else{
        isDrifting = false;
      }
      //If the 'driftingAxis' value is not 1f, it means that the wheels have not reach their maximum drifting
      //value, so, we are going to continue increasing the sideways friction of the wheels until driftingAxis
      // = 1f.
      if(driftingAxis < 1f){
        FLwheelFriction.extremumSlip = FLWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        frontLeftCollider.sidewaysFriction = FLwheelFriction;

        FRwheelFriction.extremumSlip = FRWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        frontRightCollider.sidewaysFriction = FRwheelFriction;

        RLwheelFriction.extremumSlip = RLWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        rearLeftCollider.sidewaysFriction = RLwheelFriction;

        RRwheelFriction.extremumSlip = RRWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        rearRightCollider.sidewaysFriction = RRwheelFriction;
      }

      // Whenever the player uses the handbrake, it means that the wheels are locked, so we set 'isTractionLocked = true'
      // and, as a consequense, the car starts to emit trails to simulate the wheel skids.
      isTractionLocked = true;
      DriftCarPS();

    }

    // This function is used to emit both the particle systems of the tires' smoke and the trail renderers of the tire skids
    // depending on the value of the bool variables 'isDrifting' and 'isTractionLocked'.
    public void DriftCarPS(){

      if(useEffects){
        try{
          if(isDrifting){
            RLWParticleSystem.Play();
            RRWParticleSystem.Play();
          }else if(!isDrifting){
            RLWParticleSystem.Stop();
            RRWParticleSystem.Stop();
          }
        }catch(Exception ex){
          Debug.LogWarning(ex);
        }

        try{
          if((isTractionLocked || Mathf.Abs(localVelocityX) > 5f) && Mathf.Abs(carSpeed) > 12f){
            RLWTireSkid.emitting = true;
            RRWTireSkid.emitting = true;
          }else {
            RLWTireSkid.emitting = false;
            RRWTireSkid.emitting = false;
          }
        }catch(Exception ex){
          Debug.LogWarning(ex);
        }
      }else if(!useEffects){
        if(RLWParticleSystem != null){
          RLWParticleSystem.Stop();
        }
        if(RRWParticleSystem != null){
          RRWParticleSystem.Stop();
        }
        if(RLWTireSkid != null){
          RLWTireSkid.emitting = false;
        }
        if(RRWTireSkid != null){
          RRWTireSkid.emitting = false;
        }
      }

    }

    // This function is used to recover the traction of the car when the user has stopped using the car's handbrake.
    public void RecoverTraction(){
      isTractionLocked = false;
      driftingAxis = driftingAxis - (Time.deltaTime / 1.5f);
      if(driftingAxis < 0f){
        driftingAxis = 0f;
      }

      //If the 'driftingAxis' value is not 0f, it means that the wheels have not recovered their traction.
      //We are going to continue decreasing the sideways friction of the wheels until we reach the initial
      // car's grip.
      if(FLwheelFriction.extremumSlip > FLWextremumSlip){
        FLwheelFriction.extremumSlip = FLWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        frontLeftCollider.sidewaysFriction = FLwheelFriction;

        FRwheelFriction.extremumSlip = FRWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        frontRightCollider.sidewaysFriction = FRwheelFriction;

        RLwheelFriction.extremumSlip = RLWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        rearLeftCollider.sidewaysFriction = RLwheelFriction;

        RRwheelFriction.extremumSlip = RRWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
        rearRightCollider.sidewaysFriction = RRwheelFriction;

        Invoke("RecoverTraction", Time.deltaTime);

      }else if (FLwheelFriction.extremumSlip < FLWextremumSlip){
        FLwheelFriction.extremumSlip = FLWextremumSlip;
        frontLeftCollider.sidewaysFriction = FLwheelFriction;

        FRwheelFriction.extremumSlip = FRWextremumSlip;
        frontRightCollider.sidewaysFriction = FRwheelFriction;

        RLwheelFriction.extremumSlip = RLWextremumSlip;
        rearLeftCollider.sidewaysFriction = RLwheelFriction;

        RRwheelFriction.extremumSlip = RRWextremumSlip;
        rearRightCollider.sidewaysFriction = RRwheelFriction;

        driftingAxis = 0f;
      }
    }

}
