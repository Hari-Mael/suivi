using Newtonsoft.Json;

namespace SuiviDeClasse.Core.Models
{
    public sealed class Student
    {
        [JsonProperty("id")] public string Id { get; set; } = string.Empty;
        [JsonProperty("nom")] public string Nom { get; set; } = string.Empty;
        [JsonProperty("pre")] public string Pre { get; set; } = string.Empty;
        [JsonProperty("sx")] public string Sx { get; set; } = "M";
        [JsonProperty("nai")] public string Nai { get; set; } = string.Empty;
        [JsonProperty("cl")] public string Cl { get; set; } = string.Empty;
        [JsonProperty("num")] public string Num { get; set; } = string.Empty;
        [JsonProperty("tut")] public string Tut { get; set; } = string.Empty;
        [JsonProperty("tel")] public string Tel { get; set; } = string.Empty;
        [JsonProperty("ln")] public string Ln { get; set; } = string.Empty;
        [JsonProperty("ad")] public string Ad { get; set; } = string.Empty;
        [JsonProperty("pn")] public string Pn { get; set; } = string.Empty;
        [JsonProperty("pp")] public string Pp { get; set; } = string.Empty;
        [JsonProperty("pc")] public string Pc { get; set; } = string.Empty;
        [JsonProperty("mn")] public string Mn { get; set; } = string.Empty;
        [JsonProperty("mp")] public string Mp { get; set; } = string.Empty;
        [JsonProperty("mc")] public string Mc { get; set; } = string.Empty;
        [JsonProperty("ph")] public string Ph { get; set; } = string.Empty;
    }
}
