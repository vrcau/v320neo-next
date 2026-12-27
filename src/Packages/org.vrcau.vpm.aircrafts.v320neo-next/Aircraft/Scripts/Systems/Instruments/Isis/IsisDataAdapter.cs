using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Isis
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class IsisDataAdapter : AbstractAvionicsBusClient
    {
        private const float ATT_RESET_DURATION_SEC = 10.0f;
        private const int DEFAULT_QNH_HPA = 1013;

        public const float BUGS_TIMEOUT_SEC = 15.0f;
        public const float BUGS_FLASH_HALF_PERIOD_SEC = 0.5f;
        public const int SPD_BUG_MIN_KT = 30;
        public const int SPD_BUG_MAX_KT = 520;
        public const int ALT_BUG_MIN_HUNDREDS = 0;
        public const int ALT_BUG_MAX_HUNDREDS = 500;
        public const int SPD_BUG_COUNT = 4;
        public const int ALT_BUG_COUNT = 2;
        public const int BUG_SLOT_COUNT = 6;

        private const int BUG_ENABLE_BIT = 1 << 10;
        private const int BUG_VAL_MASK = 0x3FF;
        private const int BUG_SLOT_MASK = 0x7FF;
        private const int BUG_SLOT1_SHIFT = 11;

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
        public bool testBugsPageActive = false;
        public int testBugsSelectedIndex = 0;
        public bool testBugsFlashBoxVisible = true;
        public bool[] testSpdBugEnabled = new bool[SPD_BUG_COUNT];
        public int[] testSpdBugKt = new int[SPD_BUG_COUNT];
        public bool[] testAltBugEnabled = new bool[ALT_BUG_COUNT];
        public int[] testAltBugHundreds = new int[ALT_BUG_COUNT];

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

        [HideInInspector] public bool bugsPageActive;
        [HideInInspector] public int bugsSelectedIndex;
        [HideInInspector] public float bugsTimeoutRemainingSec;
        [HideInInspector] public float bugsFlashAccumSec;
        [HideInInspector] public bool bugsFlashBoxVisible = true;
        [HideInInspector] public bool[] spdBugEnabled;
        [HideInInspector] public int[] spdBugKt;
        [HideInInspector] public bool[] altBugEnabled;
        [HideInInspector] public int[] altBugHundreds;

        protected override void _OnAvionicsBusStart()
        {
            EnsureBugArrays();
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

        private void EnsureBugArrays()
        {
            if (spdBugEnabled == null || spdBugEnabled.Length != SPD_BUG_COUNT)
            {
                spdBugEnabled = new bool[SPD_BUG_COUNT];
            }
            if (spdBugKt == null || spdBugKt.Length != SPD_BUG_COUNT)
            {
                spdBugKt = new int[SPD_BUG_COUNT];
            }
            if (altBugEnabled == null || altBugEnabled.Length != ALT_BUG_COUNT)
            {
                altBugEnabled = new bool[ALT_BUG_COUNT];
            }
            if (altBugHundreds == null || altBugHundreds.Length != ALT_BUG_COUNT)
            {
                altBugHundreds = new int[ALT_BUG_COUNT];
            }
        }

        private void ResetLocalState()
        {
            isPowered = defaultPowered;
            initRemainingSec = defaultInitSec;
            attResetRemainingSec = 0f;
            brightness = Mathf.Clamp(defaultBrightness, 0.05f, 1.0f);
            bugsPageActive = false;
            bugsSelectedIndex = 0;
            bugsTimeoutRemainingSec = 0f;
            bugsFlashAccumSec = 0f;
            bugsFlashBoxVisible = true;
        }

        private void ResetBugsInteractionTimers()
        {
            bugsTimeoutRemainingSec = BUGS_TIMEOUT_SEC;
            bugsFlashAccumSec = 0f;
            bugsFlashBoxVisible = true;
        }

        public void _Sample(float elapsedSec)
        {
            EnsureBugArrays();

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

                bugsPageActive = !initializing && testBugsPageActive;
                if (bugsPageActive)
                {
                    bugsSelectedIndex = Mathf.Clamp(testBugsSelectedIndex, 0, BUG_SLOT_COUNT - 1);
                    bugsFlashBoxVisible = testBugsFlashBoxVisible;
                }

                for (int i = 0; i < SPD_BUG_COUNT; i++)
                {
                    bool en = testSpdBugEnabled != null && i < testSpdBugEnabled.Length && testSpdBugEnabled[i];
                    int kt = (testSpdBugKt != null && i < testSpdBugKt.Length) ? testSpdBugKt[i] : 0;
                    spdBugEnabled[i] = en;
                    spdBugKt[i] = Mathf.Clamp(kt, 0, SPD_BUG_MAX_KT);
                }
                for (int i = 0; i < ALT_BUG_COUNT; i++)
                {
                    bool en = testAltBugEnabled != null && i < testAltBugEnabled.Length && testAltBugEnabled[i];
                    int h = (testAltBugHundreds != null && i < testAltBugHundreds.Length) ? testAltBugHundreds[i] : 0;
                    altBugEnabled[i] = en;
                    altBugHundreds[i] = Mathf.Clamp(h, ALT_BUG_MIN_HUNDREDS, ALT_BUG_MAX_HUNDREDS);
                }
                return;
            }

            if (bugsPageActive)
            {
                if (elapsedSec > 0f)
                {
                    bugsTimeoutRemainingSec -= elapsedSec;
                }
                if (bugsTimeoutRemainingSec <= 0f || !isPowered || initRemainingSec > 0f)
                {
                    bugsPageActive = false;
                    bugsTimeoutRemainingSec = 0f;
                    bugsFlashAccumSec = 0f;
                    bugsFlashBoxVisible = true;
                }
                else
                {
                    if (elapsedSec > 0f)
                    {
                        bugsFlashAccumSec += elapsedSec;
                    }
                    bugsFlashBoxVisible = (((int)Mathf.Floor(bugsFlashAccumSec / BUGS_FLASH_HALF_PERIOD_SEC)) & 1) == 0;
                }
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

            int spd01 = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs01);
            int spd23 = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs23);
            int alt01 = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01);

            UnpackBugPair(spd01, out bool s0En, out int s0Kt, out bool s1En, out int s1Kt);
            UnpackBugPair(spd23, out bool s2En, out int s2Kt, out bool s3En, out int s3Kt);
            UnpackBugPair(alt01, out bool a0En, out int a0H, out bool a1En, out int a1H);

            spdBugEnabled[0] = s0En;
            spdBugKt[0] = Mathf.Clamp(s0Kt, 0, SPD_BUG_MAX_KT);
            spdBugEnabled[1] = s1En;
            spdBugKt[1] = Mathf.Clamp(s1Kt, 0, SPD_BUG_MAX_KT);
            spdBugEnabled[2] = s2En;
            spdBugKt[2] = Mathf.Clamp(s2Kt, 0, SPD_BUG_MAX_KT);
            spdBugEnabled[3] = s3En;
            spdBugKt[3] = Mathf.Clamp(s3Kt, 0, SPD_BUG_MAX_KT);

            altBugEnabled[0] = a0En;
            altBugHundreds[0] = Mathf.Clamp(a0H, ALT_BUG_MIN_HUNDREDS, ALT_BUG_MAX_HUNDREDS);
            altBugEnabled[1] = a1En;
            altBugHundreds[1] = Mathf.Clamp(a1H, ALT_BUG_MIN_HUNDREDS, ALT_BUG_MAX_HUNDREDS);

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
            bugsPageActive = false;
        }

        public void _AdjustBrightness(float delta)
        {
            brightness = Mathf.Clamp(brightness + delta, 0.05f, 1.0f);
        }

        public void _TriggerAttReset()
        {
            attResetRemainingSec = ATT_RESET_DURATION_SEC;
        }

        public void _PressBugsButton()
        {
            if (!isPowered || initRemainingSec > 0f) return;
            bugsPageActive = !bugsPageActive;
            bugsSelectedIndex = 0;
            ResetBugsInteractionTimers();
        }

        public void _StepBugsSelection(int delta)
        {
            if (!bugsPageActive) return;
            bugsSelectedIndex = ((bugsSelectedIndex + delta) % BUG_SLOT_COUNT + BUG_SLOT_COUNT) % BUG_SLOT_COUNT;
            ResetBugsInteractionTimers();
        }

        public void _ToggleSelectedBug()
        {
            if (!bugsPageActive || _avionicsBus == null) return;

            if (bugsSelectedIndex < SPD_BUG_COUNT)
            {
                AvionicsBusIntDataIds id = bugsSelectedIndex < 2
                    ? AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs01
                    : AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs23;
                int slot = bugsSelectedIndex & 1;
                UnpackBugPair(_ReadInt(id), out bool en0, out int v0, out bool en1, out int v1);
                if (slot == 0)
                {
                    en0 = !en0;
                    if (en0 && v0 < SPD_BUG_MIN_KT) v0 = SPD_BUG_MIN_KT;
                }
                else
                {
                    en1 = !en1;
                    if (en1 && v1 < SPD_BUG_MIN_KT) v1 = SPD_BUG_MIN_KT;
                }
                _WriteAndNotifyInt(id, PackBugPair(en0, v0, en1, v1));
            }
            else
            {
                int slot = bugsSelectedIndex == 5 ? 0 : 1;
                UnpackBugPair(
                    _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01),
                    out bool en0,
                    out int v0,
                    out bool en1,
                    out int v1);
                if (slot == 0) en0 = !en0;
                else en1 = !en1;
                _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01, PackBugPair(en0, v0, en1, v1));
            }

            ResetBugsInteractionTimers();
        }

        public void _AdjustSelectedBug(int steps)
        {
            if (!bugsPageActive || _avionicsBus == null || steps == 0) return;

            if (bugsSelectedIndex < SPD_BUG_COUNT)
            {
                AvionicsBusIntDataIds id = bugsSelectedIndex < 2
                    ? AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs01
                    : AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs23;
                int slot = bugsSelectedIndex & 1;
                UnpackBugPair(_ReadInt(id), out bool en0, out int v0, out bool en1, out int v1);
                if (slot == 0)
                {
                    if (!en0)
                    {
                        en0 = true;
                        if (v0 < SPD_BUG_MIN_KT) v0 = SPD_BUG_MIN_KT;
                    }
                    v0 = Mathf.Clamp(v0 + steps, SPD_BUG_MIN_KT, SPD_BUG_MAX_KT);
                }
                else
                {
                    if (!en1)
                    {
                        en1 = true;
                        if (v1 < SPD_BUG_MIN_KT) v1 = SPD_BUG_MIN_KT;
                    }
                    v1 = Mathf.Clamp(v1 + steps, SPD_BUG_MIN_KT, SPD_BUG_MAX_KT);
                }
                _WriteAndNotifyInt(id, PackBugPair(en0, v0, en1, v1));
            }
            else
            {
                int slot = bugsSelectedIndex == 5 ? 0 : 1;
                UnpackBugPair(
                    _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01),
                    out bool en0,
                    out int v0,
                    out bool en1,
                    out int v1);
                if (slot == 0)
                {
                    if (!en0) en0 = true;
                    v0 = Mathf.Clamp(v0 + steps, ALT_BUG_MIN_HUNDREDS, ALT_BUG_MAX_HUNDREDS);
                }
                else
                {
                    if (!en1) en1 = true;
                    v1 = Mathf.Clamp(v1 + steps, ALT_BUG_MIN_HUNDREDS, ALT_BUG_MAX_HUNDREDS);
                }
                _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01, PackBugPair(en0, v0, en1, v1));
            }

            ResetBugsInteractionTimers();
        }

        public static int PackBugSlot(bool enabled, int val)
        {
            return (enabled ? BUG_ENABLE_BIT : 0) | (val & BUG_VAL_MASK);
        }

        public static void UnpackBugSlot(int slot, out bool enabled, out int val)
        {
            enabled = (slot & BUG_ENABLE_BIT) != 0;
            val = slot & BUG_VAL_MASK;
        }

        public static int PackBugPair(bool en0, int val0, bool en1, int val1)
        {
            int s0 = PackBugSlot(en0, val0) & BUG_SLOT_MASK;
            int s1 = PackBugSlot(en1, val1) & BUG_SLOT_MASK;
            return s0 | (s1 << BUG_SLOT1_SHIFT);
        }

        public static void UnpackBugPair(int packed, out bool en0, out int val0, out bool en1, out int val1)
        {
            UnpackBugSlot(packed & BUG_SLOT_MASK, out en0, out val0);
            UnpackBugSlot((packed >> BUG_SLOT1_SHIFT) & BUG_SLOT_MASK, out en1, out val1);
        }
    }
}
