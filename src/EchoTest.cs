using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Sts2Crossplay.EchoTest;

// Two-process data-channel echo. Usage:
//   dotnet run -- offerer     # prints offer SDP + ICE candidates, waits for answer
//   dotnet run -- answerer    # pastes offer, prints answer + ICE, waits for data
// Each process prints local signaling one line at a time, tagged so the
// operator can see what to paste into the other terminal. Loop ends after
// 10 ping/pong messages or on unrecoverable error.
internal static class Program
{
    // Keep delegate instances rooted so the native side can call them.
    private static DataChannelNative.DescriptionCallback? s_descCb;
    private static DataChannelNative.CandidateCallback? s_candCb;
    private static DataChannelNative.DataChannelCallback? s_dataChannelCb;
    private static DataChannelNative.OpenCallback? s_openCb;
    private static DataChannelNative.ClosedCallback? s_closedCb;
    private static DataChannelNative.MessageCallback? s_messageCb;

    private static int s_pc = -1;
    private static int s_dc = -1;
    private static readonly ManualResetEventSlim s_open = new(false);
    private static readonly ManualResetEventSlim s_done = new(false);
    private static int s_echoReceived;

    private static int Main(string[] args)
    {
        if (args.Length < 1 ||
            (args[0] != "offerer" &&
             args[0] != "answerer" &&
             args[0] != "inproc" &&
             args[0] != "signaling-inproc" &&
             args[0] != "steam-lobby-host" &&
             args[0] != "steam-lobby-client" &&
             args[0] != "steam-signaling-host" &&
             args[0] != "steam-signaling-client"))
        {
            Console.Error.WriteLine("usage: EchoTest {offerer|answerer|inproc|signaling-inproc|steam-lobby-host|steam-lobby-client|steam-signaling-host|steam-signaling-client}");
            return 2;
        }
        if (args[0] == "inproc") return InProcTest.Run();
        if (args[0] == "signaling-inproc") return SignalingEchoTest.Run();
        if (args[0] == "steam-lobby-host") return SteamLobbySmokeTest.RunHost(args[1..]);
        if (args[0] == "steam-lobby-client") return SteamLobbySmokeTest.RunClient(args[1..]);
        if (args[0] == "steam-signaling-host") return SteamSignalingSmokeTest.RunHost(args[1..]);
        if (args[0] == "steam-signaling-client") return SteamSignalingSmokeTest.RunClient(args[1..]);
        bool isOfferer = args[0] == "offerer";

        var config = BuildConfig();
        s_pc = DataChannelNative.rtcCreatePeerConnection(ref config);
        if (s_pc < 0) { Console.Error.WriteLine($"rtcCreatePeerConnection failed: {s_pc}"); return 1; }

        WireCallbacks();

        if (isOfferer)
        {
            s_dc = DataChannelNative.rtcCreateDataChannel(s_pc, "echo");
            if (s_dc < 0) { Console.Error.WriteLine($"rtcCreateDataChannel failed: {s_dc}"); return 1; }
            WireChannelCallbacks(s_dc);
            int r = DataChannelNative.rtcSetLocalDescription(s_pc, "offer");
            if (r < 0) { Console.Error.WriteLine($"rtcSetLocalDescription failed: {r}"); return 1; }

            // After OnOffer/OnCandidate print, operator pastes peer's answer
            // SDP + peer's candidates.
            Console.Error.WriteLine("Paste peer's ANSWER SDP (end with blank line):");
            string answerSdp = ReadBlockUntilBlank();
            DataChannelNative.rtcSetRemoteDescription(s_pc, answerSdp, "answer");
            ReadCandidatesLoop();
        }
        else
        {
            Console.Error.WriteLine("Paste peer's OFFER SDP (end with blank line):");
            string offerSdp = ReadBlockUntilBlank();
            int r = DataChannelNative.rtcSetRemoteDescription(s_pc, offerSdp, "offer");
            if (r < 0) { Console.Error.WriteLine($"rtcSetRemoteDescription failed: {r}"); return 1; }
            r = DataChannelNative.rtcSetLocalDescription(s_pc, "answer");
            if (r < 0) { Console.Error.WriteLine($"rtcSetLocalDescription failed: {r}"); return 1; }
            ReadCandidatesLoop();
        }

        if (!s_open.Wait(TimeSpan.FromSeconds(30)))
        {
            Console.Error.WriteLine("Data channel did not open within 30s");
            return 1;
        }
        Console.Error.WriteLine("DATA CHANNEL OPEN");

        // Ping-pong 10 times starting with offerer sending first.
        if (isOfferer)
        {
            for (int i = 1; i <= 10; i++) SendMessage($"ping-{i}");
            s_done.Wait(TimeSpan.FromSeconds(10));
        }
        else
        {
            s_done.Wait(TimeSpan.FromSeconds(30));
        }

        Console.Error.WriteLine($"Done. Echoed: {Volatile.Read(ref s_echoReceived)} messages.");
        DataChannelNative.rtcClosePeerConnection(s_pc);
        return s_echoReceived >= 10 ? 0 : 1;
    }

