using System;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Quality;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Platform;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.Transport.Multiplayer;
using Xunit;

namespace Sts2Crossplay.Transport.Tests;

public sealed class MobileLobbyCodeProviderTests
{
    [Fact]
    public void TryGetMobileLobbyCode_encodes_raw_lobby_identifier()
    {
        var service = new FakeNetGameService("109775243802150441");

        Assert.True(MobileLobbyCodeProvider.TryGetMobileLobbyCode(service, out var code));
        Assert.True(LobbyCodeCodec.TryDecode(code, out var lobbyId));
        Assert.Equal(109775243802150441UL, lobbyId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("not-a-number")]
    public void TryGetMobileLobbyCode_rejects_missing_or_invalid_raw_identifier(string raw)
    {
        var service = new FakeNetGameService(raw);

        Assert.False(MobileLobbyCodeProvider.TryGetMobileLobbyCode(service, out var code));
        Assert.Equal(string.Empty, code);
    }

    private sealed class FakeNetGameService(string rawLobbyIdentifier) : INetGameService
    {
        public event Action<NetErrorInfo>? Disconnected;

        public ulong NetId => 1;
        public bool IsConnected => true;
        public bool IsGameLoading => false;
        public NetGameType Type => NetGameType.Host;
        public PlatformType Platform => PlatformType.Steam;

        public void Disconnect(NetError reason, bool now)
        {
            Disconnected?.Invoke(new NetErrorInfo(reason, selfInitiated: true));
        }

        public string GetRawLobbyIdentifier() => rawLobbyIdentifier;

        public ConnectionStats GetStatsForPeer(ulong peerId) => throw new NotSupportedException();

        public void RegisterMessageHandler<T>(MessageHandlerDelegate<T> messageHandlerDelegate)
            where T : INetMessage
        {
        }

        public void SendMessage<T>(T message)
            where T : INetMessage
        {
        }

        public void SendMessage<T>(T message, ulong playerId)
            where T : INetMessage
        {
        }

        public void SetBufferMessages(bool bufferMessages)
        {
        }

        public void SetGameLoading(bool isLoading)
        {
        }

        public void UnregisterMessageHandler<T>(MessageHandlerDelegate<T> messageHandlerDelegate)
            where T : INetMessage
        {
        }

        public void Update()
        {
        }
    }
}
