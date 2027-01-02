using System;
using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class EfisLifetimeController : AbstractAvionicsBusClient
    {
        public bool isRightEfis;

        public bool flightDirectorDefaultOn = true;
        public bool landingSystemDefaultOn;

        public int baroQnhHpaDefault = 1013;
        public bool baroIsStdDefault;
        public bool baroIsInHgDefault;
        public bool metricAltDefaultOn;

        public NavigationDisplayFilter navigationDisplayFilterDefault = NavigationDisplayFilter.Constraint;
        public NavigationDisplayPage navigationDisplayPageDefault = NavigationDisplayPage.Arc;
        public NavigationDisplayRange navigationDisplayRangeDefault = NavigationDisplayRange.Range20Nm;

        public NavigationDisplayVorAdfSelector vorAdfSelectorDefault = NavigationDisplayVorAdfSelector.Vor;
        public NavigationDisplayVorAdfSelector vorAdfSelector2Default = NavigationDisplayVorAdfSelector.Vor;

        private AvionicsBusBoolDataIds _flightDirectorId;
        private AvionicsBusBoolDataIds _landingSystemId;
        private AvionicsBusIntDataIds _baroQnhHpaId;
        private AvionicsBusBoolDataIds _baroIsStdId;
        private AvionicsBusBoolDataIds _baroIsInHgId;
        private AvionicsBusBoolDataIds _metricAltOnId;

        private AvionicsBusByteDataIds _navigationDisplayFilterId;
        private AvionicsBusByteDataIds _navigationDisplayPageId;
        private AvionicsBusByteDataIds _navigationDisplayRangeId;

        private AvionicsBusByteDataIds _vorAdfSelectorId;
        private AvionicsBusByteDataIds _vorAdfSelector2Id;

        protected override void _OnAvionicsBusStart()
        {
            _flightDirectorId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn;
            _landingSystemId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_LandingSystemOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn;

            _baroQnhHpaId = isRightEfis
                ? AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroQnhHpa
                : AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroQnhHpa;
            _baroIsStdId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsStd
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsStd;
            _baroIsInHgId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsInHg
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsInHg;
            _metricAltOnId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_MetricAltOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_MetricAltOn;

            _navigationDisplayFilterId = isRightEfis
                ? AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayFilter
                : AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayFilter;
            _navigationDisplayPageId = isRightEfis
                ? AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayPage
                : AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayPage;
            _navigationDisplayRangeId = isRightEfis
                ? AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayRange
                : AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayRange;

            _vorAdfSelectorId = isRightEfis
                ? AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector
                : AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector;
            _vorAdfSelector2Id = isRightEfis
                ? AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector2
                : AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector2;

            ResetStatusToDefault();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetStatusToDefault();
        }

        private void ResetStatusToDefault()
        {
            _WriteAndNotifyBool(_flightDirectorId, flightDirectorDefaultOn);
            _WriteAndNotifyBool(_landingSystemId, landingSystemDefaultOn);
            _WriteAndNotifyInt(_baroQnhHpaId, baroQnhHpaDefault);
            _WriteAndNotifyBool(_baroIsStdId, baroIsStdDefault);
            _WriteAndNotifyBool(_baroIsInHgId, baroIsInHgDefault);
            _WriteAndNotifyBool(_metricAltOnId, metricAltDefaultOn);

            _WriteAndNotifyByte(_navigationDisplayFilterId, Convert.ToByte(navigationDisplayFilterDefault));
            _WriteAndNotifyByte(_navigationDisplayPageId, Convert.ToByte(navigationDisplayPageDefault));
            _WriteAndNotifyByte(_navigationDisplayRangeId, Convert.ToByte(navigationDisplayRangeDefault));

            _WriteAndNotifyByte(_vorAdfSelectorId, Convert.ToByte(vorAdfSelectorDefault));
            _WriteAndNotifyByte(_vorAdfSelector2Id, Convert.ToByte(vorAdfSelector2Default));
        }
    }
}