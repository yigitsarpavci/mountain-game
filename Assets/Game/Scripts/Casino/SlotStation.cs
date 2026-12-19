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
        float speed = 11f, pull = 62f;      // how this spin's reels race and how far the lever went
        int[] showing;                      // what each reel's text says, so it is only set on a change
        int[] glow;                         // each lamp: 0 not yet set, 1 off, 2 on

        public SlotMachine Machine => SlotMachine.All[machine];
        public override bool Busy => Time.time - began < FirstStop + Between * 2f;

        void Start() => ShowAll();

        void ShowAll()
        {
            if (reels == null) return;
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
            speed = Random.Range(9.5f, 13.5f);
            pull = Random.Range(50f, 66f);
            if (floor) floor.Sound(CasinoSounds.Kind.SlotSpin, transform.position + Vector3.up * 1.4f, 0.9f);
        }

        /// <summary>Waiting for a player, each machine plays its lamps to its own time and pattern.</summary>
        bool Waiting(int lamp)
        {
            float beat = Time.time * (1.2f + 0.25f * machine) + machine * 0.37f;
            // Every so often the pattern changes.
            int pattern = (int)(Rhythm.Hash(Mathf.FloorToInt(Time.time / 9f + machine * 0.3f), machine) * 3f);
            return pattern == 0 ? (int)(beat + lamp * 0.5f) % 3 == 0
                 : pattern == 1 ? ((int)beat + lamp) % 2 == 0
                 : (int)(beat * 2.5f) % lamps.Length == lamp;
        }

        void Update()
        {
            // Idle and out of sight (far from the camera): nothing to animate. A spin always plays out.
            if (landed && !Busy && FarFromCamera()) return;
            float t = Time.time - began;
            if (lever) lever.localRotation = Quaternion.Euler(t < 0.6f ? Mathf.Sin(t / 0.6f * Mathf.PI) * pull : 0f, 0f, 0f);      // pulled toward you
            if (reels != null)
            for (int i = 0; i < reels.Length; i++)
            {
                if (!reels[i]) continue;
                bool turning = t < FirstStop + Between * i;
                var at = reels[i].transform.localPosition;
                if (turning)
                {
                    float roll = Time.time * (speed + i * 0.8f) + i * 0.37f;
                    Show(i, (int)roll % Machine.Symbols.Length);
                    // Each symbol drops through the window.
                    at.y = Mathf.Lerp(0.09f, -0.09f, roll % 1f);
                }
                else
                {
                    Show(i, result[i]);
                    // It overshoots its stop and rocks back into place.
                    float since = t - (FirstStop + Between * i);
                    at.y = since < 0.6f ? -0.03f * Mathf.Exp(-9f * since) * Mathf.Cos(since * 26f) : 0f;
                }
                reels[i].transform.localPosition = at;
            }
            if (!landed && !Busy)
            {
                landed = true;
                if (paid > 0)
                {
                    wonAt = Time.time;
                    if (floor)
                    {
                        floor.SpillChips(tray.position, paid);
                        floor.Sound(CasinoSounds.Kind.Win, tray.position, 0.8f);
                    }
                }
            }
            if (lamps == null || lamps.Length == 0) return;
            // The lamps chase while it rolls and flash on a win.
            bool win = Time.time - wonAt < 2.4f;
            for (int i = 0; i < lamps.Length; i++)
            {
                if (!lamps[i]) continue;
                bool lit = Busy ? (int)(Time.time * 12f) % lamps.Length == i
                         : win ? (int)(Time.time * 7f) % 2 == 0
                         : Waiting(i);
                glow ??= new int[lamps.Length];
                if (glow[i] == (lit ? 2 : 1)) continue;
                glow[i] = lit ? 2 : 1;
                lamps[i].sharedMaterial = lit ? lampOn : lampOff;
            }
        }
    }
}
