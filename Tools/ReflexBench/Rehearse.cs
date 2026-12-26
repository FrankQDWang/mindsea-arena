using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mindsea;
using Mindsea.Game;
using Newtonsoft.Json.Linq;

// The game's rehearsal from the command line. One JSON object per line, in and out.
static partial class Bench
{
    // {"me": folder, "foes": [folder], "starts": number, "seed": number, "notice": seconds, "choose": seconds, "plans": [{"order", "reflex"}]}
    static JObject Rehearse(JObject ask)
    {
        (Nerves.Notice, Nerves.Choose) = ((float?)ask["notice"] ?? Nerves.Notice, (float?)ask["choose"] ?? Nerves.Choose);
        var rehearsal = new Rehearsal(Laws, Load((string)ask["me"]), ask["foes"].Select(f => Load((string)f)).ToArray(), () => new BuiltIn(), (int)ask["starts"], (int)ask["seed"]);
        return new JObject { ["results"] = new JArray(ask["plans"].Select(p => rehearsal.Try(Read((JObject)p["order"] ?? new JObject()).Over(new Order()), (p["reflex"] ?? new JArray()).Select(x => Read((JObject)x)).ToArray()))) };
    }
}
