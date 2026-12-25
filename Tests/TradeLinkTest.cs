using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

internal static class TradeLinkTest
{
    private const string Origin = "https://pathofexile2.com", Other = "https://www.pathofexile.com";
    private const string First = "0123456789abcdef0123456789abcdef", Second = "ffffffffeeeeeeeeddddddddcccccccc";
    private const string Events = "GET /v1/events/", State = "POST /v1/state/";

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Trade link: " + message);
    }

    private sealed class Request : IDisposable
    {
        private readonly TcpClient client;
        private readonly StreamReader response;
        internal readonly string Status, Headers;

        internal Request(TradeLink link, string path, string body = null, string origin = Origin, string extra = "")
        {
            client = new TcpClient { ReceiveTimeout = 4000, SendTimeout = 2000 };
            client.Connect(IPAddress.Loopback, link.BoundPort);
            NetworkStream stream = client.GetStream();
            string headers = path + " HTTP/1.1\r\nHost: 127.0.0.1:" + link.BoundPort + "\r\nOrigin: " + origin + "\r\n" + extra;
            if (body != null)
                headers += "Content-Type: text/plain;charset=UTF-8\r\nContent-Length: " + body.Length + "\r\n";
            byte[] data = Encoding.ASCII.GetBytes(headers + "\r\n" + body);
            stream.Write(data, 0, data.Length);
            response = new StreamReader(stream, Encoding.ASCII);
            Status = response.ReadLine();
            string line;
            Headers = "";
            while (!String.IsNullOrEmpty(line = response.ReadLine())) Headers += line + "\n";
        }

        internal void Event(string value)
        {
            string actual = response.ReadLine();
            Check(actual == "data: " + value && response.ReadLine() == "", "expected " + value + ", got " + actual);
        }

        internal void Command(string value)
        {
            long stamp;
            string[] parts = response.ReadLine().Split(',');
            Check(parts.Length == 2 && parts[0] == "data: " + value &&
                long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out stamp) &&
                Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - stamp) < 3000 &&
                response.ReadLine() == "", "invalid command " + value);
        }

        public void Dispose() { response.Dispose(); client.Close(); }
    }

    private static void Expect(TradeLink link, int status, string path, string body = null, string origin = Origin, string extra = "")
    {
        using (var req = new Request(link, path, body, origin, extra))
        {
            Check(req.Status.StartsWith("HTTP/1.1 " + status + " "), path + " returned " + req.Status);
            if (status == 204) Check(req.Headers.Contains("Access-Control-Allow-Origin: " + origin + "\n"), "origin missing");
        }
    }

    internal static void Run()
    {
        long now = 0;
        using (var link = new TradeLink(0, () => Interlocked.Read(ref now)))
        {
            link.Start();
            Check(link.Current == null && !link.TrySend(null, "arm"), "unexpected initial connection");
            using (var closed = new TcpClient()) closed.Connect(IPAddress.Loopback, link.BoundPort);
            foreach (string bad in new[] { "", "null", "http://pathofexile.com", Origin + ".invalid", Origin + ":8080" })
            {
                using (var req = new Request(link, Events + First, null, bad))
                    Check(req.Status.Contains("400") && !req.Headers.Contains("Access-Control-Allow-Origin"), "accepted " + bad);
            }
            Expect(link, 400, Events + First, null, Origin, "Host: invalid\r\n");
            Expect(link, 400, Events + First + "?junk");
            Expect(link, 400, "POST /v1/arm/" + First, "arm");
            Expect(link, 400, State + First, "1,1,1,search,0", Origin, "Transfer-Encoding: chunked\r\n");
            Expect(link, 400, State + First, new string('x', 65));
            Expect(link, 409, State + First, "1,1,1,search,0");
            Expect(link, 204, "OPTIONS /v1/state/" + First, null, Origin,
                "Access-Control-Request-Method: POST\r\nAccess-Control-Request-Private-Network: true\r\n");

            using (var events = new Request(link, Events + First))
            {
                events.Event("ready");
                Check(link.Current == null, "linked before receiving status");
                using (var other = new Request(link, Events + Second)) other.Event("busy");
                Expect(link, 409, State + Second, "1,1,1,search,0");
                Expect(link, 409, State + First, "1,1,1,search,0", Other);
                foreach (string bad in new[] { "0,1,1,search,0", "1,1,1,search,0,0", "1,2,1,search,0", "arm",
                    "1,0,1,arm,0", "1,1,1,pause,-1", "1,1,1,pause,3600001", "1,1,1,search,0\n", "1,1,1,search,0\0" })
                    Expect(link, 400, State + First, bad);

                Expect(link, 204, State + First, "1,0,0,wait,0");
                var prior = link.Current;
                Check(prior.Id == First && !prior.Armed && !prior.Live && prior.Sequence == 1, "incorrect initial state");
                Check(!link.TrySend(prior, "stop") && !link.TrySend(prior, "toggle"), "accepted invalid action");
                Check(link.TrySend(prior, "arm") && !link.TrySend(prior, "arm"), "duplicate request");
                events.Command("arm");
                Expect(link, 204, State + First, "2,1,0,wait,0");
                Check(!link.TrySend(prior, "arm") && link.TrySend(link.Current, "start"), "stale status accepted");
                events.Command("start");
                Expect(link, 204, State + First, "4,1,1,pause,4000");
                Expect(link, 409, State + First, "3,0,0,wait,0");
                Expect(link, 409, State + First, "4,0,0,wait,0");
                Interlocked.Exchange(ref now, 1250);
                Check(link.Current.Mode == "pause" && link.Current.LeftMs == 2750, "countdown does not advance independently");
                Check(link.TrySend(link.Current, "stop"), "missing stop");
                events.Command("stop");
                Expect(link, 204, State + First, "5,1,0,wait,0");
                Check(link.TrySend(link.Current, "disarm"), "missing disarm");
                events.Command("disarm");
                Interlocked.Exchange(ref now, 2150);
                events.Event("ping");
                Expect(link, 204, State + First, "bye");
                Check(link.Current == null, "unlink left an active connection");
            }

            using (var events = new Request(link, Events + Second, null, Other))
            {
                events.Event("ready");
                Expect(link, 204, State + Second, "1,0,1,search,0", Other);
                var last = link.Current;
                Interlocked.Add(ref now, 7001);
                Check(link.Current == null && !link.TrySend(last, "arm"), "accepted command after expiry");
                Expect(link, 409, State + Second, "2,0,1,search,0", Other);
            }
            using (var events = new Request(link, Events + First))
            {
                events.Event("ready");
                Expect(link, 204, State + First, "1,1,0,limited,0");
            }
            using (var reload = new Request(link, Events + Second))
            {
                reload.Event("ready");
                Check(link.Current == null, "reload inherited the previous tab's report");
                Expect(link, 204, State + Second, "1,0,0,wait,0");
            }
            Check(SpinWait.SpinUntil(() => link.Current == null, 2000), "closed tab retained ownership");
        }
    }
}
