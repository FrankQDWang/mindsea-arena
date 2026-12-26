namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Everybody who can be chosen before a fight, in the order of the setup page. Somebody new takes one line
    /// here, a model of the same name in Assets/Art/Models and the materials of the clothes in ArenaLook.
    /// </summary>
    public static class People
    {
        /// <summary>How much of the side's light the clothes take, the room the robe needs, and how heavily it hangs.</summary>
        public static readonly (string Id, string Name, float Light, float Room, float Heavy)[] All =
        {
            ("HeHun", "贺浑", 0.4f, 0.45f, 1f),           // his robe keeps its own red
            ("MoWengui", "莫问归", 0.75f, 0.4f, 0.85f),   // grey cloth before grey stone needs its edge
            ("JianXiu", "西方剑修", 0.6f, 0.42f, 0.9f),
            ("ShuangNiang", "霜娘", 0.7f, 0.45f, 0.9f),
            ("ShiGan", "石敢", 0.35f, 0.42f, 0.8f),       // bare to the waist: skin keeps the colour of skin
        };
    }
}
