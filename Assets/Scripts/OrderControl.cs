using System;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>
    /// What an outside agent wants its pilot to do until it says otherwise. The names are both what the agent
    /// writes and what the screen shows.
    /// </summary>
    public sealed class Order
    {
        public const string Vein = "占灵脉", Close = "逼近", Circle = "绕行", Away = "拉开", Technique = "听功法";
        public const string Press = "强攻", Turns = "轮番", Rest = "收手";
        public static readonly string[] Moves = { Vein, Close, Circle, Away, Technique }, Strikes = { Press, Turns, Rest };

        public string Move = Technique, Strike = Press, Say = "";
        public bool Alt, Cast = true;
        public int Weapon;      // 0 for both, else the slot

        public override string ToString() => Move + " · " + Strike + (Alt ? " · 变招" : "") + (Weapon > 0 ? " · 兵器" + "一二"[Weapon - 1] : "") + (Cast ? "" : " · 留着法术");
    }

    /// <summary>
    /// Presses the keys that carry out the last order, sixty times a second, so that an agent which thinks for
    /// seconds can still fight. While no fresh order is there, the engine's own agent plays.
    /// </summary>
    public sealed class OrderControl : IPilotControl
    {
        const float Patience = 15;      // seconds of battle an order stays good without a word from the agent
        const float Turn = 3.5f, StrikeTime = 1.4f;

        readonly IPilotControl fallback;
        int heardAt;

        public Order Order { get; private set; }

        public OrderControl(IPilotControl fallback) { this.fallback = fallback; }

        public void Give(Order order, int tick) { Order = order; heardAt = tick; }

        public bool Obeys(Arena world) => Order != null && (world.Tick - heardAt) * Arena.Dt <= Patience;

        public InputFrame Read(Arena world, int side)
        {
            if (!Obeys(world)) return fallback.Read(world, side);
            InputFrame frame = AgentPilot.Read(world, side);
            frame.Held = Order.Strike == Order.Press || Order.Strike == Order.Turns && world.Tick * Arena.Dt % Turn < StrikeTime;
            frame.Alt = Order.Alt;
            frame.Cast &= Order.Cast;
            frame.Focus = Order.Weapon;
            V me = world.B[side].P, foe = world.B[1 - side].P;
            switch (Order.Move)
            {
                case Order.Vein: frame.Move = Around(world.Laws.Vein - me, world.Laws.VeinRadius / 2); break;
                case Order.Close: frame.Move = Around(foe - me, 3); break;
                case Order.Circle: frame.Move = Around(foe - me, 8); break;
                case Order.Away: frame.Move = Around(foe - me, 14); break;
            }
            return frame;
        }

        // Never stands still: goes to this distance from the point and circles it there.
        static V Around(V to, float keep)
        {
            float distance = to.Length();
            V across = V.Cross(V.UnitY, to);
            if (across.LengthSquared() < 1e-4f) return V.UnitX;
            V go = 0.7f * V.Normalize(across) + to / distance * Math.Clamp((distance - keep) / 2, -2, 2);
            return go.Length() > 1 ? V.Normalize(go) : go;
        }
    }
}
