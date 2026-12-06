using System;
using System.Collections.Generic;
using SuiviDeClasse.Core.Models;

namespace SuiviDeClasse.Core.Persistence
{
    public interface IStudentStore
    {
        int CountTotal();
        int CountInClass(string className);
        IReadOnlyList<Student> ListByClass(string className);
        Student Get(string id);
        void Insert(Student student);
        void Replace(Student student);
        void Delete(string id);
        void RunInTransaction(Action work);
    }
}
