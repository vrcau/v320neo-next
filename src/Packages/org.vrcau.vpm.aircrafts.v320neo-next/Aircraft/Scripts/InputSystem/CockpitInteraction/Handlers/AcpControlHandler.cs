using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.Communication;
using VAU.V320NeoNext.Runtime.Systems.Communication.Audio;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AcpControlHandler : AbstractCockpitControlHandler
    {
        public AudioManagementUnit audioManagementUnit;
        public int acpIndex = AcpIndices.Acp1;

        public const int IdTxVhf1 = 1;
        public const int IdTxVhf2 = 2;
        public const int IdTxVhf3 = 3;
        public const int IdTxInt = 4;
        public const int IdTxPa = 5;

        public const int IdRxVhf1 = 11;
        public const int IdRxVhf2 = 12;
        public const int IdRxVhf3 = 13;
        public const int IdRxInt = 14;
        public const int IdRxPa = 15;

        public const int IdIntRadSwitch = 20;
        public const int IdAudioSwitchingKnob = 30;
        public const int IdReservedInop = 99;

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (audioManagementUnit == null) return;

            int mult = value != 0f ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(value))) : 1;

            if (controlId >= IdTxVhf1 && controlId <= IdTxPa)
            {
                if (action == CockpitControlActions.PrimaryPress)
                {
                    audioManagementUnit._ToggleAcpTxChannel(acpIndex, (byte)controlId);
                }
                return;
            }

            if (controlId >= IdRxVhf1 && controlId <= IdRxPa)
            {
                byte channel = (byte)(controlId - 10);
                if (action == CockpitControlActions.PrimaryPress)
                {
                    audioManagementUnit._ToggleAcpRxChannel(acpIndex, channel);
                }
                else if (action == CockpitControlActions.Increment)
                {
                    audioManagementUnit._StepAcpRxVolume(acpIndex, channel, mult);
                }
                else if (action == CockpitControlActions.Decrement)
                {
                    audioManagementUnit._StepAcpRxVolume(acpIndex, channel, -mult);
                }
                return;
            }

            if (controlId == IdIntRadSwitch)
            {
                byte current = audioManagementUnit._GetAcpIntRadSwitch(acpIndex);
                if (action == CockpitControlActions.PrimaryPress)
                {
                    audioManagementUnit._SetAcpIntRadSwitch(acpIndex, AcpIntRadPositions.Rad);
                }
                else if (action == CockpitControlActions.PrimaryRelease)
                {
                    if (current == AcpIntRadPositions.Rad)
                    {
                        audioManagementUnit._SetAcpIntRadSwitch(acpIndex, AcpIntRadPositions.Off);
                    }
                }
                else if (action == CockpitControlActions.SecondaryPress)
                {
                    byte next = current == AcpIntRadPositions.Int
                        ? AcpIntRadPositions.Off
                        : AcpIntRadPositions.Int;
                    audioManagementUnit._SetAcpIntRadSwitch(acpIndex, next);
                }
                else if (action == CockpitControlActions.Increment)
                {
                    audioManagementUnit._SetAcpIntRadSwitch(acpIndex, AcpIntRadPositions.Off);
                }
                else if (action == CockpitControlActions.Decrement)
                {
                    audioManagementUnit._SetAcpIntRadSwitch(acpIndex, AcpIntRadPositions.Int);
                }
                return;
            }

            if (controlId == IdAudioSwitchingKnob)
            {
                byte mode = audioManagementUnit._GetAudioSwitchingMode();
                if (action == CockpitControlActions.Increment)
                {
                    byte next = (byte)Mathf.Clamp(mode + 1, AudioSwitchingModes.Capt3, AudioSwitchingModes.Fo3);
                    audioManagementUnit._SetAudioSwitchingMode(next);
                }
                else if (action == CockpitControlActions.Decrement)
                {
                    byte next = (byte)Mathf.Clamp(mode - 1, AudioSwitchingModes.Capt3, AudioSwitchingModes.Fo3);
                    audioManagementUnit._SetAudioSwitchingMode(next);
                }
                else if (action == CockpitControlActions.PrimaryPress)
                {
                    byte next = (byte)((mode + 1) % 3);
                    audioManagementUnit._SetAudioSwitchingMode(next);
                }
            }
        }

        public override string _GetControlValueText(int controlId)
        {
            if (audioManagementUnit == null) return "";

            if (controlId >= IdTxVhf1 && controlId <= IdTxPa)
            {
                return audioManagementUnit._GetAcpTxChannel(acpIndex) == (byte)controlId ? "TX SEL" : "OFF";
            }

            if (controlId >= IdRxVhf1 && controlId <= IdRxPa)
            {
                byte channel = (byte)(controlId - 10);
                bool enabled = audioManagementUnit._IsAcpRxEnabled(acpIndex, channel);
                int step = audioManagementUnit._GetAcpRxVolumeStep(acpIndex, channel);
                return (enabled ? "ON " : "OFF ") + Mathf.RoundToInt(step / (float)AcpVolumePack.MaxStep * 100f) + "%";
            }

            if (controlId == IdIntRadSwitch)
            {
                byte pos = audioManagementUnit._GetAcpIntRadSwitch(acpIndex);
                if (pos == AcpIntRadPositions.Int) return "INT";
                if (pos == AcpIntRadPositions.Rad) return "RAD";
                return "OFF";
            }

            if (controlId == IdAudioSwitchingKnob)
            {
                byte mode = audioManagementUnit._GetAudioSwitchingMode();
                if (mode == AudioSwitchingModes.Capt3) return "CAPT 3";
                if (mode == AudioSwitchingModes.Fo3) return "F/O 3";
                return "NORM";
            }

            if (controlId == IdReservedInop) return "INOP";
            return "";
        }
    }
}
