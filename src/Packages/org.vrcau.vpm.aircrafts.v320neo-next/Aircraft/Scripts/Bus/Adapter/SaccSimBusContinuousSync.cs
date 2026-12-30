using UdonSharp;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Bus.Adapter
{
    /// <summary>
    /// 只负责 <c>Sim_Frequent_Sync_*</c>（空速、俯仰攻角、偏航攻角）的网络镜像：
    /// 飞机 owner 每帧把总线上的值写进 <c>[UdonSynced(UdonSyncMode.Linear)]</c> 字段（Continuous 同步），
    /// 收到远端数据时写回本机总线。
    /// 不持有任何 <c>SaccAirVehicle</c> 引用，数据源写入由 <see cref="AvionicsBusSaccAirVehicleAdapter"/> 负责。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
    public sealed class SaccSimBusContinuousSync : AbstractAvionicsBusClient
    {
        private const AvionicsBusFloatDataIds IndicatedAirSpeedInMeterId =
            AvionicsBusFloatDataIds.Sim_Frequent_Sync_IndicatedAirSpeedInMeter;

        private const AvionicsBusFloatDataIds AngleOfAttackPitchId =
            AvionicsBusFloatDataIds.Sim_Frequent_Sync_AngleOfAttackPitch;

        private const AvionicsBusFloatDataIds AngleOfAttackYawId =
            AvionicsBusFloatDataIds.Sim_Frequent_Sync_AngleOfAttackYaw;

        [UdonSynced(UdonSyncMode.Linear)] private float _indicatedAirSpeedInMeter;
        [UdonSynced(UdonSyncMode.Linear)] private float _angleOfAttackPitch;
        [UdonSynced(UdonSyncMode.Linear)] private float _angleOfAttackYaw;

        protected override void _OnAvionicsBusPostStart()
        {
            _SubscribeBool(
                AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership,
                nameof(_OnHaveAircraftOwnershipChanged));
        }

        public void _OnHaveAircraftOwnershipChanged()
        {
            var hasAircraftOwnership = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership);
            if (hasAircraftOwnership) TakeOwnership();
            enabled = hasAircraftOwnership;
        }

        private void LateUpdate()
        {
            if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
            {
                enabled = false;
                return;
            }

            _indicatedAirSpeedInMeter = _ReadFloat(IndicatedAirSpeedInMeterId);
            _angleOfAttackPitch = _ReadFloat(AngleOfAttackPitchId);
            _angleOfAttackYaw = _ReadFloat(AngleOfAttackYawId);
        }

        public override void OnDeserialization()
        {
            _WriteFloat(IndicatedAirSpeedInMeterId, _indicatedAirSpeedInMeter);
            _WriteFloat(AngleOfAttackPitchId, _angleOfAttackPitch);
            _WriteFloat(AngleOfAttackYawId, _angleOfAttackYaw);
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetSyncedValues();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            ResetSyncedValues();
        }

        private void ResetSyncedValues()
        {
            _indicatedAirSpeedInMeter = 0f;
            _angleOfAttackPitch = 0f;
            _angleOfAttackYaw = 0f;

            _WriteFloat(IndicatedAirSpeedInMeterId, 0f);
            _WriteFloat(AngleOfAttackPitchId, 0f);
            _WriteFloat(AngleOfAttackYawId, 0f);
        }

        private void TakeOwnership()
        {
            if (!Utilities.IsValid(Networking.LocalPlayer)) return;

            var owner = Networking.GetOwner(gameObject);
            if (!Utilities.IsValid(owner) || !owner.isLocal)
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }
        }
    }
}
