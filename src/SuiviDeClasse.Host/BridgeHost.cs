using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SuiviDeClasse.Core.Documents;
using SuiviDeClasse.Core.Models;
using SuiviDeClasse.Core.Persistence;
using SuiviDeClasse.Core.Rules;
using SuiviDeClasse.Core.Services;
using SuiviDeClasse.Data;

namespace SuiviDeClasse.Host
{
    public sealed class BridgeHost
    {
        private readonly IStudentStore store;
        private readonly StudentRules rules;
        private readonly StudentService students;
        private readonly KeyValueStore keyValues;
        private readonly RecordStore records;
        private readonly FileStore files;
        private readonly Dictionary<string, Func<JArray, object>> routes;

        public BridgeHost(IStudentStore store, StudentRules rules, KeyValueStore keyValues, RecordStore records, FileStore files)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.keyValues = keyValues ?? throw new ArgumentNullException(nameof(keyValues));
            this.records = records ?? throw new ArgumentNullException(nameof(records));
            this.files = files ?? throw new ArgumentNullException(nameof(files));
            students = new StudentService(store, rules);

            routes = new Dictionary<string, Func<JArray, object>>
            {
                { "students.listByClass", args => students.ListByClass(Arg<string>(args, 0)) },
                { "students.add", args => students.Add(Arg<Student>(args, 0)) },
                { "students.update", args => students.Update(Arg<Student>(args, 0)) },
                { "students.move", args => students.Move(Arg<string>(args, 0), Arg<string>(args, 1)) },
                { "students.remove", args => { students.Remove(Arg<string>(args, 0)); return null; } },
                { "students.import", args => students.Import(
                    Arg<List<Dictionary<string, string>>>(args, 0),
                    Arg<string>(args, 1),
                    Arg<List<string>>(args, 2)) },
                { "records.apply", args => { records.Apply(Arg<List<RecordOp>>(args, 0)); return null; } },
                { "file.begin", args => { files.Begin(Arg<string>(args, 0), Arg<long>(args, 1)); return null; } },
                { "file.chunk", args => { files.Chunk(Arg<string>(args, 0), Arg<int>(args, 1), Arg<string>(args, 2)); return null; } },
                { "file.end", args => { files.End(Arg<string>(args, 0), Arg<long>(args, 1)); return null; } },
                { "file.abort", args => { files.Abort(Arg<string>(args, 0)); return null; } },
                { "file.delete", args => { files.Delete(Arg<string>(args, 0)); return null; } },
                { "file.export", args => ExportFile(Arg<string>(args, 0), Arg<string>(args, 1)) },
                { "file.open", args => { OpenFile(Arg<string>(args, 0), Arg<string>(args, 1)); return null; } },
                { "store.set", args => { keyValues.Set(Arg<string>(args, 0), Arg<string>(args, 1)); return null; } },
                { "store.delete", args => { keyValues.Delete(Arg<string>(args, 0)); return null; } },
                { "limits.status", args => LimitStatus(Arg<string>(args, 0)) },
                { "documents.manualLabels", args => TemplateRenderer.ManualLabels(Arg<string>(args, 0)) },
                { "documents.fill", args => TemplateRenderer.Fill(
                    Arg<string>(args, 0),
                    Arg<Dictionary<string, string>>(args, 1),
                    Arg<Dictionary<string, string>>(args, 2)) }
            };
        }

        public string Handle(string requestJson)
        {
            JToken requestId = null;
            try
            {
                JObject request = JObject.Parse(requestJson);
                requestId = request["id"];
                string method = request.Value<string>("method") ?? string.Empty;
                JArray args = request["args"] as JArray ?? new JArray();

                Func<JArray, object> route;
                if (!routes.TryGetValue(method, out route))
                {
                    throw new InvalidOperationException("Méthode inconnue : " + method);
                }

                object result = route(args);
                return JsonConvert.SerializeObject(new { id = requestId, ok = true, result = result });
            }
            catch (Exception error)
            {
                return JsonConvert.SerializeObject(new { id = requestId, ok = false, error = error.Message });
            }
        }

        private object LimitStatus(string className)
        {
            return new
            {
                total = store.CountTotal(),
                totalMax = rules.TotalMax,
                inClass = store.CountInClass(className),
                classMax = rules.ClassMax,
                classMin = rules.ClassMin,
                belowMinimum = rules.IsBelowClassMinimum(store, className)
            };
        }

        private object ExportFile(string id, string name)
        {
            string source = files.FinalFilePath(id);
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            Directory.CreateDirectory(folder);
            string target = UniqueTarget(folder, SafeName(name));
            File.Copy(source, target);
            return new { path = target };
        }

        private void OpenFile(string id, string name)
        {
            string source = files.FinalFilePath(id);
            string folder = Path.Combine(Path.GetTempPath(), "SuiviDeClasse");
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, SafeName(name));
            File.Copy(source, target, true);
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }

        private static string SafeName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = (name ?? string.Empty).Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray();
            string result = new string(chars).Trim();
            return result.Length == 0 ? "fichier" : result;
        }

        private static string UniqueTarget(string folder, string name)
        {
            string candidate = Path.Combine(folder, name);
            string stem = Path.GetFileNameWithoutExtension(name);
            string extension = Path.GetExtension(name);
            int counter = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(folder, stem + " (" + counter + ")" + extension);
                counter++;
            }
            return candidate;
        }

        private static T Arg<T>(JArray args, int index)
        {
            if (args.Count <= index)
            {
                throw new ArgumentException("Argument manquant : " + index);
            }
            return args[index].ToObject<T>();
        }
    }
}
