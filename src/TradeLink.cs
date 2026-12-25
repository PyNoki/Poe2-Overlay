using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// One explicitly linked tab can report a few status values. Only the desktop
// can request a state change, over that tab's existing server-sent event stream.
internal sealed class TradeLink : IDisposable
{
    internal const int Port = 47831;
    private const int MaxAge = 7000, PingInterval = 2000, RequestTimeout = 2000;
    private const int MaxClients = 8, MaxHeader = 8192, MaxBody = 64;
    private readonly object gate = new object();
    private readonly TcpListener listener;
    private readonly Func<long> clock;
    private volatile bool stopped;
    private int clients;
    private Session active;
    internal int BoundPort { get; private set; }

    private sealed class Session
    {
        internal string Origin, Id, Signal;
        internal long LastSeen;
        internal State Report;
        internal int Sent;
    }

    internal sealed class State
    {
        internal readonly string Id, Mode;
        internal readonly bool Armed, Live;
        internal readonly int Sequence;
        private readonly Func<long> clock;
        private readonly long ends;

        internal State(string id, int sequence, bool armed, bool live, string mode, int left, Func<long> clock)
        {
            Id = id;
            Sequence = sequence;
            Armed = armed;
            Live = live;
            Mode = mode;
            this.clock = clock;
            ends = clock() + left;
        }

        internal int LeftMs { get { return (int)Math.Max(0, ends - clock()); } }
    }

    internal TradeLink(int port = Port, Func<long> clock = null)
    {
        var elapsed = Stopwatch.StartNew();
        this.clock = clock ?? (() => elapsed.ElapsedMilliseconds);
        listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
    }

