using UnityEngine;
using UnityEngine.UI;
namespace PickDoll
{
    [DefaultExecutionOrder(150)]
    public sealed class ArcadeSound : MonoBehaviour
    {
        public AudioClip collect,combo,refill,ui,grab,clamp,release;
        public AudioClip[] comboSteps;
        public AudioClip newRound;
        private AudioSource celebration,actions;
        private AcquisitionFeedback feedback;
        private ClawCycle cycle;
        private ClawCycle.Stage previous;
        private bool paused;
        public int AcquisitionPlays {get;private set;}
        public int RefillPlays {get;private set;}
        private void Awake(){feedback=GetComponent<AcquisitionFeedback>();cycle=GetComponent<ClawCycle>();celebration=Source();actions=Source();previous=cycle.Phase;}
        private AudioSource Source(){var s=gameObject.AddComponent<AudioSource>();s.playOnAwake=false;s.spatialBlend=0;s.volume=.55f;return s;}
        private void Start()
        {
            foreach (var button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (newRound && cycle.stock && button.gameObject.name == "NEW ROUND") continue;
                button.onClick.AddListener(() => Play(actions, ui, .28f));
            }
        }
        private bool Play(AudioSource source,AudioClip clip,float volume){if(paused||!Application.isFocused||!feedback.SoundEnabled||!source||!clip)return false;var settings=GetComponent<AudioSettingsPanel>();source.PlayOneShot(clip,volume*(settings?settings.EffectsVolume:1));return true;}
        public AudioClip AcquisitionClip(int chain){if(chain<=1)return collect;if(comboSteps!=null&&comboSteps.Length>0){var clip=comboSteps[Mathf.Clamp(chain-2,0,comboSteps.Length-1)];if(clip)return clip;}return combo;}
        public void PlayAcquisition(int chain){if(Play(celebration,AcquisitionClip(chain),chain>1?.82f:.68f))AcquisitionPlays++;}
        public void PlayNewRound() => Play(actions, newRound, .65f);
        public void PlayRefill(){if(Play(celebration,refill,.65f))RefillPlays++;}
        public void SetMuted(bool muted){if(muted){if(celebration)celebration.Stop();if(actions)actions.Stop();}}
        private void Update(){if(!feedback.SoundEnabled)SetMuted(true);if(previous==cycle.Phase)return;previous=cycle.Phase;if(previous==ClawCycle.Stage.Preparing)Play(actions,grab,.38f);if(previous==ClawCycle.Stage.Closing)Play(actions,clamp,.30f);if(previous==ClawCycle.Stage.Opening)Play(actions,release,.30f);}
        private void OnApplicationPause(bool value){paused=value;if(value)SetMuted(true);previous=cycle?cycle.Phase:previous;}
        private void OnDisable()=>SetMuted(true);
        private void OnApplicationFocus(bool focused){if(!focused)SetMuted(true);}
    }
}
