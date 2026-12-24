using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.AircraftSetup;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;
using VirtualCNS;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.Mmr
{
    /// <summary>
    /// ATA 34 Multi-Mode Receiver (MMR)：负责 ILS (LOC / G/S) 与配对 ILS-DME 的调谐仲裁及偏移量解算。
    /// <para>
    /// 双源隔离仲裁：订阅 FMGC 调谐源、DRAIMS 备用导航调谐源与 <c>DRAIMS_Sync_BackupNavActive</c>，
    /// 本地裁决当前生效台站并将元数据、状态位图与真实物理偏差（度 / 海里）发布到 AvionicsBus。
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.RadioNavigationReceiver)]
    public sealed class MmrReceiver : AbstractAvionicsBusClient
    {
        [Tooltip("MMR 通道编号（当前总线支持 1，预留未来扩展 MMR 2）")]
        public int receiverIndex = 1;

        [Tooltip("ILS/DME 天线参考位置（建议挂机头雷达罩/机身参考点；留空则使用本物体 Transform）")]
        public Transform antennaTransform;

        [Tooltip("本地飞机配置（用于获取 RuntimeNavaidDatabase；留空则自动向上查找）")]
        public VAU320LocalAircraftSettings localAircraftSettings;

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
        private AvionicsBusFloatDataIds _localizerCourseDegId;
        private AvionicsBusFloatDataIds _glideSlopeAngleDegId;
        private AvionicsBusFloatDataIds _localizerDevDegId;
        private AvionicsBusFloatDataIds _glideSlopeDevDegId;
        private AvionicsBusFloatDataIds _dmeDistanceNmId;

        private NavaidDatabase _navaidDatabase;
        private bool _isReady;
        private float _lastRemoteUpdateTime;

        // 当前生效台站缓存（仅换台时查库更新，运行时零查表）
        private bool _hasTunedFrequency;
        private Transform _localizerTransform;
        private Transform _glideSlopeTransform;
        private Transform _dmeTransform;
        private float _nominalGlideSlopeAngleDeg = RadioNavMath.GlideSlopeDefaultAngleDeg;

        // 上一次发布的 Infrequent 值，用于变更检测
        private bool _hasPublishedMetadata;
        private bool _hasPublishedStatusFlags;
        private byte _lastStatusFlags;
        private byte _lastTuningSource;
        private int _lastActiveIndex = -2;
        private int _lastActiveFreqKhz = -1;
        private int _lastActiveCourseDeg = -1;
        private string _lastIdentity;
        private float _lastLocalizerCourseDeg = -1.0f;
        private float _lastGlideSlopeAngleDeg = -1.0f;

        protected override void _OnAvionicsBusStart()
        {
            _ResolveDataIds();
            _ResolveReferences();

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive,
                nameof(_OnTuningInputChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen,
                nameof(_OnIlsTuningFrozenChanged));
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
            // FCOM DSC-22_30-40-80-00: 700ft RA 以下且进近模式接通时冻结 MMR 调谐选择
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen)) return;
            _RefreshActiveTuning();
            _EvaluateAndPublishSignals();
        }

        public void _OnIlsTuningFrozenChanged()
        {
            if (!_isReady) return;
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen)) return;
            _RefreshActiveTuning();
            _EvaluateAndPublishSignals();
        }

        private void FixedUpdate()
        {
            if (!_isReady) return;

            var isHighRate = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership) ||
                             _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_IsPilot);

            if (!isHighRate)
            {
                var now = Time.time;
                if (now - _lastRemoteUpdateTime < remoteUpdateIntervalSeconds) return;
                _lastRemoteUpdateTime = now;
            }

            _EvaluateAndPublishSignals();
        }

        private void _ResolveDataIds()
        {
            // 当前总线先定义 MMR 1；后续扩展 MMR 2 时可在此按 receiverIndex 分支解析
            _fmgcIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex;
            _fmgcCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg;
            _draimsFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz;
            _draimsCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg;

            _statusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags;
            _activeTuningSourceId = AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_ActiveTuningSource;
            _activeIndexId = AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveNavaidIndex;
            _activeFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz;
            _activeCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg;
            _identityId = AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity;
            _localizerCourseDegId = AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_LocalizerCourseDeg;
            _glideSlopeAngleDegId = AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_GlideSlopeAngleDeg;
            _localizerDevDegId = AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg;
            _glideSlopeDevDegId = AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg;
            _dmeDistanceNmId = AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_DmeDistanceNm;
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
            float localizerCourseDeg = 0.0f;

            _hasTunedFrequency = false;
            _localizerTransform = null;
            _glideSlopeTransform = null;
            _dmeTransform = null;
            _nominalGlideSlopeAngleDeg = RadioNavMath.GlideSlopeDefaultAngleDeg;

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
                    resolvedIndex = _FindIlsIndexByFrequencyKhz(draimsFreqKhz);
                }
            }
            else
            {
                activeSource = RadioNavTuningSource.Fmgc;
                var fmgcIndex = _ReadInt(_fmgcIndexId);
                var fmgcCourse = _ReadInt(_fmgcCourseId);

                if (_IsValidIlsIndex(fmgcIndex))
                {
                    _hasTunedFrequency = true;
                    resolvedIndex = fmgcIndex;
                    activeFreqKhz = Mathf.RoundToInt(_navaidDatabase.frequencies[resolvedIndex] * 1000.0f);
                    activeCourseDeg = fmgcCourse; // 若 < 0 则在下方回退为跑道物理磁航向
                }
            }

            if (resolvedIndex >= 0 && _navaidDatabase != null)
            {
                _localizerTransform = _navaidDatabase.transforms[resolvedIndex];
                _glideSlopeTransform = _navaidDatabase.glideSlopeTransforms[resolvedIndex];

                if (_navaidDatabase._HasDME(resolvedIndex))
                {
                    var dme = _navaidDatabase.dmeTransforms[resolvedIndex];
                    _dmeTransform = dme != null ? dme : _localizerTransform;
                }

                identity = _navaidDatabase.identities[resolvedIndex] ?? "";

                if (_localizerTransform != null)
                {
                    localizerCourseDeg = RadioNavMath.ComputeLocalizerMagneticCourseDeg(
                        _localizerTransform, _navaidDatabase.magneticDeclination);
                }

                if (_glideSlopeTransform != null)
                {
                    _nominalGlideSlopeAngleDeg = RadioNavMath.ComputeNominalGlideSlopeAngleDeg(_glideSlopeTransform);
                }

                if (activeCourseDeg < 0)
                {
                    activeCourseDeg = RadioNavMath.NormalizeCourseDeg(Mathf.RoundToInt(localizerCourseDeg));
                }
                else
                {
                    activeCourseDeg = RadioNavMath.NormalizeCourseDeg(activeCourseDeg);
                }
            }
            else if (activeCourseDeg < 0)
            {
                activeCourseDeg = 0;
            }

            if (!_hasTunedFrequency && !backupActive)
            {
                activeSource = RadioNavTuningSource.None;
            }

            _PublishMetadataIfChanged(
                (byte)activeSource,
                resolvedIndex,
                activeFreqKhz,
                activeCourseDeg,
                identity,
                localizerCourseDeg,
                _nominalGlideSlopeAngleDeg);
        }

        private void _EvaluateAndPublishSignals()
        {
            if (!_hasTunedFrequency || _localizerTransform == null)
            {
                _WriteFloat(_localizerDevDegId, 0.0f);
                _WriteFloat(_glideSlopeDevDegId, 0.0f);
                _WriteFloat(_dmeDistanceNmId, 0.0f);

                var emptyFlags = _hasTunedFrequency ? (byte)MmrStatusFlags.Tuned : (byte)MmrStatusFlags.None;
                _PublishStatusFlagsIfChanged(emptyFlags);
                return;
            }

            var antennaPos = antennaTransform.position;

            RadioNavMath.ComputeLocalizer(
                antennaPos,
                _localizerTransform.position,
                _localizerTransform.forward,
                out var locDevDeg,
                out var locValid,
                out var isBackCourse);

            var gsDevDeg = 0.0f;
            var gsValid = false;
            if (_glideSlopeTransform != null)
            {
                RadioNavMath.ComputeGlideSlope(
                    antennaPos,
                    _glideSlopeTransform.position,
                    _glideSlopeTransform.forward,
                    _glideSlopeTransform.up,
                    _nominalGlideSlopeAngleDeg,
                    locDevDeg,
                    isBackCourse,
                    out gsDevDeg,
                    out gsValid);
            }

            var dmeDistanceNm = 0.0f;
            var dmeValid = false;
            if (_dmeTransform != null)
            {
                dmeDistanceNm = RadioNavMath.ComputeDmeDistanceNm(antennaPos, _dmeTransform.position);
                dmeValid = true;
            }

            _WriteFloat(_localizerDevDegId, locValid ? locDevDeg : 0.0f);
            _WriteFloat(_glideSlopeDevDegId, gsValid ? gsDevDeg : 0.0f);
            _WriteFloat(_dmeDistanceNmId, dmeValid ? dmeDistanceNm : 0.0f);

            var flags = (int)MmrStatusFlags.Tuned;
            if (locValid) flags |= (int)MmrStatusFlags.LocalizerValid;
            if (gsValid) flags |= (int)MmrStatusFlags.GlideSlopeValid;
            if (dmeValid) flags |= (int)MmrStatusFlags.DmeValid;
            if (isBackCourse) flags |= (int)MmrStatusFlags.BackCourse;

            _PublishStatusFlagsIfChanged((byte)flags);
        }

        private bool _IsValidIlsIndex(int index)
        {
            return _navaidDatabase != null &&
                   index >= 0 &&
                   index < _navaidDatabase.Count &&
                   _navaidDatabase._IsILS(index);
        }

        private int _FindIlsIndexByFrequencyKhz(int frequencyKhz)
        {
            if (_navaidDatabase == null || frequencyKhz <= 0) return -1;

            var targetMhz = frequencyKhz * 0.001f;
            var tolerance = _navaidDatabase.frequencyStep * 0.5f;
            var count = _navaidDatabase.Count;

            for (var i = 0; i < count; i++)
            {
                if (!_navaidDatabase._IsILS(i)) continue;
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
            string identity,
            float localizerCourseDeg,
            float glideSlopeAngleDeg)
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

            if (force || !Mathf.Approximately(_lastLocalizerCourseDeg, localizerCourseDeg))
            {
                _lastLocalizerCourseDeg = localizerCourseDeg;
                _WriteAndNotifyFloat(_localizerCourseDegId, localizerCourseDeg);
            }

            if (force || !Mathf.Approximately(_lastGlideSlopeAngleDeg, glideSlopeAngleDeg))
            {
                _lastGlideSlopeAngleDeg = glideSlopeAngleDeg;
                _WriteAndNotifyFloat(_glideSlopeAngleDegId, glideSlopeAngleDeg);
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
