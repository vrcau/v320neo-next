using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.ModeLogic
{
    /// <summary>
    /// FMA 模式状态与 AP 状态的网络同步组件（Manual Sync）。
    /// 在 <c>_OnAvionicsBusPostStart</c> 中注册订阅，避免 Late-Joiner 启动时误抢权覆盖机主状态。
    /// 远端收到同步后同步更新本地 <c>V32NN_Infrequent_AutoPilot_Engaged</c>。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class FlightModeAvionicsBusSync : AbstractAvionicsBusClient
    {
        [UdonSynced] private byte _lateralActiveMode;
        [UdonSynced] private byte _lateralArmedMode;
        [UdonSynced] private byte _verticalActiveMode;
        [UdonSynced] private byte _verticalArmedMode;
        [UdonSynced] private byte _autoThrustRequestedMode;
        [UdonSynced] private byte _fdCommandValidFlags;
        [UdonSynced] private byte _apDisconnectReason;
        [UdonSynced] private byte _approachCapability;
        [UdonSynced] private bool _ap1Active;
        [UdonSynced] private bool _ap2Active;
        [UdonSynced] private bool _ilsTuningFrozen;
        [UdonSynced] private bool _headingWindowDashed;
        [UdonSynced] private float _capturedAltitudeFt;
        [UdonSynced] private float _srsTargetSpeedKt;

        private bool _isApplyingRemoteData;

        protected override void _OnAvionicsBusPostStart()
        {
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason,
                nameof(_OnSubscribedValueChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen,
                nameof(_OnSubscribedValueChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed,
                nameof(_OnSubscribedValueChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt,
                nameof(_OnSubscribedValueChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt,
                nameof(_OnSubscribedValueChanged));
        }

        public void _OnSubscribedValueChanged()
        {
            if (_isApplyingRemoteData) return;

            TakeOwnership();
            _lateralActiveMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode);
            _lateralArmedMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode);
            _verticalActiveMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode);
            _verticalArmedMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode);
            _autoThrustRequestedMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode);
            _fdCommandValidFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags);
            _apDisconnectReason = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason);
            _approachCapability = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability);
            _ap1Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
            _ap2Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
            _ilsTuningFrozen = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen);
            _headingWindowDashed = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed);
            _capturedAltitudeFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt);
            _srsTargetSpeedKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt);
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            _isApplyingRemoteData = true;

            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode, _lateralActiveMode);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode, _lateralArmedMode);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode, _verticalActiveMode);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode, _verticalArmedMode);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode, _autoThrustRequestedMode);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags, _fdCommandValidFlags);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason, _apDisconnectReason);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability, _approachCapability);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active, _ap1Active);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active, _ap2Active);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen, _ilsTuningFrozen);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed, _headingWindowDashed);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt, _capturedAltitudeFt);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt, _srsTargetSpeedKt);

            var anyAp = _ap1Active || _ap2Active;
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged) != anyAp)
            {
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged, anyAp);
            }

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
