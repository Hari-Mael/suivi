using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SuiviDeClasse.Core.Models;
using SuiviDeClasse.Core.Rules;
using SuiviDeClasse.Core.Services;

namespace SuiviDeClasse.Core.Tests
{
    [TestClass]
    public sealed class StudentServiceTests
    {
        [TestMethod]
        public void RefusesSixtyFirstStudentInClass()
        {
            var store = new FakeStudentStore();
            var service = new StudentService(store, new StudentRules());
            AddStudents(service, "Test pleine", 60);

            OperationResult result = service.Add(new Student { Nom = "X", Pre = "Y", Cl = "Test pleine" });

            Assert.IsFalse(result.Ok);
            Assert.AreEqual(60, store.CountInClass("Test pleine"));
        }

        [TestMethod]
        public void RefusesMoveIntoFullClassAndKeepsStudentInPlace()
        {
            var store = new FakeStudentStore();
            var service = new StudentService(store, new StudentRules());
            AddStudents(service, "Test pleine", 60);
            OperationResult created = service.Add(new Student { Nom = "Deplace", Pre = "Libre", Cl = "Test libre" });

            OperationResult moved = service.Move(created.Id, "Test pleine");

            Assert.IsFalse(moved.Ok);
            Assert.AreEqual("Test libre", store.Get(created.Id).Cl);
        }

        [TestMethod]
        public void ReportsBelowMinimumUntilFifteenStudents()
        {
            var store = new FakeStudentStore();
            var rules = new StudentRules();
            var service = new StudentService(store, rules);
            AddStudents(service, "Test petite", 14);
            Assert.IsTrue(rules.IsBelowClassMinimum(store, "Test petite"));

            Assert.IsTrue(service.Add(new Student { Nom = "Quinze", Pre = "Eleve", Cl = "Test petite" }).Ok);
            Assert.IsFalse(rules.IsBelowClassMinimum(store, "Test petite"));
        }

        [TestMethod]
        public void RefusesWhenTotalLimitReached()
        {
            var store = new FakeStudentStore();
            var service = new StudentService(store, new StudentRules(2, 60, 15));
            AddStudents(service, "A", 1);
            AddStudents(service, "B", 1);

            OperationResult result = service.Add(new Student { Nom = "Total", Pre = "Plein", Cl = "C" });

            Assert.IsFalse(result.Ok);
            Assert.AreEqual(2, store.CountTotal());
        }

        [TestMethod]
        public void ImportCountsAddedUpdatedAndSkippedRows()
        {
            var store = new FakeStudentStore();
            var service = new StudentService(store, new StudentRules());
            var rows = new List<IDictionary<string, string>>
            {
                new Dictionary<string, string> { { "nom", "Imp" }, { "prenom", "Un" }, { "classe", "Import A" }, { "sexe", "F" }, { "tuteur", "Parent" } },
                new Dictionary<string, string> { { "nom", "" }, { "prenom", "Vide" }, { "classe", "Import A" } },
                new Dictionary<string, string> { { "nom", "Imp" }, { "prenom", "Un" }, { "classe", "Import A" }, { "tuteur", "Mis a jour" } }
            };

            ImportReport report = service.Import(rows, "Import A", new[] { "Import A" });

            Assert.AreEqual(1, report.Added);
            Assert.AreEqual(1, report.Skipped);
            Assert.AreEqual(1, report.Updated);
            Assert.AreEqual("Mis a jour", service.ListByClass("Import A")[0].Tut);
        }

        private static void AddStudents(StudentService service, string className, int count)
        {
            for (int index = 0; index < count; index++)
            {
                OperationResult result = service.Add(new Student
                {
                    Nom = "Nom" + index,
                    Pre = "Pre" + index,
                    Cl = className
                });
                Assert.IsTrue(result.Ok, "Ajout refusé dans " + className + " à l'index " + index);
            }
        }
    }
}
