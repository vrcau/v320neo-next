using System;
using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon
{
    /// <summary>
    /// 负责 DRAIMS 备用无线电导航调谐槽（BackupNavActive 开关 + ILS1/VOR1/VOR2/ADF1 频率与航道）的 Manual 网络同步。
    /// <para>
    /// 与 <see cref="FmgcRadNavAvionicsBusSync"/> 完全双源隔离；未启用 DRAIMS 备用导航时不产生网络同步流量。
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class DraimsBackupNavAvionicsBusSync : AbstractAvionicsBusClient
    {
        [NonSerialized] [UdonSynced] private bool _backupNavActive;
        [NonSerialized] [UdonSynced] private int _ils1FrequencyKhz;
        [NonSerialized] [UdonSynced] private short _ils1CourseDeg;
        [NonSerialized] [UdonSynced] private int _vor1FrequencyKhz;
        [NonSerialized] [UdonSynced] private short _vor1CourseDeg;
        [NonSerialized] [UdonSynced] private int _vor2FrequencyKhz;
        [NonSerialized] [UdonSynced] private short _vor2CourseDeg;
        [NonSerialized] [UdonSynced] private int _adf1FrequencyHz;

        private bool _isBusReady;
        private bool _hasPendingDeserialization;
        private bool _isApplyingSyncedData;

        protected override void _OnAvionicsBusPostStart()
        {
            _isBusReady = true;

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg,
                nameof(_OnDraimsBackupNavChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz,
                nameof(_OnDraimsBackupNavChanged));

            if (_hasPendingDeserialization)
            {
                _hasPendingDeserialization = false;
                _ApplySyncedDataToBus();
            }
            else
            {
                _SnapshotFromBus();
            }
        }

        public void _OnDraimsBackupNavChanged()
        {
            if (_isApplyingSyncedData) return;

            var backupNavActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive);
            var ils1Freq = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz);
            var ils1Course = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg);
            var vor1Freq = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz);
            var vor1Course = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg);
            var vor2Freq = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz);
            var vor2Course = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg);
            var adf1Freq = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz);

            if (backupNavActive == _backupNavActive &&
                ils1Freq == _ils1FrequencyKhz &&
                ils1Course == _ils1CourseDeg &&
                vor1Freq == _vor1FrequencyKhz &&
                vor1Course == _vor1CourseDeg &&
                vor2Freq == _vor2FrequencyKhz &&
                vor2Course == _vor2CourseDeg &&
                adf1Freq == _adf1FrequencyHz)
            {
                return;
            }

            _EnsureOwnership();

            _backupNavActive = backupNavActive;
            _ils1FrequencyKhz = ils1Freq;
            _ils1CourseDeg = ils1Course;
            _vor1FrequencyKhz = vor1Freq;
            _vor1CourseDeg = vor1Course;
            _vor2FrequencyKhz = vor2Freq;
            _vor2CourseDeg = vor2Course;
            _adf1FrequencyHz = adf1Freq;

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
            _backupNavActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive);
            _ils1FrequencyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz);
            _ils1CourseDeg = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg);
            _vor1FrequencyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz);
            _vor1CourseDeg = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg);
            _vor2FrequencyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz);
            _vor2CourseDeg = (short)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg);
            _adf1FrequencyHz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz);
        }

        private void _ApplySyncedDataToBus()
        {
            _isApplyingSyncedData = true;

            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive, _backupNavActive);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz,
                _ils1FrequencyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg,
                _ils1CourseDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz,
                _vor1FrequencyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg,
                _vor1CourseDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz,
                _vor2FrequencyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg,
                _vor2CourseDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz,
                _adf1FrequencyHz);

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
