using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// How each map's village is laid out, in the village's own space (+z leads to the lift). One table for the builder,
    /// the lamplight on the snow, the paper map, the people in the street and what stands before the bars.
    /// Taşköy is an old mountain town along a winding lane; Zirve Köyü a modern resort round an open square.
    /// </summary>
    public sealed class VillagePlan
    {
        public readonly struct House
        {
            public readonly string Key, Name, Line;
            public readonly Vector2 At;
            public readonly float Yaw, Width, Depth, Height, Path;
            public readonly Color Wall;
            public House(string key, string name, string line, Vector2 at, float yaw, float width, float depth, float height, Color wall, float path)
            {
                Key = key; Name = name; Line = line; At = at; Yaw = yaw; Width = width; Depth = depth; Height = height; Wall = wall; Path = path;
            }
            /// <summary>A point given in the house's own space (x along its front, y out of it).</summary>
            public Vector2 Out(float x, float y) => At + Turn(new Vector2(x, y), Yaw);
        }

        public readonly struct Spot
        {
            public readonly Vector2 At;
            public readonly float Yaw;
            public Spot(float x, float z, float yaw) { At = new Vector2(x, z); Yaw = yaw; }
            public Spot(Vector2 at, float yaw) { At = at; Yaw = yaw; }
        }

        /// <summary>A piece of street people walk along, and how far to either side of it.</summary>
        public readonly struct Lane
        {
            public readonly Vector2 From, To;
            public readonly float Half;
            public Lane(float x0, float z0, float x1, float z1, float half) { From = new Vector2(x0, z0); To = new Vector2(x1, z1); Half = half; }
        }

        public bool OldTown;
        /// <summary>There is one casino in the resort, and it is not in the old town.</summary>
        public bool HasCasino => !OldTown;
        public House[] Houses;
        public Spot Casino, Stand, FirePit, Rink, Tower, Arch;
        public Lane[] Lanes;
        public Spot[] Lamps, Benches, Racks, DeckRows, Snowmen;
        public const float CasinoHalfDepth = 9f;

        public House Cafe => Find("CafeWall");
        public House Shop => Find("ShopWall");
        public House Bar => Find("BarWall");
        public House Club => Find("ClubWall");

        House Find(string key)
        {
            foreach (var house in Houses) if (house.Key == key) return house;
            return Houses[0];
        }

        public static Vector2 Turn(Vector2 v, float yaw)
        {
            float a = yaw * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c + v.y * s, v.y * c - v.x * s);
        }

        /// <summary>Somewhere in the street: mostly toward its sides, where people stroll. The numbers are three throws of 0..1.</summary>
        public Vector2 Stroll(float along, float lane, float side)
        {
            float whole = 0f;
            foreach (var l in Lanes) whole += Vector2.Distance(l.From, l.To);
            float left = along * whole;
            foreach (var l in Lanes)
            {
                float length = Vector2.Distance(l.From, l.To);
                if (left > length) { left -= length; continue; }
                var way = (l.To - l.From) / length;
                float off = (lane < 0.7f ? Mathf.Lerp(0.3f, 1f, side) * (lane < 0.35f ? -1f : 1f) : Mathf.Lerp(-0.3f, 0.3f, side)) * l.Half;
                return l.From + way * left + new Vector2(way.y, -way.x) * off;
            }
            return Lanes[^1].To;
        }

        static VillagePlan old, resort;
        public static VillagePlan Of(VillageSite site) => Of(site.OldTown);
        public static VillagePlan Of(bool oldTown) => oldTown ? old ??= Old() : resort ??= Resort();

        static VillagePlan Old() => Dress(new VillagePlan
        {
            OldTown = true,
            Houses = new House[]
            {
                new("CafeWall", "KAR KAFE", "Sıcak çikolata • Börek", new Vector2(19f, 22f), -90f, 11f, 8f, 5.6f, new Color(0.9f, 0.76f, 0.53f), 0f),
                new("ShopWall", "KAYA SPOR", "Kayak • Mont • Takım", new Vector2(14.5f, 3f), -96f, 10f, 8f, 5.6f, new Color(0.86f, 0.84f, 0.78f), 3.2f),
                new("BarWall", "OCAKBAŞI", "Après-Ski Bar", new Vector2(-13f, 1f), 95f, 11f, 8f, 5.4f, new Color(0.88f, 0.8f, 0.64f), 3.2f),
                new("ClubWall", "BAR FLAMİNGO", "Karaoke • Canlı Müzik", new Vector2(-13.5f, -12.5f), 84f, 10f, 8f, 5.8f, new Color(0.6f, 0.42f, 0.4f), 3.2f),
                new("SockWall", "KIVILCIM", "Dağ Tekstili • Termal Giyim", new Vector2(13.5f, -9.5f), -84f, 9f, 7.5f, 5.4f, new Color(0.8f, 0.6f, 0.42f), 3.2f),
                new("PharmacyWall", "DAĞ ECZANESİ", "İlk Yardım • Güneş Koruyucu", new Vector2(10.5f, -22f), -74f, 8f, 7f, 5.2f, new Color(0.9f, 0.9f, 0.84f), 3f),
                new("BarberWall", "TAŞKÖY KUAFÖR", "Saç • Bakım", new Vector2(-16f, -25.5f), 70f, 8f, 7f, 5.2f, new Color(0.7f, 0.76f, 0.7f), 3f),
                new("BackHEDİYELİKEŞYA", "HEDİYELİK EŞYA", "Taşköy Hatıraları", new Vector2(5.5f, -34f), -62f, 9f, 7.5f, 5.4f, new Color(0.84f, 0.7f, 0.5f), 3f),
                new("BackBÖREKFIRINI", "BÖREK FIRINI", "Her gün 07.00'den itibaren", new Vector2(-21.5f, -38f), 58f, 9f, 7.5f, 5.4f, new Color(0.86f, 0.68f, 0.44f), 3f),
                new("SchoolWall", "MASAJ & SPA", "Sporcu Masajı • Sauna", new Vector2(-1.5f, -46.5f), -54f, 9f, 7f, 5.2f, new Color(0.74f, 0.8f, 0.66f), 3f),
                new("OfficeWall", "KAYIP EŞYA OFİSİ", "Her gün 09.00 - 17.00", new Vector2(-19.5f, 41f), 98f, 9f, 7f, 5.2f, new Color(0.84f, 0.72f, 0.52f), 3f),
                new("BackOTELTAŞKÖY", "OTEL TAŞKÖY", "Konaklama • Kahvaltı", new Vector2(37f, 30f), -90f, 14f, 9f, 7.8f, new Color(0.82f, 0.72f, 0.56f), 3f),
                new("BackKAYAKOKULU", "KAYAK OKULU", "Kayak ve Snowboard Dersleri", new Vector2(34f, 12.5f), -82f, 9f, 7.5f, 5.4f, new Color(0.6f, 0.7f, 0.78f), 3f),
                new("BackUYKUCUPANDAHOSTEL", "UYKUCU PANDA HOSTEL", "Ekonomik Konaklama", new Vector2(30f, -34f), -60f, 10f, 7.5f, 5.6f, new Color(0.66f, 0.76f, 0.62f), 3f),
                new("BackKUTUPPİZZA", "KUTUP PİZZA", "Taş Fırın • Paket Servis", new Vector2(-44f, 36f), 80f, 10f, 8f, 5.4f, new Color(0.8f, 0.5f, 0.36f), 3f),
                new("BackSKİPASSGİŞESİ", "SKİPASS GİŞESİ", "Günlük • Haftalık • Sezonluk", new Vector2(-36f, 3f), 96f, 9f, 7.5f, 5.4f, new Color(0.78f, 0.78f, 0.76f), 3f),
                new("BackTERMALHAMAM", "TERMAL HAMAM", "Sauna • Buhar Odası", new Vector2(-37f, -14f), 84f, 10f, 8f, 5.4f, new Color(0.82f, 0.78f, 0.7f), 3f),
                new("BackDAĞKURTARMA", "DAĞ KURTARMA", "Acil Durum: 112", new Vector2(-41f, -31f), 66f, 9f, 7.5f, 5.4f, new Color(0.82f, 0.34f, 0.26f), 3f),
                new("BackTAŞHAN", "TAŞ HAN", "Konaklama • Şömine", new Vector2(-19.6f, 22f), 90f, 15f, 10f, 7.8f, new Color(0.86f, 0.78f, 0.64f), 3f),
            },
            Stand = new(-9.5f, 28f, 96f),
            FirePit = new(-1.5f, 33f, 0f),
            Rink = new(31.5f, -12f, 0f),
            Tower = new(17.5f, 42f, -90f),         // the church: its bell tower stands toward the square
            Arch = new(0f, 52f, 180f),
            Lanes = new Lane[]
            {
                new(0f, 50f, -1f, 36f, 7f), new(-2f, 33f, -2f, 11f, 9f), new(0f, 10f, 1f, -4f, 5.2f), new(1f, -4f, -1.5f, -18f, 5.2f),
                new(-1.5f, -18f, -5f, -31f, 4.6f), new(-5f, -31f, -14f, -47f, 4.4f)
            },
            Lamps = new Spot[]
            {
                new(-9.4f, 46f, 0f), new(8.4f, 48f, 0f), new(-11.6f, 34.6f, 0f), new(6.6f, 35f, 0f), new(-11.8f, 9.6f, 0f), new(7.2f, 14.2f, 0f),
                new(-6.6f, -5.8f, 0f), new(8.2f, -3.6f, 0f), new(-7.2f, -19.2f, 0f), new(5.2f, -15.8f, 0f), new(3f, -26.8f, 0f),
                new(-12.6f, -31.4f, 0f), new(-2.6f, -38.8f, 0f), new(-16.4f, -44.4f, 0f), new(-9f, -54f, 0f),
                new(-27f, -9.4f, 0f), new(-29f, -24f, 0f), new(-36f, 45f, 0f), new(27.6f, 21f, 0f), new(27f, 3f, 0f), new(20f, -26f, 0f), new(25.4f, 44f, 0f)
            },
            Benches = new Spot[] { new(-8.6f, 42f, 100f), new(6f, 42f, -90f), new(-6f, -17f, 84f), new(-11f, -35f, 60f) },
            DeckRows = new Spot[] { new(-9.8f, 10.8f, 40f), new(10.6f, 11.8f, -130f) },
            Snowmen = new Spot[] { new(5.8f, 31.5f, 200f), new(-7.4f, -37.6f, 40f) }
        });

        static VillagePlan Resort() => Dress(new VillagePlan
        {
            Houses = new House[]
            {
                new("CafeWall", "KAR KAFE", "Sıcak çikolata • Tost", new Vector2(33f, 16f), -90f, 12f, 8f, 4.8f, new Color(0.9f, 0.76f, 0.53f), 0f),
                new("ShopWall", "DORUK SPOR", "Kayak • Mont • Takım", new Vector2(30f, -8f), -78f, 12f, 8f, 4.8f, new Color(0.24f, 0.42f, 0.54f), 4.6f),
                new("BarWall", "APRÈS LOUNGE", "Après-Ski Bar", new Vector2(-30f, -9f), 78f, 12f, 8f, 4.8f, new Color(0.58f, 0.37f, 0.2f), 4.6f),
                new("ClubWall", "CLUB FLAMİNGO", "Karaoke • Canlı Müzik", new Vector2(-29f, -28f), 60f, 11f, 8f, 5.4f, new Color(0.27f, 0.17f, 0.34f), 4.6f),
                new("SockWall", "KIVILCIM", "Dağ Tekstili • Termal Giyim", new Vector2(29.5f, -27f), -60f, 11f, 8f, 5.4f, new Color(0.5f, 0.12f, 0.2f), 4.6f),
                new("BackOTELPİRİN", "OTEL ZİRVE", "Konaklama • Kahvaltı", new Vector2(0f, -50f), 0f, 30f, 11f, 13.5f, new Color(0.6f, 0.45f, 0.3f), 6f),
                new("PharmacyWall", "DAĞ ECZANESİ", "İlk Yardım • Güneş Koruyucu", new Vector2(24f, 40f), -122f, 9f, 7.5f, 4.6f, new Color(0.92f, 0.93f, 0.88f), 3.6f),
                new("OfficeWall", "KAYIP EŞYA OFİSİ", "Her gün 09.00 - 17.00", new Vector2(-25f, 44f), 124f, 9f, 7.5f, 4.6f, new Color(0.76f, 0.6f, 0.4f), 3.6f),
                new("SchoolWall", "MASAJ & SPA", "Sporcu Masajı • Sauna", new Vector2(52f, 2f), -84f, 12f, 9f, 7.8f, new Color(0.42f, 0.56f, 0.36f), 3.6f),
                new("BackKAYAKOKULU", "KAYAK OKULU", "Kayak ve Snowboard Dersleri", new Vector2(45f, 36f), -110f, 12f, 8f, 4.8f, new Color(0.16f, 0.34f, 0.52f), 3.6f),
                new("BackUYKUCUPANDAHOSTEL", "UYKUCU PANDA HOSTEL", "Ekonomik Konaklama", new Vector2(48f, -24f), -72f, 14f, 9f, 8.4f, new Color(0.24f, 0.42f, 0.34f), 3.6f),
                new("BackKUTUPPİZZA", "KUTUP PİZZA", "Taş Fırın • Paket Servis", new Vector2(-50.5f, 32f), 100f, 11f, 8f, 4.8f, new Color(0.55f, 0.14f, 0.08f), 3.6f),
                new("BackSKİPASSGİŞESİ", "SKİPASS GİŞESİ", "Günlük • Haftalık • Sezonluk", new Vector2(-42f, 47.5f), 140f, 9f, 7.5f, 4.6f, new Color(0.3f, 0.3f, 0.34f), 3.6f),
                new("BackTERMALHAMAM", "TERMAL HAMAM", "Sauna • Buhar Odası", new Vector2(-49f, -6f), 86f, 12f, 9f, 7.8f, new Color(0.62f, 0.56f, 0.48f), 3.6f),
                new("BackDAĞKURTARMA", "DAĞ KURTARMA", "Acil Durum: 112", new Vector2(-47f, -27f), 64f, 10f, 8f, 4.8f, new Color(0.7f, 0.1f, 0.08f), 3.6f),
            },
            Casino = new(-33.6f, 16f, 90f),
            Stand = new(11.5f, -21f, -35f),
            FirePit = new(-12f, -19f, 0f),
            Rink = new(0f, 6f, 0f),
            Tower = new(13f, -36f, 0f),
            Arch = new(0f, 52f, 180f),
            Lanes = new Lane[]
            {
                new(0f, 50f, 0f, 24f, 8f), new(0f, 25f, 13.5f, 18f, 3f), new(13.5f, 18f, 13.5f, -4f, 4f), new(13.5f, -4f, 0f, -13f, 4f),
                new(0f, -13f, -13.5f, -4f, 4f), new(-13.5f, -4f, -13.5f, 18f, 4f), new(-13.5f, 18f, 0f, 25f, 3f), new(0f, -13f, 0f, -38f, 8f)
            },
            Lamps = new Spot[]
            {
                new(-10.5f, 46f, 0f), new(10.5f, 46f, 0f), new(-13f, 34f, 0f), new(13f, 34f, 0f), new(-20.5f, 29f, 0f), new(20.5f, 26.5f, 0f),
                new(-19f, 2f, 0f), new(19.5f, 3f, 0f), new(-18.5f, -17f, 0f), new(19f, -17.5f, 0f), new(-10.5f, -29f, 0f), new(10f, -29.5f, 0f),
                new(-17.5f, -41f, 0f), new(19f, -39f, 0f), new(38f, 27f, 0f), new(40f, -10f, 0f), new(-38f, -17.5f, 0f), new(-39f, 35f, 0f), new(-38f, 1f, 0f)
            },
            Benches = new Spot[] { new(8.6f, 0f, -90f), new(8.6f, 12f, -90f), new(-8.6f, 0f, 90f), new(-8.6f, 12f, 90f), new(-7f, -37f, 0f), new(6f, -37f, 0f) },
            DeckRows = new Spot[] { new(-20.4f, -1.6f, 60f), new(21f, 5.4f, -120f) },
            Snowmen = new Spot[] { new(10f, 25f, 215f), new(-9.4f, -33f, 30f) }
        });

        /// <summary>What stands before the bars goes where their fronts are.</summary>
        static VillagePlan Dress(VillagePlan plan)
        {
            House bar = plan.Bar, cafe = plan.Cafe;
            plan.Racks = plan.OldTown
                ? new[] { new Spot(bar.Out(-4.4f, 5.9f), bar.Yaw), new Spot(cafe.Out(7.7f, 5.6f), cafe.Yaw), new Spot(-12.2f, 14.4f, 90f), new Spot(plan.Houses[7].Out(-3.1f, 5.2f), plan.Houses[7].Yaw) }
                : new[] { new Spot(bar.Out(-4.2f, 5.6f), bar.Yaw), new Spot(bar.Out(4.2f, 5.6f), bar.Yaw), new Spot(cafe.Out(8.2f, 5.8f), cafe.Yaw), new Spot(13.5f, -27f, -60f) };
            return plan;
        }
    }
}
