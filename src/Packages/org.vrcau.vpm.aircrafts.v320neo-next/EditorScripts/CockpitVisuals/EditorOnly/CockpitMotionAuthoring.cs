using Components.CockpitNext.Scripts.Runtime;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;
using VRC.SDKBase;

namespace VAU.V320NeoNext.CockpitVisuals.EditorOnly
{
    [DisallowMultipleComponent]
    public sealed class CockpitMotionAuthoring : MonoBehaviour, IEditorOnly
    {
        public CockpitMotionController controller;
        public Transform rigRoot;
        public CockpitMotionLibrary library;
        public CockpitMotionProfile profile;
    }
}
