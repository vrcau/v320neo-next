using System;
using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon
{
    /// <summary>
    /// 负责 FMGC 无线电导航调谐输入槽（ILS1 / VOR1 / VOR2 / ADF1 索引与航道）的 Manual 网络同步。
    /// <para>
    /// 只同步 FMGC 侧输入槽，不同步接收机本地解算的偏移量或派生元数据；
    /// 与 DRAIMS 备用导航同步脚本完全隔离。
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class FmgcRadNavAvionicsBusSync : AbstractAvionicsBusClient
    {
        [NonSerialized] [UdonSynced] private short _ils1Index = -1;
        [NonSerialized] [UdonSynced] private short _ils1CourseDeg = -1;
        [NonSerialized] [UdonSynced] private short _vor1Index = -1;
        [NonSerialized] [UdonSynced] private short _vor1CourseDeg;
        [NonSerialized] [UdonSynced] private short _vor2Index = -1;
        [NonSerialized] [UdonSynced] private short _vor2CourseDeg;
        [NonSerialized] [UdonSynced] private short _adf1Index = -1;

        private bool _isBusReady;
        private bool _hasPendingDeserialization;
        private bool _isApplyingSyncedData;

        protected override void _OnAvionicsBusPostStart()
        {
            _isBusReady = true;

            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex,
                nameof(_OnFmgcRadNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg,
                nameof(_OnFmgcRadNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex,
                nameof(_OnFmgcRadNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg,
                nameof(_OnFmgcRadNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex,
                nameof(_OnFmgcRadNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg,
                nameof(_OnFmgcRadNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex,
                nameof(_OnFmgcRadNavChanged));

            if (_hasPendingDeserialization)
            {
                _hasPendingDeserialization = false;
                _ApplySyncedDataToBus();
            }
            else
            {
                // 把 _OnAvionicsBusStart 阶段写入的默认值快照到本地同步字段（不抢权、不发包）
                _SnapshotFromBus();
            }
        }

        public void _OnFmgcRadNavChanged()
        {
            if (_isApplyingSyncedData) return;

            var ils1Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex);
            var ils1Course = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg);
            var vor1Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex);
            var vor1Course = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg);
            var vor2Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex);
            var vor2Course = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg);
            var adf1Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex);

            if (ils1Index == _ils1Index &&
                ils1Course == _ils1CourseDeg &&
                vor1Index == _vor1Index &&
                vor1Course == _vor1CourseDeg &&
                vor2Index == _vor2Index &&
                vor2Course == _vor2CourseDeg &&
                adf1Index == _adf1Index)
            {
                return;
            }

            _EnsureOwnership();

            _ils1Index = ils1Index;
            _ils1CourseDeg = ils1Course;
            _vor1Index = vor1Index;
            _vor1CourseDeg = vor1Course;
            _vor2Index = vor2Index;
            _vor2CourseDeg = vor2Course;
            _adf1Index = adf1Index;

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

        private void _SnapshotFromBus()
        {
            _ils1Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex);
            _ils1CourseDeg = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg);
            _vor1Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex);
            _vor1CourseDeg = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg);
            _vor2Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex);
            _vor2CourseDeg = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg);
            _adf1Index = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex);
        }

        private void _ApplySyncedDataToBus()
        {
            _isApplyingSyncedData = true;

            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex, _ils1Index);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg, _ils1CourseDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex, _vor1Index);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg, _vor1CourseDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex, _vor2Index);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg, _vor2CourseDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex, _adf1Index);

            _isApplyingSyncedData = false;
        }

        private void _EnsureOwnership()
        {
            if (!Networking.IsOwner(gameObject))
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }
        }
    }
}
