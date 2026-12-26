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
        public const string Vein = "占灵脉", Close = "逼近", Circle = "绕行", Away = "拉开", Technique = "听功法", Dodge = "闪开";
        public const string Press = "强攻", Turns = "轮番", Rest = "收手";
        public static readonly string[] Moves = { Vein, Close, Circle, Away, Dodge, Technique }, Strikes = { Press, Turns, Rest };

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
        readonly Nerves.SpellKey spell = new Nerves.SpellKey();
        readonly V[] asides = new V[64];        // the way to step aside, as it looked in each of the last steps
        int heardAt;

        public Order Order { get; private set; }
        /// <summary>Changes the order for moments, or null when nothing judges that fast.</summary>
        public readonly Reflexes Reflexes;
        /// <summary>The order with what the moment asks for.</summary>
        public Order Current => Reflexes?.Now?.Over(Order) ?? Order;

        public OrderControl(IPilotControl fallback, Reflexes reflexes = null) { this.fallback = fallback; Reflexes = reflexes; }

        public void Give(Order order, int tick) { Order = order; heardAt = tick; }

        public bool Obeys(Arena world) => Order != null && (world.Tick - heardAt) * Arena.Dt <= Patience;

        public InputFrame Read(Arena world, int side)
        {
            asides[world.Tick % asides.Length] = Aside(world, side);
            if (!Obeys(world)) return fallback.Read(world, side);
            Reflexes?.Step(world, side);
            Order now = Current;
            InputFrame frame = AgentPilot.Read(world, side);
            frame.Held = now.Strike == Order.Press || now.Strike == Order.Turns && world.Tick * Arena.Dt % Turn < StrikeTime;
            frame.Alt = now.Alt;
            frame.Cast = spell.Press(frame.Cast && now.Cast, side, world.Tick);
            frame.Focus = now.Weapon;
            V me = world.B[side].P, foe = world.B[1 - side].P;
            switch (now.Move)
            {
                case Order.Vein: frame.Move = Around(world.Laws.Vein - me, world.Laws.VeinRadius / 2); break;
                case Order.Close: frame.Move = Around(foe - me, 3); break;
                case Order.Circle: frame.Move = Around(foe - me, 8); break;
                case Order.Away: frame.Move = Around(foe - me, 14); break;
                case Order.Dodge: frame.Move = asides[Math.Max(0, world.Tick - Nerves.Steps(Nerves.Notice)) % asides.Length]; break;
            }
            return frame;
        }

        // Off the line of what is coming, to the side it would pass on anyway. With nothing coming, around the foe.
        static V Aside(Arena world, int side)
        {
            V me = world.B[side].P;
            int coming = Senses.Next(world, side, out float time);
            if (coming < 0) return Around(world.B[1 - side].P - me, (world.B[1 - side].P - me).Length());
            V speed = world.B[coming].Velocity - world.B[side].Velocity, miss = world.B[coming].P + time * speed - me;
            V across = V.Cross(V.UnitY, speed);
            if (across.LengthSquared() < 1e-4f) across = V.UnitX;
            return V.Normalize(V.Dot(across, miss) > 0 ? -across : across);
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
