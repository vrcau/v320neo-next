using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CockpitInteractionSoundPlayer : UdonSharpBehaviour
    {
        public AudioSource audioSource;

        [Header("Default Clips")]
        public AudioClip pushButtonClip;
        public AudioClip toggleSwitchClip;
        public AudioClip rotaryClickClip;
        public AudioClip leverDetentClip;
        public AudioClip guardCoverClip;

        public void _PlaySound(byte soundType)
        {
            if (audioSource == null || soundType == CockpitSoundTypes.None) return;

            AudioClip clip = null;
            switch (soundType)
            {
                case CockpitSoundTypes.PushButton:
                    clip = pushButtonClip;
                    break;
                case CockpitSoundTypes.ToggleSwitch:
                    clip = toggleSwitchClip;
                    break;
                case CockpitSoundTypes.RotaryClick:
                    clip = rotaryClickClip;
                    break;
                case CockpitSoundTypes.LeverDetent:
                    clip = leverDetentClip;
                    break;
                case CockpitSoundTypes.GuardCover:
                    clip = guardCoverClip;
                    break;
            }

            if (clip != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }
    }
}
