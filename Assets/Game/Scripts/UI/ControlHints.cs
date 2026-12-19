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
        public static string RideDrag => T("F: bırak ve kay  •  Z: hemen var", "F: let go and ski  •  Z: arrive now");
        public static string RideHanging => T("Z veya F: hemen var", "Z or F: arrive now");
        public static string RideCabin => T("Z veya F: hemen var", "Z or F: arrive now");
        public static string HeliSpooling => T("Pervane hızlanıyor...  •  Z veya F: hemen var", "Rotor spinning up...  •  Z or F: arrive now");
        public static string HeliFlight => T("Z veya F: hemen var", "Z or F: arrive now");

        /// <summary>At the foot (or top) of a lift on foot or on skis.</summary>
        public static string Station(string title, bool fromTop) =>
            T($"F: {title} ile {(fromTop ? "aşağı in" : "yukarı çık")}  •  Z: {(fromTop ? "vadiye" : "tepeye")} ışınlan",
              $"F: ride the {title} {(fromTop ? "down" : "up")}  •  Z: teleport {(fromTop ? "to the valley" : "to the top")}");

        public static string Waiting(string title, int seconds) =>
            T($"{title}: {seconds} sn  •  F: vazgeç  •  Z: hemen var",
              $"{title}: {seconds} s  •  F: cancel  •  Z: arrive now");

        public static string WalkingToChair(string title) =>
            T($"{title}  •  F: vazgeç  •  Z: hemen var",
              $"{title}  •  F: cancel  •  Z: arrive now");

        /// <summary>Sitting at a casino table, a café seat or any other seat.</summary>
        public static string SittingPrompt(bool atTable, bool atCafe) =>
            atTable ? T("F: oyun paneli  •  Boşluk: kalk", "F: game panel  •  Space: stand up")
            : atCafe ? T("F: sipariş ver  •  Boşluk: kalk", "F: order  •  Space: stand up") : T("F veya Boşluk: kalk", "F or Space: stand up");

        public static string StopWatching => T("F: izlemeyi bırak", "F: stop watching");
        public static string WatchTable => T("F: oyunu izle", "F: watch the game");
        public static string RinkOnFoot => T("F: buz patenlerini giy", "F: put on ice skates");
        public static string RinkOnSkis => T("Buz pateni sahası  •  E: kayakları çıkar", "Ice rink  •  E: take your skis off");
        public static string Skating => T("Shift + A/D: dön  •  Boşluk: zıpla  •  F: patenleri çıkar", "Shift + A/D: spin  •  Space: jump  •  F: take off the skates");
        public static string IceFoot => T("F: buza tırman", "F: climb the ice");
        public static string IceTop => T("F: iple aşağı in", "F: rope down");
        public static string IceOnSkis => T("Buz duvarı  •  E: kayakları çıkar", "Ice wall  •  E: take your skis off");

        /// <summary>On the ice: what the keys do, or why nothing does.</summary>
        public static string IcePrompt(IceClimb.Phase state, float grip) => state switch
        {
            IceClimb.Phase.Slipping => T("Düşüyorsun!", "Falling!"),
            IceClimb.Phase.ToppingOut => "",
            IceClimb.Phase.RopingDown => T("W: tekrar tırman", "W: climb again"),
            _ => grip < 0.3f ? T("Kolların yoruldu, dinlen", "Arms are burning, rest")
                : T("W A S D: tırman  •  Shift: hızlan  •  F: iple in", "W A S D: climb  •  Shift: faster  •  F: rope down")
        };

        /// <summary>Sitting at the fire: what can be done with the marshmallow right now.</summary>
        public static string FirePrompt(bool holding, float roasted, bool eating) =>
            !holding ? T("F: marşmelov kızart  •  Boşluk: kalk", "F: roast a marshmallow  •  Space: stand up")
            : eating ? T("Afiyet olsun  •  Boşluk: kalk", "Enjoy  •  Space: stand up")
            : roasted < EmoteInfo.GoldenAt * 0.8f ? T("Kızarıyor  •  F: ye  •  Boşluk: kalk", "Roasting  •  F: eat it  •  Space: stand up")
            : roasted < EmoteInfo.GoldenAt * 1.4f ? T("Tam kıvamında!  •  F: ye  •  Boşluk: kalk", "Perfect!  •  F: eat it  •  Space: stand up")
            : roasted < EmoteInfo.BurningAt ? T("Yanmak üzere  •  F: ye  •  Boşluk: kalk", "About to burn  •  F: eat it  •  Space: stand up")
            : T("Yanıyor!  •  F: ye  •  Boşluk: kalk", "It's burning!  •  F: eat it  •  Space: stand up");

        /// <summary>The key that gets off whatever is being ridden or worn, and what it does.</summary>
        public static (string key, string what) GetOff(MoveKind kind)
        {
            switch (kind)
            {
                case MoveKind.Ski: return ("E", T("kayağı çıkar", "take skis off"));
                case MoveKind.Snowboard: return ("B", T("snowboardu çıkar", "take snowboard off"));
                case MoveKind.Atv: return ("V", T("ATV'den in", "get off the ATV"));
                case MoveKind.Car: return ("X", T("arabadan in", "get out of the car"));
                case MoveKind.Snowmobile: return ("Y", T("kar motorundan in", "get off the snowmobile"));
                case MoveKind.Sled: return ("L", T("kızaktan in", "get off the sled"));
                case MoveKind.Horse: return ("P", T("attan in", "get off the horse"));
                default: return ("", "");
            }
        }

        /// <summary>Beside a place that is used on foot, while riding something.</summary>
        public static string GetOffFor(MoveKind kind, string place)
        {
            if (kind == MoveKind.Walk) return "";
            var (key, what) = GetOff(kind);
            return T($"{key}: {what}  •  {place}", $"{key}: {what}  •  {place}");
        }

        /// <summary>Beside a lift station while riding a vehicle, horse or sled.</summary>
        public static string GetOffForLift(MoveKind kind, string lift)
        {
            if (kind == MoveKind.Walk) return "";
            var (key, what) = GetOff(kind);
            return T($"{key}: {what}  •  {lift}", $"{key}: {what}  •  {lift}");
        }

        // ----- the list of controls, opened with H -----
        public static string HelpNote =>
            T("Lifte, koltuğa, dükkâna yaklaş: seçenekler çıkar.  Ok tuşları da çalışır.",
              "Walk up to lifts, seats and shops to use them.  Arrow keys work too.");

        public static (int column, string title, (string, string)[] keys)[] Help => GameSettings.Lang == GameSettings.Language.English ? HelpEn : HelpTr;

        static readonly (int column, string title, (string, string)[] keys)[] HelpTr =
        {
            (0, "HAREKET", new[] { ("W A S D", "Yürü, kay, sür"), ("Shift", "Koş"), ("Boşluk", "Zıpla"), ("R", "Son istasyona dön (puan korunur)") }),
            (0, "GEZİNME", new[] { ("M", "Harita / ışınlan (puan korunur)"), ("1 - 9", "İstasyona git (puan korunur)"),
                                   ("H / Esc", "Kapat / duraklat, ayarlar") }),
            (0, "KAYAK VE SÜRÜŞ", new[] { ("W · S", "Hızlan, çömel / fren"), ("A · D", "Dönüş, direksiyon") }),
            (1, "TAKIM VE BİNEK (dururken)", new[] { ("E · B", "Kayak · snowboard giy / çıkar"), ("N", "Taşıma: elde / omuzda / sırtta / gizli · kayakta: batonları bırak / al"),
                                                     ("V · F", "Araç çarkı · uçuş çarkı (tekrar bas: sıradaki)"),
                                                     ("X Y L P", "Araba · kar motoru · kızak · at (doğrudan)") }),
            (1, "HAVADA VE RAYDA", new[] { ("O", "Kayakla kanat aç / kapat"), ("I", "Wingsuit · Shift: roket · Boşluk: paraşüt"), ("Shift + W S / Q", "Takla / tutuş (Q + yön)"), ("E", "Havada stil (E + yön): Spread Eagle, Daffy…"), ("A D · Boşluk", "Rayda çevir · atla") }),
            (2, "ÇARŞI VE LİFT", new[] { ("F", "Kullan, otur, lifte bin, heli çağır (yoksa uçuş çarkı)"), ("Z · P", "Liftte: ışınlan · görünüm · helide Z: zirve, F: üs"), ("Shift", "Lift ve heliyi hızlandır"),
                                         ("J · U", "İçki · sigara (her yerde)") }),
            (2, "KAMERA VE DÜNYA", new[] { ("Fare", "Sürükle: etrafa bak"), ("Tekerlek", "Yaklaş / uzaklaş"), ("C · F5", "Ortala · birinci şahıs"),
                                           ("T · G", "Günün saati · hava durumu"), ("K · Tab", "Karakter · işaret koy"),
                                           ("F2 · F3 · F6", "Oturum işareti · dön · hayalet") })
        };

        /// <summary>Compact bottom-left HUD corner hints (all keys match Help).</summary>
        public static (string key, string label)[] HudHints => GameSettings.Lang == GameSettings.Language.English ? HudHintsEn : HudHintsTr;

        static readonly (string key, string label)[] HudHintsTr =
        {
            ("V", "Araç çarkı"), ("F", "Uçuş çarkı"), ("H", "Kontroller"), ("M", "Harita"), ("Esc", "Menü")
        };

        /// <summary>Compact bottom-left HUD corner hints when a gamepad is active.</summary>
        public static (string key, string label)[] PadHudHints => GameSettings.Lang == GameSettings.Language.English ? PadHudHintsEn : PadHudHintsTr;

        static readonly (string key, string label)[] PadHudHintsTr =
        {
            ("Start", "Menü"), ("Select", "İstasyon"), ("LB + Yön", "Çarklar")
        };

        /// <summary>The pad's controls: a fourth column, shown only while a pad is plugged in.</summary>
        public static (int column, string title, (string, string)[] keys)[] PadHelp => GameSettings.Lang == GameSettings.Language.English ? PadHelpEn : PadHelpTr;

        static readonly (int column, string title, (string, string)[] keys)[] PadHelpTr =
        {
            (3, "OYUN KOLU", new[] { ("Sol çubuk · Sağ çubuk", "Hareket · bakış"), ("A · B", "Zıpla · kullan / geri"),
                                     ("X · Y", "Kayak (havada: stil) · snowboard"), ("LB · RB", "Koş, hızlandır · tutuş"),
                                     ("Yön tuşları", "ATV, kar motoru, araba, taşıma şekli"),
                                     ("LB + yön tuşları", "Çarklar: yukarı araç, aşağı uçuş"),
                                     ("RB + yön tuşları", "Kızak · at · kanat · wingsuit"), ("Sağ çubuk tık", "İşaret koy (haritada: X)"),
                                     ("Start · Select", "Duraklat · istasyona dön") })
        };
        static readonly (int column, string title, (string, string)[] keys)[] HelpEn =
        {
            (0, "MOVEMENT", new[] { ("W A S D", "Walk, ski, drive"), ("Shift", "Run"), ("Space", "Jump"), ("R", "Back to the last station (score kept)") }),
            (0, "GETTING AROUND", new[] { ("M", "Map / teleport (score kept)"), ("1 - 9", "Go to a station (score kept)"),
                                          ("H / Esc", "Close / pause, settings") }),
            (0, "SKIING AND RIDING", new[] { ("W · S", "Speed up, crouch / brake"), ("A · D", "Turn, steer") }),
            (1, "GEAR AND RIDES (standing)", new[] { ("E · B", "Put on / take off skis · snowboard"), ("N", "Carry: hand / shoulder / back / hidden · on skis: drop / take poles"),
                                                     ("V · F", "Vehicle wheel · flight wheel (press again: next)"),
                                                     ("X Y L P", "Car · snowmobile · sled · horse (direct)") }),
            (1, "IN THE AIR AND ON RAILS", new[] { ("O", "Open / close ski wings"), ("I", "Wingsuit · Shift: rocket · Space: parachute"), ("Shift + W S / Q", "Flip / grab (Q + direction)"), ("E", "Style in the air (E + direction): Daffy…"), ("A D · Space", "Spin on rail · jump") }),
            (2, "VILLAGE AND LIFT", new[] { ("F", "Use, sit, board a lift, call the heli (otherwise the flight wheel)"), ("Z · P", "On a lift: teleport · view · in the heli Z: summit, F: base"), ("Shift", "Speed up lift and heli"),
                                            ("J · U", "Drink · cigarette (anywhere)") }),
            (2, "CAMERA AND WORLD", new[] { ("Mouse", "Drag: look around"), ("Wheel", "Zoom in / out"), ("C · F5", "Centre · first person"),
                                            ("T · G", "Time of day · weather"), ("K · Tab", "Character · place a marker"),
                                            ("F2 · F3 · F6", "Session marker · turn · ghost") })
        };

        static readonly (string key, string label)[] HudHintsEn =
        {
            ("V", "Vehicle wheel"), ("F", "Flight wheel"), ("H", "Controls"), ("M", "Map"), ("Esc", "Menu")
        };

        static readonly (string key, string label)[] PadHudHintsEn =
        {
            ("Start", "Menu"), ("Select", "Station"), ("LB + Dir", "Wheels")
        };

        static readonly (int column, string title, (string, string)[] keys)[] PadHelpEn =
        {
            (3, "GAMEPAD", new[] { ("Left stick · Right stick", "Move · look"), ("A · B", "Jump · use / back"),
                                   ("X · Y", "Skis (in the air: style) · snowboard"), ("LB · RB", "Run, speed up · grab"),
                                   ("D-pad", "ATV, snowmobile, car, carry style"),
                                   ("LB + D-pad", "Wheels: up vehicle, down flight"),
                                   ("RB + D-pad", "Sled · horse · wings · wingsuit"), ("Right stick click", "Place a marker (on the map: X)"),
                                   ("Start · Select", "Pause · back to station") })
        };

        static string T(string turkish, string english) => GameSettings.T(turkish, english);
    }
}
