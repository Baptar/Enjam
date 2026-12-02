using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;


public class PlayerManager : MonoBehaviour
{
    [Serializable]
    public enum ELookMode
    {
        Normal, 
        Peephole,
        CantLook,
        TargetPoint
    }
    
    [Header("Light")]
    public Light cameraLight;
    
    [Header("Rotation Normal Settings")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Transform cameraRoot;
    [SerializeField] private SettingsManager settingsManager;
    [SerializeField] private float lookSpeed     = 2f;
    [SerializeField] private float mouseLookSpeed = 0.1f;
    [SerializeField] private float gamepadLookSpeed = 0.65f;
    [SerializeField] private float lookXTopLimit = 45f;
    [SerializeField] private float lookXBotLimit = 55f;
    private float rotationY = 0f;
    private bool _usingGamepad;
    private const float GamepadReferenceFps = 60f;
    [Header("Look Smoothing")]
    [SerializeField] private float lookSmoothing = 10f;
    private float _pendingYaw;
    private float _pendingPitch;

    [Space(2)] [Header("Rotation Peephole Settings")]
    [SerializeField] private float peepholeSensitivity = 0.5f;
    [SerializeField] private float peepholeMaxOffset   = 0.3f;
    [SerializeField] private float peepholeSmoothing   = 8f;
    [SerializeField] private float peepholeMaxAngle    = 40f;
    private PeepholeSceneRoot peepholeRoot;
    private Vector3           peepholeBasePosition;
    private Quaternion        peepholeBaseRotation;
    private Vector2           peepholeOffset;        
    private Vector2           peepholeCurrentOffset;
    private bool              isInJudasMode;
    
    [Space(5)]
    [Header("Head Bob")]
    [SerializeField] private bool enableHeadBob  = true;
    [SerializeField] private float bobFrequency  = 2.0f;
    [SerializeField] private float bobAmplitudeY = 0.035f;
    [SerializeField] private float bobAmplitudeX = 0.018f;
    [SerializeField] private float bobSmoothing  = 10f;
    private float   _bobTimer;
    private Vector3 _bobPosCurrent;

    [Space(5)]
    [Header("Breath")]
    [SerializeField] private bool enableBreath       = true;
    [SerializeField] private float breathFrequency   = 0.5f;
    [SerializeField] private float breathPitchAmount = 0.4f;
    [SerializeField] private float breathRollAmount  = 0.15f;
    [SerializeField] private float breathWalkMult    = 1.8f;
    [SerializeField] private float breathSmoothing   = 3f;
    private Quaternion _breathCurrent = Quaternion.identity;

    [Space(5)]
    [Header("Sway")]
    [SerializeField] private bool enableSway       = true;
    [SerializeField] private float swayRollAmount  = 2.5f;
    [SerializeField] private float swayPitchAmount = 1.2f;
    [SerializeField] private float swaySmoothing   = 5f;
    private Quaternion _swayCurrent = Quaternion.identity;
    private Vector3    _cameraInitialLocalPos;
    
    [Space(10)]
    [Header("Movement Settings")]
    [SerializeField] private float gravityScale = 9.81f;
    [SerializeField] private float walkSpeed    = 3f;
    [SerializeField] private bool canMove       = true;
    [SerializeField] private float acceleration = 8f;
    [SerializeField] private float deceleration = 12f;
    [HideInInspector] public float baseGravityScale;
    [HideInInspector] public float baseWalkSpeed;
    [HideInInspector] public Vector3 baseScale;
    private float _currentSpeed = 0f;
    
    [Space(5)]
    [Header("Raycast Settings")]
    [SerializeField] private float raycastDistance = 2f;
    [SerializeField] private LayerMask raycastLayerMask;
    
    [Space(5)]
    [Header("Grabbable Settings")]
    [SerializeField] private Transform objectGrabPointTransform;
    [SerializeField] private Transform objectGrabPointPaperTransform;
    
    [Space(10)]
    [Header("DEBUG")]
    [SerializeField] private ELookMode lookMode = ELookMode.Normal;
    [Space(2)]
    [Header("Inventory")]
    [SerializeField] private ObjectGrabbable grabbedObject = null;
    [SerializeField] private ObjectInteractable objectInteractable;
    [SerializeField] private bool bHasBeer = false;
    [SerializeField] private bool bHasRadio = false;
    [SerializeField] private bool bHasJuda = false;
    [SerializeField] private bool bHasPile = false;
    [SerializeField] private bool bHasShovel = false;
    [Space(2)]
    [Header("Zone")]
    [SerializeField] private bool bInBenchZone = false;

   [HideInInspector] public bool bWalking;
    
    private CharacterController characterController;
    private PlayerInputController playerInputController;
    private bool bReading = false;
    public bool bInInteractionZone = false;
    private bool bPaused = false;
    private Vector2 _currentMove;
    
    public void SetPaused(bool value)
    {
        bPaused = value;
        if (value) _currentMove = Vector2.zero;
    }
    
    // Start is called before the first frame update
    void Start()
    {
        playerInputController = MainManager.instance.PlayerInputManager;
        characterController   = GetComponent<CharacterController>();
        Cursor.lockState      = CursorLockMode.Locked;
        Cursor.visible        = false;
        FisheyePostProcess.GlobalStrengthOverride = false;
        _cameraInitialLocalPos = GetPlayerCamera().transform.localPosition;
        _swayCurrent           = Quaternion.identity;
        baseGravityScale       = gravityScale;
        baseWalkSpeed          = walkSpeed;
        baseScale              = transform.localScale;
        
        MainManager.instance.PlayerInputManager.OnInteractPressed += OnInteract;
    }

    // Update is called once per frame
    void Update()
    {
        if (bPaused) return;
        
        #region Raycast
        // Raycast Elements
        if (lookMode != ELookMode.Normal)
        {
            MainManager.instance.UIManager.SetCanvaTextInteract("");
            objectInteractable = null;
        }
        
        // Check is in zone and its is interactable
        else if (GetIsInInteractionZone())
        {
            if (objectInteractable != null && objectInteractable.GetInteractable())
            {
                // Get Text to display
                string textToDisplay = objectInteractable.GetInteractable() ? objectInteractable.GetTextInteract() : objectInteractable.GetTextCantInteract();
                MainManager.instance.UIManager.SetCanvaTextInteract(textToDisplay);
            }

            else
            {
                // Check reycasting something
                if (!Physics.Raycast(GetPlayerCamera().transform.position, GetPlayerCamera().transform.forward,
                        out RaycastHit raycastHit, raycastDistance, raycastLayerMask))
                {
                    MainManager.instance.UIManager.SetCanvaTextInteract("");
                    objectInteractable = null;
                }

                // Check if it's an interactable element
                else if (!raycastHit.collider.TryGetComponent(out objectInteractable))
                {
                    MainManager.instance.UIManager.SetCanvaTextInteract("");
                    objectInteractable = null;
                }

                else
                {
                    // Get Text to display
                    string textToDisplay = objectInteractable.GetInteractable()
                        ? objectInteractable.GetTextInteract()
                        : objectInteractable.GetTextCantInteract();
                    MainManager.instance.UIManager.SetCanvaTextInteract(textToDisplay);
                }
            }
        }
        
        else
        {
            // Check reycasting something
            if (!Physics.Raycast(GetPlayerCamera().transform.position, GetPlayerCamera().transform.forward,
                    out RaycastHit raycastHit, raycastDistance, raycastLayerMask))
            {
                MainManager.instance.UIManager.SetCanvaTextInteract("");
                objectInteractable = null;
            }
        
            // Check if it's an interactable element
            else if (!raycastHit.collider.TryGetComponent(out objectInteractable))
            {
                if (MainManager.instance.UIManager) MainManager.instance.UIManager.SetCanvaTextInteract("");
                objectInteractable = null;
            }

            else
            {
                // Get Text to display
                string textToDisplay = objectInteractable.GetInteractable() ? objectInteractable.GetTextInteract() : objectInteractable.GetTextCantInteract();
                MainManager.instance.UIManager.SetCanvaTextInteract(textToDisplay);
            }
        }
        #endregion
        
        #region Handles Movement
        Vector2 playerMovementInput = Vector2.ClampMagnitude(playerInputController.Move, 1f);
        bWalking = playerMovementInput.sqrMagnitude > 0.0001f;

        if (canMove)
        {
            Vector2 targetMove = playerMovementInput * GetWalkSpeed();
            float rate = bWalking ? acceleration : deceleration;
            _currentMove = Vector2.MoveTowards(_currentMove, targetMove, rate * Time.deltaTime);

            Vector3 moveDirection = new Vector3(_currentMove.x, -GetGravityScale(), _currentMove.y);
            characterController.Move(transform.rotation * moveDirection * Time.deltaTime);
        }
        else
        {
            _currentMove = Vector2.zero;
        }
        #endregion
        
        #region Handles Rotation
        if (lookMode != ELookMode.Normal)
        {
            _pendingYaw = 0f;
            _pendingPitch = 0f;
        }
        
        switch (lookMode)
        {
            case ELookMode.TargetPoint: break;
            case ELookMode.CantLook: return;
            case ELookMode.Normal: HandleNormalRotation(); break;
            case ELookMode.Peephole: HandlePeepholeRotation(); return;
        }
        #endregion
        
        #region Camera Feel
        if (enableHeadBob) HandleBob();
        if (enableBreath) HandleBreath();
        if (enableSway) HandleSway();
        ApplyCameraFeel();
        #endregion
    }

    #region Rotation
    // Souris : déplacement depuis la dernière frame, déjà indépendant des FPS.
    // Manette : position du stick (une vitesse), à multiplier par le temps écoulé.
    private Vector2 GetLookDelta()
    {
        Vector2 look = playerInputController.Look;
        return _usingGamepad ? look * (Time.deltaTime * GamepadReferenceFps) : look;
    }

    private void HandleNormalRotation()
    {
        Vector2 delta = GetLookDelta();

        _pendingYaw   += delta.x * lookSpeed;
        _pendingPitch -= delta.y * lookSpeed;

        float t = 1f - Mathf.Exp(-lookSmoothing * Time.deltaTime);

        float yawStep = _pendingYaw * t;
        _pendingYaw -= yawStep;
        transform.rotation *= Quaternion.Euler(0f, yawStep, 0f);

        float pitchStep = _pendingPitch * t;
        float newPitch  = Mathf.Clamp(rotationY + pitchStep, -lookXBotLimit, lookXTopLimit);
        bool  clamped   = !Mathf.Approximately(newPitch, rotationY + pitchStep);
        rotationY       = newPitch;
        _pendingPitch   = clamped ? 0f : _pendingPitch - pitchStep;
    }

    private void HandlePeepholeRotation()
    {
        if (peepholeRoot == null) return;

        Vector2 look = GetLookDelta();

        // get target rotation
        peepholeOffset += look * peepholeSensitivity;
        peepholeOffset.x = Mathf.Clamp(peepholeOffset.x, -peepholeMaxAngle, peepholeMaxAngle);
        peepholeOffset.y = Mathf.Clamp(peepholeOffset.y, -peepholeMaxAngle, peepholeMaxAngle);

        // smooth
        peepholeCurrentOffset = Vector2.Lerp(
            peepholeCurrentOffset,
            peepholeOffset,
            Time.deltaTime * peepholeSmoothing
        );

        // local rotation
        peepholeRoot.PeepholeCamera.transform.rotation = 
            peepholeBaseRotation * Quaternion.Euler(-peepholeCurrentOffset.y, peepholeCurrentOffset.x, 0f);
    }
    #endregion
    
    #region Camera Feel
    private void HandleBob()
    {
        Vector3 targetPos = Vector3.zero;

        if (GetIsWalking() && GetCanMove())
        {
            _bobTimer += Time.deltaTime * bobFrequency;
            targetPos.y = Mathf.Sin(_bobTimer) * bobAmplitudeY;
            targetPos.x = Mathf.Sin(_bobTimer * 2f) * bobAmplitudeX;
        }

        _bobPosCurrent = Vector3.Lerp(_bobPosCurrent, targetPos, Time.deltaTime * bobSmoothing);
    }

    private void HandleBreath()
    {
        float pitch = Mathf.Sin(Time.time * breathFrequency * Mathf.PI * 2f) * breathPitchAmount;
        float roll  = Mathf.Sin(Time.time * breathFrequency * Mathf.PI * 2f * 0.5f) * breathRollAmount;

        Quaternion breathTarget = Quaternion.Euler(pitch, 0f, roll);
        _breathCurrent = Quaternion.Slerp(_breathCurrent, breathTarget, Time.deltaTime * breathSmoothing);
    }

    private void HandleSway()
    {
        Vector2 look = playerInputController.Look;

        Quaternion targetRoll  = Quaternion.AngleAxis(-look.x * swayRollAmount,  Vector3.forward);
        Quaternion targetPitch = Quaternion.AngleAxis(-look.y * swayPitchAmount, Vector3.right);
        _swayCurrent = Quaternion.Slerp(_swayCurrent, targetRoll * targetPitch, Time.deltaTime * swaySmoothing);
    }
    
    private void ApplyCameraFeel()
    {
        if (enableHeadBob) GetPlayerCamera().transform.localPosition = _cameraInitialLocalPos + _bobPosCurrent;

        Quaternion verticalRotation = Quaternion.Euler(rotationY, 0, 0);
        Quaternion breathValue      = enableBreath ? _breathCurrent : Quaternion.identity;
        Quaternion swayValue        = enableSway   ? _swayCurrent   : Quaternion.identity;

        GetPlayerCamera().transform.localRotation = verticalRotation * swayValue * breathValue;
    }
    #endregion
    
    private void OnEnable()
    {
        InputSystem.onEvent += OnInputEvent;
    }

    private void OnDisable()
    {
        InputSystem.onEvent -= OnInputEvent;
    }
    
    private void OnInputEvent(InputEventPtr eventPtr, InputDevice device)
    {
        if (!eventPtr.IsA<StateEvent>() && !eventPtr.IsA<DeltaStateEvent>())
            return;

        if (device is Gamepad)
        {
            _usingGamepad = true;
            lookSpeed = settingsManager.Sensibility * gamepadLookSpeed;
        }
        else if (device is Mouse)
        {
            _usingGamepad = false;
            lookSpeed = settingsManager.Sensibility * mouseLookSpeed;
        }
    }

    private void OnInteract()
    {
        if (bPaused) return;
        
        if (bReading)
        {
            SetIsReading(false);
            SetGrabbedObject(null);
            MainManager.instance.PaperManager.RemovePaper();
            return;
        }

        if (lookMode == ELookMode.Peephole && isInJudasMode)
        {
            StartCoroutine(MainManager.instance.JudasesManager.ExitJudas());
        }
        
        if (objectInteractable) 
        {
            objectInteractable.Interact(); 
        }
    }

    public void Drop()
    {
        if (!GetGrabbedObject()) return;
        
        GetGrabbedObject().Drop();
        SetGrabbedObject(null);
    }

    public void LookPoint(Vector3 targetPoint, float duration = 0.5f, Ease ease = Ease.InOutFlash)
    {
        SetCanMove(false);
        ELookMode previousLookMode = GetLookMode();
        SetLookMode(ELookMode.TargetPoint);
        
        Vector3 direction = (targetPoint - GetPlayerCamera().transform.position).normalized;
        float targetBodyY = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float targetRotationY = Mathf.Clamp(-Mathf.Asin(direction.y) * Mathf.Rad2Deg, -lookXBotLimit, lookXTopLimit);
        
        Vector3 targetRotation = new Vector3(0f, targetBodyY, 0f);
        
        Sequence sequence = DOTween.Sequence();
        sequence.Append(transform.DORotate(targetRotation, duration).SetEase(ease))
            .Join( DOTween.To(() => rotationY, x => rotationY = x, targetRotationY, duration).SetEase(ease))
            .OnComplete(() =>
            {
                SetCanMove(true);
                SetLookMode(previousLookMode);
            });
    }
    
    public void FocusTarget(Transform target, float holdDuration = 2f, float transitionDuration = 0.5f)
    {
        StartCoroutine(FocusTargetCoroutine(target, holdDuration, transitionDuration));
    }

    private IEnumerator FocusTargetCoroutine(Transform target, float holdDuration, float transitionDuration)
    {
        SetCanMove(false);
        SetLookMode(ELookMode.TargetPoint);

        float elapsed           = 0f;
        Quaternion startBodyRot = transform.rotation;
        float startRotationY    = rotationY;

        while (elapsed < transitionDuration)
        {
            float t      = elapsed / transitionDuration;
            float smooth = Mathf.SmoothStep(0f, 1f, t);

            Vector3 dir              = (target.position - GetPlayerCamera().transform.position).normalized;
            float targetBodyY        = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float targetRotationY    = Mathf.Clamp(-Mathf.Asin(dir.y) * Mathf.Rad2Deg, -lookXBotLimit, lookXTopLimit);

            transform.rotation = Quaternion.Slerp(startBodyRot, Quaternion.Euler(0f, targetBodyY, 0f), smooth);
            rotationY          = Mathf.Lerp(startRotationY, targetRotationY, smooth);

            elapsed += Time.deltaTime;
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < holdDuration)
        {
            Vector3 dir           = (target.position - GetPlayerCamera().transform.position).normalized;
            float targetBodyY     = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float targetRotationY = Mathf.Clamp(-Mathf.Asin(dir.y) * Mathf.Rad2Deg, -lookXBotLimit, lookXTopLimit);

            transform.rotation = Quaternion.Euler(0f, targetBodyY, 0f);
            rotationY          = targetRotationY;

            elapsed += Time.deltaTime;
            yield return null;
        }
        
        ResetCamLook(target.position);
        SetCanMove(true);
        SetLookMode(ELookMode.Normal);
    }

    public void ResetCamLook(Vector3 target)
    {
        Vector3 finalDir      = (target - GetPlayerCamera().transform.position).normalized;
        transform.rotation    = Quaternion.Euler(0f, Mathf.Atan2(finalDir.x, finalDir.z) * Mathf.Rad2Deg, 0f);
        rotationY             = Mathf.Clamp(-Mathf.Asin(finalDir.y) * Mathf.Rad2Deg, -lookXBotLimit, lookXTopLimit);
    }
    
    public void TeleportTo(Transform target, float? cameraPitch = null)
    {
        if (target == null) return;

        // Le CharacterController écrase la position : on le coupe le temps du TP
        characterController.enabled = false;

        transform.position = target.position;
        transform.rotation = Quaternion.Euler(0f, target.eulerAngles.y, 0f);

        characterController.enabled = true;

        // Pitch de la caméra (clamp avec tes limites)
        if (cameraPitch.HasValue)
            rotationY = Mathf.Clamp(cameraPitch.Value, -lookXBotLimit, lookXTopLimit);

        // On évite que la rotation/vitesse en attente "fuite" après le TP
        _pendingYaw   = 0f;
        _pendingPitch = 0f;
        _currentMove  = Vector2.zero;
    }
    
    #region Getter
    // Component
    public Camera GetPlayerCamera() => playerCamera;
    public Transform GetObjectGrabPointTransform() => objectGrabPointTransform;
    public Transform GetObjectGrabPointPaperTransform() => objectGrabPointPaperTransform;
    
    // Movement
    public bool GetCanMove() => canMove;
    public float GetWalkSpeed() => walkSpeed;
    public ELookMode GetLookMode() => lookMode;

    public bool GetIsWalking() => bWalking;
    public float GetGravityScale() => gravityScale;
    public float GetPlayerRotationY() => rotationY;
    
    // Inventory
    public bool GetHasBeer() => bHasBeer;
    public bool GetHasRadio() => bHasRadio;
    public bool GetHasJuda() => bHasJuda;
    public bool GetHasPile() => bHasPile;
    public bool GetHasShovel() => bHasShovel;
    public ObjectGrabbable GetGrabbedObject() => grabbedObject;
    
    //Zone
    public bool GetInBenchZone() => bInBenchZone;
    public bool GetIsReading() => bReading;
    public bool GetIsInInteractionZone() => bInInteractionZone;
    #endregion
    
    #region Setter
    public void EnableCollision(bool value) => GetComponent<Collider>().enabled = value;
    
    // Movement
    public void SetCanMove(bool value) => canMove = value;
    public void SetWalkSpeed(float value) => walkSpeed = value;
    public void SetGravityScale(float value) => gravityScale = value;
    public void SetPlayerRotationY(float value) => rotationY = value;
    public void SetLookMode(ELookMode value) => lookMode = value;

    public void SetPeepholeRoot(PeepholeSceneRoot value)
    {
        peepholeRoot = value;
        peepholeBasePosition = value.PeepholeCamera.transform.position;
        peepholeBaseRotation = value.PeepholeCamera.transform.rotation;
        peepholeOffset = Vector2.zero;
        peepholeCurrentOffset = Vector2.zero;    
    }
    
    public void SetIsInJudasMode(bool value) => isInJudasMode = value;
    
    // Inventory
    public void SetHasBeer(bool value) => bHasBeer = value;
    public void SetHasRadio(bool value) => bHasRadio = value;
    public void SetHasJuda(bool value) => bHasJuda = value;
    public void SetHasPile(bool value) => bHasPile = value;
    public void SetHasShovel(bool value) => bHasShovel = value;
    public void SetGrabbedObject(ObjectGrabbable value) => grabbedObject = value;
    public void SetObjectInteractable(ObjectInteractable value) => objectInteractable = value;
    
    // Zone
    public void SetInBenchZone(bool value) => bInBenchZone = value;
    public void SetIsReading(bool value) => bReading = value;

    public void SetIsInInteractionZone(bool value)
    {
        bInInteractionZone = value;   
    }
    
    // raycast 
    public void SetRaycastDistance(float value) => raycastDistance = value;
    #endregion
}