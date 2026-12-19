using NUnit.Framework;

namespace Mountain.Tests
{
    /// <summary>
    /// The older tests check Turkish wording; the game now starts in English. They run in Turkish
    /// (it stays selectable), and the player's own choice is put back afterwards.
    /// </summary>
    [SetUpFixture]
    public class TestLanguage
    {
        GameSettings.Language before;

        [OneTimeSetUp]
        public void Begin()
        {
            before = GameSettings.Lang;
            GameSettings.Lang = GameSettings.Language.Turkish;
        }

        [OneTimeTearDown]
        public void End() => GameSettings.Lang = before;
    }
}
