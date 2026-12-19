using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// Doing things in the village: sitting down, ordering, eating and drinking, the
    /// wardrobe and the casino. Also the emote keys, which work anywhere on foot.
    /// </summary>
    [DefaultExecutionOrder(-4)]
    public class InteractionSystem : MonoBehaviour
    {
        public enum Screen_ { None, Cafe, Food, Bar, Casino }

        public RiderMotor rider;
        public HeliSki heli;

        public static bool MenuOpen { get; private set; }
        /// <summary>Frame in which Gamepad Start closed a village/casino menu, so Start does not also open the map.</summary>
        public static int ClosedByStartFrame { get; private set; } = -1;
        static InteractionSystem active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            MenuOpen = false;
            ClosedByStartFrame = -1;
            active = null;
        }

        public Screen_ Open { get; private set; }
        public Interactable Nearby { get; private set; }
        public string Prompt { get; private set; } = "";
        public string Message { get; private set; } = "";
        public float MessageAt { get; private set; } = -100f;

        Interactable[] places;
        CasinoFloor casino;
        CasinoMenu games;
        bool atCasinoBar;
        Interactable promptFor;             // whose prompt is kept, so it isn't put together every frame
        string placePrompt = "";
        float savedAt;
        bool inCasino;

        /// <summary>The cashier's window being used, if any.</summary>
        public CashierStation Counter { get; private set; }

        void Start()
        {
            places = FindObjectsByType<Interactable>(FindObjectsInactive.Exclude);
            casino = FindAnyObjectByType<CasinoFloor>();
            games = GetComponent<CasinoMenu>();
            RiderMotor.PaidScore = rider ? rider.Score : 0;
            Wallet.CashOut();           // chips never leave the casino
        }

        /// <summary>Adds runtime-spawned village seats or props (e.g. terrace deck chairs) to the interaction list.</summary>
        public void Register(Interactable place)
        {
            if (!place) return;
            if (places == null) { places = new[] { place }; return; }
            for (int i = 0; i < places.Length; i++)
                if (places[i] == place) return;
            int oldLen = places.Length;
            System.Array.Resize(ref places, oldLen + 1);
            places[oldLen] = place;
        }

        void OnEnable() => active = this;

        void OnDisable()
        {
            if (active == this) active = null;
            MenuOpen = false;
            ClosedByStartFrame = -1;
            CasinoStation.Active = CasinoStation.Watched = null;
            CashierStation.Watching = null;
        }

        /// <summary>Chips are for the casino only: leaving with some, they are cashed out.</summary>
        void WatchTheDoor()
        {
            if (!casino || !casino.room || !rider) return;
            bool inside = casino.room.Contains(rider.transform.position, 0.3f);
            if (inCasino && !inside && Wallet.Chips > 0) Say(GameSettings.T($"Fişlerin bozduruldu: +{UiKit.FormatNumber(Wallet.CashOut())}", $"Chips cashed out: +{UiKit.FormatNumber(Wallet.CashOut())}"));
            inCasino = inside;
        }

        /// <summary>The bar inside the casino, told apart from the village's by where it stands.</summary>
        public static bool IsCasinoBar(Interactable place, CasinoFloor floor) =>
            place && place.kind == PlaceKind.Bar && floor && floor.room && floor.room.Contains(place.transform.position, 0.5f);

        /// <summary>What something on the open menu costs: nothing at the casino's bar.</summary>
        public int PriceHere(int listed) => FreeDrinks ? 0 : listed;

        /// <summary>True while ordering at the casino's bar, where drinks are on the house.</summary>
        public bool FreeDrinks => Open == Screen_.Bar && atCasinoBar;

        public void Say(string text)
        {
            Message = text;
            MessageAt = Time.time;
        }

        /// <summary>Closes any shop, café or casino panel (the pause menu opening over it).</summary>
        public static void CloseMenus()
        {
            if (!MenuOpen) return;
            var system = active ? active : FindAnyObjectByType<InteractionSystem>();
            if (system) system.Show(Screen_.None);
        }

        public void Show(Screen_ screen)
        {
            Open = screen;
            MenuOpen = screen != Screen_.None;
            if (screen != Screen_.Bar) atCasinoBar = false;
            if (screen != Screen_.Casino) Counter = CashierStation.Watching = null;
            // No gift while a stake is still on a table: it may yet come back with winnings.
            if (screen == Screen_.Casino && !(games && games.StakeInPlay) && Wallet.TopUpIfBroke())
                Say(GameSettings.T($"Kasadan hediye: {Wallet.Gift} kar parası", $"Gift from the cashier: {Wallet.Gift} snow coins"));
        }

        void Update()
        {
            EarnFromTricks();
            WatchTheDoor();
            if (Time.unscaledTime - savedAt > 2f)
            {
                savedAt = Time.unscaledTime;
                Wallet.Save();
            }
            // Two players pressing F at the same moment can share one seat: the higher slot gives way.
            // Poker tables stay shared among friends.
            bool sharedPoker = CasinoStation.Active && CasinoStation.Active.game == CasinoGame.Poker;
            if (rider && rider.Sitting && !sharedPoker)
            {
                bool earlierAtSeat = NetSession.SomeoneSeatedEarlierAt(rider.transform.position, 0.45f, out ulong earlier);
                bool earlierAtTable = CasinoStation.Active && PokerNet.HasEarlierFriend(CasinoStation.Active);
                if (earlierAtSeat || earlierAtTable)
                {
                    bool atCasino = CasinoStation.Active != null;
                    rider.StandUp();
                    if (Open != Screen_.None) Show(Screen_.None);
                    Say(GameSettings.T(atCasino ? "Bu masa dolu" : $"Bu koltuğa {NetSession.NameOf(earlier)} oturdu", atCasino ? "This table is full" : $"{NetSession.NameOf(earlier)} sat here first"));
                }
            }
            // Standing up from a table leaves the game.
            if (CasinoStation.Active && (!rider || !rider.Sitting))
            {
                CasinoStation.Active = null;
                if (Open == Screen_.Casino) Show(Screen_.None);
            }
            if (!rider) return;
            // The pause menu has the keys; the press that closed it is not a "use" as well.
            if (GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount || GameMenu.PhotoModeActive) return;
            var keys = Keyboard.current;
            var pad = Gamepad.current;
            // The press that cancels a selection wheel (pad B) is not a "use" as well.
            bool use = !RadialWheel.Busy && ((keys != null && keys.fKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame));
            bool startPressed = pad != null && pad.startButton.wasPressedThisFrame;
            bool close = (keys != null && keys.escapeKey.wasPressedThisFrame) || startPressed;

            EmoteKeys(keys);

            if (heli && heli.Flying)
            {
                Prompt = heli.Prompt;
                return;
            }

            if (rider.Ice != null)
            {
                AtIce = true;
                Prompt = ControlHints.IcePrompt(rider.Ice.State, rider.Ice.Grip);
                if (use) rider.Ice.ToggleRope();
                return;
            }

            if (Open != Screen_.None)
            {
                Prompt = "";
                bool walkedOff = Counter
                    ? (rider.transform.position - Counter.yours.position).sqrMagnitude > 9f
                    : !rider.Sitting && Nearby && (rider.transform.position - Nearby.transform.position).sqrMagnitude > 16f;
                if (use || close || walkedOff || MapView.IsOpen)
                {
                    if (startPressed) ClosedByStartFrame = Time.frameCount;
                    Show(Screen_.None);
                }
                return;
            }

            if (PrototypeHud.HelpOpen || MapView.IsOpen)
            {
                Prompt = "";
                return;
            }

            if (Watching(use)) return;
            if (rider.Sitting)
            {
                var seat = Nearby;
                bool byFire = seat && seat.kind == PlaceKind.FireSeat && !CasinoStation.Active;
                Prompt = byFire ? ControlHints.FirePrompt(rider.Emote == Emote.Marshmallow, rider.Roasted, rider.Eating > 0f)
                    : ControlHints.SittingPrompt(CasinoStation.Active != null, seat && seat.kind == PlaceKind.CafeSeat);
                if (use)
                {
                    if (CasinoStation.Active) Show(Screen_.Casino);
                    else if (byFire)
                    {
                        if (rider.Emote == Emote.Marshmallow) rider.EatMarshmallow();
                        else rider.StartEmote(Emote.Marshmallow);
                    }
                    else if (seat && seat.kind == PlaceKind.CafeSeat) Show(Screen_.Cafe);
                    else rider.StandUp();
                }
                return;
            }

            Nearby = FindNearby();
            Prompt = "";
            AtIce = false;
            if (!Nearby)
            {
                Prompt = heli && heli.Prompt.Length > 0 ? heli.Prompt : GetOffPrompt();
                if (Prompt.Length == 0) RinkHere(use);
                if (Prompt.Length == 0) IceHere(use);
                return;
            }
            if (Nearby.kind == PlaceKind.Heli && !HeliReady(heli, HeliSki.Ends().pad))
            {
                Prompt = heli ? GameSettings.T("Helikopter dönüyor...", "The helicopter is heading back...") : "";
                return;
            }
            if (Nearby != promptFor)
            {
                promptFor = Nearby;
                placePrompt = PromptAt(Nearby, IsCasinoBar(Nearby, casino));
            }
            Prompt = placePrompt;
            if (use) Use(Nearby);
        }

        /// <summary>F means the ice now (its foot or its top, or on it), so the flight wheel leaves the key alone.</summary>
        public bool AtIce { get; private set; }

        /// <summary>On the village rink: skates on, and off again.</summary>
        void RinkHere(bool use)
        {
            if (rider.Crashed || rider.Carried || !IceRink.At(rider.transform.position, rider.Skating ? 0.4f : 0f)) return;
            if (rider.Kind != MoveKind.Walk) { if (rider.Kind == MoveKind.Ski) Prompt = ControlHints.RinkOnSkis; return; }
            AtIce = true;
            Prompt = rider.Skating ? ControlHints.Skating : ControlHints.RinkOnFoot;
            if (!use) return;
            if (rider.Skating) rider.TakeOffSkates(); else rider.PutOnSkates();
        }

        /// <summary>Standing at an ice wall: up it from the foot, or down the rope from the top.</summary>
        void IceHere(bool use)
        {
            if (rider.Crashed || rider.Carried || !rider.Grounded || (rider.Kind != MoveKind.Walk && rider.Kind != MoveKind.Ski)) return;
            if (rider.Body.linearVelocity.sqrMagnitude > 25f) return;
            var wall = IceWall.Near(rider.transform.position, 3.2f, out float across, out bool top);
            if (!wall) return;
            if (rider.Kind == MoveKind.Ski) { Prompt = ControlHints.IceOnSkis; return; }
            Prompt = top ? ControlHints.IceTop : ControlHints.IceFoot;
            AtIce = true;
            if (use) rider.StartIce(wall, across, top);
        }

        /// <summary>True when the helicopter is parked on the pad and ready to board (not flying out or returning home).</summary>
        public static bool HeliReady(HeliSki heli, Vector3 padPosition) =>
            heli && !heli.Flying && (!heli.craft || (heli.craft.position - padPosition).sqrMagnitude <= 1f);

        /// <summary>A place's name in the language the player chose.</summary>
        static string LocalPlace(Interactable place) => SignTranslations.Localize(place.title);

        /// <summary>What walking up to a place offers.</summary>
        public static string PromptAt(Interactable place, bool casinoBar) => place.kind switch
        {
            PlaceKind.Seat or PlaceKind.CafeSeat or PlaceKind.FireSeat => GameSettings.T($"F: {place.title} (otur)", $"F: {LocalPlace(place)} (sit)"),
            PlaceKind.FoodStand => GameSettings.T($"F: {place.title} (sipariş ver)", $"F: {LocalPlace(place)} (order)"),
            PlaceKind.Bar => casinoBar ? GameSettings.T($"F: {place.title} (ücretsiz içki)", $"F: {LocalPlace(place)} (free drink)") : GameSettings.T($"F: {place.title} (bir şey iç)", $"F: {LocalPlace(place)} (have a drink)"),
            PlaceKind.CasinoSeat => GameSettings.T($"F: {place.title} (otur ve oyna)", $"F: {LocalPlace(place)} (sit and play)"),
            PlaceKind.Cashier => GameSettings.T("F: Kasa (fiş al / bozdur)", "F: Cashier (buy / cash out chips)"),
            PlaceKind.Heli => GameSettings.T("F: helikoptere bin", "F: board the helicopter"),
            _ => GameSettings.T($"F: {place.title} (alışveriş)", $"F: {LocalPlace(place)} (shop)")
        };

        /// <summary>The closest thing to do within reach, on foot.</summary>
        public Interactable FindNearby()
        {
            if (places == null || !rider || rider.Kind != MoveKind.Walk || rider.Crashed || rider.Carried) return null;
            return Closest();
        }

        Interactable Closest()
        {
            Interactable best = null;
            float nearest = float.MaxValue;
            foreach (var place in places)
            {
                if (!place) continue;
                float d = (place.transform.position - rider.transform.position).sqrMagnitude;
                if (d < place.reach * place.reach && d < nearest)
                {
                    nearest = d;
                    best = place;
                }
            }
            return best;
        }

        Interactable offFor;                // the place the get-off words are for
        MoveKind offKind;
        string offPrompt = "";

        /// <summary>
        /// Stopping beside a place on skis, a vehicle or a horse: places are used on foot, so
        /// it says which key gets off. Nothing while passing through at speed.
        /// </summary>
        string GetOffPrompt()
        {
            if (places == null || rider.Kind == MoveKind.Walk || rider.Crashed || rider.Carried || rider.Sitting) return "";
            if (rider.Body.linearVelocity.sqrMagnitude > 16f) return "";
            var place = Closest();
            if (!place) return "";
            if (place.kind == PlaceKind.Heli && !HeliReady(heli, HeliSki.Ends().pad)) return "";
            if (place != offFor || rider.Kind != offKind)
            {
                offFor = place;
                offKind = rider.Kind;
                offPrompt = ControlHints.GetOffFor(rider.Kind, LocalPlace(place));
            }
            return offPrompt;
        }

        Vector3 watchFrom;
        float emptySince;

        /// <summary>Somebody plays there: look on at their table.</summary>
        void Watch(CasinoStation station)
        {
            CasinoStation.Watched = station;
            watchFrom = rider.transform.position;
            emptySince = 0f;
        }

        /// <summary>While looking on: until F, walking off, or the table standing empty for a while.</summary>
        bool Watching(bool use)
        {
            var station = CasinoStation.Watched;
            if (!station) return false;
            emptySince = PokerNet.StationTaken(station) ? 0f : emptySince + Time.unscaledDeltaTime;
            bool walked = (rider.transform.position - watchFrom).sqrMagnitude > 0.36f;
            if (use || walked || emptySince > 4f || rider.Sitting || rider.Carried || rider.Crashed || Open != Screen_.None)
            {
                CasinoStation.Watched = null;
                return use;
            }
            Prompt = ControlHints.StopWatching;
            return true;
        }

        public void Use(Interactable place)
        {
            Nearby = place;
            if (place.kind == PlaceKind.CasinoSeat)
            {
                if (!place.station) return;
                bool sharedPoker = place.station.game == CasinoGame.Poker;
                if (sharedPoker ? PokerNet.Friends(PokerNet.TableId(place.station)).Count >= PokerTable.Seats
                                : NetSession.SomeoneAt(place.transform.position, 0.65f) || PokerNet.StationTaken(place.station))
                {
                    if (PokerNet.StationTaken(place.station)) { Watch(place.station); return; }
                    Say(GameSettings.T("Bu masa dolu", "This table is full"));
                    return;
                }
                rider.SitDown(place.transform.position, place.transform.eulerAngles.y, RiderMotor.StandUpOffsetFor(place.kind));
                CasinoStation.Active = place.station;
                Show(Screen_.Casino);
            }
            else if (place.kind == PlaceKind.Cashier)
            {
                if (!place.cashier) return;
                Counter = CashierStation.Watching = place.cashier;
                Show(Screen_.Casino);
            }
            else if (place.IsSeat)
            {
                if (NetSession.SomeoneAt(place.transform.position, 0.45f)) { Say(GameSettings.T("Bu koltuk dolu", "This seat is taken")); return; }
                rider.SitDown(place.transform.position, place.transform.eulerAngles.y, RiderMotor.StandUpOffsetFor(place.kind));
            }
            else if (place.kind == PlaceKind.Heli) { if (HeliReady(heli, HeliSki.Ends().pad)) heli.Board(); }
            else if (place.kind == PlaceKind.Shop) GameMenu.OpenWardrobe();
            else
            {
                atCasinoBar = IsCasinoBar(place, casino);
                Show(place.kind switch
                {
                    PlaceKind.FoodStand => Screen_.Food, PlaceKind.Bar => Screen_.Bar,
                    _ => Screen_.None
                });
            }
        }

        /// <summary>
        /// Pays and starts holding what was bought; a price of nothing needs no money. False
        /// if there isn't enough, or no free hand: then nothing is charged.
        /// </summary>
        public bool Buy(string what, int price, Emote emote)
        {
            if (price > 0 && Wallet.Coins < price)
            {
                Say(GameSettings.T("Paran yetmiyor", "Not enough coins"));
                return false;
            }
            if (!rider.StartEmote(emote))
            {
                Say(GameSettings.T("Önce yaya ol", "On foot only"));
                return false;
            }
            Wallet.Spend(price);
            Say(price > 0 ? GameSettings.T($"{what} alındı  (-{price})", $"{SignTranslations.Localize(what)} bought  (-{price})") : GameSettings.T($"{what} bizden", $"{SignTranslations.Localize(what)} is on the house"));
            return true;
        }

        void EmoteKeys(Keyboard keys)
        {
            if (keys == null || Open != Screen_.None || MapView.IsOpen || PrototypeHud.HelpOpen) return;
            Emote? wanted = keys.jKey.wasPressedThisFrame ? Emote.Beer
                          : keys.uKey.wasPressedThisFrame ? Emote.Cigarette : null;
            if (wanted == null) return;
            if (rider.Emote == wanted) rider.StopEmote();
            else if (!rider.StartEmote(wanted.Value)) Say(GameSettings.T("Önce yaya ol", "On foot only"));
        }

        /// <summary>Converts trick points above <paramref name="paidScore"/> into coins (10 pts = 1 coin), carrying any remainder.</summary>
        public static int ConvertTrickCoins(int score, ref int paidScore)
        {
            if (score < paidScore)
            {
                paidScore = score;
                return 0;
            }
            int coins = (score - paidScore) / 10;
            paidScore += coins * 10;
            return coins;
        }

        /// <summary>Tricks pay: a tenth of their points in play money.</summary>
        void EarnFromTricks()
        {
            if (!rider) return;
            int coins = ConvertTrickCoins(rider.Score, ref RiderMotor.PaidScore);
            if (coins <= 0) return;
            Wallet.Earn(coins);     // the HUD shows every gain under the score
        }
    }
}
