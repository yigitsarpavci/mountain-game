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
        public enum Screen_ { None, Cafe, Food, Bar, Casino, Shop }

        public RiderMotor rider;
        public HeliSki heli;

        public static bool MenuOpen { get; private set; }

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
        int lastScore;

        /// <summary>The cashier's window being used, if any.</summary>
        public CashierStation Counter { get; private set; }

        void Start()
        {
            places = FindObjectsByType<Interactable>(FindObjectsInactive.Exclude);
            casino = FindAnyObjectByType<CasinoFloor>();
            games = GetComponent<CasinoMenu>();
            Wallet.CashOut();           // chips never leave the casino
        }

        void OnDisable()
        {
            MenuOpen = false;
            CasinoStation.Active = null;
            CashierStation.Watching = null;
        }

        /// <summary>Chips are for the casino only: leaving with some, they are cashed out.</summary>
        void WatchTheDoor()
        {
            if (!casino || !casino.room) return;
            bool inside = casino.room.Contains(rider.transform.position, 0.3f);
            if (inCasino && !inside && Wallet.Chips > 0) Say($"Çıkarken fişlerin bozduruldu: +{Wallet.CashOut():N0}");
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
            // Standing up from a table leaves the game.
            if (CasinoStation.Active && !rider.Sitting)
            {
                CasinoStation.Active = null;
                if (Open == Screen_.Casino) Show(Screen_.None);
            }
            var keys = Keyboard.current;
            var pad = Gamepad.current;
            bool use = (keys != null && keys.fKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            bool close = (keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);

            EmoteKeys(keys);

            if (heli && heli.Flying)
            {
                Prompt = heli.Prompt;
                return;
            }

            if (Open != Screen_.None)
            {
                Prompt = "";
                bool walkedOff = Counter && (rider.transform.position - Counter.yours.position).sqrMagnitude > 9f;
                if (use || close || walkedOff || MapView.IsOpen) Show(Screen_.None);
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
            if (Nearby != promptFor)
            {
                promptFor = Nearby;
                placePrompt = PromptAt(Nearby, IsCasinoBar(Nearby, casino));
            }
            Prompt = placePrompt;
            if (use) Use(Nearby);
        }

        /// <summary>What walking up to a place offers.</summary>
        public static string PromptAt(Interactable place, bool casinoBar) => place.kind switch
        {
            PlaceKind.Seat or PlaceKind.CafeSeat => $"F: {place.title} (otur)",
            PlaceKind.FoodStand => $"F: {place.title} (ayaküstü bir şeyler al)",
            PlaceKind.Bar => casinoBar ? $"F: {place.title} (ücretsiz içki al)" : $"F: {place.title} (bir şey iç)",
            PlaceKind.CasinoSeat => $"F: {place.title} (otur ve oyna)",
            PlaceKind.Cashier => "F: Kasa (fiş al / bozdur)",
            PlaceKind.Heli => "F: helikoptere bin (heli-ski: pist dışı zirveye)",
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
                rider.SitDown(place.transform.position, place.transform.eulerAngles.y);
                CasinoStation.Active = place.station;
                Show(Screen_.Casino);
            }
            else if (place.kind == PlaceKind.Cashier)
            {
                Counter = CashierStation.Watching = place.cashier;
                Show(Screen_.Casino);
            }
            else if (place.IsSeat) rider.SitDown(place.transform.position, place.transform.eulerAngles.y);
            else if (place.kind == PlaceKind.Heli) { if (heli) heli.Board(); }
            else
            {
                atCasinoBar = IsCasinoBar(place, casino);
                Show(place.kind switch
                {
                    PlaceKind.FoodStand => Screen_.Food, PlaceKind.Bar => Screen_.Bar,
                    _ => Screen_.Shop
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
                Say("Yeterli kar paran yok. Biraz numara yapıp kazanabilirsin.");
                return false;
            }
            if (!rider.StartEmote(emote))
            {
                Say("Bunun için yürüyor ya da oturuyor olmalısın.");
                return false;
            }
            Wallet.Spend(price);
            Say(price > 0 ? $"{what} alındı  (-{price})" : $"{what} ikramımız  (ücretsiz)");
            return true;
        }

        void EmoteKeys(Keyboard keys)
        {
            if (keys == null || Open != Screen_.None || MapView.IsOpen) return;
            Emote? wanted = keys.jKey.wasPressedThisFrame ? Emote.Beer
                          : keys.uKey.wasPressedThisFrame ? Emote.Cigarette : null;
            if (wanted == null) return;
            if (rider.Emote == wanted) rider.StopEmote();
            else if (!rider.StartEmote(wanted.Value)) Say("Bunun için yürüyor ya da oturuyor olmalısın.");
        }

        /// <summary>Tricks pay: a tenth of their points in play money.</summary>
        void EarnFromTricks()
        {
            if (rider.Score > lastScore) Wallet.Earn((rider.Score - lastScore) / 10);
            lastScore = rider.Score;
        }
    }
}
