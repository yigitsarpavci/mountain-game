namespace Mountain
{
    /// <summary>
    /// What the key hints need to know about the rider. Plain data, so that which keys are
    /// worth showing can be decided (and tested) without a scene.
    /// </summary>
    public struct HintState
    {
        public MoveKind Kind;
        /// <summary>Skis or board carried in the hand (Walk = nothing).</summary>
        public MoveKind StoredGear;
        public bool Grounded, Grinding, WingOpen, Crashed, Carried, Sitting, Indoors, InVillage;
        /// <summary>Slow enough, and on the ground, to put gear on or take it off, or to get on or off a ride.</summary>
        public bool CanChangeRide;
        /// <summary>Metres per second.</summary>
        public float Speed;
    }

    /// <summary>
    /// Every key hint the game shows, and the rules for when each one is shown. A key is only
    /// ever offered while it really does something: the list of controls (H) is a short
    /// reference, and the rest appears at the moment it is needed.
    /// </summary>
    public static class ControlHints
    {
        public const int Columns = 3;
        /// <summary>A horse only jumps when it is already running (HorseMode).</summary>
        public const float HorseJumpFrom = 3f;

        // ----- the words that go with the lifts, the helicopter and the places in the village -----
        // A line is "keys: what they do", lines are parted by two spaces, a dot and two spaces.
        public const string RideDrag =
            "P: içeriden / dışarıdan gör  •  Shift: hızlandır  •  fare: sürükleyerek etrafa bak  •  F: bırak ve kay  •  Z: hemen var";
        public const string RideHanging =
            "P: içeriden / dışarıdan gör  •  Shift: hızlandır  •  fare: sürükleyerek etrafa bak  •  Z veya F: hemen var";
        public const string HeliSpooling = "Pervane hızlanıyor...  •  Z veya F: hemen var";
        public const string HeliFlight = "Shift: hızlandır  •  fare: sürükleyerek etrafa bak  •  Z veya F: hemen var";

        /// <summary>At the foot (or top) of a lift on foot or on skis.</summary>
        public static string Station(string title, bool fromTop) =>
            $"F: {title} ile {(fromTop ? "aşağı in" : "yukarı çık")}  •  Z: {(fromTop ? "vadiye" : "tepeye")} ışınlan";

        public static string Waiting(string title, int seconds) =>
            $"{title}: sıradaki {seconds} saniye sonra geliyor  •  F: vazgeç  •  Z: beklemeden ışınlan";

        public static string WalkingToChair(string title) =>
            $"{title}: biniş yerine geçiliyor  •  Z: beklemeden ışınlan";

        /// <summary>Sitting at a casino table, a café seat or any other seat.</summary>
        public static string SittingPrompt(bool atTable, bool atCafe) =>
            atTable ? "F: oyun paneli  •  Boşluk: kalk"
            : atCafe ? "F: sipariş ver  •  Boşluk: kalk" : "F veya Boşluk: kalk";

        /// <summary>The key that gets off whatever is being ridden or worn, and what it does.</summary>
        public static (string key, string what) GetOff(MoveKind kind)
        {
            switch (kind)
            {
                case MoveKind.Ski: return ("E", "kayağı çıkar");
                case MoveKind.Snowboard: return ("B", "snowboardu çıkar");
                case MoveKind.Atv: return ("V", "ATV'den in");
                case MoveKind.Car: return ("X", "arabadan in");
                case MoveKind.Snowmobile: return ("Y", "kar motorundan in");
                case MoveKind.Sled: return ("L", "kızaktan in");
                case MoveKind.Horse: return ("P", "attan in");
                default: return ("", "");
            }
        }

        /// <summary>Beside a place that is used on foot, while riding something.</summary>
        public static string GetOffFor(MoveKind kind, string place)
        {
            if (kind == MoveKind.Walk) return "";
            var (key, what) = GetOff(kind);
            return $"{key}: {what}  •  {place} için yürümen gerekir";
        }

        // ----- the row of keys along the bottom of the screen -----
        static readonly (string, string)[]
            GrindRow = { ("A D", "çevir"), ("Boşluk", "atla") },
            WingGround = { ("W", "hızlan"), ("Boşluk", "havalan (hız gerekir)"), ("O", "kanadı kapat") },
            WingAir = { ("A D", "dön"), ("W", "alçal / hızlan"), ("S", "frenle / süzül"), ("O", "kanadı kapat") },
            AirRow = { ("A D", "dön"), ("Shift + W S", "takla"), ("Q", "tutuş") },
            SkiCore = { ("W", "it / çömel"), ("A D", "carving"), ("S", "fren"), ("Boşluk", "zıpla") },
            SledCore = { ("W", "it / yaslan"), ("A D", "yönlendir"), ("S", "topukla fren") },
            HorseCore = { ("W", "yürüt -> tırıs -> eşkin"), ("Shift", "dörtnal"), ("S", "dizgin / geri") },
            DriveCore = { ("W S", "gaz / fren"), ("A D", "direksiyon") },
            FootRow = { ("W A S D", "yürü"), ("Shift", "koş"), ("E", "kayak giy"), ("B", "snowboard") },
            CarriedSki = { ("W A S D", "yürü"), ("Shift", "koş"), ("E", "kayakları giy"), ("N", "elde / sırtta") },
            CarriedBoard = { ("W A S D", "yürü"), ("Shift", "koş"), ("B", "snowboardu giy"), ("N", "elde / sırtta") },
            IndoorRow = { ("W A S D", "yürü"), ("Shift", "koş") },
            SitRow = { ("Boşluk", "kalk") },
            VillageRow = { ("V", "ATV"), ("X", "araba"), ("Y", "kar motoru"), ("L", "kızak"), ("P", "at"), ("J", "içki"), ("U", "sigara") },
            Empty = new (string, string)[0];

        // Getting off only works nearly standing still, so that key is only offered then.
        static readonly (string, string)[]
            SkiStopped = Plus(SkiCore, "E", "çıkar"),
            SkiFast = Plus(SkiCore, "O", "kanat"),
            BoardStopped = Plus(SkiCore, "B", "çıkar"),
            SledStopped = Plus(SledCore, "L", "in"),
            HorseStopped = Plus(HorseCore, "P", "in"),
            HorseRunning = Plus(HorseCore, "Boşluk", "zıpla"),
            AtvStopped = Plus(DriveCore, "V", "in"),
            CarStopped = Plus(DriveCore, "X", "in"),
            SnowmobileStopped = Plus(DriveCore, "Y", "in");

        static (string, string)[] Plus((string, string)[] core, string key, string action)
        {
            var all = new (string, string)[core.Length + 1];
            core.CopyTo(all, 0);
            all[core.Length] = (key, action);
            return all;
        }

        /// <summary>The keys worth showing right now. Never made new: the lists are shared.</summary>
        public static (string, string)[] Current(HintState s)
        {
            if (s.Crashed || s.Carried) return Empty;
            if (s.Sitting) return SitRow;
            if (s.Grinding) return GrindRow;
            if (s.WingOpen) return s.Grounded ? WingGround : WingAir;
            switch (s.Kind)
            {
                case MoveKind.Ski:
                    if (!s.Grounded) return AirRow;
                    return s.CanChangeRide ? SkiStopped : s.Speed >= RiderMotor.TakeOffSpeed ? SkiFast : SkiCore;
                case MoveKind.Snowboard:
                    if (!s.Grounded) return AirRow;
                    return s.CanChangeRide ? BoardStopped : SkiCore;
                case MoveKind.Sled:
                    if (!s.Grounded) return AirRow;
                    return s.CanChangeRide ? SledStopped : SledCore;
                case MoveKind.Horse:
                    return s.CanChangeRide ? HorseStopped : s.Speed > HorseJumpFrom ? HorseRunning : HorseCore;
                case MoveKind.Atv: return s.CanChangeRide ? AtvStopped : DriveCore;
                case MoveKind.Car: return s.CanChangeRide ? CarStopped : DriveCore;
                case MoveKind.Snowmobile: return s.CanChangeRide ? SnowmobileStopped : DriveCore;
                default:
                    // Nothing is put on or got on indoors.
                    if (s.Indoors) return IndoorRow;
                    return s.StoredGear == MoveKind.Ski ? CarriedSki
                         : s.StoredGear == MoveKind.Snowboard ? CarriedBoard : FootRow;
            }
        }

        /// <summary>A second row, on foot in the village: what can be got on, and the drinks.</summary>
        public static (string, string)[] Village(HintState s) =>
            s.InVillage && s.Kind == MoveKind.Walk && !s.Indoors && !s.Crashed && !s.Carried && !s.Sitting
                ? VillageRow : Empty;

        // ----- the list of controls, opened with H -----
        public const string HelpNote =
            "Gerektiği anda, gereken tuşlar ekranın altında görünür.  Oklar da W A S D gibi çalışır.";

        public static readonly (int column, string title, (string, string)[] keys)[] Help =
        {
            (0, "HAREKET", new[] { ("W A S D", "yürü, kay, sür"), ("Shift", "koş"), ("Boşluk", "zıpla"), ("R", "son istasyona dön (puan korunur)") }),
            (0, "GEZİNME", new[] { ("M", "harita / ışınlan (puan korunur)"), ("1 - 9", "istasyona git (puan korunur)"), ("H / Esc", "bu pencereyi kapat") }),
            (1, "TAKIM VE BİNEK (dururken)", new[] { ("E", "kayak giy / çıkar"), ("B", "snowboard giy / çıkar"), ("V", "ATV"),
                                                     ("X", "araba"), ("Y", "kar motoru"), ("L", "kızak"), ("P", "at (Shift: dörtnal)") }),
            (2, "ÇARŞI VE LİFT", new[] { ("F", "kullan, otur, lifte bin"), ("Z", "lift ve heli için ışınlan"), ("J", "içki"), ("U", "sigara") }),
            (2, "KAMERA VE DÜNYA", new[] { ("Fare", "sürükle: etrafa bak"), ("Tekerlek", "yaklaş / uzaklaş"), ("C", "kamerayı ortala"),
                                           ("T", "günün saati"), ("G", "hava durumu"), ("K", "karakter değiştir") })
        };
    }
}
