using System;
using System.Linq;
using System.Threading.Tasks;
using Mindsea;
using Mindsea.Game;
using Newtonsoft.Json.Linq;

// What the real Jev adds to a plan: the same starts with the plan as it is, and with situations that take judgement.
// {"me", "foes", "starts", "seed", "plans": [{"order", "reflex", "judge": [reactions]}]}, one JSON object per line.
static partial class Bench
{
    static JObject Judged(JObject ask, JevLine jev)
    {
        Loadout me = Load((string)ask["me"]);
        var starts = Starts((int)ask["starts"], (int)ask["seed"]);
        var rows = new JArray();
        foreach (JToken f in ask["foes"])
            foreach (JToken p in ask["plans"])
            {
                Loadout foe = Load((string)f);
                Order order = Read((JObject)p["order"]).Over(new Order());
                Reaction[] plain = p["reflex"].Select(x => Read((JObject)x)).ToArray(), more = plain.Concat(p["judge"].Select(x => Read((JObject)x))).ToArray();
                double[] Run(Reaction[] with, Func<IJudge> judge, bool asks)
                {
                    var won = new double[starts.Length];
                    Parallel.For(0, starts.Length, new ParallelOptions { MaxDegreeOfParallelism = asks ? 8 : 3 }, i =>
                        won[i] = Fight(me, foe, starts[i], i & 1, new Plan { Order = order, Reactions = with }, judge(), j => new Reflexes(asks ? j : null)));
                    return won;
                }
                rows.Add(new JObject { ["foe"] = foe.Name, ["plain"] = new JArray(Run(plain, () => new Ideal(0, 0, 0), false)), ["judged"] = new JArray(Run(more, () => new Paced(jev, 24), true)) });
            }
        return new JObject { ["rows"] = rows, ["asked"] = Paced.Asked, ["lost"] = Paced.Lost };
    }
}
