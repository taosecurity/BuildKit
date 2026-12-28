using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;

namespace BuildKit.Tests;

// A link in every field that is one FormID, of every record type xEdit defines (LinkFields.cs), copied into a plugin with
// another master order. The donor lists A.esm and B.esm, the new plugin B.esm and A.esm, so a link to B's record is 01xxxxxx in
// one and 00xxxxxx in the other. Each field gets a record of its own, because a link that Mutagen lists is renumbered
// everywhere in its record and would hide a missed one. The donors are put together from bytes, so a field that Mutagen
// doesn't have, or a record type that it can't write empty, is there as another tool would store it.
// No field is left out in silence: a copy that stops must be on the lists below with its reason, one that stops being a stop
// fails the test too, and the run prints what it covered.
public class RecordCopyFieldTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // ---- what can't be copied, with a part of the message it stops with ----

    // Mutagen has no class for these record types, so a donor's record of one isn't found.
    static readonly HashSet<string> NoSuchType = ["ASTP", "DUAL", "INGR", "LVSP", "PLYR", "RELA", "SCRL", "TACT"];

    // The fields whose copy stops: how it is copied (o Override, c a changed Override, n a new record, s below), a part of the message,
    // the field, and the record types. * is every type that can have components and whose class in Mutagen has none.
    const string StopList = """
        // BuildKit refuses these when a number in them would change: Mutagen doesn't read them there, and their layout varies (HasUnplacedLinks).
        ocn|renumber|BGSStoredTraversals_Component STRD|*
        ocn|renumber|BGSVehicleConfig VCSB VMRT|*
        ocn|renumber|NVMI|NAVI
        ocn|renumber|OBTE OBTF OBTS|CONT TERM
        oc|renumber|VMAD|CELL
        ocn|renumber|VMAD|GWED LMSW
        // Mutagen can't read these. xEdit has a start scene's node in SCEN CNAM, and Mutagen none; REGN RDWT isn't finished; in the
        // rest it takes a component's field, or an ambience set's planets, for something else.
        ocn|Unexpected header|ANAM TNAM UNAM CNAM|SCEN
        ocn|point outside|ASAS ASAE kind 1|AMBS
        ocn|point outside|BGSActivityTracker ATCP ATAN DNAM CTDA|AMMO
        ocn|out of the range|BGSActivityTracker ATCP ATAN DNAM CTDA|DMGT LENS MUST
        ocn|out of the range|BGSOverlayDesignatedPlacementInfo_Component DATA|LGTM SPGD
        ocn|out of the range|BGSPlanetContentManagerContentProperties_Component ZNAM NAM2|ZOOM
        ocn|out of the range|BGSPlanetContentManagerContentProperties_Component ZNAM NAM5|ZOOM
        ocn|out of the range|BGSPlanetContentManagerContentProperties_Component ZNAM NAM6|ZOOM
        ocn|out of the range|BGSPlanetContentManagerContentProperties_Component ZNAM NAM7|ZOOM
        ocn|out of the range|BGSPlanetContentManagerContentProperties_Component ZNAM UNAM|INNR ZOOM
        cn|out of the range|BGSWorldSpaceOverlay_Component SNAM BNAM|AAMD
        ocn|not implemented|RDAT RDWT|REGN
        cn|out of the range|UniqueOverlayList_Component DATA|CAMS
        ocn|out of the range|UniqueOverlayList_Component DATA|LGTM SPGD TRNS
        cn|out of the range|UniquePatternPlacementInfo_Component DATA|CAMS
        ocn|out of the range|UniquePatternPlacementInfo_Component DATA|LGTM SPGD TRNS
        // Mutagen 0.55.0 can't read an item's owner (COED) back from the finished plugin; the message names the record.
        cn|can't read this copy back|ALCS ALST COCT CNTO COED|QUST
        cn|can't read this copy back|ALST COCT CNTO COED|QUST
        cn|can't read this copy back|COCT CNTO COED|CONT FURN NPC_
        cn|can't read this copy back|LVLO COED|LVLB LVLI LVLN
        cn|can't read this copy back|TESContainer_Component COCT CNTO COED|ACHR ACTI ADDN ALCH AOPS ARMA ARMO ARTO AVMD BMMO BNDS BOOK COBJ CONT DIAL DOOR EFSH ENCH EXPL FACT FLOR FURN GBFM GRAS HAZD HDPT INFO IPCT LAYR LGDI LIGH LVLB LVLI LVLN LVLP MGEF MISC MSTT NOTE NPC_ OMOD PCBN PDCL PKIN PNDT PROJ RACE REFR SCOL SFBK SFPT SFTR STAT STND TERM WEAP WRLD
        n|can't read this copy back|TESContainer_Component COCT CNTO COED|ANIO BMOD BPTD CHAL FLST GCVR GLOB KYWD LCRT LMSW PCCN QUST RFGP STBH STDT STMP TODD
        // Mutagen writes these at another place than the donor has them, so a change of the record can't be placed.
        c|be placed among|BGSActivityTracker ATCP ATAN DNAM CTDA|CAMS CLFM CNDF LSCR LVSC MESG PACK PCMT RSPJ SPEL
        c|be placed among|BGSAddToInventoryOnDestroy_Component INAM|OTFT PMFT
        c|be placed among|BGSCrowdComponent_Component CDND PRPS|CLAS LCTN
        c|be placed among|BGSCrowdComponent_Component CDND PRPS CTDA|CAMS CLFM CNDF LSCR LVSC MESG MUST PACK PCMT RSPJ SPEL
        c|be placed among|BGSKeywordForm_Component KSIZ KWDA|AMMO CAMS GPOF IDLM IRES LCTN SOUN SPCH SPEL
        c|be placed among|BGSPlanetContentManagerContentProperties_Component ZNAM CTDA|CAMS CLFM CNDF LSCR LVSC MESG MUST PACK PCMT RSPJ SPEL
        c|be placed among|BGSPlanetContentManagerContentProperties_Component ZNAM NAM2|IRES
        c|be placed among|BGSPlanetContentManagerContentProperties_Component ZNAM UNAM|WATR
        c|be placed among|BGSPropertySheet_Component PRPS|CLAS LCTN
        c|be placed among|BGSWorldSpaceOverlay_Component SNAM BNAM|ASPC RSPJ
        c|be placed among|TESImageSpaceModifiableForm_Component MNAM|CAMS LCTN LTEX SPEL WATR
        c|be placed among|UniquePatternPlacementInfo_Component DATA|AACT DFOB FSTP LCTN
        // The same for a new record, which is read back.
        n|read back|BGSActivityTracker ATCP ATAN DNAM CTDA|CAMS CLFM CNDF LSCR LVSC MESG PACK PCMT RSPJ SPEL
        n|read back|BGSAddToInventoryOnDestroy_Component INAM|OTFT PMFT
        n|read back|BGSCrowdComponent_Component CDND PRPS|CLAS LCTN
        n|read back|BGSCrowdComponent_Component CDND PRPS CTDA|CAMS CLFM CNDF LSCR LVSC MESG MUST PACK PCMT RSPJ SPEL
        n|read back|BGSKeywordForm_Component KSIZ KWDA|AMMO CAMS GPOF IDLM IRES LCTN SOUN SPCH SPEL
        n|read back|BGSPlanetContentManagerContentProperties_Component ZNAM CTDA|CAMS CLFM CNDF LSCR LVSC MESG MUST PACK PCMT RSPJ SPEL
        n|read back|BGSPlanetContentManagerContentProperties_Component ZNAM NAM2|IRES
        n|read back|BGSPlanetContentManagerContentProperties_Component ZNAM UNAM|WATR
        n|read back|BGSPropertySheet_Component PRPS|CLAS LCTN
        n|read back|BGSWorldSpaceOverlay_Component SNAM BNAM|ASPC RSPJ
        n|read back|TESImageSpaceModifiableForm_Component MNAM|CAMS LCTN LTEX SPEL WATR
        n|read back|UniquePatternPlacementInfo_Component DATA|AACT DFOB FSTP LCTN
        // Override, with a small ID beside a link (s): Mutagen writes another length, so its write doesn't show which of the two
        // overlapping numbers is the link.
        s|and they overlap|CNAM|PNDT
        s|and they overlap|FNAM|SFTR
        // A topic is copied as new only with its lines.
        n|line list|TIFL|DIAL
        """;

    static readonly Dictionary<(string Field, char Mode), string> Stops = StopList.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !l.StartsWith("//")).Select(l => l.Split('|'))
        .SelectMany(p => p[3].Split(' ').SelectMany(t => t == "*" ? UnreadComponents() : [t]).SelectMany(t => p[0].Select(mode => (Key: (t + " " + p[2], mode), Message: p[1])))).ToDictionary(x => x.Key, x => x.Message);

    // The types that can have components and whose class in Mutagen doesn't have them.
    static List<string> UnreadComponents()
    {
        var with = typeof(Npc).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(StarfieldMajorRecord).IsAssignableFrom(t))
            .Where(t => t.GetProperty("Components")?.PropertyType == typeof(Noggog.ExtendedList<AComponent>))
            .Select(t => ((Loqui.ILoquiObject)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t)).Registration)
            .Select(r => ((RecordType)(r.GetType().GetProperty("TriggeringRecordType")?.GetValue(r) ?? r.GetType().GetField("TriggeringRecordType")!.GetValue(r))!).Type).ToHashSet();
        return LinkFields.Table.Split('\n').Where(l => l.Contains(" +components")).Select(l => l[..4]).Where(t => !NoSuchType.Contains(t) && !with.Contains(t)).ToList();
    }

    internal static bool CantBeNew(string type) => Placed.Contains(type) || type is "CELL" or "WRLD";

    static string? TypeStop(string type, string mode) =>
        mode == "new" && CantBeNew(type) ? "can't be copied as new records"
        : type == "NAVM" ? "is a navmesh; BuildKit can't copy navmeshes"
        : NoSuchType.Contains(type) ? $"is listed as {type}, a record type that Mutagen has no class for" : null;

    // The message above is right only when every other type is known.
    [Fact]
    public void EveryTypeButTheseHasAClassInMutagen() =>
        Assert.Equal(NoSuchType.Order(), Read().Trials.Select(t => t.Type).Distinct().Where(t => !RecordCopy.RecordTypes.Value.Contains(t)).Order());

    // The links of one run: into the donor's second master, which moves; to records of a light or medium donor's own, stored in the
    // full form (OwnLinks); or into its first master with a small ID beside them (WithSmallId).
    static OwnLinks? Own(string links) => links switch { "light" => new(PluginStyle.Light, FullLinks: true), "medium" => new(PluginStyle.Medium, FullLinks: true), _ => null };

    // Links to the donor's own records leave the masters' numbers alone, so Override copies two conditions that Mutagen misreads,
    // and what stops an ambience set with planets is BuildKit. Where Mutagen writes the made-up field otherwise (OtherShape), nothing
    // shows that the number in the full form is a link.
    static string? FieldStop(string name, string mode, string links) =>
        links == "small ID" && mode == "override" ? FieldStop(name, "s") ?? FieldStop(name, mode)
        : Own(links) == null ? FieldStop(name, mode) : name == "AMBS ASAS ASAE kind 1" ? "ASAE holds planets"
        : OtherShape.Contains(name) ? mode switch { "override" => "in the form that its records don't have", "new" => "read back", _ => "be placed among" }
        : name.StartsWith("AMMO BGSActivityTracker ATCP ATAN DNAM CTDA kind") ? mode switch { "override" => null, "new" => "read back", _ => "be placed among" } : FieldStop(name, mode);

    static readonly string[] OtherShape = ["PERK PRRK PRKE DATA kind 0", "PERK PRRK PRKE DATA kind 1", "PNDT CNAM", "SFTR FNAM"];

    static string? FieldStop(string name, string mode) =>
        Stops.TryGetValue((name, mode[0]), out var reason) || Stops.TryGetValue((name.Split(" kind ")[0], mode[0]), out reason) || Stops.TryGetValue((name.Split(" VMAD ")[0] + " VMAD", mode[0]), out reason) ? reason : null;

    // The types that have no FormID by xEdit's definitions.
    static readonly string[] WithoutLinks = ["DLVW", "EYES", "GMST", "GPOG", "IMAD", "MOVT", "NOCM", "PSDC", "PTST", "TDED"];

    [Theory]
    [InlineData("override", "")]
    [InlineData("changed", "")]   // the builder changes the copy too, so it is compared with Mutagen's write
    [InlineData("new", "")]
    [InlineData("override", "light")]
    [InlineData("changed", "light")]
    [InlineData("new", "light")]
    [InlineData("override", "medium")]
    [InlineData("changed", "medium")]
    [InlineData("new", "medium")]
    [InlineData("override", "small ID")]
    [InlineData("changed", "small ID")]
    [InlineData("new", "small ID")]
    public void EveryLinkFieldFollowsTheMastersOrder(string mode, string links)
    {
        var (trials, without) = Read();
        Assert.Equal(WithoutLinks, without);
        var own = Own(links);
        if (links == "small ID") trials = trials.Select(WithSmallId).OfType<Trial>().ToList();
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        OwnMasters(masters.Path);
        // One copy for each type, and one for each field that is expected to stop. A type that stops as a whole needs only one.
        var batches = trials.GroupBy(t => t.Type).SelectMany(g => TypeStop(g.Key, mode) != null ? [[g.First()]]
            : g.Where(t => FieldStop(t.Name, mode, links) != null).Select(t => new List<Trial> { t }).Append(g.Where(t => FieldStop(t.Name, mode, links) == null).ToList())).Where(b => b.Count > 0).ToList();
        var outcomes = batches.AsParallel().SelectMany(b => b.Zip(Copy(masters.Path, version, b, mode, own))).ToList();
        var wrong = outcomes.Where(o => (TypeStop(o.First.Type, mode) ?? FieldStop(o.First.Name, mode, links)) is { } stop ? o.Second?.StartsWith("stopped") != true || !o.Second.Contains(stop) : o.Second != null)
            .Select(o => $"{o.First.Name}: {o.Second ?? "copied right, but it is on the list of stops"}").ToList();
        var copied = outcomes.Count(o => o.Second == null);
        output.WriteLine($"{mode} {links}: {copied} of {trials.Count} fields followed the masters, {trials.Count - copied} can't be copied (named above)");
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong)}");
    }

    // What Mutagen says about a record that it can't read names no record.
    [Fact]
    public void AStopOfMutagensNamesTheRecordAndAWayOut()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        string Stop(Trial trial, string mode) => Assert.Single(Copy(masters.Path, version, [trial], mode))!;
        var damaged = new Trial("CLFM", "no CNAM", [("FNAM", new byte[4])], 0, []);
        foreach (var mode in new[] { "override", "changed", "new" })
            Assert.Equal("stopped: InvalidOperationException: 000900:B.esm (Record0) can't be read from Donor.esm: Did not find expected CNAM subrecord. The record is damaged, or Mutagen can't read one of its fields, as in a ship that BuildKit marked (README.md, \"Ship files\"); " +
                "leave it out of the list, or look at it in a plugin editor such as the Creation Kit and correct it there", Stop(damaged, mode));
        var owned = Read().Trials.First(t => t.Name.StartsWith("CONT") && t.Name.Contains("COED"));
        Assert.Null(Assert.Single(Copy(masters.Path, version, [owned], "override")));
        const string Problem = "Mutagen can't read this copy back, so BuildKit can't check it: Object reference not set to an instance of an object. An item with an owner (COED) in a container, person or leveled list is a known case; ";
        Assert.Equal($"stopped: InvalidOperationException: CONT 000900:B.esm (Record0): {Problem}copy the record without changing it, or change it in a plugin editor such as the Creation Kit", Stop(owned, "changed"));
        Assert.Equal($"stopped: InvalidOperationException: CONT 000800:Out.esm (NewRecord0): {Problem}leave 000900:B.esm out of the list, or make the new record in a plugin editor such as the Creation Kit", Stop(owned, "new"));
    }

    // Listed under its cell or without a parent, as Mutagen gives it none.
    [Fact]
    public void ANavmeshIsRefusedByName()
    {
        using var temp = new TempDir();
        FormKey mesh, cell;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            var c = new Cell(b) { EditorID = "BaseCell" }; cell = c.FormKey;
            var n = new NavigationMesh(b); mesh = n.FormKey;
            c.NavigationMeshes.Add(n);
            Fixtures.AddInteriorCell(b, c);
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        foreach (var list in new List<CopyRecord>[] { [new(mesh, "NAVM", null)], [new(cell, "CELL", "BaseCell"), new(mesh, "NAVM", null, cell)] })
        {
            var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
            var stopped = Assert.Throws<InvalidOperationException>(() => RecordCopy.Override(mod, data, Path.Combine(temp.Path, "Base.esm"), list, [ModKey.FromFileName("Base.esm")]));
            Assert.Equal($"{mesh} is a navmesh; BuildKit can't copy navmeshes, so leave it out of the list and change it in the Creation Kit", stopped.Message);
            Assert.Empty(mod.EnumerateMajorRecords());
        }
    }

    // ALLA is a record in a camera action, and an alias number in others.
    [Fact]
    public void AliasNumberOfASceneActionStays()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var action = Written(Action(6, "ALLA=05000000 REPL:4 HNAM:4 VCLR:4"));
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("SCEN", "alias", action, action.FindIndex(s => s.Sig == "ALLA"), [0])], "override")));
    }

    // A traversal whose flag says it has no link is 4 bytes shorter, so the place of the next one's link depends on it.
    [Theory]
    [InlineData("REFR")]
    [InlineData("CELL")]
    public void TraversalWithoutALinkMovesTheNextOne(string type)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var data = new byte[56 + 52 + 56];
        data[56 + 40] = 4;
        foreach (var place in new[] { 44, 56 + 52 + 44 }) BitConverter.GetBytes(Target).CopyTo(data, place);
        foreach (var mode in new[] { "override", "changed" })
            Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial(type, "traversals", [("XTV2", data)], 0, [44, 56 + 52 + 44])], mode)));
    }

    // A field whose links can't be renumbered stops the copy only when a number would have to change.
    [Fact]
    public void FieldThatCannotBeRenumberedCopiesUnderTheSameMasters()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var (trials, _) = Read();
        foreach (var name in new[] { "CELL VMAD objects", "CONT OBTE OBTF OBTS", "NAVI NVMI", "AACT BGSStoredTraversals_Component STRD" })
        {
            var trial = trials.First(t => t.Name.StartsWith(name));
            Assert.Contains("can't renumber", Assert.Single(Copy(masters.Path, version, [trial], "override")));
            Assert.Null(Assert.Single(Copy(masters.Path, version, [trial], "same order")));
        }
    }

    // The same when the links go to a record of the donor's own and the donor is one of the plugin's masters, at the place
    // its own records have in it, or after one master more, which moves them and no other record.
    [Fact]
    public void FieldThatCannotBeRenumberedStopsWhenOnlyTheDonorsOwnRecordsMove()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var (trials, _) = Read();
        foreach (var name in new[] { "CELL VMAD objects", "CONT OBTE OBTF OBTS", "NAVI NVMI", "AACT BGSStoredTraversals_Component STRD" })
        {
            var trial = trials.First(t => t.Name.StartsWith(name));
            var subrecords = trial.Subrecords.ToList();
            var data = (byte[])subrecords[trial.Link].Data.Clone();
            foreach (var place in trial.Places) BitConverter.GetBytes(DonorsOwn).CopyTo(data, place);
            subrecords[trial.Link] = (subrecords[trial.Link].Sig, data);
            var own = trial with { Subrecords = subrecords };
            Assert.Null(Assert.Single(Copy(masters.Path, version, [own], "donor in its place")));
            var stopped = Assert.Single(Copy(masters.Path, version, [own], "donor moved"));
            Assert.Contains("can't renumber", stopped);
            Assert.Contains("(A.esm, B.esm, and Donor.esm after them)", stopped);
        }
    }

    // The message says to declare the field to copy the record without it. Where no number has to change, the donor's stays.
    [Fact]
    public void DeclaredFieldThatCannotBeRenumberedIsLeftOut()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var (trials, _) = Read();
        foreach (var name in new[] { "CELL VMAD objects", "CONT OBTE OBTF OBTS", "NAVI NVMI", "AACT BGSStoredTraversals_Component STRD" })
        {
            var trial = trials.First(t => t.Name.StartsWith(name));
            var rest = trial.Subrecords.Where((_, i) => i != trial.Link).Select(s => s.Sig);
            Assert.Equal($"other subrecords: {string.Join(" ", rest.Prepend("EDID"))}", Assert.Single(Copy(masters.Path, version, [trial], "declared")));
            Assert.Null(Assert.Single(Copy(masters.Path, version, [trial], "declared same order")));
        }
    }

    // The type and status bytes of a script's property, with the letters before them, look like a FormID of the donor's
    // second master ("st", 1, 1 = 01017473), and that master moves. The property holds no record.
    [Fact]
    public void ScriptWithoutALinkThatMovesCopies()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        byte[] data = [6, 0, 2, 0, 1, 0, 1, 0, (byte)'S', 0, 1, 0, 4, 0, .. "Test"u8, 1, 1, 0, 0, 0xFF, 0xFF, 0, 0, 0, 0];
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("CELL", "empty object", [("VMAD", data)], 0, [])], "override")));
    }

    // Every condition parameter that is a record, where Mutagen doesn't read the condition: on a terminal, and in a component.
    [Theory]
    [InlineData(0)]
    [InlineData(2)]   // the condition uses aliases
    public void EveryRecordParameterFollowsWhereMutagenReadsNoCondition(byte flags)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var parameters = RecordCopyMastersPlainByteTests.RecordParameters();
        foreach (var (type, component) in new[] { ("TERM", false), ("PACK", true) })
        {
            var place = Read().Trials.First(t => t.Type == type && t.Subrecords[t.Link].Sig == "CTDA" && t.Subrecords.Any(s => s.Sig == "BFCB") == component && FieldStop(t.Name, "override") == null);
            var trials = parameters.Select(p =>
            {
                var data = new uint[] { flags, 0, p.Function, p.At == 12 ? Target : 0, p.At == 16 ? Target : 0, 0, 0, 0xFFFFFFFF }.SelectMany(BitConverter.GetBytes).ToArray();
                return place with { Name = $"{type} {p}", Subrecords = place.Subrecords.Select((s, i) => i == place.Link ? (s.Sig, data) : s).ToList(), Places = [p.At] };
            }).ToList();
            var wrong = trials.Zip(Copy(masters.Path, version, trials, "override")).Where(o => o.Second != null).Select(o => $"{o.First.Name}: {o.Second}").ToList();
            Assert.True(wrong.Count == 0, $"{wrong.Count} of {trials.Count} wrong:\n{string.Join("\n", wrong)}");
        }
    }

    // An alias number or a package data index in a condition is no record, on every type and in every component that has
    // conditions. GetValue's actor value (14) is a record there too, as Mutagen has it, and a small one is common.
    [Theory]
    [InlineData(2, 560, 5, 5)]
    [InlineData(8, 560, 5, 5)]
    [InlineData(2, 14, 5, 0x01000005)]
    [InlineData(0, 560, 5, 0x01000005)]
    public void SmallNumberInAConditionIsReadTheSameOnEveryType(byte flags, uint function, uint parameter, uint expected)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        byte[] Condition(uint first) => new uint[] { flags, 0, function, first, 0, 0, 0, 0xFFFFFFFF }.SelectMany(BitConverter.GetBytes).ToArray();
        var conditions = Read().Trials.Where(t => t.Subrecords[t.Link].Sig == "CTDA" && TypeStop(t.Type, "override") == null && FieldStop(t.Name, "override") == null)
            .GroupBy(t => t.Type + " " + string.Join(" ", t.Subrecords.Select(s => s.Sig == "BFCB" ? Encoding.ASCII.GetString(s.Data) : s.Sig))).Select(g => g.First())
            .Select(t => t with { Subrecords = With(t, Condition(parameter)), Expected = With(t, Condition(expected)) }).ToList();
        static List<(string, byte[])> With(Trial t, byte[] data) => t.Subrecords.Select((s, i) => i == t.Link ? (s.Sig, data) : s).ToList();
        // PACK's components are among those that Mutagen doesn't read, and it has no conditions on a terminal.
        Assert.Contains(conditions, t => t.Type == "TERM" && !t.Subrecords.Any(s => s.Sig == "BFCB"));
        Assert.Contains(conditions, t => t.Type == "PACK" && t.Subrecords.Any(s => s.Sig == "BFCB"));
        // One record a copy: a link that Mutagen lists elsewhere in a record is renumbered in all of it.
        var wrong = conditions.AsParallel().Select(t => (t.Name, Result: Copy(masters.Path, version, [t], "override").Single())).Where(o => o.Result != null).Select(o => $"{o.Name}: {o.Result}").ToList();
        output.WriteLine($"{conditions.Count} places with conditions");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {conditions.Count} wrong:\n{string.Join("\n", wrong)}");
    }

    const uint Target = 0x01000800, FirstRecord = 0x01000900, Parent = 0x01000801, Topic = 0x01000802, DonorsOwn = 0x02000900;

    /// <summary>A record to copy: the subrecords after its EditorID, which of them has the links, their places in it, and whether they
    /// go into the donor's first master, not its second.</summary>
    internal sealed record Trial(string Type, string Name, List<(string Sig, byte[] Data)> Subrecords, int Link, List<int> Places, List<(string Sig, byte[] Data)>? Expected = null, bool FirstMaster = false);

    // ---- the table ----

    sealed record Node(string Sig, char Mark, int Size, List<Node>? Members, string Layout = "");

    static List<Node> Parse(string text, Dictionary<string, string> shared)
    {
        var at = 0;
        List<Node> Members()
        {
            var list = new List<Node>();
            while (at < text.Length && text[at] != ')')
            {
                if (text[at] == ' ') { at++; continue; }
                if (text[at] == '(') { at++; list.Add(new Node("", ' ', 0, Members())); at++; continue; }
                var end = text.IndexOfAny([' ', ')'], at);
                var word = text[at..(end < 0 ? text.Length : end)];
                at += word.Length;
                if (word == "+components") { list.Add(new Node(word, '+', 0, null)); continue; }
                if (word[0] == '+') { list.AddRange(Parse(shared[word], shared)); continue; }
                var (mark, size) = (word.Length > 4 && word[4] is '@' or '#' ? word[4] : ' ', word.LastIndexOf(':'));
                list.Add(new Node(word[..4], mark, size > 0 ? int.Parse(word[(size + 1)..]) : mark == '@' ? 4 : 0, null, mark == '#' ? word[5..(size > 0 ? size : word.Length)] : ""));
            }
            return list;
        }
        return Members();
    }

    static Node First(Node n) => n.Members == null ? n : First(n.Members[0]);

    static readonly string Race = $"DAT2:221 {string.Join(" ", Enumerable.Repeat("NAME:1", 64))} RBPC:256";

    // What a record must have before Mutagen can read or write it, in the table's notation, with = before given bytes.
    static readonly Dictionary<string, string> Always = new()
    {
        ["AOPS"] = "ANAM:44",
        ["BOOK"] = "DATA:8 DNAM:17",   // Mutagen reads what DNAM teaches only beside DATA
        ["CLFM"] = "CNAM:4 FNAM:4",
        ["INNR"] = "UNAM:4",
        ["NOTE"] = "DNAM=01",
        ["NPC_"] = "ACBS:16 AIDT:7 DNAM:8",
        ["OMOD"] = "DATA=0000000000000000000006000000204E4F4E45000000000000000000000000000000",   // for no kind of item
        ["PACK"] = "PKDT:12 PSDT:12 PKCU:12 XNAM:1",
        ["PROJ"] = "PROD:114",
        ["RACE"] = Race,
    };

    // A scene action: its type decides which subrecords can follow the ones that every action has.
    static string Action(int type, string rest) => $"ANAM={type:X2}00 NAM0:1 ALID:4 INAM:4 FNAM:4 SNAM:4 ENAM:4 {rest} ANAM";

    // The fields that Mutagen reads only among others than the first of their group, with all of them.
    static readonly Dictionary<string, string> Among = new()
    {
        ["TMLM ISIZ ITXT TNAM"] = "ISIZ=01000000 ITXT:1 ISTX:1 ISET=0100000000000000 ITID:2 TNAM@",   // a menu
        ["TMLM ISIZ ITXT BNAM"] = "ISIZ=01000000 ITXT:1 ISTX:1 ISET=0500000000000000 ITID:2 BNAM@",   // a data slate
        ["LGDI CITC CTDA"] = "LNAM:8 CITC=01000000 CTDA#",   // the conditions of one entry
        // Three groups of a race start with these two markers; the head parts are in the last.
        ["FSTS DATA"] = "XCNT=0200000002000000020000000200000002000000 DATA#",
        ["AMBS ASAS ASAE"] = "ASAS=01000000 ASAE#",
        ["PACK IDLF IDLA"] = "PKDT:12 PSDT:12 IDLF:1 IDLC=02000000 IDLT:4 IDLA# PKCU:12 XNAM:1",
        ["PACK ANAM PLDT"] = "PKDT:12 PSDT:12 PKCU=010000000000000000000000 ANAM=4C6F636174696F6E00 PLDT# UNAM:1 XNAM:1",
        ["PACK ANAM PTDA"] = "PKDT:12 PSDT:12 PKCU=010000000000000000000000 ANAM=53696E676C6552656600 PTDA# UNAM:1 XNAM:1",
        ["PERK PRRK PRKE DATA kind 0"] = "PRRK PRKE:3 DATA# PRKF PRRF",
        ["PERK PRRK PRKE DATA kind 1"] = "PRRK PRKE=010000 DATA# PRKF PRRF",
        // An entry point, with the function that goes with the kind of data.
        ["PERK PRRK PRKE EPFT EPFD kind 3"] = "PRRK PRKE=020000 DATA=000801 EPFT=03 EPFD# PRKF PRRF",
        ["PERK PRRK PRKE EPFT EPFD kind 4"] = "PRRK PRKE=020000 DATA=000901 EPFT=04 EPFB:2 EPF2=00 EPF3:2 EPFD# PRKF PRRF",
        ["PERK PRRK PRKE EPFT EPFD kind 5"] = "PRRK PRKE=020000 DATA=000A01 EPFT=05 EPFD# PRKF PRRF",
        ["PERK PRRK PRKE EPFT EPFD kind 8"] = "PRRK PRKE=020000 DATA=000501 EPFT=08 EPFD# PRKF PRRF",
        ["PERK PRRK PRKE EPFT EPFD kind 9"] = "PRRK PRKE=020000 DATA=001001 EPFT=09 EPFD# PRKF PRRF",
        ["RACE MNAM INDX HEAD"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM INDX:4 HEAD@",
        ["RACE MNAM BNAM"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM BNAM@",
        ["RACE MNAM FNAM INDX HEAD"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM FNAM INDX:4 HEAD@",
        ["RACE MNAM FNAM BNAM"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM FNAM BNAM@",
        ["PACK ANAM STSC"] = "PKDT:12 PSDT:12 PKCU=010000000000000000000000 ANAM=5363656E6500 STSC@ UNAM:1 XNAM:1",
        ["SCEN ANAM DATA"] = Action(0, "DATA@ DMAX:4 DMIN:4"),
        ["SCEN ANAM DATA VENC"] = Action(0, "DATA:4 DMAX:4 DMIN:4 VENC@"),
        ["SCEN ANAM DATA WED0"] = Action(0, "DATA:4 DMAX:4 DMIN:4 WED0#"),
        ["SCEN ANAM DATA WED1"] = Action(5, "DATA:4 WED0:40 WED1#"),
        ["SCEN ANAM WED0"] = Action(3, "WED0# DTGT:4"),
        ["SCEN ANAM LCEP CTDA"] = Action(4, "INTT:2 CITC=01000000 CTDA#"),
        ["SCEN ANAM CNAM CTDA"] = Action(7, "CNAM:4 ALLA:4 CTDA#"),
        ["SCEN ANAM REPL WED0"] = Action(8, "REPL:4 HNAM:4 VCLR:4 WED0#"),
        ["SCEN ANAM REPL CTDA"] = Action(8, "REPL:4 HNAM:4 VCLR:4 CTDA#"),
        ["SCEN ANAM BNAM CTDA"] = Action(9, "BNAM:4 VCLR:4 CTDA#"),
        ["SCEN ANAM PNAM"] = Action(1, "PNAM@"),
        ["SCEN ANAM WED0 ESCE"] = Action(3, "DTGT:4 ESCE@ ESCS:4"),
        ["SCEN ANAM WED0 ESCE ESCS"] = Action(3, "DTGT:4 ESCE:4 ESCS@"),
        ["SCEN ANAM WED0 ESCE PPST"] = Action(3, "DTGT:4 ESCE:4 PPST@"),
        ["SCEN ANAM WED0 ESCE PNST"] = Action(3, "DTGT:4 ESCE:4 PNST@"),
        ["SCEN ANAM WED0 ESCE PASP"] = Action(3, "DTGT:4 ESCE:4 PASP@"),
        ["SCEN ANAM LCEP"] = Action(4, "LCEP@ INTT:2 CITC:4"),
        ["SCEN ANAM LCEP STSC"] = Action(4, "STSC@ INTT:2 CITC:4"),
        ["SCEN ANAM DNAM REPL"] = Action(6, "ALLA:4 REPL@ HNAM:4 VCLR:4"),
        ["SCEN ANAM CNAM"] = Action(7, "CNAM@ ALLA:4"),
        ["SCEN ANAM CNAM ALLA"] = Action(7, "ALLA@ REPL:4 HNAM:4 VCLR:4"),
        ["SCEN ANAM CNAM REPL"] = Action(7, "ALLA:4 REPL@ HNAM:4 VCLR:4"),
        ["SCEN ANAM REPL"] = Action(8, "REPL@ HNAM:4 VCLR:4"),
        ["SCEN ANAM REPL BIPL"] = Action(8, "REPL:4 HNAM:4 VCLR:4 BIPL@"),
        ["SCEN ANAM BNAM"] = Action(9, "BNAM@ VCLR:4"),
        ["SCEN ANAM BNAM VCLR"] = Action(9, "BNAM:4 VCLR@"),
        ["SCEN ANAM BNAM FLMV"] = Action(9, "BNAM:4 VCLR:4 FLMV@"),
        ["SCEN ANAM BNAM FLAV"] = Action(9, "BNAM:4 VCLR:4 FLMV:4 FLAV@"),
        ["SCEN ANAM BNAM ATAC"] = Action(9, "BNAM:4 VCLR:4 FLMV:4 FLAV:4 ATAC@"),
        ["SCEN ANAM TNAM UNAM CNAM"] = Action(2, "SNAM:4 TNAM:4 UNAM:4 LNAM:4 CNAM@"),
    };

    static byte[] Bytes(string word) => word.Length == 4 ? [] : word[4] switch
    {
        '=' => Convert.FromHexString(word[5..]),
        ':' => new byte[int.Parse(word[5..])],
        _ => BitConverter.GetBytes(Target),   // @
    };

    static List<(string Sig, byte[] Data)> Written(string text, byte[]? structure = null) => text.Split(' ').Select(w => (w[..4], w.EndsWith('#') ? structure! : Bytes(w))).ToList();

    // The subrecords that end a group, without which Mutagen doesn't read it to its end.
    static readonly HashSet<string> Ends = ["ALED", "BFCE", "PRKF", "PRRF"];

    static IEnumerable<(List<Node> Before, Node Field, List<Node> After)> Fields(List<Node> members, bool group)
    {
        foreach (var (m, i) in members.Select((m, i) => (m, i)))
        {
            List<Node> before = group && i > 0 ? [First(members[0])] : [], after = group && m != members[^1] && Ends.Contains(members[^1].Sig) ? [members[^1]] : [];
            if (m.Members == null) yield return (before, m, after);
            else foreach (var f in Fields(m.Members, true)) yield return ([.. before, .. f.Before], f.Field, [.. f.After, .. after]);
        }
    }

    // The counts in front of a list, for the lists the structures get.
    static readonly Dictionary<string, byte[]> Counting = new() { ["KSIZ"] = [2, 0, 0, 0], ["COCT"] = [1, 0, 0, 0], ["CITC"] = [1, 0, 0, 0] };

    internal static (List<Trial> Trials, List<string> Without) Read()
    {
        var lines = LinkFields.Table.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        var shared = lines.Where(l => l[0] == '+').ToDictionary(l => l[..l.IndexOf(' ')], l => l[(l.IndexOf(' ') + 1)..]);
        var components = lines.Where(l => l.StartsWith("component ")).Select(l => l.Split(' ', 3)).Select(p => (Class: p[1], Members: Parse(p[2], shared))).ToList();
        var trials = new List<Trial>();
        List<string> without = [];
        foreach (var line in lines.Where(l => l[0] != '+' && !l.StartsWith("component ")))
        {
            var type = line[..4];
            if (!line.AsSpan().ContainsAny('@', '#', '+')) { without.Add(type); continue; }
            var seen = new HashSet<string>();
            void Add(string start, (List<Node> Before, Node Field, List<Node> After) f, byte[]? component)
            {
                var name = $"{type} {start}{string.Concat(f.Before.Select(b => b.Sig + " "))}{f.Field.Sig}";
                if (f.Field.Mark == ' ' || !seen.Add(name)) return;
                foreach (var fill in f.Field.Mark == '@' ? [new("", BitConverter.GetBytes(Target), [0])] : LinkStructures.Fill(type, f.Field.Sig, f.Field.Layout))
                {
                    List<(string Sig, byte[] Data)> subs = component == null ? [] : [("BFCB", component)];
                    subs.AddRange(f.Before.Select(b => (b.Sig, Counting.GetValueOrDefault(b.Sig) ?? new byte[b.Size])));
                    var at = subs.Count;
                    subs.Add((f.Field.Sig, fill.Data));
                    subs.AddRange(f.After.Select(b => (b.Sig, new byte[b.Size])));
                    if (component != null) subs.Add(("BFCE", []));
                    if (Among.TryGetValue(name + fill.Kinds, out var all) || Among.TryGetValue(name, out all)) (subs, at) = (Written(all, fill.Data), all.Split(' ').ToList().FindIndex(w => w[^1] is '@' or '#'));
                    else if (Always.TryGetValue(type, out var needed))
                    {
                        // The field itself can be one of those a record must have.
                        var before = Written(needed);
                        var same = component == null && f.Before.Count == 0 ? before.FindIndex(n => n.Sig == f.Field.Sig) : -1;
                        if (same >= 0) (before[same], subs) = (subs[at], []);
                        subs = [.. before, .. subs];
                        at = same >= 0 ? same : at + before.Count;
                    }
                    trials.Add(new Trial(type, name + fill.Kinds, subs, at, fill.Places));
                }
            }
            foreach (var f in Fields(Parse(line[5..], shared), false))
                if (f.Field.Mark != '+') Add("", f, null);
                else foreach (var (name, members) in components)
                        foreach (var c in Fields(members, members.Count > 1)) Add(name + " ", c, Encoding.ASCII.GetBytes(name + "\0"));
        }
        return (trials, without);
    }

    // ---- the donor ----

    static byte[] GroupHeader(byte[] label, int type) => [.. "GRUP"u8, 0, 0, 0, 0, .. label, .. BitConverter.GetBytes(type), 0, 0, 0, 0, 0, 0, 0, 0];

    static RawGroup Group(byte[] label, int type, params IEnumerable<IRawItem> items)
    {
        var g = new RawGroup(GroupHeader(label, type));
        g.Items.AddRange(items);
        return g;
    }

    static RawRecord Record(string type, uint formId, ushort version, IEnumerable<(string, byte[])> subrecords)
    {
        byte[] header = [.. Encoding.ASCII.GetBytes(type), 0, 0, 0, 0, 0, 0, 0, 0, .. BitConverter.GetBytes(formId), 0, 0, 0, 0, .. BitConverter.GetBytes(version), 0, 0];
        return new RawRecord(type, formId, 0, header).WithSubrecords(subrecords);
    }

    static (string, byte[]) EditorId(string id) => ("EDID", Encoding.ASCII.GetBytes(id + "\0"));

    static readonly HashSet<string> Placed = ["ACHR", "REFR", "PARW", "PBAR", "PBEA", "PCON", "PFLA", "PGRE", "PHZD", "PMIS", "NAVM"], OfQuests = ["DIAL", "DLBR", "SCEN", "INFO"];

    static RawGroup Top(string type, ushort version, List<RawRecord> records)
    {
        byte[] Label(uint id) => BitConverter.GetBytes(id);
        RawGroup Cells(params IEnumerable<IRawItem> items) => Group("CELL"u8.ToArray(), 0, Group(Label(0), 2, Group(Label(0), 3, items)));
        (string, byte[]) interior = ("DATA", [1, 0]);
        if (type == "CELL") return Cells(records);
        if (Placed.Contains(type)) return Cells(Record("CELL", Parent, version, [EditorId("Parent"), interior]), Group(Label(Parent), 6, Group(Label(Parent), 9, records)));
        if (!OfQuests.Contains(type)) return Group(Encoding.ASCII.GetBytes(type), 0, records);
        IEnumerable<IRawItem> children = type != "INFO" ? records : [Record("DIAL", Topic, version, [EditorId("Topic")]), Group(Label(Topic), 7, records)];
        return Group("QUST"u8.ToArray(), 0, Record("QUST", Parent, version, [EditorId("Parent")]), Group(Label(Parent), 10, children));
    }

    // ---- the copy ----

    /// <summary>The folder with the masters: A.esm, B.esm with the record that every link goes to, and C.esm, which only the
    /// mode "donor moved" lists.</summary>
    internal static ushort Masters(string dir)
    {
        foreach (var name in new[] { "A.esm", "B.esm", "C.esm" })
        {
            var m = Plugin.New(name, PluginStyle.Full, "test", name);
            m.Keywords.AddNew("Target" + name[0]);
            m.Npcs.Add(new Npc(new FormKey(m.ModKey, 0x1001), StarfieldRelease.Starfield) { EditorID = "Owner" + name[0] });
            using var game = new GameData(dir);
            PluginWriter.Write(m, dir, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(dir))
        {
            foreach (var name in new[] { "A.esm", "B.esm" }) game.Open(name);
            PluginWriter.Write(Plugin.New("Empty.esm", PluginStyle.Full, "test", "donor"), dir, game,
                new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("A.esm"), ModKey.FromFileName("B.esm")] });
        }
        return RawPlugin.Read(Path.Combine(dir, "B.esm")).Records().First().FormVersion;
    }

    /// <summary>A light or medium donor, whose every link goes to a record of its own: how it stores its records and its links,
    /// in the full form (02000900, what a full plugin with its two masters would store) or in its normal one (FE000900 or FD000900).
    /// Listed: the new plugin has the donor as a master.</summary>
    internal sealed record OwnLinks(PluginStyle Style, bool FullLinks, bool FullRecords = false, bool Listed = true)
    {
        const uint Full = 0x02000000;
        uint Normal(uint place) => Style == PluginStyle.Light ? 0xFE000000 | place << 12 : 0xFD000000 | place << 16;
        public uint Records => FullRecords ? Full : Normal(0);
        public uint Links => FullLinks ? Full : Normal(0);
        /// <summary>In the new plugin, which lists one more plugin of the donor's style before it.</summary>
        public uint Expected => Normal(1);
        public string Empty => $"Empty{Style}.esm";
        public string Before => $"{Style}.esm";
    }

    /// <summary>Beside <see cref="Masters"/>: for each of the two styles a master and an empty donor.</summary>
    internal static void OwnMasters(string dir)
    {
        foreach (var style in new[] { PluginStyle.Light, PluginStyle.Medium })
        {
            using var game = new GameData(dir);
            foreach (var name in new[] { "A.esm", "B.esm" }) game.Open(name);
            var m = Plugin.New($"{style}.esm", style, "test", "another plugin of the donor's style");
            m.Keywords.AddNew("Before");
            PluginWriter.Write(m, dir, game, Fixtures.NoGapCheck);
            PluginWriter.Write(Plugin.New($"Empty{style}.esm", style, "test", "donor"), dir, game,
                new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("A.esm"), ModKey.FromFileName("B.esm")] });
        }
    }

    // A field with two links or more, into the donor's first master: 0008B7nn at each place with a zero byte behind it, so that the
    // number from its second byte on reads as 000008B7, and that number, a link of the same record, at the others (at the last one
    // when there is no other). nn is 40 or more: a count or a flag in front of the small ID would read as such a link with it. Null when there is no such pair.
    static Trial? WithSmallId(Trial t)
    {
        var data = (byte[])t.Subrecords[t.Link].Data.Clone();
        var places = t.Places.ToHashSet();
        var big = t.Places.Where(p => p + 4 < data.Length && data[p + 4] == 0 && !places.Contains(p + 4)).ToList();
        if (big.Count == t.Places.Count && big.Count > 0) big.RemoveAt(big.Count - 1);
        if (big.Count == 0) return null;
        foreach (var place in t.Places) BitConverter.GetBytes(big.IndexOf(place) is >= 0 and var n ? 0x0008B740 + (uint)n % 0xC0 : 0x000008B7).CopyTo(data, place);
        return t with { FirstMaster = true, Subrecords = t.Subrecords.Select((s, i) => i == t.Link ? (s.Sig, data) : s).ToList() };
    }

    const uint FirstOwn = 0x900;

    static Trial WithOwnLinks(Trial t, OwnLinks own)
    {
        var data = (byte[])t.Subrecords[t.Link].Data.Clone();
        foreach (var (place, i) in t.Places.Select((p, i) => (p, i))) BitConverter.GetBytes(own.Links | FirstOwn + (uint)i).CopyTo(data, place);
        return t with { Subrecords = t.Subrecords.Select((s, i) => i == t.Link ? (s.Sig, data) : s).ToList() };
    }

    /// <summary>What became of each trial's link: null when it is right, else what is wrong or why the copy stopped. change is what a builder
    /// does with the copies.</summary>
    internal static List<string?> Copy(string masters, ushort version, List<Trial> trials, string mode, OwnLinks? own = null, Action<StarfieldMod, CopyPlan>? change = null)
    {
        try { return CopyAll(masters, version, own == null ? trials : trials.Select(t => WithOwnLinks(t, own)).ToList(), mode, own, change); }
        catch (Exception e)
        {
            if (trials.Count == 1) return [$"stopped: {e.GetType().Name}: {e.Message.Split('\n')[0].TrimEnd('\r')}"];
            var half = trials.Count / 2;
            return [.. Copy(masters, version, trials[..half], mode, own, change), .. Copy(masters, version, trials[half..], mode, own, change)];
        }
    }

    static List<string?> CopyAll(string masters, ushort version, List<Trial> trials, string mode, OwnLinks? own, Action<StarfieldMod, CopyPlan>? change)
    {
        using var temp = new TempDir();
        foreach (var name in new[] { "A.esm", "B.esm", "C.esm" }.Concat(own == null ? [] : [own.Before])) File.Copy(Path.Combine(masters, name), Path.Combine(temp.Path, name));
        var type = trials[0].Type;
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        var donor = RawPlugin.Read(Path.Combine(masters, own?.Empty ?? "Empty.esm"));
        donor.Groups.Add(Top(type, version, trials.Select((t, i) => Record(type, FirstRecord + (uint)i, version, [EditorId("Record" + i), .. t.Subrecords])).ToList()));
        var donorAsMaster = mode.StartsWith("donor ") || own != null;
        var ownType = type == "KYWD" ? "AACT" : "KYWD";
        if (own != null) donor.Groups.Add(Top(ownType, version, Enumerable.Range(0, Math.Max(1, trials.Max(t => t.Places.Count))).Select(i => Record(ownType, own.Records | FirstOwn + (uint)i, version, [EditorId("Own" + i)])).ToList()));
        else if (donorAsMaster) donor.Groups.Add(Top("KYWD", version, [Record("KYWD", DonorsOwn, version, [EditorId("DonorsOwn")])]));
        donor.Write(donorPath);

        ModKey am = ModKey.FromFileName("A.esm"), bm = ModKey.FromFileName("B.esm"), cm = ModKey.FromFileName("C.esm"), dm = ModKey.FromFileName("Donor.esm");
        FormKey Key(uint stored) => new(bm, stored & 0xFFFFFF);
        List<CopyRecord> list = [];
        FormKey? parent = null;
        if (Placed.Contains(type) || OfQuests.Contains(type))
        {
            parent = Key(Parent);
            list.Add(new CopyRecord(Key(Parent), Placed.Contains(type) ? "CELL" : "QUST", "Parent", IsParent: true));
            if (type == "INFO") { list.Add(new CopyRecord(Key(Topic), "DIAL", "Topic", parent, IsParent: true)); parent = Key(Topic); }
        }
        list.AddRange(trials.Select((_, i) => new CopyRecord(Key(FirstRecord + (uint)i), type, "Record" + i, type == "NAVM" ? null : parent)));

        using var game = new GameData(temp.Path);
        game.Open("A.esm");
        game.Open("B.esm");
        if (donorAsMaster) { game.Open("C.esm"); if (own != null) game.Open(own.Before); game.Open("Donor.esm"); }
        ModKey[]? ownOrder = own == null ? null : [am, bm, cm, ModKey.FromFileName(own.Before), .. own.Listed ? [dm] : Array.Empty<ModKey>()];
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        if (mode == "new") RecordCopy.AsNew(mod, game, donorPath, list.Select(r => (r, "New" + r.EditorId)).ToList(), ownOrder);
        else
        {
            var plan = RecordCopy.Override(mod, game, donorPath, list, ownOrder ?? (donorAsMaster ? [am, bm, dm] : null));
            if (mode is "changed" or "undeclared")
                foreach (var record in mod.EnumerateMajorRecords().Where(r => r.EditorID!.StartsWith("Record")).ToList())
                {
                    record.EditorID = "Changed" + record.EditorID;
                    if (mode == "changed") plan.Declare(record.FormKey, "EDID");
                }
            change?.Invoke(mod, plan);
            if (mode.StartsWith("declared"))
                for (var i = 0; i < trials.Count; i++) plan.Declare(Key(FirstRecord + (uint)i), trials[i].Subrecords[trials[i].Link].Sig);
        }
        var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = ownOrder ?? mode switch
        {
            "same order" or "declared same order" => [am, bm],
            "donor in its place" => [am, bm, dm],
            "donor moved" => [am, bm, cm, dm],
            _ => [bm, am],
        } });

        var copies = RawPlugin.Read(path).Records().Where(r => r.Type == type).Select(r => r.Subrecords()).ToDictionary(s => Encoding.ASCII.GetString(s[0].Data).TrimEnd('\0'));
        return trials.Select((t, i) =>
        {
            var copy = copies[mode switch { "new" => "New", "changed" => "Changed", _ => "" } + "Record" + i];
            if (!copy.Skip(1).Select(s => s.Sig).SequenceEqual(t.Subrecords.Select(s => s.Sig))) return $"other subrecords: {string.Join(" ", copy.Select(s => s.Sig))}";
            if (t.Expected is { } whole)
                return copy.Skip(1).Zip(whole).Where(s => !s.First.Data.AsSpan().SequenceEqual(s.Second.Data)).Select(s => $"wrong: {s.First.Sig} is {Convert.ToHexString(s.First.Data)}, not {Convert.ToHexString(s.Second.Data)}").FirstOrDefault();
            var (from, to) = (t.Subrecords[t.Link].Data, copy[1 + t.Link].Data);
            var expected = (byte[])from.Clone();
            if (own != null) foreach (var (place, n) in t.Places.Select((p, n) => (p, n))) BitConverter.GetBytes(own.Expected | FirstOwn + (uint)n).CopyTo(expected, place);
            else if (!mode.EndsWith("same order") && !donorAsMaster) foreach (var place in t.Places) expected[place + 3] = (byte)(t.FirstMaster ? 1 : 0);
            if (to.AsSpan().SequenceEqual(expected)) return null;
            if (to.Length != from.Length) return $"wrong: {to.Length} bytes for {from.Length}";
            return $"wrong at {string.Join(", ", Enumerable.Range(0, to.Length).Where(i => to[i] != expected[i]).Select(i => t.Places.Contains(i - 3) ? $"{i - 3}" : $"{i} (no link)").Take(12))}";
        }).ToList();
    }
}
