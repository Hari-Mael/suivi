using System;
using System.Collections.Generic;
using System.Linq;
using SuiviDeClasse.Core.Models;
using SuiviDeClasse.Core.Persistence;
using SuiviDeClasse.Core.Rules;

namespace SuiviDeClasse.Core.Services
{
    public sealed class StudentService
    {
        private readonly IStudentStore store;
        private readonly StudentRules rules;

        public StudentService(IStudentStore store, StudentRules rules)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public IReadOnlyList<Student> ListByClass(string className)
        {
            return store.ListByClass(className)
                .OrderBy(student => student.Nom + student.Pre, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public OperationResult Add(Student candidate)
        {
            if (candidate == null)
            {
                throw new ArgumentNullException(nameof(candidate));
            }
            if (string.IsNullOrEmpty(candidate.Id))
            {
                candidate.Id = "s" + Guid.NewGuid().ToString("N");
            }
            if (string.IsNullOrEmpty(candidate.Sx))
            {
                candidate.Sx = "M";
            }

            string reason = rules.AddBlockReason(store, candidate.Cl);
            if (reason != null)
            {
                return OperationResult.Failure(reason);
            }
            store.Insert(candidate);
            return OperationResult.Success(candidate.Id);
        }

        public OperationResult Move(string id, string targetClass)
        {
            Student student = store.Get(id);
            if (student == null)
            {
                return OperationResult.Failure("Élève introuvable.");
            }
            if (student.Cl == targetClass)
            {
                return OperationResult.Success(id);
            }

            string reason = rules.ClassBlockReason(store, targetClass);
            if (reason != null)
            {
                return OperationResult.Failure(reason);
            }
            student.Cl = targetClass;
            store.Replace(student);
            return OperationResult.Success(id);
        }

        public OperationResult Update(Student changed)
        {
            if (changed == null)
            {
                throw new ArgumentNullException(nameof(changed));
            }
            Student existing = store.Get(changed.Id);
            if (existing == null)
            {
                return OperationResult.Failure("Élève introuvable.");
            }
            if (existing.Cl != changed.Cl)
            {
                string reason = rules.ClassBlockReason(store, changed.Cl);
                if (reason != null)
                {
                    return OperationResult.Failure(reason);
                }
            }
            store.Replace(changed);
            return OperationResult.Success(changed.Id);
        }

        public void Remove(string id)
        {
            store.Delete(id);
        }

        public ImportReport Import(IEnumerable<IDictionary<string, string>> rows, string fallbackClass, IEnumerable<string> knownClasses)
        {
            if (rows == null)
            {
                throw new ArgumentNullException(nameof(rows));
            }
            var report = new ImportReport();
            List<string> classes = knownClasses == null ? new List<string>() : knownClasses.ToList();
            List<IDictionary<string, string>> rowList = rows.ToList();

            store.RunInTransaction(() =>
            {
                foreach (IDictionary<string, string> row in rowList)
                {
                    string lastName = TextOf(row, "nom");
                    string firstName = TextOf(row, "prenom");
                    if (lastName.Length == 0 || firstName.Length == 0)
                    {
                        report.Skipped++;
                        continue;
                    }

                    string className = ResolveClass(TextOf(row, "classe"), classes, fallbackClass);
                    Student existing = FindByName(className, lastName, firstName);
                    if (existing != null)
                    {
                        ApplyImportedFields(existing, row);
                        store.Replace(existing);
                        report.Updated++;
                        continue;
                    }

                    var candidate = new Student { Nom = lastName, Pre = firstName, Cl = className };
                    ApplyImportedFields(candidate, row);
                    if (Add(candidate).Ok)
                    {
                        report.Added++;
                    }
                    else
                    {
                        report.Refused++;
                    }
                }
            });

            return report;
        }

        private Student FindByName(string className, string lastName, string firstName)
        {
            return store.ListByClass(className).FirstOrDefault(student =>
                string.Equals(student.Nom, lastName, StringComparison.CurrentCultureIgnoreCase) &&
                string.Equals(student.Pre, firstName, StringComparison.CurrentCultureIgnoreCase));
        }

        private static void ApplyImportedFields(Student student, IDictionary<string, string> row)
        {
            SetIfPresent(row, "naissance", value => student.Nai = value);
            SetIfPresent(row, "tuteur", value => student.Tut = value);
            SetIfPresent(row, "telephone", value => student.Tel = value);
            SetIfPresent(row, "lieudenaissance", value => student.Ln = value);
            SetIfPresent(row, "adresse", value => student.Ad = value);
            SetIfPresent(row, "nomdupere", value => student.Pn = value);
            SetIfPresent(row, "professiondupere", value => student.Pp = value);
            SetIfPresent(row, "contactdupere", value => student.Pc = value);
            SetIfPresent(row, "nomdelamere", value => student.Mn = value);
            SetIfPresent(row, "professiondelamere", value => student.Mp = value);
            SetIfPresent(row, "contactdelamere", value => student.Mc = value);

            string sex = TextOf(row, "sexe");
            if (sex.Length > 0)
            {
                student.Sx = sex.StartsWith("f", StringComparison.OrdinalIgnoreCase) ? "F" : "M";
            }
        }

        private static void SetIfPresent(IDictionary<string, string> row, string key, Action<string> assign)
        {
            string value = TextOf(row, key);
            if (value.Length > 0)
            {
                assign(value);
            }
        }

        private static string TextOf(IDictionary<string, string> row, string key)
        {
            string value;
            return row.TryGetValue(key, out value) ? (value ?? string.Empty).Trim() : string.Empty;
        }

        private static string ResolveClass(string rawClass, IEnumerable<string> knownClasses, string fallbackClass)
        {
            foreach (string name in knownClasses)
            {
                if (string.Equals(name.Trim(), rawClass, StringComparison.CurrentCultureIgnoreCase))
                {
                    return name;
                }
            }
            return fallbackClass;
        }
    }
}
