using System.Collections.Generic;
using System.Text.RegularExpressions;
using Shared.Localization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shared.Localization.Tests
{
    [TestFixture]
    public class LocalizerTests
    {
        private const string English = "menu.play = play\n" +
                                       "menu.settings = settings\n" +
                                       "result.level = Level {level}\n" +
                                       "result.points.one = {count:N0} point\n" +
                                       "result.points.other = {count:N0} points\n" +
                                       "result.best = best: level {level}, {points:N0} points\n" +
                                       "only.english = English only";

        private const string Spanish = "menu.play = jugar\n" +
                                       "menu.settings = ajustes\n" +
                                       "result.level = Nivel {level}\n" +
                                       "result.points.one = {count:N0} punto\n" +
                                       "result.points.other = {count:N0} puntos\n" +
                                       "result.best = récord: {points:N0} puntos, nivel {level}\n" +
                                       "result.broken.other = x{count} rotos";

        private const string Chinese = "menu.play = 开始\n" +
                                       "result.level = 第{level}关\n" +
                                       "result.points = {count:N0}分";

        private const string LatinAmerican = "menu.settings = configuración";

        private const string Russian = "result.points.one = {count} очко\n" +
                                       "result.points.few = {count} очка\n" +
                                       "result.points.many = {count} очков\n" +
                                       "result.points.other = {count} очка";

        private const string Polish = "result.points.one = {count} punkt\n" +
                                      "result.points.few = {count} punkty\n" +
                                      "result.points.many = {count} punktów\n" +
                                      "result.points.other = {count} punktu";

        private const string Portuguese = "result.points.one = {count} ponto\n" +
                                          "result.points.other = {count} pontos";

        private Localizer localizer;

        [SetUp]
        public void SetUp()
        {
            localizer = TestTables.FromTables(
                TestTables.Table("en", "English", "one", English),
                TestTables.Table("es", "Español", "one", Spanish),
                TestTables.Table("es-419", "Español (Latinoamérica)", "one", LatinAmerican, "@inherits = es\n"),
                TestTables.Table("zh-Hans", "简体中文", "none", Chinese),
                TestTables.Table("ru", "Русский", "east-slavic", Russian),
                TestTables.Table("pl", "Polski", "polish", Polish),
                TestTables.Table("pt-BR", "Português (Brasil)", "zero-one", Portuguese),
                TestTables.Table("pt-PT", "Português (Portugal)", "one", Portuguese));
        }

        [TearDown]
        public void TearDown()
        {
            localizer.Dispose();
        }

        [Test]
        public void TheFirstTable_IsTheSourceAndTheStartingLanguage()
        {
            Assert.AreEqual("en", localizer.Language.Code);
            Assert.AreEqual(8, localizer.Languages.Count);
        }

        [Test]
        public void Get_ReadsTheCurrentLanguagesTable()
        {
            Assert.AreEqual("play", localizer.Get("menu.play"));

            localizer.UseCode("es");
            Assert.AreEqual("jugar", localizer.Get("menu.play"));

            localizer.UseCode("zh-Hans");
            Assert.AreEqual("开始", localizer.Get("menu.play"));
        }

        [Test]
        public void Get_AnInheritingTable_ReadsItsOwnKeysThenItsParents_WithNoWarning()
        {
            localizer.UseCode("es-419");

            Assert.AreEqual("configuración", localizer.Get("menu.settings"));
            Assert.AreEqual("jugar", localizer.Get("menu.play"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Get_AKeyOnlyTheSourceHas_FallsBackToItAndWarnsOnce()
        {
            localizer.UseCode("es");
            LogAssert.Expect(LogType.Warning, new Regex("'only.english' has no es text"));

            Assert.AreEqual("English only", localizer.Get("only.english"));
            Assert.AreEqual("English only", localizer.Get("only.english"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Get_AKeyNoTableHas_WritesTheKeyAndLogsAnErrorOnce()
        {
            LogAssert.Expect(LogType.Error, new Regex("'no.such.key' is in no string table"));

            Assert.AreEqual("no.such.key", localizer.Get("no.such.key"));
            Assert.AreEqual("no.such.key", localizer.Get("no.such.key"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void TryGet_AMissingKey_IsFalseAndLogsNothing()
        {
            Assert.IsFalse(localizer.TryGet("no.such.key", out _));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Format_FillsPlaceholdersByName_WhereverTheTranslationPutsThem()
        {
            localizer.UseCode("es");

            Assert.AreEqual("Nivel 4", localizer.Format("result.level", "level", 4));
            Assert.AreEqual("récord: 1.200 puntos, nivel 7", localizer.Format("result.best",
                "level", 7, "points", 1200));
        }

        [Test]
        public void Format_WritesNumbersInTheLanguagesCulture()
        {
            Assert.AreEqual("best: level 7, 1,200 points", localizer.Format("result.best",
                "level", 7, "points", 1200));
        }

        [TestCase(1, "1 point")]
        [TestCase(0, "0 points")]
        [TestCase(2, "2 points")]
        public void Plural_English_TakesOneForExactlyOne(long count, string expected)
        {
            Assert.AreEqual(expected, localizer.Plural("result.points", count));
        }

        [TestCase(1)]
        [TestCase(3)]
        public void Plural_Chinese_ReadsItsOneTextForEveryCount(long count)
        {
            localizer.UseCode("zh-Hans");

            Assert.AreEqual(count + "分", localizer.Plural("result.points", count));
        }

        [TestCase(1, "1 очко")]
        [TestCase(21, "21 очко")]
        [TestCase(3, "3 очка")]
        [TestCase(24, "24 очка")]
        [TestCase(5, "5 очков")]
        [TestCase(11, "11 очков")]
        [TestCase(12, "12 очков")]
        [TestCase(0, "0 очков")]
        public void Plural_Russian_TakesOneFewOrMany(long count, string expected)
        {
            localizer.UseCode("ru");

            Assert.AreEqual(expected, localizer.Plural("result.points", count));
        }

        [TestCase(1, "1 punkt")]
        [TestCase(2, "2 punkty")]
        [TestCase(22, "22 punkty")]
        [TestCase(5, "5 punktów")]
        [TestCase(12, "12 punktów")]
        [TestCase(21, "21 punktów")]
        public void Plural_Polish_TakesOneFewOrMany(long count, string expected)
        {
            localizer.UseCode("pl");

            Assert.AreEqual(expected, localizer.Plural("result.points", count));
        }

        [TestCase("pt-BR", 0, "0 ponto")]
        [TestCase("pt-PT", 0, "0 pontos")]
        [TestCase("pt-BR", 1, "1 ponto")]
        [TestCase("pt-PT", 1, "1 ponto")]
        public void Plural_BrazilReadsZeroAsOne_PortugalDoesNot(string code, long count, string expected)
        {
            localizer.UseCode(code);

            Assert.AreEqual(expected, localizer.Plural("result.points", count));
        }

        [Test]
        public void Plural_ATableWithOnlyTheOtherForm_UsesItForOne()
        {
            localizer.UseCode("es");

            Assert.AreEqual("x1 rotos", localizer.Plural("result.broken", 1));
        }

        [Test]
        public void Use_TellsTheListenersOfANewLanguage_NotOfTheSameOne()
        {
            var seen = new List<string>();
            localizer.LanguageChanged += language => seen.Add(language.Code);

            localizer.UseCode("zh-Hans");
            localizer.UseCode("zh-Hans");
            localizer.Use(null);

            CollectionAssert.AreEqual(new[] { "zh-Hans", "en" }, seen);
        }

        [Test]
        public void Format_FillsThreeNames()
        {
            localizer.UseCode("es");

            Assert.AreEqual("Nivel 3", localizer.Format("result.level", "points", 1, "level", 3, "other", 2));
        }
    }
}
