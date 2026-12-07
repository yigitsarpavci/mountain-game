namespace Mountain
{
    /// <summary>
    /// The words that explain the keys: the list of controls (H, or from the pause menu) and the
    /// prompts that appear beside lifts, seats and places.
    /// </summary>
    public static class ControlHints
    {
        public const int Columns = 4;
        // ----- the words that go with the lifts, the helicopter and the places in the village -----
        // A line is "keys: what they do", lines are parted by two spaces, a dot and two spaces.
        public const string RideDrag = "F: bırak ve kay  •  Z: hemen var";
        public const string RideHanging = "Z veya F: hemen var";
        public const string RideCabin = "Z veya F: hemen var";
        public const string HeliSpooling = "Pervane hızlanıyor...  •  Z veya F: hemen var";
        public const string HeliFlight = "Z veya F: hemen var";

        /// <summary>At the foot (or top) of a lift on foot or on skis.</summary>
        public static string Station(string title, bool fromTop) =>
            $"F: {title} ile {(fromTop ? "aşağı in" : "yukarı çık")}  •  Z: {(fromTop ? "vadiye" : "tepeye")} ışınlan";

        public static string Waiting(string title, int seconds) =>
            $"{title}: sıradaki {seconds} saniye sonra geliyor  •  F: vazgeç  •  Z: beklemeden ışınlan";

        public static string WalkingToChair(string title) =>
            $"{title}: biniş yerine geçiliyor  •  F: vazgeç  •  Z: beklemeden ışınlan";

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
            return $"{key}: {what}  •  {place} için yaya olmalısınız";
        }

        /// <summary>Beside a lift station while riding a vehicle, horse or sled.</summary>
        public static string GetOffForLift(MoveKind kind, string lift)
        {
            if (kind == MoveKind.Walk) return "";
            var (key, what) = GetOff(kind);
            return $"{key}: {what}  •  {lift} yalnızca yaya veya kayakla kullanılır";
        }

        // ----- the list of controls, opened with H -----
        public const string HelpNote =
            "Lift, koltuk ve mekân seçenekleri yanlarına geldiğinizde belirir.  Ok tuşları W A S D yerine kullanılabilir.";

        public static readonly (int column, string title, (string, string)[] keys)[] Help =
        {
            (0, "HAREKET", new[] { ("W A S D", "Yürü, kay, sür"), ("Shift", "Koş"), ("Boşluk", "Zıpla"), ("R", "Son istasyona dön (puan korunur)") }),
            (0, "GEZİNME", new[] { ("M", "Harita / ışınlan (puan korunur)"), ("1 - 9", "İstasyona git (puan korunur)"),
                                   ("H / Esc", "Kapat / duraklat, ayarlar") }),
            (0, "KAYAK VE SÜRÜŞ", new[] { ("W · S", "Hızlan, çömel / fren"), ("A · D", "Dönüş, direksiyon") }),
            (1, "TAKIM VE BİNEK (dururken)", new[] { ("E", "Kayak giy / çıkar"), ("B", "Snowboard giy / çıkar"), ("N", "Taşıma: elde / sırtta / gizli"),
                                                     ("V X Y", "ATV / araba / kar motoru"), ("L", "Kızak"), ("P", "At (Shift: dörtnal)") }),
            (1, "HAVADA VE RAYDA", new[] { ("O", "Kayakla kanat aç / kapat"), ("I", "Wingsuit · Shift: roket · Boşluk: paraşüt"), ("Shift + W S / Q", "Takla / tutuş"), ("A D · Boşluk", "Rayda çevir · atla") }),
            (2, "ÇARŞI VE LİFT", new[] { ("F", "Kullan, otur, lifte bin"), ("Z · P", "Liftte: ışınlan · görünüm"), ("Shift", "Lift ve heliyi hızlandır"),
                                         ("J · U", "İçki · sigara (her yerde)") }),
            (2, "KAMERA VE DÜNYA", new[] { ("Fare", "Sürükle: etrafa bak"), ("Tekerlek", "Yaklaş / uzaklaş"), ("C · F5", "Ortala · birinci şahıs"),
                                           ("T · G", "Günün saati · hava durumu"), ("K · Tab", "Karakter · işaret koy") })
        };

        /// <summary>The pad's controls: a fourth column, shown only while a pad is plugged in.</summary>
        public static readonly (int column, string title, (string, string)[] keys)[] PadHelp =
        {
            (3, "OYUN KOLU", new[] { ("Sol çubuk · Sağ çubuk", "Hareket · bakış"), ("A · B", "Zıpla · kullan / geri"),
                                     ("X · Y", "Kayak · snowboard"), ("LB · RB", "Koş, hızlandır · tutuş"),
                                     ("Yön tuşları", "ATV, kar motoru, araba, taşıma şekli"),
                                     ("RB + yön tuşları", "Kızak · at · kanat · wingsuit"), ("Sağ çubuk tık", "İşaret koy (haritada: X)"),
                                     ("Start · Select", "Duraklat · istasyona dön") })
        };
    }
}
