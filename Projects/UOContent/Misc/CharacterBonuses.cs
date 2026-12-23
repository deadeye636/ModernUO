using System;
using System.Buffers.Binary;
using Server.Mobiles;
using Server.Network;

namespace Server.Misc;

/// <summary>What one session was last told about its character's bonuses. Lives as long as the connection.</summary>
public sealed class CharacterBonusSession
{
    internal readonly short[] Sent = new short[CharacterBonuses.ValueCount];

    // Starts dirty, so the first update after the announcement always goes out, even if every value is 0.
    internal bool Dirty = true;

    public int PacketsSent { get; internal set; }
}

/// <summary>
/// 0xBF/0xE2 (server -> client): the equipment bonuses the status packet 0x11 has no room for. Sent only to the
/// character's own session, and only when its client announced <see cref="AmbienceClients.CapabilityCharacterBonuses"/>
/// with 0xBF/0xE0: once after the announcement, then whenever a value changed.
/// </summary>
public static class CharacterBonuses
{
    public const int Subcommand = 0xE2;
    public const byte MessageVersion = 1;

    // The attributes below, then the cap on hit points increase.
    public const int ValueCount = 12;

    // Header (3), subcommand (2), version (1), then the values as signed 16-bit numbers.
    public const int PacketLength = 6 + ValueCount * 2;

    // Everything that sends 0x11 to the player, and Noto: a changed access level lifts or sets the cap.
    private const MobileDelta RelevantDeltas =
        MobileDelta.Name | MobileDelta.WeaponDamage | MobileDelta.Resistances | MobileDelta.Stat | MobileDelta.Weight |
        MobileDelta.Gold | MobileDelta.Armor | MobileDelta.StatCap | MobileDelta.Followers | MobileDelta.TithingPoints |
        MobileDelta.Race | MobileDelta.Noto;

    // Wire order.
    private static readonly AosAttribute[] _attributes =
    [
        AosAttribute.BonusStr,
        AosAttribute.BonusDex,
        AosAttribute.BonusInt,
        AosAttribute.BonusHits,
        AosAttribute.BonusStam,
        AosAttribute.BonusMana,
        AosAttribute.RegenHits,
        AosAttribute.RegenStam,
        AosAttribute.RegenMana,
        AosAttribute.ReflectPhysical,
        AosAttribute.EnhancePotions
    ];

    public static unsafe void Configure()
    {
        // A client sending the server's own subcommand is ignored without a trace line.
        IncomingExtendedCommandPackets.RegisterExtended(Subcommand, true, &IncomingExtendedCommandPackets.Empty);
    }

    public static bool IsAnnounced(NetState ns) => ns.Mobile is PlayerMobile { BonusSession: not null };

    internal static void OnAnnounced(NetState ns)
    {
        if (ns.Mobile is PlayerMobile pm)
        {
            pm.BonusSession = new CharacterBonusSession();
            Update(pm);
        }
    }

    internal static void OnDelta(PlayerMobile pm, MobileDelta flag)
    {
        if (pm.BonusSession != null && (flag & RelevantDeltas) != 0)
        {
            pm.BonusSession.Dirty = true;
        }
    }

    /// <summary>
    /// An item was put on or taken off. Not every item raises a delta for that (a weightless one without resistances
    /// does not), so the mobile is queued with an empty delta: it sends nothing by itself.
    /// </summary>
    internal static void OnEquipmentChanged(PlayerMobile pm)
    {
        if (pm.BonusSession != null)
        {
            pm.BonusSession.Dirty = true;
            pm.Delta(MobileDelta.None);
        }
    }

    /// <summary>Sends the bonuses if something could have changed them and a value differs from the last one sent.</summary>
    internal static void Update(PlayerMobile pm)
    {
        var session = pm.BonusSession;

        if (session?.Dirty != true)
        {
            return;
        }

        var ns = pm.NetState;

        if (ns.CannotSendPackets())
        {
            return;
        }

        session.Dirty = false;

        Span<short> values = stackalloc short[ValueCount];
        GetValues(pm, values);

        if (session.PacketsSent > 0 && values.SequenceEqual(session.Sent))
        {
            return;
        }

        values.CopyTo(session.Sent);
        session.PacketsSent++;

        Span<byte> buffer = stackalloc byte[PacketLength];
        WritePacket(buffer, values);
        ns.Send(buffer);
    }

    /// <summary>
    /// The plain sums over the worn equipment, uncapped like the attributes in 0x11. Racial, skill and form bonuses are
    /// not part of an attribute and not included. The last value is the cap on hit points increase, 0 for none.
    /// </summary>
    public static void GetValues(PlayerMobile pm, Span<short> values)
    {
        for (var i = 0; i < _attributes.Length; i++)
        {
            values[i] = ToShort(AosAttributes.GetValue(pm, _attributes[i]));
        }

        values[_attributes.Length] = ToShort(pm.HitsIncreaseCap);
    }

    /// <summary>Writes 0xBF/0xE2 version 1 into <paramref name="buffer"/> (at least 30 bytes).</summary>
    public static int WritePacket(Span<byte> buffer, ReadOnlySpan<short> values)
    {
        buffer[0] = 0xBF;
        BinaryPrimitives.WriteUInt16BigEndian(buffer[1..], PacketLength);
        BinaryPrimitives.WriteUInt16BigEndian(buffer[3..], Subcommand);
        buffer[5] = MessageVersion;

        for (var i = 0; i < ValueCount; i++)
        {
            BinaryPrimitives.WriteInt16BigEndian(buffer[(6 + i * 2)..], values[i]);
        }

        return PacketLength;
    }

    private static short ToShort(int value) => (short)Math.Clamp(value, short.MinValue, short.MaxValue);
}
