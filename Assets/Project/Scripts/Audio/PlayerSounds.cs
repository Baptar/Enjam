using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using FMODUnity;
using UnityEngine;

public class PlayerSounds : MonoBehaviour
{
    private FMOD.Studio.EventInstance event_fmod;
    public LayerMask groundLayer;
    private float footstepTime;
    [HideInInspector] public int groundType;
    [SerializeField] float rate;
    [SerializeField] private List<LightAudioDistance> lightAudioList = new ();
    
    [SerializeField] EventReference FootstepsEvent;

    private PlayerManager player;
    
    
    void Start() => player = MainManager.instance.Player;

    void Update() => ManageFootSteps();

    void ManageFootSteps()
    {
        if (!player.GetIsWalking() || !player.GetCanMove() || (PauseMenu.Instance && PauseMenu.Instance.IsPaused)) return;
        
        footstepTime += Time.deltaTime;
        if (footstepTime >= rate) PlayFootStepSound();
    }
    
    private void PlayFootStepSound()
    {
        footstepTime = 0;
        Ray ray = new Ray(transform.position, Vector3.down);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, transform.localScale.y + 0.1f, groundLayer))
        {
            SoundMaterial soundMaterial = hit.transform.GetComponent<SoundMaterial>();
            if (soundMaterial)
            {
                if (lightAudioList == null || lightAudioList.Count == 0)
                {
                    groundType = ((int)soundMaterial.soundMaterial);
                    FMODUnity.RuntimeManager.StudioSystem.setParameterByName("Ground", groundType);
                    FMODUnity.RuntimeManager.PlayOneShotAttached(FootstepsEvent, gameObject);
                }
                else
                {
                    LightAudioDistance closestLightAudio = lightAudioList[0];
                    float minDistance = 10000.0f;
                    for (int i = 0; i < lightAudioList.Count; i++)
                    {
                        float currentDistance =
                            Vector3.Distance(player.transform.position, lightAudioList[i].transform.position);
                        if (currentDistance < minDistance)
                        {
                            minDistance = currentDistance;
                            closestLightAudio = lightAudioList[i];
                        }
                    }
                    groundType = ((int)soundMaterial.soundMaterial);
                    closestLightAudio.PlayAudio(groundType);
                }
            }
        }
    }
}