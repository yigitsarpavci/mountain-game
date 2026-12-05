using UnityEngine;

namespace Mountain
{
    /// <summary>The player's play money, kept between games. Earned by skiing; never bought.</summary>
    public static class Wallet
    {
        const string Key = "mountain.coins";
        public const int Starting = 1000, Gift = 250, Poor = 20;

        static bool unsaved, coinsLoaded, chipsLoaded;
        static int cachedCoins, cachedChips;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            unsaved = coinsLoaded = chipsLoaded = false;
            cachedCoins = cachedChips = 0;
        }

        /// <summary>
        /// Writes any change to disk. A browser tab can be closed without the game ever
        /// quitting, and a lost bet must not come back when the page is opened again.
        /// </summary>
        public static void Save()
        {
            if (!unsaved) return;
            unsaved = false;
            PlayerPrefs.Save();
        }

        static void Store(string key, int value)
        {
            PlayerPrefs.SetInt(key, Mathf.Max(0, value));
            unsaved = true;
        }

        public static int Coins
        {
            get
            {
                if (!coinsLoaded)
                {
                    cachedCoins = PlayerPrefs.GetInt(Key, Starting);
                    coinsLoaded = true;
                }
                return cachedCoins;
            }
            private set
            {
                cachedCoins = Mathf.Max(0, value);
                coinsLoaded = true;
                Store(Key, cachedCoins);
            }
        }

        public static bool Spend(int amount)
        {
            if (amount < 0 || Coins < amount) return false;
            Coins -= amount;
            return true;
        }

        public static void Earn(int amount)
        {
            if (amount > 0) Coins += amount;
        }

        // ----- chips: what the casino's tables take -----
        const string ChipKey = "mountain.chips";

        public static int Chips
        {
            get
            {
                if (!chipsLoaded)
                {
                    cachedChips = PlayerPrefs.GetInt(ChipKey, 0);
                    chipsLoaded = true;
                }
                return cachedChips;
            }
            private set
            {
                cachedChips = Mathf.Max(0, value);
                chipsLoaded = true;
                Store(ChipKey, cachedChips);
            }
        }

        /// <summary>At the cashier: snow money becomes chips, one for one.</summary>
        public static bool CashIn(int amount)
        {
            if (amount <= 0 || !Spend(amount)) return false;
            Chips += amount;
            return true;
        }

        /// <summary>All chips become snow money again. Returns how much.</summary>
        public static int CashOut()
        {
            int amount = Chips;
            if (amount <= 0) return 0;
            Chips = 0;
            Earn(amount);
            return amount;
        }

        public static bool SpendChips(int amount)
        {
            if (amount < 0 || Chips < amount) return false;
            Chips -= amount;
            return true;
        }

        public static void WinChips(int amount)
        {
            if (amount > 0) Chips += amount;
        }

        /// <summary>Anyone who runs out gets a little to start again.</summary>
        public static bool TopUpIfBroke()
        {
            if (Coins + Chips >= Poor) return false;
            Coins += Gift;
            return true;
        }
    }
}
