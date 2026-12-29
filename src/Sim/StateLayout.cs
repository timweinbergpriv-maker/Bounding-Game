using System.Reflection;
using System.Text;

namespace Bounding.Sim;

/// <summary>
/// What a type, a field or a value of an enumeration was called in earlier versions of the game,
/// so that matches saved back then still find it. For a property write [field: FormerName(...)].
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Interface | AttributeTargets.Field, AllowMultiple = true)]
internal sealed class FormerNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>
/// What a field holds in a match that was saved before the field existed. Without a value it is
/// zero, null or an empty list. Not needed where the constructor leaves the field alone as well.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class IfMissingAttribute(object? value = null) : Attribute
{
    public object? Value { get; } = value;

    /// <summary>A method of the same class without parameters that works the value out, once everything else has been read.</summary>
    public string? From { get; init; }
}

internal enum TypeKind : byte
{
    Plain,
    Enum,
    Text,
    Optional,
    Struct,
    Class,
    Array,
    Collection,

    /// <summary>Interfaces and the like: only the object itself tells what it is.</summary>
    Open,
}

/// <summary>A type as it was when the match was saved, and what has become of it.</summary>
internal sealed class SavedType(TypeKind kind, string name, TypeCode code, int[] parts, SavedField[] fields, (string Name, long Value)[] values)
{
    private Dictionary<long, object?>? _translated;

    public TypeKind Kind => kind;

    /// <summary>The name without its type arguments.</summary>
    public string Name => name;

    /// <summary>The number behind a plain value or an enumeration.</summary>
    public TypeCode Code => code;

    /// <summary>The types this one is made of: entries of a list, the value of an optional one.</summary>
    public int[] Parts => parts;
    public SavedField[] Fields => fields;
    public (string Name, long Value)[] Values => values;

    /// <summary>The same type in this version of the game. Null if there is none any more.</summary>
    public Type? Current { get; set; }

    /// <summary>Fields of the current type that the file knows nothing about.</summary>
    public FieldInfo[] Missing { get; set; } = [];

    /// <summary>False when the numbers of an enumeration may mean something else today.</summary>
    public bool MeansTheSame { get; set; } = true;

    /// <summary>The value of the current enumeration that has the name which the number had. Null if that is gone.</summary>
    public object? Translate(object number)
    {
        if (Current is null) return null;
        if (MeansTheSame) return Enum.ToObject(Current, number);
        var value = StateLayout.ToLong(number);
        _translated ??= [];
        if (_translated.TryGetValue(value, out var known)) return known;
        return _translated[value] = Find(Current, value);
    }

    private object? Find(Type current, long value)
    {
        foreach (var (name, number) in values)
            if (number == value) return StateLayout.ValueNamed(current, name);
        if (!current.IsDefined(typeof(FlagsAttribute))) return null;
        // Several at once, each with a name of its own.
        var (sum, rest) = (0L, value);
        foreach (var (name, number) in values)
        {
            if (number == 0 || (value & number) != number || StateLayout.ValueNamed(current, name) is not { } found) continue;
            sum |= StateLayout.ToLong(Convert.ChangeType(found, Enum.GetUnderlyingType(current)));
            rest &= ~number;
        }
        return rest == 0 ? Enum.ToObject(current, sum) : null;
    }
}

/// <summary>A field as it was when the match was saved.</summary>
internal sealed class SavedField(string name, string owner, int type)
{
    public string Name => name;

    /// <summary>The type that declared it, which can be a parent of the one it is listed under.</summary>
    public string Owner => owner;
    public int Type => type;

    /// <summary>Where its value goes today. Null if nowhere.</summary>
    public FieldInfo? Target { get; set; }
}

/// <summary>
/// The types of a saved match, written into the file with it. A later version of the game
/// reads the file by this description and takes over whatever it still knows by its name.
/// </summary>
internal sealed class StateLayout
{
    private readonly StateSchema _schema;
    private readonly SavedType[] _types;
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

    private StateLayout(StateSchema schema, SavedType[] types)
    {
        _schema = schema;
        _types = types;
        for (var i = 0; i < types.Length; i++) _numbers[FullName(types[i])] = i;
        foreach (var type in types) type.Current = Resolve(type, 0);
        foreach (var type in types)
        {
            if (type is { Kind: TypeKind.Enum, Current: { } current }) type.MeansTheSame = type.Values.SequenceEqual(ValuesOf(current)) && CodeOf(current) == type.Code;
            if (type.Kind is TypeKind.Struct or TypeKind.Class) Connect(type);
        }
    }

    public SavedType this[int number] => _types[number];

    /// <summary>The type with that full name. Null if the file does not describe it.</summary>
    public SavedType? Find(string fullName) => _numbers.TryGetValue(fullName, out var number) ? _types[number] : null;

