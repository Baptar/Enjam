using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Écran de fin : le titre du jeu apparaît (fondu + léger zoom arrière + espacement des lettres qui se resserre),
/// puis "available on Steam" arrive juste après (fondu + petite montée). Sobre, sans effet superflu.
/// </summary>
public class EndTitleCard : MonoBehaviour
{
    [Header("Textes")]
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text subtitle;

    [Header("Timing (secondes)")]
    [Tooltip("Délai avant l'apparition du titre, compté depuis l'appel de Play() (laisse le temps de lire la feuille)")]
    [SerializeField] private float startDelay = 2.0f;
    [SerializeField] private float titleDuration = 1.0f;
    [Tooltip("Délai entre le début du titre et le début du sous-titre")]
    [SerializeField] private float subtitleDelay = 0.8f;
    [SerializeField] private float subtitleDuration = 0.7f;

    [Header("Titre")]
    [Tooltip("Espacement des lettres au départ (TMP characterSpacing) : il se resserre jusqu'à la valeur finale")]
    [SerializeField] private float titleSpacingStart = 12.0f;
    [Tooltip("Échelle de départ (1 = pas de zoom)")]
    [SerializeField] private float titleScaleStart = 1.06f;
    [SerializeField] private Ease titleEase = Ease.OutCubic;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip audioClip;
    [SerializeField] private bool playSound;

    [Header("Sous-titre")]
    [Tooltip("Distance (unités du Canvas) dont le texte monte en apparaissant. 0 = fondu seul")]
    [SerializeField] private float subtitleRise = 18.0f;
    [SerializeField] private Ease subtitleEase = Ease.OutQuad;

    [Header("Events")]
    [Tooltip("Au début de l'apparition du titre : branche ici un son (FMOD, etc.)")]
    [SerializeField] private UnityEvent onTitleShown;
    [SerializeField] private UnityEvent onSubtitleShown;

    private Sequence sequence;
    private float titleFinalSpacing;
    private Vector3 titleFinalScale;
    private Vector2 subtitleFinalPosition;
    private bool cached;

    private void Awake()
    {
        Cache();
        Hide();
    }

    private void Cache()
    {
        if (cached) return;
        cached = true;

        if (title != null)
        {
            titleFinalSpacing = title.characterSpacing;
            titleFinalScale = title.rectTransform.localScale;
        }

        if (subtitle != null) subtitleFinalPosition = subtitle.rectTransform.anchoredPosition;
    }

    /// <summary>Cache les textes (état initial).</summary>
    public void Hide()
    {
        Cache();
        sequence?.Kill();

        if (title != null)
        {
            title.alpha = 0f;
            title.characterSpacing = titleFinalSpacing;
            title.rectTransform.localScale = titleFinalScale;
        }

        if (subtitle != null)
        {
            subtitle.alpha = 0f;
            subtitle.rectTransform.anchoredPosition = subtitleFinalPosition;
        }
    }

    /// <summary>À appeler quand la feuille est apparue (le délai startDelay s'ajoute).</summary>
    [ContextMenu("Play")]
    public void Play()
    {
        Hide();

        sequence = DOTween.Sequence();

        if (title != null)
        {
            sequence.Insert(startDelay, DOVirtual.Float(0f, 1f, Mathf.Max(0.01f, titleDuration), v =>
            {
                title.alpha = Mathf.Clamp01(v);
                title.characterSpacing = Mathf.LerpUnclamped(titleSpacingStart, titleFinalSpacing, v);
                title.rectTransform.localScale = Vector3.LerpUnclamped(titleFinalScale * titleScaleStart, titleFinalScale, v);
            }).SetEase(titleEase));
        }

        if (playSound)
        {
            sequence.InsertCallback(startDelay, () =>
            {
                audioSource.PlayOneShot(audioClip);
            });
        }

        sequence.InsertCallback(startDelay, () => onTitleShown?.Invoke());

        if (subtitle != null)
        {
            float subtitleStart = startDelay + subtitleDelay;

            sequence.Insert(subtitleStart, DOVirtual.Float(0f, 1f, Mathf.Max(0.01f, subtitleDuration), v =>
            {
                subtitle.alpha = Mathf.Clamp01(v);
                subtitle.rectTransform.anchoredPosition = subtitleFinalPosition + Vector2.down * (subtitleRise * (1f - v));
            }).SetEase(subtitleEase));

            sequence.InsertCallback(subtitleStart, () => onSubtitleShown?.Invoke());
        }
    }

    private void OnDestroy()
    {
        sequence?.Kill();
    }
}