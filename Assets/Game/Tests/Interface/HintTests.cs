using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// The key hints: every key the game reads is explained somewhere, nothing advertises a key
    /// that does nothing, and a key is only offered when it works.
    /// </summary>
    public class HintTests
    {
        // Not keys: the mouse words that appear beside them.
        static readonly HashSet<string> MouseWords = new() { "Fare", "fare", "Tekerlek" };

        static readonly MoveKind[] Rides =
        {
            MoveKind.Ski, MoveKind.Snowboard, MoveKind.Sled, MoveKind.Horse, MoveKind.Atv, MoveKind.Car, MoveKind.Snowmobile
        };

        // ----- which keys the code reads: found in the scripts themselves -----
        static readonly Regex KeyRead =
            new(@"\.([A-Za-z][A-Za-z0-9]*)Key\.(?:wasPressedThisFrame|wasReleasedThisFrame|isPressed)");
        static readonly Regex DigitRead = new(@"Key\.Digit[0-9]");

        /// <summary>The name of a key as the hints write it. The arrow keys steer like W A S D.</summary>
        static string Label(string name)
        {
            switch (name)
            {
                case "escape": return "Esc";
                case "tab": return "Tab";
                case "space": return "Boşluk";
                case "shift": case "leftShift": case "rightShift": return "Shift";
                case "leftArrow": return "A";
                case "rightArrow": return "D";
                case "upArrow": return "W";
                case "downArrow": return "S";
                default:
                    // Letters and function keys (f5) are written in capitals.
                    return name.Length == 1 || (name[0] == 'f' && name.Length <= 3 && char.IsDigit(name[1])) ? name.ToUpperInvariant() : name;
            }
        }

        static HashSet<string> KeysTheCodeReads()
        {
            string root = Path.Combine(Application.dataPath, "Game", "Scripts");
            Assert.IsTrue(Directory.Exists(root), "the scripts are not where the test looks: " + root);
            var found = new HashSet<string>();
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                foreach (Match match in KeyRead.Matches(text)) found.Add(Label(match.Groups[1].Value));
                if (DigitRead.IsMatch(text)) found.Add("1");     // 1 – 9, read in a row
            }
            return found;
        }

        /// <summary>The keys named in a key cap such as "Shift + W S" or "1 – 9" or "H / Esc".</summary>
        static IEnumerable<string> Tokens(string cap)
        {
            var found = new List<string>();
            foreach (var part in cap.Split(new[] { ' ', '+', '/', '–', '-' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                if (!char.IsLetterOrDigit(part[0])) continue;      // a dash of whatever kind
                found.Add(part.Length == 1 && char.IsDigit(part[0]) ? "1" : part);
            }
            return found;
        }

        static HashSet<string> TokensOf((string, string)[] rows)
        {
            var found = new HashSet<string>();
            foreach (var (key, _) in rows)
                foreach (var token in Tokens(key)) found.Add(token);
            return found;
        }

        static HashSet<string> HelpTokens()
        {
            var found = new HashSet<string>();
            foreach (var group in ControlHints.Help)
                found.UnionWith(TokensOf(group.keys));
            return found;
        }

        /// <summary>Every prompt the lifts, the helicopter and the village can show.</summary>
        static List<string> AllPrompts()
        {
            var all = new List<string>
            {
                ControlHints.RideDrag, ControlHints.RideHanging, ControlHints.HeliSpooling, ControlHints.HeliFlight,
                ControlHints.Station("Kar Gondolu", true), ControlHints.Station("Kar Gondolu", false),
                ControlHints.Waiting("Kar Gondolu", 12), ControlHints.WalkingToChair("Kar Gondolu"),
                ControlHints.SittingPrompt(true, false), ControlHints.SittingPrompt(false, true), ControlHints.SittingPrompt(false, false),
                ControlHints.FirePrompt(false, 0f, false), ControlHints.FirePrompt(true, 3f, false), ControlHints.FirePrompt(true, 12f, false),
                ControlHints.FirePrompt(true, 18f, false), ControlHints.FirePrompt(true, 25f, false), ControlHints.FirePrompt(true, 12f, true)
            };
            foreach (var kind in Rides) all.Add(ControlHints.GetOffFor(kind, "Kar Kafe"));
            var made = new GameObject("hint test");
            try
            {
                var place = made.AddComponent<Interactable>();
                place.title = "Kar Kafe";
                foreach (PlaceKind kind in System.Enum.GetValues(typeof(PlaceKind)))
                {
                    place.kind = kind;
                    all.Add(InteractionSystem.PromptAt(place, false));
                    all.Add(InteractionSystem.PromptAt(place, true));
                }
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
            return all;
        }

        static HashSet<string> PromptTokens()
        {
            var found = new HashSet<string>();
            foreach (var prompt in AllPrompts())
                foreach (var line in PrototypeHud.Parse(prompt))
                    if (line.Keys != null)
                        foreach (var key in line.Keys) found.UnionWith(Tokens(key));
            return found;
        }

        // ----- the tests -----
        [Test]
        public void EveryKeyTheCodeReadsIsExplainedByTheHelpOrAPrompt()
        {
            var read = KeysTheCodeReads();
            CollectionAssert.IsNotEmpty(read, "no key reads were found in the scripts");
            var explained = HelpTokens();
            explained.UnionWith(PromptTokens());
            foreach (var key in read)
                Assert.IsTrue(explained.Contains(key), $"the code reads {key} but no help line or hint tells the player (add it in ControlHints)");
        }

        [Test]
        public void NothingAdvertisesAKeyThatIsNotRead()
        {
            var read = KeysTheCodeReads();
            var shown = HelpTokens();
            shown.UnionWith(PromptTokens());
            foreach (var key in shown)
                Assert.IsTrue(read.Contains(key) || MouseWords.Contains(key), $"{key} is shown to the player but nothing reads it");
        }

        [Test]
        public void ThePromptsAreMadeOfRealKeysAndWords()
        {
            var plainWithKeyLook = new Regex(@"^\S{1,6}: ");
            foreach (var prompt in AllPrompts())
            {
                var lines = PrototypeHud.Parse(prompt);
                Assert.IsNotEmpty(lines, prompt);
                foreach (var line in lines)
                    if (line.Keys == null)
                        Assert.IsFalse(plainWithKeyLook.IsMatch(line.Action), $"\"{line.Action}\" in \"{prompt}\" looks like keys but would be drawn as words");
            }
        }

        [Test]
        public void TheHelpListIsShortAndFitsItsColumns()
        {
            int rows = 0;
            var perColumn = new int[ControlHints.Columns];
            foreach (var group in ControlHints.Help)
            {
                Assert.That(group.column, Is.InRange(0, ControlHints.Columns - 1));
                rows += group.keys.Length;
                perColumn[group.column] += group.keys.Length + 1;       // a title is a row too
            }
            Assert.LessOrEqual(rows, 28, "the list used to have 30 lines");
            foreach (int count in perColumn) Assert.LessOrEqual(count, 12);
        }

        [Test]
        public void GettingOffUsesTheKeyThatGotOn()
        {
            var read = KeysTheCodeReads();
            var expected = new Dictionary<MoveKind, string>
            {
                [MoveKind.Ski] = "E", [MoveKind.Snowboard] = "B", [MoveKind.Atv] = "V", [MoveKind.Car] = "X",
                [MoveKind.Snowmobile] = "Y", [MoveKind.Sled] = "L", [MoveKind.Horse] = "P"
            };
            foreach (var pair in expected)
            {
                Assert.AreEqual(pair.Value, ControlHints.GetOff(pair.Key).key, pair.Key.ToString());
                Assert.IsTrue(read.Contains(pair.Value));
            }
            Assert.AreEqual("", ControlHints.GetOff(MoveKind.Walk).key);
            Assert.AreEqual("", ControlHints.GetOffFor(MoveKind.Walk, "Kar Kafe"));
        }

        [Test]
        public void ARiderOnAnythingGetsAWayToGetOffNextToAPlace()
        {
            var lines = PrototypeHud.Parse(ControlHints.GetOffFor(MoveKind.Ski, "Kar Kafe"));
            Assert.AreEqual(2, lines.Count);
            CollectionAssert.AreEqual(new[] { "E" }, lines[0].Keys);
            StringAssert.Contains("Kar Kafe", lines[1].Action);
            lines = PrototypeHud.Parse(ControlHints.GetOffFor(MoveKind.Horse, "Kar Kafe"));
            CollectionAssert.AreEqual(new[] { "P" }, lines[0].Keys);
        }

        [Test]
        public void TheLiftAndHelicopterPromptsNameKeysThatDoThings()
        {
            CollectionAssert.AreEqual(new[] { "F", "Z" }, KeysOf(ControlHints.RideDrag));
            CollectionAssert.AreEqual(new[] { "Z", "F" }, KeysOf(ControlHints.RideHanging));
            CollectionAssert.AreEqual(new[] { "Z", "F" }, KeysOf(ControlHints.HeliSpooling));
            CollectionAssert.AreEqual(new[] { "Z", "F" }, KeysOf(ControlHints.HeliFlight));
            CollectionAssert.AreEqual(new[] { "F", "Z" }, KeysOf(ControlHints.Station("Kar Gondolu", false)));
            CollectionAssert.AreEqual(new[] { "F", "Z" }, KeysOf(ControlHints.Waiting("Kar Gondolu", 5)));
        }

        [Test]
        public void CompactHudHintsOnlyShowKeysExplainedInHelp()
        {
            var explained = HelpTokens();
            Assert.IsNotEmpty(ControlHints.HudHints);
            foreach (var (key, label) in ControlHints.HudHints)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(label));
                foreach (var token in Tokens(key))
                    Assert.IsTrue(explained.Contains(token), $"HUD hint key {token} is missing from ControlHints.Help");
            }
        }

        [Test]
        public void TheHudNamesBothSelectionWheels()
        {
            string vehicle = null, flight = null;
            foreach (var (key, label) in ControlHints.HudHints)
            {
                if (key == "V") vehicle = label;
                else if (key == "F") flight = label;
            }
            Assert.AreEqual("Araç çarkı", vehicle);
            Assert.AreEqual("Uçuş çarkı", flight);
            var read = KeysTheCodeReads();
            Assert.IsTrue(read.Contains("V") && read.Contains("F"), "the wheels read V and F");
        }

        [Test]
        public void EveryDirectKeyOnTheWheelsIsStillListedInTheHelp()
        {
            var explained = HelpTokens();
            Assert.IsTrue(explained.Contains("V") && explained.Contains("F"), "the help names the wheel keys");
            var read = KeysTheCodeReads();
            foreach (var wheel in new[] { WheelCatalog.Vehicle, WheelCatalog.Flight })
                foreach (var entry in wheel)
                {
                    if (entry.Key.Length == 0) continue;
                    Assert.IsTrue(explained.Contains(entry.Key), $"{entry.Name}: key {entry.Key} is not in the help");
                    Assert.IsTrue(read.Contains(entry.Key), $"{entry.Name}: nothing reads key {entry.Key} any more");
                }
        }

        [Test]
        public void TheWheelHelpAndPadHintsAreWorded()
        {
            bool wheelRow = false;
            foreach (var group in ControlHints.Help)
                foreach (var (key, what) in group.keys)
                    if (key == "V · F") { wheelRow = true; StringAssert.Contains("çark", what); }
            Assert.IsTrue(wheelRow, "the help has a line for the two wheels");
            bool padHint = false;
            foreach (var (key, label) in ControlHints.PadHudHints)
                if (key.StartsWith("LB")) { padHint = true; StringAssert.Contains("Çark", label); }
            Assert.IsTrue(padHint, "the pad hint line explains how to open the wheels");
        }

        static List<string> KeysOf(string prompt)
        {
            var keys = new List<string>();
            foreach (var line in PrototypeHud.Parse(prompt))
                if (line.Keys != null) keys.AddRange(line.Keys);
            return keys;
        }
    }
}
