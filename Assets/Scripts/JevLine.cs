using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mindsea.Game
{
    /// <summary>
    /// Asks TypeSafe's Jev, or anything that speaks the same interface. The key stays on this computer: it is
    /// read from the environment or from one file, sent only to the address below, and never shown or logged.
    /// </summary>
    public sealed class JevLine : IJudge, IDisposable
    {
        const string Model = "jev-1.16.0", Home = "https://api.typesafe.ai";
        const int Patience = 1000;      // milliseconds. A later answer is about a fight that has moved on.

        /// <summary>Where the key is kept, for people to read.</summary>
        public const string KeyPlace = "~/.mindsea/jev-key";

        readonly HttpClient client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 65536 };
        readonly Uri address;
        readonly string key;
        long milliseconds, answers;     // of the fights, without the first calls

        /// <summary>Mean time an answer took.</summary>
        public int Milliseconds => answers == 0 ? 0 : (int)(Interlocked.Read(ref milliseconds) / answers);

        /// <summary>Whether a first call went through. Null until that is known.</summary>
        public bool? Ready { get; private set; }
        /// <summary>Why not, when it did not.</summary>
        public string Trouble { get; private set; }

        JevLine(Uri address, string key)
        {
            this.address = address;
            this.key = key;
#pragma warning disable SYSLIB0014     // Unity's runtime has no other way: it would open only two connections and queue the rest.
            System.Net.ServicePointManager.FindServicePoint(address).ConnectionLimit = 2 * Reflexes.MostWaiting;
#pragma warning restore SYSLIB0014
            // Making a connection takes longer than an answer may, so they are made before the fight.
            var hello = new JObject { ["model"] = Model, ["state"] = "", ["questions"] = new JObject { [Reflexes.Question] = new JObject { ["type"] = "choice", ["instructions"] = "`state` 是空的吗？", ["criteria"] = new JObject { ["是"] = "空的", ["否"] = "有内容" } } } };
            string body = hello.ToString(Formatting.None);
            Task.Run(async () =>
            {
                Verdict verdict = (await Task.WhenAll(Enumerable.Range(0, Reflexes.MostWaiting).Select(_ => Send(body, 10000))).ConfigureAwait(false))[0];
                Trouble = verdict.Trouble;
                Ready = verdict.Trouble == null;
            });
        }

        public void Dispose() => client.Dispose();

        /// <summary>Null when there is no key, which is fine: then an agent's orders alone count.</summary>
        public static JevLine Open(out string trouble)
        {
            trouble = null;
            string home = Environment.GetEnvironmentVariable("TYPESAFE_BASE_URL"), key = Environment.GetEnvironmentVariable("TYPESAFE_API_KEY");
            if (string.IsNullOrWhiteSpace(home)) home = Home;
            if (!Uri.TryCreate(home.Trim().TrimEnd('/') + "/v1/systemone", UriKind.Absolute, out Uri address) || address.Scheme != "https" && !address.IsLoopback)
            {
                trouble = "TYPESAFE_BASE_URL 要以 https 开头，或者是本机地址";
                return null;
            }
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mindsea", "jev-key");
                if (string.IsNullOrWhiteSpace(key) && !address.IsLoopback && File.Exists(file)) key = File.ReadAllText(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { trouble = "读不了 " + KeyPlace; }
            key = key?.Trim();
            if (string.IsNullOrEmpty(key)) return address.IsLoopback ? new JevLine(address, null) : null;
            foreach (char c in key) if (c <= ' ' || c > '~') { trouble = KeyPlace + " 里不像是一个密钥"; return null; }
            return new JevLine(address, key);
        }

        public Func<Verdict> Ask(JObject question)
        {
            question["model"] = Model;
            string body = question.ToString(Formatting.None);
            Task<Verdict> answer = Task.Run(() => Send(body, Patience));
            return () => answer.IsCompleted ? answer.Result : null;
        }

        async Task<Verdict> Send(string body, int longest)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var patience = new CancellationTokenSource(longest))
            using (var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
            {
                if (key != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                try
                {
                    using (HttpResponseMessage response = await client.SendAsync(request, patience.Token).ConfigureAwait(false))
                    {
                        int status = (int)response.StatusCode;
                        if (status != 200) return Refused(status);
                        Verdict verdict = Reflexes.Read(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                        if (longest == Patience)
                        {
                            Interlocked.Add(ref milliseconds, clock.ElapsedMilliseconds);
                            Interlocked.Increment(ref answers);
                        }
                        return verdict;
                    }
                }
                catch (OperationCanceledException) { return new Verdict { Trouble = "Jev 太久没有回答" }; }
                catch (Exception e) when (e is HttpRequestException || e is IOException || e is ObjectDisposedException || e is InvalidOperationException) { return new Verdict { Trouble = "连不上 Jev" }; }
            }
        }

        static Verdict Refused(int status)
        {
            if (status == 401 || status == 403) return new Verdict { Trouble = "Jev 不认这个密钥（" + KeyPlace + "）", Final = true };
            if (status == 400 || status == 413 || status == 422) return new Verdict { Trouble = "Jev 看不懂这个问题，换一种 when 的写法", Final = true };
            if (status == 402) return new Verdict { Trouble = "Jev 账户余额不足", Final = true };
            return new Verdict { Trouble = status == 429 ? "Jev 说问得太快" : status == 529 ? "Jev 太忙" : "Jev 出错 " + status };
        }
    }
}
