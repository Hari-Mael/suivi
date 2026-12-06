using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SuiviDeClasse.Core.Documents;

namespace SuiviDeClasse.Core.Tests
{
    [TestClass]
    public sealed class TemplateRendererTests
    {
        [TestMethod]
        public void ListsManualLabelsOnce()
        {
            string html = "<h2>{{classe}}</h2><p>{{?Date de délivrance}}</p><p>{{?Date de délivrance}}</p>";

            IReadOnlyList<string> labels = TemplateRenderer.ManualLabels(html);

            CollectionAssert.AreEqual(new[] { "Date de délivrance" }, labels.ToList());
        }

        [TestMethod]
        public void FillsContextAndEscapesManualValues()
        {
            string html = "<h2>{{classe}}</h2><p>{{?Date de délivrance}}</p>";

            string result = TemplateRenderer.Fill(
                html,
                new Dictionary<string, string> { { "classe", "5ème 1" } },
                new Dictionary<string, string> { { "Date de délivrance", "<12/03>" } });

            Assert.AreEqual("<h2>5ème 1</h2><p>&lt;12/03&gt;</p>", result);
        }

        [TestMethod]
        public void MatchesKeysIgnoringAccentsSpacesAndCase()
        {
            string result = TemplateRenderer.Fill(
                "{{Nom du père}}",
                new Dictionary<string, string> { { "nomdupere", "Rakoto" } },
                null);

            Assert.AreEqual("Rakoto", result);
        }

        [TestMethod]
        public void EscapesContextValues()
        {
            string result = TemplateRenderer.Fill(
                "{{nom}}",
                new Dictionary<string, string> { { "nom", "A&B<script>" } },
                null);

            Assert.AreEqual("A&amp;B&lt;script&gt;", result);
        }
    }
}
