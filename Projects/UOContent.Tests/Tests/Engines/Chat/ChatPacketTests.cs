using System;
using System.Buffers;
using Server;
using Server.Engines.Chat;
using Server.Network;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public class ChatPacketTests
{
    [Theory]
    [InlineData(null, 100, "some param", "some other param")]
    [InlineData("ENU", 200, "a third param", "another param")]
    public void TestSendChatMessage(string lang, int number, string param1, string param2)
    {
        var expected = new ChatMessagePacket(lang, number, param1, param2).Compile();

        using var ns = PacketTestUtilities.CreateTestNetState();
        ns.SendChatMessage(lang, number, param1, param2);

        var result = ns.SendBuffer.GetReadSpan();
        AssertThat.Equal(result, expected);
    }

    [Fact]
    public void OpenChatWindowRequest_ChatDisabled_AnswersWithCloseChatWindow()
    {
        var expected = new ChatMessagePacket(null, (int)ChatCommand.CloseChatWindow + 20, null, null).Compile();

        var wasEnabled = ChatSystem.Enabled;
        using var ns = PacketTestUtilities.CreateTestNetState();
        var from = new Mobile();

        try
        {
            ChatSystem.Enabled = false;
            from.NetState = ns;
            ns.Mobile = from;

            ChatPackets.OpenChatWindowRequest(ns, new SpanReader(Array.Empty<byte>()));

            var result = ns.SendBuffer.GetReadSpan();
            AssertThat.Equal(result, expected);
            Assert.Null(ChatUser.GetChatUser(from));
        }
        finally
        {
            ChatSystem.Enabled = wasEnabled;
            from.NetState = null;
            from.Delete();
        }
    }

    [Fact]
    public void OpenChatWindowRequest_ChatEnabled_OpensChatWindow()
    {
        var wasEnabled = ChatSystem.Enabled;
        using var ns = PacketTestUtilities.CreateTestNetState();
        var from = new Mobile { RawName = "Chatter" };

        try
        {
            ChatSystem.Enabled = true;
            from.NetState = ns;
            ns.Mobile = from;

            ChatPackets.OpenChatWindowRequest(ns, new SpanReader(Array.Empty<byte>()));

            var expected = new ChatMessagePacket(null, (int)ChatCommand.OpenChatWindow + 20, "Chatter", null).Compile();
            var result = ns.SendBuffer.GetReadSpan();

            // The open command comes first; the channel list the server sends after it is not part of this check.
            Assert.True(result.Length >= expected.Length);
            AssertThat.Equal(result[..expected.Length], expected);
            Assert.NotNull(ChatUser.GetChatUser(from));
        }
        finally
        {
            ChatUser.RemoveChatUser(ChatUser.GetChatUser(from));
            ChatSystem.Enabled = wasEnabled;
            from.NetState = null;
            from.Delete();
        }
    }
}