    private static DataChannelNative.RtcConfig BuildConfig()
    {
        // Single STUN server: google public.
        var stun = "stun:stun.l.google.com:19302";
        var arr = new IntPtr[1];
        arr[0] = Marshal.StringToCoTaskMemAnsi(stun);
        var gc = GCHandle.Alloc(arr, GCHandleType.Pinned);
        // We intentionally leak the stun string + handle for the process
        // lifetime; this is a single-shot echo test, not a long-running
        // service. Production wrappers must free these.
        _ = gc;

        var cfg = new DataChannelNative.RtcConfig
        {
            iceServers = Marshal.UnsafeAddrOfPinnedArrayElement(arr, 0),
            iceServersCount = 1,
        };
        return cfg;
    }

    private static void WireCallbacks()
    {
        s_descCb = (pc, sdp, type, user) =>
        {
            var sdpStr = DataChannelNative.AnsiToString(sdp) ?? "";
            var typeStr = DataChannelNative.AnsiToString(type) ?? "";
            Console.Out.WriteLine($"===== LOCAL SDP ({typeStr}) =====");
            Console.Out.WriteLine(sdpStr);
            Console.Out.WriteLine();
        };
        s_candCb = (pc, cand, mid, user) =>
        {
            var candStr = DataChannelNative.AnsiToString(cand) ?? "";
            var midStr = DataChannelNative.AnsiToString(mid) ?? "";
            Console.Out.WriteLine($"CAND|{midStr}|{candStr}");
        };
        s_dataChannelCb = (pc, dc, user) =>
        {
            // Answerer receives remote-created data channel here.
            s_dc = dc;
            WireChannelCallbacks(dc);
        };
        DataChannelNative.rtcSetLocalDescriptionCallback(s_pc, s_descCb);
        DataChannelNative.rtcSetLocalCandidateCallback(s_pc, s_candCb);
        DataChannelNative.rtcSetDataChannelCallback(s_pc, s_dataChannelCb);
    }

    private static void WireChannelCallbacks(int dc)
    {
        s_openCb = (id, user) => s_open.Set();
        s_closedCb = (id, user) => s_done.Set();
        s_messageCb = (id, msgPtr, size, user) =>
        {
            if (size < 0) return; // binary length negatives = string terminator sentinel varies by binding
            var bytes = new byte[size];
            Marshal.Copy(msgPtr, bytes, 0, size);
            var text = Encoding.UTF8.GetString(bytes);
            Console.Error.WriteLine($"RECV [{id}]: {text}");
            if (Interlocked.Increment(ref s_echoReceived) >= 10) s_done.Set();
            // Echo back if we received a ping.
            if (text.StartsWith("ping-")) SendMessage(text.Replace("ping-", "pong-"));
        };
        DataChannelNative.rtcSetOpenCallback(dc, s_openCb);
        DataChannelNative.rtcSetClosedCallback(dc, s_closedCb);
        DataChannelNative.rtcSetMessageCallback(dc, s_messageCb);
    }

    private static void SendMessage(string msg)
    {
        var bytes = Encoding.UTF8.GetBytes(msg);
        int r = DataChannelNative.rtcSendMessage(s_dc, bytes, bytes.Length);
        if (r < 0) Console.Error.WriteLine($"rtcSendMessage failed: {r}");
        else Console.Error.WriteLine($"SENT [{s_dc}]: {msg}");
    }

    private static string ReadBlockUntilBlank()
    {
        var sb = new StringBuilder();
        string? line;
        while ((line = Console.In.ReadLine()) != null)
        {
            if (line.Length == 0) break;
            sb.AppendLine(line);
        }
        return sb.ToString();
    }

    // Read `CAND|<mid>|<candidate>` lines from stdin until a blank line.
    private static void ReadCandidatesLoop()
    {
        Console.Error.WriteLine(
            "Paste peer's candidates (CAND|<mid>|<cand>), blank line when done:");
        string? line;
        while ((line = Console.In.ReadLine()) != null)
        {
            if (line.Length == 0) break;
            if (!line.StartsWith("CAND|"))
            {
                Console.Error.WriteLine($"(ignored malformed line: {line})");
                continue;
            }
            var parts = line.Split('|', 3);
            if (parts.Length < 3) continue;
            DataChannelNative.rtcAddRemoteCandidate(s_pc, parts[2], parts[1]);
        }
    }
}
