using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Isis
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class IsisLifetimeController : AbstractAvionicsBusClient
    {
        private const int MinQnhHpa = 900;
        private const int MaxQnhHpa = 1099;

        public bool isStdBaroDefault = true;
        public bool isLsEnabledDefault = false;
        public int baroQnhHpaDefault = 1013;

        protected override void _OnAvionicsBusStart()
        {
            ResetStatusToDefault();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetStatusToDefault();
        }

        private void ResetStatusToDefault()
        {
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, isStdBaroDefault);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled, isLsEnabledDefault);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa,
                Mathf.Clamp(baroQnhHpaDefault, MinQnhHpa, MaxQnhHpa));
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs01, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs23, 0);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01, 0);
        }
    }
}
