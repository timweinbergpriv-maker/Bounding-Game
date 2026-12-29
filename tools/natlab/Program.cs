using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Bounding.Net;

// Two games that find each other through an invitation and an answer, as in the real game but
// without a picture. lab.sh puts each of them behind a router of its own to see whether they get through.
//
//   natlab stun <address>...            answers address questions on port 3478 of each address
//   natlab host <folder> <server>...    opens a game, writes <folder>/invite and waits for <folder>/answer
//   natlab join <folder> <server>...    reads <folder>/invite and writes <folder>/answer
//
// NATLAB_NO_ANSWER=1 keeps the joining side from answering, which must fail behind routers.
// NATLAB_OUTAGE=1 goes on after the two have met: the host writes <folder>/met, both wait for the line
// to break, and are only content when they hear each other a second time without a new invitation.

const int StunPort = 3478;
const double Patience = 25;
const double OutagePatience = 90;
var comesBack = Environment.GetEnvironmentVariable("NATLAB_OUTAGE") == "1";

if (args is ["stun", .. var addresses] && addresses.Length > 0)
{
    await Task.WhenAll(addresses.Select(Answer));
    return 0;
}
if (args is not [("host" or "join") and var role, var folder, .. var servers])
{
    Console.Error.WriteLine("natlab stun <address>... | natlab host <folder> <server>... | natlab join <folder> <server>...");
    return 2;
}

var (invitePath, answerPath) = (Path.Combine(folder, "invite"), Path.Combine(folder, "answer"));
var watch = Stopwatch.StartNew();
var isHost = role == "host";
UdpTransport transport;
Invite? invite = null;
if (isHost)
{
    transport = UdpTransport.Host();
}
else
{
    while (!File.Exists(invitePath) && watch.Elapsed.TotalSeconds < Patience) Thread.Sleep(50);
    invite = File.Exists(invitePath) ? Invite.Parse(File.ReadAllText(invitePath)) : null;
    if (invite is null) return Fail("no invitation arrived");
    Say($"calls at {string.Join(", ", invite.EndPoints)}");
    transport = UdpTransport.Join(invite.EndPoints, TimeSpan.FromSeconds(Patience));
}

using (transport)
{
    var (peer, heard, written, knocked, meetings, broke) = (-1, false, false, false, 0, false);
    transport.Connected += who =>
    {
        peer = who;
        Say("connected");
        transport.Send(who, Encoding.UTF8.GetBytes($"hello from {role}"), Delivery.Reliable);
    };
    transport.Disconnected += (_, cause) =>
    {
        Say($"disconnected: {cause}");
        if (!comesBack || cause != DisconnectCause.TimedOut || meetings != 1) return;
        broke = true;
        if (!isHost) Say(transport.Rejoin() ? "calls again" : "has no way to call again");
    };
    transport.Received += (_, message, _) =>
    {
        Say($"heard \"{Encoding.UTF8.GetString(message)}\"");
        heard = true;
    };
    transport.AskForAddress(servers.Select(server => new IPEndPoint(IPAddress.Parse(server), StunPort)));

    while (watch.Elapsed.TotalSeconds < Patience && !heard)
    {
        transport.Poll();
        transport.Flush();
        Thread.Sleep(10);
        if (!written && transport.Search != AddressSearch.Asking)
        {
            written = true;
            var own = transport.Describe(answerTo: invite);
            Say($"seen at {transport.PublicEndPoint?.ToString() ?? "no public address"}, keeps port: {transport.KeepsPort}, home {own.Home}, IPv6 {own.Global}");
            if (isHost) File.WriteAllText(invitePath, own.Code);
            else if (Environment.GetEnvironmentVariable("NATLAB_NO_ANSWER") != "1") File.WriteAllText(answerPath, own.Code);
        }
        if (isHost && !knocked && File.Exists(answerPath) && Invite.Parse(File.ReadAllText(answerPath)) is { IsAnswer: true } answer)
        {
            knocked = true;
            Say($"knocks at {string.Join(", ", answer.EndPoints)}");
            transport.Knock(answer.EndPoints);
        }
    }
    if (heard && comesBack)
    {
        meetings = 1;
        heard = false;
        if (isHost) File.WriteAllText(Path.Combine(folder, "met"), "");
        var since = watch.Elapsed.TotalSeconds;
        while (watch.Elapsed.TotalSeconds - since < OutagePatience && !(broke && heard))
        {
            transport.Poll();
            transport.Flush();
            Thread.Sleep(10);
        }
        if (!broke) return Fail("the line never broke");
    }
    // The last word should still get out.
    for (var rounds = 0; rounds < 30; rounds++)
    {
        transport.Poll();
        transport.Flush();
        Thread.Sleep(10);
    }
    return heard ? 0 : Fail("nobody got through");
}

void Say(string text) => Console.WriteLine($"[{role} {watch.Elapsed.TotalSeconds,5:0.0}] {text}");

int Fail(string text)
{
    Say(text);
    return 1;
}

static async Task Answer(string address)
{
    using var socket = new UdpClient(new IPEndPoint(IPAddress.Parse(address), StunPort));
    while (true)
    {
        var question = await socket.ReceiveAsync();
        if (question.Buffer.Length == 20) await socket.SendAsync(Stun.Answering(question.Buffer, question.RemoteEndPoint), question.RemoteEndPoint);
    }
}
