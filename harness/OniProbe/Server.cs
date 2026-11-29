using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace OniProbe
{
    /// <summary>One HTTP request, handed from the socket thread to the main thread.</summary>
    public sealed class Req
    {
        public string Path = "";
        public readonly Dictionary<string, string> Q = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly ManualResetEventSlim done = new ManualResetEventSlim(false);
        private string response = "";
        private int completed;

        public bool Has(string k) => Q.ContainsKey(k);
        public string Get(string k, string dflt = null) => Q.TryGetValue(k, out string v) ? v : dflt;
        public float GetF(string k, float dflt) => Q.TryGetValue(k, out string v) && v.Length > 0 ? float.Parse(v, CultureInfo.InvariantCulture) : dflt;
        public int GetI(string k, int dflt) => Q.TryGetValue(k, out string v) && v.Length > 0 ? int.Parse(v, CultureInfo.InvariantCulture) : dflt;
        public bool GetB(string k, bool dflt) => Q.TryGetValue(k, out string v) ? (v == "" || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) : dflt;

        /// <summary>Completes the request (first call wins). Safe from any thread.</summary>
        public void Reply(string text)
        {
            if (Interlocked.Exchange(ref completed, 1) != 0)
            {
                return;
            }
            response = text ?? "";
            done.Set();
        }

        public bool IsDone => completed != 0;

        internal string Wait(int ms) => done.Wait(ms) ? response : "ERR timed out waiting for the main thread after " + (ms / 1000) + " s";
    }

    /// <summary>
    /// Loopback-only HTTP endpoint. Background threads do socket I/O only; every request is queued and executed by
    /// <see cref="Driver"/> on the Unity main thread.
    /// </summary>
    internal static class Server
    {
        private static readonly ConcurrentQueue<Req> queue = new ConcurrentQueue<Req>();
        private static TcpListener listener;
        public static int Port;

        public static bool TryDequeue(out Req r) => queue.TryDequeue(out r);

        public static void Start(int port)
        {
            if (listener != null)
            {
                return;
            }
            Port = port;
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            new Thread(AcceptLoop) { IsBackground = true, Name = "OniProbeServer" }.Start();
        }

        private static void AcceptLoop()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch
                {
                    return;
                }
                ThreadPool.QueueUserWorkItem(_ => Serve(client));
            }
        }

        private static void Serve(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 5000;
                    NetworkStream stream = client.GetStream();
                    StreamReader reader = new StreamReader(stream, Encoding.UTF8);
                    string first = reader.ReadLine();
                    string line;
                    while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                    {
                    }
                    string body;
                    if (first == null || !first.StartsWith("GET ", StringComparison.Ordinal))
                    {
                        body = "ERR only GET is supported";
                    }
                    else
                    {
                        Req req = Parse(first.Split(' ')[1]);
                        // Long-running commands (run, input, wait) carry their own timeout; allow it plus a margin.
                        int waitMs = 330000;
                        queue.Enqueue(req);
                        body = req.Wait(waitMs);
                    }
                    byte[] payload = Encoding.UTF8.GetBytes(body ?? "");
                    byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " +
                        payload.Length + "\r\nConnection: close\r\n\r\n");
                    stream.Write(head, 0, head.Length);
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush();
                }
            }
            catch
            {
                // Client went away; nothing to report.
            }
        }

        private static Req Parse(string target)
        {
            Req req = new Req();
            int qi = target.IndexOf('?');
            req.Path = Uri.UnescapeDataString(qi < 0 ? target : target.Substring(0, qi)).Trim('/');
            if (qi >= 0)
            {
                foreach (string pair in target.Substring(qi + 1).Split('&'))
                {
                    if (pair.Length == 0)
                    {
                        continue;
                    }
                    int eq = pair.IndexOf('=');
                    if (eq < 0)
                    {
                        req.Q[Unescape(pair)] = "";
                    }
                    else
                    {
                        req.Q[Unescape(pair.Substring(0, eq))] = Unescape(pair.Substring(eq + 1));
                    }
                }
            }
            return req;
        }

        private static string Unescape(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
    }
}
