using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bounding.Sim;

/// <summary>
/// Writes objects with everything they refer to. Every object is written once and gets a
/// number, so that two references to the same soldier are one soldier again afterwards.
/// </summary>
internal sealed class StateWriter(BinaryWriter output, StateSchema schema)
{
    private readonly Dictionary<object, int> _numbers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Type, int> _types = [];

    public void Write(object? value, Type declared)
    {
        if (StateSchema.IsPlain(declared))
        {
            WritePlain(value!);
        }
        else if (declared == typeof(string))
        {
            output.Write(value is not null);
            if (value is string text) output.Write(text);
        }
        else if (Nullable.GetUnderlyingType(declared) is { } underlying)
        {
            output.Write(value is not null);
            if (value is not null) Write(value, underlying);
        }
        else if (declared.IsValueType)
        {
            WriteFields(value!, declared);
        }
        else
        {
            WriteReference(value);
        }
    }

    private void WriteReference(object? value)
    {
        if (value is null)
        {
            output.Write7BitEncodedInt(0);
            return;
        }
        if (_numbers.TryGetValue(value, out var number))
        {
            output.Write7BitEncodedInt(number);
            return;
        }
        number = _numbers.Count + 1;
        _numbers.Add(value, number);
        output.Write7BitEncodedInt(number);

        var type = value.GetType();
        WriteType(type);
        if (value is Array array)
        {
            var element = type.GetElementType()!;
            output.Write7BitEncodedInt(array.Length);
            if (StateSchema.IsPlain(element)) output.Write(BytesOf(array, element));
            else foreach (var item in array) Write(item, element);
        }
        else if (CollectionShape.Of(type) is { } shape)
        {
            var slots = shape.Take(value);
            output.Write7BitEncodedInt(slots.Count);
            for (var i = 0; i < slots.Count; i++) Write(slots[i], shape.Slots[i % shape.Slots.Length]);
        }
        else
        {
            WriteFields(value, type);
        }
    }

    private void WriteType(Type type)
    {
        if (_types.TryGetValue(type, out var known))
        {
            output.Write7BitEncodedInt(known);
            return;
        }
        var name = StateSchema.NameOf(type);
        if (schema.Find(name) != type) throw new NotSupportedException($"{name} ist kein Teil des Spielstands.");
        output.Write7BitEncodedInt(_types.Count);
        output.Write(name);
        _types.Add(type, _types.Count);
    }

    private void WriteFields(object value, Type type)
    {
        foreach (var field in StateSchema.Fields(type)) Write(field.GetValue(value), field.FieldType);
    }

    private void WritePlain(object value)
    {
        switch (value is Enum ? Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType())) : value)
        {
            case bool v: output.Write(v); break;
            case byte v: output.Write(v); break;
            case sbyte v: output.Write(v); break;
            case short v: output.Write(v); break;
            case ushort v: output.Write(v); break;
            case int v: output.Write(v); break;
            case uint v: output.Write(v); break;
            case long v: output.Write(v); break;
            case ulong v: output.Write(v); break;
            case float v: output.Write(v); break;
            case double v: output.Write(v); break;
            case char v: output.Write((ushort)v); break;
        }
    }

    /// <summary>The memory of an array of plain values, to copy it in one go.</summary>
    internal static Span<byte> BytesOf(Array array, Type element) =>
        MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(array), array.Length * SizeOf(element));

    internal static int SizeOf(Type plain) => SizeOf(Type.GetTypeCode(plain));

    internal static int SizeOf(TypeCode plain) => plain switch
    {
        TypeCode.Boolean or TypeCode.Byte or TypeCode.SByte => 1,
        TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Char => 2,
        TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => 4,
        _ => 8,
    };
}

/// <summary>
/// Reads what <see cref="StateWriter"/> wrote, going by the layout of the version that wrote it. Where the object
/// to fill already holds another one, that is filled in turn, so that everything a constructor has set up stays in place.
/// </summary>
internal sealed class StateReader(BinaryReader input, StateLayout layout)
{
    /// <summary>Stands for a value that this version of the game has no place for.</summary>
    private static readonly object Lost = new();

    private readonly List<object> _objects = [];
    private readonly HashSet<object> _filled = new(ReferenceEqualityComparer.Instance);
    private readonly List<SavedType> _types = [];
    private readonly List<(object Owner, FieldInfo Field)> _open = [];

    public object? Read(Type declared, object? existing = null) => ReadRoot(StateSchema.NameOf(declared), declared, existing);

