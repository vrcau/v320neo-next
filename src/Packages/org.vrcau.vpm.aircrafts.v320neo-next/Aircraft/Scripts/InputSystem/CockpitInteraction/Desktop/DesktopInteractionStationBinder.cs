using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop
{
    /// <summary>
    /// Station bridge placed on the same GameObject as a cockpit VRCStation.
    /// Activates DesktopCockpitInteractor only when the local Desktop player enters the seat.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class DesktopInteractionStationBinder : UdonSharpBehaviour
    {
        public DesktopCockpitInteractor interactor;

        public override void OnStationEntered(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal || player.IsUserInVR()) return;
            if (interactor == null) return;

            interactor._OnDesktopPilotEntered();
        }

        public override void OnStationExited(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal) return;
            if (interactor == null) return;

            interactor._OnDesktopPilotExited();
        }
    }
}
