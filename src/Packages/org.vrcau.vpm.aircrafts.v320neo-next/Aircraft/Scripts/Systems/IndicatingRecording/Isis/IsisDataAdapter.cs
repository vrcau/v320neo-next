using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.Isis
{
    /// <summary>
    /// Reads live ISIS flight data directly from <see cref="AvionicsBus"/> (no legacy provider)
    /// and holds local ISIS bezel state and deterministic test-override hooks for Editor RT QA.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class IsisDataAdapter : AbstractAvionicsBusClient
    {
        [Header("Local Bezel & Power State")]
        public bool isPowered = true;
        public float initRemainingSec = 0f;
        public float attResetRemainingSec = 0f;
        public bool isStdBaro = true;
        public int qnhHpa = 1013;
        public bool isLsEnabled = false;
        [Range(0.05f, 1.0f)] public float brightness = 1.0f;

        [Header("Baro Limits (hPa)")]
        public int minQnhHpa = 900;
        public int maxQnhHpa = 1099;

        [Header("Lateral Acceleration Scaling")]
        [Tooltip("Lateral G load corresponding to full slip trapezoid deflection (normalized 1.0).")]
        public float fullSlipLateralG = 0.25f;

        [Header("Editor / QA Test Override")]
        public bool useTestOverride = false;
        public float testPitchDeg = 0f;
        public float testRollDeg = 0f;
        public float testSlipNorm = 0f;
        public float testIasKt = 0f;
        public float testMach = 0f;
        public float testAltFt = 0f;
        public float testLocDeg = 0f;
        public float testGsDeg = 0f;
        public bool testLocValid = false;
        public bool testGsValid = false;
        public bool testAttValid = true;
        public bool testSpdValid = true;
        public bool testAltValid = true;
        public float testInitRemainingSec = 0f;
        public bool testLsOn = false;
        public bool testIsStdBaro = true;
        public int testQnhHpa = 1013;

        // Cached snapshot values (read by IsisController during _TickDisplay with zero allocations)
        [HideInInspector] public float pitchDeg;
        [HideInInspector] public float rollDeg;
        [HideInInspector] public float slipNorm;
        [HideInInspector] public float iasKt;
        [HideInInspector] public float mach;
        [HideInInspector] public float altFt;
        [HideInInspector] public float locDeg;
        [HideInInspector] public float gsDeg;
        [HideInInspector] public bool grounded;
        [HideInInspector] public bool attValid;
        [HideInInspector] public bool spdValid;
        [HideInInspector] public bool altValid;
        [HideInInspector] public bool locValid;
        [HideInInspector] public bool gsValid;
        [HideInInspector] public bool lsActive;
        [HideInInspector] public bool stdBaroActive;
        [HideInInspector] public int activeQnhHpa;
        [HideInInspector] public bool initializing;

        public void _Sample(float elapsedSec)
        {
            if (elapsedSec > 0f)
            {
                if (initRemainingSec > 0f)
                {
                    initRemainingSec -= elapsedSec;
                    if (initRemainingSec < 0f) initRemainingSec = 0f;
                }

                if (attResetRemainingSec > 0f)
                {
                    attResetRemainingSec -= elapsedSec;
                    if (attResetRemainingSec < 0f) attResetRemainingSec = 0f;
                }
            }

            if (useTestOverride)
            {
                pitchDeg = testPitchDeg;
                rollDeg = testRollDeg;
                slipNorm = Mathf.Clamp(testSlipNorm, -1f, 1f);
                iasKt = testIasKt;
                mach = testMach;
                altFt = testAltFt;
                locDeg = testLocDeg;
                gsDeg = testGsDeg;
                grounded = false;
                attValid = isPowered && testAttValid && testInitRemainingSec <= 0f;
                spdValid = isPowered && testSpdValid && testInitRemainingSec <= 0f;
                altValid = isPowered && testAltValid && testInitRemainingSec <= 0f;
                locValid = testLocValid;
                gsValid = testGsValid;
                lsActive = testLsOn;
                stdBaroActive = testIsStdBaro;
                activeQnhHpa = Mathf.Clamp(testQnhHpa, minQnhHpa, maxQnhHpa);
                initializing = testInitRemainingSec > 0f;
                return;
            }

            lsActive = isLsEnabled;
            stdBaroActive = isStdBaro;
            activeQnhHpa = Mathf.Clamp(qnhHpa, minQnhHpa, maxQnhHpa);
            initializing = initRemainingSec > 0f || attResetRemainingSec > 0f;

            if (_avionicsBus == null || !isPowered)
            {
                pitchDeg = 0f;
                rollDeg = 0f;
                slipNorm = 0f;
                iasKt = 0f;
                mach = 0f;
                altFt = 0f;
                locDeg = 0f;
                gsDeg = 0f;
                grounded = false;
                attValid = false;
                spdValid = false;
                altValid = false;
                locValid = false;
                gsValid = false;
                return;
            }

            pitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            rollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);

            float latG = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Lateral_G_Load);
            float scale = fullSlipLateralG > 0.001f ? fullSlipLateralG : 0.25f;
            slipNorm = Mathf.Clamp(latG / scale, -1f, 1f);

            iasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            mach = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_MachNumber);
            altFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);

            locDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg);
            gsDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg);

            byte mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            bool isBackCourse = (mmrFlags & (byte)MmrStatusFlags.BackCourse) != 0;
            locValid = (mmrFlags & (byte)MmrStatusFlags.LocalizerValid) != 0 && !isBackCourse;
            gsValid = (mmrFlags & (byte)MmrStatusFlags.GlideSlopeValid) != 0 && !isBackCourse;

            grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);

            attValid = !initializing;
            spdValid = !initializing;
            altValid = !initializing;
        }

        public void _ToggleLs()
        {
            isLsEnabled = !isLsEnabled;
        }

        public void _ToggleStd()
        {
            isStdBaro = !isStdBaro;
        }

        public void _AdjustBaroHpa(int delta)
        {
            if (isStdBaro) isStdBaro = false;
            qnhHpa = Mathf.Clamp(qnhHpa + delta, minQnhHpa, maxQnhHpa);
        }

        public void _AdjustBrightness(float delta)
        {
            brightness = Mathf.Clamp(brightness + delta, 0.05f, 1.0f);
        }

        public void _TriggerAttReset()
        {
            attResetRemainingSec = 3.0f;
        }
    }
}
