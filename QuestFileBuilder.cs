// Makes the records of a quest file with the quest helpers. This is
// also the second pass of the checks: every EditorID of the game is looked up here, and what a helper refuses is reported with
// the line of its entry. The scripts come from QuestFileScripts.cs, and the terminals' from Terminals.Fragments.
using System.Globalization;
using System.Text.RegularExpressions;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

internal sealed partial class QuestFileBuilder
{
    const string LockName = "ids.lock.json";

    internal static string LockPath(QuestFile quest) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(quest.FilePath))!, LockName);

    readonly QuestFileModel file;
    readonly GameData game;
    readonly StarfieldMod mod;
    readonly List<QuestFileProblem> problems = [];
    /// <summary>The aliases an entry's id stands for: one, or one per character of a group.</summary>
    readonly Dictionary<string, List<AQuestAlias>> aliasesOf = [];
    /// <summary>Every alias by its own name (Thief01, HideoutMarker).</summary>
    readonly Dictionary<string, AQuestAlias> aliases = [];
    /// <summary>The record an entry's id stands for.</summary>
    readonly Dictionary<string, FormKey> records = [];
    /// <summary>The Papyrus sources the quest needs.</summary>
    readonly List<QuestFileSource> sources = [];

    QuestFileBuilder(QuestFileModel file, GameData game)
    {
        (this.file, this.game) = (file, game);
        mod = Plugin.New(file.Plugin, file.Style, file.Author, file.Description);
    }

    /// <summary>Makes everything in memory. With write the records get their locked FormIDs and the ID lock beside the quest file
    /// is written; without it nothing is. forgetRemoved = the FormIDs of entries that were deleted from the quest file are retired;
    /// otherwise they are a mistake.</summary>
    internal static QuestFileBuild Build(QuestFile quest, GameData game, bool write, bool forgetRemoved) =>
        QuestFile.Reading("use another record in the quest file", () => Make(quest, game, write, forgetRemoved));

    static QuestFileBuild Make(QuestFile quest, GameData game, bool write, bool forgetRemoved)
    {
        if (quest.Model == null) return new(null, [], quest.Problems);
        var builder = new QuestFileBuilder(quest.Model, game);
        if (builder.OpenMasters()) builder.MakeAll();
        if (builder.problems.Count == 0)
        {
            var lockPath = LockPath(quest);
            var gone = IdLock.Removed(builder.mod, lockPath);
            if (gone.Count > 0 && !forgetRemoved) builder.Add(1, "", "removed", LockName, string.Join(", ", gone));
            else if (write)
            {
                IdLock.ApplyAndRetire(builder.mod, lockPath, gone);
                builder.LinkTerminals();   // a fragment script's name holds the menu's FormID, which is final only now
            }
        }
        return new(builder.problems.Count == 0 ? builder.mod : null, builder.sources, quest.Problems.Concat(builder.problems).OrderBy(p => p.Line).ToList());
    }

    // ---- problems and look-ups ----

    void Add(int line, string at, string text, params object[] parts) => problems.Add(QuestFileReader.Problem(line, at, text, parts));

    static string Named(string title, string id) => $"{title} {QuestFileReader.Quote(id)}";
    static string Field(string at, string field) => $"{at}, {QuestFileReader.Quote(field)}";

    bool OpenMasters()
    {
        foreach (var master in file.Masters)
            try { game.Open(master.File); }
            catch (Exception e) when (e is FileNotFoundException or InvalidDataException)
            {
                Add(master.Line, QuestFileReader.Quote("masters"), "master", e.Message);
            }
        return problems.Count == 0;
    }

    /// <summary>The game's record with that EditorID; null, and a problem, when there is none or it is another kind.</summary>
    T? Find<T>(int line, string at, string editorId, string needs) where T : class, IStarfieldMajorRecordGetter
    {
        if (game.EditorIds.TryGetValue(editorId, out var record))
        {
            if (record is T right) return right;
            Add(line, at, "gameKind", editorId, record.Registration.Name, needs);
            return null;
        }
        var searched = string.Join(", ", game.LoadOrder.Select(m => m.ModKey.FileName)) + game.UnreadNote;
        if (QuestFileReader.Closest(editorId, game.EditorIds.Where(e => e.Value is T).Select(e => e.Key)) is { } near)
            Add(line, at, "gameNear", editorId, searched, near);
        else Add(line, at, "gameMissing", editorId, searched);
        return null;
    }

    List<T> FindAll<T>(int line, string at, IEnumerable<string> editorIds, string needs) where T : class, IStarfieldMajorRecordGetter =>
        editorIds.Select(id => Find<T>(line, at, id, needs)).OfType<T>().ToList();

    /// <summary>Makes one entry; what a helper refuses becomes a problem of that entry.</summary>
    void Try(int line, string at, Action make)
    {
        try { make(); }
        catch (ArgumentException e) { Add(line, at, "refused", ParameterPattern().Replace(e.Message, "").TrimEnd('.')); }
    }

    [GeneratedRegex(@" \(Parameter '\w+'\)")]
    private static partial Regex ParameterPattern();

    // ---- the records ----

    void MakeAll()
    {
        var quest = Quests.Basic(mod, file.Prefix + file.QuestId, file.QuestName, startGameEnabled: file.StartsWithGame);
        // Quests.Basic leaves this one out. All 223 quests of Starfield.esm that start with the game have both.
        if (file.StartsWithGame) quest.Data!.Flags |= Quest.Flag.StartsEnabled;
        records[file.QuestId] = quest.FormKey;
        if (file.QuestType != null && Find<IKeywordGetter>(file.QuestLine, Field(QuestFileReader.Quote("quest"), "type"), file.QuestType, "a keyword") is { } type)
            quest.QuestType.SetTo(type.FormKey);

        if (Find<INpcGetter>(file.QuestLine, QuestFileReader.Quote("quest"), QuestFileRules.Player, "a character") is not { } player) return;
        var playerAlias = Quests.UniqueAlias(quest, QuestFileRules.Player, player.ToLink());
        AddAliases(QuestFileRules.Player, playerAlias);
        foreach (var character in file.Characters.OrderBy(c => c.Template != null)) MakeCharacter(quest, character, playerAlias);
        foreach (var item in file.Items) MakeItem(quest, item);
        foreach (var terminal in file.Terminals) MakeTerminal(terminal);
        foreach (var place in file.Places) MakePlace(quest, place);
        foreach (var stage in file.Stages) CheckWhen(stage);
        foreach (var script in file.Scripts)
            foreach (var property in script.Properties.Where(p => p.Kind == "record")) RecordOf(script, property);
        if (problems.Count > 0) return;   // the rest needs the aliases, and one mistake shouldn't be reported twice

        StoreTexts();
        foreach (var m in file.Messages) records[m.Id] = Messages.Hud(mod, file.Prefix + m.Id, m.Text, m.Seconds).FormKey;
        foreach (var s in file.Stages) Quests.Stage(mod, quest, s.Stage, s.Log, end: s.End);
        foreach (var o in file.Objectives) Quests.Objective(mod, quest, o.Objective, o.Text, o.Targets.SelectMany(TargetsOf));
        foreach (var conversation in file.Conversations) MakeConversation(quest, conversation);
        foreach (var scene in file.Scenes) MakeScene(quest, scene);
        if (file.DebugGroup != null)
        {
            var debug = GameplayOptions.Debug(mod, file.Prefix + QuestFileRules.DebugOption, $"{file.DebugGroup}'s log lines on screen");
            records[QuestFileRules.DebugOption] = debug.FormKey;
            GameplayOptions.Group(mod, file.Prefix + QuestFileRules.OptionGroup, file.DebugGroup, [debug]);
        }
        if (problems.Count > 0) return;
        foreach (var script in file.Scripts) Attach(quest, script);
        foreach (var (attach, source) in QuestFileScripts.Make(file))
        {
            foreach (var script in attach) Attach(quest, script);
            sources.Add(new(QuestFileScripts.SourcePath(attach[0].Name), source));
        }
    }

    /// <summary>The game fills a text's &lt;Alias=Name&gt; only from an alias with the Stores Text flag: the player's needs none, and
    /// Quests.FindLocationAlias sets it.</summary>
    void StoreTexts()
    {
        IEnumerable<string?> texts = [file.QuestName, .. file.Stages.Select(s => s.Log), .. file.Objectives.Select(o => o.Text),
            .. file.Conversations.SelectMany(c => c.Choices.SelectMany(x => new[] { x.Player, x.Reply }).Concat(c.Opening).Append(c.TalkMenu)),
            .. file.Scenes.SelectMany(s => s.Lines.Select(l => l.Text))];
        foreach (Match tag in texts.SelectMany(t => QuestFileReader.AliasPattern().Matches(t ?? "")))
            if (tag.Groups[1].Value is var name && name != QuestFileRules.Player && aliases[name] is QuestReferenceAlias alias)
                alias.Flags |= AQuestAlias.Flag.StoresText;
    }

    /// <summary>The scripts of the terminal entries that set a stage. The ID lock replaces the records it moves, so the
    /// terminals and the quest are looked up again. A terminal can outlast the quest, and SetStage starts a quest that is stopped.</summary>
    void LinkTerminals()
    {
        var quest = mod.Quests.Single();
        foreach (var terminal in file.Terminals.Where(t => t.Entries.Any(e => e.Stage != null)))
        {
            var fragments = Terminals.Fragments(mod, mod.Terminals.Single(t => t.EditorID == file.Prefix + terminal.Id), quest);
            foreach (var (entry, number) in terminal.Entries.Select((e, i) => (e, (ushort)(i + 1))))
                if (entry.Stage is { } stage)
                {
                    var picked = string.Create(CultureInfo.InvariantCulture, $"{QuestFileScripts.LogMark(file)} terminal {terminal.Id}: entry {number} picked");
                    fragments.Line(number, "If OwnerQuest.IsRunning()")
                        .Line(number, string.Create(CultureInfo.InvariantCulture, $"Debug.Trace(\"{picked}, setting stage {stage}\")"))
                        .SetStage(number, stage)
                        .Line(number, "Else")
                        .Line(number, $"Debug.Trace(\"{picked}, but the quest isn't running\")")
                        .Line(number, "EndIf");
                }
            fragments.Apply();
            sources.Add(new(fragments.SourcePath, fragments.Source()));
        }
    }

    void AddAliases(string id, params IEnumerable<AQuestAlias> made)
    {
        aliasesOf[id] = made.ToList();
        foreach (var alias in aliasesOf[id]) aliases[NameOf(alias)] = alias;
    }

    static string NameOf(AQuestAlias alias) => alias is QuestLocationAlias place ? place.Name! : ((QuestReferenceAlias)alias).Name!;

    /// <summary>The alias of one character (never a group: the reader refuses those).</summary>
    QuestReferenceAlias OneOf(string character) => (QuestReferenceAlias)aliasesOf[character][0];

    // Every alias but the player's is optional, as in a quest that was played: a character who died before, or a planet without a
    // fitting place, must not keep the quest from starting.
    void MakeCharacter(Quest quest, QuestFileCharacter character, QuestReferenceAlias playerAlias)
    {
        var at = Named("character", character.Id);
        if (character.GameCharacter is { } name)
        {
            if (Find<INpcGetter>(character.Line, Field(at, "gameCharacter"), name, "a character") is not { } npc) return;
            if (!npc.Flags.HasFlag(Npc.Flag.Unique)) { Add(character.Line, Field(at, "gameCharacter"), "notUnique", name); return; }
            records[character.Id] = npc.FormKey;
            var alias = Quests.UniqueAlias(quest, character.Id, npc.ToLink(), optional: true);
            if (file.Stages.FirstOrDefault(s => s.When is { Kind: "killed" } when && when.Name == character.Id) is { } death)
            {
                if (npc.Flags.HasFlag(Npc.Flag.Essential))
                    Add(death.When!.Line, Field(string.Create(CultureInfo.InvariantCulture, $"stage {death.Stage}"), "killed"), "cantDie", name);
                // The character may be dead before the quest starts: without this flag the alias would stay empty.
                alias.Flags |= AQuestAlias.Flag.AllowDead;
            }
            AddAliases(character.Id, alias);
        }
        else if (Find<INpcGetter>(character.Line, Field(at, "template"), character.Template!, "a character") is { } template)
            Try(character.Line, at, () =>
            {
                var npc = Characters.Npc(mod, file.Prefix + character.Id, template, character.Name!);
                records[character.Id] = npc.FormKey;
                AddAliases(character.Id, Quests.SpawnedAliases(quest, character.Id, npc.ToLink(), playerAlias, character.Count, optional: true));
            });
    }

    void MakeItem(Quest quest, QuestFileItem item)
    {
        var at = Named("item", item.Id);
        if (Find<IBookGetter>(item.Line, Field(at, "shape"), item.Shape, "a note, slate or book") is not { } shape) return;
        Try(item.Line, at, () =>
        {
            var name = file.Prefix + item.Id;
            var book = item.IsSlate
                ? Items.Slate(mod, name, shape, item.Name, item.Text, item.HeaderLeft, item.HeaderRight)
                : Items.Note(mod, name, shape, item.Name, item.Text);
            records[item.Id] = book.FormKey;
            if (item.CarriedBy == null) AddAliases(item.Id, Quests.EmptyAlias(quest, item.Id, item.QuestItem));
            // One item, so one of a group has it: the first. When making that character failed, it has its own problem.
            else if (aliasesOf.ContainsKey(item.CarriedBy))
                AddAliases(item.Id, Quests.CreatedAlias(quest, item.Id, book.ToLink(), OneOf(item.CarriedBy), inside: true, optional: true, questItem: item.QuestItem));
        });
    }

    void MakeTerminal(QuestFileTerminal terminal)
    {
        var at = Named("terminal", terminal.Id);
        if (Find<ITerminalGetter>(terminal.Line, Field(at, "shape"), terminal.Shape, "a terminal") is not { } shape) return;
        Try(terminal.Line, at, () => records[terminal.Id] =
            Terminals.Terminal(mod, file.Prefix + terminal.Id, shape, terminal.Name, terminal.Entries.Select(e => new TerminalEntry(e.Title, e.Text))).FormKey);
    }

    void MakePlace(Quest quest, QuestFilePlace place)
    {
        var at = Named("place", place.Id);
        var before = problems.Count;
        var keywords = FindAll<IKeywordGetter>(place.Line, Field(at, "keywords"), place.Keywords, "a keyword");
        var types = FindAll<ILocationReferenceTypeGetter>(place.Line, Field(at, "markerTypes"), place.MarkerTypes, "a location reference type");
        var marker = place.Marker == null ? null : Find<ILocationReferenceTypeGetter>(place.Line, Field(at, "marker"), place.Marker, "a location reference type");
        if (problems.Count > before) return;
        // The search asks for the marker too: a place without it would leave the marker's alias empty.
        if (marker != null && types.All(t => t.FormKey != marker.FormKey)) types.Add(marker);
        Try(place.Line, at, () =>
        {
            var found = Quests.FindLocationAlias(quest, place.Id, keywords.Select(k => k.ToLink()), types.Select(t => t.ToLink()), optional: true);
            AddAliases(place.Id, marker == null ? [found] : [found, Quests.MarkerAlias(quest, place.Id + "Marker", found, marker.ToLink(), optional: true)]);
        });
    }

    void CheckWhen(QuestFileStage stage)
    {
        if (stage.When is not { } when) return;
        var at = Field(string.Create(CultureInfo.InvariantCulture, $"stage {stage.Stage}"), when.Kind);
        if (when.Kind == "arrives") Find<ILocationGetter>(when.Line, at, when.Name, "a location");
        else if (when.Kind == "has" && file.Items.All(i => i.Id != when.Name)
            // Mutagen counts leveled lists as items, but the player only ever holds what a list gives.
            && Find<IItemGetter>(when.Line, at, when.Name, "an item") is ILeveledItemGetter list)
            Add(when.Line, at, "gameKind", when.Name, list.Registration.Name, "an item");
    }

    /// <summary>What an objective points at: every character of a group, an item, or a place's marker.</summary>
    IEnumerable<AQuestAlias> TargetsOf(string id) =>
        file.Places.Any(p => p.Id == id) ? [aliases[id + "Marker"]] : aliasesOf[id];

    void MakeConversation(Quest quest, QuestFileConversation c) => Try(c.Line, Named("conversation", c.Id), () =>
    {
        var link = quest.ToLink();
        var when = c.Done.Select(s => Conditions.StageDone(link, s)).Concat(c.NotDone.Select(s => Conditions.StageNotDone(link, s)));
        records[c.Id] = Quests.Conversation(mod, quest, file.Prefix + c.Id, OneOf(c.Speaker), c.Opening,
            c.Choices.Select(x => new Choice(x.Player, x.Reply, x.Stage, Goodbye: x.Goodbye, Id: x.Id)), talkMenu: new TalkMenu(c.TalkMenu, when)).FormKey;
    });

    void MakeScene(Quest quest, QuestFileScene s) => Try(s.Line, Named("scene", s.Id), () =>
        records[s.Id] = Quests.Scene(mod, quest, file.Prefix + s.Id, OneOf(s.First), OneOf(s.Second),
            s.Lines.Select(l => new SceneLine(l.By == s.First ? 0 : 1, l.Text)), s.Stage, s.StartsWithQuest).FormKey);

    // ---- scripts: the modder's own, and the ones of QuestFileScripts ----

    /// <summary>The record a property names: an entry of the file, else a record of the game (null, and a problem, when there is
    /// none). Before the entries are made this only checks.</summary>
    FormKey? RecordOf(QuestFileScript script, QuestFileProperty property)
    {
        if (records.TryGetValue(property.Value, out var own)) return own;
        if (file.IsOwnRecord(property.Value)) return FormKey.Null;   // not made yet, or it has its own problem
        return game.KeyOf(property.Value) ?? Find<IStarfieldMajorRecordGetter>(property.Line, $"{Named("script", script.Name)}, {Named("property", property.Name)}", property.Value, "a record")?.FormKey;
    }

    void Attach(Quest quest, QuestFileScript script)
    {
        ScriptObjectProperty Pointer(FormKey to, short alias = -1)
        {
            var pointer = new ScriptObjectProperty { Alias = alias };
            pointer.Object.SetTo(to);
            return pointer;
        }

        ScriptEntry Entry()
        {
            var entry = new ScriptEntry { Name = script.Name, Flags = ScriptEntry.Flag.Local };
            foreach (var p in script.Properties)
            {
                ScriptProperty made = p.Kind switch
                {
                    "record" => Pointer(RecordOf(script, p)!.Value),
                    "alias" => Pointer(quest.FormKey, checked((short)Quests.AliasId(aliases[p.Value]))),
                    "int" => new ScriptIntProperty { Data = (int)double.Parse(p.Value, CultureInfo.InvariantCulture) },
                    "float" => new ScriptFloatProperty { Data = float.Parse(p.Value, CultureInfo.InvariantCulture) },
                    "bool" => new ScriptBoolProperty { Data = p.Value == "true" },
                    _ => new ScriptStringProperty { Data = p.Value },
                };
                made.Name = p.Name;
                entry.Properties.Add(made);
            }
            return entry;
        }

        if (script.On == "quest") (quest.VirtualMachineAdapter ??= new QuestAdapter { Version = 6, ObjectFormat = 2 }).Scripts.Add(Entry());
        // Of a place, only the location has it: its marker's alias is another type, which the script could not extend too.
        else foreach (var alias in aliasesOf[script.On] is [QuestLocationAlias place, ..] ? [place] : aliasesOf[script.On]) Quests.AliasScript(quest, alias, script.Name, Entry().Properties);
    }
}

public static partial class Quests
{
    /// <summary>A reference alias that starts empty and that a script fills with ForceRefTo, as a note was played.</summary>
    internal static QuestReferenceAlias EmptyAlias(Quest quest, string name, bool questItem) =>
        Add(quest, RefAlias(quest, name, questItem ? AQuestAlias.Flag.QuestObject : 0, optional: true));
}
