using System;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.Transport.Multiplayer;

public sealed class WebRtcConnection : IDisposable
{
    public WebRtcConnection(ulong peerId, IDataChannel channel)
    {
        PeerId = peerId;
        Channel = channel;
    }

    public ulong PeerId { get; }
    public IDataChannel Channel { get; }
    public event Action<ulong, byte[]>? MessageReceived;

    public void Start()
    {
        Channel.MessageReceived += OnMessageReceived;
    }

    public void Send(byte[] bytes, int length)
    {
        var slice = bytes.Length == length ? bytes : bytes[..length];
        Channel.Send(slice);
    }

    public void Dispose()
    {
        Channel.MessageReceived -= OnMessageReceived;
        Channel.Dispose();
    }

    private void OnMessageReceived(byte[] bytes) =>
        MessageReceived?.Invoke(PeerId, bytes);
}
