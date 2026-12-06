using Newtonsoft.Json;

namespace SuiviDeClasse.Core.Models
{
    public sealed class OperationResult
    {
        private OperationResult(bool ok, string id, string error)
        {
            Ok = ok;
            Id = id;
            Error = error;
        }

        [JsonProperty("ok")] public bool Ok { get; }
        [JsonProperty("id")] public string Id { get; }
        [JsonProperty("error")] public string Error { get; }

        public static OperationResult Success(string id)
        {
            return new OperationResult(true, id, null);
        }

        public static OperationResult Failure(string error)
        {
            return new OperationResult(false, null, error);
        }
    }
}
