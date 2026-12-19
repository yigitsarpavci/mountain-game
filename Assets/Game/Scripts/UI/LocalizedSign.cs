using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Lettering baked into the world (a TextMesh) that carries both its Turkish and English text
    /// and shows the one the player chose. It re-reads the language whenever it changes.
    /// </summary>
    [DisallowMultipleComponent, ExecuteAlways]     // also follows the language in the editor (and in edit-mode tests)
    public class LocalizedSign : MonoBehaviour
    {
        public string tr, en;

        TextMesh mesh;

        /// <summary>The text for the current language (English when no English was given).</summary>
        public string Current => GameSettings.Lang == GameSettings.Language.English && !string.IsNullOrEmpty(en) ? en : tr;

        void OnEnable()
        {
            GameSettings.Changed += Refresh;
            Refresh();
        }

        void OnDisable() => GameSettings.Changed -= Refresh;

        /// <summary>Puts the current language's text on the sign.</summary>
        public void Refresh()
        {
            if (!mesh) mesh = GetComponent<TextMesh>();
            if (mesh) mesh.text = Current;
        }

        /// <summary>Sets both texts and shows the current one.</summary>
        public void Set(string turkish, string english)
        {
            tr = turkish; en = english;
            Refresh();
        }
    }
}
