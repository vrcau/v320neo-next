using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    /// <summary>
    /// Handles EFIS controls whose physical switch ordering differs from bus enum values
    /// (VOR/ADF 1 & 2 selectors: physical left-to-right ADF(1) - OFF(0) - VOR(2)).
    /// Control IDs:
    /// 10 = CAPT VOR/ADF 1, 11 = CAPT VOR/ADF 2,
    /// 12 = FO VOR/ADF 1,   13 = FO VOR/ADF 2.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class EfisControlHandler : AbstractCockpitControlHandler
    {
        public const int IdCaptVorAdf1 = 10;
        public const int IdCaptVorAdf2 = 11;
        public const int IdFoVorAdf1 = 12;
        public const int IdFoVorAdf2 = 13;

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (_avionicsBus == null) return;
            if (!TryGetVorAdfBusId(controlId, out AvionicsBusByteDataIds busId)) return;

            int pos = BusToPhysicalPos(_ReadByte(busId));
            int nextPos = pos;

            if (action == CockpitControlActions.Increment)
            {
                nextPos = Mathf.Clamp(pos + 1, 0, 2);
            }
            else if (action == CockpitControlActions.Decrement || action == CockpitControlActions.SecondaryPress)
            {
                nextPos = Mathf.Clamp(pos - 1, 0, 2);
            }
            else if (action == CockpitControlActions.PrimaryPress)
            {
                nextPos = (pos + 1) % 3;
            }
            else
            {
                return;
            }

            if (nextPos == pos) return;
            _WriteAndNotifyByte(busId, PhysicalPosToBus(nextPos));
        }

        public override string _GetControlValueText(int controlId)
        {
            if (_avionicsBus == null) return "";
            if (!TryGetVorAdfBusId(controlId, out AvionicsBusByteDataIds busId)) return "";

            byte raw = _ReadByte(busId);
            if (raw == (byte)NavigationDisplayVorAdfSelector.Adf) return "ADF";
            if (raw == (byte)NavigationDisplayVorAdfSelector.Vor) return "VOR";
            return "OFF";
        }

        private static bool TryGetVorAdfBusId(int controlId, out AvionicsBusByteDataIds busId)
        {
            switch (controlId)
            {
                case IdCaptVorAdf1:
                    busId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector;
                    return true;
                case IdCaptVorAdf2:
                    busId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector2;
                    return true;
                case IdFoVorAdf1:
                    busId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector;
                    return true;
                case IdFoVorAdf2:
                    busId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector2;
                    return true;
                default:
                    busId = AvionicsBusByteDataIds.Count;
                    return false;
            }
        }

        private static int BusToPhysicalPos(byte raw)
        {
            if (raw == (byte)NavigationDisplayVorAdfSelector.Adf) return 0;
            if (raw == (byte)NavigationDisplayVorAdfSelector.Vor) return 2;
            return 1;
        }

        private static byte PhysicalPosToBus(int pos)
        {
            if (pos <= 0) return (byte)NavigationDisplayVorAdfSelector.Adf;
            if (pos >= 2) return (byte)NavigationDisplayVorAdfSelector.Vor;
            return (byte)NavigationDisplayVorAdfSelector.Off;
        }
    }
}
