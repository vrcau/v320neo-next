using UdonSharp;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Audio
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CommSeatPresenceReporter : UdonSharpBehaviour
    {
        public AudioManagementUnit audioManagementUnit;
        public int seatIndex = CommSeats.None;

        private void OnEnable()
        {
            if (audioManagementUnit != null && seatIndex != CommSeats.None)
            {
                audioManagementUnit._OnLocalSeatEntered(seatIndex);
            }
        }

        private void OnDisable()
        {
            if (audioManagementUnit != null && seatIndex != CommSeats.None)
            {
                audioManagementUnit._OnLocalSeatExited(seatIndex);
            }
        }
    }
}
