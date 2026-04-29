using System;
using System.Threading;
using System.Threading.Tasks;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class NativePeerConnection : IPeerConnection
{
    private readonly int _pc;
    private readonly TaskCompletionSource<IDataChannel> _open =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DataChannelNative.DescriptionCallback? _descriptionCallback;
    private DataChannelNative.CandidateCallback? _candidateCallback;
    private DataChannelNative.DataChannelCallback? _dataChannelCallback;
    private DataChannelNative.OpenCallback? _openCallback;
    private bool _disposed;

    public NativePeerConnection(int pc)
    {
        _pc = pc;
        _descriptionCallback = (_, sdp, type, _) =>
            LocalDescription?.Invoke(
                DataChannelNative.AnsiToString(sdp) ?? "",
                DataChannelNative.AnsiToString(type) ?? "");
        _candidateCallback = (_, candidate, mid, _) =>
            LocalCandidate?.Invoke(
                DataChannelNative.AnsiToString(candidate) ?? "",
                DataChannelNative.AnsiToString(mid) ?? "");
        _dataChannelCallback = (_, dc, _) => WireOpen(dc);
        DataChannelNative.rtcSetLocalDescriptionCallback(_pc, _descriptionCallback);
        DataChannelNative.rtcSetLocalCandidateCallback(_pc, _candidateCallback);
        DataChannelNative.rtcSetDataChannelCallback(_pc, _dataChannelCallback);
    }

    public event Action<string, string>? LocalDescription;
    public event Action<string, string>? LocalCandidate;

    public IDataChannel? CreateDataChannel(string label)
    {
        var dc = DataChannelNative.rtcCreateDataChannel(_pc, label);
        if (dc < 0) throw new InvalidOperationException($"rtcCreateDataChannel failed: {dc}");
        WireOpen(dc);
        return new NativeDataChannel(dc);
    }

    public void SetLocalDescription(string type)
    {
        var result = DataChannelNative.rtcSetLocalDescription(_pc, type);
        if (result < 0) throw new InvalidOperationException($"rtcSetLocalDescription failed: {result}");
    }

    public void SetRemoteDescription(string sdp, string type)
    {
        var result = DataChannelNative.rtcSetRemoteDescription(_pc, sdp, type);
        if (result < 0) throw new InvalidOperationException($"rtcSetRemoteDescription failed: {result}");
    }

    public void AddRemoteCandidate(string candidate, string mid)
    {
        var result = DataChannelNative.rtcAddRemoteCandidate(_pc, candidate, mid);
        if (result < 0) throw new InvalidOperationException($"rtcAddRemoteCandidate failed: {result}");
    }

    public Task<IDataChannel> WaitForOpenAsync(CancellationToken cancellationToken) =>
        _open.Task.WaitAsync(cancellationToken);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DataChannelNative.rtcClosePeerConnection(_pc);
        DataChannelNative.rtcDeletePeerConnection(_pc);
    }

    private void WireOpen(int dc)
    {
        _openCallback = (_, _) => _open.TrySetResult(new NativeDataChannel(dc));
        DataChannelNative.rtcSetOpenCallback(dc, _openCallback);
    }
}