    /// <summary>The layout of this version of the game.</summary>
    public static StateLayout Of(StateSchema schema)
    {
        var types = schema.Types.ToList();
        var numbers = types.Index().ToDictionary(entry => entry.Item, entry => entry.Index);
        return new StateLayout(schema, [.. types.Select(type =>
        {
            var kind = KindOf(type);
            int[] parts = type.IsArray ? [numbers[type.GetElementType()!]] : type.IsGenericType ? [.. type.GetGenericArguments().Select(part => numbers[part])] : [];
            SavedField[] fields = kind is TypeKind.Struct or TypeKind.Class
                ? [.. StateSchema.Fields(type).Select(field => new SavedField(field.Name, StateSchema.DefinitionName(field.DeclaringType!), numbers[field.FieldType]))]
                : [];
            return new SavedType(kind, StateSchema.DefinitionName(type), CodeOf(type), parts, fields, kind == TypeKind.Enum ? ValuesOf(type) : []);
        })]);
    }

    public void Write(BinaryWriter output)
    {
        output.Write7BitEncodedInt(_types.Length);
        foreach (var type in _types)
        {
            output.Write((byte)type.Kind);
            output.Write(type.Name);
            output.Write((byte)type.Code);
            output.Write7BitEncodedInt(type.Parts.Length);
            foreach (var part in type.Parts) output.Write7BitEncodedInt(part);
            output.Write7BitEncodedInt(type.Fields.Length);
            foreach (var field in type.Fields)
            {
                output.Write(field.Name);
                output.Write(field.Owner);
                output.Write7BitEncodedInt(field.Type);
            }
            output.Write7BitEncodedInt(type.Values.Length);
            foreach (var (name, value) in type.Values)
            {
                output.Write(name);
                output.Write(value);
            }
        }
    }

    public static StateLayout Read(BinaryReader input, StateSchema schema)
    {
        var count = Count();
        var types = new SavedType[count];
        for (var i = 0; i < count; i++)
        {
            var kind = (TypeKind)input.ReadByte();
            var name = input.ReadString();
            var code = (TypeCode)input.ReadByte();
            var parts = new int[Count()];
            for (var p = 0; p < parts.Length; p++) parts[p] = Number();
            var fields = new SavedField[Count()];
            for (var f = 0; f < fields.Length; f++) fields[f] = new SavedField(input.ReadString(), input.ReadString(), Number());
            var values = new (string, long)[Count()];
            for (var v = 0; v < values.Length; v++) values[v] = (input.ReadString(), input.ReadInt64());
            types[i] = new SavedType(kind, name, code, parts, fields, values);
        }
        return new StateLayout(schema, types);

        int Count()
        {
            var number = input.Read7BitEncodedInt();
            return number >= 0 && number <= input.BaseStream.Length ? number : throw new InvalidDataException("Unmögliche Länge.");
        }

        int Number()
        {
            var number = input.Read7BitEncodedInt();
            return number >= 0 && number < count ? number : throw new InvalidDataException("Verweis auf einen unbekannten Typ.");
        }
    }

    /// <summary>
    /// Everything that keeps matches with this layout from going on in this version, or that looks like an oversight,
    /// each with what to do about it. The tests hold it against matches from earlier versions.
    /// </summary>
    public List<string> Problems()
    {
        var problems = new List<string>();
        foreach (var type in _types)
        {
            if (type.Current is null)
            {
                if (type.Kind is TypeKind.Struct or TypeKind.Class or TypeKind.Enum && !StateSchema.Removed.Contains(type.Name))
                    problems.Add($"{type.Name} gibt es nicht mehr. Umbenannt: [FormerName(\"{type.Name.Split('.', '+')[^1]}\")] an den neuen Namen schreiben. Gelöscht: in StateSchema.Removed eintragen.");
                continue;
            }
            if (type.Kind == TypeKind.Enum)
            {
                foreach (var (name, _) in type.Values)
                    if (ValueNamed(type.Current, name) is null && !StateSchema.Removed.Contains($"{type.Name}.{name}"))
                        problems.Add($"{type.Name}.{name} gibt es nicht mehr. Umbenannt: [FormerName(\"{name}\")] an den neuen Namen schreiben. Gelöscht: „{type.Name}.{name}“ in StateSchema.Removed eintragen.");
                continue;
            }
            // What the constructor of a match sets up keeps whatever that has put into new fields.
            if (type.Current.IsClass && _schema.IsSetUp(type.Current)) continue;
            var lost = type.Fields.Where(field => field.Target is null).ToList();
            foreach (var field in type.Missing.Concat(type.Fields.Where(field => field.Target is not null && !Fits(field)).Select(field => field.Target!)))
            {
                var place = $"{StateSchema.DefinitionName(type.Current)}.{StateSchema.PlainName(field)}";
                if (StateSchema.WhyNotFilled(field) is { } reason) problems.Add($"{place} fehlt in älteren Spielständen: {reason}");
                else if (!field.IsDefined(typeof(IfMissingAttribute)) && lost.Find(old => _types[old.Type].Current == field.FieldType) is { } old)
                    problems.Add($"{place} ist neu und {StateSchema.PlainName(old.Name)} weg. Umbenannt: [FormerName(\"{StateSchema.PlainName(old.Name)}\")] an das neue Feld schreiben. Etwas anderes: [IfMissing] mit dem Wert für ältere Spielstände.");
            }
        }
        return problems;
    }

