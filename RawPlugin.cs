// Raw access to a plugin as the bytes the file stores, for copying records from another plugin unchanged. Mutagen
// copies a record by reading it into fields and writing them again, which can change the bytes (subrecord padding,
// float forms, compression); RawPlugin keeps every record and group as stored, so a copied record can be put back
// byte for byte after Mutagen has placed it in the right group, and the result checked against the donor.
// RawPlugin.Read keeps the whole tree (the header record, every group header and every record), so Write gives back
// the same bytes; group sizes are recomputed on writing, so records may be replaced or removed in between.
// RawPlugin.ReadGroups reads only the top groups asked for, for a large master.
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace BuildKit;

/// <summary>A record or a group inside a <see cref="RawPlugin"/>.</summary>
public interface IRawItem { }

/// <summary>One record exactly as stored: the 24-byte header and the data after it (compressed when the record is).
/// <see cref="FormId"/> is the FormID as stored, master index in the top byte.</summary>
public sealed record RawRecord(string Type, uint FormId, uint Flags, byte[] Bytes) : IRawItem
{
    /// <summary>The record header flag for zlib-compressed data.</summary>
    public const uint Compressed = 0x00040000;

    /// <summary>True when the record's data is zlib-compressed.</summary>
    public bool IsCompressed => (Flags & Compressed) != 0;

    /// <summary>The form version in the record header.</summary>
    public ushort FormVersion => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(20));

    /// <summary>The record's data after the 24-byte header, decompressed when the record is compressed.</summary>
    public byte[] Data()
    {
        var body = Bytes.AsSpan(24);
        if (!IsCompressed) return body.ToArray();
        if (body.Length < 4) throw new InvalidDataException($"{Type} {FormId:X8}: compressed record has no size");
        var size = BinaryPrimitives.ReadInt32LittleEndian(body);
        if (size < 0) throw new InvalidDataException($"{Type} {FormId:X8}: compressed size {size}");
        using var z = new ZLibStream(new MemoryStream(body[4..].ToArray()), CompressionMode.Decompress);
        var outp = new byte[size];
        z.ReadExactly(outp);
        return outp;
    }

    /// <summary>The record's subrecords in stored order, an XXXX size prefix resolved into the size of the
    /// subrecord after it.</summary>
    public List<(string Sig, byte[] Data)> Subrecords()
    {
        var d = Data();
        var list = new List<(string, byte[])>();
        int i = 0; int? big = null;
        while (i + 6 <= d.Length)
        {
            var sig = Encoding.ASCII.GetString(d, i, 4);
            int size = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 4));
            i += 6;
            if (sig == "XXXX")
            {
                if (size != 4 || i + 4 > d.Length) throw new InvalidDataException($"{Type} {FormId:X8}: bad XXXX at {i - 6}");
                big = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(i)); i += 4; continue;
            }
            if (big is int b) { size = b; big = null; }
            if (size < 0 || i + size > d.Length) throw new InvalidDataException($"{Type} {FormId:X8}: {sig} at {i - 6} runs past the record's data");
            list.Add((sig, d.AsSpan(i, size).ToArray()));
            i += size;
        }
        if (i != d.Length) throw new InvalidDataException($"{Type} {FormId:X8}: subrecords end at {i} of {d.Length} bytes");
        return list;
    }

    /// <summary>This record with new subrecords: the same header (type, flags, FormID, version-control stamp, form
    /// version), the data size recomputed, and the data compressed again when this record is compressed. A subrecord
    /// over 65535 bytes gets an XXXX size prefix.</summary>
    public RawRecord WithSubrecords(IEnumerable<(string Sig, byte[] Data)> subs)
    {
        using var ms = new MemoryStream();
        foreach (var (sig, data) in subs)
        {
            if (sig.Length != 4) throw new ArgumentException($"subrecord signature '{sig}' is not 4 characters", nameof(subs));
            if (data.Length > ushort.MaxValue)
            {
                ms.Write(Encoding.ASCII.GetBytes("XXXX")); ms.Write(BitConverter.GetBytes((ushort)4)); ms.Write(BitConverter.GetBytes(data.Length));
                ms.Write(Encoding.ASCII.GetBytes(sig)); ms.Write(BitConverter.GetBytes((ushort)0));
            }
            else { ms.Write(Encoding.ASCII.GetBytes(sig)); ms.Write(BitConverter.GetBytes((ushort)data.Length)); }
            ms.Write(data);
        }
        var body = ms.ToArray();
        if (IsCompressed)
        {
            using var z = new MemoryStream();
            z.Write(BitConverter.GetBytes(body.Length));
            using (var zs = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true)) zs.Write(body);
            body = z.ToArray();
        }
        var bytes = new byte[24 + body.Length];
        Bytes.AsSpan(0, 24).CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), body.Length);
        body.CopyTo(bytes, 24);
        return this with { Bytes = bytes };
    }
}

