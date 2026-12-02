using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Séquence caméra du TikTok.
///
/// Un SEUL tween écrit la caméra (position, rotation, FOV) : aucun conflit possible entre les phases.
///  - Phases 1-3 : départ -> siatuti -> judas, sur une trajectoire en lignes droites. La vitesse physique est
///                 continue au passage du waypoint (pas de saccade) et la caméra arrive en douceur au judas.
///  - Phase 4    : le regard vers le sol est superposé au mouvement et peut démarrer pendant l'arrivée
///                 (lookDownOverlap) pour que tout s'enchaîne sans temps mort.
///
/// Le timing est calculé à partir du DERNIER claquement de porte :
///   fin du siatuti = dernier claquement (+ impact de la porte) + delayAfterLastDoor
///   arrivée au judas = fin du siatuti + approachDuration
/// </summary>
public class CameraMovementA : MonoBehaviour
{
    [Header("Ref")]
    [SerializeField] private Camera cam;
    [SerializeField] private PaperInteract paperInteract;
    [SerializeField] private AudioClip ambianceClip;
    [SerializeField] private AudioClip startClip;
    [SerializeField] private AudioClip strangeClip;
    [SerializeField] private AudioClip cameraMovingClip;
    [SerializeField] private AudioSource cameraMovingSource;
    [Tooltip("Écran de fin (titre + available on Steam), lancé juste après MakePaperAppear")]
    [SerializeField] private EndTitleCard endTitleCard;
    [SerializeField] private bool playOnAwake = true;

    [Header("Enchaînement après le dernier claquement")]
    [Tooltip("Attend que la dernière porte ait touché le chambranle (ImpactDelay) avant de compter le délai")]
    [SerializeField] private bool waitForDoorImpact = true;
    [Tooltip("Délai (s) entre le dernier claquement et le début de l'approche du judas. 0 = enchaîne tout de suite")]
    [Min(0f)]
    [SerializeField] private float delayAfterLastDoor = 0.0f;
    [Tooltip("Durée (s) de l'approche, de la fin du siatuti jusqu'au judas")]
    [Min(0.1f)]
    [SerializeField] private float approachDuration = 5.0f;
    [Tooltip("Vitesse à l'arrivée au judas. 0 = arrive en douceur (ralentit jusqu'à l'arrêt), 1 = arrive à pleine vitesse")]
    [Range(0f, 1f)]
    [SerializeField] private float peepholeEndSpeed = 0.0f;

    [Header("Waypoints (la position ET la rotation du transform sont utilisées)")]
    [Tooltip("Où la caméra se trouve à la fin du siatuti (avance légère). Sa rotation sert de guide : la rotation reste fluide, sans arrêt à ce point")]
    [SerializeField] private Transform siatutiTarget;
    [Tooltip("Collé au judas, orienté vers la porte")]
    [SerializeField] private Transform peepholeTarget;

    [Header("FOV (phases 1-3)")]
    [SerializeField] private float fovStart = 179.0f; // Unity plafonne à 179
    [SerializeField] private float fovNormal = 60.0f;
    [SerializeField] private float introFovDuration = 1.0f;
    [SerializeField] private Ease introFovEase = Ease.InOutSine;

    [Tooltip("Le FOV atteint peepholeFov exactement à l'arrivée au judas")]
    [SerializeField] private float peepholeFov = 6.0f;
    [SerializeField] private float peepholeFovDuration = 2.5f;
    [SerializeField] private Ease peepholeFovEase = Ease.InQuad;

