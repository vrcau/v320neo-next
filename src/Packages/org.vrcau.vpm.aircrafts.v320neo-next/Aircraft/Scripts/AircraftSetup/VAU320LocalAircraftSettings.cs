using JetBrains.Annotations;
using UdonRadioCommunicationRedux;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Communication;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VirtualCNS;

namespace VAU.V320NeoNext.Runtime.AircraftSetup
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class VAU320LocalAircraftSettings : AbstractAvionicsBusClient
    {
        #region Override Settings Fields

        [Header("Override Global Settings")] public NavaidDatabase navaidDatabaseOverride;
        public VoiceBroadcastByChannel voiceProtocolForVhfOverride;
        public int aircraftCommInstanceId = -1;

        [Header(
            "Usually this field will be set to global settings behaviour in GameObject with name of VAU320GlobalAircraftSettings during runtime Start()"
        )]
        public VAU320GlobalAircraftSettings globalAircraftSettings;

        #endregion

        #region For Aircraft Developer Only

        [Header("For Aircraft Developer Only")]
        public DependenciesInjector dependenciesInjector;

        public Transceiver udonRadioCommunicationTransceiver;

        #endregion

        #region Runtime Init Fields

        private bool _isRuntimeInit;
        [PublicAPI] public NavaidDatabase RuntimeNavaidDatabase { get; private set; }
        [PublicAPI] public VoiceBroadcastByChannel RuntimeVoiceProtocolForVhf { get; private set; }
        [PublicAPI] public int RuntimeAircraftCommInstanceId { get; private set; }
        [PublicAPI] public int Vor1DefaultNavaidIndex { get; private set; }
        [PublicAPI] public int Vor2DefaultNavaidIndex { get; private set; }
        [PublicAPI] public int IlsDefaultNavaidIndex { get; private set; }

        #endregion

        protected override void _OnAvionicsBusInitialize()
        {
            Setup();
            // Do null check only once for performance
            // This will also set child behavior fields if necessary
            RuntimeInit();
        }

        protected override void _OnAvionicsBusStart()
        {
            // 在 _OnAvionicsBusStart 写入默认调谐状态（早于 Sync 在 _OnAvionicsBusPostStart 注册订阅），
            // 避免 Late-Joiner 启动时抢权覆盖机主状态。
            ResetRadioNavDefaultsToBus();
            ResetRmpDefaultsToBus();
            ResetAcpDefaultsToBus();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetRadioNavDefaultsToBus();
            ResetRmpDefaultsToBus();
            ResetAcpDefaultsToBus();
        }

        private void Setup()
        {
            if (globalAircraftSettings) return;

            var globalObj = GameObject.Find(nameof(VAU320GlobalAircraftSettings));
            if (globalObj != null)
            {
                globalAircraftSettings = globalObj.GetComponent<VAU320GlobalAircraftSettings>();
            }

            if (!globalAircraftSettings)
                Debug.LogWarning(
                    $"No {nameof(VAU320GlobalAircraftSettings)} found in scene. Please ensure that a global aircraft settings object is present.");
        }

        private void RuntimeInit()
        {
            if (_isRuntimeInit) return;

            RuntimeNavaidDatabase = navaidDatabaseOverride
                ? navaidDatabaseOverride
                : (globalAircraftSettings ? globalAircraftSettings.navaidDatabase : NavaidDatabase.GetInstance());
            RuntimeVoiceProtocolForVhf = voiceProtocolForVhfOverride
                ? voiceProtocolForVhfOverride
                : (globalAircraftSettings ? globalAircraftSettings.voiceProtocolForVhf : null);
            RuntimeAircraftCommInstanceId = aircraftCommInstanceId >= 0
                ? aircraftCommInstanceId
                : (globalAircraftSettings ? globalAircraftSettings._AllocateAircraftCommInstanceId() : 0);

            Vor1DefaultNavaidIndex = globalAircraftSettings ? globalAircraftSettings.vor1DefaultNavaidIndex : -1;
            Vor2DefaultNavaidIndex = globalAircraftSettings ? globalAircraftSettings.vor2DefaultNavaidIndex : -1;
            IlsDefaultNavaidIndex = globalAircraftSettings ? globalAircraftSettings.ilsDefaultNavaidIndex : -1;

            if (dependenciesInjector != null)
            {
                dependenciesInjector.navaidDatabase = RuntimeNavaidDatabase;
            }

            if (udonRadioCommunicationTransceiver != null && RuntimeVoiceProtocolForVhf != null)
            {
                udonRadioCommunicationTransceiver.channelManager = RuntimeVoiceProtocolForVhf;
            }

            _isRuntimeInit = true;
        }

        private void ResetRadioNavDefaultsToBus()
        {
            // FMGC 调谐源默认状态（-1 表示未选台；ILS 航道 -1 表示自动采用跑道物理航向）
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex,
                IlsDefaultNavaidIndex);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg, -1);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex,
                Vor1DefaultNavaidIndex);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex,
                Vor2DefaultNavaidIndex);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex, -1);

            // DRAIMS 备用导航默认关闭且未设频率
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive, false);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz, 0);
        }

        private void ResetRmpDefaultsToBus()
        {
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn, true);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn, true);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio, CommChannels.Vhf1);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio, CommChannels.Vhf2);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz,
                VhfFrequencyTable.DefaultVhf1ActiveKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz,
                VhfFrequencyTable.DefaultVhf1StandbyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz,
                VhfFrequencyTable.DefaultVhf2ActiveKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz,
                VhfFrequencyTable.DefaultVhf2StandbyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz,
                VhfFrequencyTable.DefaultVhf3ActiveKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz,
                VhfFrequencyTable.DefaultVhf3StandbyKhz);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_SelIndicatorOn, false);
        }

        private void ResetAcpDefaultsToBus()
        {
            int defaultRxMask = (1 << CommChannels.ToActiveSlotIndex(CommChannels.Vhf1)) |
                                (1 << CommChannels.ToActiveSlotIndex(CommChannels.Int));
            int defaultVolPacked = AcpVolumePack.CreateDefaultPacked();

            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel, CommChannels.Vhf1);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel, CommChannels.Vhf1);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel, CommChannels.Vhf1);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch, AcpIntRadPositions.Off);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch, AcpIntRadPositions.Off);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch, AcpIntRadPositions.Off);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask, defaultRxMask);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask, defaultRxMask);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask, defaultRxMask);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked, defaultVolPacked);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked, defaultVolPacked);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked, defaultVolPacked);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode, AudioSwitchingModes.Norm);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_CaptLoudspeakerVol, 0);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_FoLoudspeakerVol, 0);
        }
    }
}