    /// <param name="name">What the type was called in the version that wrote the file.</param>
    public object? ReadRoot(string name, Type declared, object? existing = null)
    {
        var from = layout.Find(name) ?? throw new InvalidDataException($"{name} fehlt im Spielstand.");
        var value = Read(from, declared, existing);
        return value != Lost ? value : throw new SaveException(SaveProblem.OtherVersion);
    }

    /// <summary>Works out what the file knew nothing about. To be called at the end, when all objects are there.</summary>
    /// <param name="owned">What there is only once in a match.</param>
    public void Complete(params object[] owned)
    {
        foreach (var (owner, field) in _open)
        {
            field.SetValue(owner, field.GetCustomAttribute<IfMissingAttribute>()?.From is { } from
                ? field.DeclaringType!.GetMethod(from, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [])!.Invoke(owner, null)
                : owned.First(field.FieldType.IsInstanceOfType));
        }
    }

    /// <param name="to">What the value is needed as. Null when it is only read to get past it.</param>
    private object? Read(SavedType from, Type? to, object? existing = null)
    {
        if (from.Kind != TypeKind.Optional && to is not null) to = Nullable.GetUnderlyingType(to) ?? to;
        switch (from.Kind)
        {
            case TypeKind.Plain:
            case TypeKind.Enum:
                return Convert(ReadPlain(from.Code), from, to);
            case TypeKind.Text:
                var text = input.ReadBoolean() ? input.ReadString() : null;
                return to == typeof(string) ? text : Lost;
            case TypeKind.Optional:
                if (input.ReadBoolean()) return Read(layout[from.Parts[0]], to is null ? null : Nullable.GetUnderlyingType(to) ?? to);
                return to is null || to.IsValueType && Nullable.GetUnderlyingType(to) is null ? Lost : null;
            case TypeKind.Struct:
                var value = from.Current is { } current && current == to ? RuntimeHelpers.GetUninitializedObject(current) : null;
                ReadFields(value, from, isNew: true);
                return value ?? Lost;
            default:
                var found = ReadReference(existing);
                return found is null || found == Lost ? found : to?.IsInstanceOfType(found) == true ? found : Lost;
        }
    }

    private static object Convert(object number, SavedType from, Type? to)
    {
        if (to is null) return Lost;
        if (from.Kind == TypeKind.Enum) return from.Current == to ? from.Translate(number) ?? Lost : Lost;
        if (number.GetType() == to) return number;
        if (!StateSchema.IsPlain(to) || to.IsEnum || number is bool || to == typeof(bool)) return Lost;
        try
        {
            return System.Convert.ChangeType(number, to);
        }
        catch (Exception problem) when (problem is OverflowException or InvalidCastException)
        {
            return Lost;
        }
    }

    private object? ReadReference(object? existing)
    {
        var number = input.Read7BitEncodedInt();
        if (number == 0) return null;
        if (number <= _objects.Count) return _objects[number - 1];
        if (number != _objects.Count + 1) throw new InvalidDataException("Verweis auf ein unbekanntes Objekt.");

        var from = ReadType();
        if (from.Kind == TypeKind.Array) return ReadArray(layout[from.Parts[0]]);

        // What is no longer known is read all the same: other objects may first be mentioned in it.
        var isKnown = from.Current is { IsAbstract: false };
        var isNew = !isKnown || existing?.GetType() != from.Current || _filled.Contains(existing!);
        var target = !isKnown ? Lost : isNew ? Create(from.Current!) : existing!;
        if (isKnown) _filled.Add(target);
        _objects.Add(target);
        if (from.Kind == TypeKind.Collection)
        {
            var shape = isKnown ? CollectionShape.Of(from.Current!) : null;
            var slots = new object?[ReadCount(1)];
            for (var i = 0; i < slots.Length; i++) slots[i] = Read(layout[from.Parts[i % from.Parts.Length]], shape?.Slots[i % from.Parts.Length]);
            if (Array.Exists(slots, slot => slot == Lost)) slots = [.. slots.Chunk(from.Parts.Length).Where(entry => !Array.Exists(entry, slot => slot == Lost)).SelectMany(entry => entry)];
            shape?.Put(target, slots);
        }
        else if (from.Kind == TypeKind.Class)
        {
            ReadFields(isKnown ? target : null, from, isNew);
        }
        else
        {
            throw new InvalidDataException($"{from.Name} ist kein Objekt.");
        }
        return target;
    }

