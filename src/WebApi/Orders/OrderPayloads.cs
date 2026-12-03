using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Dtos;
using Domain.Entities;

namespace WebApi.Orders
{
    /// <summary>
    /// Validates request bodies the way the Play Reads[T] did, collecting every error keyed by JsPath ("obj.items[0].sku").
    /// </summary>
    public sealed class OrderPayloads
    {
        public const int MaxItems = 100;
        public const decimal MaxUnitPrice = 1_000_000_000m;

        private static readonly Regex CurrencyPattern = new("^[A-Z]{3}$", RegexOptions.Compiled);

        private readonly Dictionary<string, List<JsErrorEntry>> _errors = new();

        public IReadOnlyDictionary<string, IReadOnlyList<JsErrorEntry>> Errors =>
            _errors.ToDictionary(e => e.Key, e => (IReadOnlyList<JsErrorEntry>)e.Value);

        public bool IsValid => _errors.Count == 0;

        public CreateOrderRequest? ReadCreate(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                Add("obj", "error.expected.jsobject");
                return null;
            }

            var customerId = RequiredString(root, "customerId");
            var currency = RequiredString(root, "currency");
            if (currency is not null && (currency.Length != 3 || !CurrencyPattern.IsMatch(currency)))
                Add("obj.currency", "error.pattern", CurrencyPattern.ToString());

            IReadOnlyList<OrderLineDto>? items = null;
            if (root.TryGetProperty("items", out var itemsElement))
                items = ReadItems(itemsElement, "obj.items");
            else
                Add("obj.items", "error.path.missing");

            return IsValid ? new CreateOrderRequest(customerId!, currency!, items!) : null;
        }

        public PatchOrderRequest? ReadPatch(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                Add("obj", "error.expected.jsobject");
                return null;
            }

            OrderStatus? status = null;
            if (root.TryGetProperty("status", out var statusElement))
            {
                if (statusElement.ValueKind != JsonValueKind.String)
                    Add("obj.status", "error.expected.jsstring");
                else if (TryParseStatus(statusElement.GetString(), out var parsed))
                    status = parsed;
                else
                    Add("obj.status", "error.expected.validenumvalue");
            }

            IReadOnlyList<OrderLineDto>? items = null;
            if (root.TryGetProperty("items", out var itemsElement))
                items = ReadItems(itemsElement, "obj.items");

            if (IsValid && status is null && items is null)
                Add("obj", "error.minProperties", 1);

            return IsValid ? new PatchOrderRequest(status, items) : null;
        }

        public static bool TryParseStatus(string? value, out OrderStatus status)
        {
            status = default;
            foreach (var candidate in Enum.GetValues<OrderStatus>())
            {
                if (candidate.ToString().ToLowerInvariant() != value) continue;
                status = candidate;
                return true;
            }
            return false;
        }

        private IReadOnlyList<OrderLineDto>? ReadItems(JsonElement element, string path)
        {
            if (element.ValueKind != JsonValueKind.Array)
            {
                Add(path, "error.expected.jsarray");
                return null;
            }
            if (element.GetArrayLength() == 0)
            {
                Add(path, "error.minLength", 1);
                return null;
            }
            if (element.GetArrayLength() > MaxItems)
            {
                Add(path, "error.maxLength", MaxItems);
                return null;
            }

            var lines = new List<OrderLineDto>();
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                var itemPath = $"{path}[{index++}]";
                if (item.ValueKind != JsonValueKind.Object)
                {
                    Add(itemPath, "error.expected.jsobject");
                    continue;
                }

                var sku = RequiredString(item, "sku", itemPath);
                var quantity = RequiredInt(item, "quantity", itemPath, min: 1);
                var unitPrice = RequiredDecimal(item, "unitPrice", itemPath, min: 0, max: MaxUnitPrice);
                if (sku is not null && quantity is not null && unitPrice is not null)
                    lines.Add(new OrderLineDto(sku, quantity.Value, unitPrice.Value));
            }
            return lines;
        }

        private string? RequiredString(JsonElement obj, string name, string parent = "obj")
        {
            var path = $"{parent}.{name}";
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                Add(path, "error.path.missing");
                return null;
            }
            if (value.ValueKind != JsonValueKind.String)
            {
                Add(path, "error.expected.jsstring");
                return null;
            }
            var text = value.GetString()!;
            if (text.Trim().Length == 0)
            {
                Add(path, "error.minLength", 1);
                return null;
            }
            return text;
        }

        private int? RequiredInt(JsonElement obj, string name, string parent, int min)
        {
            var path = $"{parent}.{name}";
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                Add(path, "error.path.missing");
                return null;
            }
            // Like play-json's IntReads, any number with an integral int value (1.0, 1e0) is accepted.
            if (value.ValueKind != JsonValueKind.Number ||
                !value.TryGetDecimal(out var raw) ||
                raw != decimal.Truncate(raw) ||
                raw < int.MinValue || raw > int.MaxValue)
            {
                Add(path, "error.expected.int");
                return null;
            }
            var number = (int)raw;
            if (number < min)
            {
                Add(path, "error.min", min);
                return null;
            }
            return number;
        }

        private decimal? RequiredDecimal(JsonElement obj, string name, string parent, decimal min, decimal max)
        {
            var path = $"{parent}.{name}";
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                Add(path, "error.path.missing");
                return null;
            }
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number))
            {
                Add(path, "error.expected.jsnumber");
                return null;
            }
            if (number < min)
            {
                Add(path, "error.min", min);
                return null;
            }
            if (number > max)
            {
                Add(path, "error.max", max);
                return null;
            }
            return number;
        }

        private void Add(string path, string message, params object[] args)
        {
            if (!_errors.TryGetValue(path, out var list))
                _errors[path] = list = new List<JsErrorEntry>();
            list.Add(new JsErrorEntry(new[] { message }, args));
        }
    }
}
