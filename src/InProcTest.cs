using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Sts2Crossplay.EchoTest;

// Single-process end-to-end validation: builds two PeerConnection handles
// in the SAME process, wires their SDP / ICE callbacks directly together
// (no stdio, no operator copy-paste), waits for data channel OPEN, runs
// 10 ping/pong messages, then exits. Proves libdatachannel links correctly
// through P/Invoke and all of: create PC → create DC → set local desc →
// exchange SDP + candidates → OPEN → send/recv bytes. The 2-process mode
// (offerer/answerer) is kept for human copy-paste testing of the stdio
// signaling path.
internal static class InProcTest
{
    public static int Run()
    {
        // Keep delegate instances rooted — callbacks are invoked on native
        // threads and GC of the trampolines would crash the next callback.
        DataChannelNative.DescriptionCallback? offerDesc = null;
        DataChannelNative.CandidateCallback?   offerCand = null;
        DataChannelNative.DescriptionCallback? answerDesc = null;
        DataChannelNative.CandidateCallback?   answerCand = null;
        DataChannelNative.DataChannelCallback? answerDc  = null;
        DataChannelNative.OpenCallback?    offerOpen     = null;
        DataChannelNative.OpenCallback?    answerOpen    = null;
        DataChannelNative.MessageCallback? offerMsg      = null;
        DataChannelNative.MessageCallback? answerMsg     = null;

        var offerOpened  = new ManualResetEventSlim(false);
        var answerOpened = new ManualResetEventSlim(false);
        var done         = new ManualResetEventSlim(false);

        int pongsReceived = 0;
        int pingsReceived = 0;

        var cfgOffer  = BuildConfig();
        var cfgAnswer = BuildConfig();

        int pcA = DataChannelNative.rtcCreatePeerConnection(ref cfgOffer);
        if (pcA < 0) { Console.Error.WriteLine($"offer pc create failed: {pcA}"); return 1; }
        int pcB = DataChannelNative.rtcCreatePeerConnection(ref cfgAnswer);
        if (pcB < 0) { Console.Error.WriteLine($"answer pc create failed: {pcB}"); return 1; }

        // --- Description plumbing: A's local → B's remote and vice versa ---
        offerDesc = (pc, sdpPtr, typePtr, _) =>
        {
            var sdp  = DataChannelNative.AnsiToString(sdpPtr) ?? "";
            var type = DataChannelNative.AnsiToString(typePtr) ?? "";
            Console.Error.WriteLine($"[A] local {type} SDP ({sdp.Length} bytes) → B remote");
            DataChannelNative.rtcSetRemoteDescription(pcB, sdp, type);
        };
        answerDesc = (pc, sdpPtr, typePtr, _) =>
        {
            var sdp  = DataChannelNative.AnsiToString(sdpPtr) ?? "";
            var type = DataChannelNative.AnsiToString(typePtr) ?? "";
            Console.Error.WriteLine($"[B] local {type} SDP ({sdp.Length} bytes) → A remote");
            DataChannelNative.rtcSetRemoteDescription(pcA, sdp, type);
        };
        DataChannelNative.rtcSetLocalDescriptionCallback(pcA, offerDesc);
        DataChannelNative.rtcSetLocalDescriptionCallback(pcB, answerDesc);

        // --- Candidate plumbing: A's candidate → B and vice versa ---
        offerCand = (pc, candPtr, midPtr, _) =>
        {
            var cand = DataChannelNative.AnsiToString(candPtr) ?? "";
            var mid  = DataChannelNative.AnsiToString(midPtr) ?? "";
            DataChannelNative.rtcAddRemoteCandidate(pcB, cand, mid);
        };
        answerCand = (pc, candPtr, midPtr, _) =>
        {
            var cand = DataChannelNative.AnsiToString(candPtr) ?? "";
            var mid  = DataChannelNative.AnsiToString(midPtr) ?? "";
            DataChannelNative.rtcAddRemoteCandidate(pcA, cand, mid);
        };
        DataChannelNative.rtcSetLocalCandidateCallback(pcA, offerCand);
        DataChannelNative.rtcSetLocalCandidateCallback(pcB, answerCand);

        // --- Answerer receives the incoming data channel asynchronously ---
        int dcA = -1;
        int dcB = -1;

        answerDc = (pc, dc, _) =>
        {
            dcB = dc;
            answerMsg = (id, msgPtr, size, _) =>
            {
                if (size < 0) return;
                var bytes = new byte[size];
                Marshal.Copy(msgPtr, bytes, 0, size);
                var text = Encoding.UTF8.GetString(bytes);
                Console.Error.WriteLine($"[B] recv: {text}");
                if (text.StartsWith("ping-"))
                {
                    Interlocked.Increment(ref pingsReceived);
                    var pong = Encoding.UTF8.GetBytes(text.Replace("ping-", "pong-"));
                    DataChannelNative.rtcSendMessage(id, pong, pong.Length);
                }
            };
            answerOpen = (id, _) =>
            {
                Console.Error.WriteLine("[B] data channel OPEN");
                answerOpened.Set();
            };
            DataChannelNative.rtcSetOpenCallback(dc, answerOpen);
            DataChannelNative.rtcSetMessageCallback(dc, answerMsg);
        };
        DataChannelNative.rtcSetDataChannelCallback(pcB, answerDc);

        // --- Offerer creates the data channel and sends pings on OPEN ---
        dcA = DataChannelNative.rtcCreateDataChannel(pcA, "echo");
        if (dcA < 0) { Console.Error.WriteLine($"offer dc create failed: {dcA}"); return 1; }
        offerMsg = (id, msgPtr, size, _) =>
        {
            if (size < 0) return;
            var bytes = new byte[size];
            Marshal.Copy(msgPtr, bytes, 0, size);
            var text = Encoding.UTF8.GetString(bytes);
            Console.Error.WriteLine($"[A] recv: {text}");
            if (text.StartsWith("pong-"))
            {
                int got = Interlocked.Increment(ref pongsReceived);
                if (got >= 10) done.Set();
            }
        };
        offerOpen = (id, _) =>
        {
            Console.Error.WriteLine("[A] data channel OPEN; sending 10 pings");
            offerOpened.Set();
            for (int i = 1; i <= 10; i++)
            {
                var msg = Encoding.UTF8.GetBytes($"ping-{i}");
                int rr = DataChannelNative.rtcSendMessage(dcA, msg, msg.Length);
                if (rr < 0) Console.Error.WriteLine($"[A] send failed: {rr}");
            }
        };
        DataChannelNative.rtcSetOpenCallback(dcA, offerOpen);
        DataChannelNative.rtcSetMessageCallback(dcA, offerMsg);

        // --- Kick off signaling: offerer drafts an offer. That triggers
        //     offerDesc → B remote → B's auto-negotiation emits an answer
        //     → answerDesc → A remote → ICE gathering → OPEN on both sides. ---
        int r = DataChannelNative.rtcSetLocalDescription(pcA, "offer");
        if (r < 0) { Console.Error.WriteLine($"set-local-desc failed: {r}"); return 1; }

        // Wait up to 30s for both sides open + 10 pongs received.
        if (!offerOpened.Wait(TimeSpan.FromSeconds(30)) ||
            !answerOpened.Wait(TimeSpan.FromSeconds(30)))
        {
            Console.Error.WriteLine("timeout: data channel did not reach OPEN within 30s");
            return 1;
        }
        if (!done.Wait(TimeSpan.FromSeconds(10)))
        {
            Console.Error.WriteLine($"timeout: received {pongsReceived}/10 pongs within 10s");
            return 1;
        }

        Console.Error.WriteLine($"SUCCESS — pings received on B: {pingsReceived}, pongs received on A: {pongsReceived}");

        // Cleanup. Keep it minimal — process is exiting anyway.
        DataChannelNative.rtcClosePeerConnection(pcA);
        DataChannelNative.rtcClosePeerConnection(pcB);

        // Silence the "unused local" warnings for rooted delegate references.
        GC.KeepAlive(offerDesc);
        GC.KeepAlive(offerCand);
        GC.KeepAlive(offerOpen);
        GC.KeepAlive(offerMsg);
        GC.KeepAlive(answerDesc);
        GC.KeepAlive(answerCand);
        GC.KeepAlive(answerDc);
        GC.KeepAlive(answerOpen);
        GC.KeepAlive(answerMsg);

        return 0;
    }

    private static DataChannelNative.RtcConfig BuildConfig(string[]? iceServerUrls = null)
    {
        iceServerUrls ??= ["stun:stun.l.google.com:19302"];
        var arr = new IntPtr[iceServerUrls.Length];
        for (int i = 0; i < iceServerUrls.Length; i++)
        {
            arr[i] = Marshal.StringToCoTaskMemAnsi(iceServerUrls[i]);
        }
        GCHandle.Alloc(arr, GCHandleType.Pinned); // leak — single-run tool
        return new DataChannelNative.RtcConfig
        {
            iceServers = Marshal.UnsafeAddrOfPinnedArrayElement(arr, 0),
            iceServersCount = arr.Length,
        };
    }
}
