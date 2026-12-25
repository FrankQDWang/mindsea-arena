using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mindsea.Game
{
    /// <summary>
    /// The Model Context Protocol over HTTP, as far as a few tools need it. Codex, Claude Code, Antigravity and
    /// others speak it without a plug-in or a key. Reachable from this computer only.
    /// Speaks the revisions that begin with "initialize". Newer clients fall back to them.
    /// </summary>
    public sealed class McpServer : IDisposable
    {
        const string SessionHeader = "Mcp-Session-Id";
        const int LongestMessage = 65536;
        static readonly string[] Versions = { "2025-11-25", "2025-06-18", "2025-03-26" };

        /// <summary>A tool call that waits for its answer. Reply may come seconds later, once.</summary>
        public sealed class Call
        {
            public string Tool, Session, Client;
            public JObject Arguments;
            internal HttpListenerContext Context;
            internal JToken Id;

            public void Reply(JObject answer) => Send(answer.ToString(Formatting.None), false);
            public void Fail(string reason) => Send(reason, true);

            void Send(string text, bool failed)
            {
                var result = new JObject { ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }), ["isError"] = failed };
                // Off the main thread, so a client that reads slowly cannot hold up the game.
                ThreadPool.QueueUserWorkItem(_ => Answer(Context, Id, result));
            }
        }

        /// <summary>Calls to be answered by the game, on its own thread.</summary>
        public readonly ConcurrentQueue<Call> Calls = new ConcurrentQueue<Call>();

        readonly HttpListener listener = new HttpListener();
        readonly ConcurrentDictionary<string, string> clients = new ConcurrentDictionary<string, string>();
        readonly string instructions;
        readonly JArray tools;

        /// <summary>Throws an exception when the port is taken.</summary>
        public McpServer(int port, string instructions, JArray tools)
        {
            this.instructions = instructions;
            this.tools = tools;
            listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
            listener.Start();
            new Thread(Listen) { IsBackground = true, Name = "MCP" }.Start();
        }

        public void Dispose() => listener.Close();

        void Listen()
        {
            while (true)
            {
                HttpListenerContext context;
                try { context = listener.GetContext(); }
                catch (Exception e) when (e is HttpListenerException || e is ObjectDisposedException || e is InvalidOperationException)
                {
                    if (!listener.IsListening) return;
                    continue;
                }
                ThreadPool.QueueUserWorkItem(_ => Receive(context));
            }
        }

        void Receive(HttpListenerContext context)
        {
            try
            {
                HttpListenerRequest request = context.Request;
                // Only browsers send an origin, and no web page has business here.
                if (request.Headers["Origin"] != null) { Close(context, 403); return; }
                if (request.Url.AbsolutePath.TrimEnd('/') != "/mcp") { Close(context, 404); return; }
                if (request.HttpMethod != "POST") { Close(context, 405); return; }
                string version = request.Headers["MCP-Protocol-Version"];
                if (version != null && !Versions.Contains(version)) { Close(context, 400); return; }

                JObject message;
                try { message = JObject.Parse(Read(request)); }
                catch (Exception e) when (e is JsonException || e is InvalidDataException) { Close(context, 400); return; }
                if (message["id"] == null) { Close(context, 202); return; }
                Handle(context, message);
            }
            catch (Exception e) when (e is IOException || e is HttpListenerException || e is ObjectDisposedException) { }  // the client went away
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
                Close(context, 500);
            }
        }

        static string Read(HttpListenerRequest request)
        {
            var buffer = new byte[LongestMessage + 1];
            int length = 0, read;
            while (length < buffer.Length && (read = request.InputStream.Read(buffer, length, buffer.Length - length)) > 0) length += read;
            if (length > LongestMessage) throw new InvalidDataException();
            return Encoding.UTF8.GetString(buffer, 0, length);
        }

        void Handle(HttpListenerContext context, JObject message)
        {
            JToken id = message["id"];
            var input = message["params"] as JObject ?? new JObject();
            switch ((message["method"] as JValue)?.Value as string)
            {
                case "initialize":
                    string session = Guid.NewGuid().ToString("N"), asked = Text(input["protocolVersion"]);
                    clients[session] = Text((input["clientInfo"] as JObject)?["name"]) ?? "Agent";
                    context.Response.Headers[SessionHeader] = session;
                    Answer(context, id, new JObject
                    {
                        ["protocolVersion"] = Versions.Contains(asked) ? asked : Versions[0],
                        ["capabilities"] = new JObject { ["tools"] = new JObject() },
                        ["serverInfo"] = new JObject { ["name"] = "mindsea", ["title"] = "识海 · 演法场", ["version"] = "1" },
                        ["instructions"] = instructions,
                    });
                    break;
                case "ping": Answer(context, id, new JObject()); break;
                case "tools/list": Answer(context, id, new JObject { ["tools"] = tools }); break;
                case "tools/call":
                    // An unknown session is one from before the game was restarted. It keeps working.
                    string caller = context.Request.Headers[SessionHeader] ?? "";
                    Calls.Enqueue(new Call
                    {
                        Context = context, Id = id, Session = caller, Client = clients.TryGetValue(caller, out string name) ? name : "Agent",
                        Tool = Text(input["name"]), Arguments = input["arguments"] as JObject ?? new JObject(),
                    });
                    break;
                default:
                    Write(context, new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JObject { ["code"] = -32601, ["message"] = "Method not found" } });
                    break;
            }
        }

        static string Text(JToken token) => token != null && token.Type == JTokenType.String ? (string)token : null;

        static void Answer(HttpListenerContext context, JToken id, JObject result)
            => Write(context, new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });

        static void Write(HttpListenerContext context, JObject message)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(message.ToString(Formatting.None));
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                context.Response.Close();
            }
            catch (Exception e) when (e is IOException || e is HttpListenerException || e is ObjectDisposedException || e is InvalidOperationException) { }
        }

        static void Close(HttpListenerContext context, int status)
        {
            try
            {
                context.Response.StatusCode = status;
                context.Response.Close();
            }
            catch (Exception e) when (e is IOException || e is HttpListenerException || e is ObjectDisposedException || e is InvalidOperationException) { }
        }
    }
}
