using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop
{
    /// <summary>
    /// Station bridge placed on the same GameObject as a cockpit VRCStation.
    /// Routes local pilot entry/exit to DesktopCockpitInteractor or VrCockpitInteractor
    /// with per-seat VR hand mode (CAPT=RightOnly, FO=LeftOnly, Observer=BothHands).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class DesktopInteractionStationBinder : UdonSharpBehaviour
    {
        public DesktopCockpitInteractor interactor;

        [Header("VR")]
        public VrCockpitInteractor vrInteractor;
        public CockpitVrHandMode vrHandMode = CockpitVrHandMode.RightHandOnly;

        public override void OnStationEntered(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal) return;

            if (player.IsUserInVR())
            {
                if (vrInteractor != null)
                {
                    vrInteractor._OnVrPilotEntered((byte)vrHandMode);
                }
                return;
            }

            if (interactor != null)
            {
                interactor._OnDesktopPilotEntered();
            }
        }

        public override void OnStationExited(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal) return;

            if (player.IsUserInVR())
            {
                if (vrInteractor != null)
                {
                    vrInteractor._OnVrPilotExited();
                }
                return;
            }

            if (interactor != null)
            {
                interactor._OnDesktopPilotExited();
            }
        }
    }
}