    private object ReadArray(SavedType from)
    {
        var isPlain = from.Kind is TypeKind.Plain or TypeKind.Enum;
        var size = isPlain ? StateWriter.SizeOf(from.Code) : 1;
        var length = ReadCount(size);
        var array = from.Current is { } element ? Array.CreateInstance(element, length) : null;
        _objects.Add(array ?? Lost);
        if (isPlain && array is not null && from.MeansTheSame)
        {
            input.BaseStream.ReadExactly(StateWriter.BytesOf(array, from.Current!));
            return array;
        }
        for (var i = 0; i < length; i++)
        {
            var item = Read(from, from.Current);
            if (array is null) continue;
            // The place in an array has a meaning, so that nothing can be left out of it.
            array.SetValue(item != Lost ? item : throw new SaveException(SaveProblem.OtherVersion), i);
        }
        return array ?? Lost;
    }

    private static object Create(Type type)
    {
        if (CollectionShape.Of(type) is not null) return Activator.CreateInstance(type)!;
        // No constructor runs, because every field is about to be read. The others start empty.
        var created = RuntimeHelpers.GetUninitializedObject(type);
        foreach (var field in StateSchema.AllFields(type).Where(field => field.IsDefined(typeof(NotSavedAttribute))))
            if (CollectionShape.Of(field.FieldType) is not null) field.SetValue(created, Activator.CreateInstance(field.FieldType));
        return created;
    }

    private SavedType ReadType()
    {
        var index = input.Read7BitEncodedInt();
        if (index < 0 || index > _types.Count) throw new InvalidDataException("Verweis auf einen unbekannten Typ.");
        if (index < _types.Count) return _types[index];
        var name = input.ReadString();
        _types.Add(layout.Find(name) ?? throw new InvalidDataException($"{name} ist kein Teil des Spielstands."));
        return _types[index];
    }

    private int ReadCount(int bytesEach)
    {
        var count = input.Read7BitEncodedInt();
        var left = input.BaseStream.Length - input.BaseStream.Position;
        // Entries take at least a byte, so a larger number can only come from a broken file.
        return count >= 0 && (long)count * bytesEach <= left ? count : throw new InvalidDataException("Unmögliche Länge.");
    }

    private void ReadFields(object? target, SavedType from, bool isNew)
    {
        foreach (var field in from.Fields)
        {
            var place = target is null ? null : field.Target;
            var value = Read(layout[field.Type], place?.FieldType, place is null || place.FieldType.IsValueType ? null : place.GetValue(target));
            if (place is null) continue;
            if (value != Lost) place.SetValue(target, value);
            else if (isNew) Fill(target!, place);
        }
        if (target is null || !isNew) return;
        foreach (var field in from.Missing) Fill(target, field);
    }

    /// <summary>Gives a field that is not in the file the value it should have in older matches.</summary>
    private void Fill(object owner, FieldInfo field)
    {
        if (StateSchema.WhyNotFilled(field) is { } reason)
            throw new SaveException(SaveProblem.OtherVersion, new InvalidDataException($"{field.DeclaringType}.{StateSchema.PlainName(field)}: {reason}"));
        var rule = field.GetCustomAttribute<IfMissingAttribute>();
        if (rule?.From is not null || rule is null && StateSchema.IsOwnedByMatch(field.FieldType)) _open.Add((owner, field));
        else if (rule?.Value is { } value) field.SetValue(owner, field.FieldType.IsEnum || Nullable.GetUnderlyingType(field.FieldType) is not null ? value : System.Convert.ChangeType(value, field.FieldType));
        else if (CollectionShape.Of(field.FieldType) is not null || rule is not null && !field.FieldType.IsValueType) field.SetValue(owner, StateSchema.EmptyOf(field.FieldType));
    }

    private object ReadPlain(TypeCode code) => code switch
    {
        TypeCode.Boolean => input.ReadBoolean(),
        TypeCode.Byte => input.ReadByte(),
        TypeCode.SByte => input.ReadSByte(),
        TypeCode.Int16 => input.ReadInt16(),
        TypeCode.UInt16 => input.ReadUInt16(),
        TypeCode.Int32 => input.ReadInt32(),
        TypeCode.UInt32 => input.ReadUInt32(),
        TypeCode.Int64 => input.ReadInt64(),
        TypeCode.UInt64 => input.ReadUInt64(),
        TypeCode.Single => input.ReadSingle(),
        TypeCode.Double => input.ReadDouble(),
        TypeCode.Char => (char)input.ReadUInt16(),
        _ => throw new InvalidDataException("Unbekannte Zahl."),
    };
}
