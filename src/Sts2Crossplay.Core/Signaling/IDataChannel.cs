using System;

namespace Sts2Crossplay.EchoTest.Signaling;

public interface IDataChannel : IDisposable
{
    event Action<byte[]>? MessageReceived;
    void Send(byte[] bytes);
}
