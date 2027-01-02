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

        public const int PageRoseNav = 0;
        public const int PageRoseVor = 1;
        public const int PageRoseLs = 2;
        public const int PageArc = 3;

        public const float CdiDegPerDot = 5.0f;
        public const float CdiMaxDotsFcom = 2.0f;
        public const float CdiDotSpacingPx = 49.33f;

        public const float LsLocDegPerDot = 0.8f;
        public const float LsGsDegPerDot = 0.4f;
        public const float LsMaxDots = 2.0f;
        public const float LsLocDotSpacingPx = 49.33f;
        public const float LsGsDotSpacingPx = 42.67f;
        public const float LsLocExcessDots = 0.25f;
        public const float LsLocExcessRaFt = 15.0f;
        public const float LsGsExcessDots = 1.0f;
        public const float LsGsExcessRaFt = 100.0f;

        public const float RoseOuterRadiusPx = 166.5f;
        public const float ArcCx = 255.5f;
        public const float ArcCy = 412.83f;
        public const float ArcOuterRadiusPx = 327.85f;
        public const float ArcClipHalfDeg = 50.21f;
        public const float ArcOffHdgThresholdDeg = 48.25f;

        // EIS2 Magenta #FF94FF
        public const float LsMagentaR = 1.0f;
        public const float LsMagentaG = 148f / 255f;
        public const float LsMagentaB = 1.0f;

        public const float FlagFlashDurationSec = 9.0f;
        public const float FlagFlashPeriodSec = 0.5f;
        public const float TransitionFailSec = 6.0f;

        public static Color GetLsMagenta()
        {
            return new Color(LsMagentaR, LsMagentaG, LsMagentaB, 1f);
        }

        public static float SanitizeFinite(float v) { return (v >= -1e9f && v <= 1e9f) ? v : 0f; }

        public static float Wrap360(float d)
        {
            float r = d - Mathf.Floor(d / 360f) * 360f;
            return r >= 360f ? 0f : r;
        }

        public static bool IsFlashOn(bool active, float elapsedSinceTrigger)
        {
            if (!active) return false;
            float phase = elapsedSinceTrigger - Mathf.Floor(elapsedSinceTrigger / FlagFlashPeriodSec) * FlagFlashPeriodSec;
            return phase < (FlagFlashPeriodSec * 0.5f);
        }

        public static bool IsFlagVisible(bool active, float elapsedSinceTrigger)
        {
            if (!active) return false;
            if (elapsedSinceTrigger >= FlagFlashDurationSec) return true;
            return IsFlashOn(true, elapsedSinceTrigger);
        }

        public static float RangeNmFromIndex(int rangeIndex)
        {
            if (rangeIndex <= 0) return 10f;
            if (rangeIndex == 1) return 20f;
            if (rangeIndex == 2) return 40f;
            if (rangeIndex == 3) return 80f;
            if (rangeIndex == 4) return 160f;
            return 320f;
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

        public static bool SetLocalPosIfChanged(Transform tf, ref Vector2 cache, float x, float y, bool force)
        {
            if (tf == null) return false;
            if (!force && Mathf.Abs(cache.x - x) <= DirtyEps && Mathf.Abs(cache.y - y) <= DirtyEps) return false;
            cache = new Vector2(x, y);
            Vector3 lp = tf.localPosition;
            tf.localPosition = new Vector3(x, y, lp.z);
            return true;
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
