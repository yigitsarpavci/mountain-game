using UnityEngine;

namespace Mountain
{
    /// <summary>A slot machine: its lever is pulled, the reels roll and stop one after another.</summary>
    public class SlotStation : CasinoStation
    {
        const float FirstStop = 1.1f, Between = 0.45f;

        public int machine;                 // index into SlotMachine.All
        public TextMesh[] reels;            // the three symbols behind the glass
        public Transform lever;
        public Renderer[] lamps;
        public Material lampOn, lampOff;
        public Transform tray;

        float began = -100f, wonAt = -100f;
        int[] result = { 0, 1, 2 };
        int paid;
        bool landed = true;
        int[] showing;                      // what each reel's text says, so it is only set on a change
        int[] glow;                         // each lamp: 0 not yet set, 1 off, 2 on

        public SlotMachine Machine => SlotMachine.All[machine];
        public override bool Busy => Time.time - began < FirstStop + Between * 2f;

        void Start() => ShowAll();

        void ShowAll()
        {
            for (int i = 0; i < reels.Length; i++) Show(i, result[i]);
        }

        /// <summary>Setting a text rebuilds its mesh, so it is left alone while it says the same.</summary>
        void Show(int reel, int symbol)
        {
            if (showing == null)
            {
                showing = new int[reels.Length];
                System.Array.Fill(showing, -1);
            }
            if (showing[reel] == symbol) return;
            showing[reel] = symbol;
            reels[reel].text = Machine.Symbols[symbol];
        }

        public void Spin(int[] outcome, int payout)
        {
            result = outcome;
            paid = payout;
            began = Time.time;
            landed = false;
        }

        void Update()
        {
            float t = Time.time - began;
            if (lever) lever.localRotation = Quaternion.Euler(t < 0.6f ? Mathf.Sin(t / 0.6f * Mathf.PI) * 62f : 0f, 0f, 0f);      // pulled toward you
            for (int i = 0; i < reels.Length; i++)
            {
                bool turning = t < FirstStop + Between * i;
                var at = reels[i].transform.localPosition;
                if (turning)
                {
                    float roll = Time.time * 11f + i * 0.37f;
                    Show(i, (int)roll % Machine.Symbols.Length);
                    // Each symbol drops through the window.
                    at.y = Mathf.Lerp(0.09f, -0.09f, roll % 1f);
                }
                else
                {
                    Show(i, result[i]);
                    at.y = Mathf.MoveTowards(at.y, 0f, Time.deltaTime * 0.9f);
                }
                reels[i].transform.localPosition = at;
            }
            if (!landed && !Busy)
            {
                landed = true;
                if (paid > 0)
                {
                    wonAt = Time.time;
                    if (floor) floor.SpillChips(tray.position, paid);
                }
            }
            // The lamps chase while it rolls and flash on a win.
            bool win = Time.time - wonAt < 2.4f;
            for (int i = 0; i < lamps.Length; i++)
            {
                bool lit = Busy ? (int)(Time.time * 12f) % lamps.Length == i
                         : win ? (int)(Time.time * 7f) % 2 == 0
                         : (int)(Time.time * 1.5f + i * 0.5f) % 3 == 0;
                glow ??= new int[lamps.Length];
                if (glow[i] == (lit ? 2 : 1)) continue;
                glow[i] = lit ? 2 : 1;
                lamps[i].sharedMaterial = lit ? lampOn : lampOff;
            }
        }
    }
}
