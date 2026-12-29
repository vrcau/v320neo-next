using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;
using VRC.SDKBase;

namespace VAU.V320NeoNext.CockpitVisuals.EditorOnly
{
    [DisallowMultipleComponent]
    public sealed class CockpitAnnunciatorAuthoring : MonoBehaviour, IEditorOnly
    {
        public CockpitAnnunciatorController controller;
        public Transform rigRoot;
        public CockpitAnnunciatorProfile profile;
    }
}
