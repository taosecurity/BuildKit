using System.Text;
using Mutagen.Bethesda.Starfield;
using Xunit;
using static BuildKit.Tests.RecordCopyFieldTests;

namespace BuildKit.Tests;

// A placed object's navmesh spline (REFR XNSE), laid out as in the game's files: reflection data whose links are in a list, each
// behind the name of its side and not behind its type. Mutagen has the field as plain bytes.
public class RecordCopySplineTests
{
    const uint First = 0x00000800, Second = 0x01000800, DonorsOwn = 0x02000900;   // as the donor stores them; it lists A.esm and B.esm

    static byte[] U(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
    static byte[] S(int value) => BitConverter.GetBytes((ushort)value);
    static byte[] Chunk(string type, params byte[] data) => [.. Encoding.ASCII.GetBytes(type), .. U((uint)data.Length), .. data];

    static readonly byte[] Names = Encoding.ASCII.GetBytes("NavMeshSplineExtraData::ChunkData\0References\0NavMeshAreaFlag\0SplineColor_Packed\0NavMeshSplineExtraData::ChunkDataRef\0SplineSide\0RefID\0");
    static uint Name(string name) => (uint)Encoding.ASCII.GetString(Names).IndexOf(name + "\0", StringComparison.Ordinal);

    static byte[] Class(string name, params (string Name, uint Type, int At, int Size)[] fields) =>
        Chunk("CLAS", [.. U(Name(name), 0), .. S(0), .. S(fields.Length), .. fields.SelectMany(f => (byte[])[.. U(Name(f.Name), f.Type), .. S(f.At), .. S(f.Size)])]);

    // Everything before the list. The colour is a number that a link's can equal.
    static byte[] Head(uint colour) =>
    [
        .. Chunk("BETH", U(4, 7)), .. Chunk("STRT", Names), .. Chunk("TYPE", U(2)),
        .. Class("NavMeshSplineExtraData::ChunkData", ("References", 0xFFFFFF03, 0, 16), ("NavMeshAreaFlag", 0xFFFFFF02, 16, 2), ("SplineColor_Packed", 0xFFFFFF0D, 20, 4)),
        .. Class("NavMeshSplineExtraData::ChunkDataRef", ("SplineSide", 0xFFFFFF02, 0, 1), ("RefID", 0xFFFFFF0D, 4, 4)),
        .. Chunk("OBJT", [.. U(0), .. S(11), .. "PreferPath\0"u8, .. U(colour)]),
    ];

    static byte[] Side(int n) => n % 2 == 0 ? [.. S(6), .. "Start\0"u8] : [.. S(4), .. "End\0"u8];

    static byte[] Links(params uint[] links) => Chunk("LIST", [.. U(Name("NavMeshSplineExtraData::ChunkDataRef"), (uint)links.Length), .. links.SelectMany((link, n) => (byte[])[.. Side(n), .. U(link)])]);

    static byte[] Spline(uint colour, params uint[] links) => [.. Head(colour), .. Links(links)];

    // The places of the links of Spline(colour, link, link).
    static readonly List<int> TwoPlaces = [Spline(0).Length + 8, Spline(0).Length + 8 + 4 + 6];

    static Trial Spline(byte[] data, byte[]? expected = null) => new("REFR", "spline", [("XNSE", data)], 0, [], [("XNSE", expected ?? data)]);
    static Trial OwnSpline(byte[] data, List<int> places) => new("REFR", "spline", [("XNSE", data)], 0, places);

    static string? CopyOne(Trial trial, string mode, OwnLinks? own = null, Action<PlacedObject, CopyPlan>? change = null)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        OwnMasters(masters.Path);
        return Assert.Single(Copy(masters.Path, version, [trial], mode, own, change == null ? null : (mod, plan) => change(mod.EnumerateMajorRecords().OfType<PlacedObject>().Single(), plan)));
    }

    // The new plugin lists B.esm before A.esm. The colour isn't a link, whatever its number is.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    public void LinksFollowTheMastersOrder(string mode)
    {
        // A changed copy has another EditorID, which the comparison leaves out.
        Assert.Null(CopyOne(Spline(Spline(Second, Second), Spline(Second, First)), mode));
        Assert.Null(CopyOne(Spline(Spline(First, Second, First, Second), Spline(First, First, Second, First)), mode));
        Assert.Null(CopyOne(Spline(Spline(Second)), mode));   // no links
    }

    // Links to a record of the donor's own, which is one of the new plugin's masters.
    [Fact]
    public void LinksToAFullDonorsOwnRecordsFollowIt()
    {
        Assert.Null(CopyOne(Spline(Spline(DonorsOwn, DonorsOwn, Second), Spline(DonorsOwn, 0x03000900, Second)), "donor moved"));
        Assert.Null(CopyOne(Spline(Spline(DonorsOwn, DonorsOwn, Second)), "donor in its place"));
        Assert.Null(CopyOne(Spline(Spline(Second, Second, First)), "same order"));
    }

