using System;
using System.Collections.Generic;
using Server;
using Server.Gumps;
using Server.Network;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Gumps;

[Collection("Sequential UOContent Tests")]
public class SpawnPropsGumpTests : IDisposable
{
    private readonly List<Mobile> _mobiles = [];
    private readonly List<NetState> _states = [];

    public void Dispose()
    {
        for (var i = 0; i < _mobiles.Count; i++)
        {
            _mobiles[i].NetState = null;
            _mobiles[i].Delete();
        }

        for (var i = 0; i < _states.Count; i++)
        {
            _states[i].Dispose();
        }

        _mobiles.Clear();
        _states.Clear();
    }

    private (Mobile From, NetState State, Mobile Target) Setup()
    {
        var ns = PacketTestUtilities.CreateTestNetState();
        _states.Add(ns);

        var from = new Mobile { AccessLevel = AccessLevel.GameMaster };
        from.MoveToWorld(new Point3D(1000, 1000, 0), Map.Felucca);
        _mobiles.Add(from);

        from.NetState = ns;
        ns.Mobile = from;

        var target = new Mobile();
        target.MoveToWorld(new Point3D(1001, 1000, 0), Map.Felucca);
        _mobiles.Add(target);

        return (from, ns, target);
    }

    private static RelayInfo EmptyInfo(int buttonId) =>
        new(buttonId, ReadOnlySpan<int>.Empty, ReadOnlySpan<ushort>.Empty, ReadOnlySpan<Range>.Empty, ReadOnlySpan<byte>.Empty);

    // Row set buttons reply with 3 + row, so the first row must not land on Apply.
    [Fact]
    public void FirstRowSetButtonOpensTheEditorInsteadOfApplying()
    {
        var (from, ns, target) = Setup();
        var list = new List<object> { typeof(Mobile).GetProperty(nameof(Mobile.Hue)) };

        var gump = new SpawnPropsGump(from, target, null, list, 0, []);
        gump.OnResponse(ns, EmptyInfo(3));

        Assert.NotNull(ns.FindGump<SetGump>());
    }

    [Fact]
    public void NextPageKeepsTheSpawnPropsGump()
    {
        var (from, ns, target) = Setup();
        var list = new List<object>(new object[40]);

        var gump = new SpawnPropsGump(from, target, null, list, 0, []);
        gump.OnResponse(ns, EmptyInfo(2));

        Assert.NotNull(ns.FindGump<SpawnPropsGump>());
    }
}
