using TMPro;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    public static class NdUiHelpers
    {
        public const float DirtyEps = 0.001f;
        public const float VecDirtyEpsSq = 1e-6f;
        public const float InvalidFloat = -1e9f;
        public const float MetersPerSecondToKnots = 1.94384449f;
        public const float CdiDegPerDot = 5.0f;
        public const float CdiMaxDotsFcom = 2.0f;
        public const float CdiDotSpacingPx = 49.33f;
        public const float FlagFlashDurationSec = 9.0f;
        public const float FlagFlashPeriodSec = 0.5f;
        public const float TransitionFailSec = 6.0f;

        public static float SanitizeFinite(float v) { return (v >= -1e9f && v <= 1e9f) ? v : 0f; }

        public static float Wrap360(float d)
        {
            float r = d - Mathf.Floor(d / 360f) * 360f;
            return r >= 360f ? 0f : r;
        }

        public static bool IsFlagVisible(bool active, float elapsedSinceTrigger)
        {
            if (!active) return false;
            if (elapsedSinceTrigger >= FlagFlashDurationSec) return true;
            float phase = elapsedSinceTrigger - Mathf.Floor(elapsedSinceTrigger / FlagFlashPeriodSec) * FlagFlashPeriodSec;
            return phase < (FlagFlashPeriodSec * 0.5f);
        }

        public static void SetLocalZRot(Transform tf, float deg)
        {
            tf.localEulerAngles = new Vector3(0f, 0f, deg);
        }

        public static void SetLocalX(Transform tf, float x)
        {
            Vector3 lp = tf.localPosition;
            tf.localPosition = new Vector3(x, lp.y, lp.z);
        }

        public static bool SetActiveIfChanged(GameObject go, ref bool cache, bool value, bool force)
        {
            if (go == null) return false;
            if (!force && cache == value) return false;
            cache = value;
            go.SetActive(value);
            return true;
        }

        public static bool SetTmpIfChanged(TextMeshProUGUI tmp, ref string cache, string value, bool force)
        {
            if (tmp == null) return false;
            if (!force && cache == value) return false;
            cache = value;
            tmp.text = value;
            return true;
        }

        public static bool SetTmpColorIfChanged(TextMeshProUGUI tmp, ref int cacheRgba, Color col, bool force)
        {
            if (tmp == null) return false;
            int packed = (Mathf.RoundToInt(col.r * 255f) << 24)
                       | (Mathf.RoundToInt(col.g * 255f) << 16)
                       | (Mathf.RoundToInt(col.b * 255f) << 8)
                       | Mathf.RoundToInt(col.a * 255f);
            if (!force && cacheRgba == packed) return false;
            cacheRgba = packed;
            tmp.color = col;
            return true;
        }

        public static bool SetRotIfChanged(Transform tf, ref float cacheDeg, float deg, bool force)
        {
            if (tf == null) return false;
            if (!force && Mathf.Abs(Mathf.DeltaAngle(cacheDeg, deg)) <= DirtyEps) return false;
            cacheDeg = deg;
            tf.localEulerAngles = new Vector3(0f, 0f, deg);
            return true;
        }

        public static bool SetVec4IfChanged(Material mat, int propId, ref Vector4 cache, Vector4 val, bool force)
        {
            if (mat == null) return false;
            if (!force && (cache - val).sqrMagnitude <= VecDirtyEpsSq) return false;
            cache = val;
            mat.SetVector(propId, val);
            return true;
        }

        public static string[] BuildIntTable(int count)
        {
            string[] t = new string[count];
            for (int i = 0; i < count; i++) t[i] = i.ToString();
            return t;
        }

        public static string[] BuildPadded2Table(int count)
        {
            string[] t = new string[count];
            for (int i = 0; i < count; i++) t[i] = i < 10 ? "0" + i.ToString() : i.ToString();
            return t;
        }

        public static string[] BuildPadded3Table(int count)
        {
            string[] t = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) t[i] = "00" + i.ToString();
                else if (i < 100) t[i] = "0" + i.ToString();
                else t[i] = i.ToString();
            }
            return t;
        }

        public static string[] BuildDmeTenthsTable(int maxTenthsExclusive)
        {
            string[] t = new string[maxTenthsExclusive];
            for (int i = 0; i < maxTenthsExclusive; i++)
            {
                int w = i / 10;
                int f = i - w * 10;
                t[i] = w.ToString() + "." + f.ToString();
            }
            return t;
        }
    }
}
