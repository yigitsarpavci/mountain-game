using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>English is the default language; Turkish stays selectable; baked signs follow the choice.</summary>
    public class LanguageTests
    {
        const string LanguageKey = "settings.language", MigratedKey = "settings.langEnglishDefault";
        GameSettings.Language before;

        [SetUp]
        public void SetUp() => before = GameSettings.Lang;

        [TearDown]
        public void TearDown()
        {
            GameSettings.Lang = before;
            GameSettings.SaveNow();
        }

        [Test]
        public void EveryRunLiftAndCliffNameHasAnEnglishForm([Values(MapId.Zirve)] MapId id)
        {
            var before = MountainShape.Map.Id;
            try
            {
                MountainShape.Use(id);
                var names = new System.Collections.Generic.List<string>();
                foreach (var p in MountainShape.Pistes) names.Add(p.Name);
                foreach (var l in MountainShape.Lifts) names.Add(l.Name);
                foreach (var c in Cliffs.For(id)) names.Add(c.Name);
                foreach (var n in names)
                    foreach (var word in new[] { "ğ", "ş", "ı", "İ", "ç", "ö", "ü", "Gondolu", "Yolu", "Kuzgun", "Duvar", "Uzun", "Dere ", "Balkonu", "Kaya " })
                        StringAssert.DoesNotContain(word, SignTranslations.English(n), n);
            }
            finally { MountainShape.Use(before); }
        }

        [Test]
        public void CachedTextGoesStaleWhenTheLanguageChanges()
        {
            var keep = GameSettings.Lang;
            try
            {
                GameSettings.Lang = GameSettings.Language.English;
                var text = new CachedText<int>();
                Assert.IsTrue(text.Stale(5)); text.Text = "five";
                Assert.IsFalse(text.Stale(5));
                GameSettings.Lang = GameSettings.Language.Turkish;
                Assert.IsTrue(text.Stale(5));
            }
            finally { GameSettings.Lang = keep; }
        }

        [Test]
        public void OldTurkishSaveMovesToEnglishOnce()
        {
            // A player who saved Turkish before the default changed (no migration flag yet).
            PlayerPrefs.SetInt(LanguageKey, (int)GameSettings.Language.Turkish);
            PlayerPrefs.DeleteKey(MigratedKey);
            GameSettings.ReloadForTests();
            Assert.AreEqual(GameSettings.Language.English, GameSettings.Lang, "migrated to English");

            // Their later choice sticks.
            GameSettings.Lang = GameSettings.Language.Turkish;
            GameSettings.ReloadForTests();
            Assert.AreEqual(GameSettings.Language.Turkish, GameSettings.Lang, "Turkish stays selectable");
        }

        [Test]
        public void NewPlayerStartsInEnglish()
        {
            PlayerPrefs.DeleteKey(LanguageKey);
            PlayerPrefs.DeleteKey(MigratedKey);
            GameSettings.ReloadForTests();
            Assert.AreEqual(GameSettings.Language.English, GameSettings.Lang);
            Assert.AreEqual("Hello", GameSettings.T("Merhaba", "Hello"));
        }

        [Test]
        public void TFollowsTheChosenLanguage()
        {
            GameSettings.Lang = GameSettings.Language.English;
            Assert.AreEqual("Open", GameSettings.T("Açık", "Open"));
            GameSettings.Lang = GameSettings.Language.Turkish;
            Assert.AreEqual("Açık", GameSettings.T("Açık", "Open"));
        }

        [Test]
        public void SignWordsTranslateAndProperNamesStay()
        {
            Assert.AreEqual("LOST & FOUND", SignTranslations.English("KAYIP EŞYA OFİSİ"));
            Assert.AreEqual("BANSKO MARKET", SignTranslations.English("BANSKO ÇARŞI"));
            Assert.AreEqual("OFF-PISTE · AVALANCHE DANGER", SignTranslations.English("PİST DIŞI · ÇIĞ TEHLİKESİ"));
            Assert.AreEqual("Chalin Valog\n150 m left", SignTranslations.English("Chalin Valog\n150 m kaldı"));
            Assert.AreEqual("Blue • Easy", SignTranslations.English("Mavi • Kolay"));
            Assert.AreEqual("Shiligarnik", SignTranslations.English("Shiligarnik"));
            Assert.AreEqual("Akdoruk", SignTranslations.English("Akdoruk"));
            Assert.AreEqual("CLUB FLAMINGO", SignTranslations.English("CLUB FLAMİNGO"), "dotted capital");
        }

        [Test]
        public void ControlHintsFollowTheLanguage()
        {
            GameSettings.Lang = GameSettings.Language.English;
            StringAssert.Contains("Space", ControlHints.SittingPrompt(false, false));
            Assert.AreEqual("CONTROLS", GameSettings.T("KONTROLLER", "CONTROLS"));
            GameSettings.Lang = GameSettings.Language.Turkish;
            StringAssert.Contains("Boşluk", ControlHints.SittingPrompt(false, false));
        }

        [Test]
        public void LocalizedSignSwitches()
        {
            GameSettings.Lang = GameSettings.Language.English;
            var go = new GameObject("sign", typeof(TextMesh));
            try
            {
                var sign = go.AddComponent<LocalizedSign>();
                sign.Set("KAYIP EŞYA OFİSİ", "LOST & FOUND");
                Assert.AreEqual("LOST & FOUND", go.GetComponent<TextMesh>().text);
                GameSettings.Lang = GameSettings.Language.Turkish;
                Assert.AreEqual("KAYIP EŞYA OFİSİ", go.GetComponent<TextMesh>().text, "changed event refreshed it");
                GameSettings.Lang = GameSettings.Language.English;
                Assert.AreEqual("LOST & FOUND", go.GetComponent<TextMesh>().text);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
