using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class MenuTests
    {
        [Test]
        public void TheStartButtonUsesTheRightTurkishEnding()
        {
            Assert.AreEqual("da", GameMenu.Locative("Bansko"));
            Assert.AreEqual("de", GameMenu.Locative("Zirve"));
            Assert.AreEqual("da", GameMenu.Locative("Kartal"));
            Assert.AreEqual("de", GameMenu.Locative("Köy"));
        }

        [Test]
        public void SettingsStayInsideTheirLimits()
        {
            float volume = GameSettings.Volume, sensitivity = GameSettings.Sensitivity;
            try
            {
                GameSettings.Volume = 3f;
                Assert.AreEqual(1f, GameSettings.Volume);
                GameSettings.Volume = -1f;
                Assert.AreEqual(0f, GameSettings.Volume);
                GameSettings.Sensitivity = 99f;
                Assert.AreEqual(GameSettings.MaxSensitivity, GameSettings.Sensitivity);
                GameSettings.Sensitivity = 0f;
                Assert.AreEqual(GameSettings.MinSensitivity, GameSettings.Sensitivity);
            }
            finally
            {
                GameSettings.Volume = volume;
                GameSettings.Sensitivity = sensitivity;
            }
        }

        [Test]
        public void TextFollowsTheChosenLanguage()
        {
            var language = GameSettings.Lang;
            try
            {
                GameSettings.Lang = GameSettings.Language.English;
                Assert.AreEqual("Paused", GameSettings.T("Duraklatıldı", "Paused"));
                GameSettings.Lang = GameSettings.Language.Turkish;
                Assert.AreEqual("Duraklatıldı", GameSettings.T("Duraklatıldı", "Paused"));
            }
            finally { GameSettings.Lang = language; }
        }
    
        [Test]
        public void AWalkingFootRollsFromHeelToToeWithoutJumps()
        {
            foreach (float run in new[] { 0f, 1f })
            {
                Assert.Greater(RiderPoser.FootRoll(0f, run, out _), 0f, "toes up at heel strike");
                float duty = Mathf.Lerp(0.6f, 0.34f, run);
                Assert.Less(RiderPoser.FootRoll(duty * 0.99f, run, out float lift), -20f, "heel up at push-off");
                Assert.Greater(lift, 0.04f, "the ankle rises with the heel");
                Assert.AreEqual(0f, RiderPoser.FootRoll(duty * 0.4f, run, out _), 0.01f, "flat at mid-stance");
                float last = RiderPoser.FootRoll(0f, run, out _);
                for (int k = 1; k <= 400; k++)
                {
                    float now = RiderPoser.FootRoll(k / 400f % 1f, run, out float l);
                    Assert.Less(Mathf.Abs(now - last), 3f, $"jump at u={k / 400f}");
                    Assert.GreaterOrEqual(l, 0f);
                    last = now;
                }
            }
        }
    }
}
