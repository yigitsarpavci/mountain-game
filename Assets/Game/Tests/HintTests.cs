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
            new(@"\.([A-Za-z]+)Key\.(?:wasPressedThisFrame|wasReleasedThisFrame|isPressed)");
        static readonly Regex DigitRead = new(@"Key\.Digit[0-9]");

        /// <summary>The name of a key as the hints write it. The arrow keys steer like W A S D.</summary>
        static string Label(string name)
        {
            switch (name)
            {
                case "escape": return "Esc";
                case "space": return "Boşluk";
                case "shift": case "leftShift": case "rightShift": return "Shift";
                case "leftArrow": return "A";
                case "rightArrow": return "D";
                case "upArrow": return "W";
                case "downArrow": return "S";
                default: return name.Length == 1 ? name.ToUpperInvariant() : name;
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

        static IEnumerable<HintState> AllStates()
        {
            foreach (MoveKind kind in System.Enum.GetValues(typeof(MoveKind)))
            foreach (var gear in new[] { MoveKind.Walk, MoveKind.Ski, MoveKind.Snowboard })
            foreach (var speed in new[] { 0f, 5f, 12f })
            for (int bits = 0; bits < 512; bits++)
                yield return new HintState
                {
                    Kind = kind, StoredGear = gear, Speed = speed,
                    Grounded = (bits & 1) != 0, Grinding = (bits & 2) != 0, WingOpen = (bits & 4) != 0,
                    Crashed = (bits & 8) != 0, Carried = (bits & 16) != 0, Sitting = (bits & 32) != 0,
                    Indoors = (bits & 64) != 0, CanChangeRide = (bits & 128) != 0, InVillage = (bits & 256) != 0
                };
        }

        /// <summary>The keys any hint under the bottom of the screen ever offers.</summary>
        static HashSet<string> HintTokens()
        {
            var seen = new HashSet<(string, string)[]>();
            var found = new HashSet<string>();
            foreach (var state in AllStates())
            {
                var row = ControlHints.Current(state);
                if (seen.Add(row)) found.UnionWith(TokensOf(row));
                var more = ControlHints.Village(state);
                if (seen.Add(more)) found.UnionWith(TokensOf(more));
            }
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
                ControlHints.SittingPrompt(true, false), ControlHints.SittingPrompt(false, true), ControlHints.SittingPrompt(false, false)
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
        public void EveryKeyTheCodeReadsIsExplainedByTheHelpOrAHint()
        {
            var read = KeysTheCodeReads();
            CollectionAssert.IsNotEmpty(read, "no key reads were found in the scripts");
            var explained = HelpTokens();
            explained.UnionWith(HintTokens());
            explained.UnionWith(PromptTokens());
            foreach (var key in read)
                Assert.IsTrue(explained.Contains(key), $"the code reads {key} but no help line or hint tells the player (add it in ControlHints)");
        }

        [Test]
        public void NothingAdvertisesAKeyThatIsNotRead()
        {
            var read = KeysTheCodeReads();
            var shown = HelpTokens();
            shown.UnionWith(HintTokens());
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
            Assert.LessOrEqual(rows, 26, "the list used to have 30 lines; the rest is shown when it is needed");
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
        public void TheGetOffKeyIsOnlyOfferedWhenItWorks()
        {
            foreach (var kind in Rides)
            {
                string key = ControlHints.GetOff(kind).key;
                var moving = new HintState { Kind = kind, Grounded = true, Speed = 6f, CanChangeRide = false };
                var stopped = new HintState { Kind = kind, Grounded = true, Speed = 0f, CanChangeRide = true };
                CollectionAssert.DoesNotContain(TokensOf(ControlHints.Current(moving)), key, $"{kind} moving");
                CollectionAssert.Contains(TokensOf(ControlHints.Current(stopped)), key, $"{kind} stopped");
            }
        }

        [Test]
        public void TheWingIsOfferedToSkiersGoingFastEnoughAndOnlyThen()
        {
            float fast = RiderMotor.TakeOffSpeed + 1f;
            var skiing = new HintState { Kind = MoveKind.Ski, Grounded = true, Speed = fast };
            CollectionAssert.Contains(TokensOf(ControlHints.Current(skiing)), "O");
            skiing.Speed = 5f;
            CollectionAssert.DoesNotContain(TokensOf(ControlHints.Current(skiing)), "O");
            var boarding = new HintState { Kind = MoveKind.Snowboard, Grounded = true, Speed = fast };
            CollectionAssert.DoesNotContain(TokensOf(ControlHints.Current(boarding)), "O", "the wing is for skis");
            var open = new HintState { Kind = MoveKind.Ski, Grounded = false, WingOpen = true };
            CollectionAssert.Contains(TokensOf(ControlHints.Current(open)), "O", "to close it again");
        }

        [Test]
        public void InTheAirOnlyTheTrickKeysShow()
        {
            var air = new HintState { Kind = MoveKind.Ski, Grounded = false, Speed = 10f };
            var tokens = TokensOf(ControlHints.Current(air));
            CollectionAssert.Contains(tokens, "Q");
            CollectionAssert.Contains(tokens, "Shift");
            CollectionAssert.DoesNotContain(tokens, "E", "nothing is taken off in the air");
        }

        [Test]
        public void NothingIsPutOnOrGotOnIndoors()
        {
            var inside = new HintState { Kind = MoveKind.Walk, Grounded = true, Indoors = true, StoredGear = MoveKind.Ski, InVillage = true };
            var tokens = TokensOf(ControlHints.Current(inside));
            foreach (var key in new[] { "E", "B", "V", "X", "Y", "L", "P", "O" })
                CollectionAssert.DoesNotContain(tokens, key, key);
            CollectionAssert.Contains(tokens, "W");
            Assert.IsEmpty(ControlHints.Village(inside), "no rides to offer inside a building");
        }

        [Test]
        public void CarriedSkisCanBePutOnAndWorn()
        {
            var carrying = new HintState { Kind = MoveKind.Walk, Grounded = true, StoredGear = MoveKind.Ski };
            var tokens = TokensOf(ControlHints.Current(carrying));
            CollectionAssert.Contains(tokens, "E");
            CollectionAssert.Contains(tokens, "N");
            var board = new HintState { Kind = MoveKind.Walk, Grounded = true, StoredGear = MoveKind.Snowboard };
            CollectionAssert.Contains(TokensOf(ControlHints.Current(board)), "B");
            var empty = new HintState { Kind = MoveKind.Walk, Grounded = true, StoredGear = MoveKind.Walk };
            CollectionAssert.DoesNotContain(TokensOf(ControlHints.Current(empty)), "N", "nothing to carry");
        }

        [Test]
        public void WhileFallingOrOnALiftNoKeysAreOffered()
        {
            var fallen = new HintState { Kind = MoveKind.Ski, Grounded = true, Crashed = true };
            var lifted = new HintState { Kind = MoveKind.Walk, Grounded = true, Carried = true };
            Assert.IsEmpty(ControlHints.Current(fallen));
            Assert.IsEmpty(ControlHints.Current(lifted));
            var seated = new HintState { Kind = MoveKind.Walk, Grounded = true, Sitting = true };
            CollectionAssert.AreEqual(new[] { "Boşluk" }, TokensOf(ControlHints.Current(seated)));
        }

        [Test]
        public void RidesAreOfferedOnFootInTheVillageOnly()
        {
            var walking = new HintState { Kind = MoveKind.Walk, Grounded = true, InVillage = true };
            var tokens = TokensOf(ControlHints.Village(walking));
            foreach (var key in new[] { "V", "X", "Y", "L", "P", "J", "U" }) CollectionAssert.Contains(tokens, key, key);
            walking.InVillage = false;
            Assert.IsEmpty(ControlHints.Village(walking));
            var skiing = new HintState { Kind = MoveKind.Ski, Grounded = true, InVillage = true };
            Assert.IsEmpty(ControlHints.Village(skiing));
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
            CollectionAssert.AreEqual(new[] { "P", "Shift", "fare", "F", "Z" }, KeysOf(ControlHints.RideDrag));
            CollectionAssert.AreEqual(new[] { "P", "Shift", "fare", "Z", "F" }, KeysOf(ControlHints.RideHanging));
            CollectionAssert.AreEqual(new[] { "Z", "F" }, KeysOf(ControlHints.HeliSpooling));
            CollectionAssert.AreEqual(new[] { "Shift", "fare", "Z", "F" }, KeysOf(ControlHints.HeliFlight));
            CollectionAssert.AreEqual(new[] { "F", "Z" }, KeysOf(ControlHints.Station("Kar Gondolu", false)));
            CollectionAssert.AreEqual(new[] { "F", "Z" }, KeysOf(ControlHints.Waiting("Kar Gondolu", 5)));
            StringAssert.Contains("sürükleyerek", ControlHints.RideDrag, "the mouse only looks round while a button is held");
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
