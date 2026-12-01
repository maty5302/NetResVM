using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApiEVE.Models
{
    /// <summary>
    /// Deserializační model uzlu z endpointu EVE-NG <c>/api/labs/{lab}/nodes</c> včetně souřadnic na plátně.
    /// </summary>
    public class EveTopologyNodeModel
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("template")]
        public string? Template { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("image")]
        public string? Image { get; set; }

        [JsonPropertyName("icon")]
        public string? Icon { get; set; }

        [JsonPropertyName("status")]
        public int Status { get; set; }

        [JsonPropertyName("left")]
        public JsonElement Left { get; set; }

        [JsonPropertyName("top")]
        public JsonElement Top { get; set; }
    }

    /// <summary>
    /// Deserializační model sítě/cloudu z endpointu EVE-NG <c>/api/labs/{lab}/networks</c>.
    /// </summary>
    public class EveTopologyNetworkModel
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("icon")]
        public string? Icon { get; set; }

        [JsonPropertyName("visibility")]
        public JsonElement Visibility { get; set; }

        [JsonPropertyName("left")]
        public JsonElement Left { get; set; }

        [JsonPropertyName("top")]
        public JsonElement Top { get; set; }

        [JsonPropertyName("count")]
        public int Count { get; set; }
    }

    /// <summary>
    /// Deserializační model jednoho spoje z endpointu EVE-NG <c>/api/labs/{lab}/topology</c>.
    /// </summary>
    public class EveTopologyLinkModel
    {
        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("source")]
        public string? Source { get; set; }

        [JsonPropertyName("source_type")]
        public string? SourceType { get; set; }

        [JsonPropertyName("source_label")]
        public string? SourceLabel { get; set; }

        [JsonPropertyName("destination")]
        public string? Destination { get; set; }

        [JsonPropertyName("destination_type")]
        public string? DestinationType { get; set; }

        [JsonPropertyName("destination_label")]
        public string? DestinationLabel { get; set; }
    }
}
