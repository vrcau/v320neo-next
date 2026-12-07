using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDK3.Data;

namespace VAU.V320NeoNext.Editor.HttpBridge.Api
{
    /// <summary>
    /// AvionicsBus HTTP 协议 JSON 编解码层。
    /// 数值格式与 <see cref="AvionicsBusRecorder"/> 保持一致（Vector3 为 [x, y, z]，NaN/Infinity 为 null）。
    /// </summary>
    internal static class AvionicsBusHttpJson
    {
        private const int ProtocolVersion = 1;

        public static string BuildStatusJson(
            bool isPlaying,
            string samplingPhase,
            int bufferCapacity,
            bool allowWrite,
            int busCount,
            int activeSseConnections,
            long totalSamples)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"ok\":true,\"protocolVersion\":").Append(ProtocolVersion);
            sb.Append(",\"isPlaying\":").Append(isPlaying ? "true" : "false");
            sb.Append(",\"sampling\":");
            AppendString(sb, samplingPhase);
            sb.Append(",\"bufferCapacity\":").Append(bufferCapacity.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"allowWrite\":").Append(allowWrite ? "true" : "false");
            sb.Append(",\"busCount\":").Append(busCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"activeSseConnections\":").Append(activeSseConnections.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalSamples\":").Append(totalSamples.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"serverTimeUtc\":");
            AppendString(sb, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            sb.Append('}');
            return sb.ToString();
        }

