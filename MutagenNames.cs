// Mutagen's own names for a record layout: a getter's members and enum values as text, so a builder that copies a
// vanilla layout or checks one needs no one-off probe and no names guessed from a dump.
using System.Globalization;
using System.Reflection;
using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public static class MutagenNames
{
    /// <summary>The deepest level <see cref="Describe(Type, int)"/> opens.</summary>
    public const int MaxDepth = 10;

    const string StarfieldNamespace = "Mutagen.Bethesda.Starfield";

    // An enum member with more values than this (Condition.Function has hundreds) names them by reference only.
    const int LongEnum = 40;

    // Inherited interfaces whose members a builder reads; Mutagen's binary and link plumbing is left out.
    static readonly string[] BaseNamespaces = [StarfieldNamespace, "Mutagen.Bethesda.Plugins.Records", "Mutagen.Bethesda.Plugins.Aspects"];

    /// <summary>Mutagen's member names for <typeparamref name="T"/> (for example <c>ISceneGetter</c>), as text.
    /// See <see cref="Describe(Type, int)"/>.</summary>
    public static string Describe<T>(int depth = 3) => Describe(typeof(T), depth);

    /// <summary>Mutagen's member names for a Starfield type named as Mutagen spells it, with or without its namespace: <c>Scene</c> (read as its getter,
    /// <c>ISceneGetter</c>), <c>ISceneGetter</c>, or a nested enum such as <c>Scene.Flag</c>. See
    /// <see cref="Describe(Type, int)"/>.</summary>
    /// <exception cref="ArgumentException">No Starfield type has that name, or a bare nested name (such as
    /// <c>Flag</c>) belongs to several types. The message names up to five near names.</exception>
    public static string Describe(string typeName, int depth = 3)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        CheckDepth(depth);
        return Describe(Find(typeName), depth);
    }

    /// <summary>Mutagen's member names for a type, as text: one line per public property in declaration order, with its
    /// C#-style type (<c>Phases: IReadOnlyList&lt;IScenePhaseGetter&gt;</c>), then one <c>from &lt;interface&gt;:</c> line per
    /// inherited Mutagen interface that adds names. An enum property lists its values below it (hex for flags). A getter
    /// with kinds (such as <c>IASceneActionGetter</c>) lists them on a <c>kinds:</c> line, the types
    /// <c>OfType&lt;...&gt;()</c> can find. An enum type lists its values.</summary>
    /// <param name="type">The type, usually a Starfield getter interface or enum (a record class such as <c>Scene</c> is read as its getter).</param>
    /// <param name="depth">How many levels to open, 1 to <see cref="MaxDepth"/>: 1 is the type's own members, and each
    /// extra level opens the members of a Starfield subrecord type (list items and nullable values unwrapped). Form links
    /// and records are never opened: describe the linked type on its own.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is below 1 or above <see cref="MaxDepth"/>.</exception>
    public static string Describe(Type type, int depth = 3)
    {
        ArgumentNullException.ThrowIfNull(type);
        CheckDepth(depth);
        type = Getter(type);
        var sb = new StringBuilder();
        var seenEnums = new HashSet<Type>();
        if (type.IsEnum)
        {
            sb.Append(TypeName(type)).Append('\n');
            AppendEnum(sb, type, "  ", seenEnums, int.MaxValue);
            return sb.ToString();
        }
        sb.Append(TypeName(type)).Append('\n');
        AppendMembers(sb, type, depth, "  ", new HashSet<Type> { type }, seenEnums, new NullabilityInfoContext());
        return sb.ToString();
    }

    static void CheckDepth(int depth)
    {
        if (depth < 1 || depth > MaxDepth)
            throw new ArgumentOutOfRangeException(nameof(depth), depth, $"depth must be 1 to {MaxDepth} (1 lists only the type's own members).");
    }

    static void AppendMembers(StringBuilder sb, Type type, int depth, string indent, HashSet<Type> path,
        HashSet<Type> seenEnums, NullabilityInfoContext nullability)
    {
        var shown = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in OwnProperties(type))
        {
            shown.Add(prop.Name);
            sb.Append(indent).Append(prop.Name).Append(": ").Append(PropertyTypeName(prop, nullability)).Append('\n');
            var inner = Inner(prop.PropertyType);
            if (inner.IsEnum)
                AppendEnum(sb, inner, indent + "  ", seenEnums, LongEnum);
            else if (depth > 1 && Openable(inner) && path.Add(inner))
            {
                AppendMembers(sb, inner, depth - 1, indent + "  ", path, seenEnums, nullability);
                path.Remove(inner);
            }
        }

        // Inherited Mutagen interfaces, most specific first; each line names only what no earlier line showed.
        var bases = type.GetInterfaces()
            .Where(i => BaseNamespaces.Contains(i.Namespace))
            .OrderByDescending(i => i.GetInterfaces().Length).ThenBy(i => TypeName(i), StringComparer.Ordinal);
        foreach (var b in bases)
        {
            var names = OwnProperties(b).Select(p => p.Name).Where(shown.Add).ToList();
            if (names.Count > 0)
                sb.Append(indent).Append("from ").Append(TypeName(b)).Append(": ").Append(string.Join(", ", names)).Append('\n');
        }

        var kinds = Kinds(type);
        if (kinds.Count > LongEnum)
            sb.Append(indent).Append($"kinds: {kinds.Count} types, such as ").Append(string.Join(", ", kinds.Take(5))).Append('\n');
        else if (kinds.Count > 0)
            sb.Append(indent).Append("kinds: ").Append(string.Join(", ", kinds)).Append('\n');
    }

    // Public instance properties declared on the type itself, in declaration order, without Loqui's registration.
    static IEnumerable<PropertyInfo> OwnProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(p => p.Name != "StaticRegistration" && p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.MetadataToken);

    static void AppendEnum(StringBuilder sb, Type e, string indent, HashSet<Type> seenEnums, int most)
    {
        // A long enum is never listed here, so every sighting names it by reference.
        var count = Enum.GetNames(e).Length;
        if (count > most)
        {
            sb.Append(indent).Append($"({count} values: Describe(\"{TypeName(e)}\") lists them)\n");
            return;
        }
        if (!seenEnums.Add(e))
        {
            sb.Append(indent).Append("(values above)\n");
            return;
        }
        var flags = e.IsDefined(typeof(FlagsAttribute), false);
        var under = Enum.GetUnderlyingType(e);
        foreach (var name in Enum.GetNames(e))
        {
            var raw = (IFormattable)Convert.ChangeType(Enum.Parse(e, name), under, CultureInfo.InvariantCulture);
            var value = flags ? "0x" + raw.ToString("X", CultureInfo.InvariantCulture) : raw.ToString(null, CultureInfo.InvariantCulture);
            sb.Append(indent).Append("= ").Append(name).Append(' ').Append(value).Append('\n');
        }
    }

    // A Starfield subrecord getter: opened as a nested level. Records and form links are not.
    static bool Openable(Type t) =>
        t.IsInterface && t.Namespace?.StartsWith(StarfieldNamespace, StringComparison.Ordinal) == true
        && !typeof(IMajorRecordGetter).IsAssignableFrom(t) && !typeof(IFormLinkIdentifier).IsAssignableFrom(t);

    // The item type of a list or the value of a nullable: what a member holds one of.
    static Type Inner(Type t)
    {
        for (var guard = 0; guard < 8; guard++)
        {
            if (Nullable.GetUnderlyingType(t) is { } u) { t = u; continue; }
            if (t.IsArray) { t = t.GetElementType()!; continue; }
            if (t != typeof(string) && EnumerableItem(t) is { } item) { t = item; continue; }
            break;
        }
        return t;
    }

    static Type? EnumerableItem(Type t)
    {
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>)) return t.GetGenericArguments()[0];
        var found = t.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>)).ToList();
        return found.Count == 1 ? found[0].GetGenericArguments()[0] : null;
    }

    // Getter interfaces in the same assembly that extend this one: what a list of it can hold.
    static List<string> Kinds(Type type)
    {
        if (!type.IsInterface || !type.Name.EndsWith("Getter", StringComparison.Ordinal)) return [];
        return type.Assembly.GetExportedTypes()
            .Where(t => t.IsInterface && t != type && t.Name.EndsWith("Getter", StringComparison.Ordinal) && type.IsAssignableFrom(t))
            .Select(TypeName).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    static string PropertyTypeName(PropertyInfo prop, NullabilityInfoContext nullability)
    {
        var name = TypeName(prop.PropertyType);
        if (!prop.PropertyType.IsValueType)
        {
            try
            {
                if (nullability.Create(prop).ReadState == NullabilityState.Nullable) name += "?";
            }
            catch (InvalidOperationException) { }   // no nullability data: show the plain name
        }
        return name;
    }

    static readonly Dictionary<Type, string> Aliases = new()
    {
        [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte", [typeof(short)] = "short",
        [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long",
        [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double", [typeof(string)] = "string",
        [typeof(char)] = "char", [typeof(decimal)] = "decimal", [typeof(object)] = "object",
    };

    // A type's name as C# writes it: Scene.Flag?, IReadOnlyList<IScenePhaseGetter>, uint.
    static string TypeName(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } u) return TypeName(u) + "?";
        if (type.IsArray) return TypeName(type.GetElementType()!) + "[]";
        if (Aliases.TryGetValue(type, out var alias)) return alias;
        var name = type.Name;
        var tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];
        if (type.IsNested && !type.IsGenericParameter && type.DeclaringType is { } owner) name = TypeName(owner) + "." + name;
        if (type.IsGenericType && !type.IsGenericTypeDefinition)
            name += "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
        return name;
    }

    // Starfield types by the name Mutagen spells (nested types as Owner.Name), generic types left out.
    static readonly Lazy<Dictionary<string, Type>> Named = new(() =>
        typeof(StarfieldMod).Assembly.GetExportedTypes()
            .Where(t => !t.IsGenericType && t.Namespace?.StartsWith(StarfieldNamespace, StringComparison.Ordinal) == true)
            .GroupBy(TypeName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));

    static Type Find(string typeName)
    {
        var want = typeName.Trim().Replace('+', '.');
        if (want.StartsWith(StarfieldNamespace + ".", StringComparison.OrdinalIgnoreCase))   // a full name, as an IDE shows it
            want = want[(StarfieldNamespace.Length + 1)..];
        if (want.Length == 0)
            throw new ArgumentException("the type name is blank: give a Starfield type such as Scene, ISceneGetter or Scene.Flag", nameof(typeName));
        var named = Named.Value;
        if (!named.TryGetValue(want, out var type))
        {
            var folded = named.Where(kv => kv.Key.Equals(want, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Value).ToList();
            if (folded.Count == 1) type = folded[0];
        }
        if (type == null && !want.Contains('.'))
        {
            var nested = named.Where(kv => kv.Value.IsNested && kv.Value.Name.Equals(want, StringComparison.OrdinalIgnoreCase))
                .Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (nested.Count == 1) type = named[nested[0]];
            else if (nested.Count > 1)
                throw new ArgumentException($"{nested.Count} Starfield types have a nested type named \"{GameData.Printable(want)}\": " +
                    $"write it with its owner, such as {string.Join(", ", nested.Take(5))}", nameof(typeName));
        }
        if (type == null)
        {
            var near = named.Keys.Where(k => k.Contains(want, StringComparison.OrdinalIgnoreCase))
                .OrderBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal).Take(5).ToList();
            throw new ArgumentException($"no Starfield type in Mutagen is named \"{GameData.Printable(want)}\"" +
                (near.Count > 0 ? $"; near names: {string.Join(", ", near)}" : ""), nameof(typeName));
        }
        return Getter(type);
    }

    // A record or subrecord class means the getter a builder reads (Scene -> ISceneGetter), by name or by Type.
    static Type Getter(Type type) =>
        type.IsClass && Named.Value.TryGetValue("I" + TypeName(type) + "Getter", out var getter) && getter.IsInterface ? getter : type;
}