    [Header("4 - Descente vers le sol")]
    [Tooltip("Pause (s) au judas avant de descendre. 0 = enchaîne directement")]
    [SerializeField] private float holdAtPeephole = 0.0f;
    [Tooltip("Le regard vers le sol démarre ce nombre de secondes AVANT l'arrivée au judas (fondu fluide entre les deux). 0 = démarre à l'arrivée")]
    [Min(0f)]
    [SerializeField] private float lookDownOverlap = 0.5f;
    [Tooltip("Position basse finale (optionnel : vide = la caméra ne bouge pas, elle s'incline seulement)")]
    [SerializeField] private Transform floorTarget;
    [Tooltip("Orientation finale (regarde le sol). Si (0,0,0) et floorTarget renseigné, utilise floorTarget.rotation")]
    [SerializeField] private Vector3 floorLookEuler = new Vector3(80f, 0f, 0f);
    [SerializeField] private float lookDownDuration = 1.5f;
    [Tooltip("Ease du début du mouvement (le départ ressemble à celui-ci)")]
    [SerializeField] private Ease lookDownStartEase = Ease.InOutSine;
    [Tooltip("Ease de la fin du mouvement (la fin ressemble à celui-ci). Le passage de l'un à l'autre est un fondu progressif, sans cassure de vitesse")]
    [SerializeField] private Ease lookDownEndEase = Ease.InOutExpo;
    [SerializeField] private float floorFov = 50.0f;

    [Header("Siatuti (rythme en beats)")]
    [Tooltip("Temps (s) du beat 0 depuis le début de la séquence (début du chant)")]
    [SerializeField] private float siatutiStartTime = 1.5f;
    [Range(60f, 200f)]
    [SerializeField] private float bpm = 120.0f;
    [Tooltip("Déclenché au beat 0 : lance ici le chant (FMOD ou AudioSource)")]
    [SerializeField] private UnityEvent onChantStart;
    [SerializeField] private float onChantStartDelay;
    [Tooltip("Les portes qui claquent. À chaque claquement, une porte au hasard est choisie (jamais une des dernières utilisées).")]
    [SerializeField] private DoorSlam[] doors;
    [Tooltip("Nombre de dernières portes exclues du tirage (2 = ni la dernière ni l'avant-dernière). " +
             "Plafonné automatiquement à (nombre de portes - 1).")]
    [Min(0)]
    [SerializeField] private int doorsToAvoid = 2;
    [Tooltip("Utilise le rythme de la partition (9 notes : Sia-mo tu-tt*-an-ti-fas-cis-t*). " +
             "Décoche pour utiliser les beats de la liste 'hits' ci-dessous.")]
    [SerializeField] private bool useSiamoTuttiPattern = true;
    [Tooltip("Optionnel. Un claquement par entrée. 'beat' = position en beats depuis le beat 0 (utilisé seulement si useSiamoTuttiPattern est décoché). " +
             "Les onHit sont appelés dans les deux cas (entrée n = claquement n).")]
    [SerializeField] private RhythmHit[] hits =
    {
        new RhythmHit { beat = 0.0f }, new RhythmHit { beat = 1.0f }, new RhythmHit { beat = 2.0f },
        new RhythmHit { beat = 3.0f }, new RhythmHit { beat = 3.25f }, new RhythmHit { beat = 3.5f },
        new RhythmHit { beat = 4.5f }, new RhythmHit { beat = 4.75f }, new RhythmHit { beat = 5.0f },
    };
    
    private AudioSource audioSource;

    // Partition : 1 noire = 1 beat
    //                                       Sia  mo   tu   tt*   an    ti    fas   cis   t*
    //private static readonly float[] SiamoTuttiBeats = { 0f, 1f, 2f, 3f, 3.25f, 4.25f, 5.25f, 5.5f, 6.5f };
    private static readonly float[] SiamoTuttiBeats = { 0f, 1f, 2f, 3f, 3.5f, 4.5f, 5.5f, 6f, 7f };
    private static readonly string[] SiamoTuttiSyllables = { "Sia", "mo", "tu", "tt*", "an", "ti", "fas", "cis", "t*" };

    [System.Serializable]
    private struct RhythmHit
    {
        public float beat;
        public UnityEvent onHit;
    }

    [Header("Events")]
    [SerializeField] private UnityEvent onLookDownComplete;

