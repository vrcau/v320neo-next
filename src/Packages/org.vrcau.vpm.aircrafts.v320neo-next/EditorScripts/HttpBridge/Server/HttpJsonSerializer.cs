using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using UnityEngine;

namespace VAU.V320NeoNext.Editor.HttpBridge.Server
{
    /// <summary>
    /// Shared Newtonsoft.Json serialization settings for the HTTP server
    /// (camelCase properties, preserved dictionary keys, Vector3 as [x, y, z], NaN/Infinity as null).
    /// </summary>
    internal static class HttpJsonSerializer
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy(processDictionaryKeys: false, overrideSpecifiedNames: false)
            },
            NullValueHandling = NullValueHandling.Include,
            Formatting = Formatting.None,
            Converters =
            {
                new SafeFloatConverter(),
                new SafeDoubleConverter(),
                new Vector3ArrayConverter()
            }
        };

        public static string Serialize(object payload)
        {
            return JsonConvert.SerializeObject(payload, Settings);
        }

        private sealed class SafeFloatConverter : JsonConverter<float>
        {
            public override void WriteJson(JsonWriter writer, float value, JsonSerializer serializer)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) writer.WriteNull();
                else writer.WriteValue(value);
            }

            public override float ReadJson(JsonReader reader, Type objectType, float existingValue, bool hasExistingValue, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null) return 0f;
                return Convert.ToSingle(reader.Value);
            }
        }

        private sealed class SafeDoubleConverter : JsonConverter<double>
        {
            public override void WriteJson(JsonWriter writer, double value, JsonSerializer serializer)
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) writer.WriteNull();
                else writer.WriteValue(value);
            }

            public override double ReadJson(JsonReader reader, Type objectType, double existingValue, bool hasExistingValue, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null) return 0.0;
                return Convert.ToDouble(reader.Value);
            }
        }

        private sealed class Vector3ArrayConverter : JsonConverter<Vector3>
        {
            public override void WriteJson(JsonWriter writer, Vector3 value, JsonSerializer serializer)
            {
                writer.WriteStartArray();
                WriteSafeFloat(writer, value.x);
                WriteSafeFloat(writer, value.y);
                WriteSafeFloat(writer, value.z);
                writer.WriteEndArray();
            }

            public override Vector3 ReadJson(JsonReader reader, Type objectType, Vector3 existingValue, bool hasExistingValue, JsonSerializer serializer)
            {
                throw new NotSupportedException();
            }

            private static void WriteSafeFloat(JsonWriter writer, float value)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) writer.WriteNull();
                else writer.WriteValue(value);
            }
        }
    }
}