    internal void Start()
    {
        if (stopped) throw new ObjectDisposedException("TradeLink");
        if (BoundPort != 0) return;
        listener.Start(MaxClients);
        BoundPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        new Thread(Accept) { IsBackground = true, Name = "Trade tab link" }.Start();
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (stopped) return;
            stopped = true;
            active = null;
            Monitor.PulseAll(gate);
        }
        listener.Stop();
    }

    private bool Connected
    {
        get { return active != null && clock() - active.LastSeen < MaxAge; }
    }

    internal State Current
    {
        get { lock (gate) return Connected ? active.Report : null; }
    }

    // The UI must never wait on socket I/O. Allow one explicit target per
    // report and discard it when the stream ends, even on an immediate relink.
    internal bool TrySend(State snapshot, string command)
    {
        lock (gate)
        {
            if (snapshot == null || snapshot != Current || active.Sent == snapshot.Sequence ||
                active.Signal != null) return false;
            if (command != (snapshot.Armed ? "disarm" : "arm") && command != (snapshot.Live ? "stop" : "start"))
                return false;
            active.Signal = command + "," + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            active.Sent = snapshot.Sequence;
            Monitor.PulseAll(gate);
            return true;
        }
    }

    private void Accept()
    {
        while (!stopped)
        {
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                if (Interlocked.Increment(ref clients) > MaxClients || stopped)
                {
                    Interlocked.Decrement(ref clients);
                    client.Close();
                }
                else ThreadPool.QueueUserWorkItem(Serve, client);
            }
            catch (ObjectDisposedException) { return; }
            catch (InvalidOperationException) { return; }
            catch (SocketException) { if (!stopped) Thread.Sleep(100); }
        }
    }

    private void Serve(object connection)
    {
        try
        {
            using (var client = (TcpClient)connection)
            {
                client.NoDelay = true;
                client.SendTimeout = RequestTimeout;
                NetworkStream stream = client.GetStream();
                var request = ReadRequest(stream);
                if (request == null)
                {
                    Reply(stream, "400 Bad Request", null);
                    return;
                }
                if (request.Preflight)
                    Reply(stream, "204 No Content", request.Origin,
                        "Access-Control-Allow-Methods: GET, POST\r\nAccess-Control-Allow-Headers: Content-Type\r\n" +
                        "Access-Control-Allow-Private-Network: true\r\n");
                else if (request.Events)
                    Events(client, stream, request);
                else
                    Reply(stream, Report(request), request.Origin);
            }
        }
        catch (IOException) { } // Navigation, tab closure or an incomplete request.
        catch (SocketException) { }
        catch (InvalidOperationException) { } // Socket closed before GetStream.
        finally { Interlocked.Decrement(ref clients); }
    }

    private void Events(TcpClient client, NetworkStream stream, Request request)
    {
        var session = new Session { Id = request.Id, Origin = request.Origin, LastSeen = clock() };
        bool accepted;
        lock (gate)
        {
            // A page reload can open the new stream before the previous one
            // processes EOF. Let it observe a close without evicting a live tab.
            if (Connected)
            {
                Monitor.PulseAll(gate);
                Monitor.Wait(gate, 250);
            }
            accepted = !stopped && !Connected;
            if (accepted) active = session;
        }
        try
        {
            Reply(stream, "200 OK", request.Origin, "Content-Type: text/event-stream\r\n", true);
            Write(stream, accepted ? "data: ready\n\n" : "data: busy\n\n");
            if (!accepted) return;
            long ping = clock() + PingInterval;
            // A readable socket here means EOF or unexpected additional input.
            while (!client.Client.Poll(0, SelectMode.SelectRead))
            {
                string signal;
                lock (gate)
                {
                    if (session != active || !Connected) break;
                    signal = session.Signal;
                    session.Signal = null;
                    if (signal == null && clock() < ping)
                    {
                        Monitor.Wait(gate, 150);
                        continue;
                    }
                }
                Write(stream, "data: " + (signal ?? "ping") + "\n\n");
                if (signal == null) ping = clock() + PingInterval;
            }
        }
        finally
        {
            lock (gate)
            {
                if (active == session)
                {
                    active = null;
                    Monitor.PulseAll(gate);
                }
            }
        }
    }

    private string Report(Request request)
    {
        lock (gate)
        {
            if (!Connected || request.Id != active.Id || request.Origin != active.Origin) return "409 Conflict";
            if (request.Body == "bye")
            {
                active = null;
                Monitor.PulseAll(gate);
            }
            else
            {
                var parts = request.Body.Split(',');
                int sequence, left;
                if (parts.Length != 5 || !Number(parts[0], out sequence) || sequence <= 0 ||
                    (parts[1] != "0" && parts[1] != "1") || (parts[2] != "0" && parts[2] != "1") ||
                    !Regex.IsMatch(parts[3], @"\A(wait|search|pause|off|limited|error)\z") ||
                    !Number(parts[4], out left) || left > 3600000) return "400 Bad Request";
                if (active.Report != null && sequence <= active.Report.Sequence) return "409 Conflict";
                active.Report = new State(active.Id, sequence, parts[1] == "1", parts[2] == "1", parts[3], left, clock);
                active.LastSeen = clock();
            }
            return "204 No Content";
        }
    }

    private static bool Number(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && text.IndexOf('\0') < 0;
    }

    private sealed class Request
    {
        internal string Origin, Id, Body;
        internal bool Events, Preflight;
    }

    // One length-delimited request per connection. Never accept absolute URLs,
    // forwarded hosts, chunked bodies or ambiguous framing on this local port.
    private Request ReadRequest(NetworkStream stream)
    {
        var timer = Stopwatch.StartNew();
        var buffer = new byte[MaxHeader + MaxBody];
        int count = 0, end = 0;
        while (end == 0 && count < MaxHeader)
        {
            int first = Math.Max(3, count);
            if (!Read(stream, buffer, ref count, MaxHeader, timer)) return null;
            for (int i = first; i < count; i++)
                if (buffer[i - 3] == 13 && buffer[i - 2] == 10 && buffer[i - 1] == 13 && buffer[i] == 10)
                {
                    end = i + 1;
                    break;
                }
        }
        if (end == 0) return null;
        string[] lines = Encoding.ASCII.GetString(buffer, 0, end - 4).Split(new[] { "\r\n" }, StringSplitOptions.None);
        var match = Regex.Match(lines[0], @"\A(GET|POST|OPTIONS) /v1/(events|state)/([a-f0-9]{32}) HTTP/1\.[01]\z");
        if (!match.Success) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0 || Regex.IsMatch(lines[i], @"[\r\n\0]")) return null;
            string name = lines[i].Substring(0, colon);
            if (!Regex.IsMatch(name, @"\A[a-zA-Z0-9-]+\z") || headers.ContainsKey(name)) return null;
            headers[name] = lines[i].Substring(colon + 1).Trim(' ', '\t');
        }
        string host, origin;
        if (headers.ContainsKey("Transfer-Encoding") || headers.ContainsKey("Expect") ||
            !headers.TryGetValue("Host", out host) || host != "127.0.0.1:" + BoundPort ||
            !headers.TryGetValue("Origin", out origin) ||
            !Regex.IsMatch(origin, @"\Ahttps://(www\.)?pathofexile2?\.com\z")) return null;
        var request = new Request { Id = match.Groups[3].Value, Origin = origin,
            Preflight = match.Groups[1].Value == "OPTIONS", Events = match.Groups[2].Value == "events" };
        string method = match.Groups[1].Value;
        if (request.Preflight && !headers.TryGetValue("Access-Control-Request-Method", out method)) return null;
        if (method != (request.Events ? "GET" : "POST")) return null;

        string length, type;
        int size = 0;
        if (headers.TryGetValue("Content-Length", out length) &&
            (!Number(length, out size) || size > MaxBody)) return null;
        if (count > end + size) return null;
        if (request.Events || request.Preflight) return size == 0 ? request : null;
        if (size == 0 || !headers.TryGetValue("Content-Type", out type) ||
            !Regex.IsMatch(type, @"\Atext/plain(; *charset=utf-8)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return null;
        while (count < end + size)
            if (!Read(stream, buffer, ref count, end + size, timer)) return null;
        request.Body = Encoding.ASCII.GetString(buffer, end, size);
        return request;
    }

    private static bool Read(NetworkStream stream, byte[] buffer, ref int count, int limit, Stopwatch timer)
    {
        int remaining = RequestTimeout - (int)timer.ElapsedMilliseconds;
        if (remaining <= 0) return false;
        stream.ReadTimeout = remaining;
        int received = stream.Read(buffer, count, limit - count);
        count += received;
        return received != 0;
    }

    private static void Reply(NetworkStream stream, string status, string origin, string extra = "", bool events = false)
    {
        Write(stream, "HTTP/1.1 " + status + "\r\nConnection: close\r\nCache-Control: no-store\r\n" +
            "X-Content-Type-Options: nosniff\r\n" + extra +
            (origin == null ? "" : "Access-Control-Allow-Origin: " + origin + "\r\nVary: Origin\r\n") +
            (events || status == "204 No Content" ? "" : "Content-Length: 0\r\n") + "\r\n");
    }

    private static void Write(NetworkStream stream, string message)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(message);
        stream.Write(bytes, 0, bytes.Length);
    }
}