    [Header("Debug (siamo tutti uniquement)")]
    [Tooltip("Logs console : beat 0, chaque claquement et le calcul de l'enchaînement après la dernière porte")]
    [SerializeField] private bool debugLogs = true;

    private Sequence sequence;
    private float playStartTime;
    private readonly List<int> recentDoors = new List<int>();
    private readonly List<int> candidateDoors = new List<int>();

    // Timeline calculée (secondes depuis le début)
    private float lastHitTime;
    private float siatutiEnd;
    private float peepholeArrival;

    private void Log(string message)
    {
        if (!debugLogs) return;
        Debug.Log($"[CameraMovementA] {Time.time - playStartTime:F2}s | {message}", this);
    }

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
    }

    private void Start()
    {
        if (playOnAwake) Play();
    }

    [ContextMenu("Play")]
    public void Play()
    {
        sequence?.Kill();

        if (cam == null || siatutiTarget == null || peepholeTarget == null)
        {
            Debug.LogError("CameraMovementA : il manque une référence (cam, siatutiTarget ou peepholeTarget).", this);
            return;
        }
        
        audioSource.PlayOneShot(startClip);
        audioSource.PlayOneShot(ambianceClip);

        recentDoors.Clear();
        sequence = BuildSequence();
        playStartTime = Time.time;

        Log($"Siamo tutti : bpm={bpm}, beat 0 à {siatutiStartTime}s, {HitCount()} claquements " +
            $"({(useSiamoTuttiPattern ? "partition" : "liste hits")})");
        Log($"Dernier claquement à {lastHitTime:F2}s -> fin du siatuti à {siatutiEnd:F2}s " +
            $"(impact={(waitForDoorImpact ? MaxDoorImpactDelay() : 0f):F2}s, delay={delayAfterLastDoor:F2}s) " +
            $"-> arrivée au judas à {peepholeArrival:F2}s");
    }

    private int HitCount()
    {
        if (useSiamoTuttiPattern) return SiamoTuttiBeats.Length;
        return hits != null ? hits.Length : 0;
    }

    private float HitBeat(int index)
    {
        return useSiamoTuttiPattern ? SiamoTuttiBeats[index] : hits[index].beat;
    }

    private UnityEvent HitEvent(int index)
    {
        return hits != null && index < hits.Length ? hits[index].onHit : null;
    }

    private float MaxDoorImpactDelay()
    {
        float max = 0f;
        if (doors == null) return max;

        foreach (DoorSlam door in doors)
        {
            if (door != null) max = Mathf.Max(max, door.ImpactDelay);
        }

        return max;
    }

    private Sequence BuildSequence()
    {
        Transform camT = cam.transform;
        float secondsPerBeat = 60f / bpm;
        int hitCount = HitCount();

        // ---------------------------------------------------------------- timeline
        lastHitTime = hitCount > 0
            ? siatutiStartTime + HitBeat(hitCount - 1) * secondsPerBeat
            : siatutiStartTime;

        float impact = waitForDoorImpact ? MaxDoorImpactDelay() : 0f;
        siatutiEnd = lastHitTime + impact + delayAfterLastDoor;
        peepholeArrival = siatutiEnd + Mathf.Max(0.1f, approachDuration);

        float lookStart = Mathf.Max(siatutiEnd, peepholeArrival + holdAtPeephole - lookDownOverlap);
        float totalDuration = lookStart + Mathf.Max(0.01f, lookDownDuration);

        // ---------------------------------------------------------------- trajectoire
        Vector3 p0 = camT.position;
        Vector3 p1 = siatutiTarget.position;
        Vector3 p2 = peepholeTarget.position;

        Quaternion r0 = camT.rotation;
        Quaternion r1 = siatutiTarget.rotation;
        Quaternion r2 = peepholeTarget.rotation;

        // Progression en distance parcourue (0..1) -> la vitesse physique reste continue au waypoint
        float len1 = Mathf.Max(0.0001f, Vector3.Distance(p0, p1));
        float len2 = Mathf.Max(0.0001f, Vector3.Distance(p1, p2));
        float progressAtSiatuti = len1 / (len1 + len2);
        float timeAtSiatuti = Mathf.Clamp(siatutiEnd / peepholeArrival, 0.05f, 0.95f);

        AnimationCurve progressCurve = BuildProgressCurve(timeAtSiatuti, progressAtSiatuti);

        // ---------------------------------------------------------------- regard au sol
        Vector3 floorPos = floorTarget != null ? floorTarget.position : p2;
        Quaternion floorRot = floorTarget != null && floorLookEuler == Vector3.zero
            ? floorTarget.rotation
            : Quaternion.Euler(floorLookEuler);

        // ---------------------------------------------------------------- FOV
        float startFov = Mathf.Min(fovStart, 179f);
        float zoomStart = Mathf.Max(introFovDuration, peepholeArrival - peepholeFovDuration);
        float zoomDuration = Mathf.Max(0.01f, peepholeArrival - zoomStart);

        cam.fieldOfView = startFov;

        // ---------------------------------------------------------------- séquence
        Sequence seq = DOTween.Sequence();

        FMODUnity.RuntimeManager.PlayOneShot("event:/Hall/EyeOnDoor");

        // Un seul tween écrit la caméra : x = temps écoulé (s)
        seq.Insert(0f, DOVirtual.Float(0f, totalDuration, totalDuration, x =>
        {
            // Phases 1-3 : trajectoire
            float p = Mathf.Clamp01(progressCurve.Evaluate(Mathf.Clamp01(x / peepholeArrival)));

            float dist = p * (len1 + len2);
            Vector3 pos = dist <= len1
                ? Vector3.Lerp(p0, p1, dist / len1)
                : Vector3.Lerp(p1, p2, (dist - len1) / len2);

            // Rotation : courbe de Bézier quadratique (de Casteljau) guidée par r1 -> aucun arrêt, aucun à-coup
            Quaternion rot = Quaternion.Slerp(Quaternion.Slerp(r0, r1, p), Quaternion.Slerp(r1, r2, p), p);

            // FOV : intro 179 -> 60, puis zoom vers le judas
            float fov = fovNormal;
            if (x < introFovDuration)
                fov = DOVirtual.EasedValue(startFov, fovNormal, x / introFovDuration, introFovEase);
            if (x > zoomStart)
                fov = DOVirtual.EasedValue(fovNormal, peepholeFov, Mathf.Clamp01((x - zoomStart) / zoomDuration), peepholeFovEase);

            
            // Phase 4 : le regard au sol est superposé (fondu depuis le mouvement en cours)
            if (x > lookStart)
            {
                // Début en lookDownStartEase, fin en lookDownEndEase : fondu progressif entre les deux courbes
                float lt = Mathf.Clamp01((x - lookStart) / lookDownDuration);
                float lv = Mathf.Lerp(
                    DOVirtual.EasedValue(0f, 1f, lt, lookDownStartEase),
                    DOVirtual.EasedValue(0f, 1f, lt, lookDownEndEase),
                    lt);
                pos = Vector3.LerpUnclamped(pos, floorPos, lv);
                rot = Quaternion.SlerpUnclamped(rot, floorRot, lv);
                fov = Mathf.LerpUnclamped(fov, floorFov, lv);
            }

            camT.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
        }).SetEase(Ease.Linear));

        // ---------------------------------------------------------------- rythme
        seq.InsertCallback(siatutiStartTime + onChantStartDelay, () =>
        {
            Log("Beat 0 : onChantStart");
            onChantStart?.Invoke();
        });

        for (int h = 0; h < hitCount; h++)
        {
            int hitIndex = h;
            float beat = HitBeat(h);
            UnityEvent evt = HitEvent(h);
            string syllable = useSiamoTuttiPattern ? SiamoTuttiSyllables[h] : "-";
            float hitTime = siatutiStartTime + beat * secondsPerBeat;

            seq.InsertCallback(hitTime, () =>
            {
                int doorIndex = SlamRandomDoor();
                Log($"Claquement #{hitIndex} \"{syllable}\" (beat {beat}, prévu à {hitTime:F2}s, porte={doorIndex}, " +
                    $"listeners={(evt != null ? evt.GetPersistentEventCount() : 0)})");
                evt?.Invoke();
            });
        }
        
        seq.InsertCallback(siatutiStartTime + onChantStartDelay + 2.5f, () =>
        {
            cameraMovingSource.volume = 0.0f;
            cameraMovingSource.PlayOneShot(cameraMovingClip);
            cameraMovingSource.DOFade(1.0f, 0.5f);
        });

        // ---------------------------------------------------------------- fin
        seq.InsertCallback(totalDuration - 1.5f, () =>
        {
            audioSource.PlayOneShot(strangeClip);
        });
        
        seq.InsertCallback(totalDuration - 0.5f, () =>
        {
            if (paperInteract != null) paperInteract.MakePaperAppear();
            if (endTitleCard != null) endTitleCard.Play();
            onLookDownComplete?.Invoke();
        });
        
        seq.InsertCallback(totalDuration + 5.0f, () =>
        {
            MainManager.instance.UIManager.FadeScreen(true, 1f);
        });
        
        seq.InsertCallback(totalDuration + 6.0f, () =>
        {
            audioSource.DOFade(0.5f, 0.5f);
        });

        return seq;
    }

    /// <summary>
    /// Courbe temps normalisé (0..1 jusqu'à l'arrivée au judas) -> distance parcourue (0..1).
    /// Démarre et arrive en douceur ; la vitesse est continue au passage du waypoint du siatuti.
    /// </summary>
    private AnimationCurve BuildProgressCurve(float timeAtSiatuti, float progressAtSiatuti)
    {
        float slope1 = progressAtSiatuti / timeAtSiatuti;
        float slope2 = (1f - progressAtSiatuti) / (1f - timeAtSiatuti);

        // Vitesse commune au waypoint (plafonnée pour que la courbe reste monotone, sans aller-retour)
        float tMid = Mathf.Min((slope1 + slope2) * 0.5f, 2.7f * Mathf.Min(slope1, slope2));
        float tEnd = Mathf.Min(slope2 * peepholeEndSpeed, 2.7f * slope2);

        return new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(timeAtSiatuti, progressAtSiatuti, tMid, tMid),
            new Keyframe(1f, 1f, tEnd, tEnd));
    }

    /// <summary>Fait claquer une porte au hasard, en évitant les dernières utilisées. Renvoie son index (-1 si aucune).</summary>
    private int SlamRandomDoor()
    {
        if (doors == null || doors.Length == 0) return -1;

        // On exclut les N dernières portes utilisées (au moins 1 porte reste toujours disponible)
        int avoidCount = Mathf.Clamp(doorsToAvoid, 0, doors.Length - 1);

        candidateDoors.Clear();
        for (int d = 0; d < doors.Length; d++)
        {
            bool recentlyUsed = false;
            for (int r = 0; r < avoidCount && r < recentDoors.Count; r++)
            {
                if (recentDoors[recentDoors.Count - 1 - r] == d) { recentlyUsed = true; break; }
            }

            if (!recentlyUsed) candidateDoors.Add(d);
        }

        int index = candidateDoors[Random.Range(0, candidateDoors.Count)];
        recentDoors.Add(index);

        if (doors[index] != null) doors[index].Slam();
        else Debug.LogWarning($"[CameraMovementA] doors[{index}] n'est pas assigné.", this);

        return index;
    }

    private void OnDestroy()
    {
        sequence?.Kill();
    }
}