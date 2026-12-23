using System;
using System.Buffers;
using System.Collections.Generic;
using Server;
using Server.Items;
using Server.Misc;
using Server.Mobiles;
using Server.Network;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Misc;

[Collection("Sequential UOContent Tests")]
public class CharacterBonusTests : IDisposable
{
    private const uint Bonuses = AmbienceClients.CapabilityCharacterBonuses;

    private readonly List<(NetState State, Mobile Mobile)> _clients = [];

    public CharacterBonusTests()
    {
        AmbienceClients.Configure();
        CharacterBonuses.Configure();
    }

    public void Dispose()
    {
        foreach (var (state, mobile) in _clients)
        {
            AmbienceClients.Remove(state);
            state.Mobile = null;
            state.Dispose();
            mobile.Delete();
        }
    }

    private static NetState Connect(PlayerMobile pm)
    {
        var ns = PacketTestUtilities.CreateTestNetState();
        ns.Account = new MockAccount();
        ns.Mobile = pm;
        pm.NetState = ns;
        return ns;
    }

    private (NetState, PlayerMobile) CreateClient()
    {
        var pm = new PlayerMobile(World.NewMobile);
        pm.DefaultMobileInit();
        var ns = Connect(pm);
        pm.MoveToWorld(new Point3D(2000, 2000, 0), Map.Trammel);
        Mobile.ProcessDeltaQueue();

        _clients.Add((ns, pm));
        return (ns, pm);
    }

    // As the network layer hands 0xBF to its handler: a reader limited to the packet, after id and length.
    private static void Receive(NetState ns, byte[] packet) =>
        IncomingExtendedCommandPackets.ExtendedCommand(ns, new SpanReader(packet.AsSpan(3)));

    private static void Announce(NetState ns, uint capabilities) =>
        Receive(ns, [0xBF, 0x00, 0x0C, 0x00, 0xE0, 0x01, 0x00, 0x00, 0x00, (byte)capabilities, 0x00, 0x01]);

    private static int Mark(NetState ns) => ns.SendBuffer.GetReadSpan().Length;

    // Every 0xE2 packet among whatever else was sent since the mark.
    private static List<byte[]> BonusPackets(NetState ns, int mark)
    {
        var sent = ns.SendBuffer.GetReadSpan()[mark..];
        var packets = new List<byte[]>();

        for (var i = 0; i + CharacterBonuses.PacketLength <= sent.Length; i++)
        {
            if (sent[i..].StartsWith((ReadOnlySpan<byte>)[0xBF, 0x00, 0x1E, 0x00, 0xE2, 0x01]))
            {
                packets.Add(sent.Slice(i, CharacterBonuses.PacketLength).ToArray());
                i += CharacterBonuses.PacketLength - 1;
            }
        }

        return packets;
    }

    private static short Value(byte[] packet, int index) => (short)(packet[6 + index * 2] << 8 | packet[7 + index * 2]);

    private static GoldRing CreateRing()
    {
        var ring = new GoldRing();
        ring.Attributes.BonusStr = 5;
        ring.Attributes.BonusDex = 4;
        ring.Attributes.BonusInt = 3;
        ring.Attributes.BonusHits = 30;
        ring.Attributes.BonusStam = 8;
        ring.Attributes.BonusMana = 7;
        ring.Attributes.RegenHits = 2;
        ring.Attributes.RegenStam = 1;
        ring.Attributes.RegenMana = 6;
        ring.Attributes.ReflectPhysical = 15;
        ring.Attributes.EnhancePotions = 25;
        return ring;
    }

    [Fact]
    public void Packet_HasTheExactVersion1Layout_WithSignedValues()
    {
        Span<byte> buffer = stackalloc byte[CharacterBonuses.PacketLength];
        var length = CharacterBonuses.WritePacket(buffer, [10, 5, -3, 25, 8, 300, 2, 3, 4, 15, 50, 25]);

        Assert.Equal(30, length);
        Assert.Equal(
            new byte[]
            {
                0xBF, 0x00, 0x1E, 0x00, 0xE2, 0x01,
                0x00, 0x0A, 0x00, 0x05, 0xFF, 0xFD,
                0x00, 0x19, 0x00, 0x08, 0x01, 0x2C,
                0x00, 0x02, 0x00, 0x03, 0x00, 0x04,
                0x00, 0x0F, 0x00, 0x32, 0x00, 0x19
            },
            buffer.ToArray()
        );
    }

