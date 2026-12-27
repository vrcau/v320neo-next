namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem
{
    /// <summary>
    /// Pure builder utilities for pre-allocating zero-GC display string tables once during EnsureInit().
    /// UdonSharp 1.x compliant: contains NO mutable static fields and NO static readonly reference caches.
    /// </summary>
    public static class DisplayFormatCache
    {
        /// <summary>
        /// Builds a zero-padded 3-digit table ("000", "001", ..., up to count - 1).
        /// Intended for 500 ft altitude tape labels ("000", "005", "010", ...).
        /// </summary>
        public static string[] BuildPadded3Table(int count)
        {
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "00" + i.ToString();
                else if (i < 100) table[i] = "0" + i.ToString();
                else table[i] = i.ToString();
            }
            return table;
        }

        /// <summary>
        /// Builds a Mach hundredths lookup table (e.g., 45..99 -> ".45"..".99").
        /// </summary>
        public static string[] BuildMachTable(int minHundredths, int maxHundredths)
        {
            int count = maxHundredths - minHundredths + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minHundredths + i;
                if (v < 0) v = 0;
                if (v < 10) table[i] = ".0" + v.ToString();
                else if (v < 100) table[i] = "." + v.ToString();
                else
                {
                    int whole = v / 100;
                    int frac = v - whole * 100;
                    table[i] = frac < 10
                        ? whole.ToString() + ".0" + frac.ToString()
                        : whole.ToString() + "." + frac.ToString();
                }
            }
            return table;
        }

        /// <summary>
        /// Builds a QNH integer hPa lookup table (e.g., 900..1099 -> "900".."1099").
        /// </summary>
        public static string[] BuildQnhTable(int minHpa, int maxHpa)
        {
            int count = maxHpa - minHpa + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minHpa + i;
                table[i] = v.ToString();
            }
            return table;
        }

        /// <summary>
        /// Builds an altitude high-digits (hundreds of feet) table with NO leading zeros
        /// (e.g., -20..500 -> "-20", ..., "0", "25", "360", ..., "500").
        /// </summary>
        public static string[] BuildAltHighDigitsTable(int minHundreds, int maxHundreds)
        {
            int count = maxHundreds - minHundreds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minHundreds + i;
                table[i] = v.ToString();
            }
            return table;
        }

        /// <summary>
        /// Builds an unsigned altitude high-digits (hundreds of feet) table with NO leading zeros
        /// (e.g., 0..500 -> "0", "1", ..., "25", "360", ..., "500").
        /// </summary>
        public static string[] BuildAbsHundredsTable(int maxHundreds)
        {
            int count = maxHundreds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                table[i] = i.ToString();
            }
            return table;
        }

        /// <summary>
        /// Builds the ISIS initialization countdown string table
        /// ("INIT   0s".."INIT   9s", "INIT  10s".."INIT  90s").
        /// </summary>
        public static string[] BuildInitTimerTable(int maxSeconds)
        {
            int count = maxSeconds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "INIT   " + i.ToString() + "s";
                else if (i < 100) table[i] = "INIT  " + i.ToString() + "s";
                else table[i] = "INIT " + i.ToString() + "s";
            }
            return table;
        }

        /// <summary>
        /// Builds the ISIS ATT reset countdown string table
        /// ("ATT  0s".."ATT  9s", "ATT 10s").
        /// </summary>
        public static string[] BuildAttResetTable(int maxSeconds)
        {
            int count = maxSeconds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "ATT  " + i.ToString() + "s";
                else table[i] = "ATT " + i.ToString() + "s";
            }
            return table;
        }
    }
}
