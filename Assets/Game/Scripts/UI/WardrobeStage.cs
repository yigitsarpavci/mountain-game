using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// The wardrobe's fitting room: while it is open the camera circles the rider where they
    /// stand, and the skis or board being chosen are stood up in the snow beside them.
    /// </summary>
    public class WardrobeStage : MonoBehaviour
    {
        public enum Showing { Rider, Skis, Board }

        static WardrobeStage current;

        RiderMotor rider;
        RiderLook look;
        FollowCamera follow;
        Camera view;
        Transform display;
        Showing showing = (Showing)(-1);
        int drawn = -1;
        float yaw, fov, zoom = 0f;
        bool firstPerson;
        NpcCrowd crowd;
        readonly System.Collections.Generic.List<GameObject> asked = new();     // passers-by hidden from the picture

        public static void Open(Showing what)
        {
            if (!current)
            {
                var motor = FindAnyObjectByType<RiderMotor>();
                if (!motor || !Camera.main) return;
                current = new GameObject("Wardrobe Stage").AddComponent<WardrobeStage>();
                current.Begin(motor);
            }
            current.Show(what);
        }

        public static void Close()
        {
            if (current) current.End();
            current = null;
        }

        void Begin(RiderMotor motor)
        {
            rider = motor;
            look = motor.GetComponent<RiderLook>();
            view = Camera.main;
            fov = view.fieldOfView;
            follow = view.GetComponent<FollowCamera>();
            if (follow) follow.enabled = false;
            firstPerson = FollowCamera.Fpv;
            FollowCamera.Fpv = false;
            crowd = FindAnyObjectByType<NpcCrowd>();
            var figure = rider.visual ? rider.visual : rider.transform;
            yaw = figure.eulerAngles.y + 200f;            // in front, a little to one side
        }

        void End()
        {
            Readmit();
            if (follow) follow.enabled = true;
            FollowCamera.Fpv = firstPerson;
            if (view) view.fieldOfView = fov;
            if (display) Destroy(display.gameObject);
            Destroy(gameObject);
        }

        void Show(Showing what)
        {
            if (showing != what) drawn = -1;
            showing = what;
            Dress();
        }

        /// <summary>Stands a copy of the chosen gear up beside the rider.</summary>
        void Dress()
        {
            var animator = rider ? rider.GetComponent<RiderAnimator>() : null;
            if (!animator || !look) return;
            bool board = showing == Showing.Board;
            int wanted = showing == Showing.Rider ? 0 : 1 + (board ? look.BoardDesign : look.SkiDesign + 100 * (int)look.Style.Skis);
            if (wanted == drawn) return;
            drawn = wanted;
            if (display) Destroy(display.gameObject);
            display = null;
            if (showing == Showing.Rider) return;
            var source = board ? animator.board : animator.skiL;
            if (!source) return;
            display = new GameObject("Display").transform;
            int count = board ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                var stand = new GameObject("Stand").transform;
                stand.SetParent(display, false);
                var copy = Instantiate(source.gameObject, stand, false);
                copy.SetActive(true);
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                copy.transform.localScale = Vector3.one;
                var shape = copy.GetComponent<SkiShape>();
                if (!shape || !copy.TryGetComponent<MeshFilter>(out var filter)) { Destroy(stand.gameObject); continue; }
                // A copy needs a mesh of its own, not the one the original rebuilds.
                filter.sharedMesh = null;
                shape.Shape(stand, new Vector3(0f, RiderPoser.AnkleHeight, 0f), 0f, 0f, 0f, null);
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
                // Stood on the tail, the top sheet toward whoever looks.
                stand.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                stand.localPosition = new Vector3(count == 2 ? (i - 0.5f) * 0.17f : 0f, shape.halfLength - shape.mountOffset + 0.02f, 0f);
            }
        }

        void Readmit()
        {
            foreach (var body in asked)
                if (body) body.SetActive(true);
            asked.Clear();
        }

        /// <summary>Nobody stands between the camera and the one being dressed.</summary>
        void ClearTheWay(Vector3 from, Vector3 to)
        {
            if (!crowd) { Readmit(); return; }
            // Only those who step into or out of the picture change: hiding and showing the
            // same people every frame would restart their animation and physics each time.
            var line = new Vector2(to.x - from.x, to.z - from.z);
            blocking.Clear();
            foreach (Transform body in crowd.transform)
            {
                var go = body.gameObject;
                if (!go.activeSelf && !asked.Contains(go)) continue;
                var off = new Vector2(body.position.x - from.x, body.position.z - from.z);
                float along = Mathf.Clamp01(Vector2.Dot(off, line) / Mathf.Max(0.01f, line.sqrMagnitude));
                // The picture widens with distance: so does the room kept clear.
                if ((off - line * along).sqrMagnitude > Mathf.Pow(0.7f + along * 1.3f, 2f) || Mathf.Abs(body.position.y - to.y) > 4f) continue;
                blocking.Add(go);
            }
            for (int i = asked.Count - 1; i >= 0; i--)
                if (!blocking.Contains(asked[i])) { if (asked[i]) asked[i].SetActive(true); asked.RemoveAt(i); }
            foreach (var go in blocking)
                if (!asked.Contains(go)) { go.SetActive(false); asked.Add(go); }
        }

        readonly System.Collections.Generic.List<GameObject> blocking = new();
        static readonly RaycastHit[] hits = new RaycastHit[16];

        void LateUpdate()
        {
            if (!rider || !view) return;
            float dt = Time.unscaledDeltaTime;
            var keys = Keyboard.current;
            var pad = Gamepad.current;
            var mouse = Mouse.current;
            float turn = 9f;                               // slowly round by itself
            if (keys != null && (keys.qKey.isPressed || keys.eKey.isPressed)) turn = keys.qKey.isPressed ? 110f : -110f;
            if (pad != null && Mathf.Abs(pad.rightStick.x.ReadValue()) > 0.2f) turn = -pad.rightStick.x.ReadValue() * 130f;
            yaw += turn * dt;
            // Dragged with the mouse anywhere off the page: on a narrow screen the page reaches past
            // the middle, and a click on one of its tiles must not swing the camera round.
            bool overPage = GameMenu.PointerOverUi || (EventSystem.current && EventSystem.current.IsPointerOverGameObject());
            if (mouse != null && !overPage)
            {
                if (mouse.leftButton.isPressed)
                    yaw += mouse.delta.ReadValue().x * 0.35f - turn * dt;
                float scroll = mouse.scroll.y.ReadValue();
                if (Mathf.Abs(scroll) > 0.01f)
                    zoom = Mathf.Clamp(zoom + Mathf.Sign(scroll) * 0.15f, 0f, 1f);
            }
            if (pad != null && Mathf.Abs(pad.rightStick.y.ReadValue()) > 0.25f)
                zoom = Mathf.Clamp(zoom + pad.rightStick.y.ReadValue() * dt * 1.1f, 0f, 1f);

            var figure = rider.visual ? rider.visual : rider.transform;
            float heightScale = look ? look.Style.Height : 1f;
            float aimY = Mathf.Lerp(0.95f, 1.48f, zoom) * heightScale;
            var target = figure.position + Vector3.up * aimY;
            var back = Quaternion.Euler(Mathf.Lerp(9f, 4f, zoom), yaw, 0f) * Vector3.back;
            float distance = Mathf.Lerp(4.1f * heightScale, 2.0f * heightScale, zoom);
            int count = Physics.RaycastNonAlloc(target, back, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float reach = distance;
            for (int i = 0; i < count; i++)
                if (hits[i].rigidbody != rider.Body) reach = Mathf.Min(reach, Mathf.Max(1.6f, hits[i].distance - 0.2f));
            distance = reach;
            var rotation = Quaternion.LookRotation(-back);
            // The page takes the left of the screen: the rider stands in the middle of the rest.
            var aside = rotation * Vector3.right * (-distance * 0.24f);
            view.transform.SetPositionAndRotation(target + back * distance + aside, rotation);
            view.fieldOfView = 40f;
            ClearTheWay(view.transform.position, target);

            Dress();
            if (display)
            {
                // Beside the rider on the side toward the middle of the picture, always facing it.
                var right = rotation * Vector3.right;
                var at = figure.position - right * 0.72f;
                at.y = figure.position.y;
                var toward = Quaternion.Euler(0f, yaw, 0f);
                // The top sheet looks along -z of the stand, which the camera is on.
                display.SetPositionAndRotation(at, toward);
            }
        }
    }
}
