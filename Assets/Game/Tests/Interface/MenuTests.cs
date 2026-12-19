using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class MenuTests
    {
        [Test]
        public void TheStartButtonUsesTheRightTurkishEnding()
        {
            Assert.AreEqual("da", GameMenu.Locative("Akdoruk"));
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
        public void SettingsGroupsHaveFourLocalizedTabs()
        {
            Assert.AreEqual(4, GameSettings.SettingsGroups.Length);
            var language = GameSettings.Lang;
            try
            {
                GameSettings.Lang = GameSettings.Language.Turkish;
                Assert.AreEqual("Görüntü", GameSettings.GroupName(GameSettings.SettingsGroup.Display));
                Assert.AreEqual("Ses", GameSettings.GroupName(GameSettings.SettingsGroup.Audio));
                Assert.AreEqual("Kontroller", GameSettings.GroupName(GameSettings.SettingsGroup.Controls));
                Assert.AreEqual("Oyun", GameSettings.GroupName(GameSettings.SettingsGroup.Gameplay));

                GameSettings.Lang = GameSettings.Language.English;
                Assert.AreEqual("Display", GameSettings.GroupName(GameSettings.SettingsGroup.Display));
                Assert.AreEqual("Audio", GameSettings.GroupName(GameSettings.SettingsGroup.Audio));
                Assert.AreEqual("Controls", GameSettings.GroupName(GameSettings.SettingsGroup.Controls));
                Assert.AreEqual("Gameplay", GameSettings.GroupName(GameSettings.SettingsGroup.Gameplay));
            }
            finally { GameSettings.Lang = language; }
        }

        [Test]
        public void MenuEasingIsMonotonicAndClamped()
        {
            Assert.AreEqual(0f, MenuEase.OutCubic(-0.5f), 1e-5f);
            Assert.AreEqual(0f, MenuEase.OutCubic(0f), 1e-5f);
            Assert.AreEqual(1f, MenuEase.OutCubic(1f), 1e-5f);
            Assert.AreEqual(1f, MenuEase.OutCubic(2f), 1e-5f);
            float prev = 0f;
            for (int i = 1; i <= 20; i++)
            {
                float now = MenuEase.OutCubic(i / 20f);
                Assert.GreaterOrEqual(now, prev);
                prev = now;
            }
            Assert.Greater(MenuEase.OutCubic(0.5f), 0.5f, "ease-out should accelerate early");
            Assert.That(MenuEase.SmoothFactor(15f, 0.016f), Is.InRange(0f, 1f));
        }

        [Test]
        public void AccessibilitySettingsScaleAndPersistCleanly()
        {
            var prevScale = GameSettings.TextSize;
            var prevCb = GameSettings.ColorBlind;
            bool prevReduce = GameSettings.ReduceMotion;
            bool prevSub = GameSettings.Subtitles;
            bool prevAudio = GameSettings.UiAudio;
            bool prevFade = GameSettings.AutoFadeHud;
            try
            {
                GameSettings.TextSize = GameSettings.TextScaleOption.Normal;
                Assert.AreEqual(1f, GameSettings.TextScaleFactor, 1e-4f);
                GameSettings.TextSize = GameSettings.TextScaleOption.Large;
                Assert.Greater(GameSettings.TextScaleFactor, 1.05f);
                GameSettings.TextSize = GameSettings.TextScaleOption.ExtraLarge;
                Assert.Greater(GameSettings.TextScaleFactor, 1.2f);

                GameSettings.ColorBlind = GameSettings.ColorBlindMode.Deuteranopia;
                Assert.AreEqual(GameSettings.ColorBlindMode.Deuteranopia, GameSettings.ColorBlind);
                GameSettings.ReduceMotion = true;
                Assert.IsTrue(GameSettings.ReduceMotion);
                GameSettings.Subtitles = true;
                Assert.IsTrue(GameSettings.Subtitles);
                GameSettings.UiAudio = false;
                Assert.IsFalse(GameSettings.UiAudio);
                GameSettings.AutoFadeHud = false;
                Assert.IsFalse(GameSettings.AutoFadeHud);
            }
            finally
            {
                GameSettings.TextSize = prevScale;
                GameSettings.ColorBlind = prevCb;
                GameSettings.ReduceMotion = prevReduce;
                GameSettings.Subtitles = prevSub;
                GameSettings.UiAudio = prevAudio;
                GameSettings.AutoFadeHud = prevFade;
            }
        }

        [Test]
        public void ToastBusDeduplicatesBoundsCapacityAndPrunesExpired()
        {
            UiToast.Clear();
            try
            {
                UiToast.ShowAt("İlk bildirim", ToastKind.Info, 10f, 2f);
                UiToast.ShowAt("İlk bildirim", ToastKind.Success, 10.5f, 2f);
                Assert.AreEqual(1, UiToast.Count, "identical text refreshes instead of duplicating");
                Assert.AreEqual(ToastKind.Success, UiToast.Get(0).Kind);

                for (int i = 0; i < 6; i++)
                    UiToast.ShowAt("Mesaj " + i, ToastKind.Info, 11f + i * 0.1f, 2f);
                Assert.AreEqual(UiToast.Capacity, UiToast.Count, "never exceeds fixed capacity");

                UiToast.Prune(20f);
                Assert.AreEqual(0, UiToast.Count, "expired toasts are pruned cleanly");
            }
            finally
            {
                UiToast.Clear();
            }
        }

        [Test]
        public void ColorBlindPaletteKeepsPisteGradesDistinct()
        {
            foreach (GameSettings.ColorBlindMode mode in System.Enum.GetValues(typeof(GameSettings.ColorBlindMode)))
            {
                var blue = AlpinePalette.PisteColor(Grade.Blue, mode);
                var red = AlpinePalette.PisteColor(Grade.Red, mode);
                var black = AlpinePalette.PisteColor(Grade.Black, mode);
                Assert.AreNotEqual(blue, red, $"blue vs red in {mode}");
                Assert.AreNotEqual(red, black, $"red vs black in {mode}");
                Assert.AreNotEqual(blue, black, $"blue vs black in {mode}");
            }
        }

        [Test]
        public void ContextualHudAutoFadeDimsOnlyWhenIdle()
        {
            Assert.AreEqual(1f, PrototypeHud.ContextualOpacity(false, 10f, false), 1e-4f);
            Assert.AreEqual(1f, PrototypeHud.ContextualOpacity(true, 10f, true), 1e-4f);
            Assert.AreEqual(1f, PrototypeHud.ContextualOpacity(true, 1f, false), 1e-4f);
            Assert.Less(PrototypeHud.ContextualOpacity(true, 10f, false), 0.5f);
            Assert.AreEqual("03:42", RunTelemetry.FormatDuration(222f));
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
