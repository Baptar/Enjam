using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Ouvre une porte puis la claque : l'ouverture est rapide, la fermeture accélère
/// jusqu'à l'impact, avec un petit rebond et un tremblement pour l'intensité.
/// Le pivot du GameObject de la porte doit être sur la charnière.
/// </summary>
public class DoorSlam : MonoBehaviour
{
    [Tooltip("La porte à faire pivoter (son pivot = la charnière). Vide = ce GameObject")]
    [SerializeField] private GameObject door;
    [Tooltip("Axe de rotation de la charnière, en espace local du parent (Y = porte classique)")]
    [SerializeField] private Vector3 hingeAxis = Vector3.up;

    [Header("Open")]
    [SerializeField] private float durationIn = 0.10f;
    [Tooltip("Angle d'ouverture en degrés (négatif pour ouvrir dans l'autre sens)")]
    [SerializeField] private float angle = 70.0f;
    [SerializeField] private Ease easeIn = Ease.OutQuad;
    [Tooltip("Temps (s) où la porte reste ouverte avant de claquer")]
    [SerializeField] private float holdOpen = 0.0f;

    [Header("Close (slam)")]
    [SerializeField] private float durationOut = 0.07f;
    [Tooltip("Une courbe qui accélère jusqu'à la fin = claquement sec (InQuart, InExpo...)")]
    [SerializeField] private Ease easeOut = Ease.InQuart;

    [Header("Impact")]
    [Tooltip("Rebond de la porte contre le chambranle (degrés, dans le sens de l'ouverture)")]
    [SerializeField] private float reboundAngle = 4.0f;
    [SerializeField] private float reboundDuration = 0.12f;
    [Tooltip("Tremblement de la porte à l'impact (unités Unity). 0 = aucun")]
    [SerializeField] private float shakeStrength = 0.03f;
    [SerializeField] private float shakeDuration = 0.15f;
    [SerializeField] private int shakeVibrato = 25;
    [Tooltip("Déclenché à l'instant exact où la porte touche le chambranle : branche ici le son (FMOD, etc.)")]
    [SerializeField] private UnityEvent onImpact;

    [Header("Son d'impact (Unity AudioSource)")]
    [Tooltip("Joue automatiquement un son au hasard à l'impact (jamais le même deux fois de suite)")]
    [SerializeField] private bool playSoundOnImpact = true;
    [SerializeField] private AudioClip[] impactSound;
    [Tooltip("Vide = cherche un AudioSource sur cet objet, puis sur la porte")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private float minPitch = 0.9f;
    [SerializeField] private float maxPitch = 1.1f;
    [Range(0f, 1f)]
    [SerializeField] private float minVolume = 0.8f;
    [Range(0f, 2f)]
    [SerializeField] private float maxVolume = 1.0f;

    private Transform doorTransform;
    private Quaternion closedRotation;
    private Vector3 closedPosition;
    private Sequence slamSequence;
    private Tween shakeTween;
    private int lastClip = -1;

    /// <summary>Délai entre l'appel de Slam() et l'impact (ouverture + pause + fermeture).</summary>
    public float ImpactDelay => durationIn + holdOpen + durationOut;

    private void Awake()
    {
        doorTransform = door != null ? door.transform : transform;
        closedRotation = doorTransform.localRotation;
        closedPosition = doorTransform.localPosition;
    }

    [ContextMenu("Slam")]
    public void Slam()
    {
        if (doorTransform == null) Awake();

        // Si la porte est déjà en mouvement (claquements rapprochés), on repart de sa position actuelle
        slamSequence?.Kill();
        shakeTween?.Kill();
        doorTransform.localPosition = closedPosition;

        Vector3 axis = hingeAxis.sqrMagnitude > 0.0001f ? hingeAxis.normalized : Vector3.up;
        Quaternion from = doorTransform.localRotation;
        Quaternion open = closedRotation * Quaternion.AngleAxis(angle, axis);
        Quaternion rebound = closedRotation * Quaternion.AngleAxis(Mathf.Sign(angle) * reboundAngle, axis);

        slamSequence = DOTween.Sequence();

        // Ouverture
        slamSequence.Append(Rotate(from, open, durationIn, easeIn));
        if (holdOpen > 0f) slamSequence.AppendInterval(holdOpen);

        // Fermeture : accélère jusqu'au chambranle
        slamSequence.Append(Rotate(open, closedRotation, durationOut, easeOut));

        // Impact
        slamSequence.AppendCallback(Impact);

        // Rebond : la porte rebondit légèrement puis se re-plaque
        if (reboundAngle > 0f && reboundDuration > 0f)
        {
            slamSequence.Append(Rotate(closedRotation, rebound, reboundDuration * 0.4f, Ease.OutQuad));
            slamSequence.Append(Rotate(rebound, closedRotation, reboundDuration * 0.6f, Ease.InQuad));
        }
    }

    private void Impact()
    {
        onImpact?.Invoke();
        if (playSoundOnImpact) PlayRandom();

        if (shakeStrength > 0f && shakeDuration > 0f)
        {
            shakeTween = doorTransform
                .DOShakePosition(shakeDuration, shakeStrength, shakeVibrato, 90f, false, true)
                .OnKill(() => doorTransform.localPosition = closedPosition);
        }
    }

    // Valeurs de départ/arrivée explicites + SlerpUnclamped : les eases avec dépassement (Back, Elastic) restent corrects
    private Tween Rotate(Quaternion from, Quaternion to, float duration, Ease ease)
    {
        return DOVirtual.Float(0f, 1f, Mathf.Max(0.01f, duration),
                v => doorTransform.localRotation = Quaternion.SlerpUnclamped(from, to, v))
            .SetEase(ease);
    }

    private void OnDestroy()
    {
        slamSequence?.Kill();
        shakeTween?.Kill();
    }
    
    /// <summary>Joue un son d'impact au hasard (jamais le même deux fois de suite), avec pitch et volume aléatoires.</summary>
    public void PlayRandom()
    {
        if (impactSound == null || impactSound.Length == 0)
            return;

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && doorTransform != null)
            {
                audioSource = doorTransform.GetComponent<AudioSource>();
            }
            if (audioSource == null)
            {
                Debug.LogWarning("[DoorSlam] Aucun AudioSource assigné ni trouvé.", this);
                return;
            }
        }

        int randomIndex;

        do
        {
            randomIndex = Random.Range(0, impactSound.Length);
        }
        while (impactSound.Length > 1 && randomIndex == lastClip);

        lastClip = randomIndex;

        AudioClip clip = impactSound[randomIndex];
        if (clip == null) return;

        audioSource.pitch = Random.Range(minPitch, maxPitch);
        float volume = Random.Range(minVolume, maxVolume);

        audioSource.PlayOneShot(clip, volume);
    }
}