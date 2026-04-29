using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;

namespace Sts2Crossplay.Transport.Multiplayer;

internal interface IWebRtcHostTransport : IHostTransport
{
    Task<NetErrorInfo?> StartHostAsync(CancellationToken cancellationToken);
}
