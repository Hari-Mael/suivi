using SuiviDeClasse.Core.Persistence;

namespace SuiviDeClasse.Core.Rules
{
    public sealed class StudentRules
    {
        public const int DefaultTotalMax = 100000;
        public const int DefaultClassMax = 60;
        public const int DefaultClassMin = 15;

        public StudentRules() : this(DefaultTotalMax, DefaultClassMax, DefaultClassMin)
        {
        }

        public StudentRules(int totalMax, int classMax, int classMin)
        {
            TotalMax = totalMax;
            ClassMax = classMax;
            ClassMin = classMin;
        }

        public int TotalMax { get; }
        public int ClassMax { get; }
        public int ClassMin { get; }

        public string AddBlockReason(IStudentStore store, string className)
        {
            if (store.CountTotal() >= TotalMax)
            {
                return "Limite atteinte : " + TotalMax + " élèves au maximum dans l’application.";
            }
            return ClassBlockReason(store, className);
        }

        public string ClassBlockReason(IStudentStore store, string className)
        {
            if (store.CountInClass(className) >= ClassMax)
            {
                return "La classe " + className + " est complète : " + ClassMax + " élèves au maximum.";
            }
            return null;
        }

        public bool IsBelowClassMinimum(IStudentStore store, string className)
        {
            return store.CountInClass(className) < ClassMin;
        }
    }
}
