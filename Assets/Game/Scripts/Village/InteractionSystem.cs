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
        int lastScore, pendingCoins;
        float lastPayNotice;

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

        void OnDisable()
        {
            MenuOpen = false;
            ClosedByStartFrame = -1;
            CasinoStation.Active = null;
            CashierStation.Watching = null;
        }

        /// <summary>Chips are for the casino only: leaving with some, they are cashed out.</summary>
        void WatchTheDoor()
        {
            if (!casino || !casino.room || !rider) return;
            bool inside = casino.room.Contains(rider.transform.position, 0.3f);
            if (inCasino && !inside && Wallet.Chips > 0) Say($"Çıkarken fişleriniz bozduruldu: +{UiKit.FormatNumber(Wallet.CashOut())}");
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
            var system = FindAnyObjectByType<InteractionSystem>();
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
                Say($"Kasadan hediye: {Wallet.Gift} kar parası");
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
                    Say(atCasino ? "Bu masa dolu" : $"Bu koltuğa {NetSession.NameOf(earlier)} oturdu");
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
            if (GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount) return;
            var keys = Keyboard.current;
            var pad = Gamepad.current;
            bool use = (keys != null && keys.fKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            bool startPressed = pad != null && pad.startButton.wasPressedThisFrame;
            bool close = (keys != null && keys.escapeKey.wasPressedThisFrame) || startPressed;

            EmoteKeys(keys);

            if (heli && heli.Flying)
            {
                Prompt = heli.Prompt;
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

            if (rider.Sitting)
            {
                var seat = Nearby;
                Prompt = ControlHints.SittingPrompt(CasinoStation.Active != null, seat && seat.kind == PlaceKind.CafeSeat);
                if (use)
                {
                    if (CasinoStation.Active) Show(Screen_.Casino);
                    else if (seat && seat.kind == PlaceKind.CafeSeat) Show(Screen_.Cafe);
                    else rider.StandUp();
                }
                return;
            }

            Nearby = FindNearby();
            Prompt = "";
            if (!Nearby)
            {
                Prompt = GetOffPrompt();
                return;
            }
            if (Nearby.kind == PlaceKind.Heli && !HeliReady(heli, HeliSki.Ends().pad))
            {
                Prompt = heli ? "Helikopter piste dönüyor..." : "";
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

        /// <summary>True when the helicopter is parked on the pad and ready to board (not flying out or returning home).</summary>
        public static bool HeliReady(HeliSki heli, Vector3 padPosition) =>
            heli && !heli.Flying && (!heli.craft || (heli.craft.position - padPosition).sqrMagnitude <= 1f);

        /// <summary>What walking up to a place offers.</summary>
        public static string PromptAt(Interactable place, bool casinoBar) => place.kind switch
        {
            PlaceKind.Seat or PlaceKind.CafeSeat => $"F: {place.title} (otur)",
            PlaceKind.FoodStand => $"F: {place.title} (yiyecek ve içecek)",
            PlaceKind.Bar => casinoBar ? $"F: {place.title} (ücretsiz içki al)" : $"F: {place.title} (bir şey iç)",
            PlaceKind.CasinoSeat => $"F: {place.title} (otur ve oyna)",
            PlaceKind.Cashier => "F: Kasa (fiş al / bozdur)",
            PlaceKind.Heli => "F: helikoptere bin (Heli-ski: pist dışı zirve uçuşu)",
            _ => $"F: {place.title} (kıyafetlere bak)"
        };

        /// <summary>The closest thing to do within reach, on foot.</summary>
        public Interactable FindNearby()
        {
            if (places == null || rider.Kind != MoveKind.Walk || rider.Crashed || rider.Carried) return null;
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
                offPrompt = ControlHints.GetOffFor(rider.Kind, place.title);
            }
            return offPrompt;
        }

        public void Use(Interactable place)
        {
            Nearby = place;
            if (place.kind == PlaceKind.CasinoSeat)
            {
                if (!place.station) return;
                bool sharedPoker = place.station.game == CasinoGame.Poker;
                if (!sharedPoker && (NetSession.SomeoneAt(place.transform.position, 0.65f) || PokerNet.StationTaken(place.station)))
                {
                    Say("Bu masa dolu");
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
                if (NetSession.SomeoneAt(place.transform.position, 0.45f)) { Say("Bu koltuk dolu"); return; }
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
                Say("Kar paranız yetersiz. Pistte numara yaparak kazanabilirsiniz.");
                return false;
            }
            if (!rider.StartEmote(emote))
            {
                Say("Bunun için yaya veya oturur durumda olmalısınız.");
                return false;
            }
            Wallet.Spend(price);
            Say(price > 0 ? $"{what} alındı  (-{price})" : $"{what} ikramımız  (ücretsiz)");
            return true;
        }

        void EmoteKeys(Keyboard keys)
        {
            if (keys == null || Open != Screen_.None || MapView.IsOpen || PrototypeHud.HelpOpen) return;
            Emote? wanted = keys.jKey.wasPressedThisFrame ? Emote.Beer
                          : keys.uKey.wasPressedThisFrame ? Emote.Cigarette : null;
            if (wanted == null) return;
            if (rider.Emote == wanted) rider.StopEmote();
            else if (!rider.StartEmote(wanted.Value)) Say("Bunun için yaya veya oturur durumda olmalısınız.");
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
            Wallet.Earn(coins);
            pendingCoins += coins;
            // Said once it adds up, so the payout is seen without flashing on every trick.
            if (pendingCoins >= 5 && Time.unscaledTime - lastPayNotice > 2f)
            {
                Say($"+{pendingCoins} kar parası (puanlarınızın onda biri)");
                pendingCoins = 0;
                lastPayNotice = Time.unscaledTime;
            }
        }
    }
}
