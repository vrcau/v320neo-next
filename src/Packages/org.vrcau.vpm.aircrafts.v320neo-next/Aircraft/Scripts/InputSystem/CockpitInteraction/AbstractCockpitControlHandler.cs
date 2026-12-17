using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction
{
    /// <summary>
    /// Base class for complex cockpit panels (e.g. MCDU, FCU) that handle multiple controls
    /// through a single UdonSharpBehaviour instead of per-button scripts.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class AbstractCockpitControlHandler : AbstractAvionicsBusClient
    {
        /// <summary>
        /// Invoked when an input driver (Desktop, VR, etc.) triggers an action on a control owned by this handler.
        /// </summary>
        public virtual void _OnControlAction(int controlId, byte action, float value)
        {
        }

        /// <summary>
        /// Optional formatted status text shown in HUD tooltips (e.g. "HDG 240" or "MANAGED").
        /// </summary>
        public virtual string _GetControlValueText(int controlId)
        {
            return "";
        }
    }
}
