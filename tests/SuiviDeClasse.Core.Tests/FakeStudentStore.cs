using System;
using System.Collections.Generic;
using System.Linq;
using SuiviDeClasse.Core.Models;
using SuiviDeClasse.Core.Persistence;

namespace SuiviDeClasse.Core.Tests
{
    internal sealed class FakeStudentStore : IStudentStore
    {
        private readonly Dictionary<string, Student> students = new Dictionary<string, Student>();

        public int CountTotal()
        {
            return students.Count;
        }

        public int CountInClass(string className)
        {
            return students.Values.Count(student => student.Cl == className);
        }

        public IReadOnlyList<Student> ListByClass(string className)
        {
            return students.Values.Where(student => student.Cl == className).ToList();
        }

        public Student Get(string id)
        {
            Student student;
            return students.TryGetValue(id, out student) ? student : null;
        }

        public void Insert(Student student)
        {
            students.Add(student.Id, student);
        }

        public void Replace(Student student)
        {
            students[student.Id] = student;
        }

        public void Delete(string id)
        {
            students.Remove(id);
        }

        public void RunInTransaction(Action work)
        {
            work();
        }
    }
}
