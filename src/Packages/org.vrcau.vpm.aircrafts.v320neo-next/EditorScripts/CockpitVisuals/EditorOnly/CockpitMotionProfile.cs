using System;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;

namespace VAU.V320NeoNext.CockpitVisuals.EditorOnly
{
    [CreateAssetMenu(menuName = "V320NeoNext/Cockpit Visuals/Cockpit Motion Profile")]
    public sealed class CockpitMotionProfile : ScriptableObject
    {
        public CockpitMotionBindingEntry[] entries;
    }

    [Serializable]
    public sealed class CockpitMotionBindingEntry
    {
        public string motionId;
        public CockpitMotionDriveMode driveMode = CockpitMotionDriveMode.DiscreteState;
        public CockpitMotionBusType busType = CockpitMotionBusType.None;
        public string busDataKey;
        public CockpitMotionVector3Axis vector3Axis = CockpitMotionVector3Axis.X;
        public float inMin;
        public float inMax = 1f;
        public float outMin;
        public float outMax = 1f;
        public float neutralValue;
        public bool useLibraryNeutral = true;
        public float smoothSpeed;
        public float pulseUpDuration = 0.06f;
        public float pulseDownDuration = 0.08f;
        public float rotaryStepsPerCycle = 30f;
        public int[] discreteInputs;
        public float[] discreteOutputs;
        public float[] curveInputs;
        public float[] curveOutputs;
    }
}
