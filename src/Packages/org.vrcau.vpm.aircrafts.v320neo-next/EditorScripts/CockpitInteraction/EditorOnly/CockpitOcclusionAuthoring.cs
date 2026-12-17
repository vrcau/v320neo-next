using UnityEngine;
using VRC.SDKBase;

namespace VAU.V320NeoNext.CockpitInteraction.EditorOnly
{
    /// <summary>
    /// Marks cockpit shell/glareshield/pedestal colliders as raycast blockers in the Desktop Proxy space.
    /// Automatically stripped by VRChat SDK on build.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CockpitOcclusionAuthoring : MonoBehaviour, IEditorOnly
    {
        public bool disableSourceCollider = true;
    }
}
