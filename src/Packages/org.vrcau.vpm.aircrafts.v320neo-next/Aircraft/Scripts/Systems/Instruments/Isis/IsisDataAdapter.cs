using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Isis
{
    /// <summary>
    /// Reads live ISIS flight data directly from <see cref="AvionicsBus"/> (no legacy provider)
    /// and holds local ISIS bezel state and deterministic test-override hooks for Editor RT QA.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class IsisDataAdapter : AbstractAvionicsBusClient
    {
        private const float ATT_RESET_DURATION_SEC = 10.0f;
        private const int DEFAULT_QNH_HPA = 1013;

        [Header("Respawn Defaults")]
        public bool defaultPowered = true;
        public float defaultInitSec = 0f;
        [Range(0.05f, 1.0f)] public float defaultBrightness = 1.0f;

        [Header("Local Bezel & Power State")]
        public bool isPowered = true;
        public float initRemainingSec = 0f;
        public float attResetRemainingSec = 0f;
        [Range(0.05f, 1.0f)] public float brightness = 1.0f;

        [Header("Baro Limits (hPa)")]
        public int minQnhHpa = 900;
        public int maxQnhHpa = 1099;

        [Header("Lateral Acceleration Scaling")]
        [Tooltip("Lateral G load corresponding to full slip trapezoid deflection (normalized 1.0).")]
        public float fullSlipLateralG = 0.25f;

        [Header("Editor / QA Test Override")]
        public bool useTestOverride = false;
        public bool testPowered = true;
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
        public bool testMachValid = true;
        public float testInitRemainingSec = 0f;
        public float testAttResetRemainingSec = 0f;
        public bool testLsOn = false;
        public bool testIsStdBaro = true;
        public int testQnhHpa = 1013;

        // Cached snapshot values (read by IsisController during _TickDisplay with zero allocations)
        [HideInInspector] public bool powered;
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
        [HideInInspector] public bool machValid;
        [HideInInspector] public bool locValid;
        [HideInInspector] public bool gsValid;
        [HideInInspector] public bool lsActive;
        [HideInInspector] public bool stdBaroActive;
        [HideInInspector] public int activeQnhHpa;
        [HideInInspector] public bool initializing;
        [HideInInspector] public bool attResetting;
        [HideInInspector] public int initSecondsCeil;
        [HideInInspector] public int attResetSecondsCeil;

        protected override void _OnAvionicsBusStart()
        {
            ResetLocalState();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetLocalState();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            ResetLocalState();
        }

        private void ResetLocalState()
        {
            isPowered = defaultPowered;
            initRemainingSec = defaultInitSec;
            attResetRemainingSec = 0f;
            brightness = Mathf.Clamp(defaultBrightness, 0.05f, 1.0f);
        }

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
                powered = testPowered;
                if (!powered)
                {
                    ClearSnapshot();
                    return;
                }

                pitchDeg = testPitchDeg;
                rollDeg = testRollDeg;
                slipNorm = Mathf.Clamp(testSlipNorm, -1f, 1f);
                iasKt = testIasKt;
                mach = testMach;
                altFt = testAltFt;
                locDeg = testLocDeg;
                gsDeg = testGsDeg;
                grounded = false;

                initializing = testInitRemainingSec > 0f;
                initSecondsCeil = initializing ? Mathf.Clamp(Mathf.CeilToInt(testInitRemainingSec), 0, 90) : 0;

                attResetting = !initializing && testAttResetRemainingSec > 0f;
                attResetSecondsCeil = attResetting ? Mathf.Clamp(Mathf.CeilToInt(testAttResetRemainingSec), 0, 10) : 0;

                attValid = testAttValid && !initializing && !attResetting;
                spdValid = testSpdValid && !initializing;
                altValid = testAltValid && !initializing;
                machValid = testMachValid && spdValid;
                locValid = testLocValid && !initializing;
                gsValid = testGsValid && !initializing;
                lsActive = testLsOn;
                stdBaroActive = testIsStdBaro;
                activeQnhHpa = Mathf.Clamp(testQnhHpa, minQnhHpa, maxQnhHpa);
                return;
            }

            powered = isPowered;
            if (!powered || _avionicsBus == null)
            {
                ClearSnapshot();
                return;
            }

            stdBaroActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro);
            lsActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled);
            int busQnh = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa);
            activeQnhHpa = busQnh > 0 ? Mathf.Clamp(busQnh, minQnhHpa, maxQnhHpa) : DEFAULT_QNH_HPA;

            initializing = initRemainingSec > 0f;
            initSecondsCeil = initializing ? Mathf.Clamp(Mathf.CeilToInt(initRemainingSec), 0, 90) : 0;

            attResetting = !initializing && attResetRemainingSec > 0f;
            attResetSecondsCeil = attResetting ? Mathf.Clamp(Mathf.CeilToInt(attResetRemainingSec), 0, 10) : 0;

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
            locValid = !initializing && (mmrFlags & (byte)MmrStatusFlags.LocalizerValid) != 0 && !isBackCourse;
            gsValid = !initializing && (mmrFlags & (byte)MmrStatusFlags.GlideSlopeValid) != 0 && !isBackCourse;

            grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);

            attValid = !initializing && !attResetting;
            spdValid = !initializing;
            altValid = !initializing;
            machValid = spdValid;
        }

        private void ClearSnapshot()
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
            machValid = false;
            locValid = false;
            gsValid = false;
            initializing = false;
            attResetting = false;
            initSecondsCeil = 0;
            attResetSecondsCeil = 0;
        }

        public void _AdjustBrightness(float delta)
        {
            brightness = Mathf.Clamp(brightness + delta, 0.05f, 1.0f);
        }

        public void _TriggerAttReset()
        {
            attResetRemainingSec = ATT_RESET_DURATION_SEC;
        }
    }
}
