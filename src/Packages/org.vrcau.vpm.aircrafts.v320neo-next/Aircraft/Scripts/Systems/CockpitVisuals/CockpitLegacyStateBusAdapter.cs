using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Engine.SaccExt;
using VAU.V320NeoNext.Runtime.Systems.LandingGear.SaccExt;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VAU.V320NeoNext.Runtime.Systems.LegacyFws;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.ECAM.Script;

namespace VAU.V320NeoNext.Runtime.Systems.CockpitVisuals
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.CockpitLegacyStateBusAdapter)]
    public class CockpitLegacyStateBusAdapter : AbstractAvionicsBusClient
    {
        public FWS fws;
        public ECAMDisplay ecamDisplay;
        public AircraftSystemData aircraftSystemData;
        public SFEXT_a320_AdvancedEngine engine1;
        public SFEXT_a320_AdvancedEngine engine2;
        public SFEXT_a320_AdvancedGear gearLeft;
        public SFEXT_a320_AdvancedGear gearCenter;
        public SFEXT_a320_AdvancedGear gearRight;

        [NonSerialized] private bool _initialized;
        [NonSerialized] private bool _busReady;
        [NonSerialized] private bool _lastMasterWarn;
        [NonSerialized] private bool _lastMasterCaut;
        [NonSerialized] private bool _lastEng1Fire;
        [NonSerialized] private bool _lastEng2Fire;
        [NonSerialized] private bool _lastEng1Disch;
        [NonSerialized] private bool _lastEng2Disch;
        [NonSerialized] private bool _lastApuMaster;
        [NonSerialized] private bool _lastApuStarter;
        [NonSerialized] private bool _lastApuAvail;
        [NonSerialized] private bool _lastEng1Master;
        [NonSerialized] private bool _lastEng2Master;
        [NonSerialized] private byte _lastEcamPage;
        [NonSerialized] private byte _lastGearFlags;

        protected override void _OnAvionicsBusStart()
        {
            _busReady = true;
            _initialized = false;
            SyncState(true);
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _busReady = true;
            _initialized = false;
            SyncState(true);
        }

        private void LateUpdate()
        {
            if (!_busReady) return;
            SyncState(!_initialized);
        }

        private void SyncState(bool force)
        {
            bool masterWarn = fws != null && fws.isMasterWarningLit;
            bool masterCaut = fws != null && fws.isMasterCautionLit;
            bool eng1Fire = fws != null && fws.isEng1FireLit;
            bool eng2Fire = fws != null && fws.isEng2FireLit;
            bool eng1Disch = engine1 != null && engine1.dished;
            bool eng2Disch = engine2 != null && engine2.dished;
            bool eng1Master = engine1 != null && (engine1.fuel || engine1.starter);
            bool eng2Master = engine2 != null && (engine2.fuel || engine2.starter);

            bool apuRunning = aircraftSystemData != null && aircraftSystemData.isApuRunning;
            bool apuStarted = aircraftSystemData != null && aircraftSystemData.isApuStarted;
            bool apuMaster = apuRunning;
            bool apuStarter = apuRunning && !apuStarted;
            bool apuAvail = apuStarted;

            byte ecamPage = ecamDisplay != null ? Convert.ToByte((int)ecamDisplay.CurrentPage) : (byte)0;

            int gearFlagsInt = 0;
            if (gearLeft != null)
            {
                if (gearLeft.inTransition) gearFlagsInt |= 2;
                else if (Mathf.Approximately(gearLeft.position, 1f)) gearFlagsInt |= 1;
            }
            if (gearCenter != null)
            {
                if (gearCenter.inTransition) gearFlagsInt |= 8;
                else if (Mathf.Approximately(gearCenter.position, 1f)) gearFlagsInt |= 4;
            }
            if (gearRight != null)
            {
                if (gearRight.inTransition) gearFlagsInt |= 32;
                else if (Mathf.Approximately(gearRight.position, 1f)) gearFlagsInt |= 16;
            }
            byte gearFlags = Convert.ToByte(gearFlagsInt);

            if (force || masterWarn != _lastMasterWarn)
            {
                _lastMasterWarn = masterWarn;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FWS_MasterWarningLight, masterWarn);
            }

            if (force || masterCaut != _lastMasterCaut)
            {
                _lastMasterCaut = masterCaut;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FWS_MasterCautionLight, masterCaut);
            }

            if (force || eng1Fire != _lastEng1Fire)
            {
                _lastEng1Fire = eng1Fire;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FWS_Eng1FireLight, eng1Fire);
            }

            if (force || eng2Fire != _lastEng2Fire)
            {
                _lastEng2Fire = eng2Fire;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FWS_Eng2FireLight, eng2Fire);
            }

            if (force || eng1Disch != _lastEng1Disch)
            {
                _lastEng1Disch = eng1Disch;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Engine_Engine_1_Agent1Disch, eng1Disch);
            }

            if (force || eng2Disch != _lastEng2Disch)
            {
                _lastEng2Disch = eng2Disch;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Engine_Engine_2_Agent1Disch, eng2Disch);
            }

            if (force || apuMaster != _lastApuMaster)
            {
                _lastApuMaster = apuMaster;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_APU_MasterOn, apuMaster);
            }

            if (force || apuStarter != _lastApuStarter)
            {
                _lastApuStarter = apuStarter;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_APU_StarterOn, apuStarter);
            }

            if (force || apuAvail != _lastApuAvail)
            {
                _lastApuAvail = apuAvail;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_APU_Avail, apuAvail);
            }

            if (force || eng1Master != _lastEng1Master)
            {
                _lastEng1Master = eng1Master;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Engine_Engine_1_MasterSwitchOn, eng1Master);
            }

            if (force || eng2Master != _lastEng2Master)
            {
                _lastEng2Master = eng2Master;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Engine_Engine_2_MasterSwitchOn, eng2Master);
            }

            if (force || ecamPage != _lastEcamPage)
            {
                _lastEcamPage = ecamPage;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ECAM_ActivePage, ecamPage);
            }

            if (force || gearFlags != _lastGearFlags)
            {
                _lastGearFlags = gearFlags;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_LandingGear_IndicatorFlags, gearFlags);
            }

            _initialized = true;
        }
    }
}
