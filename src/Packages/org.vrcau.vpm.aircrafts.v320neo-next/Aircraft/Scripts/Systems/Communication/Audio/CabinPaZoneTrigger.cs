using UdonSharp;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Audio
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CabinPaZoneTrigger : UdonSharpBehaviour
    {
        public AudioManagementUnit audioManagementUnit;

        public override void OnPlayerTriggerEnter(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.isLocal && audioManagementUnit != null)
            {
                audioManagementUnit._SetLocalInCabin(true);
            }
        }

        public override void OnPlayerTriggerExit(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.isLocal && audioManagementUnit != null)
            {
                audioManagementUnit._SetLocalInCabin(false);
            }
        }

        public override void OnPlayerRespawn(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.isLocal && audioManagementUnit != null)
            {
                audioManagementUnit._SetLocalInCabin(false);
            }
        }
    }
}