/// <summary>A group as stored: its 24-byte header (the size field is recomputed on writing) and its items in order.</summary>
public sealed class RawGroup : IRawItem
{
    /// <summary>The group header as stored. Bytes 4-7 (the size) are rewritten by <see cref="RawPlugin.ToBytes"/>.</summary>
    public byte[] Header { get; }
    /// <summary>The records and groups inside, in stored order.</summary>
    public List<IRawItem> Items { get; } = new();

    public RawGroup(byte[] header)
    {
        if (header.Length != 24) throw new ArgumentException("a group header is 24 bytes", nameof(header));
        Header = header;
    }

    /// <summary>The group type: 0 top (label is a record type), 1 world children, 2-3 interior cell blocks, 4-5
    /// exterior cell blocks, 6 cell children, 7 topic children, 8 and 9 a cell's persistent and temporary children,
    /// 10 quest children (scenes and topics; Starfield).</summary>
    public int GroupType => BinaryPrimitives.ReadInt32LittleEndian(Header.AsSpan(12));
    /// <summary>The label as a number (the parent's FormID for child groups).</summary>
    public uint Label => BinaryPrimitives.ReadUInt32LittleEndian(Header.AsSpan(8));
    /// <summary>The label as text (the record type of a top group).</summary>
    public string LabelText => Encoding.ASCII.GetString(Header, 8, 4);
}

/// <summary>A whole plugin as stored: the header record (TES4) and the top groups. <see cref="Read(string)"/> then
/// <see cref="Write"/> gives back the same bytes.</summary>
public sealed class RawPlugin
{
    /// <summary>The TES4 header record as stored.</summary>
    public RawRecord Header { get; set; }
    /// <summary>The top groups in stored order.</summary>
    public List<RawGroup> Groups { get; } = new();

    RawPlugin(RawRecord header) { Header = header; }

    static string Sig(ReadOnlySpan<byte> b, int at) => Encoding.ASCII.GetString(b.Slice(at, 4));

    /// <summary>Reads the whole plugin at path.</summary>
    public static RawPlugin Read(string path) => Read(File.ReadAllBytes(path), path);

    /// <summary>As <see cref="Read(string)"/>, for a plugin's bytes; path is what a message calls it.</summary>
    internal static RawPlugin Read(byte[] buf, string path)
    {
        if (buf.Length < 24 || Sig(buf, 0) != "TES4") throw new InvalidDataException($"{path} is not a plugin (no TES4 header)");
        var off = 0;
        var header = (RawRecord)ReadItem(buf, ref off, buf.Length, path, 0);
        var plugin = new RawPlugin(header);
        while (off < buf.Length)
        {
            if (off + 24 > buf.Length) throw new InvalidDataException($"{path}: a group header at byte {off} runs past the end of the file");
            if (Sig(buf, off) != "GRUP") throw new InvalidDataException($"{path}: expected a top group at byte {off}");
            plugin.Groups.Add((RawGroup)ReadItem(buf, ref off, buf.Length, path, 0));
        }
        return plugin;
    }

    /// <summary>As <see cref="Read(string)"/>, but keeps only the top groups whose label (a record type such as "QUST") is in
    /// labels, and skips the others without reading them, so a large master isn't read whole. The header record is
    /// kept; <see cref="Write"/> on the result gives a plugin with only those groups.</summary>
    public static RawPlugin ReadGroups(string path, IReadOnlySet<string> labels)
    {
        using var fs = File.OpenRead(path);
        var len = fs.Length;
        var head = new byte[24];
        if (len < 24) throw new InvalidDataException($"{path} is not a plugin (no TES4 header)");
        fs.ReadExactly(head);
        if (Sig(head, 0) != "TES4") throw new InvalidDataException($"{path} is not a plugin (no TES4 header)");
        var hsize = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
        if (hsize < 0 || 24L + hsize > len) throw new InvalidDataException($"{path}: TES4 record at byte 0 has size {hsize}, past the end of the file");
        var hbuf = new byte[24 + hsize];
        head.CopyTo(hbuf, 0);
        fs.ReadExactly(hbuf.AsSpan(24));
        var hoff = 0;
        var plugin = new RawPlugin((RawRecord)ReadItem(hbuf, ref hoff, hbuf.Length, path, 0));
        while (fs.Position < len)
        {
            var at = fs.Position;
            if (at + 24 > len) throw new InvalidDataException($"{path}: a group header at byte {at} runs past the end of the file");
            fs.ReadExactly(head);
            if (Sig(head, 0) != "GRUP") throw new InvalidDataException($"{path}: expected a top group at byte {at}");
            var gsize = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
            if (gsize < 24 || at + (long)gsize > len) throw new InvalidDataException($"{path}: group at byte {at} has size {gsize}, past its parent");
            if (!labels.Contains(Sig(head, 8))) { fs.Seek(gsize - 24, SeekOrigin.Current); continue; }
            var buf = new byte[gsize];
            head.CopyTo(buf, 0);
            fs.ReadExactly(buf.AsSpan(24));
            var off = 0;
            plugin.Groups.Add((RawGroup)ReadItem(buf, ref off, buf.Length, path, at));
        }
        return plugin;
    }

