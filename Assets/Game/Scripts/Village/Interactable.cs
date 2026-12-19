using UnityEngine;

namespace Mountain
{
    public enum PlaceKind { Seat, CafeSeat, FoodStand, Bar, Shop, Heli, CasinoSeat, Cashier, FireSeat }

    /// <summary>Somewhere in the village you can do something: walk up and press F.</summary>
    public class Interactable : MonoBehaviour
    {
        public PlaceKind kind;
        public string title;
        public float reach = 2.4f;
        public CasinoStation station;       // for a casino seat
        public CashierStation cashier;      // for the cashier's window

        /// <summary>For seats: the transform's position is where the sitter's feet go, facing its forward.</summary>
        public bool IsSeat => kind is PlaceKind.Seat or PlaceKind.CafeSeat or PlaceKind.CasinoSeat or PlaceKind.FireSeat;
    }
}
