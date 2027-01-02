using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.Fcu
{
    /// <summary>
    /// FCU 面板设定值的网络同步组件（Manual Sync）。
    /// 在 <c>_OnAvionicsBusPostStart</c> 中注册订阅，避免 Late-Joiner 启动时误抢权覆盖机主状态。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class FcuAvionicsBusSync : AbstractAvionicsBusClient
    {
        [UdonSynced] private int _selectedAirSpeedInKt;
        [UdonSynced] private float _selectedMach;
        [UdonSynced] private int _selectedHeadingOrTrackDeg;
        [UdonSynced] private int _selectedAltitudeFt;
        [UdonSynced] private int _selectedVerticalSpeedFpm;
        [UdonSynced] private float _selectedFpaDeg;
        [UdonSynced] private bool _isTrkFpaMode;
        [UdonSynced] private bool _isMachMode;
        [UdonSynced] private bool _altitudeStepIs100;
        [UdonSynced] private bool _isMetricAltOn;

        private bool _isApplyingRemoteData;

        protected override void _OnAvionicsBusPostStart()
        {
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt,
                nameof(_OnSubscribedValueChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach,
                nameof(_OnSubscribedValueChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg,
                nameof(_OnSubscribedValueChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt,
                nameof(_OnSubscribedValueChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm,
                nameof(_OnSubscribedValueChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn,
                nameof(_OnSubscribedValueChanged));
        }

        public void _OnSubscribedValueChanged()
        {
            if (_isApplyingRemoteData) return;

            TakeOwnership();
            _selectedAirSpeedInKt = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt);
            _selectedMach = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach);
            _selectedHeadingOrTrackDeg = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg);
            _selectedAltitudeFt = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            _selectedVerticalSpeedFpm = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
            _selectedFpaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);
            _isTrkFpaMode = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            _isMachMode = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode);
            _altitudeStepIs100 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100);
            _isMetricAltOn = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn);
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            _isApplyingRemoteData = true;

            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt, _selectedAirSpeedInKt);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach, _selectedMach);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg, _selectedHeadingOrTrackDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt, _selectedAltitudeFt);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, _selectedVerticalSpeedFpm);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, _selectedFpaDeg);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode, _isTrkFpaMode);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode, _isMachMode);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100, _altitudeStepIs100);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn, _isMetricAltOn);

            _isApplyingRemoteData = false;
        }

        private void TakeOwnership()
        {
            var isOwner = Networking.GetOwner(gameObject).isLocal;
            if (!isOwner)
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }
        }
    }
}
