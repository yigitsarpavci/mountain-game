using NUnit.Framework;

namespace Mountain.Tests
{
    public class RiderLookTests
    {
        [Test]
        public void FirstPurchaseChargesPriceAndMarksOwned()
        {
            int price = RiderLook.Palettes[1].price;
            int prior = 1 << 3;

            bool ok = RiderLook.TryBuyPalette(1, prior, price, out int clamped, out int cost, out int nextOwned);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, clamped);
            Assert.AreEqual(price, cost);
            Assert.AreEqual(prior | (1 << 1), nextOwned);
        }

        [Test]
        public void UnaffordablePaletteRefusesWithoutChangingOwnedMask()
        {
            int price = RiderLook.Palettes[2].price;
            int prior = 1 << 1;

            bool ok = RiderLook.TryBuyPalette(2, prior, price - 1, out int clamped, out int cost, out int nextOwned);

            Assert.IsFalse(ok);
            Assert.AreEqual(2, clamped);
            Assert.AreEqual(0, cost);
            Assert.AreEqual(prior, nextOwned);
        }

        [Test]
        public void AlreadyOwnedAndFreePalettesCostNothing()
        {
            int owned = 1 << 4;
            Assert.IsTrue(RiderLook.TryBuyPalette(4, owned, 0, out int clampedOwned, out int costOwned, out int nextOwned));
            Assert.AreEqual(4, clampedOwned);
            Assert.AreEqual(0, costOwned);
            Assert.AreEqual(owned, nextOwned);

            // Default palette (0) is always owned and free.
            Assert.IsTrue(RiderLook.TryBuyPalette(0, 0, 0, out int clampedDefault, out int costDefault, out int nextDefault));
            Assert.AreEqual(0, clampedDefault);
            Assert.AreEqual(0, costDefault);
            Assert.AreEqual(1, nextDefault);

            // Non-zero free palette ("Buz Mavisi", price 0) succeeds with zero coins.
            Assert.AreEqual(0, RiderLook.Palettes[7].price);
            Assert.IsTrue(RiderLook.TryBuyPalette(7, 0, 0, out int clampedFree, out int costFree, out int nextFree));
            Assert.AreEqual(7, clampedFree);
            Assert.AreEqual(0, costFree);
            Assert.AreEqual(1 << 7, nextFree);
        }

        [Test]
        public void OutOfRangePaletteIndicesClampToValidEnds()
        {
            Assert.IsTrue(RiderLook.TryBuyPalette(-5, 0, 0, out int low, out int lowCost, out _));
            Assert.AreEqual(0, low);
            Assert.AreEqual(0, lowCost);

            int last = RiderLook.Palettes.Length - 1;
            int lastPrice = RiderLook.Palettes[last].price;
            Assert.IsFalse(RiderLook.TryBuyPalette(999, 0, lastPrice - 1, out int high, out int highCost, out int highMask));
            Assert.AreEqual(last, high);
            Assert.AreEqual(0, highCost);
            Assert.AreEqual(0, highMask);

            Assert.IsTrue(RiderLook.TryBuyPalette(999, 0, lastPrice, out high, out highCost, out highMask));
            Assert.AreEqual(last, high);
            Assert.AreEqual(lastPrice, highCost);
            Assert.AreEqual(1 << last, highMask);
        }
    }
}
