using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.MCDU.Scripts;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    /// <summary>
    /// Example panel handler routing all MCDU buttons through a single UdonSharpBehaviour via controlId.
    /// Control IDs:
    /// 0..5 = L1..L6, 6..11 = R1..R6,
    /// 12..23 = DIR, PROG, PERF, INIT, DATA, FPLN, SEC FPLN, RAD NAV, FUEL PRED, ATC COMM, MCDU MENU, AIRPORT,
    /// 24..27 = UP, DOWN, PREV PAGE, NEXT PAGE,
    /// 28 = CLR, 29 = SLASH, 30 = SPACE, 31 = OVFY,
    /// 100..109 = Digits 0..9, 110 = DOT, 111 = PLUSMINUS,
    /// 200..225 = Letters A..Z.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class McduControlHandler : AbstractCockpitControlHandler
    {
        public MCDU mcdu;

        private readonly string[] _letters =
        {
            "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
            "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z"
        };

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (mcdu == null || action != CockpitControlActions.PrimaryPress) return;

            if (controlId >= 200 && controlId < 200 + _letters.Length)
            {
                mcdu.Input(_letters[controlId - 200]);
                return;
            }

            if (controlId >= 100 && controlId <= 109)
            {
                mcdu.Input((controlId - 100).ToString());
                return;
            }

            switch (controlId)
            {
                case 0: mcdu.L1(); break;
                case 1: mcdu.L2(); break;
                case 2: mcdu.L3(); break;
                case 3: mcdu.L4(); break;
                case 4: mcdu.L5(); break;
                case 5: mcdu.L6(); break;
                case 6: mcdu.R1(); break;
                case 7: mcdu.R2(); break;
                case 8: mcdu.R3(); break;
                case 9: mcdu.R4(); break;
                case 10: mcdu.R5(); break;
                case 11: mcdu.R6(); break;

                case 12: mcdu.DIR(); break;
                case 13: mcdu.Prog(); break;
                case 14: mcdu.Perf(); break;
                case 15: mcdu.Init(); break;
                case 16: mcdu.Data(); break;
                case 17: mcdu.FPLN(); break;
                case 18: mcdu.SecFPLN(); break;
                case 19: mcdu.RadNav(); break;
                case 20: mcdu.FuelPred(); break;
                case 21: mcdu.AtcComm(); break;
                case 22: mcdu.McduMenu(); break;
                case 23: mcdu.Airport(); break;

                case 24: mcdu.Up(); break;
                case 25: mcdu.Down(); break;
                case 26: mcdu.PrevPage(); break;
                case 27: mcdu.NextPage(); break;

                case 28: mcdu.CLR(); break;
                case 29: mcdu.ForwardSlash(); break;
                case 30: mcdu.Space(); break;
                case 31: mcdu.Overfly(); break;

                case 110: mcdu.Input("."); break;
                case 111: mcdu.Input("+"); break;
            }
        }
    }
}
