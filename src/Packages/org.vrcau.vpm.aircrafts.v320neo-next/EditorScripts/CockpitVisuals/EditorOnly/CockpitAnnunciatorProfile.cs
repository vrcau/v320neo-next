using System;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;

namespace VAU.V320NeoNext.CockpitVisuals.EditorOnly
{
    [CreateAssetMenu(menuName = "V320NeoNext/Cockpit Visuals/Cockpit Annunciator Profile")]
    public sealed class CockpitAnnunciatorProfile : ScriptableObject
    {
        public CockpitAnnunciatorRendererEntry[] entries;
    }

    [Serializable]
    public sealed class CockpitAnnunciatorRendererEntry
    {
        public string rendererPath;
        public int materialIndex;
        public float backlightScale = 1f;
        public Vector4 chan0Rect;
        public Vector4 chan1Rect;
        public CockpitAnnunciatorChannelBinding chan0;
        public CockpitAnnunciatorChannelBinding chan1;
    }

    [Serializable]
    public sealed class CockpitAnnunciatorChannelBinding
    {
        public bool enabled;
        public string ruleId;
        public CockpitAnnunciatorBusType busType = CockpitAnnunciatorBusType.None;
        public string busDataKey;
        public CockpitAnnunciatorCondition condition = CockpitAnnunciatorCondition.BoolTrue;
        public int compareInt;
        public float compareFloat;
        public float onIntensity = 1f;
        public float offIntensity;
    }
}
