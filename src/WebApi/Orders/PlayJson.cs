using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebApi.Orders
{
    /// <summary>
    /// JSON conventions of the Play orders service: camelCase fields, lower-case enum values,
    /// ISO-8601 UTC timestamps with millisecond precision and a bare "application/json" content type.
    /// </summary>
    public static class PlayJson
    {
        public const string ContentType = "application/json";

        public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        {
            Converters =
            {
                new JsonStringEnumConverter(new LowerCaseNamingPolicy(), allowIntegerValues: false),
                new UtcInstantConverter()
            }
        };

        public static IResult Json(object value, int statusCode = StatusCodes.Status200OK) =>
            Results.Json(value, Options, ContentType, statusCode);

        private sealed class LowerCaseNamingPolicy : JsonNamingPolicy
        {
            public override string ConvertName(string name) => name.ToLowerInvariant();
        }

        private sealed class UtcInstantConverter : JsonConverter<DateTime>
        {
            private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

            public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
                DateTime.Parse(reader.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

            public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
                writer.WriteStringValue(value.ToUniversalTime().ToString(Format, CultureInfo.InvariantCulture));
        }
    }
}