    // Reads the record or group at buf[off] (file byte at + off; at is non-zero when buf holds one top group).
    static IRawItem ReadItem(byte[] buf, ref int off, int end, string path, long at)
    {
        if (off + 24 > end) throw new InvalidDataException($"{path}: a record or group header at byte {at + off} runs past its group");
        var sig = Sig(buf, off);
        var size = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(off + 4));
        if (sig == "GRUP")
        {
            if (size < 24 || off + (long)size > end) throw new InvalidDataException($"{path}: group at byte {at + off} has size {size}, past its parent");
            var g = new RawGroup(buf.AsSpan(off, 24).ToArray());
            var gend = off + size;
            var p = off + 24;
            while (p < gend) g.Items.Add(ReadItem(buf, ref p, gend, path, at));
            off = gend;
            return g;
        }
        if (size < 0 || off + 24L + size > end) throw new InvalidDataException($"{path}: {sig} record at byte {at + off} has size {size}, past its group");
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(off + 8));
        var fid = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(off + 12));
        var rec = new RawRecord(sig, fid, flags, buf.AsSpan(off, 24 + size).ToArray());
        off += 24 + size;
        return rec;
    }

    /// <summary>Every record (not the header, not groups) in stored order.</summary>
    public IEnumerable<RawRecord> Records() => Groups.SelectMany(Walk);

    static IEnumerable<RawRecord> Walk(RawGroup g)
    {
        foreach (var item in g.Items)
            if (item is RawRecord r) yield return r;
            else foreach (var c in Walk((RawGroup)item)) yield return c;
    }

    /// <summary>Every record by its stored FormID. A FormID stored twice throws, naming it.</summary>
    public Dictionary<uint, RawRecord> ByFormId()
    {
        var all = new Dictionary<uint, RawRecord>();
        foreach (var r in Records())
            if (!all.TryAdd(r.FormId, r)) throw new InvalidDataException($"FormID {r.FormId:X8} is stored twice");
        return all;
    }

    /// <summary>The number of records and groups, not counting the header: the count a plugin's HEDR holds.</summary>
    public int ItemCount() => Groups.Sum(Count);

    static int Count(RawGroup g) => 1 + g.Items.Sum(i => i is RawGroup c ? Count(c) : 1);

    /// <summary>The plugin's bytes, every group size recomputed from what it holds now.</summary>
    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        ms.Write(Header.Bytes);
        foreach (var g in Groups) WriteGroup(g, ms);
        return ms.ToArray();
    }

    /// <summary>Writes <see cref="ToBytes"/> to path.</summary>
    public void Write(string path) => File.WriteAllBytes(path, ToBytes());

    static void WriteGroup(RawGroup g, Stream outp)
    {
        using var body = new MemoryStream();
        foreach (var item in g.Items)
            if (item is RawRecord r) body.Write(r.Bytes);
            else WriteGroup((RawGroup)item, body);
        var header = (byte[])g.Header.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), checked(24 + (int)body.Length));
        outp.Write(header);
        body.Position = 0;
        body.CopyTo(outp);
    }

    /// <summary>Replaces each record whose stored FormID is a key of replace with that record, in place. Returns the
    /// FormIDs replaced. A replacement of another record type throws, naming the FormID.</summary>
    public HashSet<uint> Splice(IReadOnlyDictionary<uint, RawRecord> replace)
    {
        var done = new HashSet<uint>();
        foreach (var g in Groups) Splice(g, replace, done);
        return done;
    }

    static void Splice(RawGroup g, IReadOnlyDictionary<uint, RawRecord> replace, HashSet<uint> done)
    {
        for (var i = 0; i < g.Items.Count; i++)
        {
            if (g.Items[i] is RawGroup c) { Splice(c, replace, done); continue; }
            var r = (RawRecord)g.Items[i];
            if (!replace.TryGetValue(r.FormId, out var with)) continue;
            if (with.Type != r.Type) throw new InvalidDataException($"{r.FormId:X8}: written as {r.Type}, the copy is {with.Type}");
            g.Items[i] = with;
            done.Add(r.FormId);
        }
    }
}
