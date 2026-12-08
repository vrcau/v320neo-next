using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Editor.HttpBridge.Api
{
    internal sealed class StatusResponse
    {
        public bool Ok { get; set; } = true;
        public int ProtocolVersion { get; set; } = 1;
        public bool IsPlaying { get; set; }
        public string Sampling { get; set; }
        public int BufferCapacity { get; set; }
        public bool AllowWrite { get; set; }
        public int BusCount { get; set; }
        public int ActiveSseConnections { get; set; }
        public long TotalSamples { get; set; }
        public string ServerTimeUtc { get; set; }
    }

    internal sealed class BusDto
    {
        public int BusId { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public bool Ready { get; set; }
    }

    internal sealed class BusesResponse
    {
        public bool Ok { get; set; } = true;
        public BusDto[] Buses { get; set; }
    }

    internal sealed class SchemaParameterDto
    {
        public string Key { get; set; }
        public string Type { get; set; }
        public int Id { get; set; }
        public string Name { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? Components { get; set; }
    }

    internal sealed class SchemaResponse
    {
        public bool Ok { get; set; } = true;
        public int SchemaVersion { get; set; } = 1;
        public int Count { get; set; }
        public SchemaParameterDto[] Parameters { get; set; }
    }

    internal sealed class SnapshotResponse
    {
        public bool Ok { get; set; } = true;
        public string Mode { get; set; } = "latest";
        public int BusId { get; set; }
        public string Sampling { get; set; }
        public long Seq { get; set; }
        public double Time { get; set; }
        public int UnityFrame { get; set; }
        public bool Diff { get; set; }
        public Dictionary<string, object> Values { get; set; }
    }

    internal sealed class BatchResponse
    {
        public bool Ok { get; set; } = true;
        public string Mode { get; set; } = "batch";
        public int BusId { get; set; }
        public string Sampling { get; set; }
        public int Dropped { get; set; }
        public int Count { get; set; }
        public long[] Seqs { get; set; }
        public double[] Times { get; set; }
        public Dictionary<string, object[]> Values { get; set; }
    }

    internal sealed class WriteItemResultDto
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public bool Ok { get; set; }
        public bool Notified { get; set; }
        public int NotifiedCount { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Error { get; set; }
    }

    internal sealed class WriteResponse
    {
        public bool Ok { get; set; }
        public int BusId { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Error { get; set; }

        public WriteItemResultDto[] Results { get; set; }
    }

    /// <summary>
    /// Maps internal bus frames/results to HTTP DTOs and validates incoming write requests.
    /// </summary>
    internal static class AvionicsBusHttpModelMapper
    {
        public static BusesResponse ToBusesResponse(AvionicsBusInfo[] buses)
        {
            int len = buses != null ? buses.Length : 0;
            var dtos = new BusDto[len];
            for (int i = 0; i < len; i++)
            {
                dtos[i] = new BusDto
                {
                    BusId = buses[i].BusId,
                    Name = buses[i].Name,
                    Path = buses[i].Path,
                    Ready = buses[i].Ready
                };
            }

            return new BusesResponse { Buses = dtos };
        }

        public static SchemaResponse ToSchemaResponse(AvionicsBusParamEntry[] entries)
        {
            int len = entries != null ? entries.Length : 0;
            var dtos = new SchemaParameterDto[len];
            for (int i = 0; i < len; i++)
            {
                AvionicsBusParamEntry e = entries[i];
                dtos[i] = new SchemaParameterDto
                {
                    Key = e.Key,
                    Type = e.TypeName,
                    Id = e.Id,
                    Name = e.Name,
                    Components = e.DataType == (int)AvionicsBusDataType.Vector3 ? 3 : (int?)null
                };
            }

            return new SchemaResponse
            {
                Count = len,
                Parameters = dtos
            };
        }

        public static SnapshotResponse ToSnapshotResponse(
            int busId,
            string samplingPhase,
            AvionicsBusFrame frame,
            IReadOnlyList<AvionicsBusParamEntry> entries,
            AvionicsBusFrame diffBase)
        {
            var values = new Dictionary<string, object>(entries != null ? entries.Count : 0);

            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    AvionicsBusParamEntry e = entries[i];
                    if (diffBase != null && frame.AreEqualAt(diffBase, e.DataType, e.Id))
                    {
                        continue;
                    }

                    values[e.Key] = ReadFrameValue(frame, e.DataType, e.Id);
                }
            }

            return new SnapshotResponse
            {
                BusId = busId,
                Sampling = samplingPhase,
                Seq = frame.Seq,
                Time = frame.Time,
                UnityFrame = frame.UnityFrame,
                Diff = diffBase != null,
                Values = values
            };
        }

        public static BatchResponse ToBatchResponse(
            int busId,
            string samplingPhase,
            IReadOnlyList<AvionicsBusFrame> frames,
            IReadOnlyList<AvionicsBusParamEntry> entries,
            int dropped)
        {
            int frameCount = frames != null ? frames.Count : 0;
            int paramCount = entries != null ? entries.Count : 0;

            var seqs = new long[frameCount];
            var times = new double[frameCount];
            for (int f = 0; f < frameCount; f++)
            {
                seqs[f] = frames[f].Seq;
                times[f] = frames[f].Time;
            }

            var values = new Dictionary<string, object[]>(paramCount);
            for (int p = 0; p < paramCount; p++)
            {
                AvionicsBusParamEntry e = entries[p];
                var column = new object[frameCount];
                for (int f = 0; f < frameCount; f++)
                {
                    column[f] = ReadFrameValue(frames[f], e.DataType, e.Id);
                }

                values[e.Key] = column;
            }

            return new BatchResponse
            {
                BusId = busId,
                Sampling = samplingPhase,
                Dropped = dropped,
                Count = frameCount,
                Seqs = seqs,
                Times = times,
                Values = values
            };
        }

        public static WriteResponse ToWriteResponse(AvionicsBusWriteBatchResult result)
        {
            var items = new WriteItemResultDto[result.Results.Count];
            for (int i = 0; i < result.Results.Count; i++)
            {
                AvionicsBusWriteItemResult r = result.Results[i];
                items[i] = new WriteItemResultDto
                {
                    Key = r.Key,
                    Name = r.Name,
                    Ok = r.Ok,
                    Notified = r.Notified,
                    NotifiedCount = r.NotifiedCount,
                    Error = string.IsNullOrEmpty(r.Error) ? null : r.Error
                };
            }

            return new WriteResponse
            {
                Ok = result.Ok,
                BusId = result.BusId,
                Error = string.IsNullOrEmpty(result.Error) ? null : result.Error,
                Results = items
            };
        }

        /// <summary>
        /// Parses a POST /api/v1/write body, accepting either a batch "items" array or a single-item object.
        /// </summary>
        public static bool TryParseWriteRequest(string jsonBody, out AvionicsBusWriteRequest request, out string error)
        {
            request = null;
            error = null;

            if (string.IsNullOrWhiteSpace(jsonBody))
            {
                error = "Request body cannot be empty.";
                return false;
            }

            JObject root;
            try
            {
                root = JObject.Parse(jsonBody);
            }
            catch (JsonException ex)
            {
                error = "Request body is not a valid JSON object: " + ex.Message;
                return false;
            }

            var req = new AvionicsBusWriteRequest();
            JToken busToken = root["bus"] ?? root["busId"];
            if (busToken != null && busToken.Type != JTokenType.Null)
            {
                if (!TryGetNumeric(busToken, out double busNum))
                {
                    error = "Field 'bus'/'busId' must be an integer.";
                    return false;
                }

                req.BusId = (int)Math.Round(busNum);
            }

            JToken itemsToken = root["items"];
            if (itemsToken != null)
            {
                if (!(itemsToken is JArray itemsArray) || itemsArray.Count == 0)
                {
                    error = "Field 'items' must be a non-empty array.";
                    return false;
                }

                for (int i = 0; i < itemsArray.Count; i++)
                {
                    if (!(itemsArray[i] is JObject itemObj))
                    {
                        error = $"items[{i}] must be a JSON object.";
                        return false;
                    }

                    if (!TryParseWriteItem(itemObj, out AvionicsBusWriteItem item, out string itemErr))
                    {
                        error = $"items[{i}]: {itemErr}";
                        return false;
                    }

                    req.Items.Add(item);
                }
            }
            else
            {
                if (!TryParseWriteItem(root, out AvionicsBusWriteItem singleItem, out string singleErr))
                {
                    error = singleErr;
                    return false;
                }

                req.Items.Add(singleItem);
            }

            request = req;
            return true;
        }

        private static bool TryParseWriteItem(JObject obj, out AvionicsBusWriteItem item, out string error)
        {
            item = null;
            error = null;

            string keyOrName = obj.Value<string>("key") ?? obj.Value<string>("name");
            if (string.IsNullOrWhiteSpace(keyOrName))
            {
                error = "Missing parameter identifier 'key' or 'name'.";
                return false;
            }

            if (!AvionicsBusParamCatalog.TryResolve(keyOrName, out AvionicsBusParamEntry entry))
            {
                error = "Unknown parameter: " + keyOrName;
                return false;
            }

            JToken valueToken = obj["value"];
            if (valueToken == null)
            {
                error = "Missing field 'value'.";
                return false;
            }

            if (!TryConvertTokenValue(entry.DataType, valueToken, out object typedValue, out string valErr))
            {
                error = valErr;
                return false;
            }

            bool notify = obj["notify"] != null && obj["notify"].Type == JTokenType.Boolean && obj.Value<bool>("notify");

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

        private static bool TryConvertTokenValue(int dataType, JToken token, out object result, out string error)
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

                error = "Float parameter requires a numeric value.";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Byte)
            {
                if (TryGetNumeric(token, out double num) && num >= 0 && num <= 255)
                {
                    result = (byte)Math.Round(num);
                    return true;
                }

                error = "Byte parameter requires an integer in [0, 255].";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Int)
            {
                if (TryGetNumeric(token, out double num) && num >= int.MinValue && num <= int.MaxValue)
                {
                    result = (int)Math.Round(num);
                    return true;
                }

                error = "Int parameter requires an integer value.";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Bool)
            {
                if (token.Type == JTokenType.Boolean)
                {
                    result = token.Value<bool>();
                    return true;
                }

                if (TryGetNumeric(token, out double num))
                {
                    result = Math.Abs(num) > 0.0001;
                    return true;
                }

                error = "Bool parameter requires true or false.";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.String)
            {
                if (token.Type == JTokenType.String)
                {
                    result = token.Value<string>() ?? "";
                    return true;
                }

                if (token.Type == JTokenType.Null)
                {
                    result = "";
                    return true;
                }

                error = "String parameter requires a string value.";
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Vector3)
            {
                if (token is JArray arr && arr.Count == 3 &&
                    TryGetNumeric(arr[0], out double ax) &&
                    TryGetNumeric(arr[1], out double ay) &&
                    TryGetNumeric(arr[2], out double az))
                {
                    result = new Vector3((float)ax, (float)ay, (float)az);
                    return true;
                }

                if (token is JObject vecObj &&
                    TryGetNumeric(vecObj["x"], out double ox) &&
                    TryGetNumeric(vecObj["y"], out double oy) &&
                    TryGetNumeric(vecObj["z"], out double oz))
                {
                    result = new Vector3((float)ox, (float)oy, (float)oz);
                    return true;
                }

                error = "Vector3 parameter requires a [x, y, z] array or {\"x\":...,\"y\":...,\"z\":...} object.";
                return false;
            }

            error = "Unsupported parameter type.";
            return false;
        }

        private static bool TryGetNumeric(JToken token, out double value)
        {
            value = 0;
            if (token == null) return false;

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                value = token.Value<double>();
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }

            if (token.Type == JTokenType.String)
            {
                return double.TryParse(token.Value<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                       && !double.IsNaN(value) && !double.IsInfinity(value);
            }

            return false;
        }

        private static object ReadFrameValue(AvionicsBusFrame frame, int dataType, int id)
        {
            if (id < 0) return null;

            if (dataType == (int)AvionicsBusDataType.Float) return id < frame.Floats.Length ? (object)frame.Floats[id] : null;
            if (dataType == (int)AvionicsBusDataType.Byte) return id < frame.Bytes.Length ? (object)frame.Bytes[id] : null;
            if (dataType == (int)AvionicsBusDataType.Int) return id < frame.Ints.Length ? (object)frame.Ints[id] : null;
            if (dataType == (int)AvionicsBusDataType.Bool) return id < frame.Bools.Length ? (object)frame.Bools[id] : null;
            if (dataType == (int)AvionicsBusDataType.String) return id < frame.Strings.Length ? frame.Strings[id] : null;
            if (dataType == (int)AvionicsBusDataType.Vector3) return id < frame.Vector3s.Length ? (object)frame.Vector3s[id] : null;

            return null;
        }
    }
}
