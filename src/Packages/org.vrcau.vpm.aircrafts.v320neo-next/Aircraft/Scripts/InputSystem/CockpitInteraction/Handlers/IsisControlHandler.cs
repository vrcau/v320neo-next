using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Instruments.Isis;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class IsisControlHandler : AbstractCockpitControlHandler
    {
        private const int DefaultQnhHpa = 1013;
        private const int MinQnhHpa = 900;
        private const int MaxQnhHpa = 1099;

        public const int IdBugsBtn = 0;
        public const int IdPlusBtn = 1;
        public const int IdMinusBtn = 2;
        public const int IdBaroKnob = 3;
        public const int IdAttRstBtn = 4;

        public IsisDataAdapter dataAdapter;
        public IsisController controller;

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (dataAdapter == null) return;

            int mult = value != 0f ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(value))) : 1;

            switch (controlId)
            {
                case IdBugsBtn:
                    if (action != CockpitControlActions.PrimaryPress) return;
                    dataAdapter._PressBugsButton();
                    NotifyController();
                    break;

                case IdPlusBtn:
                    if (action != CockpitControlActions.PrimaryPress) return;
                    if (dataAdapter.bugsPageActive)
                    {
                        dataAdapter._StepBugsSelection(-1);
                    }
                    else
                    {
                        dataAdapter._AdjustBrightness(0.1f);
                    }
                    NotifyController();
                    break;

                case IdMinusBtn:
                    if (action != CockpitControlActions.PrimaryPress) return;
                    if (dataAdapter.bugsPageActive)
                    {
                        dataAdapter._StepBugsSelection(1);
                    }
                    else
                    {
                        dataAdapter._AdjustBrightness(-0.1f);
                    }
                    NotifyController();
                    break;

                case IdBaroKnob:
                    if (dataAdapter.bugsPageActive)
                    {
                        if (action == CockpitControlActions.PrimaryPress)
                        {
                            dataAdapter._ToggleSelectedBug();
                        }
                        else if (action == CockpitControlActions.Increment)
                        {
                            dataAdapter._AdjustSelectedBug(mult);
                        }
                        else if (action == CockpitControlActions.Decrement)
                        {
                            dataAdapter._AdjustSelectedBug(-mult);
                        }
                        else
                        {
                            return;
                        }
                    }
                    else
                    {
                        if (_avionicsBus == null) return;
                        if (action == CockpitControlActions.PrimaryPress)
                        {
                            bool isStd = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro);
                            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, !isStd);
                        }
                        else if (action == CockpitControlActions.Increment || action == CockpitControlActions.Decrement)
                        {
                            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro))
                            {
                                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, false);
                            }
                            int rawQnh = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa);
                            int qnh = rawQnh > 0 ? rawQnh : DefaultQnhHpa;
                            int delta = action == CockpitControlActions.Increment ? mult : -mult;
                            qnh = Mathf.Clamp(qnh + delta, MinQnhHpa, MaxQnhHpa);
                            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa, qnh);
                        }
                        else
                        {
                            return;
                        }
                    }
                    NotifyController();
                    break;

                case IdAttRstBtn:
                    if (action != CockpitControlActions.PrimaryPress) return;
                    dataAdapter._TriggerAttReset();
                    NotifyController();
                    break;
            }
        }

        public override string _GetControlValueText(int controlId)
        {
            if (dataAdapter == null) return "";

            switch (controlId)
            {
                case IdBugsBtn:
                    return dataAdapter.bugsPageActive ? "OPEN" : "CLOSED";

                case IdPlusBtn:
                case IdMinusBtn:
                    if (dataAdapter.bugsPageActive)
                    {
                        return controlId == IdPlusBtn ? "PREV" : "NEXT";
                    }
                    return Mathf.RoundToInt(dataAdapter.brightness * 100f).ToString() + "%";

                case IdBaroKnob:
                    if (dataAdapter.bugsPageActive)
                    {
                        int idx = dataAdapter.bugsSelectedIndex;
                        if (idx < IsisDataAdapter.SPD_BUG_COUNT)
                        {
                            bool en = dataAdapter.spdBugEnabled != null && idx < dataAdapter.spdBugEnabled.Length && dataAdapter.spdBugEnabled[idx];
                            int kt = (dataAdapter.spdBugKt != null && idx < dataAdapter.spdBugKt.Length) ? dataAdapter.spdBugKt[idx] : 0;
                            return "SPD" + (idx + 1).ToString() + " " + (en ? (kt.ToString() + " KT") : "OFF");
                        }
                        int altSlot = idx == 5 ? 0 : 1;
                        bool aEn = dataAdapter.altBugEnabled != null && altSlot < dataAdapter.altBugEnabled.Length && dataAdapter.altBugEnabled[altSlot];
                        int h = (dataAdapter.altBugHundreds != null && altSlot < dataAdapter.altBugHundreds.Length) ? dataAdapter.altBugHundreds[altSlot] : 0;
                        return "ALT" + (altSlot + 1).ToString() + " " + (aEn ? ((h * 100).ToString() + " FT") : "OFF");
                    }
                    if (_avionicsBus == null) return "";
                    if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro))
                    {
                        return "STD";
                    }
                    int rawQnh = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa);
                    int qnh = rawQnh > 0 ? Mathf.Clamp(rawQnh, MinQnhHpa, MaxQnhHpa) : DefaultQnhHpa;
                    return qnh.ToString() + " hPa";

                case IdAttRstBtn:
                    return dataAdapter.attResetting ? ("RST " + dataAdapter.attResetSecondsCeil.ToString() + "s") : "READY";

                default:
                    return "";
            }
        }

        private void NotifyController()
        {
            if (controller != null)
            {
                controller._OnIsisBusStateChanged();
            }
        }
    }
}