    [Fact]
    public void Announcement_SendsEveryValueOnce_InWireOrder_Uncapped()
    {
        var (ns, pm) = CreateClient();
        pm.AddItem(CreateRing());
        Mobile.ProcessDeltaQueue();
        var mark = Mark(ns);

        Announce(ns, Bonuses);
        Mobile.ProcessDeltaQueue();

        // 30 hit points increase go out as worn; the cap of 25 follows as the last value
        Assert.Equal(
            new byte[]
            {
                0xBF, 0x00, 0x1E, 0x00, 0xE2, 0x01,
                0x00, 0x05, 0x00, 0x04, 0x00, 0x03,
                0x00, 0x1E, 0x00, 0x08, 0x00, 0x07,
                0x00, 0x02, 0x00, 0x01, 0x00, 0x06,
                0x00, 0x0F, 0x00, 0x19, 0x00, 0x19
            },
            Assert.Single(BonusPackets(ns, mark))
        );
        Assert.Equal(string.Empty, ns._disconnectReason);
    }

    [Fact]
    public void Announcement_WithoutAnyBonus_StillSendsOnce()
    {
        var (ns, _) = CreateClient();
        var mark = Mark(ns);

        Announce(ns, Bonuses);

        Assert.Equal(0, Value(Assert.Single(BonusPackets(ns, mark)), 0));
    }

    [Fact]
    public void EquipUnequipAndAttributeChange_SendOnePacketEach()
    {
        var (ns, pm) = CreateClient();
        Announce(ns, Bonuses);
        var ring = CreateRing();

        var mark = Mark(ns);
        pm.AddItem(ring);
        Assert.Empty(BonusPackets(ns, mark));
        Mobile.ProcessDeltaQueue();
        Assert.Equal(5, Value(Assert.Single(BonusPackets(ns, mark)), 0));

        mark = Mark(ns);
        ring.Attributes.RegenMana = 9;
        Mobile.ProcessDeltaQueue();
        Assert.Equal(9, Value(Assert.Single(BonusPackets(ns, mark)), 8));

        mark = Mark(ns);
        pm.RemoveItem(ring);
        Mobile.ProcessDeltaQueue();
        Assert.Equal(0, Value(Assert.Single(BonusPackets(ns, mark)), 8));

        ring.Delete();
    }

    [Fact]
    public void WeightlessItem_WhichRaisesNoStatusDelta_IsStillReported()
    {
        var (ns, pm) = CreateClient();
        Announce(ns, Bonuses);
        var ring = new GoldRing { Weight = 0 };
        ring.Attributes.BonusStam = 8;

        var mark = Mark(ns);
        pm.AddItem(ring);
        Mobile.ProcessDeltaQueue();

        Assert.Equal(8, Value(Assert.Single(BonusPackets(ns, mark)), 4));
    }

    [Fact]
    public void StatusUpdateWithUnchangedBonuses_SendsNothing()
    {
        var (ns, pm) = CreateClient();
        pm.AddItem(CreateRing());
        Announce(ns, Bonuses);
        Mobile.ProcessDeltaQueue();
        var mark = Mark(ns);

        pm.RawStr += 5;
        pm.AddStatMod(new StatMod(StatType.Dex, "test", 10, TimeSpan.Zero));
        Mobile.ProcessDeltaQueue();
        pm.Delta(MobileDelta.Weight | MobileDelta.Direction);
        Mobile.ProcessDeltaQueue();

        Assert.True(Mark(ns) > mark, "the status packet itself went out");
        Assert.Empty(BonusPackets(ns, mark));
    }

