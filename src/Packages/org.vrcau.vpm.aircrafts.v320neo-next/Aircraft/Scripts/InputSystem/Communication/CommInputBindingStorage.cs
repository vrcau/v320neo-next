using UdonSharp;
using UnityEngine;
using VRC.SDK3.Persistence;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.Communication
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CommInputBindingStorage : UdonSharpBehaviour
    {
        public const string DesktopPttKeyName = "v320nn.comm.desktopPttKey";
        public const string VrPttBindingKeyName = "v320nn.comm.vrPttBinding";

        public PttInputController pttInputController;

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal || pttInputController == null) return;

            KeyCode desktopKey = pttInputController.defaultDesktopPttKey;
            if (PlayerData.TryGetInt(player, DesktopPttKeyName, out int savedDesktopKey))
            {
                desktopKey = (KeyCode)savedDesktopKey;
            }

            int vrBinding = VrPttBindings.None;
            if (PlayerData.TryGetInt(player, VrPttBindingKeyName, out int savedVrBinding))
            {
                vrBinding = (savedVrBinding >= VrPttBindings.None && savedVrBinding < VrPttBindings.Count)
                    ? savedVrBinding
                    : VrPttBindings.None;
            }

            pttInputController._ApplyLoadedBindings(desktopKey, vrBinding);
        }

        public void _SaveDesktopPttKey(KeyCode key)
        {
            PlayerData.SetInt(DesktopPttKeyName, (int)key);
        }

        public void _SaveVrPttBinding(int vrBindingId)
        {
            int safeId = (vrBindingId >= VrPttBindings.None && vrBindingId < VrPttBindings.Count)
                ? vrBindingId
                : VrPttBindings.None;
            PlayerData.SetInt(VrPttBindingKeyName, safeId);
        }
    }
}
