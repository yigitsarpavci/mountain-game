using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>The piste map, opened with M. Shows where you are; click a place to travel there.</summary>
    public class MapView : MonoBehaviour
    {
        public RiderMotor rider;

        public static bool IsOpen { get; private set; }

        Texture2D map;
        GUIStyle label, button, title;

        void OnDisable() => IsOpen = false;

        void OnDestroy()
        {
            if (map) Destroy(map);
        }

        void Update()
        {
            if (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame) Show(!IsOpen);
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.mKey.wasPressedThisFrame) Show(!IsOpen);
            else if (IsOpen && keys.escapeKey.wasPressedThisFrame) Show(false);
        }

        public void Show(bool open)
        {
            IsOpen = open;
            if (!open || map) return;
            const int height = 384;
            int width = Mathf.RoundToInt(height * MapData.Aspect);
            map = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            map.SetPixels(MapData.Paint(width, height));
            map.Apply();
        }

        void OnGUI()
        {
            if (!IsOpen || !map) return;
            GUI.depth = -10;
            float aspect = MapData.Aspect;
            float h = Mathf.Min(Screen.height * 0.9f, Screen.width * 0.9f / aspect);
            float w = h * aspect;
            float side = h;
            var area = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

            label ??= new GUIStyle(GUI.skin.box) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            button ??= new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
            title ??= new GUIStyle(label);
            label.fontSize = Mathf.Max(10, (int)(side / 52f));
            button.fontSize = Mathf.Max(9, (int)(side / 70f));
            title.fontSize = Mathf.Max(11, (int)(side / 52f));
            label.normal.textColor = title.normal.textColor = Color.white;

            GUI.Box(new Rect(area.x - 8f, area.y - 8f, area.width + 16f, area.height + 16f), GUIContent.none);
            GUI.DrawTexture(area, map);

            Vector2 Screenpoint(Vector3 world)
            {
                var m = MapData.ToMap(world);
                return new Vector2(area.x + m.x * area.width, area.y + (1f - m.y) * area.height);
            }

            float topPad = title.fontSize * 2.1f, botPad = label.fontSize * 2.1f;
            for (int i = 0; i < Stations.Count; i++)
            {
                // Runs get a small dot-sized button with their name; lifts too, to keep the map readable.
                var at = Screenpoint(Stations.Get(i).position);
                at.y -= side * 0.04f;      // above the spot, so the player arrow stays visible
                string name = Stations.Name(i);
                var content = new GUIContent(i < 9 ? $"{i + 1} {name}" : name);
                var sized = button.CalcSize(content);
                var rect = new Rect(Mathf.Clamp(at.x - sized.x * 0.5f, area.x, area.xMax - sized.x),
                                    Mathf.Clamp(at.y - sized.y * 0.5f, area.y + topPad, area.yMax - botPad - sized.y),
                                    sized.x, sized.y);
                if (GUI.Button(rect, content, button))
                {
                    rider.TravelTo(i);
                    Show(false);
                }
            }

            // Mark the backcountry heli-ski drop zone and village helipad on the map.
            if (MountainShape.Map.Heli != null)
            {
                var drop = Screenpoint(MountainShape.OnSnow(MountainShape.Map.HeliDrop));
                var dropText = new GUIContent("Heli-Ski İniş (Toz Kar)");
                var dropSize = label.CalcSize(dropText);
                var dropRect = new Rect(Mathf.Clamp(drop.x - dropSize.x * 0.5f, area.x + 4f, area.xMax - dropSize.x - 4f),
                                        Mathf.Clamp(drop.y - dropSize.y * 0.5f, area.y + topPad, area.yMax - botPad - dropSize.y),
                                        dropSize.x + 8f, dropSize.y + 2f);
                GUI.Box(dropRect, dropText, label);
            }

            // The player: an arrow pointing the way they face.
            var here = Screenpoint(rider.transform.position);
            var matrix = GUI.matrix;
            var previous = GUI.color;
            GUIUtility.RotateAroundPivot(rider.Heading, here);
            float arrow = side / 38f;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(here.x - arrow * 0.28f, here.y - arrow * 0.75f, arrow * 0.56f, arrow * 1.5f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.85f, 0.05f);
            for (int row = 0; row < 8; row++)       // a triangle drawn as thinning strips
            {
                float width = arrow * 1.5f * (row + 1) / 8f;
                GUI.DrawTexture(new Rect(here.x - width * 0.5f, here.y - arrow + row * arrow * 0.22f, width, arrow * 0.23f),
                                Texture2D.whiteTexture);
            }
            GUI.matrix = matrix;
            GUI.color = previous;

            // The other mountain.
            bool zirve = MountainShape.Map.Id == MapId.Zirve;
            string other = zirve ? "Bansko" : "Zirve";
            var changeContent = new GUIContent(zirve ? "► Bansko haritasına geç" : "► Zirve Dağı'na geç");
            float changeW = Mathf.Max(side * 0.28f, button.CalcSize(changeContent).x + 18f);
            var change = new Rect(area.x + 6f, area.y + title.fontSize * 2.2f, changeW, label.fontSize * 2.4f);
            if (GUI.Button(change, changeContent, button))
            {
                IsOpen = false;
                SceneManager.LoadScene(other);
            }

            GUI.Box(new Rect(area.x, area.y, area.width, title.fontSize * 2f),
                    "PİST HARİTASI  •  sarı ok: sen  •  tıkla: oraya git  •  M kapat", title);
            float closeW = label.fontSize * 6.5f;
            if (GUI.Button(new Rect(area.xMax - closeW - 4f, area.y + 2f, closeW, title.fontSize * 2f - 4f), "✕ Kapat", button))
                Show(false);
            GUI.Box(new Rect(area.x, area.yMax - label.fontSize * 2f, area.width, label.fontSize * 2f),
                    "Mavi kolay  •  Kırmızı orta  •  Siyah zor  •  Turuncu park  •  - - lift", label);
        }
    }
}
