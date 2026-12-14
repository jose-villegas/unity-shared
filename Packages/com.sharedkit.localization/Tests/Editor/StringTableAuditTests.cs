using System.Linq;
using NUnit.Framework;

namespace Shared.Localization.Tests
{
    [TestFixture]
    public class StringTableAuditTests
    {
        private const string English = "menu.play = PLAY\n" +
                                       "result.points.one = {count} POINT\n" +
                                       "result.points.other = {count} POINTS\n" +
                                       "result.best = BEST {points} AT {level}";

        [Test]
        public void SoundTables_HaveNoProblems()
        {
            var set = LanguageSet.Parse(new[]
            {
                TestTables.Table("en", "English", "one", English),
                TestTables.Table("es", "Español", "one", "menu.play = JUGAR\nresult.points.one = {count} PUNTO\n" +
                                                         "result.points.other = {count} PUNTOS\n" +
                                                         "result.best = {level}: {points}"),
                TestTables.Table("es-419", "Español (Latinoamérica)", "one", "menu.play = JUGÁ", "@inherits = es\n"),
                TestTables.Table("ja", "日本語", "none", "menu.play = プレイ\nresult.points = {count}点\n" +
                                                       "result.best = {level} {points}")
            });

            CollectionAssert.IsEmpty(StringTableAudit.Problems(set));
        }

        [Test]
        public void EachKindOfMistake_IsAProblem_NamingItsTableAndKey()
        {
            var set = LanguageSet.Parse(new[]
            {
                TestTables.Table("en", "English", "one", English),
                TestTables.Table("fr", "Français", "zero-one", "menu.play = JOUER\nmenu.play = JOUER\nno key here\n" +
                                                             "result.points.one = {count} POINT\n" +
                                                             "result.best = MEILLEUR {points} AU {niveau}\n" +
                                                             "menu.extra = EN PLUS"),
                TestTables.Table("ru", "Русский", "east-slavic", "menu.play = ИГРАТЬ\nresult.points = {count}\n" +
                                                               "result.points.one = {count} ОЧКО\n" +
                                                               "result.best = {points} {level}", "@inherits = xx\n")
            });

            var problems = StringTableAudit.Problems(set);

            string[] expected =
            {
                "fr: 'menu.play' is given twice",
                "fr: line 7 has no key",
                "fr: 'result.points' has no other form",
                "fr: 'menu.extra' is not in the source",
                "fr: 'result.best' fills {niveau, points}",
                "ru: inherits from xx, which no table is",
                "ru: 'result.points' is given both plain and counted",
                "ru: 'result.points' has no few form",
                "ru: 'result.points' has no many form"
            };
            foreach (var problem in expected)
            {
                Assert.IsTrue(problems.Any(p => p.StartsWith(problem)), $"expected \"{problem}\" among:\n" +
                                                                        string.Join("\n", problems));
            }

            Assert.AreEqual(expected.Length, problems.Count, string.Join("\n", problems));
        }

        [Test]
        public void AKeyMissingFromATable_AndItsParent_IsAProblem()
        {
            var set = LanguageSet.Parse(new[]
            {
                TestTables.Table("en", "English", "one", "a = A\nb = B"),
                TestTables.Table("es", "Español", "one", "a = A"),
                TestTables.Table("es-419", "Español (Latinoamérica)", "one", "", "@inherits = es\n")
            });

            CollectionAssert.AreEquivalent(new[] { "es: 'b' is missing", "es-419: 'b' is missing" },
                StringTableAudit.Problems(set));
        }

        [Test]
        public void Placeholders_GathersEveryFormsNames()
        {
            var table = StringTable.Parse("k.one = {count} {a}\nk.other = {count} {b:N0}\nkey = {c}");

            CollectionAssert.AreEquivalent(new[] { "count", "a", "b" }, StringTableAudit.Placeholders(table, "k"));
        }
    }
}