    /// <summary>Whether values of the old type can go into the field at all.</summary>
    private bool Fits(SavedField field)
    {
        var (from, to) = (_types[field.Type], field.Target!.FieldType);
        if (from.Kind == TypeKind.Optional) from = _types[from.Parts[0]];
        to = Nullable.GetUnderlyingType(to) ?? to;
        return from.Current is { } current && (to.IsAssignableFrom(current)
            || from.Kind == TypeKind.Plain && StateSchema.IsPlain(to) && !to.IsEnum && (from.Code == TypeCode.Boolean) == (to == typeof(bool)));
    }

    private void Connect(SavedType type)
    {
        if (type.Current is not { } current) return;
        var open = StateSchema.Fields(current).ToList();
        // First the exact place, then the name alone: a field may have moved to a parent.
        foreach (var isExact in new[] { true, false })
        {
            foreach (var field in type.Fields.Where(field => field.Target is null))
            {
                field.Target = open.Find(target => StateSchema.IsCalled(target, field.Name) && (!isExact || _schema.Definition(field.Owner) == StateSchema.DefinitionOf(target.DeclaringType!)));
                if (field.Target is not null) open.Remove(field.Target);
            }
        }
        type.Missing = [.. open];
    }

    private Type? Resolve(SavedType type, int depth)
    {
        if (depth > 16) throw new InvalidDataException("Ein Typ besteht aus sich selbst.");
        if (type.Current is not null) return type.Current;
        if (type.Kind == TypeKind.Plain) return PlainOf(type.Code);
        if (type.Kind == TypeKind.Text) return typeof(string);
        var parts = new Type[type.Parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (Resolve(_types[type.Parts[i]], depth + 1) is not { } part) return null;
            parts[i] = part;
        }
        if (type.Kind == TypeKind.Array) return parts is [var element] ? element.MakeArrayType() : throw new InvalidDataException("Eine Reihe ohne Inhalt.");
        if (_schema.Definition(type.Name) is not { } definition) return null;
        if (!definition.IsGenericTypeDefinition) return parts.Length == 0 && KindOf(definition) == type.Kind ? definition : null;
        if (definition.GetGenericArguments().Length != parts.Length) return null;
        try
        {
            var made = definition.MakeGenericType(parts);
            return KindOf(made) == type.Kind ? made : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private string FullName(SavedType type)
    {
        return Name(type, 0);

        string Name(SavedType part, int depth) =>
            depth > 16 ? throw new InvalidDataException("Ein Typ besteht aus sich selbst.")
            : part.Kind == TypeKind.Array ? Name(_types[part.Parts[0]], depth + 1) + "[]"
            : part.Parts.Length == 0 ? part.Name
            : new StringBuilder(part.Name).Append('[').AppendJoin(',', part.Parts.Select(inner => Name(_types[inner], depth + 1))).Append(']').ToString();
    }

    internal static long ToLong(object number) => number is ulong large ? unchecked((long)large) : Convert.ToInt64(number);

    /// <summary>The value of an enumeration with that name, also with a former one.</summary>
    internal static object? ValueNamed(Type type, string name) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(field => StateSchema.IsCalled(field, name))?.GetValue(null);

    private static (string, long)[] ValuesOf(Type type) =>
        [.. type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (field.Name, ToLong(Convert.ChangeType(field.GetValue(null)!, Enum.GetUnderlyingType(type)))))];

    private static TypeCode CodeOf(Type type) => StateSchema.IsPlain(type) ? Type.GetTypeCode(type) : TypeCode.Empty;

    private static Type? PlainOf(TypeCode code) => code is >= TypeCode.Boolean and <= TypeCode.Double ? Type.GetType($"System.{code}") : throw new InvalidDataException("Unbekannte Zahl.");

    private static TypeKind KindOf(Type type) =>
        type.IsEnum ? TypeKind.Enum
        : StateSchema.IsPlain(type) ? TypeKind.Plain
        : type == typeof(string) ? TypeKind.Text
        : Nullable.GetUnderlyingType(type) is not null ? TypeKind.Optional
        : type.IsArray ? TypeKind.Array
        : CollectionShape.Of(type) is not null ? TypeKind.Collection
        : type.IsValueType ? TypeKind.Struct
        : type.IsInterface ? TypeKind.Open
        : TypeKind.Class;
}
