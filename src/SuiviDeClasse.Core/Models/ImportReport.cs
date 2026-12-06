using Newtonsoft.Json;

namespace SuiviDeClasse.Core.Models
{
    public sealed class ImportReport
    {
        [JsonProperty("added")] public int Added { get; set; }
        [JsonProperty("updated")] public int Updated { get; set; }
        [JsonProperty("skipped")] public int Skipped { get; set; }
        [JsonProperty("refused")] public int Refused { get; set; }
    }
}
