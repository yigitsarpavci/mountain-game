using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mountain
{
    /// <summary>
    /// Turkish to English for the words on signs, boards and place names. Words are matched whole,
    /// case-insensitively, and the case of the original is kept (SİYAH becomes BLACK, Siyah Black).
    /// Proper names (Akdoruk, Karadoruk, ...) are not in the list, so they stay.
    /// </summary>
    public static class SignTranslations
    {
        static readonly CultureInfo Tr = new("tr-TR");

        // Longest phrases first is handled below; order here does not matter.
        static readonly (string tr, string en)[] Pairs =
        {
            // places and shops
            ("taşköy", "Stone Village"), ("gündoğdu", "Sunrise"), ("zirve köyü", "Summit Village"), ("çarşı", "Market"),
            ("kar kafe", "Snow Cafe"), ("kar kafe masası", "Snow Cafe table"), ("kaya spor", "Rock Sports"), ("ocakbaşı", "The Hearth"), ("club flamingo", "Club Flamingo"), ("bar flamingo", "Bar Flamingo"), ("börek", "Pastry"), ("taş han", "Stone Inn"), ("şömine", "Fireplace"),
            ("bar flamingo", "Flamingo Bar"), ("kıvılcım", "Spark"), ("dağ tekstili", "Mountain Textiles"),
            ("termal giyim", "Thermal Wear"), ("taşköy kuaför", "Stone Village Barber"), ("dağ eczanesi", "Mountain Pharmacy"),
            ("kayıp eşya ofisi", "Lost & Found"), ("masaj & spa", "Massage & Spa"), ("sporcu masajı", "Sports Massage"),
            ("otel taşköy", "Hotel Stone Village"), ("otel zirve", "Hotel Summit"), ("doruk spor", "Peak Sports"), ("tost", "Toast"), ("konaklama", "Lodging"), ("kahvaltı", "Breakfast"),
            ("börek fırını", "Pastry Bakery"), ("kutup pizza", "Polar Pizza"), ("taş fırın", "Stone Oven"),
            ("paket servis", "Takeaway"), ("skipass gişesi", "Ski Pass Office"), ("günlük", "Daily"),
            ("haftalık", "Weekly"), ("sezonluk", "Seasonal"), ("termal hamam", "Thermal Bath"),
            ("buhar odası", "Steam Room"), ("hediyelik eşya", "Souvenirs"), ("taşköy hatıraları", "Stone Village Keepsakes"),
            ("dağ kurtarma", "Mountain Rescue"), ("acil dağ kurtarma", "Emergency Mountain Rescue"),
            ("acil durum", "Emergency"), ("acil", "Emergency"), ("sıcak çikolata", "Hot Chocolate"),
            ("kayak", "Ski"), ("mont", "Jackets"), ("takım", "Gear"), ("karaoke", "Karaoke"),
            ("canlı müzik", "Live Music"), ("saç", "Hair"), ("bakım", "Care"), ("ilk yardım", "First Aid"),
            ("güneş koruyucu", "Sunscreen"), ("her gün", "Every day"), ("sauna", "Sauna"),
            ("kumarhane barı", "Casino bar"), ("kumarhane", "CASINO"), ("şanslı ayı", "LUCKY BEAR"),
            ("yalnızca oyun parası", "play money only"), ("hoş geldiniz", "Welcome"),
            ("yalnızca oyun parası ile oynanır", "Played with play money only"),
            ("dört makine", "four machines"), ("dört şans", "four chances"),
            ("büyük ödül", "top prize"), ("rulet masası", "Roulette table"), ("blackjack masası", "Blackjack table"),
            ("poker masası", "Poker table"), ("sigorta", "INSURANCE"), ("kasa", "CASHIER"),
            ("fiş al / bozdur", "BUY / CASH OUT CHIPS"), ("çift", "EVEN"), ("tek", "ODD"),
            ("kırmızı", "Red"), ("siyah", "Black"), ("mavi", "Blue"), ("kolay", "Easy"), ("orta", "Moderate"),
            ("zor", "Hard"), ("park", "Park"), ("atlayışlar", "Jumps"), ("bağlantı yolu", "Link road"),
            ("bağlantısı", "Link"), ("bağlantı", "Link"), ("yolu", "Road"), ("geçişi", "Crossing"),
            ("m kaldı", "m left"), ("kaldı", "left"),
            ("büfe", "Snack Bar"), ("sosis", "Sausage"), ("buz pisti", "ICE RINK"),
            ("ateş başı", "Fire pit"), ("bank", "Bench"), ("bankı", "Bench"), ("manzara bankı", "Viewpoint Bench"),
            ("zirve bankı", "Summit Bench"), ("güney bankı", "South Bench"),
            ("zirve büfesi", "SUMMIT SNACK BAR"), ("sıcak çay", "Hot tea"), ("salep", "Salep"),
            ("sıcak içecek", "Hot drinks"), ("dinlenme", "Rest area"), ("pist danışma", "Piste info"),
            ("yayla dağ evi", "MEADOW MOUNTAIN HUT"), ("yayla bankı", "Meadow Bench"),
            ("sarp kurtarma", "STEEP RIDGE RESCUE"), ("sarp bankı", "Steep Ridge Bench"), ("zirve istasyonu", "Summit Station"),
            ("sarp zirve bilgi", "STEEP RIDGE INFO"), ("yayla bilgi panosu", "MEADOW INFO BOARD"),
            ("zirve bilgi panosu", "SUMMIT INFO BOARD"), ("pist haritası", "PISTE MAP"), ("zirve", "Summit"),
            ("rakım", "Altitude"), ("kar", "Snow"), ("sıcaklık", "Temperature"), ("rüzgar", "Wind"),
            ("km/s", "km/h"), ("tüm pistler ve liftler açık", "All pistes and lifts open"),
            ("dik yamaçlara dikkat", "Watch the steep slopes"), ("zirve çıkışı", "Summit exit"),
            ("boğaz pisti: kolay iniş", "Boğaz run: easy descent"), ("diğerleri ileri düzey", "The others are advanced"),
            ("geçit pisti: en kolay iniş", "Geçit run: easiest descent"),
            ("karakış ve kuzey duvarı: yalnız uzmanlar", "Karakış and Kuzey Duvarı: experts only"),
            ("heli-ski", "HELI-SKI"), ("biniş: f", "Board: F"), ("biniş", "Board"),
            ("ray parkı", "RAIL PARK"), ("dönüş: a / d", "Turn: A / D"), ("atlama: boşluk", "Jump: Space"),
            ("duvardan duvara", "Wall to wall"), ("halfpipe", "HALFPIPE"),
            ("vadiye iniş", "Down to the valley"), ("son durak", "Last stop"),
            ("tabak lifti", "Platter lift"), ("ip lifti", "Rope tow"), ("telesiyej", "Chairlift"),
            ("gondol", "Gondola"), ("batı", "West"), ("güney", "South"), ("acemi ipi", "Beginner Rope Tow"),
            ("acemi", "Beginner"),
            ("vadi istasyonu", "Valley Station"), ("orta istasyon", "Mid Station"), ("alt istasyon", "Lower Station"),
            ("istasyon", "Station"), ("vadi", "Valley"), ("üst", "Upper"), ("alt", "Lower"),
            // Gündoğdu
            ("yayla", "Meadow"), ("sarp", "Steep"), ("kurt boğazı", "Wolf Gorge"), ("dereboyu", "Creekside"), ("çamlık", "Pinewood"),
            ("gözcü", "Lookout"), ("eski", "Old"), ("kuytu", "Hidden"), ("köy yolu", "Village Road"), ("bağlantısı", "Link"),
            ("ulu orman", "Great Forest"), ("çayır", "Grassland"), ("köprü", "Bridge"), ("çocuk", "Children's"), ("köyler", "Villages"),
            ("slalomu", "Slalom"), ("dev slalomu", "Giant Slalom"),
            // hazards
            ("yavaş", "SLOW"), ("pist dışı", "OFF-PISTE"), ("çığ tehlikesi", "AVALANCHE DANGER"),
            ("çığ bölgesi", "AVALANCHE ZONE"), ("pist kapalı", "PISTE CLOSED"), ("çığ riski", "Avalanche risk"),
            ("uçurum", "Cliff"),
            ("kuzgun", "Raven"), ("zirve gondolu", "Zirve Gondola"), ("gondolu", "Gondola"), ("balkonu", "Balcony"), ("kaya", "Rock"), ("kara telesiyej", "Black Chairlift"), ("yuva", "Nest"), ("dere", "Creek"), ("uzun", "Long"), ("duvar", "Wall"), ("heli noktası", "HELI POINT"), ("helikopter pisti", "Helipad"),
            ("heli-ski iniş", "Heli-Ski Drop"), ("helikopter kalkış noktası", "Helicopter take-off point"),
            ("belirgin", "Considerable"), ("yüksek", "High"), ("yüksek çığ tehlikesi!", "High avalanche danger!"),
            ("üst pist dışı kesinlikle kapalı", "Upper off-piste is strictly closed"),
            ("dik yamaçlarda dikkatli olun", "Be careful on steep slopes"),
            ("pist dışına çıkmayın", "Stay on the piste"), ("rüzgar birikintilerine dikkat", "Watch for wind slabs"),
            ("işaretli pistlerde kalın", "Stay on marked pistes"),
            ("görüş düşük", "Low visibility"), ("taze kar birikimi", "Fresh snow build-up"),
            ("pist dışı kapalıdır", "Off-piste is closed"),
            // Zirve map generic names
            ("kayası", "Rock"), ("eşiği", "Edge"), ("sekisi", "Ledge"), ("çanağı", "Bowl"), ("kırığı", "Break"),
            ("duvarı", "Wall"), ("uçurumu", "Cliff"), ("kuluvar", "Couloir"), ("büyük", "Big"), ("toz kar bandı", "Powder Band"),
            ("çıkıntısı", "Ledge"), ("heli", "Heli"), ("kartal", "Eagle"), ("yuvası", "Nest"), ("gökyüzü", "Sky"),
            ("güneş", "Sun"), ("orman", "Forest"), ("doruk", "Peak"), ("ayı deresi", "Bear Creek"),
            ("çığ yolu", "Avalanche Run"), ("çığ", "Avalanche"), ("geçit", "Pass"), ("karakış", "Deep Winter"),
            ("kuzey duvarı", "North Wall"), ("boğaz", "Gorge"), ("boğaz telesiyej", "Gorge Chairlift"),
            ("boğaz dev slalomu", "Gorge Giant Slalom"), ("süper-g", "Super-G"), ("zirve dağı", "Summit Mountain"),
            ("şahin", "Falcon"), ("kapalı", "CLOSED"), ("oyuncu", "Player"), ("kayak okulu", "Ski School"), ("kayak ve snowboard dersleri", "Ski and Snowboard Lessons"), ("uykucu panda hostel", "Sleepy Panda Hostel"), ("ekonomik konaklama", "Budget Lodging"), ("her gün 09.00 - 17.00", "Every day 09.00 - 17.00"), ("her gün 07.00'den itibaren", "Every day from 07.00"), ("kar kafe", "Snow Cafe"), ("kayak • mont • takım", "Skis • Jackets • Gear"), ("yalnız", "only"), ("uzmanlar", "experts"), ("açık", "open"), ("tüm", "all"), ("ileri düzey", "advanced"), ("kolay iniş", "easy descent"), ("mehana", "Mehana"), ("börek", "Pastries"),  ("vadi slalomu", "Valley Slalom"), ("çıkışı", "Exit"), ("kuzey", "North"), ("batı yolu", "West Road"), ("deresi", "Creek"), ("yolu", "Road"), ("klasik", "Classic"), ("hız şeridi", "Speed Stripe"), ("gün batımı", "Sunset"), ("zirveler", "Peaks"), ("prizma", "Prism"), ("eş yükselti", "Contour Lines"), ("alev", "Flame"), ("ceviz", "Walnut"), ("karbon", "Carbon"), ("boya sıçraması", "Paint Splash"), ("büyük dalga", "Great Wave"), ("kutup ışıkları", "Northern Lights"), ("kar kamuflajı", "Snow Camo"), ("altın damalı", "Gold Checks"), ("standart takım", "Standard Kit"), ("gece mavisi", "Midnight Blue"), ("karanlık orman", "Dark Forest"), ("kar leoparı", "Snow Leopard"), ("kızıl ayı", "Red Bear"), ("retro 80'ler", "Retro 80s"), ("altın madalya", "Gold Medal"), ("buz mavisi", "Ice Blue"), ("mandalina", "Tangerine"), ("lavanta", "Lavender"), ("çam ve krem", "Pine & Cream"), ("gece siyahı", "Night Black"), ("neon limon", "Neon Lime"), ("bordo klasik", "Burgundy Classic"), ("okyanus", "Ocean"), ("buzul pembesi", "Glacier Pink"),  ("teleferik", "Gondola"), ("masası", "table"), ("masa", "table"), ("kar parası", "snow coins"), ("bira", "Beer"), ("sıcak şarap", "Mulled Wine"), ("rakiya", "Rakia"), ("limonata", "Lemonade"),
            ("çay", "Tea"), ("elmalı turta", "Apple Pie"), ("sosisli", "Hot Dog"), ("sıcak mısır", "Hot Corn"), ("gözleme", "Gozleme"),
            ("ücretsiz", "free"), ("şezlongu", "Deck Chair"), ("ocakbaşı güneş şezlongu", "Hearth Sun Lounger"),
            ("köy güneş şezlongu", "Village Sun Lounger"), ("kar kafe şezlongu", "Snow Cafe Lounger"),
            ("yayla şezlongu", "Meadow Lounger"), ("zirve şezlongu", "Summit Lounger"),
            ("kuzey çanağı heli noktası", "North Bowl Heli Point"), ("güney çanağı heli noktası", "South Bowl Heli Point"),
            ("ateş başı", "Fire pit"), ("kayak yolu", "Ski Road"), ("(başlangıç)", "(start)"), ("başlangıç", "start"),
            ("(üst istasyon)", "(top station)"), ("üst istasyon", "top station"), ("ayı", "Bear"), ("kiraz", "Cherry"), ("çan", "Bell"), ("limon", "Lemon"), ("erik", "Plum"),
            ("karpuz", "Melon"), ("yıldız", "Star"), ("çam", "Pine"), ("kurt", "Wolf"), ("iz", "Track"), ("fener", "Lantern"),
            ("sandık", "Chest"), ("yeti", "Yeti"), ("buzul", "Glacier"), ("buz", "Ice"), ("sıcak", "Hot"),
        };

        static Dictionary<string, string> map;
        static Regex words;

        static void Init()
        {
            if (map != null) return;
            map = new Dictionary<string, string>();
            foreach (var (tr, en) in Pairs) map[tr] = en;
            var keys = new List<string>(map.Keys);
            keys.Sort((a, b) => b.Length.CompareTo(a.Length));
            var sb = new StringBuilder();
            foreach (var k in keys) { if (sb.Length > 0) sb.Append('|'); sb.Append(Regex.Escape(k)); }
            words = new Regex(@"(?<![\p{L}\d])(" + sb + @")(?![\p{L}\d])", RegexOptions.CultureInvariant);
        }

        /// <summary>The English for a Turkish sign text; text with nothing to translate comes back as it is.</summary>
        public static string English(string turkish)
        {
            if (string.IsNullOrEmpty(turkish)) return turkish;
            Init();
            string lower = turkish.ToLower(Tr);   // same length as the original, so offsets line up
            var sb = new StringBuilder();
            int at = 0;
            foreach (Match m in words.Matches(lower))
            {
                sb.Append(turkish, at, m.Index - at);
                sb.Append(CaseLike(turkish, m.Index, m.Length, map[m.Value]));
                at = m.Index + m.Length;
            }
            sb.Append(turkish, at, turkish.Length - at);
            return sb.ToString().Replace("km/h KB", "km/h NW").Replace("km/h B\n", "km/h W\n").Replace("km/h B", "km/h W");
        }

        /// <summary>The text for the language the player chose (use for names and labels the game stores in Turkish).</summary>
        public static string Localize(string turkish) =>
            GameSettings.Lang == GameSettings.Language.English ? English(turkish) : turkish;

        static string CaseLike(string original, int index, int length, string english)
        {
            bool anyLower = false, anyUpper = false;
            for (int i = index; i < index + length; i++)
            {
                if (char.IsLower(original[i])) anyLower = true;
                else if (char.IsUpper(original[i])) anyUpper = true;
            }
            if (anyUpper && !anyLower && length > 1) return english.ToUpperInvariant();
            if (anyLower && !anyUpper) return char.ToLowerInvariant(english[0]) + english.Substring(1);
            return english;
        }
    }
}
