using System;
using System.Runtime.InteropServices;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class NativeDataChannel : IDataChannel
{
    private readonly int _id;
    private DataChannelNative.MessageCallback? _messageCallback;
    private bool _disposed;

    public NativeDataChannel(int id)
    {
        _id = id;
        _messageCallback = (_, message, size, _) =>
        {
            if (size < 0) return;
            var bytes = new byte[size];
            Marshal.Copy(message, bytes, 0, size);
            MessageReceived?.Invoke(bytes);
        };
        DataChannelNative.rtcSetMessageCallback(_id, _messageCallback);
    }

    public event Action<byte[]>? MessageReceived;

    public void Send(byte[] bytes)
    {
        var result = DataChannelNative.rtcSendMessage(_id, bytes, bytes.Length);
        if (result < 0) throw new InvalidOperationException($"rtcSendMessage failed: {result}");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DataChannelNative.rtcClose(_id);
        DataChannelNative.rtcDeleteDataChannel(_id);
    }
}
