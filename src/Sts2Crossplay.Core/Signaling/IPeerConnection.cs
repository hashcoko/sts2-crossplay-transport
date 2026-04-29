using System;
using System.Threading;
using System.Threading.Tasks;

namespace Sts2Crossplay.EchoTest.Signaling;

public interface IPeerConnection : IDisposable
{
    event Action<string, string>? LocalDescription;
    event Action<string, string>? LocalCandidate;
    IDataChannel? CreateDataChannel(string label);
    void SetLocalDescription(string type);
    void SetRemoteDescription(string sdp, string type);
    void AddRemoteCandidate(string candidate, string mid);
    Task<IDataChannel> WaitForOpenAsync(CancellationToken cancellationToken);
}
