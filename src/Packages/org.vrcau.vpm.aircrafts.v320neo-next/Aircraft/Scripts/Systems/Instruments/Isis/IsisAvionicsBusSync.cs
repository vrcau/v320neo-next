using System;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Isis
{
    /// <summary>
    /// Synchronizes ISIS controllable state on <see cref="AvionicsBus"/>
    /// (STD baro flag, LS display flag, and QNH hPa) via a single manual-synced ushort.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class IsisAvionicsBusSync : AbstractAvionicsBusClient
    {
        private const int DefaultQnhHpa = 1013;
        private const int MinQnhHpa = 900;
        private const int MaxQnhHpa = 1099;
        private const int QnhShift = 2;
        private const int QnhMask = 0x7FF;

        /// <summary>
        /// Packed ISIS state: bit0 = IsStdBaro, bit1 = IsLsEnabled, bits2..12 = BaroQnhHpa (900..1099).
        /// </summary>
        [NonSerialized] [UdonSynced] private ushort _data;

        private bool _isBusReady;
        private bool _hasPendingDeserialization;
        private bool _isApplyingSyncedData;

        protected override void _OnAvionicsBusPostStart()
        {
            _isBusReady = true;

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, nameof(_OnIsisStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled, nameof(_OnIsisStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa, nameof(_OnIsisStateChanged));

            if (_hasPendingDeserialization)
            {
                _hasPendingDeserialization = false;
                _ApplySyncedDataToBus();
            }
            else
            {
                _data = _PackFromBus();
            }
        }

        public void _OnIsisStateChanged()
        {
            if (_isApplyingSyncedData) return;

            ushort packed = _PackFromBus();
            if (packed == _data) return;

            EnsureOwnership();

            _data = packed;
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
            if (Networking.LocalPlayer != null && !Networking.IsOwner(gameObject))
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }
        }

        private ushort _PackFromBus()
        {
            bool isStdBaro = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro);
            bool isLsEnabled = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled);
            int rawQnh = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa);
            int qnh = rawQnh > 0 ? Mathf.Clamp(rawQnh, MinQnhHpa, MaxQnhHpa) : DefaultQnhHpa;
            return Pack(isStdBaro, isLsEnabled, qnh);
        }

        private void _ApplySyncedDataToBus()
        {
            Unpack(_data, out bool isStdBaro, out bool isLsEnabled, out int baroQnhHpa);

            _isApplyingSyncedData = true;

            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, isStdBaro);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled, isLsEnabled);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa, baroQnhHpa);

            _isApplyingSyncedData = false;
        }

        private static ushort Pack(bool isStdBaro, bool isLsEnabled, int baroQnhHpa)
        {
            int bits = 0;
            if (isStdBaro) bits |= 1 << 0;
            if (isLsEnabled) bits |= 1 << 1;

            int qnh = baroQnhHpa > 0 ? Mathf.Clamp(baroQnhHpa, MinQnhHpa, MaxQnhHpa) : DefaultQnhHpa;
            bits |= (qnh & QnhMask) << QnhShift;

            return Convert.ToUInt16(bits);
        }

        private static void Unpack(
            ushort packed,
            out bool isStdBaro,
            out bool isLsEnabled,
            out int baroQnhHpa)
        {
            int temp = Convert.ToInt32(packed);
            isStdBaro = (temp & (1 << 0)) != 0;
            isLsEnabled = (temp & (1 << 1)) != 0;

            int rawQnh = (temp >> QnhShift) & QnhMask;
            baroQnhHpa = rawQnh == 0 ? DefaultQnhHpa : Mathf.Clamp(rawQnh, MinQnhHpa, MaxQnhHpa);
        }
    }
}
