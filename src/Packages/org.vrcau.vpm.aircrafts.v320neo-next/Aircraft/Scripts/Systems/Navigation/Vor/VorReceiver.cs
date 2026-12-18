using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.AircraftSetup;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;
using VirtualCNS;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.Vor
{
    /// <summary>
    /// ATA 34 VOR 接收机（含配对 VOR-DME）：支持通道 1 / 2，执行 FMGC 与 DRAIMS 备用导航的双源隔离仲裁，
    /// 并将磁方位、相对方位、航道偏差（Fly-Right 为正）、DME 距离与状态位图发布到 AvionicsBus。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.RadioNavigationReceiver)]
    public sealed class VorReceiver : AbstractAvionicsBusClient
    {
        [Tooltip("VOR 接收机通道编号（1 = VOR1，2 = VOR2）")]
        public int receiverIndex = 1;

        [Tooltip("VOR/DME 天线及机头朝向参考 Transform（留空则使用本物体 Transform）")]
        public Transform antennaTransform;

        [Tooltip("本地飞机配置（用于获取 RuntimeNavaidDatabase；留空则自动向上查找）")]
        public VAU320LocalAircraftSettings localAircraftSettings;

        [Tooltip("本地/飞行员更新间隔（秒）")]
        public float activeUpdateIntervalSeconds = 0.05f;

        [Tooltip("非 Owner 且非飞行员时的远端降频更新间隔（秒）")]
        public float remoteUpdateIntervalSeconds = 0.1f;

        // 订阅的输入槽 ID
        private AvionicsBusIntDataIds _fmgcIndexId;
        private AvionicsBusIntDataIds _fmgcCourseId;
        private AvionicsBusIntDataIds _draimsFreqKhzId;
        private AvionicsBusIntDataIds _draimsCourseId;

        // 输出槽 ID
        private AvionicsBusByteDataIds _statusFlagsId;
        private AvionicsBusByteDataIds _activeTuningSourceId;
        private AvionicsBusIntDataIds _activeIndexId;
        private AvionicsBusIntDataIds _activeFreqKhzId;
        private AvionicsBusIntDataIds _activeCourseId;
        private AvionicsBusStringDataIds _identityId;
        private AvionicsBusFloatDataIds _magneticBearingDegId;
        private AvionicsBusFloatDataIds _relativeBearingDegId;
        private AvionicsBusFloatDataIds _courseDevDegId;
        private AvionicsBusFloatDataIds _dmeDistanceNmId;

        private NavaidDatabase _navaidDatabase;
        private bool _isReady;
        private float _lastUpdateTime;

        // 换台缓存
        private bool _hasTunedFrequency;
        private Transform _vorTransform;
        private Transform _dmeTransform;
        private float _activeCourseDegFloat;

        // 变更检测缓存
        private bool _hasPublishedMetadata;
        private bool _hasPublishedStatusFlags;
        private byte _lastStatusFlags;
        private byte _lastTuningSource;
        private int _lastActiveIndex = -2;
        private int _lastActiveFreqKhz = -1;
        private int _lastActiveCourseDeg = -1;
        private string _lastIdentity;

        protected override void _OnAvionicsBusStart()
        {
            _ResolveDataIds();
            _ResolveReferences();

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive,
                nameof(_OnTuningInputChanged));
            _SubscribeInt(_fmgcIndexId, nameof(_OnTuningInputChanged));
            _SubscribeInt(_fmgcCourseId, nameof(_OnTuningInputChanged));
            _SubscribeInt(_draimsFreqKhzId, nameof(_OnTuningInputChanged));
            _SubscribeInt(_draimsCourseId, nameof(_OnTuningInputChanged));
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
            if (receiverIndex == 2)
            {
                _fmgcIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex;
                _fmgcCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg;
                _draimsFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz;
                _draimsCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg;

                _statusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_StatusFlags;
                _activeTuningSourceId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_ActiveTuningSource;
                _activeIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveNavaidIndex;
                _activeFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveFrequencyKhz;
                _activeCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveCourseDeg;
                _identityId = AvionicsBusStringDataIds.V32NN_Infrequent_VOR_2_Identity;
                _magneticBearingDegId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_MagneticBearingDeg;
                _relativeBearingDegId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_RelativeBearingDeg;
                _courseDevDegId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_CourseDeviationDeg;
                _dmeDistanceNmId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_DmeDistanceNm;
            }
            else
            {
                _fmgcIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex;
                _fmgcCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg;
                _draimsFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz;
                _draimsCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg;

                _statusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_StatusFlags;
                _activeTuningSourceId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_ActiveTuningSource;
                _activeIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveNavaidIndex;
                _activeFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveFrequencyKhz;
                _activeCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveCourseDeg;
                _identityId = AvionicsBusStringDataIds.V32NN_Infrequent_VOR_1_Identity;
                _magneticBearingDegId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_MagneticBearingDeg;
                _relativeBearingDegId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_RelativeBearingDeg;
                _courseDevDegId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_CourseDeviationDeg;
                _dmeDistanceNmId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_DmeDistanceNm;
            }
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
            int activeFreqKhz = 0;
            int activeCourseDeg = 0;
            string identity = "";

            _hasTunedFrequency = false;
            _vorTransform = null;
            _dmeTransform = null;

            if (backupActive)
            {
                activeSource = RadioNavTuningSource.DraimsBackup;
                var draimsFreqKhz = _ReadInt(_draimsFreqKhzId);
                var draimsCourse = _ReadInt(_draimsCourseId);

                if (draimsFreqKhz > 0)
                {
                    _hasTunedFrequency = true;
                    activeFreqKhz = draimsFreqKhz;
                    activeCourseDeg = RadioNavMath.NormalizeCourseDeg(draimsCourse);
                    resolvedIndex = _FindVorIndexByFrequencyKhz(draimsFreqKhz);
                }
            }
            else
            {
                activeSource = RadioNavTuningSource.Fmgc;
                var fmgcIndex = _ReadInt(_fmgcIndexId);
                var fmgcCourse = _ReadInt(_fmgcCourseId);

                if (_IsValidVorIndex(fmgcIndex))
                {
                    _hasTunedFrequency = true;
                    resolvedIndex = fmgcIndex;
                    activeFreqKhz = Mathf.RoundToInt(_navaidDatabase.frequencies[resolvedIndex] * 1000.0f);
                    activeCourseDeg = RadioNavMath.NormalizeCourseDeg(fmgcCourse);
                }
            }

            if (resolvedIndex >= 0 && _navaidDatabase != null)
            {
                _vorTransform = _navaidDatabase.transforms[resolvedIndex];

                if (_navaidDatabase._HasDME(resolvedIndex))
                {
                    var dme = _navaidDatabase.dmeTransforms[resolvedIndex];
                    _dmeTransform = dme != null ? dme : _vorTransform;
                }

                identity = _navaidDatabase.identities[resolvedIndex] ?? "";
            }

            if (!_hasTunedFrequency && !backupActive)
            {
                activeSource = RadioNavTuningSource.None;
            }

            _activeCourseDegFloat = activeCourseDeg;

            _PublishMetadataIfChanged(
                (byte)activeSource,
                resolvedIndex,
                activeFreqKhz,
                activeCourseDeg,
                identity);
        }

        private void _EvaluateAndPublishSignals()
        {
            if (!_hasTunedFrequency || _vorTransform == null || _navaidDatabase == null)
            {
                _WriteFloat(_magneticBearingDegId, 0.0f);
                _WriteFloat(_relativeBearingDegId, 0.0f);
                _WriteFloat(_courseDevDegId, 0.0f);
                _WriteFloat(_dmeDistanceNmId, 0.0f);

                var emptyFlags = _hasTunedFrequency ? (byte)VorStatusFlags.Tuned : (byte)VorStatusFlags.None;
                _PublishStatusFlagsIfChanged(emptyFlags);
                return;
            }

            var antennaPos = antennaTransform.position;

            RadioNavMath.ComputeVor(
                antennaTransform,
                antennaPos,
                _vorTransform.position,
                _activeCourseDegFloat,
                _navaidDatabase.magneticDeclination,
                out var magBearingDeg,
                out var relBearingDeg,
                out var courseDevDeg,
                out var signalValid,
                out var isTo,
                out var isFrom);

            var dmeDistanceNm = 0.0f;
            var dmeValid = false;
            if (signalValid && _dmeTransform != null)
            {
                dmeDistanceNm = RadioNavMath.ComputeDmeDistanceNm(antennaPos, _dmeTransform.position);
                dmeValid = true;
            }

            _WriteFloat(_magneticBearingDegId, signalValid ? magBearingDeg : 0.0f);
            _WriteFloat(_relativeBearingDegId, signalValid ? relBearingDeg : 0.0f);
            _WriteFloat(_courseDevDegId, signalValid && (isTo || isFrom) ? courseDevDeg : 0.0f);
            _WriteFloat(_dmeDistanceNmId, dmeValid ? dmeDistanceNm : 0.0f);

            var flags = (int)VorStatusFlags.Tuned;
            if (signalValid) flags |= (int)VorStatusFlags.SignalValid;
            if (dmeValid) flags |= (int)VorStatusFlags.DmeValid;
            if (isTo) flags |= (int)VorStatusFlags.To;
            if (isFrom) flags |= (int)VorStatusFlags.From;

            _PublishStatusFlagsIfChanged((byte)flags);
        }

        private bool _IsValidVorIndex(int index)
        {
            return _navaidDatabase != null &&
                   index >= 0 &&
                   index < _navaidDatabase.Count &&
                   _navaidDatabase._IsVOR(index);
        }

        private int _FindVorIndexByFrequencyKhz(int frequencyKhz)
        {
            if (_navaidDatabase == null || frequencyKhz <= 0) return -1;

            var targetMhz = frequencyKhz * 0.001f;
            var tolerance = _navaidDatabase.frequencyStep * 0.5f;
            var count = _navaidDatabase.Count;

            for (var i = 0; i < count; i++)
            {
                if (!_navaidDatabase._IsVOR(i)) continue;
                if (Mathf.Abs(targetMhz - _navaidDatabase.frequencies[i]) < tolerance)
                {
                    return i;
                }
            }

            return -1;
        }

        private void _PublishMetadataIfChanged(
            byte tuningSource,
            int activeIndex,
            int activeFreqKhz,
            int activeCourseDeg,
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

            if (force || _lastActiveFreqKhz != activeFreqKhz)
            {
                _lastActiveFreqKhz = activeFreqKhz;
                _WriteAndNotifyInt(_activeFreqKhzId, activeFreqKhz);
            }

            if (force || _lastActiveCourseDeg != activeCourseDeg)
            {
                _lastActiveCourseDeg = activeCourseDeg;
                _WriteAndNotifyInt(_activeCourseId, activeCourseDeg);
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
