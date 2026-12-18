using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.AircraftSetup;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;
using VirtualCNS;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.Adf
{
    /// <summary>
    /// ATA 34 ADF 接收机（NDB）：执行 FMGC 与 DRAIMS 备用导航的双源隔离仲裁，
    /// 并将磁方位、相对方位与状态位图发布到 AvionicsBus。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.RadioNavigationReceiver)]
    public sealed class AdfReceiver : AbstractAvionicsBusClient
    {
        [Tooltip("ADF 接收机通道编号（当前总线支持 1，预留未来扩展 ADF 2）")]
        public int receiverIndex = 1;

        [Tooltip("ADF 天线及机头朝向参考 Transform（留空则使用本物体 Transform）")]
        public Transform antennaTransform;

        [Tooltip("本地飞机配置（用于获取 RuntimeNavaidDatabase；留空则自动向上查找）")]
        public VAU320LocalAircraftSettings localAircraftSettings;

        [Tooltip("本地/飞行员更新间隔（秒）")]
        public float activeUpdateIntervalSeconds = 0.066f;

        [Tooltip("非 Owner 且非飞行员时的远端降频更新间隔（秒）")]
        public float remoteUpdateIntervalSeconds = 0.1f;

        // 订阅的输入槽 ID
        private AvionicsBusIntDataIds _fmgcIndexId;
        private AvionicsBusIntDataIds _draimsFreqHzId;

        // 输出槽 ID
        private AvionicsBusByteDataIds _statusFlagsId;
        private AvionicsBusByteDataIds _activeTuningSourceId;
        private AvionicsBusIntDataIds _activeIndexId;
        private AvionicsBusIntDataIds _activeFreqHzId;
        private AvionicsBusStringDataIds _identityId;
        private AvionicsBusFloatDataIds _magneticBearingDegId;
        private AvionicsBusFloatDataIds _relativeBearingDegId;

        private NavaidDatabase _navaidDatabase;
        private bool _isReady;
        private float _lastUpdateTime;

        // 换台缓存
        private bool _hasTunedFrequency;
        private Transform _ndbTransform;

        // 变更检测缓存
        private bool _hasPublishedMetadata;
        private bool _hasPublishedStatusFlags;
        private byte _lastStatusFlags;
        private byte _lastTuningSource;
        private int _lastActiveIndex = -2;
        private int _lastActiveFreqHz = -1;
        private string _lastIdentity;

        protected override void _OnAvionicsBusStart()
        {
            _ResolveDataIds();
            _ResolveReferences();

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive,
                nameof(_OnTuningInputChanged));
            _SubscribeInt(_fmgcIndexId, nameof(_OnTuningInputChanged));
            _SubscribeInt(_draimsFreqHzId, nameof(_OnTuningInputChanged));
        }

        protected override void _OnAvionicsBusPostStart()
        {
            if (_navaidDatabase == null) _ResolveReferences();
            _isReady = true;
            _RefreshActiveTuning();
            _EvaluateAndPublishSignals();
        }

        public void _OnTuningInputChanged()
        {
            if (!_isReady) return;
            _RefreshActiveTuning();
            _EvaluateAndPublishSignals();
        }

        private void FixedUpdate()
        {
            if (!_isReady) return;

            var isHighRate = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership) ||
                             _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_IsPilot);
            var interval = isHighRate ? activeUpdateIntervalSeconds : remoteUpdateIntervalSeconds;

            var now = Time.time;
            if (now - _lastUpdateTime < interval) return;
            _lastUpdateTime = now;

            _EvaluateAndPublishSignals();
        }

        private void _ResolveDataIds()
        {
            _fmgcIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex;
            _draimsFreqHzId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz;

            _statusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_ADF_1_StatusFlags;
            _activeTuningSourceId = AvionicsBusByteDataIds.V32NN_Infrequent_ADF_1_ActiveTuningSource;
            _activeIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_ADF_1_ActiveNavaidIndex;
            _activeFreqHzId = AvionicsBusIntDataIds.V32NN_Infrequent_ADF_1_ActiveFrequencyHz;
            _identityId = AvionicsBusStringDataIds.V32NN_Infrequent_ADF_1_Identity;
            _magneticBearingDegId = AvionicsBusFloatDataIds.V32NN_Frequent_ADF_1_MagneticBearingDeg;
            _relativeBearingDegId = AvionicsBusFloatDataIds.V32NN_Frequent_ADF_1_RelativeBearingDeg;
        }

        private void _ResolveReferences()
        {
            if (antennaTransform == null) antennaTransform = transform;

            if (localAircraftSettings == null)
            {
                localAircraftSettings = GetComponentInParent<VAU320LocalAircraftSettings>();
            }

            if (localAircraftSettings != null && localAircraftSettings.RuntimeNavaidDatabase != null)
            {
                _navaidDatabase = localAircraftSettings.RuntimeNavaidDatabase;
            }
            else
            {
                _navaidDatabase = NavaidDatabase.GetInstance();
            }
        }

        private void _RefreshActiveTuning()
        {
            var backupActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive);

            RadioNavTuningSource activeSource;
            int resolvedIndex = -1;
            int activeFreqHz = 0;
            string identity = "";

            _hasTunedFrequency = false;
            _ndbTransform = null;

            if (backupActive)
            {
                activeSource = RadioNavTuningSource.DraimsBackup;
                var draimsFreqHz = _ReadInt(_draimsFreqHzId);

                if (draimsFreqHz > 0)
                {
                    _hasTunedFrequency = true;
                    activeFreqHz = draimsFreqHz;
                    resolvedIndex = _FindNdbIndexByFrequencyHz(draimsFreqHz);
                }
            }
            else
            {
                activeSource = RadioNavTuningSource.Fmgc;
                var fmgcIndex = _ReadInt(_fmgcIndexId);

                if (_IsValidNdbIndex(fmgcIndex))
                {
                    _hasTunedFrequency = true;
                    resolvedIndex = fmgcIndex;
                    activeFreqHz = Mathf.RoundToInt(_navaidDatabase.frequencies[resolvedIndex] * 1000.0f);
                }
            }

            if (resolvedIndex >= 0 && _navaidDatabase != null)
            {
                _ndbTransform = _navaidDatabase.transforms[resolvedIndex];
                identity = _navaidDatabase.identities[resolvedIndex] ?? "";
            }

            if (!_hasTunedFrequency && !backupActive)
            {
                activeSource = RadioNavTuningSource.None;
            }

            _PublishMetadataIfChanged(
                (byte)activeSource,
                resolvedIndex,
                activeFreqHz,
                identity);
        }

        private void _EvaluateAndPublishSignals()
        {
            if (!_hasTunedFrequency || _ndbTransform == null || _navaidDatabase == null)
            {
                _WriteFloat(_magneticBearingDegId, 0.0f);
                _WriteFloat(_relativeBearingDegId, 0.0f);

                var emptyFlags = _hasTunedFrequency ? (byte)AdfStatusFlags.Tuned : (byte)AdfStatusFlags.None;
                _PublishStatusFlagsIfChanged(emptyFlags);
                return;
            }

            RadioNavMath.ComputeAdf(
                antennaTransform,
                antennaTransform.position,
                _ndbTransform.position,
                _navaidDatabase.magneticDeclination,
                out var magBearingDeg,
                out var relBearingDeg,
                out var signalValid);

            _WriteFloat(_magneticBearingDegId, signalValid ? magBearingDeg : 0.0f);
            _WriteFloat(_relativeBearingDegId, signalValid ? relBearingDeg : 0.0f);

            var flags = (int)AdfStatusFlags.Tuned;
            if (signalValid) flags |= (int)AdfStatusFlags.SignalValid;

            _PublishStatusFlagsIfChanged((byte)flags);
        }

        private bool _IsValidNdbIndex(int index)
        {
            return _navaidDatabase != null &&
                   index >= 0 &&
                   index < _navaidDatabase.Count &&
                   _navaidDatabase._IsNDB(index);
        }

        private int _FindNdbIndexByFrequencyHz(int frequencyHz)
        {
            if (_navaidDatabase == null || frequencyHz <= 0) return -1;

            var targetKhz = frequencyHz * 0.001f;
            var tolerance = Mathf.Max(_navaidDatabase.frequencyStep * 0.5f, 0.25f);
            var count = _navaidDatabase.Count;

            for (var i = 0; i < count; i++)
            {
                if (!_navaidDatabase._IsNDB(i)) continue;
                if (Mathf.Abs(targetKhz - _navaidDatabase.frequencies[i]) < tolerance)
                {
                    return i;
                }
            }

            return -1;
        }

        private void _PublishMetadataIfChanged(
            byte tuningSource,
            int activeIndex,
            int activeFreqHz,
            string identity)
        {
            var force = !_hasPublishedMetadata;

            if (force || _lastTuningSource != tuningSource)
            {
                _lastTuningSource = tuningSource;
                _WriteAndNotifyByte(_activeTuningSourceId, tuningSource);
            }

            if (force || _lastActiveIndex != activeIndex)
            {
                _lastActiveIndex = activeIndex;
                _WriteAndNotifyInt(_activeIndexId, activeIndex);
            }

            if (force || _lastActiveFreqHz != activeFreqHz)
            {
                _lastActiveFreqHz = activeFreqHz;
                _WriteAndNotifyInt(_activeFreqHzId, activeFreqHz);
            }

            if (force || _lastIdentity != identity)
            {
                _lastIdentity = identity;
                _WriteAndNotifyString(_identityId, identity);
            }

            _hasPublishedMetadata = true;
        }

        private void _PublishStatusFlagsIfChanged(byte flags)
        {
            if (!_hasPublishedStatusFlags || _lastStatusFlags != flags)
            {
                _hasPublishedStatusFlags = true;
                _lastStatusFlags = flags;
                _WriteAndNotifyByte(_statusFlagsId, flags);
            }
        }
    }
}
