using System;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon
{
    /// <summary>
    /// 无线电导航接收机当前采用的调谐源（由接收机本地仲裁决定）。
    /// </summary>
    public enum RadioNavTuningSource : byte
    {
        None = 0,
        Fmgc = 1,
        DraimsBackup = 2
    }

    /// <summary>
    /// MMR (ILS + 配对 ILS-DME) 状态位图，对应 <c>V32NN_Infrequent_MMR_1_StatusFlags</c>。
    /// </summary>
    [Flags]
    public enum MmrStatusFlags : byte
    {
        None = 0,
        Tuned = 1 << 0,
        LocalizerValid = 1 << 1,
        GlideSlopeValid = 1 << 2,
        DmeValid = 1 << 3,
        BackCourse = 1 << 4
    }

    /// <summary>
    /// VOR (含配对 VOR-DME) 状态位图，对应 <c>V32NN_Infrequent_VOR_&lt;N&gt;_StatusFlags</c>。
    /// <para><see cref="To"/> 与 <see cref="From"/> 均为 0 时表示飞机处于过台静默锥或信号无效。</para>
    /// </summary>
    [Flags]
    public enum VorStatusFlags : byte
    {
        None = 0,
        Tuned = 1 << 0,
        SignalValid = 1 << 1,
        DmeValid = 1 << 2,
        To = 1 << 3,
        From = 1 << 4
    }

    /// <summary>
    /// ADF (NDB) 状态位图，对应 <c>V32NN_Infrequent_ADF_1_StatusFlags</c>。
    /// </summary>
    [Flags]
    public enum AdfStatusFlags : byte
    {
        None = 0,
        Tuned = 1 << 0,
        SignalValid = 1 << 1
    }
}
