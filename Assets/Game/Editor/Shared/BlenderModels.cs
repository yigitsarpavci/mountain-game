namespace Mountain.EditorTools
{
    /// <summary>Where the project's own Blender models lie: in a folder by what they are, told from the start of their name.</summary>
    static class BlenderModels
    {
        const string Root = "Assets/Game/Models/Blender";

        static readonly (string start, string folder)[] Folders =
        {
            ("Casino", "Casino"), ("Drink", "Drinks"), ("Gear", "Gear"), ("Lift", "Lifts"), ("Rack", "Racks"), ("Veh", "Vehicles"), ("Spruce", "Trees")
        };

        public static string Path(string name)
        {
            foreach (var (start, folder) in Folders)
                if (name.StartsWith(start, System.StringComparison.OrdinalIgnoreCase)) return $"{Root}/{folder}/{name}.fbx";
            return $"{Root}/Chalets/{name}.fbx";
        }
    }
}