    [Fact]
    public void AccessLevel_LiftsTheHitPointsCap_AsHitsMaxCountsIt()
    {
        var (ns, pm) = CreateClient();
        var plain = pm.HitsMax;
        var ring = new GoldRing();
        ring.Attributes.BonusHits = 30;
        pm.AddItem(ring);
        Announce(ns, Bonuses);

        Assert.Equal(plain + 25, pm.HitsMax);

        var mark = Mark(ns);
        pm.AccessLevel = AccessLevel.GameMaster;
        Mobile.ProcessDeltaQueue();

        Assert.Equal(plain + 30, pm.HitsMax);
        Assert.Equal(0, Value(Assert.Single(BonusPackets(ns, mark)), 11));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0x3u)]
    public void ClientWithoutTheCapability_GetsNoBonusPacket(uint capabilities)
    {
        var (ns, pm) = CreateClient();
        var mark = Mark(ns);

        if (capabilities != 0)
        {
            Announce(ns, capabilities);
        }

        pm.AddItem(CreateRing());
        Mobile.ProcessDeltaQueue();

        Assert.Null(pm.BonusSession);
        Assert.Empty(BonusPackets(ns, mark));
    }

    [Fact]
    public void BonusesOnly_CreatesNoAmbienceSession_AndGetsNoPreset()
    {
        var (ns, _) = CreateClient();
        Announce(ns, Bonuses);
        var mark = Mark(ns);

        AmbienceSystem.Force(2, 128);
        AmbienceSystem.ClearForce();

        Assert.False(AmbienceClients.TryGetState(ns, out _));
        Assert.Equal(mark, Mark(ns));
    }

    [Fact]
    public void BothCapabilities_ServeBoth()
    {
        var (ns, _) = CreateClient();
        var mark = Mark(ns);

        Announce(ns, 0xB);

        Assert.True(AmbienceClients.TryGetState(ns, out var state));
        Assert.Equal(0xBu, state.Capabilities);
        Assert.Single(BonusPackets(ns, mark));
    }

    [Theory]
    [InlineData(0x8u, 0xBu)]
    [InlineData(0x3u, 0xBu)]
    [InlineData(0xBu, 0xBu)]
    public void OnlyTheFirstAnnouncementCounts(uint first, uint second)
    {
        var (ns, pm) = CreateClient();
        Announce(ns, first);
        var session = pm.BonusSession;
        var ambience = AmbienceClients.TryGetState(ns, out _);
        var mark = Mark(ns);

        Announce(ns, second);

        Assert.Same(session, pm.BonusSession);
        Assert.Equal(ambience, AmbienceClients.TryGetState(ns, out _));
        Assert.Equal(mark, Mark(ns));
    }

    [Fact]
    public void NewConnection_StartsWithoutTheAnnouncement_AndIsSentEverythingAgain()
    {
        var (first, pm) = CreateClient();
        pm.AddItem(CreateRing());
        Announce(first, Bonuses);

        first.Mobile = null;
        pm.NetState = null;
        Assert.Null(pm.BonusSession);

        var second = Connect(pm);
        _clients.Add((second, pm));
        var mark = Mark(second);
        pm.Delta(MobileDelta.Stat);
        Mobile.ProcessDeltaQueue();
        Assert.Empty(BonusPackets(second, mark));

        Announce(second, Bonuses);
        Assert.Equal(5, Value(Assert.Single(BonusPackets(second, mark)), 0));
    }

    [Fact]
    public void ClientSendingTheBonusSubcommand_IsIgnored()
    {
        var (ns, pm) = CreateClient();
        var mark = Mark(ns);

        Assert.True(IncomingExtendedCommandPackets.GetExtendedHandler(0xE2).InGameOnly);
        Receive(ns, [0xBF, 0x00, 0x08, 0x00, 0xE2, 0x01, 0x00, 0x05]);

        Assert.Null(pm.BonusSession);
        Assert.Equal(mark, Mark(ns));
        Assert.Equal(string.Empty, ns._disconnectReason);
    }
}
