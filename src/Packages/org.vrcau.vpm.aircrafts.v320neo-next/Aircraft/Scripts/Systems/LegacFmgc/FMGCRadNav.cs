using JetBrains.Annotations;
using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.LegacFmgc
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class FMGCRadNav : AbstractAvionicsBusClient
    {
        public FMGC fmgc;

        [PublicAPI]
        public bool SetVORByName(int index, string identity)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;

            var navaidIndex = fmgc.NavaidDatabase._FindIndexByIdentity(identity);
            return navaidIndex != -1 && SetVORByIndex(index, navaidIndex);
        }

        [PublicAPI]
        public bool SetVORByFrequency(int index, float frequency)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;

            var navaidIndex = fmgc.NavaidDatabase._FindIndexByFrequency(frequency);
            return navaidIndex != -1 && SetVORByIndex(index, navaidIndex);
        }

        [PublicAPI]
        public void SetVORCourse(int index, int course)
        {
            var normalized = RadioNavMath.NormalizeCourseDeg(course);
            switch (index)
            {
                case 1:
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg,
                        normalized);
                    break;
                case 2:
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg,
                        normalized);
                    break;
            }
        }

        [PublicAPI]
        public bool SetVORByIndex(int index, int navaidIndex)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;
            if (navaidIndex < 0 || navaidIndex >= fmgc.NavaidDatabase.Count) return false;
            if (!fmgc.NavaidDatabase._IsVOR(navaidIndex)) return false;

            switch (index)
            {
                case 1:
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex,
                        navaidIndex);
                    break;
                case 2:
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex,
                        navaidIndex);
                    break;
                default:
                    return false;
            }

            return true;
        }

        [PublicAPI]
        public void ClearVOR(int index)
        {
            switch (index)
            {
                case 1:
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex, -1);
                    break;
                case 2:
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex, -1);
                    break;
            }
        }

        [PublicAPI]
        public bool SetILSByName(string identity)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;

            var navaidIndex = fmgc.NavaidDatabase._FindIndexByIdentity(identity);
            return navaidIndex != -1 && SetILSByIndex(navaidIndex);
        }

        [PublicAPI]
        public bool SetILSByFrequency(float frequency)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;

            var navaidIndex = fmgc.NavaidDatabase._FindIndexByFrequency(frequency);
            return navaidIndex != -1 && SetILSByIndex(navaidIndex);
        }

        [PublicAPI]
        public bool SetILSByIndex(int navaidIndex)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;
            if (navaidIndex < 0 || navaidIndex >= fmgc.NavaidDatabase.Count) return false;
            if (!fmgc.NavaidDatabase._IsILS(navaidIndex)) return false;

            // 更换 ILS 台时将航道重置为 -1（自动采用跑道物理磁航向）
            _WriteInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg, -1);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex, navaidIndex);
            return true;
        }

        [PublicAPI]
        public void ClearILS()
        {
            _WriteInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg, -1);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex, -1);
        }

        [PublicAPI]
        public void SetILSCourse(int course)
        {
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg,
                RadioNavMath.NormalizeCourseDeg(course));
        }

        [PublicAPI]
        public bool SetADFByName(string identity)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;

            var navaidIndex = fmgc.NavaidDatabase._FindIndexByIdentity(identity);
            return navaidIndex != -1 && SetADFByIndex(navaidIndex);
        }

        [PublicAPI]
        public bool SetADFByFrequency(float frequency)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;

            var navaidIndex = fmgc.NavaidDatabase._FindIndexByFrequency(frequency);
            return navaidIndex != -1 && SetADFByIndex(navaidIndex);
        }

        [PublicAPI]
        public bool SetADFByIndex(int navaidIndex)
        {
            if (fmgc == null || fmgc.NavaidDatabase == null) return false;
            if (navaidIndex < 0 || navaidIndex >= fmgc.NavaidDatabase.Count) return false;
            if (!fmgc.NavaidDatabase._IsNDB(navaidIndex)) return false;

            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex, navaidIndex);
            return true;
        }

        [PublicAPI]
        public void ClearADF()
        {
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex, -1);
        }
    }
}
