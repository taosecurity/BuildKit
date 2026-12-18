using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace BuildKit.Tests;

// RawPlugin (since 0.9.0). Every plugin here is made byte by byte by the test (made-up records, no game files).
public class RawPluginTests
{
    // ---- byte builders ----

    static byte[] Sub(string sig, byte[] data)
    {
        var b = new byte[6 + data.Length];
        Encoding.ASCII.GetBytes(sig).CopyTo(b, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), (ushort)data.Length);
        data.CopyTo(b, 6);
        return b;
    }

    static byte[] BigSub(string sig, byte[] data)
    {
        var x = new byte[10];
        Encoding.ASCII.GetBytes("XXXX").CopyTo(x, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(4), 4);
        BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(6), data.Length);
        var h = new byte[6];
        Encoding.ASCII.GetBytes(sig).CopyTo(h, 0);   // size 0: the XXXX before it holds the size
        return [.. x, .. h, .. data];
    }

    static byte[] Text(string s) => [.. Encoding.ASCII.GetBytes(s), 0];

    static byte[] Rec(string type, uint fid, byte[] data, uint flags = 0)
    {
        var b = new byte[24 + data.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(b, 0);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), fid);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16), 0x1234);   // a version-control stamp
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(20), 582);
        data.CopyTo(b, 24);
        return b;
    }

    static byte[] Zip(byte[] data)
    {
        using var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes(data.Length));
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true)) z.Write(data);
        return ms.ToArray();
    }

    static byte[] CompressedRec(string type, uint fid, byte[] data) => Rec(type, fid, Zip(data), RawRecord.Compressed);

    static byte[] Grp(int groupType, uint label, params byte[][] items)
    {
        var body = items.SelectMany(i => i).ToArray();
        var b = new byte[24 + body.Length];
        Encoding.ASCII.GetBytes("GRUP").CopyTo(b, 0);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), b.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), label);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(12), groupType);
        body.CopyTo(b, 24);
        return b;
    }

    static uint Label(string type) => BinaryPrimitives.ReadUInt32LittleEndian(Encoding.ASCII.GetBytes(type));

    static byte[] Top(string type, params byte[][] items) => Grp(0, Label(type), items);

    static byte[] Header(int count) =>
        Rec("TES4", 0, [.. Sub("HEDR", [.. BitConverter.GetBytes(0.96f), .. BitConverter.GetBytes(count), .. BitConverter.GetBytes(0x800u)]),
                        .. Sub("CNAM", Text("test"))]);

    // FormIDs of the made-up plugin (master index 01 = the plugin itself, as if it had one master).
    const uint Global = 0x01000800, Quest = 0x01000801, Scene = 0x01000802, Topic = 0x01000803, Info = 0x01000804,
               Cell = 0x01000805, Persistent = 0x01000806, Temporary = 0x01000807, Big = 0x01000808, Packed = 0x01000809;

    static readonly byte[] BigData = Enumerable.Range(0, 70_000).Select(i => (byte)(i * 7)).ToArray();
    static readonly byte[] PackedData = [.. Sub("EDID", Text("PackedGlobal")), .. Sub("FLTV", BitConverter.GetBytes(3f))];

    /// <summary>A plugin with each shape: a plain record, a compressed record, an XXXX subrecord, a quest with its
    /// children (type 10) holding a scene and a topic with its own children (type 7), and an interior cell in its
    /// blocks (2, 3) with cell children (6) holding persistent (8) and temporary (9) groups.</summary>
    static byte[] Sample()
    {
        var glob = Top("GLOB",
            Rec("GLOB", Global, [.. Sub("EDID", Text("PlainGlobal")), .. Sub("FLTV", BitConverter.GetBytes(1f))]),
            CompressedRec("GLOB", Packed, PackedData));
        var book = Top("BOOK", Rec("BOOK", Big, [.. Sub("EDID", Text("BigBook")), .. BigSub("DESC", BigData), .. Sub("DATA", [1, 2])]));
        var qust = Top("QUST",
            Rec("QUST", Quest, Sub("EDID", Text("TestQuest"))),
            Grp(10, Quest,
                Rec("SCEN", Scene, Sub("EDID", Text("TestScene"))),
                Rec("DIAL", Topic, Sub("EDID", Text("TestTopic"))),
                Grp(7, Topic, Rec("INFO", Info, Sub("NAM1", Text("Hello."))))));
        var cell = Top("CELL",
            Grp(2, 5,
                Grp(3, 1,
                    Rec("CELL", Cell, Sub("EDID", Text("TestCell"))),
                    Grp(6, Cell,
                        Grp(8, Cell, Rec("REFR", Persistent, Sub("EDID", Text("TestPersistent")))),
                        Grp(9, Cell, Rec("REFR", Temporary, Sub("EDID", Text("TestTemporary"))))))));
        return [.. Header(9), .. glob, .. book, .. qust, .. cell];
    }

    static string Save(TempDir t, byte[] bytes, string name = "Made.esm")
    {
        var p = Path.Combine(t.Path, name);
        File.WriteAllBytes(p, bytes);
        return p;
    }

    // Walks a plugin's bytes and checks that every group's stored size is exactly what it holds.
    static void AssertGroupSizes(byte[] b)
    {
        var off = 24 + BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4));
        while (off < b.Length) off = CheckItem(b, off);
        Assert.Equal(b.Length, off);
    }

    static int CheckItem(byte[] b, int off)
    {
        var size = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(off + 4));
        if (Encoding.ASCII.GetString(b, off, 4) != "GRUP") return off + 24 + size;
        var p = off + 24;
        while (p < off + size) p = CheckItem(b, p);
        Assert.Equal(off + size, p);
        return p;
    }

    // ---- tests ----

    [Fact]
    public void ReadThenWriteGivesBackTheSameBytes()
    {
        using var t = new TempDir();
        var bytes = Sample();
        var path = Save(t, bytes);
        var plugin = RawPlugin.Read(path);
        Assert.Equal(bytes, plugin.ToBytes());
        var outPath = Path.Combine(t.Path, "Out.esm");
        plugin.Write(outPath);
        Assert.Equal(bytes, File.ReadAllBytes(outPath));
        Assert.Equal("TES4", plugin.Header.Type);
        Assert.Equal(new uint[] { Global, Packed, Big, Quest, Scene, Topic, Info, Cell, Persistent, Temporary },
                     plugin.Records().Select(r => r.FormId));
        Assert.Equal(10 + 11, plugin.ItemCount());   // 10 records and 11 groups
    }

    [Fact]
    public void NestedGroupsKeepTheirTypesLabelsAndOrder()
    {
        using var t = new TempDir();
        var plugin = RawPlugin.Read(Save(t, Sample()));
        Assert.Equal(["GLOB", "BOOK", "QUST", "CELL"], plugin.Groups.Select(g => g.LabelText));
        Assert.All(plugin.Groups, g => Assert.Equal(0, g.GroupType));

        var qust = plugin.Groups[2];
        Assert.Equal("QUST", ((RawRecord)qust.Items[0]).Type);
        var children = Assert.IsType<RawGroup>(qust.Items[1]);
        Assert.Equal(10, children.GroupType);
        Assert.Equal(Quest, children.Label);
        Assert.Equal(["SCEN", "DIAL"], children.Items.OfType<RawRecord>().Select(r => r.Type));
        var topicChildren = Assert.IsType<RawGroup>(children.Items[2]);
        Assert.Equal((7, Topic), (topicChildren.GroupType, topicChildren.Label));
        Assert.Equal(Info, Assert.IsType<RawRecord>(Assert.Single(topicChildren.Items)).FormId);

        var block = Assert.IsType<RawGroup>(Assert.Single(plugin.Groups[3].Items));
        Assert.Equal((2, 5u), (block.GroupType, block.Label));
        var sub = Assert.IsType<RawGroup>(Assert.Single(block.Items));
        Assert.Equal((3, 1u), (sub.GroupType, sub.Label));
        var cellChildren = Assert.IsType<RawGroup>(sub.Items[1]);
        Assert.Equal((6, Cell), (cellChildren.GroupType, cellChildren.Label));
        var kinds = cellChildren.Items.Cast<RawGroup>().Select(g => (g.GroupType, g.Label, ((RawRecord)g.Items[0]).FormId));
        Assert.Equal([(8, Cell, Persistent), (9, Cell, Temporary)], kinds);
    }

    [Fact]
    public void CompressedRecordGivesItsDataAndRebuildKeepsTheData()
    {
        using var t = new TempDir();
        var plugin = RawPlugin.Read(Save(t, Sample()));
        var packed = plugin.ByFormId()[Packed];
        Assert.True(packed.IsCompressed);
        Assert.Equal(582, packed.FormVersion);
        Assert.Equal(PackedData, packed.Data());
        var subs = packed.Subrecords();
        Assert.Equal(["EDID", "FLTV"], subs.Select(s => s.Sig));
        Assert.Equal(3f, BitConverter.ToSingle(subs[1].Data));

        var rebuilt = packed.WithSubrecords(subs);
        Assert.True(rebuilt.IsCompressed);
        Assert.Equal(PackedData, rebuilt.Data());   // the data, not the stored bytes: zlib output may differ
        Assert.Equal(packed.Bytes.AsSpan(8, 16).ToArray(), rebuilt.Bytes.AsSpan(8, 16).ToArray());   // flags, FormID, stamp, version
        Assert.Equal(rebuilt.Bytes.Length - 24, BinaryPrimitives.ReadInt32LittleEndian(rebuilt.Bytes.AsSpan(4)));

        var changed = packed.WithSubrecords([subs[0], ("FLTV", BitConverter.GetBytes(4f))]);
        Assert.Equal(4f, BitConverter.ToSingle(changed.Subrecords()[1].Data));
        Assert.True(changed.IsCompressed);
    }

    [Fact]
    public void PlainRecordRebuildIsByteForByte()
    {
        using var t = new TempDir();
        var plugin = RawPlugin.Read(Save(t, Sample()));
        var plain = plugin.ByFormId()[Global];
        Assert.False(plain.IsCompressed);
        Assert.Equal(plain.Bytes, plain.WithSubrecords(plain.Subrecords()).Bytes);
    }

    [Fact]
    public void XxxxSubrecordReadsAndWritesBothWays()
    {
        using var t = new TempDir();
        var plugin = RawPlugin.Read(Save(t, Sample()));
        var book = plugin.ByFormId()[Big];
        var subs = book.Subrecords();
        Assert.Equal(["EDID", "DESC", "DATA"], subs.Select(s => s.Sig));   // no XXXX entry of its own
        Assert.Equal(BigData, subs[1].Data);
        Assert.Equal(new byte[] { 1, 2 }, subs[2].Data);
        Assert.Equal(book.Bytes, book.WithSubrecords(subs).Bytes);   // XXXX written again as stored

        // A subrecord that grows past 65535 bytes gets an XXXX prefix; one that fits gets none.
        var plain = plugin.ByFormId()[Global];
        var grown = plain.WithSubrecords([("EDID", Text("PlainGlobal")), ("DESC", new byte[65_536])]);
        var d = grown.Data();
        var at = 6 + Text("PlainGlobal").Length;
        Assert.Equal("XXXX", Encoding.ASCII.GetString(d, at, 4));
        Assert.Equal(4, BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at + 4)));
        Assert.Equal(65_536, BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at + 6)));
        Assert.Equal("DESC", Encoding.ASCII.GetString(d, at + 10, 4));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at + 14)));
        Assert.Equal(65_536, grown.Subrecords()[1].Data.Length);
        var fits = plain.WithSubrecords([("DESC", new byte[65_535])]).Data();
        Assert.Equal("DESC", Encoding.ASCII.GetString(fits, 0, 4));
        Assert.Equal(65_535, BinaryPrimitives.ReadUInt16LittleEndian(fits.AsSpan(4)));
    }

    [Fact]
    public void BadXxxxAndOverrunningSubrecordsAreRefused()
    {
        var badX = new RawRecord("BOOK", Big, 0, Rec("BOOK", Big, [.. Encoding.ASCII.GetBytes("XXXX"), 2, 0, 1, 2]));
        var e = Assert.Throws<InvalidDataException>(() => badX.Subrecords());
        Assert.Contains("BOOK 01000808", e.Message);
        Assert.Contains("bad XXXX at 0", e.Message);

        var over = new RawRecord("GLOB", Global, 0, Rec("GLOB", Global, [.. Encoding.ASCII.GetBytes("EDID"), 9, 0, 1, 2]));
        e = Assert.Throws<InvalidDataException>(() => over.Subrecords());
        Assert.Contains("GLOB 01000800: EDID at 0 runs past", e.Message);
    }

    [Fact]
    public void SpliceReplacesChosenRecordsAndRecomputesGroupSizes()
    {
        using var t = new TempDir();
        var bytes = Sample();
        var plugin = RawPlugin.Read(Save(t, bytes));
        var before = plugin.ByFormId();
        var scene = new RawRecord("SCEN", Scene, 0, Rec("SCEN", Scene, [.. Sub("EDID", Text("TestSceneLonger")), .. Sub("FNAM", [3, 0, 0, 0])]));
        var temp = new RawRecord("REFR", Temporary, 0, Rec("REFR", Temporary, Sub("EDID", Text("T"))));   // shorter
        var done = plugin.Splice(new Dictionary<uint, RawRecord> { [Scene] = scene, [Temporary] = temp, [0x01000FFF] = temp });
        Assert.Equal(new HashSet<uint> { Scene, Temporary }, done);   // a FormID not in the plugin is not added

        var outBytes = plugin.ToBytes();
        Assert.NotEqual(bytes.Length, outBytes.Length);
        AssertGroupSizes(outBytes);
        Assert.Equal(bytes.AsSpan(0, Header(9).Length).ToArray(), outBytes.AsSpan(0, Header(9).Length).ToArray());   // header record untouched

        var path2 = Save(t, outBytes, "Spliced.esm");
        var after = RawPlugin.Read(path2).ByFormId();
        Assert.Equal(scene.Bytes, after[Scene].Bytes);
        Assert.Equal(temp.Bytes, after[Temporary].Bytes);
        foreach (var (fid, rec) in before)
            if (fid != Scene && fid != Temporary) Assert.Equal(rec.Bytes, after[fid].Bytes);
        Assert.Equal(plugin.ItemCount(), RawPlugin.Read(path2).ItemCount());
    }

    [Fact]
    public void SpliceRefusesAnotherRecordType()
    {
        using var t = new TempDir();
        var plugin = RawPlugin.Read(Save(t, Sample()));
        var wrong = new RawRecord("DIAL", Scene, 0, Rec("DIAL", Scene, []));
        var e = Assert.Throws<InvalidDataException>(() => plugin.Splice(new Dictionary<uint, RawRecord> { [Scene] = wrong }));
        Assert.Contains("01000802: written as SCEN, the copy is DIAL", e.Message);
    }

    [Fact]
    public void ByFormIdRefusesAFormIdStoredTwice()
    {
        using var t = new TempDir();
        var bytes = (byte[])[.. Header(2), .. Top("GLOB", Rec("GLOB", Global, []), Rec("GLOB", Global, []))];
        var plugin = RawPlugin.Read(Save(t, bytes));
        var e = Assert.Throws<InvalidDataException>(() => plugin.ByFormId());
        Assert.Contains("FormID 01000800 is stored twice", e.Message);
    }

    // Each damaged size is refused with the file and the byte where the damage is.
    public static TheoryData<string, int, string> Damage() => new()
    {
        // name, the kind of damage (see Damaged), the expected words ({B} = the damaged byte)
        { "top group too long", -10, "group at byte {B} has size" },
        { "top group too short", -11, "group at byte {B} has size 4" },
        { "record past its group", -12, "GLOB record at byte {B} has size 100000" },
        { "trailing bytes", -13, "a group header at byte {B} runs past the end of the file" },
        { "cut in a record header", -14, "a record or group header at byte {B} runs past its group" },
    };

    static (byte[] Bytes, int Byte) Damaged(int kind)
    {
        var good = Sample();
        var g = Header(9).Length;   // the first top group (GLOB)
        var r = g + 24;             // its first record
        var b = (byte[])good.Clone();
        switch (kind)
        {
            case -10: BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(g + 4), good.Length); return (b, g);
            case -11: BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(g + 4), 4); return (b, g);
            case -12: BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(r + 4), 100_000); return (b, r);
            case -13: return ([.. good, 0x47, 0x52], good.Length);
            default:
                // The GLOB group claims 10 bytes after its first record: a header that can't fit.
                var rlen = 24 + BinaryPrimitives.ReadInt32LittleEndian(good.AsSpan(r + 4));
                var cut = (byte[])[.. good.AsSpan(0, r + rlen), .. new byte[10]];
                BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(g + 4), 24 + rlen + 10);
                return (cut, r + rlen);
        }
    }

    [Theory]
    [MemberData(nameof(Damage))]
    public void DamagedSizesAreRefusedNamingFileAndByte(string name, int kind, string words)
    {
        using var t = new TempDir();
        var (bytes, at) = Damaged(kind);
        var path = Save(t, bytes, name.Replace(' ', '_') + ".esm");
        var expect = words.Replace("{B}", at.ToString());
        foreach (var read in new Func<RawPlugin>[] { () => RawPlugin.Read(path), () => RawPlugin.ReadGroups(path, new HashSet<string> { "GLOB" }) })
        {
            var e = Assert.Throws<InvalidDataException>(read);
            Assert.Contains(path, e.Message);
            Assert.Contains(expect, e.Message);
        }
    }

    [Fact]
    public void NotAPluginIsRefused()
    {
        using var t = new TempDir();
        var path = Save(t, Encoding.ASCII.GetBytes("this is not a plugin at all, just text"), "Text.esm");
        Assert.Contains($"{path} is not a plugin", Assert.Throws<InvalidDataException>(() => RawPlugin.Read(path)).Message);
        Assert.Contains($"{path} is not a plugin", Assert.Throws<InvalidDataException>(() => RawPlugin.ReadGroups(path, new HashSet<string>())).Message);
    }

    [Fact]
    public void ReadGroupsKeepsOnlyTheNamedTopGroupsAsStored()
    {
        using var t = new TempDir();
        var path = Save(t, Sample());
        var all = RawPlugin.Read(path);
        var some = RawPlugin.ReadGroups(path, new HashSet<string> { "QUST", "GLOB" });
        Assert.Equal(all.Header.Bytes, some.Header.Bytes);
        Assert.Equal(["GLOB", "QUST"], some.Groups.Select(g => g.LabelText));   // file order, not the set's
        Assert.Equal([Global, Packed, Quest, Scene, Topic, Info], some.Records().Select(r => r.FormId));
        var expected = (byte[])[.. all.Header.Bytes, .. Top("GLOB",
            Rec("GLOB", Global, [.. Sub("EDID", Text("PlainGlobal")), .. Sub("FLTV", BitConverter.GetBytes(1f))]),
            CompressedRec("GLOB", Packed, PackedData))];
        Assert.Equal(expected, RawPlugin.ReadGroups(path, new HashSet<string> { "GLOB" }).ToBytes());
        Assert.Equal(all.Groups[2].Items.Count, some.Groups[1].Items.Count);   // the quest and its children group
        Assert.Equal(10, Assert.IsType<RawGroup>(some.Groups[1].Items[1]).GroupType);
        Assert.Empty(RawPlugin.ReadGroups(path, new HashSet<string> { "NPC_" }).Groups);
    }

    [Fact]
    public void ReadGroupsNamesTheFileByteInsideALaterGroup()
    {
        using var t = new TempDir();
        var good = Sample();
        var b = (byte[])good.Clone();
        // The INFO record inside the QUST group's children: put a size past its group.
        var info = FindRecord(good, Info);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(info + 4), 9_999);
        var path = Save(t, b);
        var e = Assert.Throws<InvalidDataException>(() => RawPlugin.ReadGroups(path, new HashSet<string> { "QUST" }));
        Assert.Contains($"INFO record at byte {info} has size 9999", e.Message);
        RawPlugin.ReadGroups(path, new HashSet<string> { "GLOB", "CELL" });   // the damaged group is skipped unread
    }

    static int FindRecord(byte[] b, uint fid)
    {
        var want = BitConverter.GetBytes(fid);
        for (var i = 0; i + 16 <= b.Length; i++)
            if (b.AsSpan(i + 12, 4).SequenceEqual(want) && Encoding.ASCII.GetString(b, i, 4) is var s && s.All(char.IsAsciiLetterUpper))
                return i;
        throw new InvalidOperationException($"no record {fid:X8}");
    }
}
