using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.ND.Script
{
    /// <summary>
    /// ND 方位指针动画驱动：从 AvionicsBus 读取 VOR 1/2（或 ADF 1）的相对方位，驱动指针旋转。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class NavaidHeadingAnimatorDriver : AbstractAvionicsBusClient
    {
        [Tooltip("指针通道编号（1 = VOR1/ADF1，2 = VOR2）")]
        public int pointerIndex = 1;

        [Tooltip("勾选后跟随本侧 EFIS 的 VOR/ADF 选择开关（仅对通道 1 生效）")]
        public bool followEfisVorAdfSelector;

        [Tooltip("跟随右侧 EFIS 选择器（仅当 followEfisVorAdfSelector 为 true 时有效）")]
        public bool useRightEfis;

        public Animator animator;
        public string navaidHeadingFloatParameter;

        private AvionicsBusByteDataIds _vorAdfSelectorId;
        private AvionicsBusByteDataIds _vorStatusFlagsId;
        private AvionicsBusFloatDataIds _vorRelBearingId;
        private int _headingParamHash;
        private bool _isReady;

        protected override void _OnAvionicsBusStart()
        {
            _vorAdfSelectorId = useRightEfis
                ? AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector
                : AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector;

            if (pointerIndex == 2)
            {
                _vorStatusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_StatusFlags;
                _vorRelBearingId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_RelativeBearingDeg;
            }
            else
            {
                _vorStatusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_StatusFlags;
                _vorRelBearingId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_RelativeBearingDeg;
            }

            if (!string.IsNullOrEmpty(navaidHeadingFloatParameter))
            {
                _headingParamHash = Animator.StringToHash(navaidHeadingFloatParameter);
                _isReady = true;
            }
        }

        private void LateUpdate()
        {
            if (!_isReady || animator == null) return;

            if (followEfisVorAdfSelector && pointerIndex == 1)
            {
                var selector = (NavigationDisplayVorAdfSelector)Convert.ToInt32(_ReadByte(_vorAdfSelectorId));
                if (selector == NavigationDisplayVorAdfSelector.Off) return;

                if (selector == NavigationDisplayVorAdfSelector.Adf)
                {
                    var adfFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ADF_1_StatusFlags);
                    if ((adfFlags & (byte)AdfStatusFlags.SignalValid) == 0) return;

                    var adfRelBearing = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADF_1_RelativeBearingDeg);
                    animator.SetFloat(_headingParamHash, adfRelBearing / 360.0f);
                    return;
                }
            }

            var vorFlags = _ReadByte(_vorStatusFlagsId);
            if ((vorFlags & (byte)VorStatusFlags.SignalValid) == 0) return;

            var vorRelBearing = _ReadFloat(_vorRelBearingId);
            animator.SetFloat(_headingParamHash, vorRelBearing / 360.0f);
        }
    }
}