        public static string BuildBusesJson(AvionicsBusInfo[] buses)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"ok\":true,\"buses\":[");

            if (buses != null)
            {
                for (int i = 0; i < buses.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    AvionicsBusInfo info = buses[i];
                    sb.Append("{\"busId\":").Append(info.BusId.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"name\":");
                    AppendString(sb, info.Name);
                    sb.Append(",\"path\":");
                    AppendString(sb, info.Path);
                    sb.Append(",\"ready\":").Append(info.Ready ? "true" : "false");
                    sb.Append('}');
                }
            }

            sb.Append("]}");
            return sb.ToString();
        }

        public static string BuildSchemaJson(AvionicsBusParamEntry[] entries)
        {
            var sb = new StringBuilder(entries != null ? entries.Length * 96 : 128);
            sb.Append("{\"ok\":true,\"schemaVersion\":").Append(ProtocolVersion);
            sb.Append(",\"count\":").Append(entries != null ? entries.Length.ToString(CultureInfo.InvariantCulture) : "0");
            sb.Append(",\"parameters\":[");

            if (entries != null)
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    AvionicsBusParamEntry e = entries[i];
                    sb.Append("{\"key\":");
                    AppendString(sb, e.Key);
                    sb.Append(",\"type\":");
                    AppendString(sb, e.TypeName);
                    sb.Append(",\"id\":").Append(e.Id.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"name\":");
                    AppendString(sb, e.Name);
                    if (e.DataType == (int)AvionicsBusDataType.Vector3)
                    {
                        sb.Append(",\"components\":3");
                    }

                    sb.Append('}');
                }
            }

            sb.Append("]}");
            return sb.ToString();
        }

        public static string BuildSnapshotJson(
            int busId,
            string samplingPhase,
            AvionicsBusFrame frame,
            IReadOnlyList<AvionicsBusParamEntry> entries,
            AvionicsBusFrame diffBase,
            out int writtenCount)
        {
            writtenCount = 0;
            var sb = new StringBuilder(entries != null ? entries.Count * 24 + 128 : 256);

            sb.Append("{\"ok\":true,\"mode\":\"latest\"");
            sb.Append(",\"busId\":").Append(busId.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"sampling\":");
            AppendString(sb, samplingPhase);
            sb.Append(",\"seq\":").Append(frame.Seq.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"time\":");
            AppendDouble(sb, frame.Time);
            sb.Append(",\"unityFrame\":").Append(frame.UnityFrame.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"diff\":").Append(diffBase != null ? "true" : "false");
            sb.Append(",\"values\":{");

            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    AvionicsBusParamEntry e = entries[i];
                    if (diffBase != null && frame.AreEqualAt(diffBase, e.DataType, e.Id))
                    {
                        continue;
                    }

                    if (writtenCount > 0) sb.Append(',');
                    AppendString(sb, e.Key);
                    sb.Append(':');
                    AppendFrameValue(sb, frame, e.DataType, e.Id);
                    writtenCount++;
                }
            }

            sb.Append("}}");
            return sb.ToString();
        }

        /// <summary>
        /// 构造列式 Batch JSON（与 <see cref="AvionicsBusRecorder"/> 同构），最适合实时 PID 波形图直接拼接数组。
        /// </summary>
        public static string BuildBatchJson(
            int busId,
            string samplingPhase,
            IReadOnlyList<AvionicsBusFrame> frames,
            IReadOnlyList<AvionicsBusParamEntry> entries,
            int dropped)
        {
            int frameCount = frames != null ? frames.Count : 0;
            int paramCount = entries != null ? entries.Count : 0;
            var sb = new StringBuilder(Math.Max(256, frameCount * (paramCount * 10 + 24) + 128));

            sb.Append("{\"ok\":true,\"mode\":\"batch\"");
            sb.Append(",\"busId\":").Append(busId.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"sampling\":");
            AppendString(sb, samplingPhase);
            sb.Append(",\"dropped\":").Append(dropped.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"count\":").Append(frameCount.ToString(CultureInfo.InvariantCulture));

            sb.Append(",\"seqs\":[");
            for (int i = 0; i < frameCount; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(frames[i].Seq.ToString(CultureInfo.InvariantCulture));
            }

            sb.Append("],\"times\":[");
            for (int i = 0; i < frameCount; i++)
            {
                if (i > 0) sb.Append(',');
                AppendDouble(sb, frames[i].Time);
            }

            sb.Append("],\"values\":{");
            for (int p = 0; p < paramCount; p++)
            {
                if (p > 0) sb.Append(',');
                AvionicsBusParamEntry e = entries[p];
                AppendString(sb, e.Key);
                sb.Append(":[");

                for (int f = 0; f < frameCount; f++)
                {
                    if (f > 0) sb.Append(',');
                    AppendFrameValue(sb, frames[f], e.DataType, e.Id);
                }

                sb.Append(']');
            }

            sb.Append("}}");
            return sb.ToString();
        }

        public static string BuildWriteResultJson(AvionicsBusWriteBatchResult result)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"ok\":").Append(result.Ok ? "true" : "false");
            sb.Append(",\"busId\":").Append(result.BusId.ToString(CultureInfo.InvariantCulture));

            if (!string.IsNullOrEmpty(result.Error))
            {
                sb.Append(",\"error\":");
                AppendString(sb, result.Error);
            }

            sb.Append(",\"results\":[");
            for (int i = 0; i < result.Results.Count; i++)
            {
                if (i > 0) sb.Append(',');
                AvionicsBusWriteItemResult r = result.Results[i];
                sb.Append("{\"key\":");
                AppendString(sb, r.Key);
                sb.Append(",\"name\":");
                AppendString(sb, r.Name);
                sb.Append(",\"ok\":").Append(r.Ok ? "true" : "false");
                sb.Append(",\"notified\":").Append(r.Notified ? "true" : "false");
                sb.Append(",\"notifiedCount\":").Append(r.NotifiedCount.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(r.Error))
                {
                    sb.Append(",\"error\":");
                    AppendString(sb, r.Error);
                }

                sb.Append('}');
            }

            sb.Append("]}");
            return sb.ToString();
        }

        /// <summary>
        /// 解析 POST /api/v1/write 请求体，兼容批量 items 数组和单条快捷对象两种写法。
        /// </summary>
        public static bool TryParseWriteRequest(string jsonBody, out AvionicsBusWriteRequest request, out string error)
        {
            request = null;
            error = null;

            if (string.IsNullOrWhiteSpace(jsonBody))
            {
                error = "请求体不能为空。";
                return false;
            }

            if (!VRCJson.TryDeserializeFromJson(jsonBody, out DataToken root) || root.TokenType != TokenType.DataDictionary)
            {
                error = "请求体必须是合法的 JSON 对象。";
                return false;
            }

            DataDictionary rootDict = root.DataDictionary;
            var req = new AvionicsBusWriteRequest();

            if (TryGetOptionalInt(rootDict, "bus", out int? busFromShort)) req.BusId = busFromShort;
            else if (TryGetOptionalInt(rootDict, "busId", out int? busFromFull)) req.BusId = busFromFull;

            if (rootDict.TryGetValue("items", out DataToken itemsToken))
            {
                if (itemsToken.TokenType != TokenType.DataList)
                {
                    error = "字段 items 必须是数组。";
                    return false;
                }

                DataList list = itemsToken.DataList;
                if (list.Count == 0)
                {
                    error = "items 不能为空数组。";
                    return false;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    DataToken itemToken = list[i];
                    if (itemToken.TokenType != TokenType.DataDictionary)
                    {
                        error = $"items[{i}] 必须是 JSON 对象。";
                        return false;
                    }

                    if (!TryParseWriteItem(itemToken.DataDictionary, out AvionicsBusWriteItem item, out string itemErr))
                    {
                        error = $"items[{i}]: {itemErr}";
                        return false;
                    }

                    req.Items.Add(item);
                }
            }
            else
            {
                if (!TryParseWriteItem(rootDict, out AvionicsBusWriteItem singleItem, out string singleErr))
                {
                    error = singleErr;
                    return false;
                }

                req.Items.Add(singleItem);
            }

            request = req;
            return true;
        }

        private static bool TryParseWriteItem(DataDictionary dict, out AvionicsBusWriteItem item, out string error)
        {
            item = null;
            error = null;

            string keyOrName = null;
            if (dict.TryGetValue("key", out DataToken keyToken) && keyToken.TokenType == TokenType.String)
            {
                keyOrName = keyToken.String;
            }
            else if (dict.TryGetValue("name", out DataToken nameToken) && nameToken.TokenType == TokenType.String)
            {
                keyOrName = nameToken.String;
            }

            if (string.IsNullOrWhiteSpace(keyOrName))
            {
                error = "缺少参数标识 key 或 name。";
                return false;
            }

            if (!AvionicsBusParamCatalog.TryResolve(keyOrName, out AvionicsBusParamEntry entry))
            {
                error = "未找到参数：" + keyOrName;
                return false;
            }

            if (!dict.TryGetValue("value", out DataToken valueToken))
            {
                error = "缺少字段 value。";
                return false;
            }

            if (!TryConvertTokenValue(entry.DataType, valueToken, out object typedValue, out string valErr))
            {
                error = valErr;
                return false;
            }

            bool notify = false;
            if (dict.TryGetValue("notify", out DataToken notifyToken) && notifyToken.TokenType == TokenType.Boolean)
            {
                notify = notifyToken.Boolean;
            }

            item = new AvionicsBusWriteItem
            {
                RequestedKey = entry.Key,
                DataType = entry.DataType,
                Id = entry.Id,
                ParamName = entry.Name,
                Value = typedValue,
                Notify = notify
            };
            return true;
        }

        private static bool TryConvertTokenValue(int dataType, DataToken token, out object result, out string error)
        {
            result = null;
            error = null;

            if (dataType == (int)AvionicsBusDataType.Float)
            {
                if (TryGetNumeric(token, out double num))
                {
                    result = (float)num;
                    return true;
                }

                error = "Float 参数需要数值类型。";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Byte)
            {
                if (TryGetNumeric(token, out double num) && num >= 0 && num <= 255)
                {
                    result = (byte)Math.Round(num);
                    return true;
                }

                error = "Byte 参数需要 0 ~ 255 之间的整数。";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Int)
            {
                if (TryGetNumeric(token, out double num) && num >= int.MinValue && num <= int.MaxValue)
                {
                    result = (int)Math.Round(num);
                    return true;
                }

                error = "Int 参数需要整数类型。";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Bool)
            {
                if (token.TokenType == TokenType.Boolean)
                {
                    result = token.Boolean;
                    return true;
                }

                if (TryGetNumeric(token, out double num))
                {
                    result = Math.Abs(num) > 0.0001;
                    return true;
                }

                error = "Bool 参数需要 true/false。";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.String)
            {
                if (token.TokenType == TokenType.String)
                {
                    result = token.String ?? "";
                    return true;
                }

                if (token.TokenType == TokenType.Null)
                {
                    result = "";
                    return true;
                }

                error = "String 参数需要字符串类型。";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Vector3)
            {
                if (token.TokenType == TokenType.DataList && token.DataList.Count == 3)
                {
                    if (TryGetNumeric(token.DataList[0], out double x) &&
                        TryGetNumeric(token.DataList[1], out double y) &&
                        TryGetNumeric(token.DataList[2], out double z))
                    {
                        result = new Vector3((float)x, (float)y, (float)z);
                        return true;
                    }
                }
                else if (token.TokenType == TokenType.DataDictionary)
                {
                    DataDictionary d = token.DataDictionary;
                    if (d.TryGetValue("x", out DataToken tx) &&
                        d.TryGetValue("y", out DataToken ty) &&
                        d.TryGetValue("z", out DataToken tz) &&
                        TryGetNumeric(tx, out double x) &&
                        TryGetNumeric(ty, out double y) &&
                        TryGetNumeric(tz, out double z))
                    {
                        result = new Vector3((float)x, (float)y, (float)z);
                        return true;
                    }
                }

                error = "Vector3 参数需要 [x, y, z] 数组或 {\"x\":...,\"y\":...,\"z\":...} 对象。";
                return false;
            }

            error = "不支持的参数类型。";
            return false;
        }

        private static bool TryGetOptionalInt(DataDictionary dict, string key, out int? value)
        {
            value = null;
            if (!dict.TryGetValue(key, out DataToken token) || token.TokenType == TokenType.Null) return false;
            if (TryGetNumeric(token, out double num))
            {
                value = (int)Math.Round(num);
                return true;
            }

            return false;
        }

        private static bool TryGetNumeric(DataToken token, out double value)
        {
            switch (token.TokenType)
            {
                case TokenType.Double:
                    value = token.Double;
                    return !double.IsNaN(value) && !double.IsInfinity(value);
                case TokenType.Float:
                    value = token.Float;
                    return !double.IsNaN(value) && !double.IsInfinity(value);
                case TokenType.Int:
                    value = token.Int;
                    return true;
                case TokenType.Long:
                    value = token.Long;
                    return true;
                case TokenType.UInt:
                    value = token.UInt;
                    return true;
                case TokenType.ULong:
                    value = token.ULong;
                    return true;
                case TokenType.Byte:
                    value = token.Byte;
                    return true;
                case TokenType.SByte:
                    value = token.SByte;
                    return true;
                case TokenType.Short:
                    value = token.Short;
                    return true;
                case TokenType.UShort:
                    value = token.UShort;
                    return true;
                case TokenType.String:
                    return double.TryParse(token.String, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                           && !double.IsNaN(value) && !double.IsInfinity(value);
                default:
                    value = 0;
                    return false;
            }
        }

        private static void AppendFrameValue(StringBuilder sb, AvionicsBusFrame frame, int dataType, int id)
        {
            if (id < 0)
            {
                sb.Append("null");
                return;
            }

            if (dataType == (int)AvionicsBusDataType.Float)
            {
                if (id < frame.Floats.Length) AppendFloat(sb, frame.Floats[id]);
                else sb.Append("null");
            }
            else if (dataType == (int)AvionicsBusDataType.Byte)
            {
                if (id < frame.Bytes.Length) sb.Append(frame.Bytes[id].ToString(CultureInfo.InvariantCulture));
                else sb.Append("null");
            }
            else if (dataType == (int)AvionicsBusDataType.Int)
            {
                if (id < frame.Ints.Length) sb.Append(frame.Ints[id].ToString(CultureInfo.InvariantCulture));
                else sb.Append("null");
            }
            else if (dataType == (int)AvionicsBusDataType.Bool)
            {
                if (id < frame.Bools.Length) sb.Append(frame.Bools[id] ? "true" : "false");
                else sb.Append("null");
            }
            else if (dataType == (int)AvionicsBusDataType.String)
            {
                if (id < frame.Strings.Length) AppendString(sb, frame.Strings[id]);
                else sb.Append("null");
            }
            else if (dataType == (int)AvionicsBusDataType.Vector3)
            {
                if (id < frame.Vector3s.Length)
                {
                    Vector3 v = frame.Vector3s[id];
                    sb.Append('[');
                    AppendFloat(sb, v.x);
                    sb.Append(',');
                    AppendFloat(sb, v.y);
                    sb.Append(',');
                    AppendFloat(sb, v.z);
                    sb.Append(']');
                }
                else
                {
                    sb.Append("null");
                }
            }
            else
            {
                sb.Append("null");
            }
        }

        private static void AppendFloat(StringBuilder sb, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                sb.Append("null");
                return;
            }

            sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void AppendDouble(StringBuilder sb, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                sb.Append("null");
                return;
            }

            sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void AppendString(StringBuilder sb, string value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }

            sb.Append('"');
        }
    }
}
