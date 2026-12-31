using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Communication
{
    public static class CommChannels
    {
        public const byte None = 0;
        public const byte Vhf1 = 1;
        public const byte Vhf2 = 2;
        public const byte Vhf3 = 3;
        public const byte Int = 4;
        public const byte Pa = 5;
        public const byte Hf1 = 6;
        public const byte Hf2 = 7;
        public const byte Cab = 8;
        public const byte Vor1 = 9;
        public const byte Vor2 = 10;
        public const byte Ils = 11;
        public const byte Adf1 = 12;
        public const byte Adf2 = 13;
        public const byte Mkr = 14;

        public const int ActiveChannelCount = 5;

        public static bool IsVhf(byte channel)
        {
            return channel >= Vhf1 && channel <= Vhf3;
        }

        public static bool IsActiveTransceiverChannel(byte channel)
        {
            return channel >= Vhf1 && channel <= Pa;
        }

        public static int ToActiveSlotIndex(byte channel)
        {
            return IsActiveTransceiverChannel(channel) ? channel - 1 : -1;
        }
    }

    public static class CommSeats
    {
        public const int None = -1;
        public const int Capt = 0;
        public const int Fo = 1;
        public const int Obs1 = 2;
        public const int Obs2 = 3;
        public const int Obs3 = 4;
        public const int SlotCount = 5;
    }

    public static class AcpIndices
    {
        public const int None = -1;
        public const int Acp1 = 0;
        public const int Acp2 = 1;
        public const int Acp3 = 2;
        public const int Count = 3;

        public static int ResolveAcpForSeat(int seatIndex, byte audioSwitchingMode)
        {
            switch (seatIndex)
            {
                case CommSeats.Capt:
                    return audioSwitchingMode == AudioSwitchingModes.Capt3 ? Acp3 : Acp1;
                case CommSeats.Fo:
                    return audioSwitchingMode == AudioSwitchingModes.Fo3 ? Acp3 : Acp2;
                case CommSeats.Obs1:
                case CommSeats.Obs2:
                case CommSeats.Obs3:
                    return audioSwitchingMode == AudioSwitchingModes.Norm ? Acp3 : None;
                default:
                    return None;
            }
        }
    }

    public static class AcpIntRadPositions
    {
        public const byte Int = 0;
        public const byte Off = 1;
        public const byte Rad = 2;
    }

    public static class AudioSwitchingModes
    {
        public const byte Capt3 = 0;
        public const byte Norm = 1;
        public const byte Fo3 = 2;
    }

    public static class CommChannelIsolation
    {
        public const int BaseOffset = -10000;
        public const int InstanceStride = 10;

        public static int GetInternalChannelId(int aircraftInstanceId, byte channelType)
        {
            int safeInstanceId = aircraftInstanceId < 0 ? 0 : aircraftInstanceId;
            return BaseOffset - safeInstanceId * InstanceStride - channelType;
        }
    }

    public static class AcpVolumePack
    {
        public const int MaxStep = 15;
        public const int DefaultStep = 12;
        public const int MaxPackedSlots = 8;

        public static int GetVolumeStep(int packed, int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxPackedSlots) return 0;
            return (packed >> (slotIndex * 4)) & 0xF;
        }

        public static int SetVolumeStep(int packed, int slotIndex, int step)
        {
            if (slotIndex < 0 || slotIndex >= MaxPackedSlots) return packed;
            int clamped = Mathf.Clamp(step, 0, MaxStep);
            int shift = slotIndex * 4;
            return (packed & ~(0xF << shift)) | (clamped << shift);
        }

        public static int CreateDefaultPacked()
        {
            int packed = 0;
            for (int i = 0; i < CommChannels.ActiveChannelCount; i++)
            {
                packed = SetVolumeStep(packed, i, DefaultStep);
            }
            return packed;
        }

        public static float StepToUrcGain(int step, float maxGain)
        {
            return Mathf.Clamp01(Mathf.Clamp(step, 0, MaxStep) / (float)MaxStep) * maxGain;
        }
    }

    public static class VhfFrequencyTable
    {
        public const int MinMhz = 118;
        public const int MaxMhz = 136;
        public const int MinKhz = 118000;
        public const int MaxKhz = 136990;
        public const int ChannelsPerMhz = 160;

        public const int DefaultVhf1ActiveKhz = 122800;
        public const int DefaultVhf1StandbyKhz = 118000;
        public const int DefaultVhf2ActiveKhz = 121500;
        public const int DefaultVhf2StandbyKhz = 119000;
        public const int DefaultVhf3ActiveKhz = 131500;
        public const int DefaultVhf3StandbyKhz = 120000;

        private static int SubMhzIndexToKhz(int subMhzIndex)
        {
            int idx = ((subMhzIndex % ChannelsPerMhz) + ChannelsPerMhz) % ChannelsPerMhz;
            return (idx / 4) * 25 + (idx % 4) * 5;
        }

        private static int KhzRemainderToSubMhzIndex(int khzRemainder)
        {
            int rem = Mathf.Clamp(khzRemainder, 0, 999);
            int block25 = rem / 25;
            if (block25 > 39) block25 = 39;
            int rem25 = rem - block25 * 25;
            if (rem25 >= 20 && block25 < 39) return (block25 + 1) * 4;
            int sub25 = (rem25 + 2) / 5;
            if (sub25 > 3) sub25 = 3;
            return block25 * 4 + sub25;
        }

        public static int ClampValid(int khz)
        {
            if (khz < MinKhz) return MinKhz;
            if (khz > MaxKhz) return MaxKhz;
            int mhz = Mathf.Clamp(khz / 1000, MinMhz, MaxMhz);
            int subIdx = KhzRemainderToSubMhzIndex(khz % 1000);
            return mhz * 1000 + SubMhzIndexToKhz(subIdx);
        }

        public static int StepMhz(int khz, int delta)
        {
            int valid = ClampValid(khz);
            int span = MaxMhz - MinMhz + 1;
            int mhzOffset = ((valid / 1000 - MinMhz + delta) % span + span) % span;
            return (MinMhz + mhzOffset) * 1000 + (valid % 1000);
        }

        public static int StepKhz(int khz, int delta)
        {
            int valid = ClampValid(khz);
            int mhz = valid / 1000;
            int subIdx = KhzRemainderToSubMhzIndex(valid % 1000);
            int nextIdx = ((subIdx + delta) % ChannelsPerMhz + ChannelsPerMhz) % ChannelsPerMhz;
            return mhz * 1000 + SubMhzIndexToKhz(nextIdx);
        }

        public static string FormatFrequency(int khz)
        {
            int valid = ClampValid(khz);
            return (valid / 1000).ToString("000") + "." + (valid % 1000).ToString("000");
        }
    }
}
