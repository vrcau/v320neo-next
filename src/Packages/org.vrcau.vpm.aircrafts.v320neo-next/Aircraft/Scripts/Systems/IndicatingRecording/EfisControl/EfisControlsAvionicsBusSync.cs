using System;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl
{
    /// <summary>
    /// 把本侧 EFIS 控制面板对应的 bus 变量（ND 滤波器 / 页面 / 距离 / VOR-ADF 1&2 选择 + FD / LS 按钮）
    /// 打包进一个 uint 做手动同步，并在收到远端数据时写回本机 bus。
    /// <para>
    /// 数据流：
    /// <list type="bullet">
    /// <item><description>本机任一项变化 → 订阅回调 → 抢所有权 → 打包 + RequestSerialization()</description></item>
    /// <item><description>收到远端数据 → OnDeserialization() → 解包 → _WriteAndNotifyXxx 写回本机 bus，
    /// 本机上订阅了这些 id 的仪表会跟着更新</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// 所有权与循环防护沿用仓库里 A320LandingLightToggle 的做法：改动前先 EnsureOwnership()，
    /// 只有 owner 才写 _data 并请求同步；应用远端数据时用 _isApplyingSyncedData 挡住
    /// “写回 bus → 又触发本组件回调 → 再次请求同步”的循环。
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class EfisControlsAvionicsBusSync : AbstractAvionicsBusClient
    {
        /// <summary>true = 同步右侧 EFIS，false = 左侧。</summary>
        public bool isRightEfis;

        /// <summary>
        /// 打包后的同步数据：bit0 FD、bit1 LS、bit2-4 filter、bit5-7 page、bit8-10 range、bit11-12 VOR/ADF1、bit13 BaroIsStd、bit14 BaroIsInHg、bit15 MetricAltOn、bit16-17 VOR/ADF2。
        /// </summary>
        [NonSerialized] [UdonSynced] private uint _data;
        [NonSerialized] [UdonSynced] private int _baroQnhHpa;

        private const int DefaultQnhHpa = 1013;
        private const int MinQnhHpa = 745;
        private const int MaxQnhHpa = 1100;

        // 本侧对应的 bus id，在 _OnAvionicsBusStart() 里按 isRightEfis 解析一次
        private AvionicsBusByteDataIds _filterId;
        private AvionicsBusByteDataIds _pageId;
        private AvionicsBusByteDataIds _rangeId;
        private AvionicsBusByteDataIds _vorAdfId;
        private AvionicsBusByteDataIds _vorAdf2Id;
        private AvionicsBusBoolDataIds _flightDirectorId;
        private AvionicsBusBoolDataIds _landingSystemId;
        private AvionicsBusIntDataIds _baroQnhHpaId;
        private AvionicsBusBoolDataIds _baroIsStdId;
        private AvionicsBusBoolDataIds _baroIsInHgId;
        private AvionicsBusBoolDataIds _metricAltOnId;

        private bool _isBusReady;
        private bool _hasPendingDeserialization;

        // 正在把远端数据写回 bus 时置位，避免自己的订阅回调又把同样的值同步出去
        private bool _isApplyingSyncedData;

        #region Bus lifetime

        protected override void _OnAvionicsBusPostStart()
        {
            _isBusReady = true;
            _ResolveDataIds();

            // 六项全部指向同一个回调：任一项变化就重新打包整份状态（读的都是本地数组，开销可忽略）
            _SubscribeByte(_filterId, nameof(_OnEfisControlsChanged));
            _SubscribeByte(_pageId, nameof(_OnEfisControlsChanged));
            _SubscribeByte(_rangeId, nameof(_OnEfisControlsChanged));
            _SubscribeByte(_vorAdfId, nameof(_OnEfisControlsChanged));
            _SubscribeByte(_vorAdf2Id, nameof(_OnEfisControlsChanged));
            _SubscribeBool(_flightDirectorId, nameof(_OnEfisControlsChanged));
            _SubscribeBool(_landingSystemId, nameof(_OnEfisControlsChanged));
            _SubscribeInt(_baroQnhHpaId, nameof(_OnEfisControlsChanged));
            _SubscribeBool(_baroIsStdId, nameof(_OnEfisControlsChanged));
            _SubscribeBool(_baroIsInHgId, nameof(_OnEfisControlsChanged));
            _SubscribeBool(_metricAltOnId, nameof(_OnEfisControlsChanged));

            if (_hasPendingDeserialization)
            {
                _hasPendingDeserialization = false;
                _ApplySyncedDataToBus();
            }
            else
            {
                _data = _PackFromBus();
                _baroQnhHpa = _ReadBaroQnhHpaFromBus();
            }
        }

        #endregion

        #region 同步出入口

        /// <summary>bus 里任一项变化时由 Bus 回调：重新打包并请求同步。</summary>
        public void _OnEfisControlsChanged()
        {
            // 正在应用远端数据，不要回写
            if (_isApplyingSyncedData) return;

            // 和已同步的值一致就什么都不做：既不抢所有权也不发同步请求
            uint packed = _PackFromBus();
            int qnh = _ReadBaroQnhHpaFromBus();
            if (packed == _data && qnh == _baroQnhHpa) return;

            EnsureOwnership();

            _data = packed;
            _baroQnhHpa = qnh;
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            if (!_isBusReady)
            {
                _hasPendingDeserialization = true;
                return;
            }

            _ApplySyncedDataToBus();
        }

        private void EnsureOwnership()
        {
            if (!Networking.IsOwner(gameObject))
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
        }

        #endregion

        #region bus <-> _data

        private void _ResolveDataIds()
        {
            if (isRightEfis)
            {
                _filterId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayFilter;
                _pageId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayPage;
                _rangeId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayRange;
                _vorAdfId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector;
                _vorAdf2Id = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector2;

                _flightDirectorId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn;
                _landingSystemId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_LandingSystemOn;

                _baroQnhHpaId = AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroQnhHpa;
                _baroIsStdId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsStd;
                _baroIsInHgId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsInHg;
                _metricAltOnId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_MetricAltOn;
            }
            else
            {
                _filterId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayFilter;
                _pageId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayPage;
                _rangeId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayRange;
                _vorAdfId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector;
                _vorAdf2Id = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector2;

                _flightDirectorId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn;
                _landingSystemId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn;

                _baroQnhHpaId = AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroQnhHpa;
                _baroIsStdId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsStd;
                _baroIsInHgId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsInHg;
                _metricAltOnId = AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_MetricAltOn;
            }
        }

        private int _ReadBaroQnhHpaFromBus()
        {
            int raw = _ReadInt(_baroQnhHpaId);
            return raw > 0 ? Mathf.Clamp(raw, MinQnhHpa, MaxQnhHpa) : DefaultQnhHpa;
        }

        private uint _PackFromBus()
        {
            var flagsBits = 0;

            if (_ReadBool(_flightDirectorId))
                flagsBits |= (int)FlightDirectorLandingSystemFlags.FlightDirectorOn;

            if (_ReadBool(_landingSystemId))
                flagsBits |= (int)FlightDirectorLandingSystemFlags.LandingSystemOn;

            return Pack(
                (FlightDirectorLandingSystemFlags)flagsBits,
                (NavigationDisplayFilter)_ReadByte(_filterId),
                (NavigationDisplayPage)_ReadByte(_pageId),
                (NavigationDisplayRange)_ReadByte(_rangeId),
                (NavigationDisplayVorAdfSelector)_ReadByte(_vorAdfId),
                (NavigationDisplayVorAdfSelector)_ReadByte(_vorAdf2Id),
                _ReadBool(_baroIsStdId),
                _ReadBool(_baroIsInHgId),
                _ReadBool(_metricAltOnId));
        }

        private void _ApplySyncedDataToBus()
        {
            Unpack(_data, out var flags, out var filter, out var page, out var range, out var vorAdf, out var vorAdf2,
                out var baroIsStd, out var baroIsInHg, out var metricAltOn);

            var flagsBits = (int)flags;
            var qnh = _baroQnhHpa > 0 ? Mathf.Clamp(_baroQnhHpa, MinQnhHpa, MaxQnhHpa) : DefaultQnhHpa;

            _isApplyingSyncedData = true;

            // 用 WriteAndNotify：本机上订阅了这些 id 的仪表也会收到通知
            _WriteAndNotifyBool(_flightDirectorId,
                (flagsBits & (int)FlightDirectorLandingSystemFlags.FlightDirectorOn) != 0);
            _WriteAndNotifyBool(_landingSystemId,
                (flagsBits & (int)FlightDirectorLandingSystemFlags.LandingSystemOn) != 0);
            _WriteAndNotifyByte(_filterId, Convert.ToByte(filter));
            _WriteAndNotifyByte(_pageId, Convert.ToByte(page));
            _WriteAndNotifyByte(_rangeId, Convert.ToByte(range));
            _WriteAndNotifyByte(_vorAdfId, Convert.ToByte(vorAdf));
            _WriteAndNotifyByte(_vorAdf2Id, Convert.ToByte(vorAdf2));
            _WriteAndNotifyInt(_baroQnhHpaId, qnh);
            _WriteAndNotifyBool(_baroIsStdId, baroIsStd);
            _WriteAndNotifyBool(_baroIsInHgId, baroIsInHg);
            _WriteAndNotifyBool(_metricAltOnId, metricAltOn);

            _isApplyingSyncedData = false;
        }

        #endregion

        private const int FilterShift = 2;
        private const int PageShift = 5;
        private const int RangeShift = 8;
        private const int VorAdfShift = 11;
        private const int BaroIsStdBit = 1 << 13;
        private const int BaroIsInHgBit = 1 << 14;
        private const int MetricAltOnBit = 1 << 15;
        private const int VorAdf2Shift = 16;

        private static uint Pack(
            FlightDirectorLandingSystemFlags flags,
            NavigationDisplayFilter filter,
            NavigationDisplayPage page,
            NavigationDisplayRange range,
            NavigationDisplayVorAdfSelector vorAdf,
            NavigationDisplayVorAdfSelector vorAdf2,
            bool baroIsStd,
            bool baroIsInHg,
            bool metricAltOn)
        {
            uint flagsBits = 0u;
            var flagsValue = (int)flags;

            if ((flagsValue & (int)FlightDirectorLandingSystemFlags.FlightDirectorOn) != 0)
                flagsBits |= 1u << 0;

            if ((flagsValue & (int)FlightDirectorLandingSystemFlags.LandingSystemOn) != 0)
                flagsBits |= 1u << 1;

            if (baroIsStd)
                flagsBits |= (uint)BaroIsStdBit;

            if (baroIsInHg)
                flagsBits |= (uint)BaroIsInHgBit;

            if (metricAltOn)
                flagsBits |= (uint)MetricAltOnBit;

            return flagsBits |
                   ((uint)((int)filter & 0b111) << FilterShift) |
                   ((uint)((int)page & 0b111) << PageShift) |
                   ((uint)((int)range & 0b111) << RangeShift) |
                   ((uint)((int)vorAdf & 0b11) << VorAdfShift) |
                   ((uint)((int)vorAdf2 & 0b11) << VorAdf2Shift);
        }

        private static void Unpack(
            uint packed,
            out FlightDirectorLandingSystemFlags flags,
            out NavigationDisplayFilter filter,
            out NavigationDisplayPage page,
            out NavigationDisplayRange range,
            out NavigationDisplayVorAdfSelector vorAdf,
            out NavigationDisplayVorAdfSelector vorAdf2,
            out bool baroIsStd,
            out bool baroIsInHg,
            out bool metricAltOn)
        {
            var flagsBits = 0;

            if ((packed & (1u << 0)) != 0u)
                flagsBits |= (int)FlightDirectorLandingSystemFlags.FlightDirectorOn;

            if ((packed & (1u << 1)) != 0u)
                flagsBits |= (int)FlightDirectorLandingSystemFlags.LandingSystemOn;

            flags = (FlightDirectorLandingSystemFlags)flagsBits;

            filter = (NavigationDisplayFilter)((packed >> FilterShift) & 0b111u);
            page = (NavigationDisplayPage)((packed >> PageShift) & 0b111u);
            range = (NavigationDisplayRange)((packed >> RangeShift) & 0b111u);
            vorAdf = (NavigationDisplayVorAdfSelector)((packed >> VorAdfShift) & 0b11u);
            vorAdf2 = (NavigationDisplayVorAdfSelector)((packed >> VorAdf2Shift) & 0b11u);
            baroIsStd = (packed & (uint)BaroIsStdBit) != 0u;
            baroIsInHg = (packed & (uint)BaroIsInHgBit) != 0u;
            metricAltOn = (packed & (uint)MetricAltOnBit) != 0u;
        }
    }
}