    public static TheoryData<PluginStyle, bool, string> Forms()
    {
        var data = new TheoryData<PluginStyle, bool, string>();
        foreach (var style in new[] { PluginStyle.Light, PluginStyle.Medium })
            foreach (var fullLinks in new[] { false, true })
                foreach (var mode in new[] { "override", "changed" }) data.Add(style, fullLinks, mode);
        return data;
    }

    // A light or medium donor, behind another plugin of its style: links in its own form (FE000900) and as a full plugin's (02000900).
    [Theory]
    [MemberData(nameof(Forms))]
    public void LinksToALightOrMediumDonorsOwnRecordsFollowIt(PluginStyle style, bool fullLinks, string mode) =>
        Assert.Null(CopyOne(OwnSpline(Spline(7, 0, 0), TwoPlaces), mode, new OwnLinks(style, fullLinks)));

    [Theory]
    [MemberData(nameof(Forms))]
    public void LinksToADonorThatIsNoMasterStop(PluginStyle style, bool fullLinks, string mode) =>
        Assert.Contains("XNSE holds a link to 000900:Donor.esm that Mutagen doesn't list, and Donor.esm isn't one of Out.esm's masters",
            CopyOne(OwnSpline(Spline(7, 0, 0), TwoPlaces), mode, new OwnLinks(style, fullLinks, Listed: false)));

    // Layouts that no spline in the game's files has.
    static readonly Dictionary<string, byte[]> Unknown = new()
    {
        ["the link before the side"] = [.. Head(7), .. Chunk("LIST", [.. U(Name("NavMeshSplineExtraData::ChunkDataRef"), 1, Second), .. Side(0)])],
        ["a list of another class"] = [.. Head(7), .. Chunk("LIST", [.. U(0, 1), .. Side(0), .. U(Second)])],
        ["two lists"] = [.. Spline(7, Second), .. Links(Second)],
        ["no list"] = Head(Second),
        ["a count that is too large"] = [.. Head(7), .. Chunk("LIST", [.. U(Name("NavMeshSplineExtraData::ChunkDataRef"), 2), .. Side(0), .. U(Second)])],
        ["cut off"] = Spline(7, Second, Second)[..^2],
        ["no reflection data"] = U(Second),
    };

    public static TheoryData<string> UnknownLayouts() => [.. Unknown.Keys];

    // It stops only when a number in it would have to change, and says what to do.
    [Theory]
    [MemberData(nameof(UnknownLayouts))]
    public void UnknownLayoutStopsOnlyWhenANumberWouldChange(string layout)
    {
        var trial = Spline(Unknown[layout]);
        foreach (var mode in new[] { "override", "changed" })
        {
            var stopped = CopyOne(trial, mode);
            Assert.StartsWith("stopped: InvalidOperationException: REFR 000900:B.esm (Record0): XNSE holds links that Mutagen doesn't read here and BuildKit can't renumber, and Out.esm stores them otherwise than Donor.esm: name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm)", stopped);
            Assert.EndsWith("or take the field out of the copy (XNSE = null) and declare it with CopyPlan.Declare(000900:B.esm, \"XNSE\")", stopped);
        }
        Assert.Null(CopyOne(trial, "same order"));
    }

    [Fact]
    public void UnknownLayoutWithoutANumberOfAMastersCopies() => Assert.Null(CopyOne(Spline(U(0xFFFFFFFF, 0xFFFFFFFF)), "override"));

    // Links to the donor's own record, in each of its two forms.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnknownLayoutOfALightDonorStops(bool fullLinks)
    {
        var stopped = CopyOne(OwnSpline(U(0), [0]), "override", new OwnLinks(PluginStyle.Light, fullLinks));
        Assert.StartsWith("stopped: InvalidOperationException: REFR 000900:B.esm (Record0): XNSE holds ", stopped);
        Assert.Contains("(XNSE = null)", stopped);
    }

    // What the message says to do works. To declare the field alone isn't enough, because Mutagen writes the donor's bytes.
    [Fact]
    public void UnknownLayoutCanBeTakenOutOrReplaced()
    {
        // Its base object and position are there because Mutagen always writes both.
        static Trial Placed(byte[] data, byte[] expected) => new("REFR", "spline", [("NAME", U(Second)), ("XNSE", data), ("DATA", new byte[24])], 1, [],
            [("NAME", U(First)), ("XNSE", expected), ("DATA", new byte[24])]);
        var trial = Placed(U(Second), U(Second));
        Assert.Contains("BuildKit can't renumber", CopyOne(trial, "declared"));
        Assert.Contains("BuildKit can't renumber", CopyOne(trial, "changed", change: (r, plan) => plan.Declare(r.FormKey, "XNSE")));
        Assert.Equal("other subrecords: EDID NAME DATA", CopyOne(trial, "declared", change: (r, _) => r.XNSE = null));
        Assert.Null(CopyOne(Placed(U(Second), Spline(7, First)), "declared", change: (r, _) => r.XNSE = Spline(7, First)));
    }
}
