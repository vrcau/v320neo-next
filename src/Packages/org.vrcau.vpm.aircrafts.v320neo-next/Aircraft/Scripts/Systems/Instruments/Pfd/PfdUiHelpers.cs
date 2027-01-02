using TMPro;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    public static class PfdUiHelpers
    {
        public const float DirtyEps = 0.001f;
        public const float VecDirtyEpsSq = 1e-6f;
        public const float InvalidFloat = -1e9f;

        public static float SanitizeFinite(float v) { return (v >= -1e9f && v <= 1e9f) ? v : 0f; }
        public static float Wrap01(float v) { return v - Mathf.Floor(v); }
        public static float Wrap360(float d) { float r = d - Mathf.Floor(d / 360f) * 360f; return r >= 360f ? 0f : r; }

        public static void SetLocalX(Transform tf, float x) { Vector3 lp = tf.localPosition; tf.localPosition = new Vector3(x, lp.y, lp.z); }
        public static void SetLocalY(Transform tf, float y) { Vector3 lp = tf.localPosition; tf.localPosition = new Vector3(lp.x, y, lp.z); }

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

        public static string[] BuildIntTable(int min, int max)
        {
            int count = max - min + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++) t[i] = (min + i).ToString();
            return t;
        }

        public static string[] BuildFlTable(int maxH)
        {
            string[] t = new string[maxH + 1];
            for (int i = 0; i <= maxH; i++)
            {
                if (i < 10) t[i] = "<size=79%>FL</size> 00" + i.ToString();
                else if (i < 100) t[i] = "<size=79%>FL</size> 0" + i.ToString();
                else t[i] = "<size=79%>FL</size> " + i.ToString();
            }
            return t;
        }

        public static string[] BuildAltTargetTable(int maxH)
        {
            string[] t = new string[maxH + 1];
            for (int i = 0; i <= maxH; i++)
            {
                if (i == 0) t[i] = "000";
                else t[i] = (i * 100).ToString();
            }
            return t;
        }

        public static string[] BuildMachTable(int minH, int maxH)
        {
            int count = maxH - minH + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minH + i;
                t[i] = v < 10 ? ".0" + v.ToString() + "0" : "." + v.ToString() + "0";
            }
            return t;
        }

        public static string[] BuildInHgTable(int minH, int maxH)
        {
            int count = maxH - minH + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minH + i;
                int w = v / 100;
                int f = v - w * 100;
                t[i] = f < 10 ? w.ToString() + ".0" + f.ToString() : w.ToString() + "." + f.ToString();
            }
            return t;
        }

        public static string[] BuildRaTable(int maxStep)
        {
            string[] t = new string[maxStep + 1];
            for (int i = 0; i <= maxStep; i++) t[i] = (i * 10).ToString();
            return t;
        }

        public static string[] BuildMetricTable(int maxStep)
        {
            string[] t = new string[maxStep + 1];
            for (int i = 0; i <= maxStep; i++) t[i] = (i * 10).ToString() + " M";
            return t;
        }

        public static string[] BuildMetricValueTable(int minStep, int maxStep)
        {
            int count = maxStep - minStep + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++) t[i] = ((minStep + i) * 10).ToString();
            return t;
        }
    }
}
